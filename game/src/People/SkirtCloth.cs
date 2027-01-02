using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Num = System.Numerics;

namespace Hearth.People;

/// <summary>
/// A skirt's cloth, from the hips down: a grid of points round the body (<see cref="Columns"/> by its
/// rows), the top row sewn to the body, the rest a <see cref="ClothSolver"/>. Each point is a bone of
/// the skeleton, in order row by row from the top, column by column from the front toward the figure's
/// left; it has no parent and is placed in skeleton space, turned with the cloth's own surface there.
/// The mesh below the top row is skinned to the four points round each vertex; above it, to the body.
/// </summary>
public sealed class SkirtCloth : Swing
{
    public const int Columns = 14;

    readonly int _first, _rows;
    readonly Vector3[] _rest, _joints;
    readonly int[] _bones;
    readonly float[] _weights;
    /// <summary>The leg's bone at each point's height and the way out from it, at rest; the leg it goes by (null bone: both).</summary>
    readonly Vector3[] _fence, _out;
    readonly int[] _by;
    readonly ClothSolver _cloth;
    readonly BodyShell _shell;
    readonly Transform3D[] _world = new Transform3D[Bone.Count];
    readonly Transform3D[] _skin = new Transform3D[Bone.Count];
    readonly Num.Quaternion[] _cut;
    readonly float _top, _hem, _side, _deep;

    public int Rows => _rows;
    public ClothSolver Solver => _cloth;

