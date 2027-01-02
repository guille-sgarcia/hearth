using System;
using Godot;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>
/// What is done every frame makes nothing for the collector: exactly nothing. They run with no other test beside them: a collection in the background, which
/// the others' large arrays bring about, has .NET count what is left of this thread's own block (up to 8 KB) as allocated, and one of these then failed
/// though nothing had been (once on GitHub, 6.4 KB; of measurements of nothing at all, one in four).
/// </summary>
[Collection("Timing")]
public class NothingAllocatedTests
{
    /// <summary>What the tests before this one left to collect is collected, and none is still at it.</summary>
    static void Settle() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }

    /// <summary>In each other's arms, step for step, nothing is allocated: it was 130 to 170 KB each time.</summary>
    [Theory]
    [InlineData("kiss")] [InlineData("hug")] [InlineData("long hug")] [InlineData("dance")] [InlineData("hold hands")] [InlineData("high five")] [InlineData("comfort")]
    public void ATouchAllocatesNothingAsItGoesOn(string kind)
    {
        var (a, b, t) = TouchTests.Play(kind, "shirt", "jeans", 1.3f); Vector2 ha = new(-0.55f, 0), hb = new(0.55f, 0);
        void Frame()
        {
            t.Step(1 / 60f);
            var (p, py) = t.Place(a, ha, MathF.PI / 2, hb); a.MoveTo(p.X, p.Y, py); a.Step(1 / 60f);
            var (q, qy) = t.Place(b, hb, -MathF.PI / 2, ha); b.MoveTo(q.X, q.Y, qy); b.Step(1 / 60f);
        }
        for (int i = 0; i < 10; i++) Frame();
        Settle();
        long was = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 30; i++) t.Step(1 / 600f);
        long steps = GC.GetAllocatedBytesForCurrentThread() - was; was = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++) Frame();
        long whole = GC.GetAllocatedBytesForCurrentThread() - was;
        // (Posing a body is 32 bytes by itself, at a touch or not.)
        Assert.True(steps == 0 && whole <= 20 * 64, $"{kind}: {steps / 30} bytes a step, {whole / 20} a frame with both bodies posed");
    }

    [Fact]
    public void NothingIsAllocatedInAFrameOfCloth()
    {
        var s = ClothSolverTests.Walked(60, 1); Settle();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 0; f < 120; f++) { var (stride, at) = ClothSolverTests.Walk(1 + f / 60f); s.Frame(1 / 60f, stride, at); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
