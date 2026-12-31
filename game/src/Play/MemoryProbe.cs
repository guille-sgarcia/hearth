using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace Hearth.Play;

/// <summary>
/// Where the memory goes: the process's resident set, Godot's own allocations, what the renderer
/// says it holds on the GPU (textures and buffers; on a software renderer that is system memory too)
/// and the managed heap. <c>--mem</c> prints a line every second; the F3 overlay shows <see cref="Line"/>.
/// </summary>
public partial class MemoryProbe : Node
{
    /// <summary>Print every this many seconds (0: never, only <see cref="Line"/>).</summary>
    public double Every { get; set; }
    /// <summary>A label printed with each line (what the scene is doing).</summary>
    public Func<string>? Stage { get; set; }
    long _peak;
    System.Threading.Timer? _timer;
    string _stage = "";

    // The lines come from a timer thread, so a main thread stuck on a long first frame (shader
    // compiles, a GI bake) still shows how the memory climbs; the stage label is read on the main thread.
    public override void _Ready()
    {
        if (Every <= 0) return;
        var ms = (int)(Every * 1000);
        _timer = new System.Threading.Timer(_ => GD.Print($"Mem: {Line()}  frames {Engine.GetFramesDrawn()}  {_stage}"), null, ms, ms);
    }

    public override void _Process(double delta)
    {
        if (_timer != null) _stage = Stage?.Invoke() ?? "";
    }

    public override void _ExitTree() => _timer?.Dispose();

    /// <summary>One line: rss (peak), Godot static, GPU textures and buffers, managed heap, in MB.</summary>
    public string Line()
    {
        var rss = ResidentKb(out var hwm);
        _peak = Math.Max(_peak, hwm);
        double mb(double bytes) => bytes / (1024 * 1024);
        return $"rss {rss / 1024:0} MB (peak {_peak / 1024:0})  static {mb(OS.GetStaticMemoryUsage()):0}" +
            $"  video {mb(Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed)):0}" +
            $" (tex {mb(Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed)):0}, buf {mb(Performance.GetMonitor(Performance.Monitor.RenderBufferMemUsed)):0})" +
            $"  managed {mb(GC.GetTotalMemory(false)):0}  objects {Performance.GetMonitor(Performance.Monitor.ObjectCount):0}" +
            $"  resources {Performance.GetMonitor(Performance.Monitor.ObjectResourceCount):0}" +
            $"  pipelines canvas {P(Performance.Monitor.PipelineCompilationsCanvas)} mesh {P(Performance.Monitor.PipelineCompilationsMesh)}" +
            $" surface {P(Performance.Monitor.PipelineCompilationsSurface)} draw {P(Performance.Monitor.PipelineCompilationsDraw)} specialization {P(Performance.Monitor.PipelineCompilationsSpecialization)}";
    }

    /// <summary>
    /// What the renderer will compile: the distinct shaders under <paramref name="root"/> and the distinct
    /// (shader, vertex format, cull, transparency) pairs, each of which becomes its own pipelines; the
    /// most used standard-material feature sets are listed. A software Vulkan driver keeps megabytes per pipeline.
    /// </summary>
    public static string Census(Node root)
    {
        var shaders = new HashSet<string>();
        var pairs = new HashSet<(string, ulong)>();
        var features = new System.Collections.Generic.Dictionary<string, int>();
        var materials = new System.Collections.Generic.HashSet<Material>();
        int surfaces = 0;
        void Visit(Node node)
        {
            if (node is MeshInstance3D { Mesh: { } mesh } mi)
            {
                for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                {
                    var mat = mi.GetActiveMaterial(i);
                    if (mat is null) continue;
                    surfaces++;
                    materials.Add(mat);
                    // A standard material's shader is keyed by its features; a shader material by its shader.
                    var shader = mat switch
                    {
                        StandardMaterial3D sm0 => Features(sm0),
                        ShaderMaterial { Shader: { } sh } => sh.ResourcePath is { Length: > 0 } path ? path : $"shader {sh.GetInstanceId()}",
                        _ => mat.GetType().Name,
                    };
                    shaders.Add(shader);
                    var format = mesh is ArrayMesh am ? (ulong)am.SurfaceGetFormat(i) : 0;
                    pairs.Add((shader, format));
                    if (mat is StandardMaterial3D sm)
                    {
                        var f = Features(sm);
                        features[f] = features.GetValueOrDefault(f) + 1;
                    }
                }
            }
            foreach (var child in node.GetChildren()) Visit(child);
        }
        Visit(root);
        var top = new System.Collections.Generic.List<(string, int)>();
        foreach (var (k, v) in features) top.Add((k, v));
        top.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        var lines = new System.Text.StringBuilder();
        lines.Append($"{surfaces} surfaces, {materials.Count} materials, {shaders.Count} shaders, {pairs.Count} shader-format pairs, {features.Count} standard feature sets");
        foreach (var (k, v) in top) lines.Append($"\n  {v,5}  {k}");
        return lines.ToString();
    }

