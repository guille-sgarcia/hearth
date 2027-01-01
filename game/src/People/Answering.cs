using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>What the things in hand do while they are used: food gets less with each bite, a leaf of the book turns, a screen changes.</summary>
public partial class Person
{
    /// <summary>One thing an act is done with, as made for this person.</summary>
    sealed class InUse
    {
        public Node3D? Holder;
        /// <summary>What is eaten of it, each with the middle of its foot; and how much was gone when last looked.</summary>
        public readonly List<(Node3D Node, Vector3 Foot)> Food = new();
        public float Gone;
        public MeshInstance3D? Leaf;
    }

    readonly Dictionary<string, InUse> _inUse = new();

    /// <summary>A thing of this kind, whole or the part of it that is meant (null: there is no such model).</summary>
    static Node3D? Made(Tool tool)
    {
        if (HeldScene(tool.Model) is not { } scene) return null;
        var node = scene.Instantiate<Node3D>();
        node.Transform = Transform3D.Identity;
        if (tool.Part == null) return node;
        var part = node.FindChild("*" + tool.Part + "*", true, false) as Node3D;
        if (part != null)
        {
            part.Owner = null;
            part.GetParent().RemoveChild(part);
            part.Transform = Transform3D.Identity;
        }
        node.Free();
        return part;
    }

    /// <summary>A thing by itself, for the view to set down somewhere: a plate with nothing left on it.</summary>
    public static Node3D? Emptied(string name)
    {
        var tool = Tools.For(name);
        if (Made(tool) is not { } node) return null;
        foreach (var food in tool.Food) if (node.FindChild(food, true, false) is Node3D part) part.Visible = false;
        OnlyNear(node);
        return node;
    }

    void Begin(string name, Node3D holder)
    {
        var use = _inUse[name] = new InUse { Holder = holder };
        foreach (var food in Tools.For(name).Food)
            if (holder.FindChild(food, true, false) is MeshInstance3D { Mesh: { } mesh } part)
            {
                var box = mesh.GetAabb(); var middle = box.GetCenter();
                use.Food.Add((part, new Vector3(middle.X, box.Position.Y, middle.Z)));
            }
        if (name == "laptop") Lit(holder);
    }

