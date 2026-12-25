using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.View.Flora;

namespace Hearth.View.Flora;

/// <summary>
/// The plants by themselves on a lawn, for looking at them without the lane (<c>scenes/FloraPreview.tscn</c>): the six trees
/// in a row, the three bushes, a hedge, and every flower. <c>--out=PATH</c> saves a still for each <c>--years=0.1,0.4</c>;
/// <c>--tier=0..2</c> shows the lighter copies, <c>--hour=</c>, <c>--snow=</c>, <c>--at=X,Y,Z --to=X,Y,Z</c> the eye;
/// <c>--sheets</c> saves the two drawn sheets as well.
/// </summary>
public sealed partial class FloraPreview : Node3D
{
    readonly List<float> _years = new();
    readonly List<ShaderMaterial> _clocked = new();
    FloraPalette _palette = null!;
    Atmosphere _air = null!;
    Vector3 _eye = new(0, 3f, 15.5f), _to = new(0, 1.9f, 0);
    string? _out;
    float _snow;
    int _frame, _at;

    static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
    static Vector3 V(string s) => s.Split(',') is [var x, var y, var z] ? new Vector3(F(x), F(y), F(z)) : Vector3.Zero;

    public override void _Ready()
    {
        var (tier, hour, sheets) = (0, 12f, false);
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var (key, value) = arg.Contains('=') ? (arg[..arg.IndexOf('=')], arg[(arg.IndexOf('=') + 1)..]) : (arg, "");
            switch (key)
            {
                case "--out": _out = value; break;
                case "--years": _years.AddRange(value.Split(',').Select(F)); break;
                case "--tier": tier = int.Parse(value); break;
                case "--hour": hour = F(value); break;
                case "--snow": _snow = F(value); break;
                case "--at": _eye = V(value); break;
                case "--to": _to = V(value); break;
                case "--sheets": sheets = true; break;
            }
        }
        if (_years.Count == 0) _years.Add(0.3f);
        AddChild(_air = new Atmosphere { Name = "Atmosphere", Hour = hour });
        Image leaves = LeafSheet.Leaves().Picture(), ground = LeafSheet.Ground().Picture();
        if (sheets && _out != null) { leaves.SavePng($"{_out}-leaves.png"); ground.SavePng($"{_out}-ground.png"); }
        _palette = new FloraPalette(ImageTexture.CreateFromImage(leaves), ImageTexture.CreateFromImage(ground));
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(80, 80) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#6d8f45"), Roughness = 0.95f } });

        void Put(PlantShape shape, Vector3 at, float yaw = 0, float size = 1)
        {
            var (wood, green) = tier switch { 0 => (shape.Wood, shape.Leaves), 1 => (new FoliageMesh(), shape.Mid), _ => (new FoliageMesh(), shape.Far) };
            GD.Print($"[flora] tier {tier}: {wood.Triangles} wood, {green.Triangles} leaf triangles");
            var place = new Transform3D(new Basis(Vector3.Up, yaw) * Basis.FromScale(Vector3.One * size), at);
            AddChild(new MeshInstance3D { Mesh = FoliageMesh.Join((wood, _palette.Bark), (green, _palette.Leaf)), Transform = place, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            AddChild(new MeshInstance3D { Mesh = FoliageMesh.Join((shape.Mid, _palette.Leaf)), Transform = place, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly });
        }
        foreach (var kind in Enum.GetValues<TreeKind>()) Put(TreeMaker.Tree(kind, 3), new Vector3((int)kind * 4.2f - 10.5f, 0, 0), 0.4f);
        foreach (var kind in Enum.GetValues<ShrubKind>()) Put(TreeMaker.Shrub(kind, 3), new Vector3((int)kind * 1.5f - 6.4f, 0, 5.2f), 0, 0.45f);
        for (var i = 0; i < 3; i++) Put(TreeMaker.Hedge(3), new Vector3(-0.6f + i * TreeMaker.HedgePiece, 0, 5.2f), i % 2 * Mathf.Pi);
        var dice = new Dice(5);
        var beds = new List<(Vector3, float, float, Color)>();
        foreach (var kind in Enum.GetValues<FlowerKind>())
            for (var i = 0; i < 12; i++)
                beds.Add((new Vector3((int)kind * 1.05f - 4.6f + (float)dice.Range(-0.4, 0.4), 0, 7.4f + (float)dice.Range(-0.35, 0.35)), (float)dice.Range(0, 6), 1, new Color(((int)kind + 0.01f) / 16f, 0, (float)dice.Next(), 0)));
        AddChild(new MultiMeshInstance3D { Multimesh = FloraView.Many(FloraView.Cross(_palette.Flower), beds), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // Three birds, the last in the air, and a few butterflies.
        ShaderMaterial Made(string code) { var m = new ShaderMaterial { Shader = new Shader { Code = code } }; _clocked.Add(m); return m; }
        var birds = new List<(Vector3, float, float, Color)>();
        for (var i = 0; i < 3; i++) birds.Add((new Vector3(3.9f + i * 0.35f, i == 2 ? 0.35f : 0.02f, 8.6f), 0.6f + i * 1.3f, 1.2f, new Color(i == 2 ? 1 : 0, i * 0.3f, i / 3f, 0)));
        AddChild(new MultiMeshInstance3D { Multimesh = FloraView.Many(Critters.Bird(Made(FloraShaders.Bird)), birds) });
        var wings = Made(FloraShaders.Butterfly);
        wings.SetShaderParameter("about", 1);
        var flies = new List<(Vector3, float, float, Color)>();
        for (var i = 0; i < 8; i++) flies.Add((new Vector3(3 + i * 0.3f, 0.1f, 8f), 0, 1, new Color(i / 8f, i / 8f, 0, 0)));
        AddChild(new MultiMeshInstance3D { Multimesh = FloraView.Many(Critters.Wings(wings), flies), CustomAabb = new Aabb(new Vector3(-5, 0, 0), new Vector3(20, 5, 12)) });
        var camera = new Camera3D { Fov = 45, Position = _eye, Current = true };
        AddChild(camera);
        camera.LookAt(_to);
        _air.Settle();
        _air.SnowLying = _snow;
    }

    public override void _Process(double delta)
    {
        _palette.Season(_years[_at], _snow);
        _palette.Stir(new Vector3(1.5f, 0, 0.5f), Time.GetTicksMsec() / 1000f, _eye, null);
        foreach (var m in _clocked) m.SetShaderParameter("clock", Time.GetTicksMsec() / 1000f);
        if (_out == null || ++_frame < 10) return;
        GetViewport().GetTexture().GetImage()?.SavePng($"{_out}-{_years[_at].ToString(System.Globalization.CultureInfo.InvariantCulture)}.png");
        _frame = 0;
        if (++_at < _years.Count) return;
        _at = 0;
        _out = null;
        GetTree().Quit();
    }
}