    /// <summary>What stands in the scene: mesh nodes, surfaces, materials, lights with shadows, bodies, nodes with a process step.</summary>
    public static System.Text.Json.Nodes.JsonObject Counts(Node root)
    {
        int nodes = 0, meshes = 0, surfaces = 0, multi = 0, shadows = 0, bodies = 0, processing = 0;
        long triangles = 0;
        var materials = new HashSet<Material>();
        // (Who the surfaces belong to: the two nodes under the scene, "LaneView/PorchLights".)
        var owners = new Dictionary<string, (int Surfaces, long Triangles)>();
        void Visit(Node node, int depth, string owner)
        {
            if (depth is 2 or 3) owner = owner == "" ? node.Name.ToString() : $"{owner}/{node.Name}";
            nodes++;
            if (node.IsProcessing()) processing++;
            if (node is CollisionObject3D) bodies++;
            if (node is Light3D { ShadowEnabled: true, Visible: true }) shadows++;
            if (node is MultiMeshInstance3D) multi++;
            if (node is MeshInstance3D { Mesh: { } mesh } mi && mi.Layers != 0)
            {
                meshes++;
                for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                {
                    surfaces++;
                    long own = mesh is ArrayMesh am ? Math.Max(am.SurfaceGetArrayIndexLen(i), am.SurfaceGetArrayIndexLen(i) == 0 ? am.SurfaceGetArrayLen(i) : 0) / 3 : 0;
                    triangles += own;
                    if (mi.IsVisibleInTree()) owners[owner] = owners.GetValueOrDefault(owner) is var had ? (had.Surfaces + 1, had.Triangles + own) : default;
                    if (mi.GetActiveMaterial(i) is { } mat) materials.Add(mat);
                }
            }
            foreach (var child in node.GetChildren()) Visit(child, depth + 1, owner);
        }
        Visit(root, 0, "");
        var by = new System.Text.Json.Nodes.JsonObject();
        foreach (var (name, had) in owners.OrderByDescending((o) => o.Value.Surfaces).Take(24)) by[name] = $"{had.Surfaces} surfaces, {had.Triangles} triangles";
        return new() { ["by_owner"] = by, ["nodes"] = nodes, ["mesh_nodes"] = meshes, ["surfaces"] = surfaces, ["materials"] = materials.Count, ["multimeshes"] = multi, ["mesh_triangles"] = triangles, ["shadow_lights"] = shadows, ["physics_bodies"] = bodies, ["processing_nodes"] = processing };
    }

    static string Features(StandardMaterial3D m)
    {
        var on = new System.Collections.Generic.List<string>();
        if (m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) on.Add(m.Transparency.ToString());
        if (m.CullMode != BaseMaterial3D.CullModeEnum.Back) on.Add("cull-" + m.CullMode);
        if (m.ShadingMode != BaseMaterial3D.ShadingModeEnum.PerPixel) on.Add(m.ShadingMode.ToString());
        if (m.AlbedoTexture != null) on.Add("albedo-tex");
        if (m.NormalEnabled) on.Add("normal");
        if (m.EmissionEnabled) on.Add("emission");
        if (m.BacklightEnabled) on.Add("backlight");
        if (m.SubsurfScatterEnabled) on.Add("sss");
        if (m.RimEnabled) on.Add("rim");
        if (m.ClearcoatEnabled) on.Add("clearcoat");
        if (m.AOEnabled) on.Add("ao");
        if (m.HeightmapEnabled) on.Add("height");
        if (m.Uv1Triplanar) on.Add("triplanar");
        if (m.VertexColorUseAsAlbedo) on.Add("vcolor");
        if (m.DistanceFadeMode != BaseMaterial3D.DistanceFadeModeEnum.Disabled) on.Add("fade-" + m.DistanceFadeMode);
        if (m.TextureFilter != BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps) on.Add("filter-" + m.TextureFilter);
        if (m.SpecularMode != BaseMaterial3D.SpecularModeEnum.SchlickGgx) on.Add("spec-" + m.SpecularMode);
        if (m.DiffuseMode != BaseMaterial3D.DiffuseModeEnum.Burley) on.Add("diffuse-" + m.DiffuseMode);
        if (m.RoughnessTexture != null) on.Add("rough-tex");
        if (m.MetallicTexture != null) on.Add("metal-tex");
        if (m.NextPass != null) on.Add("next-pass");
        if (m.BillboardMode != BaseMaterial3D.BillboardModeEnum.Disabled) on.Add("billboard");
        if (m.NoDepthTest) on.Add("no-depth");
        if (m.DisableReceiveShadows) on.Add("no-shadows");
        if (m.DisableAmbientLight) on.Add("no-ambient");
        if (m.ProximityFadeEnabled) on.Add("proximity");
        return on.Count == 0 ? "(plain)" : string.Join(" ", on);
    }

    static string P(Performance.Monitor monitor) => Performance.GetMonitor(monitor).ToString("0");

    static long _most;

    /// <summary>
    /// What the process holds in memory and the most it has held, in kB, on every system: from /proc on Linux, else as the
    /// system tells .NET (Windows' working set and its peak; macOS' resident size, whose peak is the most seen here, as it is not told).
    /// </summary>
    public static long ResidentKb(out long peakKb)
    {
        long now = 0, peak = 0;
        try
        {
            if (OperatingSystem.IsLinux())
            {
                foreach (var line in File.ReadLines("/proc/self/status"))
                {
                    if (line.StartsWith("VmRSS:")) now = Kb(line);
                    else if (line.StartsWith("VmHWM:")) peak = Kb(line);
                }
            }
            if (now <= 0)
            {
                using var own = System.Diagnostics.Process.GetCurrentProcess();
                (now, peak) = (own.WorkingSet64 / 1024, own.PeakWorkingSet64 / 1024);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidOperationException) { }
        _most = Math.Max(_most, Math.Max(now, peak));
        peakKb = _most;
        return now;
    }

    static long Kb(string line)
    {
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && long.TryParse(parts[1], out var kb) ? kb : 0;
    }
}
