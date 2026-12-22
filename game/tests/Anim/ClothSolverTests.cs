using System;
using System.Collections.Generic;
using System.Numerics;
using Hearth.Anim;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>The cloth solver alone, on a tube of cloth hung round two swinging legs.</summary>
public class ClothSolverTests
{
    const int Cols = 14, Rows = 6;
    const float Hip = 0.95f, Hem = 0.5f, Around = 0.2f;

    sealed class Skirt
    {
        public readonly ClothSolver Cloth = new(Cols * Rows, 5) { Skin = 0.012f, Friction = 0.2f };
        readonly Vector3[] _rest = new Vector3[Cols * Rows];

        public Skirt()
        {
            var between = new List<(int, int)>();
            int At(int r, int c) => r * Cols + (c + Cols) % Cols;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    float a = c * 2 * MathF.PI / Cols;
                    _rest[At(r, c)] = new Vector3(MathF.Sin(a) * Around, Hip + (Hem - Hip) * r / (Rows - 1), MathF.Cos(a) * Around);
                }
            float L(int i, int k) => (_rest[i] - _rest[k]).Length();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int i = At(r, c);
                    if (r == 0) { Cloth.Pin(i); continue; }
                    Cloth.Tie(i, At(r, c + 1), L(i, At(r, c + 1)), 1, 0.1f);
                    Cloth.Tie(i, At(r - 1, c), L(i, At(r - 1, c)), 1, 1);
                    Cloth.Tie(i, At(r - 1, c + 1), L(i, At(r - 1, c + 1)), 0.3f, 0.1f);
                    Cloth.Tie(i, At(r - 1, c - 1), L(i, At(r - 1, c - 1)), 0.3f, 0.1f);
                    Cloth.Tie(i, At(r, c + 2), L(i, At(r, c + 2)), 0, 0.05f);
                    if (r > 1) { Cloth.Tie(i, At(r - 2, c), L(i, At(r - 2, c)), 0, 0.4f); between.Add((i, At(r - 1, c))); between.Add((i, At(r - 1, c + 1))); }
                    Cloth.Hang(i, At(0, c), (Hip - Hem) * r / (Rows - 1) * 1.01f);
                    Cloth.Rule(i, (Hip - Hem) * r / (Rows - 1) * 1.2f);
                    between.Add((i, At(r, c + 1)));
                }
            Cloth.Between(between);
            Pose(0, Vector3.Zero, 0);
            Cloth.Cut();
        }

        /// <summary>The body put somewhere: the two thighs swung by an angle against each other, or both forward (seated).</summary>
        public void Pose(float stride, Vector3 at, float seated)
        {
            for (int i = 0; i < _rest.Length; i++)
            {
                Cloth.Ride[i] = _rest[i] + at;
                // (As the game's skinned pose has it: toward the hem, each side turned with its own thigh.)
                float down = i / Cols / (Rows - 1f), w = down * down * (3 - 2 * down), own = Math.Clamp((_rest[i].X + 0.06f) / 0.12f, 0, 1);
                var hip = new Vector3(0, Hip - 0.06f, 0);
                Vector3 Turned(float a) => hip + Vector3.Transform(_rest[i] - hip, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -a));
                Cloth.Target[i] = at + Vector3.Lerp(_rest[i], Vector3.Lerp(Turned(seated - stride), Turned(seated + stride), own), 0.95f * w);
            }
            Cloth.Body[0] = new Capsule(at + new Vector3(-0.06f, Hip, 0), at + new Vector3(0.06f, Hip, 0), 0.1f, 0.1f);
            for (int k = 0; k < 2; k++)
            {
                float side = k == 0 ? 0.085f : -0.085f, a = (k == 0 ? stride : -stride) + seated;
                var hip = at + new Vector3(side, Hip - 0.06f, 0);
                var knee = hip + new Vector3(0, -MathF.Cos(a), MathF.Sin(a)) * 0.42f;
                Cloth.Body[1 + k * 2] = new Capsule(hip, knee, 0.075f, 0.055f);
                Cloth.Body[2 + k * 2] = new Capsule(knee, knee - new Vector3(0, 0.4f, 0), 0.055f, 0.045f);
            }
        }

        public void Frame(float dt, float stride, Vector3 at, float seated = 0) { Pose(stride, at, seated); Cloth.Advance(dt); }
    }

    /// <summary>A walk at 1.4 m/s: the stride and the place, at a time.</summary>
    static (float, Vector3) Walk(float t) => (0.45f * MathF.Sin(t * 6.2f) * MathF.Min(1, t * 2), new Vector3(0, 0, 1.4f * MathF.Max(0, t - 0.2f)));

    static Skirt Walked(float fps, float seconds)
    {
        var s = new Skirt();
        int n = (int)MathF.Round(seconds * fps);
        for (int f = 0; f <= n; f++) { var (stride, at) = Walk(f / fps); s.Frame(f == 0 ? 0 : 1 / fps, stride, at); }
        return s;
    }

    [Fact]
    public void ClothDoesNotStretchInAWalk()
    {
        var s = new Skirt();
        float most = 0;
        for (int f = 0; f < 240; f++) { var (stride, at) = Walk(f / 60f); s.Frame(1 / 60f, stride, at); most = MathF.Max(most, s.Cloth.MostStretch()); }
        Assert.InRange(most, 0, 0.3f); // (one tie, at the worst moment of the stride)
        for (int f = 0; f < 120; f++) s.Frame(1 / 60f, 0, Walk(4).Item2);
        Assert.InRange(s.Cloth.MostStretch(), 0, 0.05f);
    }

    [Fact]
    public void NoPointIsEverDrawnInsideALimb()
    {
        foreach (float fps in new[] { 20f, 60f, 144f })
        {
            var s = new Skirt();
            for (int f = 0; f < fps * 4; f++)
            {
                var (stride, at) = Walk(f / fps);
                s.Frame(1 / fps, stride, at);
                Assert.InRange(s.Cloth.DeepestInside(), 0, 0.012f); // (the clearance kept off the skin: never past it)
            }
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(144)]
    public void TheSameMotionAtAnyFrameRate(int fps)
    {
        var a = Walked(60, 3).Cloth; var b = Walked(fps, 3).Cloth;
        float mean = 0, most = 0;
        for (int i = 0; i < a.Count; i++) { float d = Vector3.Distance(a.Out[i], b.Out[i]); mean += d / a.Count; most = MathF.Max(most, d); }
        Assert.InRange(mean, 0, 0.012f);
        Assert.InRange(most, 0, 0.05f);
    }

    [Fact]
    public void AStallAndATeleportLeaveItAtRestOnTheBody()
    {
        var s = Walked(60, 2);
        var (stride, at) = Walk(2);
        // A second's stall, the body a step on; then put across the town.
        s.Frame(1, stride, at + new Vector3(0, 0, 0.3f));
        Sound(s.Cloth, at + new Vector3(0, 0, 0.3f));
        var far = new Vector3(120, 3, -80);
        s.Frame(1 / 60f, stride, far);
        Sound(s.Cloth, far);
        var was = (Vector3[])s.Cloth.Out.Clone();
        s.Frame(1 / 60f, stride, far);
        for (int i = 0; i < was.Length; i++) Assert.InRange(Vector3.Distance(was[i], s.Cloth.Out[i]), 0, 0.03f);

        static void Sound(ClothSolver c, Vector3 at)
        {
            foreach (var p in c.Out)
            {
                Assert.True(float.IsFinite(p.X + p.Y + p.Z));
                Assert.InRange(Vector3.Distance(p, at + new Vector3(0, (Hip + Hem) / 2, 0)), 0, 0.6f);
            }
            Assert.InRange(c.DeepestInside(), 0, 0.012f);
        }
    }

    [Fact]
    public void AStripLiesOnASeatAndHangsOverItsEdge()
    {
        // Ten points 5 cm apart, held at the back of a seat 25 cm deep, let go level above it.
        var c = new ClothSolver(10, 0) { Passes = 8 }; // (one strand has no neighbours to share its weight: solved further than a skirt)
        for (int i = 0; i < 10; i++) { c.Target[i] = c.Ride[i] = new Vector3(0, 0.5f, i * 0.05f); if (i > 0) { c.Tie(i - 1, i, 0.05f); c.Hang(i, 0, i * 0.05f); } }
        c.Pin(0);
        c.Cut();
        c.Seat = new Ledge { On = true, Top = 0.45f, Edge = 0.25f, Forward = Vector3.UnitZ };
        for (int f = 0; f < 240; f++) c.Advance(1 / 60f);
        var was = (Vector3[])c.Out.Clone();
        c.Advance(1 / 60f);
        for (int i = 1; i < 10; i++)
        {
            Assert.InRange(Vector3.Distance(was[i], c.Out[i]), 0, 0.002f);
            if (c.Out[i].Z < 0.24f) Assert.InRange(c.Out[i].Y, 0.445f, 0.5f);
        }
        Assert.InRange(c.Out[9].Y, 0.2f, 0.4f);
        // The strip as a whole keeps its length; the one link bent over the edge is pushed off the corner by a few millimetres more.
        float length = 0;
        for (int i = 1; i < 10; i++) length += Vector3.Distance(c.Out[i - 1], c.Out[i]);
        Assert.InRange(length, 0.4f, 0.45f * 1.04f);
        Assert.InRange(c.MostStretch(), 0, 0.15f);
        Assert.InRange(c.Out[9].Z, 0.22f, 0.3f);
    }

    [Fact]
    public void WindMovesItAndStillAirLetsItHang()
    {
        var calm = new Skirt(); var windy = new Skirt();
        windy.Cloth.Wind = new Vector3(7, 0, 0);
        for (int f = 0; f < 120; f++) { calm.Frame(1 / 60f, 0, Vector3.Zero); windy.Frame(1 / 60f, 0, Vector3.Zero); }
        float Side(ClothSolver c) { float x = 0; for (int k = 0; k < Cols; k++) x += c.Out[(Rows - 1) * Cols + k].X / Cols; return x; }
        Assert.InRange(MathF.Abs(Side(calm.Cloth)), 0, 0.01f);
        Assert.True(Side(windy.Cloth) > 0.015f, $"{Side(windy.Cloth)}");
    }

    [Fact]
    public void NothingIsAllocatedInAFrame()
    {
        var s = Walked(60, 1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 0; f < 120; f++) { var (stride, at) = Walk(1 + f / 60f); s.Frame(1 / 60f, stride, at); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
