using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.People;

/// <summary>
/// Where someone lies on a bed, measured from the bed as it is drawn: beds differ by a third of a metre
/// in height, are turned any way, and some have two pillows. Found by looking straight down on the mesh:
/// the long way is the bed's, the end with the headboard its head, the top that of the middle (duvet and
/// all), and the side the one with a pillow to lie on. Metres, in the world.
/// </summary>
public readonly record struct BedShape(
    /// <summary>The height of what the back rests on, and of the pillow under the head.</summary>
    float Top, float Pillow,
    /// <summary>On the line the body lies along, just clear of the headboard; and how long the bed is from there.</summary>
    Vector2 Head, float Length,
    /// <summary>The way the feet point (a figure's yaw).</summary>
    float Yaw)
{
    /// <summary>The side of who lies there the rest of the bed is on: 1 their left, -1 their right.</summary>
    public int Toward { get; init; } = 1;

    /// <summary>Where the figure stands (its hips) to lie with its crown just clear of the headboard. <paramref name="crown"/>: from its hips to its crown.</summary>
    public Vector2 Lie(float crown) => Head + new Vector2(MathF.Sin(Yaw), MathF.Cos(Yaw)) * (crown + Clear);
    /// <summary>From the headboard to the crown.</summary>
    public const float Clear = 0.03f;

    const float Cell = 0.03f;
    /// <summary>From the edge of the bed to the middle of who lies in it, at least.</summary>
    const float Room = 0.28f;

    /// <summary>
    /// Measure a bed from its triangles (world, three points each). <paramref name="turn"/>: the yaw its sides lie along.
    /// Null when it is nothing to lie on.
    /// </summary>
    public static BedShape? Of(IReadOnlyList<Vector3> faces, float turn)
    {
        if (faces.Count < 3) return null;
        // The bed's own frame: x across it, z along it.
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        Vector3 In(Vector3 p) => new(p.X * cos - p.Z * sin, p.Y, p.X * sin + p.Z * cos);
        var min = new Vector3(1e9f, 1e9f, 1e9f); var max = -min;
        foreach (var f in faces) { var p = In(f); min = min.Min(p); max = max.Max(p); }
        bool across = max.X - min.X > max.Z - min.Z;
        Vector3 Bed(Vector3 p) { p = In(p); return across ? new Vector3(-p.Z, p.Y, p.X) : p; }
        if (across) (min, max) = (new Vector3(-max.Z, min.Y, min.X), new Vector3(-min.Z, max.Y, max.X));
        int w = (int)MathF.Ceiling((max.X - min.X) / Cell), l = (int)MathF.Ceiling((max.Z - min.Z) / Cell);
        if (w < 12 || l < 30 || w > 200 || l > 200) return null;

        var high = new float[w * l];
        Array.Fill(high, min.Y);
        for (int t = 0; t + 2 < faces.Count; t += 3)
        {
            Vector3 a = Bed(faces[t]), b = Bed(faces[t + 1]), c = Bed(faces[t + 2]);
            float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
            if (MathF.Abs(area) < 1e-9f) continue;
            int x0 = Math.Max(0, (int)((MathF.Min(a.X, MathF.Min(b.X, c.X)) - min.X) / Cell - 0.5f)), x1 = Math.Min(w - 1, (int)((MathF.Max(a.X, MathF.Max(b.X, c.X)) - min.X) / Cell));
            int z0 = Math.Max(0, (int)((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - min.Z) / Cell - 0.5f)), z1 = Math.Min(l - 1, (int)((MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - min.Z) / Cell));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = min.X + (x + 0.5f) * Cell, pz = min.Z + (z + 0.5f) * Cell;
                    float u = ((px - a.X) * (c.Z - a.Z) - (c.X - a.X) * (pz - a.Z)) / area, v = ((b.X - a.X) * (pz - a.Z) - (px - a.X) * (b.Z - a.Z)) / area;
                    if (u < 0 || v < 0 || u + v > 1) continue;
                    high[z * w + x] = MathF.Max(high[z * w + x], a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y));
                }
        }

        // The top: the middle of the bed.
        var some = new List<float>();
        float Middle(int xa, int xb, int za, int zb)
        {
            some.Clear();
            for (int z = Math.Max(0, za); z < Math.Min(l, zb); z++) for (int x = Math.Max(0, xa); x < Math.Min(w, xb); x++) some.Add(high[z * w + x]);
            if (some.Count == 0) return min.Y;
            some.Sort();
            return some[some.Count / 2];
        }
        float top = Middle(w / 4, w - w / 4, l * 2 / 5, l * 7 / 10);
        // The boards at the ends stand over it; the higher is the head's. (No boards: the higher end, which has the pillows.)
        float Tall(int za, int zb) { float most = min.Y; for (int z = za; z < zb; z++) for (int x = 0; x < w; x++) most = MathF.Max(most, high[z * w + x]); return most; }
        int end = l / 5;
        bool far = Tall(l - end, l) > Tall(0, end) + 0.02f;
        int Row(int fromHead) => far ? l - 1 - fromHead : fromHead;
        int first = 0, last = l - 1;
        bool Board(int row) => MathF.Abs(Middle(w / 4, w - w / 4, Row(row), Row(row) + 1) - top) > 0.22f;
        for (int row = 0; row < l / 4; row++) if (Board(row)) first = row + 1;
        for (int row = l - 1; row > l * 3 / 4; row--) if (Board(row)) last = row - 1;

        // The side: the middle, unless the pillow is well higher to one side of it (the bed has two).
        int pz0 = first + (int)(0.12f / Cell), pz1 = first + (int)(0.36f / Cell), half = (int)(0.07f / Cell);
        float Soft(int x) => Middle(x - half, x + half + 1, Math.Min(Row(pz0), Row(pz1)), Math.Max(Row(pz0), Row(pz1)) + 1);
        int mid = w / 2, best = mid;
        float pillow = Soft(mid);
        for (int x = mid + 1; x < w - half; x++)
            if (Soft(x) is var s && s > pillow + 0.012f) { pillow = s; best = x; }
        if (best != mid)
        {
            // (The middle of that pillow, but not over the bed's edge.)
            int from = best, to = best;
            while (from > mid && Soft(from - 1) > pillow - 0.03f) from--;
            while (to + 1 < w - half && Soft(to + 1) > pillow - 0.03f) to++;
            best = Math.Clamp((from + to) / 2, mid, Math.Max(mid, w - (int)(Room / Cell)));
            pillow = Soft(best);
        }

        Vector2 World(float x, float z)
        {
            if (across) (x, z) = (z, -x);
            return new Vector2(x * cos + z * sin, -x * sin + z * cos);
        }
        float at = min.X + (best + 0.5f) * Cell;
        float head = far ? max.Z - first * Cell : min.Z + first * Cell;
        var way = World(0, far ? -1 : 1);
        return new BedShape(top, MathF.Max(pillow, top - 0.1f), World(at, head), (last - first + 1) * Cell, MathF.Atan2(way.X, way.Y))
        {
            // (Their left is a quarter turn from the way their feet point; the middle is at a lower x than they are, if anywhere.)
            Toward = best > mid && !far ? -1 : 1,
        };
    }
}
