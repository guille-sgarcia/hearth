using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.View.Flora;

namespace Hearth.View.Flora;

/// <summary>
/// The lane's small creatures: birds that sit about and go up when people pass (<see cref="BirdFlock"/>), butterflies over
/// the beds on warm days and fireflies in the long grass on summer nights. Three draws, and none when they are not about.
/// </summary>
public sealed partial class Critters : Node3D
{
    const int Flock = 22;

    readonly BirdFlock _flock;
    readonly MultiMesh _birds;
    readonly MultiMeshInstance3D _birdNode, _butterflies, _fireflies;
    readonly ShaderMaterial _feathers, _wings, _glow;
    readonly float[] _buffer = new float[Flock * 16];
    readonly List<(double X, double Z)> _people = new();

    public Critters(LaneIndex lane, FloraPlan plan)
    {
        Name = "Critters";
        static ShaderMaterial Made(string name, string code) => new() { ResourceName = name, Shader = Hearth.View.OneShader.Of(code) };
        _flock = new BirdFlock(Perches(lane, plan), Flock, 17);
        if (OS.GetCmdlineUserArgs().Contains("--flora=birds")) GD.Print("[flora] birds at ", string.Join("; ", _flock.Birds.Select((b) => $"{b.X:0.0},{b.Y:0.0},{b.Z:0.0}")));
        _feathers = Made("Bird", FloraShaders.Bird);
        _birds = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = Bird(_feathers), InstanceCount = Flock };
        var whole = new Aabb(new Vector3(-50, -0.5f, -34), new Vector3(190, 12, 70));
        AddChild(_birdNode = new MultiMeshInstance3D { Name = "Birds", Multimesh = _birds, CustomAabb = whole, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Dynamic });

        var dice = new Dice(18);
        var beds = plan.Flowers.Where((f) => (FlowerKind)f.Kind is FlowerKind.Daisy or FlowerKind.Lavender or FlowerKind.Poppy or FlowerKind.Aster).ToList();
        _wings = Made("Butterfly", FloraShaders.Butterfly);
        AddChild(_butterflies = Swarm("Butterflies", Wings(_wings), 40, () => beds[dice.Pick(beds.Count)], 1f));
        var grass = plan.Flowers.Where((f) => (FlowerKind)f.Kind is FlowerKind.LongGrass or FlowerKind.Fern).ToList();
        _glow = Made("Firefly", FloraShaders.Firefly);
        AddChild(_fireflies = Swarm("Fireflies", Quad(_glow), 130, () => grass[dice.Pick(grass.Count)], 1f));

