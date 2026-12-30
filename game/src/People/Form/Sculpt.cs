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
        if (from.Length == 1) Add(own, much, positions, joints);
        else for (int i = 0; i < Parts.Length && i < from.Length; i++) AddPart(from[i], i, Parts[i] == "mouth" ? 1 - 0.8 * young : much, positions, joints);
    }

    /// <summary>
    /// The blink, worked out on this person's own eyes: a lid is a visor over a ball. Its edge is turned about the ball's middle
    /// down to a little above the lower lid's, the skin over it follows less and less up to the brow, and the lower lid rises to meet it.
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
                float ends = Ease(-0.12f, 0.02f, t) * (1 - Ease(0.98f, 1.12f, t)), open = MathF.Max(0, top - foot), a = Angle(p.Y, p.Z), meet = foot + open * 0.14f;
                float turn = a > (top + foot) / 2 ? -(top - meet) * (1 - Ease(0.06f, 0.40f, a - top)) * (1 - Ease(0.0026f, 0.0060f, p.Y - (c.Y + r * MathF.Sin(top)))) : (meet - foot) * (1 - Ease(0, 0.35f, foot - a));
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
