using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.People.LookData;

namespace Hearth.MotionTool;

/// <summary>One mesh of a mannequin as it stands this frame (world metres).</summary>
public sealed class Skinned
{
    public required string Name;
    public required Vector3[] Rest, RestNormals;
    public required int[] Index, Bones;
    public required float[] Weights;
    public required Rgb[] Colour;
    public required Vector3[] At, Normal;
    public bool TwoSided;
    /// <summary>Per vertex (the body): drawn at all.</summary>
    public bool[]? Shown;
    public bool IsBody => Name == "body";
    public bool IsHair => Name is "hair" or "locks";
}

/// <summary>A dressed person skinned on the CPU, driven by the same puppet as in the game.</summary>
public sealed class Mannequin
{
    public readonly FigureParts Parts;
    public readonly Puppet Puppet = new();
    public readonly List<Skinned> Meshes = new();
    readonly ExtraPose _extra;
    readonly List<Swing> _swings = new();
    readonly Transform3D[] _skin;
    readonly Vector3[] _rest;
    public IReadOnlyList<Swing> Swings => _swings;
    public float Scale => Parts.Person.Plan.Marks.Scale;

    public Mannequin(Appearance look, int seed = 7) : this(FigureParts.Of(look).Dress(), seed) { }

    public Mannequin(FigureParts parts, int seed = 7)
    {
        Parts = parts;
        var look = parts.Person.Look;
        var plan = Parts.Person.Plan;
        Puppet.Wear(Parts.Posing, plan, new Animator(Parts.Posing, plan, seed));
        var extra = Parts.ExtraBones();
        _extra = new ExtraPose(extra, plan.Joints);
        _swings.AddRange(Parts.Outfit.Swings);
        if (Parts.Hair is not null) _swings.AddRange(Parts.Hair.Swings);
        _skin = new Transform3D[Bone.Count + extra.Count];
        _rest = new Vector3[_skin.Length];
        for (int b = 0; b < Bone.Count; b++) _rest[b] = plan.Joints[b];
        for (int b = 0; b < extra.Count; b++) _rest[Bone.Count + b] = extra[b].Rest;

        var asset = Parts.Person.Human.Asset;
        var P = Parts.Person.Human.Positions; var N = Parts.Person.Human.Normals!;
        int n = asset.Welded;
        var verts = new Vector3[n]; var normals = new Vector3[n]; var bones = new int[n * 4]; var weights = new float[n * 4];
        for (int v = 0; v < n; v++)
        {
            verts[v] = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            normals[v] = new Vector3(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]);
            for (int k = 0; k < 4; k++) { bones[v * 4 + k] = asset.SkinIndex[v * 4 + k]; weights[v * 4 + k] = asset.SkinWeight[v * 4 + k] / 255f; }
            HalfJoints.Share(bones, weights, v * 4);
        }
        var index = new List<int>(); var shown = new bool[n];
        for (int t = 0; t < asset.Index.Length / 3; t++)
        {
            if (!Parts.Shows(t)) continue;
            int a = asset.Remap[asset.Index[t * 3]], b = asset.Remap[asset.Index[t * 3 + 1]], c = asset.Remap[asset.Index[t * 3 + 2]];
            index.Add(a); index.Add(c); index.Add(b);
            shown[a] = shown[b] = shown[c] = true;
        }
        var skin = new Rgb[n]; Array.Fill(skin, LookPalette.Skin(look.Skin, look.LipColor, 0, look.Feminine, 0).Skin);
        Add("body", verts, normals, index.ToArray(), bones, weights, skin).Shown = shown;
        var cloth = LookPalette.Cloth(look.Top, look.Bottom, look.TopAccent);
        var hairC = LookPalette.Hair(look.HairColor);
        foreach (var piece in Parts.Pieces())
        {
            var d = piece.Data!;
            var c = new Rgb[d.Verts.Length];
            for (int v = 0; v < c.Length; v++)
                c[v] = piece.Name is "hair" or "locks" ? hairC * (2 * d.Colors![v].R)
                    : d.Colors is null ? new Rgb(0.5f, 0.5f, 0.52f)
                    : new PaintInk(new Rgb(d.Colors[v].R, d.Colors[v].G, d.Colors[v].B), d.Inks is null ? 0 : d.Inks[v * 4], d.Inks is null ? 0 : d.Inks[v * 4 + 1], d.Inks is null ? 0 : d.Inks[v * 4 + 2]).Eval(cloth);
            Add(piece.Name, d.Verts, d.Normals, d.Index, d.Bones, d.Weights, c).TwoSided = true;
        }
    }

    Skinned Add(string name, Vector3[] verts, Vector3[] normals, int[] index, int[] bones, float[] weights, Rgb[] colour)
    {
        var s = new Skinned { Name = name, Rest = verts, RestNormals = normals, Index = index, Bones = bones, Weights = weights, Colour = colour, At = new Vector3[verts.Length], Normal = new Vector3[verts.Length] };
        Meshes.Add(s);
        return s;
    }

    /// <summary>One frame of the script at time <paramref name="t"/>, <paramref name="dt"/> after the last.</summary>
    public void Step(MotionScript script, float t, float dt)
    {
        StepBody(script, t, dt);
        StepSwing(script, dt);
    }

    /// <summary>What the scripts have allocated so far (bytes).</summary>
    public long Scripted;

    public void StepSwing(MotionScript script, float dt) => Swing(dt, script.Wind);

    public void StepBody(MotionScript script, float t, float dt)
    {
        Puppet.SeatHeight = script.Seat ?? 0.46f;
        Puppet.BedHeight = script.Bed ?? 0.5f;
        Puppet.Ground = script.Ground ?? ((_, _) => 0);
        // (What the script itself makes is not the person's.)
        long a = GC.GetAllocatedBytesForCurrentThread();
        script.Drive(Puppet, t);
        Scripted += GC.GetAllocatedBytesForCurrentThread() - a;
        Puppet.Step(dt);
    }

    /// <summary>The cloth and hair alone, on the body as it stands, that near the eye.</summary>
    public void Sway(float dt, Vector3 wind, float near = 1)
    {
        _extra.Body(Puppet.Posing.Frames());
        foreach (var s in _swings) s.Tick(dt, _extra, Puppet.Around(wind, near));
    }

    void Swing(float dt, Vector3 wind)
    {
        _extra.Body(Puppet.Posing.Frames());
        foreach (var s in _swings) s.Tick(dt, _extra, Puppet.Around(wind));
    }

    /// <summary>Skin every mesh to this frame's bones.</summary>
    public void Skin()
    {
        // (Also when only the body was stepped.)
        _extra.Body(Puppet.Posing.Frames());
        var world = Puppet.Skeleton;
        for (int b = 0; b < _skin.Length; b++) _skin[b] = world * _extra.Global(b) * new Transform3D(Basis.Identity, -_rest[b]);
        foreach (var m in Meshes)
            Parallel.For(0, (m.Rest.Length + 2047) / 2048, chunk =>
            {
                for (int v = chunk * 2048; v < Math.Min(m.Rest.Length, (chunk + 1) * 2048); v++)
                {
                    Vector3 p = Vector3.Zero, q = Vector3.Zero;
                    for (int k = 0; k < 4; k++)
                    {
                        float w = m.Weights[v * 4 + k];
                        if (w <= 0) continue;
                        ref var t = ref _skin[m.Bones[v * 4 + k]];
                        p += t * m.Rest[v] * w;
                        q += t.Basis * m.RestNormals[v] * w;
                    }
                    m.At[v] = p; m.Normal[v] = q.Normalized();
                }
            });
    }

    /// <summary>Skin the bodies' rest (for what covers what).</summary>
    public void SkinRest()
    {
        foreach (var m in Meshes) for (int v = 0; v < m.Rest.Length; v++) { m.At[v] = m.Rest[v] * Scale; m.Normal[v] = m.RestNormals[v]; }
    }
}