        MultiMeshInstance3D Swarm(string name, Mesh mesh, int count, Func<Sprig> at, float size)
        {
            var all = new List<(Vector3, float, float, Color)>();
            for (var i = 0; i < count; i++)
            {
                var spot = at();
                all.Add((new Vector3((float)spot.X, 0.1f, (float)spot.Z), 0, size, new Color((i + 0.5f) / count, (float)dice.Next(), (float)dice.Next(), 0)));
            }
            return new MultiMeshInstance3D { Name = name, Multimesh = FloraView.Many(mesh, all), CustomAabb = whole, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled, Visible = false };
        }
    }

    /// <summary>Lanterns, ridges, hedge tops, and open grass about the houses.</summary>
    static List<Perch> Perches(LaneIndex lane, FloraPlan plan)
    {
        var list = new List<Perch>();
        var dice = new Dice(19);
        foreach (var lamp in lane.StreetGlow.Where((m) => m.Name.ToString().EndsWith("_head")))
        {
            var box = LaneIndex.WorldBox(lamp);
            list.Add(new Perch(box.GetCenter().X, box.End.Y, box.GetCenter().Z, false));
        }
        foreach (var (mesh, _) in lane.Meshes)
        {
            if (!mesh.Name.ToString().EndsWith("_ridge")) continue;
            var box = LaneIndex.WorldBox(mesh);
            var alongX = box.Size.X > box.Size.Z;
            for (var i = 0; i < 5; i++)
            {
                var t = (float)dice.Range(0.08, 0.92);
                list.Add(new Perch(alongX ? box.Position.X + box.Size.X * t : box.GetCenter().X, box.End.Y, alongX ? box.GetCenter().Z : box.Position.Z + box.Size.Z * t, false));
            }
        }
        foreach (var h in plan.Hedges) list.Add(new Perch(h.X0 + (h.X1 - h.X0) * dice.Range(0.1, 0.9), h.Height + 0.03, h.Z, false));
        for (var tries = 0; tries < 600 && list.Count < 110; tries++)
        {
            double x = dice.Range(-36, 60), z = dice.Next() < 0.6 ? dice.Range(-0.9, 3) : dice.Next() < 0.5 ? dice.Range(-13, -10.7) : dice.Range(13, 22);
            if (!plan.Ground.Taken(x, z, 0.2)) list.Add(new Perch(x, 0.02, z, true));
        }
        return list;
    }

    public void Follow(LaneState state, List<(double X, double Z)> others, Vector3 eye, float dt, float dark, float year)
    {
        var fair = state.Weather is WeatherKind.Clear or WeatherKind.Cloudy;
        _people.Clear();
        foreach (var body in state.Bodies) _people.Add((body.X, body.Z));
        _people.AddRange(others);
        _flock.Step(dt, _people, dark < 0.5f && state.Weather != WeatherKind.Storm);
        var clock = Wind.Time;
        var shown = 0;
        foreach (var bird in _flock.Birds)
        {
            if (bird.Doing == BirdDoing.Away) continue;
            // (A sparrow is a speck past this.)
            if (new Vector3((float)bird.X, (float)bird.Y, (float)bird.Z).DistanceSquaredTo(eye) > 70 * 70) continue;
            var peck = bird.Doing == BirdDoing.Peck ? (float)bird.Bob * 0.85f : (float)bird.Bob * -0.12f;
            var basis = new Basis(Vector3.Up, (float)bird.Yaw) * new Basis(Vector3.Right, peck - (float)bird.Pitch) * Basis.FromScale(Vector3.One * (1.15f + 0.12f * bird.Coat));
            var o = shown++ * 16;
            for (var r = 0; r < 3; r++) (_buffer[o + r * 4], _buffer[o + r * 4 + 1], _buffer[o + r * 4 + 2]) = (basis[0][r], basis[1][r], basis[2][r]);
            (_buffer[o + 3], _buffer[o + 7], _buffer[o + 11]) = ((float)bird.X, (float)bird.Y, (float)bird.Z);
            (_buffer[o + 12], _buffer[o + 13], _buffer[o + 14], _buffer[o + 15]) = ((float)bird.Flap, shown / (float)Flock, bird.Coat / 3f, 0);
        }
        _birdNode.Visible = shown > 0;
        if (shown > 0) { _birds.Buffer = _buffer; _birds.VisibleInstanceCount = shown; _feathers.SetShaderParameter("clock", clock); }
        Show(_butterflies, _wings, (float)FloraSeason.Butterflies(year, dark, fair));
        Show(_fireflies, _glow, (float)FloraSeason.Fireflies(year, dark, fair));

        void Show(MultiMeshInstance3D node, ShaderMaterial material, float about)
        {
            node.Visible = about > 0.01f;
            if (!node.Visible) return;
            material.SetShaderParameter("about", about);
            material.SetShaderParameter("clock", clock);
        }
    }

    // ---- Shapes -----------------------------------------------------------------------------------------------------------

    static ArrayMesh Make(List<Vector3> at, List<Vector3> normal, List<Color>? colour, List<Vector2>? uv, List<int> index, Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normal.ToArray();
        if (colour != null) arrays[(int)Mesh.ArrayType.Color] = colour.ToArray();
        if (uv != null) arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    /// <summary>A bird the size of a thrush, facing +z: a body and head turned on a lathe, a beak, a tail and two wings (red marks how far out).</summary>
    public static ArrayMesh Bird(Material material)
    {
        var at = new List<Vector3>();
        var normal = new List<Vector3>();
        var colour = new List<Color>();
        var index = new List<int>();
        // The body: rings from the tail's root to the brow. (z, height of the middle, radius)
        var rings = new (float Z, float Y, float R)[] { (-0.075f, 0.045f, 0.008f), (-0.045f, 0.045f, 0.024f), (-0.005f, 0.042f, 0.036f), (0.03f, 0.048f, 0.033f), (0.052f, 0.066f, 0.022f), (0.07f, 0.076f, 0.0235f), (0.088f, 0.076f, 0.014f), (0.096f, 0.073f, 0.003f) };
        const int sides = 8;
        for (var i = 0; i < rings.Length; i++)
            for (var k = 0; k <= sides; k++)
            {
                var (sin, cos) = Mathf.SinCos(k * Mathf.Tau / sides);
                at.Add(new Vector3(sin * rings[i].R, rings[i].Y + cos * rings[i].R, rings[i].Z));
                normal.Add(new Vector3(sin, cos, 0));
                colour.Add(new Color(0, cos > 0.1f ? 0 : 0.4f, 0));
            }
        for (var i = 0; i + 1 < rings.Length; i++)
            for (var k = 0; k < sides; k++)
            {
                int a = i * (sides + 1) + k, b = a + sides + 1;
                foreach (var v in new[] { a, a + 1, b, a + 1, b + 1, b }) index.Add(v);
            }
        void Fan(Color c, Vector3 n, params (Vector3 At, float Out)[] points)
        {
            var first = at.Count;
            foreach (var (p, o) in points) { at.Add(p); normal.Add(n); colour.Add(c with { R = o }); }
            for (var i = 1; i + 1 < points.Length; i++) { index.Add(first); index.Add(first + i); index.Add(first + i + 1); }
        }
        Fan(new Color(0, 0.8f, 0), Vector3.Up, (new(-0.007f, 0.047f, -0.06f), 0), (new(0.007f, 0.047f, -0.06f), 0), (new(0.019f, 0.036f, -0.135f), 0), (new(-0.019f, 0.036f, -0.135f), 0));
        Fan(new Color(0, 1, 0), Vector3.Up, (new(-0.006f, 0.076f, 0.09f), 0), (new(0.006f, 0.076f, 0.09f), 0), (new(0, 0.072f, 0.116f), 0));
        foreach (var x in new[] { -0.01f, 0.01f }) Fan(new Color(0, 1, 0), Vector3.Right, (new(x, 0.012f, 0.002f), 0), (new(x, 0.012f, 0.007f), 0), (new(x, -0.012f, 0.008f), 0), (new(x, -0.012f, 0.004f), 0));
        foreach (var s in new[] { -1f, 1f })
            Fan(new Color(0, 0.8f, 0), Vector3.Up, (new(s * 0.022f, 0.056f, 0.032f), 0.01f), (new(s * 0.022f, 0.052f, -0.03f), 0.01f), (new(s * 0.075f, 0.052f, -0.034f), 0.5f), (new(s * 0.135f, 0.054f, -0.03f), 1), (new(s * 0.10f, 0.056f, 0.022f), 0.7f), (new(s * 0.06f, 0.058f, 0.036f), 0.35f));
        return Make(at, normal, colour, null, index, material);
    }

    public static ArrayMesh Wings(Material material)
    {
        var at = new List<Vector3>();
        var normal = new List<Vector3>();
        var uv = new List<Vector2>();
        var index = new List<int>();
        foreach (var s in new[] { -1f, 1f })
        {
            var first = at.Count;
            foreach (var (x, y) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 1f) })
            {
                at.Add(new Vector3(s * x * 0.042f, 0, (y - 0.5f) * 0.066f));
                normal.Add(Vector3.Up);
                uv.Add(new Vector2(x, y));
            }
            foreach (var k in new[] { 0, 1, 2, 0, 2, 3 }) index.Add(first + k);
        }
        return Make(at, normal, null, uv, index, material);
    }

    static ArrayMesh Quad(Material material)
    {
        const float r = 0.11f;
        return Make(new() { new(-r, -r, 0), new(r, -r, 0), new(r, r, 0), new(-r, r, 0) }, new() { Vector3.Back, Vector3.Back, Vector3.Back, Vector3.Back }, null,
            new() { new(0, 0), new(1, 0), new(1, 1), new(0, 1) }, new() { 0, 1, 2, 0, 2, 3 }, material);
    }
}