    /// <summary>After the things are where they belong this frame.</summary>
    void Answer(string name)
    {
        if (!_inUse.TryGetValue(name, out var use) || use.Holder is not { } holder) return;
        var acts = Anim.Acts;
        if (use.Food.Count > 0 && MathF.Abs(use.Gone - acts.Eaten) > 0.004f)
        {
            // (It sinks as it is eaten; a fresh plate is full at once.)
            use.Gone = acts.Eaten < use.Gone ? acts.Eaten : Mathf.MoveToward(use.Gone, acts.Eaten, 0.02f);
            for (int i = 0; i < use.Food.Count; i++)
            {
                var (part, foot) = use.Food[i];
                float left = Left(use.Gone, i, use.Food.Count);
                part.Visible = left > 0.03f;
                float wide = MathF.Sqrt(MathF.Max(0.03f, left)), high = 0.35f + 0.65f * wide;
                part.Transform = new Transform3D(Basis.FromScale(new Vector3(wide, high, wide)), foot * new Vector3(1 - wide, 1 - high, 1 - wide));
            }
        }
        if (name != "book in hand") return;
        var (over, round) = acts.Over;
        // (While the hand goes across: from the first stop of its way to the last.)
        float way = over == "turn page" ? Math.Clamp((round - 0.26f) / 0.46f, 0, 1) : 0;
        bool turns = way is > 0 and < 1;
        if (use.Leaf == null) { if (!turns) return; holder.GetChild(0).AddChild(use.Leaf = new MeshInstance3D { Name = "Leaf", Mesh = Leaf(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled }); }
        use.Leaf.Visible = turns;
        if (turns) use.Leaf.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Lerp(LeafLies, MathF.PI - LeafLies, Mixer<int>.Smooth(way))), new Vector3(0, 0.0135f, 0));
    }

    /// <summary>How much is left of the part of a meal that is eaten as number <paramref name="i"/> of <paramref name="of"/>, with that much of the whole gone.</summary>
    public static float Left(float gone, int i, int of) => Math.Clamp(1 - (gone * of - i), 0, 1);

    /// <summary>The slope the open book's leaves lie at (radians).</summary>
    const float LeafLies = 0.25f;
    static ArrayMesh? _leaf;

    /// <summary>One leaf of the open book, hung along the spine (x), lying toward -z: bent a little, as paper is when it is lifted.</summary>
    static ArrayMesh Leaf()
    {
        if (_leaf != null) return _leaf;
        const int steps = 6; const float half = 0.093f, deep = 0.124f;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 At(int i, float x) { float t = i / (float)steps; return new Vector3(x, 0.016f * MathF.Sin(MathF.PI * t), -deep * t); }
        for (int i = 0; i < steps; i++)
            foreach (var v in new[] { At(i, -half), At(i, half), At(i + 1, half), At(i, -half), At(i + 1, half), At(i + 1, -half) }) tool.AddVertex(v);
        tool.GenerateNormals();
        tool.SetMaterial(new StandardMaterial3D { AlbedoColor = new Color("#efe9da"), Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
        return _leaf = tool.Commit();
    }

    // Lines that are written one after another, the page moving up when it is full. By the clock alone.
    const string ScreenCode = @"shader_type spatial;
uniform vec2 low = vec2(-0.15, -0.1);
uniform vec2 size = vec2(0.3, 0.2);
uniform bool deep = false;
varying vec2 at;
void vertex() { at = (vec2(VERTEX.x, deep ? -VERTEX.z : VERTEX.y) - low) / size; }
float pick(float n) { return fract(sin(n * 78.233) * 43758.5453); }
void fragment() {
	float written = TIME * 0.55, rows = 9.0;
	float row = floor((1.0 - at.y) * rows), line = row + floor(max(0.0, written - 7.0));
	float across = fract((1.0 - at.y) * rows);
	float far = 0.35 + 0.5 * pick(line), now = clamp(written - line, 0.0, 1.0);
	float ink = step(0.34, across) * step(across, 0.66) * step(0.08, at.x) * step(at.x, 0.08 + far * now) * step(0.16, pick(line * 31.0 + floor(at.x * 26.0)));
	float caret = step(line, written) * step(written, line + 1.0) * step(abs(at.x - 0.08 - far * now - 0.012), 0.008) * step(0.22, across) * step(across, 0.78);
	vec3 tone = mix(vec3(0.90, 0.93, 0.95), vec3(0.16, 0.24, 0.34), max(ink * 0.85, caret));
	ALBEDO = tone * 0.2;
	EMISSION = tone * 0.8;
	ROUGHNESS = 0.3;
}";
    static readonly Lazy<Shader> _screen = new(() => new Shader { Code = ScreenCode });
    static ShaderMaterial? _screenIs;
    /// <summary>What a lit screen is drawn with, to be made ready while the game loads.</summary>
    internal static (Mesh, Shader) Screen => (new BoxMesh { Size = Vector3.One * 0.1f }, _screen.Value);

    static void Lit(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } shown)
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                if (mesh.SurfaceGetMaterial(i) is { } was && was.ResourceName.Contains("screen", StringComparison.OrdinalIgnoreCase))
                {
                    if (_screenIs == null)
                    {
                        var box = mesh.GetAabb(); bool deep = box.Size.Z > box.Size.Y;
                        _screenIs = new ShaderMaterial { Shader = Screen.Item2 };
                        _screenIs.SetShaderParameter("deep", deep);
                        _screenIs.SetShaderParameter("low", new Vector2(box.Position.X, deep ? -box.End.Z : box.Position.Y));
                        _screenIs.SetShaderParameter("size", new Vector2(box.Size.X, deep ? box.Size.Z : box.Size.Y));
                    }
                    shown.SetSurfaceOverrideMaterial(i, _screenIs);
                }
        foreach (var child in node.GetChildren()) Lit(child);
    }

    /// <summary>Things that are not to be drawn this time: there is one standing there already.</summary>
    public string? Without;
}
