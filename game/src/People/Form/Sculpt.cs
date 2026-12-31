using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Hearth's own heads, sculpted over the MakeHuman base (CC0) by <c>game/tools/faces/sculpt.py</c> and kept in
/// <c>people/heads.bin</c> as how far each welded vertex moves: a woman's, a man's and a small child's, each resident's own
/// character on top of those, eight more for people made and born in play, and the smile. The order of the vertices, the weights and the atlas are the base's, and every
/// slider still adds its own target over them.
/// </summary>
public static class Sculpt
{
    public sealed record Shape(ushort[] Index, short[] Delta, float Scale, float[] Joints);

    static Dictionary<string, Shape>? _shapes;
    /// <summary>The parts a face is put together from; how much of each vertex is each part's (they sum to one), and which part each joint goes with.</summary>
    public static readonly string[] Parts = ["face", "eyes", "nose", "mouth", "jaw"];
    static byte[][] _parts = []; static byte[] _jointPart = [];
    /// <summary>The edges of the two lips where they meet, from one corner to the other.</summary>
    static ushort[] _upper = [], _lower = [];
    static readonly object _lock = new();

    /// <summary>The shapes by name, read once (a file of the project's, or a path of the tools').</summary>
    public static IReadOnlyDictionary<string, Shape> Shapes
    {
        get
        {
            lock (_lock) return _shapes ??= Parse(typeof(Sculpt).Assembly.GetName().Name == "Hearth" ? Godot.FileAccess.GetFileAsBytes("res://people/heads.bin") : File.ReadAllBytes(Path ?? throw new InvalidOperationException("Sculpt.Path is not set")));
        }
    }
    /// <summary>Where the heads are when there is no engine to ask (the tools, the tests).</summary>
    public static string? Path;

