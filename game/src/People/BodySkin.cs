using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.People;

/// <summary>
/// Where a body's own skin is, coarsely, for another body to lie against: how far the front and the back of the trunk (and the thighs)
/// come at each height and distance from the middle line, how wide the head is at each height and depth, and some points of each to try
/// on somebody else. In body metres, at rest: a point of the world is asked through the bone that carries that part (<see cref="Touch"/>).
/// </summary>
public sealed class BodySkin
{
    const float Dx = 0.03f, Dy = 0.03f, Dh = 0.02f;
    const int Cols = 9;
    const float Df = 0.008f; const int Fx = 33;
    readonly int _rows, _hy, _hz, _fy;
    readonly float _y0, _headY, _headZ;
    readonly float[] _front, _back, _side, _half, _top, _face;
    readonly BodyPlan _plan;
    /// <summary>Points of the front of the trunk and of the head's skin.</summary>
    public readonly Vector3[] Chest, Head;
    /// <summary>Half the head's width, the hair left out.</summary>
    public readonly float HeadHalf;

    public BodySkin(float[] P, byte[] major, BodyPlan plan)
    {
        _plan = plan; var m = plan.Marks; int n = P.Length / 3;
        _y0 = m.Knee.Y; _rows = (int)MathF.Ceiling((m.ShoulderY + 0.02f - _y0) / Dy) + 1;
        _front = new float[_rows * Cols]; _back = new float[_rows * Cols]; Array.Fill(_front, float.NaN); Array.Fill(_back, float.NaN);
        _headY = m.HeadPivot.Y - 0.04f; _headZ = plan.Joints[Bone.Head].Z - 0.16f; _hy = (int)MathF.Ceiling((m.Crown - _headY) / Dh) + 2; _hz = 19; _side = new float[_hy * _hz]; Array.Fill(_side, float.NaN);
        _fy = (int)MathF.Ceiling((m.Crown - _headY) / Df) + 2; _face = new float[_fy * Fx]; Array.Fill(_face, float.NaN);
        _half = new float[_rows]; _top = new float[Cols]; Array.Fill(_half, float.NaN); Array.Fill(_top, float.NaN);
        var head = new Dictionary<(int, int, int), Vector3>();
        static void Put(float[] into, int at, float v, float sign) { if (float.IsNaN(into[at]) || v * sign > into[at] * sign) into[at] = v; }
        for (int v = 0; v < n; v++)
        {
            float x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2]; int b = major[v];
            if (b == Bone.Head)
            {
                float fy = (y - _headY) / Dh, fz = (z - _headZ) / Dh;
                foreach (int j in new[] { (int)MathF.Floor(fy), (int)MathF.Floor(fy) + 1 }) foreach (int k in new[] { (int)MathF.Floor(fz), (int)MathF.Floor(fz) + 1 }) if (j >= 0 && j < _hy && k >= 0 && k < _hz) Put(_side, j * _hz + k, MathF.Abs(x), 1);
                if (z > plan.Joints[Bone.Head].Z + 0.02f)
                {
                    float ey = (y - _headY) / Df, ex = x / Df + Fx / 2;
                    foreach (int j in new[] { (int)MathF.Floor(ey), (int)MathF.Floor(ey) + 1 }) foreach (int k in new[] { (int)MathF.Floor(ex), (int)MathF.Floor(ex) + 1 }) if (j >= 0 && j < _fy && k >= 0 && k < Fx) Put(_face, j * Fx + k, z, 1);
                }
                HeadHalf = MathF.Max(HeadHalf, z > plan.Joints[Bone.Head].Z + 0.02f ? MathF.Abs(x) : 0);
                float cell = z > plan.Joints[Bone.Head].Z + 0.06f ? 0.009f : 0.016f; // (closer on the face)
                head[((int)MathF.Floor(x / cell), (int)MathF.Floor(y / cell), (int)MathF.Floor(z / cell) + (cell < 0.01f ? 1000 : 0))] = new Vector3(x, y, z);
                continue;
            }
            if (b is Bone.Chest or Bone.Neck or Bone.ArmL or Bone.ArmR && MathF.Abs(z - m.Shoulder.Z) < 0.045f && y < m.ShoulderY + 0.09f)
            { float tx = MathF.Abs(x) / Dx; foreach (int k in new[] { (int)MathF.Floor(tx), (int)MathF.Floor(tx) + 1 }) if (k < Cols) Put(_top, k, y, 1); }
            if (b is not (Bone.Hips or Bone.Spine or Bone.Chest or Bone.LegL or Bone.LegR) || MathF.Abs(x) > MathF.Max(m.ChestHalf, m.SeatHalf) + 0.01f) continue;
            float gx = MathF.Abs(x) / Dx, gy = (y - _y0) / Dy;
            foreach (int j in new[] { (int)MathF.Floor(gy), (int)MathF.Floor(gy) + 1 }) if (j >= 0 && j < _rows) Put(_half, j, MathF.Abs(x), 1);
            foreach (int j in new[] { (int)MathF.Floor(gy), (int)MathF.Floor(gy) + 1 }) foreach (int k in new[] { (int)MathF.Floor(gx), (int)MathF.Floor(gx) + 1 })
                if (j >= 0 && j < _rows && k < Cols) { Put(_front, j * Cols + k, z, 1); Put(_back, j * Cols + k, z, -1); }
        }
        Head = [.. head.Values];
        var chest = new List<Vector3>();
        for (int j = 0; j < _rows; j++) for (int k = 0; k < Cols; k++) if (!float.IsNaN(_front[j * Cols + k])) { var p = new Vector3(k * Dx, _y0 + j * Dy, _front[j * Cols + k]); chest.Add(p); if (k > 0) chest.Add(new Vector3(-p.X, p.Y, p.Z)); }
        Chest = [.. chest];
    }

    static float Read(float[] of, int rows, int cols, float r, float c)
    {
        if (r < 0 || c < 0 || r > rows - 1 || c > cols - 1) return float.NaN;
        int j = Math.Min(rows - 2, (int)r), k = Math.Min(cols - 2, (int)c); float u = r - j, v = c - k, sum = 0, w = 0;
        // (Asked some thousands of times a frame in an embrace: nothing is made here.)
        for (int i = 0; i < 4; i++)
        {
            float much = (i < 2 ? 1 - u : u) * (i % 2 == 0 ? 1 - v : v), z = of[(j + i / 2) * cols + k + i % 2];
            if (much > 0 && !float.IsNaN(z)) { sum += z * much; w += much; }
        }
        return w > 0.3f ? sum / w : float.NaN;
    }

    /// <summary>The skin's depth in front of or behind the middle at a height (NaN: no trunk there).</summary>
    public float Front(float x, float y) => Read(_front, _rows, Cols, (y - _y0) / Dy, MathF.Abs(x) / Dx);
    public float Back(float x, float y) => Read(_back, _rows, Cols, (y - _y0) / Dy, MathF.Abs(x) / Dx);
    public float Side(float y, float z) => Read(_side, _hy, _hz, (y - _headY) / Dh, (z - _headZ) / Dh);

    static float Read(float[] of, float at) { int i = Math.Clamp((int)at, 0, of.Length - 2); float t = Math.Clamp(at - i, 0, 1); return float.IsNaN(of[i]) ? of[i + 1] : float.IsNaN(of[i + 1]) ? of[i] : of[i] + (of[i + 1] - of[i]) * t; }
    /// <summary>Half the trunk's width at a height; how high the shoulder is at a distance from the middle.</summary>
    public float Half(float y) => Read(_half, (y - _y0) / Dy);
    public float Top(float x) => Read(_top, MathF.Abs(x) / Dx);

    /// <summary>The place on the back at <paramref name="x"/> across and <paramref name="y"/> up, and which way is out there.</summary>
    public (Vector3 At, Vector3 Out) OnBack(float x, float y)
    {
        float z = Back(x, y); if (float.IsNaN(z)) return (new Vector3(x, y, -_plan.Marks.ChestBack), new Vector3(0, 0, -1));
        const float e = 0.035f; float Or(float v) => float.IsNaN(v) ? z : v;
        var slope = new Vector3((Or(Back(x + e, y)) - Or(Back(x - e, y))) / (2 * e), (Or(Back(x, y + e)) - Or(Back(x, y - e))) / (2 * e), -1);
        return (new Vector3(x, y, z), slope.Normalized());
    }

    /// <summary>The bone that carries the trunk at a height (the thighs by their side).</summary>
    public int BoneAt(Vector3 p) => p.Y >= _plan.Joints[Bone.Chest].Y ? Bone.Chest : p.Y >= _plan.Joints[Bone.Spine].Y ? Bone.Spine : p.Y >= _plan.Marks.CrotchY + 0.03f ? Bone.Hips : p.X >= 0 ? Bone.LegL : Bone.LegR;

    static readonly int[] Trunk = [Bone.Chest, Bone.Spine, Bone.Hips, Bone.LegL, Bone.LegR];

    /// <summary>How far the nearest of <paramref name="points"/> (of the world) is before the front of this trunk (metres; below 0: in it), as it is posed.</summary>
    public float Before(ReadOnlySpan<Vector3> points, Transform3D[] frames, Transform3D skeleton)
    {
        Span<Transform3D> back = stackalloc Transform3D[Trunk.Length]; float least = float.PositiveInfinity, scale = skeleton.Basis.Scale.X;
        for (int i = 0; i < Trunk.Length; i++) back[i] = (skeleton * frames[Trunk[i]]).AffineInverse();
        foreach (var p in points)
            for (int i = 0; i < Trunk.Length; i++)
            {
                var l = back[i] * p + _plan.Joints[Trunk[i]]; if (BoneAt(l) != Trunk[i]) continue;
                float z = Front(l.X, l.Y); if (!float.IsNaN(z)) least = MathF.Min(least, (l.Z - z) * scale);
            }
        return least;
    }

    /// <summary>How far forward the face is at a place (body metres at rest; NaN: none there).</summary>
    public float Face(float x, float y) => Read(_face, _fy, Fx, (y - _headY) / Df, x / Df + Fx / 2);

    /// <summary>How far the nearest of <paramref name="points"/> is before this face, as it is held (metres; below 0: in it).</summary>
    public float Ahead(ReadOnlySpan<Vector3> points, Transform3D[] frames, Transform3D skeleton)
    {
        var back = (skeleton * frames[Bone.Head]).AffineInverse(); float least = float.PositiveInfinity, scale = skeleton.Basis.Scale.X;
        foreach (var p in points) { var l = back * p + _plan.Joints[Bone.Head]; if (l.Z < _plan.Joints[Bone.Head].Z) continue; float z = Read(_face, _fy, Fx, (l.Y - _headY) / Df, l.X / Df + Fx / 2); if (!float.IsNaN(z)) least = MathF.Min(least, (l.Z - z) * scale); }
        return least;
    }

    /// <summary>How far the nearest of <paramref name="points"/> is beside this head, on its <paramref name="side"/> (1: its own left).</summary>
    public float Beside(ReadOnlySpan<Vector3> points, Transform3D[] frames, Transform3D skeleton, float side)
    {
        var back = (skeleton * frames[Bone.Head]).AffineInverse(); float least = float.PositiveInfinity, scale = skeleton.Basis.Scale.X;
        foreach (var p in points) { var l = back * p + _plan.Joints[Bone.Head]; float x = Side(l.Y, l.Z); if (!float.IsNaN(x)) least = MathF.Min(least, (l.X * side - x) * scale); }
        return least;
    }
}
