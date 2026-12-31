using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.People;

/// <summary>
/// What throws a figure's shadow: one mesh of bare positions and bones for the whole person, body, clothes and hair, from
/// the coarser cuts of each. A shadow shows none of the locks, prints or folds the figure's own meshes are fine for, and
/// they are drawn into every cascade and lamp that sees them. It lies a little under the surface that is seen, so that
/// surface does not fall into its own shadow where the two differ.
/// </summary>
public static class FigureShade
{
    /// <summary>Off: the meshes that are seen throw the shadows (<c>--shades=off</c>, for comparing).</summary>
    public static bool Off;

    /// <summary>How far the shape may be out, in body metres, close by (the shadow of a nose or a chin is looked at) and from the first swap on.</summary>
    // The second caster is only seen through the shadow filter. A 15 mm
    // tolerance there also sheds cloth folds that survive the 11 mm cut.
    static readonly float[] Errors = [0.0025f, PlayLook.On ? 0.015f : 0.011f];
    /// <summary>
    /// And the coarser cuts the first steps down to, taken from the pieces' own. The far one has its own made, once, at the
    /// cut: the pieces' stop too soon for it, and it is small.
    /// </summary>
    static readonly float[][] Steps = [[0.006f, 0.012f, 0.025f], []];

    public static FigureMesh?[] Of(IEnumerable<FigureMesh?> meshes)
    {
        var all = meshes.ToArray();
        return Errors.Zip(Steps, (error, steps) => One(all, error, steps)).ToArray();
    }

    static FigureMesh? One(FigureMesh?[] meshes, float error, float[] steps)
    {
        var verts = new List<Vector3>(); var normals = new List<Vector3>();
        var bones = new List<ushort>(); var weights = new List<ushort>();
        var levels = steps.Prepend(error).Select(e => (Error: e, Index: new List<int>())).ToArray();
        var at = new Dictionary<Vector3, int>();
        foreach (var m in meshes)
        {
            if (m is null) return null;
            if (m.NoShade) continue;
            // (Corners in one place are one corner here: what parts them is paint. Each piece on its own, as two may touch and move apart.)
            at.Clear();
            int first = verts.Count;
            int Take(int v)
            {
                if (!at.TryGetValue(m.Verts[v], out int to))
                {
                    at[m.Verts[v]] = to = verts.Count;
                    verts.Add(m.Verts[v]); normals.Add(Vector3.Zero);
                    for (int k = 0; k < 4; k++) { bones.Add(m.Bones[v * 4 + k]); weights.Add(m.Weights[v * 4 + k]); }
                }
                normals[to] += m.Normals[v];
                return to;
            }
            foreach (var (within, index) in levels)
            {
                var from = m.Index;
                for (int i = 0; i < m.Lods.Length; i++) if (m.SizeOf(i) <= within) from = m.Lods[i].Index;
                for (int i = 0; i < from.Length; i += 3)
                {
                    int a = Take(from[i]), b = Take(from[i + 1]), c = Take(from[i + 2]);
                    if (a == b || b == c || c == a) continue;
                    index.Add(a); index.Add(b); index.Add(c);
                }
            }
            float under = MathF.Min(error, 0.004f);
            for (int v = first; v < verts.Count; v++)
            {
                normals[v] = normals[v].LengthSquared() > 1e-8f ? normals[v].Normalized() : Vector3.Up;
                verts[v] -= normals[v] * under;
            }
        }
        var main = levels[0].Index;
        if (main.Count == 0) return null;
        var lods = new List<(float, int[])>();
        int last = main.Count;
        foreach (var (within, index) in levels.Skip(1)) if (index.Count > 0 && index.Count < last * 0.85f) { lods.Add((within, index.ToArray())); last = index.Count; }
        if (Field.Check) GD.Print($"Shade: {verts.Count} vertices, {main.Count / 3} triangles at {error * 1000:0.0} mm");
        var shade = new FigureMesh { Verts = verts.ToArray(), Normals = normals.ToArray(), Bones = bones.ToArray(), Weights = weights.ToArray(), Index = main.ToArray(), Lods = lods.ToArray(), Bare = true };
        shade.MakeLods();
        return shade;
    }

    /// <summary>Two-sided (a hem or a lock is one sheet) and nothing else.</summary>
    public static readonly Lazy<Material> Material = new(() => new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Disabled, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded });
}

public partial class Figure
{
    readonly List<MeshInstance3D> _shades = new();

    void Shade(FigureCut cut, Skin skin)
    {
        if (FigureShade.Off || cut.ShadeMeshes.Length != 2 || cut.ShadeMeshes.Any(m => m is null)) return;
        for (int t = 0; t < 2; t++)
        {
            var mi = new MeshInstance3D { Name = $"Shade_{t}", Mesh = cut.ShadeMeshes[t], Skin = skin, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly, MaterialOverride = FigureShade.Material.Value };
            Skeleton.AddChild(mi);
            mi.Skeleton = mi.GetPathTo(Skeleton);
            _shades.Add(mi);
        }
        _shades[1].VisibilityRangeBegin = PieceReach(1);
        _shades[1].LodBias = PieceBias;
        _shades[0].VisibilityParent = _shades[0].GetPathTo(_shades[1]);
        Cast(GeometryInstance3D.ShadowCastingSetting.Off);
    }

    Mesh? _nearShade;

    /// <summary>Reuse the distant silhouette on Medium. Keep the original for a live preset change.</summary>
    internal void UseDistantShade(bool distant)
    {
        if (_shades.Count != 2 || distant == (_nearShade != null)) return;
        var near = _shades[0];
        if (distant)
        {
            _nearShade = near.Mesh;
            near.Mesh = _shades[1].Mesh;
        }
        else
        {
            near.Mesh = _nearShade;
            _nearShade = null;
        }
        foreach (var shade in _shades) shade.LodBias = distant ? 0.01f : 1f;
    }

    void Cast(GeometryInstance3D.ShadowCastingSetting how)
    {
        Body.CastShadow = how;
        foreach (var (mi, _) in _pieces) mi.CastShadow = how;
        foreach (var made in _light.Values) foreach (var mi in made) mi.CastShadow = how;
    }

    /// <summary>A live morph changes the shape: the meshes that show it throw the shadow until the figure is cut again.</summary>
    void Unshade()
    {
        if (_shades.Count == 0) return;
        foreach (var mi in _shades) mi.QueueFree();
        _shades.Clear();
        _nearShade = null;
        Cast(GeometryInstance3D.ShadowCastingSetting.On);
    }
}