    static Dictionary<string, Shape> Parse(byte[] bytes)
    {
        using var r = new BinaryReader(new MemoryStream(bytes));
        if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "HEARTHHD") throw new InvalidDataException("heads.bin: not Hearth's heads");
        int count = r.ReadInt32(), joints = r.ReadInt32();
        var all = new Dictionary<string, Shape>();
        for (int i = 0; i < count; i++)
        {
            string name = Encoding.ASCII.GetString(r.ReadBytes(16)).TrimEnd('\0');
            int n = r.ReadInt32(); float scale = r.ReadSingle();
            var at = new ushort[n]; var by = new short[n * 3]; var j = new float[joints * 3];
            Buffer.BlockCopy(r.ReadBytes(n * 2), 0, at, 0, n * 2); Buffer.BlockCopy(r.ReadBytes(n * 6), 0, by, 0, n * 6); Buffer.BlockCopy(r.ReadBytes(j.Length * 4), 0, j, 0, j.Length * 4);
            all[name] = new Shape(at, by, scale, j);
        }
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "PART") throw new InvalidDataException("heads.bin: no parts");
        int parts = r.ReadInt32(), verts = r.ReadInt32();
        _parts = new byte[parts][]; for (int i = 0; i < parts; i++) _parts[i] = r.ReadBytes(verts);
        _jointPart = r.ReadBytes(joints);
        foreach (bool up in new[] { true, false })
        {
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "LIPS") throw new InvalidDataException("heads.bin: no lips");
            var edge = new ushort[r.ReadInt32()]; Buffer.BlockCopy(r.ReadBytes(edge.Length * 2), 0, edge, 0, edge.Length * 2);
            if (up) _upper = edge; else _lower = edge;
        }
        return all;
    }

    public static void Add(string name, double much, float[] positions, float[]? joints = null)
    {
        if (much == 0 || !Shapes.TryGetValue(name, out var s)) return;
        float k = (float)much * s.Scale;
        for (int e = 0; e < s.Index.Length; e++)
        {
            int v = s.Index[e] * 3, d = e * 3;
            positions[v] += s.Delta[d] * k; positions[v + 1] += s.Delta[d + 1] * k; positions[v + 2] += s.Delta[d + 2] * k;
        }
        if (joints is not null) for (int i = 0; i < joints.Length && i < s.Joints.Length; i++) joints[i] += s.Joints[i] * (float)much;
    }

    /// <summary>One part of a shape only: its nose, say.</summary>
    static void AddPart(string name, int part, double much, float[] positions, float[] joints)
    {
        if (much == 0 || !Shapes.TryGetValue(name, out var s)) return;
        float k = (float)much * s.Scale / 255f; var own = _parts[part];
        for (int e = 0; e < s.Index.Length; e++)
        {
            int at = s.Index[e]; if (own[at] == 0) continue;
            int v = at * 3, d = e * 3; float w = k * own[at];
            positions[v] += s.Delta[d] * w; positions[v + 1] += s.Delta[d + 1] * w; positions[v + 2] += s.Delta[d + 2] * w;
        }
        for (int i = 0; i < joints.Length && i < s.Joints.Length; i++) if (_jointPart[i / 3] == part) joints[i] += s.Joints[i] * (float)much;
    }

    /// <summary>A person's head: the frame's own, a child's by their years, and their own character.</summary>
    public static void Head(Appearance look, float[] positions, float[] joints)
    {
        double male = Growth.Frame(look, HumanLook.FrameGender(look.Frame)), young = Growth.Youth(look);
        Add("woman", 1 - male, positions, joints); Add("man", male, positions, joints);
        // (And at thirteen not all of it is gone.)
        Add("child", young + (1 - young) * Growth.Teen(look), positions, joints);
        // (Whose face, whose eyes, nose, mouth and jaw: one name for all of them, or five.)
        if (look.Text(Hearth.Core.Sim.Look.Heads.KEY) is not { Length: > 0 } own) return;
        var from = own.Split('.'); double much = 1 - 0.55 * young;
        // (A first resident by the later making of their head.)
        if (from.Length == 1) Add(Shapes.ContainsKey(own + "+") ? own + "+" : own, much, positions, joints);
        else for (int i = 0; i < Parts.Length && i < from.Length; i++) AddPart(from[i], i, Parts[i] == "mouth" ? 1 - 0.8 * young : much, positions, joints);
    }

    /// <summary>
    /// A way of smiling: how wide it goes, from what strength of feeling the lips part and over how much more of it, how far they part
    /// at the most, and how much more the one side does than the other.
    /// </summary>
    public sealed record Way(string Name, float Wide, float Onset, float Over, float Open, float Lean)
    {
        /// <summary>How far the lips are parted over a smile this strong (the grin's weight).</summary>
        public float Parted(float smile) { float t = Math.Clamp((smile - Onset) / Over, 0, 1); return Open * t * t * (3 - 2 * t); }
    }
    public static readonly Way[] Ways =
    [
        new("closed", 1.00f, 0.80f, 0.40f, 0.42f, 0),
        new("small", 0.80f, 0.45f, 0.40f, 0.62f, 0),
        new("broad", 1.10f, 0.32f, 0.50f, 1.00f, 0),
        new("lopsided", 0.95f, 0.50f, 0.45f, 0.66f, 0.42f),
    ];
    static readonly Dictionary<string, int> Known = new() { ["mira"] = 2, ["nia"] = 1, ["adele"] = 0, ["maren"] = 3, ["tess"] = 2, ["jonah"] = 3, ["hugo"] = 0, ["ren"] = 1, ["soren"] = 2 };

    /// <summary>How this person smiles: the residents' own, and everyone else's by their face, so always the same.</summary>
    public static Way WayOf(Appearance look)
    {
        var key = look.Text(Hearth.Core.Sim.Look.Heads.KEY) ?? "";
        if (Known.TryGetValue(key, out int known)) return Ways[known];
        uint h = 2166136261; foreach (char c in key) h = (h ^ c) * 16777619;
        h ^= h >> 15; h *= 2246822519; h ^= h >> 13;
        return Ways[h % 4];
    }

    /// <summary>A person's smile at its fullest with the lips together, or what parting them adds to it.</summary>
    public static float[] Smile(ShapedPerson person, bool grin)
    {
        var look = person.Look; var d = new float[person.Human.Positions.Length]; var way = WayOf(look);
        double male = Growth.Frame(look, HumanLook.FrameGender(look.Frame)), much = 1 - 0.28 * Growth.Youth(look);
        Add(grin ? "grinF" : "smileF", (1 - male) * much, d); Add(grin ? "grinM" : "smileM", male * much, d);
        var P = person.Human.Positions; float side = look.Text(Hearth.Core.Sim.Look.Heads.KEY)?.Length % 2 == 0 ? 1 : -1;
        for (int v = 0; v < d.Length; v += 3)
        {
            if (d[v] == 0 && d[v + 1] == 0 && d[v + 2] == 0) continue;
            float t = Math.Clamp(P[v] / 0.024f, -1, 1), one = 1 + side * way.Lean * t * (1.5f - 0.5f * t * t);
            float w = one * (grin ? 1 : way.Wide);
            d[v] *= w; d[v + 1] *= w; d[v + 2] *= w;
        }
        return d;
    }

    /// <summary>
    /// The upper row of teeth, fitted to the person's own mouth: along the inside of the upper lip's edge as it is in their grin, down to
    /// a soft arc a little above the lower one's. Three points a step: gum, middle, edge.
    /// </summary>
    public static (Godot.Vector3[] At, float[] Tooth, float[] Out) Teeth(ShapedPerson person, int steps = 64)
    {
        _ = Shapes;
        var P = person.Human.Positions; var one = Smile(person, false); var two = Smile(person, true); var gain = person.Gain;
        Godot.Vector3[] Edge(ushort[] lip) { var e = new Godot.Vector3[lip.Length]; for (int i = 0; i < e.Length; i++) { int v = lip[i], k = v * 3; e[i] = new(P[k] + (one[k] + two[k]) * gain[v], P[k + 1] + (one[k + 1] + two[k + 1]) * gain[v], P[k + 2] + (one[k + 2] + two[k + 2]) * gain[v]); } Array.Sort(e, (a, b) => a.X.CompareTo(b.X)); return e; }
        var up = Edge(_upper); var low = Edge(_lower);
        static Godot.Vector3 On(Godot.Vector3[] e, float x)
        {
            int i = 1; while (i < e.Length - 1 && e[i].X < x) i++;
            return e[i - 1].Lerp(e[i], Math.Clamp((x - e[i - 1].X) / MathF.Max(1e-6f, e[i].X - e[i - 1].X), 0, 1));
        }
        float x0 = up[0].X, x1 = up[^1].X, mid = (x0 + x1) / 2, half = (x1 - x0) / 2 * 0.92f, front = On(up, mid).Z, back = MathF.Min(On(up, mid - half).Z, On(up, mid + half).Z);
        var at = new Godot.Vector3[(steps + 1) * 3]; var tooth = new float[steps + 1]; var far = new float[steps + 1];
        // (The two in front are the widest, and those at the side stand turned away.)
        for (int i = 0; i <= steps; i++)
        {
            float t = -1 + 2f * i / steps, e = MathF.Abs(t), x = mid + half * t; var u = On(up, x); var l = On(low, x);
            float z = MathF.Min(u.Z, front - (front - back) * MathF.Pow(e, 2.2f)) - 0.0027f - 0.0008f * e * e;
            float n = 4.4f * MathF.Pow(e, 0.90f), gap = MathF.Abs(MathF.Sin(n * MathF.PI)); tooth[i] = gap; far[i] = e;
            float edge = u.Y + (l.Y - u.Y) * 0.80f + 0.0008f * (1 - MathF.Sqrt(gap)) * (1 - e) + (MathF.Floor(n) == 1 ? 0.0005f : 0);
            float gum = u.Y + 0.006f;
            at[i * 3] = new(x, gum, z - 0.0008f); at[i * 3 + 1] = new(x, (gum + edge) / 2, z); at[i * 3 + 2] = new(x, edge, z - 0.0003f);
        }
        return (at, tooth, far);
    }

    /// <summary>
    /// The blink, worked out on this person's own eyes: a lid is a visor over a ball. Its edge is turned about the ball's middle
    /// down to well above the lower lid's, the skin over it follows less and less up to the brow, and the lower lid rises to meet it (where it
    /// stayed below, the shut eye was a disc down to the cheek).
    /// </summary>
    public static float[] Blink(ShapedPerson person)
    {
        var P = person.Human.Positions; var asset = person.Human.Asset; var d = new float[P.Length];
        foreach (int side in new[] { 1, -1 })
        {
            var c = side > 0 ? person.EyeL : person.EyeR; float r = person.EyeRadius;
            var loop = asset.Landmarks[side > 0 ? "eyeLoopL" : "eyeLoopR"];
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = 0, y1 = 0;
            foreach (var v in loop) { float x = P[v * 3]; if (x < x0) { x0 = x; y0 = P[v * 3 + 1]; } if (x > x1) { x1 = x; y1 = P[v * 3 + 1]; } }
            // The two edges as angles over the horizon, across the opening.
            const int Bins = 24; var up = new float[Bins + 1]; var low = new float[Bins + 1]; Array.Fill(up, float.NaN); Array.Fill(low, float.NaN);
            float Angle(float y, float z) => MathF.Atan2(y - c.Y, MathF.Max(1e-4f, z - c.Z));
            foreach (var v in loop)
            {
                float t = (P[v * 3] - x0) / (x1 - x0), line = y0 + (y1 - y0) * t; int b = (int)MathF.Round(t * Bins); float a = Angle(P[v * 3 + 1], P[v * 3 + 2]);
                if (P[v * 3 + 1] >= line) up[b] = float.IsNaN(up[b]) ? a : MathF.Min(up[b], a);
                if (P[v * 3 + 1] <= line) low[b] = float.IsNaN(low[b]) ? a : MathF.Max(low[b], a);
            }
            void Fill(float[] e)
            {
                int last = -1;
                for (int i = 0; i <= Bins; i++)
                {
                    if (float.IsNaN(e[i])) continue;
                    for (int k = last + 1; k < i; k++) e[k] = last < 0 ? e[i] : e[last] + (e[i] - e[last]) * (k - last) / (i - last);
                    last = i;
                }
                for (int k = last + 1; k <= Bins; k++) e[k] = e[Math.Max(0, last)];
                for (int pass = 0; pass < 2; pass++) { var was = (float[])e.Clone(); for (int i = 1; i < Bins; i++) e[i] = (was[i - 1] + 2 * was[i] + was[i + 1]) / 4; }
            }
            Fill(up); Fill(low);
            static float Ease(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
            for (int v = 0; v < asset.Welded; v++)
            {
                var p = new Godot.Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]); var q = p - c; float far = q.Length();
                if (far > r * 2.3f || q.Z < 0) continue;
                float t = (p.X - x0) / (x1 - x0); if (t < -0.12f || t > 1.12f) continue;
                float at = Math.Clamp(t, 0, 1) * Bins; int b = Math.Min(Bins - 1, (int)at); float f = at - b, top = up[b] + (up[b + 1] - up[b]) * f, foot = low[b] + (low[b + 1] - low[b]) * f;
                float ends = Ease(-0.12f, 0.02f, t) * (1 - Ease(0.98f, 1.12f, t)), open = MathF.Max(0, top - foot), a = Angle(p.Y, p.Z), meet = foot + open * 0.30f;
                float turn = a > (top + foot) / 2 ? -(top - meet) * (1 - Ease(0.06f, 0.40f, a - top)) * (1 - Ease(0.0018f, 0.0048f, p.Y - (c.Y + r * MathF.Sin(top)))) : (meet - foot) * (1 - Ease(0, 0.35f, foot - a));
                turn *= ends * (1 - Ease(r * 1.3f, r * 1.8f, far));
                if (turn == 0) continue;
                float s = MathF.Sin(turn), k = MathF.Cos(turn); var moved = new Godot.Vector3(q.X, q.Y * k + q.Z * s, q.Z * k - q.Y * s);
                // (Never into the ball: over its middle the cornea stands a little proud.)
                float least = r * 1.045f + 0.0004f, l = moved.Length(); if (l < least && far >= r * 0.97f) moved *= least / l;
                d[v * 3] = moved.X - q.X; d[v * 3 + 1] = moved.Y - q.Y; d[v * 3 + 2] = moved.Z - q.Z;
            }
        }
        return d;
    }
}