    /// <param name="first">The first of its bones.</param>
    /// <param name="surface">How far out the cloth lies from the body's axis at a height, along a level direction (body metres).</param>
    /// <param name="weigh">The body's own weights near a point (the row sewn to it).</param>
    /// <param name="give">How much longer its front may lie over a lap than it hangs, as a share.</param>
    public SkirtCloth(ShapedPerson person, int first, int rows, float side, float deep, float top, float hem, Func<Vector3, Vector3, float> surface, Action<Vector3, int[], float[], int> weigh, float give = 0)
    {
        _first = first; _rows = rows; _top = top; _hem = hem; _side = side; _deep = deep;
        _joints = person.Plan.Joints;
        int n = Columns * rows;
        _rest = new Vector3[n]; _bones = new int[n * 4]; _weights = new float[n * 4]; _cut = new Num.Quaternion[n];
        _fence = new Vector3[n]; _out = new Vector3[n]; _by = new int[n];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                int i = r * Columns + c;
                float a = c * 2 * MathF.PI / Columns, y = top + (hem - top) * r / (rows - 1);
                var way = new Vector3(MathF.Sin(a) * side, 0, MathF.Cos(a) * deep).Normalized();
                var axis = new Vector3(0, y, Axis);
                _rest[i] = axis + way * surface(axis, way);
                // (Each point keeps to its own side of the leg nearest it; the two middle columns, of both.)
                Vector3 Leg(int leg, int shin) { var h = _joints[leg]; var k = _joints[shin]; return h + (k - h) * ((h.Y - y) / (h.Y - k.Y)); }
                _by[i] = MathF.Abs(_rest[i].X) < 0.02f ? -1 : (_rest[i].X > 0) == (_joints[Bone.LegL].X > 0) ? Bone.LegL : Bone.LegR;
                _fence[i] = _by[i] < 0 ? (Leg(Bone.LegL, Bone.ShinL) + Leg(Bone.LegR, Bone.ShinR)) / 2 : _by[i] == Bone.LegL ? Leg(Bone.LegL, Bone.ShinL) : Leg(Bone.LegR, Bone.ShinR);
                _out[i] = way;
                if (r == 0) weigh(_rest[i], _bones, _weights, i * 4);
                else
                {
                    // (Alone, far off, the cloth rides the legs: over each its own, both sharing the middle.)
                    float down = r / (rows - 1f);
                    float sway = down * down * (3 - 2 * down), leg = 0.95f * sway;
                    float own = Math.Clamp((_rest[i].X * MathF.Sign(_joints[Bone.LegL].X) + 0.06f) / 0.12f, 0, 1);
                    own = own * own * (3 - 2 * own);
                    _bones[i * 4] = Bone.Hips; _weights[i * 4] = 1 - leg;
                    _bones[i * 4 + 1] = Bone.LegL; _weights[i * 4 + 1] = leg * own;
                    _bones[i * 4 + 2] = Bone.LegR; _weights[i * 4 + 2] = leg * (1 - own);
                }
            }
        _shell = BodyShell.ForSkirt(person);
        _cloth = new ClothSolver(n, _shell.Count, BodyShell.LegBars) { Skin = give > 0.5f ? 0.024f : 0.015f, Friction = 0.2f, Lost = 0.62f };
        var between = new List<(int, int)>();
        int At(int r, int c) => r * Columns + (c + Columns) % Columns;
        // (Seated, what is over the lap is tugged down and drawn in round it: the front has ease lengthwise, the back none.)
        float round = give > 0 ? -0.1f : 0;
        float Out(int c) => give * (0.5f + 0.5f * MathF.Cos(c * 2 * MathF.PI / Columns));
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                int i = At(r, c);
                float e = Out(c);
                float L(int k) => (_rest[i] - _rest[k]).Length();
                if (r == 0) _cloth.Pin(i);
                if (r > 0)
                {
                    _cloth.Tie(i, At(r, c + 1), L(At(r, c + 1)), 1, 0.1f, round);
                    // (A bend is not let fold flat: points two apart keep most of their distance.)
                    _cloth.Tie(i, At(r, c + 2), L(At(r, c + 2)), 0, 0.05f, round);
                    _cloth.Tie(i, At(r - 1, c), L(At(r - 1, c)), 1, 1, e);
                    _cloth.Tie(i, At(r - 1, c + 1), L(At(r - 1, c + 1)), 0.6f, 0.1f, e);
                    _cloth.Tie(i, At(r - 1, c - 1), L(At(r - 1, c - 1)), 0.6f, 0.1f, e);
                    between.Add((i, At(r, c + 1)));
                    if (r > 1) { between.Add((i, At(r - 1, c))); between.Add((i, At(r - 1, c + 1))); between.Add((i, At(r - 1, c - 1))); }
                    if (r > 1) _cloth.Tie(i, At(r - 2, c), L(At(r - 2, c)), 0, 0.4f, e);
                    float hang = 0;
                    for (int k = 1; k <= r; k++) hang += (_rest[At(k, c)] - _rest[At(k - 1, c)]).Length();
                    _cloth.Hang(i, At(0, c), hang * 1.01f, e);
                    _cloth.Rule(i, hang * (1.2f + e));
                }
                _cut[i] = Num.Quaternion.Conjugate(Facing(_rest, r, c));
            }
        for (int i = Columns; i < n; i++) _cloth.FenceBy[i] = MathF.Max(0.004f, 0.4f * (_rest[i] - _fence[i]).Dot(_out[i]));
        _cloth.Between(between);
        for (int b = 0; b < Bone.Count; b++) _world[b] = new Transform3D(Basis.Identity, _joints[b]);
        _shell.Pose(_cloth.Body, _world, 1);
        for (int i = 0; i < n; i++) _cloth.Target[i] = _cloth.Ride[i] = BodyShell.Num(_rest[i]);
        // (The first two of the shell are the hips' round bars, which are larger than the body there: the cloth may lie in those.)
        _cloth.Cut((i, c) => c < BodyShell.SkirtBars || i / Columns < 2 ? float.NegativeInfinity : i / Columns == 2 && rows > 4 ? 0.003f : 0.01f);
    }

    /// <summary>The body's middle, front to back, the grid is laid round.</summary>
    const float Axis = -0.006f;

    /// <summary>The bones to add, in order.</summary>
    public IEnumerable<ExtraBone> Bones(string name)
    {
        for (int i = 0; i < _rest.Length; i++) yield return new ExtraBone($"{name}{i / Columns}_{i % Columns}", -1, _rest[i]);
    }

    /// <summary>How deep the seam's band is: narrow where another garment lies under or over it, wide in a dress's one cloth.</summary>
    public float Seam = 0.025f;

    /// <summary>
    /// The weights of a point of the garment above the grid's top row, given the body's own: over the last few centimetres
    /// they are handed to the grid's top row, so that both sides of the seam ride the same bones and it cannot open.
    /// (Four bones a point: the body's two strongest and the row's two; the body's others fade out before.)
    /// </summary>
    public void Join(float x, float y, float z, int[] bones, float[] weights, int o)
    {
        float above = y - _top;
        if (above >= Seam * 2) return;
        // The strongest two first.
        for (int k = 0; k < 2; k++)
            for (int j = k + 1; j < 4; j++)
                if (weights[o + j] > weights[o + k]) { (weights[o + j], weights[o + k]) = (weights[o + k], weights[o + j]); (bones[o + j], bones[o + k]) = (bones[o + k], bones[o + j]); }
        float rest = Ease((above - Seam) / Seam);
        weights[o + 2] *= rest; weights[o + 3] *= rest;
        float sum = weights[o] + weights[o + 1] + weights[o + 2] + weights[o + 3];
        float t = 1 - Ease(above / Seam);
        for (int k = 0; k < 4; k++) weights[o + k] *= (1 - t) / sum;
        if (t <= 0) return;
        int c0 = Column(x, z, out float u);
        bones[o + 2] = _first + c0; weights[o + 2] = t * (1 - u);
        bones[o + 3] = _first + (c0 + 1) % Columns; weights[o + 3] = t * u;
    }

    static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    int Column(float x, float z, out float u)
    {
        float around = MathF.Atan2(x / _side, (z - Axis) / _deep);
        if (around < 0) around += 2 * MathF.PI;
        float slot = around / (2 * MathF.PI) * Columns;
        u = slot - MathF.Floor(slot);
        return (int)slot % Columns;
    }

    /// <summary>The weights of a point of the skirt below its top row: the four points of the grid round it.</summary>
    public void Weigh(float x, float y, float z, int[] bones, float[] weights, int o)
    {
        int c0 = Column(x, z, out float u);
        float down = Math.Clamp((_top - y) / (_top - _hem), 0, 1) * (_rows - 1);
        int c1 = (c0 + 1) % Columns, r0 = Math.Min((int)down, _rows - 2);
        float v = down - r0;
        bones[o] = _first + r0 * Columns + c0; weights[o] = (1 - u) * (1 - v);
        bones[o + 1] = _first + r0 * Columns + c1; weights[o + 1] = u * (1 - v);
        bones[o + 2] = _first + (r0 + 1) * Columns + c0; weights[o + 2] = (1 - u) * v;
        bones[o + 3] = _first + (r0 + 1) * Columns + c1; weights[o + 3] = u * v;
    }

    /// <summary>How the cloth faces at a point: a turn whose axes go across, up along the cloth, and out.</summary>
    Num.Quaternion Facing(ReadOnlySpan<Vector3> p, int r, int c)
    {
        int row = r * Columns;
        var across = p[row + (c == Columns - 1 ? 0 : c + 1)] - p[row + (c == 0 ? Columns - 1 : c - 1)];
        var up = p[(r == 0 ? 0 : row - Columns) + c] - p[(r == _rows - 1 ? row : row + Columns) + c];
        var x = Num.Vector3.Normalize(BodyShell.Num(across));
        var u = BodyShell.Num(up);
        var y = Num.Vector3.Normalize(u - x * Num.Vector3.Dot(u, x));
        var z = Num.Vector3.Cross(x, y);
        // (System.Numerics turns row vectors: its rows are the axes.)
        return Num.Quaternion.CreateFromRotationMatrix(new Num.Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
    }

    /// <summary>How far the front is let out over a lap (0..1), eased; not a number before the first frame.</summary>
    float _lap = float.NaN;

    public override void Restart() { _cloth.Restart(); _lap = float.NaN; }

    public override void Tick(float dt, ExtraPose pose, in Around at)
    {
        for (int b = 0; b < Bone.Count; b++)
        {
            _world[b] = at.World * pose.Global(b);
            _skin[b] = _world[b] * new Transform3D(Basis.Identity, -_joints[b]);
        }
        int n = _rest.Length;
        for (int i = 0; i < n; i++)
        {
            var p = Vector3.Zero;
            for (int k = 0; k < 4; k++)
            {
                float w = _weights[i * 4 + k];
                if (w > 0) p += _skin[_bones[i * 4 + k]] * _rest[i] * w;
            }
            _cloth.Target[i] = BodyShell.Num(p);
            _cloth.Ride[i] = BodyShell.Num(_skin[Bone.Hips] * _rest[i]);
            if (_by[i] >= 0)
            {
                _cloth.FenceAt[i] = BodyShell.Num(_skin[_by[i]] * _fence[i]);
                _cloth.FenceOut[i] = BodyShell.Num((_skin[_by[i]].Basis * _out[i]).Normalized());
            }
            else
            {
                _cloth.FenceAt[i] = BodyShell.Num((_skin[Bone.LegL] * _fence[i] + _skin[Bone.LegR] * _fence[i]) / 2);
                _cloth.FenceOut[i] = BodyShell.Num((_skin[Bone.LegL].Basis * _out[i] + _skin[Bone.LegR].Basis * _out[i]).Normalized());
            }
        }
        if (at.Near > 0)
        {
            _shell.Pose(_cloth.Body, _world, at.Scale);
            _cloth.Size(at.Scale);
            _cloth.Seat = at.Seat;
            _cloth.Guests = at.Other is null ? 0 : BodyShell.LegBars;
            if (at.Other is { } other) BodyShell.Legs(other, _cloth.Body.AsSpan(_shell.Count));
            if (_cloth.Afresh(dt)) _lap = float.NaN;
            float lap = at.Seat.On && at.Seat.Edge < Ledge.Endless ? 1 : 0;
            _lap = float.IsNaN(_lap) ? lap : Math.Clamp(_lap + (lap > _lap ? 1 : -1) * dt / 0.5f, MathF.Min(lap, _lap), MathF.Max(lap, _lap));
            _cloth.Loosen(Ease(_lap));
            _cloth.Wind = BodyShell.Num(at.Wind);
            _cloth.Advance(dt);
        }
        else Restart();
        // Back into the skeleton's space, each point turned with the cloth round it.
        var inv = at.World.AffineInverse();
        Span<Vector3> now = stackalloc Vector3[n];
        for (int i = 0; i < n; i++)
        {
            var p = at.Near > 0 ? Num.Vector3.Lerp(_cloth.Target[i], _cloth.Out[i], at.Near) : _cloth.Target[i];
            now[i] = inv * new Vector3(p.X, p.Y, p.Z);
        }
        for (int r = 0; r < _rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                int i = r * Columns + c;
                var q = Facing(now, r, c) * _cut[i];
                pose.Place(_first + i, now[i], new Quaternion(q.X, q.Y, q.Z, q.W));
            }
    }
}
