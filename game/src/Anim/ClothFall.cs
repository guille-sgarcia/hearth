using System;
using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>
/// How a tube of cloth (a skirt) lies on a person lying down, one slice across the body at a time: over
/// the legs, sagging a little between them, down from the outer thigh to the bed, and back flat under the
/// legs. The cloth keeps its length round the slice; what is over spreads out on the bed. Godot-free.
/// </summary>
public static class ClothFall
{
    /// <summary>How far the cloth keeps taut between the thighs (1: straight across from one to the other).</summary>
    public const float Taut = 0.7f;
    /// <summary>The slope at which cloth going round the outer thigh leaves it and hangs free.</summary>
    const float Leaves = 2.2f;
    /// <summary>How far past the thigh spare cloth spreads on the bed, metres; more than this gathers.</summary>
    public const float MostSpread = 0.05f;

    /// <summary>
    /// Half the slice, from the middle of the front, over the leg, down to the bed and back under to the
    /// middle: <paramref name="count"/> points evenly spaced along the cloth. <paramref name="top"/> is the
    /// body's height at each <paramref name="cell"/> out from the middle (at or below <paramref name="bed"/>
    /// where there is no body); <paramref name="length"/> is the cloth's own length round this half;
    /// <paramref name="clear"/> how far it stands off the skin.
    /// </summary>
    public static (float X, float Z)[] Slice(ReadOnlySpan<float> top, float cell, float bed, float length, float clear, int count)
    {
        int outer = -1;
        for (int i = 0; i < top.Length; i++) if (top[i] > bed + 0.008f) outer = i;
        float lie = bed + 0.003f;
        var line = new List<(float X, float Z)>();
        float x0 = 0, z0 = lie, slope = -Leaves, least = 0;
        if (outer >= 0)
        {
            // The cloth's height over the legs: between the body's own top and the taut line across it.
            var hull = Hull(top[..(outer + 1)]);
            int leave = outer;
            float Height(int i, ReadOnlySpan<float> t) => MathF.Max(t[i], Lerp(MathF.Max(t[i], bed), hull[i], Taut)) + clear;
            for (int i = 1; i <= outer; i++)
            {
                float s = (Height(i, top) - Height(i - 1, top)) / cell;
                if (hull[i] <= top[i] + 1e-4f && s < -Leaves) { leave = i - 1; break; }
            }
            for (int i = 0; i <= leave; i++) line.Add((i * cell, Height(i, top)));
            (x0, z0) = line[^1];
            if (leave > 0) slope = MathF.Min(-0.5f, (z0 - line[^2].Z) / cell);
            slope = MathF.Max(slope, -4);
            least = outer * cell + clear;
        }
        else line.Add((0, lie));
        // Down to the bed along the tangent, then curving out onto it.
        float corner = MathF.Max(least, x0 + MathF.Max(0, z0 - lie) / -slope);
        List<(float X, float Z)> Whole(float end)
        {
            var all = new List<(float X, float Z)>(line);
            const int bends = 14;
            for (int i = 1; i <= bends; i++)
            {
                float t = i / (float)bends, u = 1 - t;
                all.Add((u * u * x0 + 2 * u * t * corner + t * t * end, u * u * z0 + 2 * u * t * lie + t * t * lie));
            }
            all.Add((end - 0.002f, bed + 0.001f));
            all.Add((0, bed + 0.001f));
            return all;
        }
        float lo = corner + 0.003f, hi = corner + MostSpread;
        if (LengthOf(Whole(lo)) < length)
            for (int step = 0; step < 24; step++)
            {
                float mid = (lo + hi) / 2;
                if (LengthOf(Whole(mid)) < length) lo = mid; else hi = mid;
            }
        return Even(Whole(lo), count);
    }

    /// <summary>The upper hull of a symmetric outline given by its half: what a taut cloth over it touches.</summary>
    public static float[] Hull(ReadOnlySpan<float> top)
    {
        int n = top.Length;
        var stack = new List<int>();
        var y = new float[2 * n - 1];
        for (int i = 0; i < y.Length; i++) y[i] = top[Math.Abs(i - (n - 1))];
        for (int i = 0; i < y.Length; i++)
        {
            while (stack.Count >= 2)
            {
                int a = stack[^2], b = stack[^1];
                // (b under the chord from a to i: the cloth passes over it.)
                if ((double)(y[b] - y[a]) * (i - a) <= (double)(y[i] - y[a]) * (b - a)) stack.RemoveAt(stack.Count - 1);
                else break;
            }
            stack.Add(i);
        }
        var output = new float[n];
        int seg = 0;
        for (int i = 0; i < n; i++)
        {
            int at = i + n - 1;
            while (seg < stack.Count - 2 && stack[seg + 1] < at) seg++;
            if (stack.Count == 1) { output[i] = y[at]; continue; }
            int a = stack[seg], b = stack[seg + 1];
            output[i] = Lerp(y[a], y[b], (at - a) / (float)(b - a));
        }
        return output;
    }

    static float Lerp(float a, float b, float t) => a + (b - a) * t;

    public static float LengthOf(IReadOnlyList<(float X, float Z)> line)
    {
        float l = 0;
        for (int i = 1; i < line.Count; i++) l += MathF.Sqrt((line[i].X - line[i - 1].X) * (line[i].X - line[i - 1].X) + (line[i].Z - line[i - 1].Z) * (line[i].Z - line[i - 1].Z));
        return l;
    }

    static (float X, float Z)[] Even(List<(float X, float Z)> line, int count)
    {
        float total = LengthOf(line), done = 0;
        var output = new (float, float)[count];
        int seg = 1;
        for (int i = 0; i < count; i++)
        {
            float want = total * i / (count - 1);
            while (true)
            {
                var (a, b) = (line[seg - 1], line[seg]);
                float l = MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                if (done + l < want && seg < line.Count - 1) { done += l; seg++; continue; }
                float t = l > 1e-9f ? Math.Clamp((want - done) / l, 0, 1) : 0;
                output[i] = (Lerp(a.X, b.X, t), Lerp(a.Z, b.Z, t));
                break;
            }
        }
        return output;
    }

    /// <summary>
    /// The blend shape's normal for a mesh whose shapes are relative: the renderer adds the shape's (unit)
    /// normal to the mesh's own, so the one that lands on <paramref name="want"/> is the mesh's normal
    /// mirrored about it. A normal turned further than a right angle can only be brought part of the way.
    /// </summary>
    public static (float X, float Y, float Z) RelativeNormal((float X, float Y, float Z) own, (float X, float Y, float Z) want)
    {
        float d = own.X * want.X + own.Y * want.Y + own.Z * want.Z;
        if (d <= 0.02f) return want;
        return (2 * d * want.X - own.X, 2 * d * want.Y - own.Y, 2 * d * want.Z - own.Z);
    }
}
