using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Anim;
using Hearth.MotionTool;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>A touch that is over is let go of for good: nothing of it, and nobody it was with, stays in memory with those who live on.</summary>
public class TouchLetsGoTests
{
    public enum End { Own, CutShort, Dropped, Replaced, Gone, Onward }

    static void Frame(Touch? touch, params (Puppet P, float X)[] them)
    {
        touch?.Step(1 / 60f);
        foreach (var (p, x) in them)
        {
            var (at, yaw) = p.Touch is { } t ? t.Place(p, new(x, 0), x < 0 ? 1.57f : -1.57f, new(-x, 0)) : (new Godot.Vector2(x, 0), x < 0 ? 1.57f : -1.57f);
            p.MoveTo(at.X, at.Y, yaw); p.Step(1 / 60f);
        }
    }

    /// <summary>One touch between two, ended so; whoever lives on is in <paramref name="stay"/>, and what should be gone is told weakly.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Once(End how, bool after, Puppet[] stay, List<WeakReference> touches, List<WeakReference> gone)
    {
        var a = stay[0]; var b = how == End.Gone ? Pairs.Bare("mira") : stay[1];
        Touch Begin(string kind, Touch? from = null) { var t = from is null ? new Touch(PairActs.For(kind)!, a, b) : new Touch(PairActs.For(kind)!, a, b, from); touches.Add(new(t)); return t; }
        var touch = Begin("hug"); for (int f = 0; f < 45; f++) Frame(touch, (a, -0.55f), (b, 0.55f));
        if (how == End.Onward) for (int n = 0; n < 4; n++) { touch.Release(); touch = Begin(n % 2 == 0 ? "kiss" : "hug", touch); for (int f = 0; f < 20; f++) Frame(touch, (a, -0.55f), (b, 0.55f)); }
        if (how == End.Replaced) { var now = Pairs.Bare("mira"); gone.Add(new(b)); now.TakeFrom(b); stay[1] = b = now; for (int f = 0; f < 10; f++) Frame(touch, (a, -0.55f), (b, 0.55f)); }
        if (how == End.Gone) gone.Add(new(b));
        if (how is End.Own or End.CutShort or End.Replaced) { if (how != End.Own) touch.End(); for (int f = 0; f < 400 && !touch.Done; f++) Frame(touch, (a, -0.55f), (b, 0.55f)); Assert.True(touch.Done); }
        touch.Alive = false; touch.Release();
        // (Or they are not drawn again at all: off the street, or the picture is elsewhere.)
        if (after) for (int f = 0; f < 3; f++) Frame(null, how == End.Gone ? [(a, -0.55f)] : [(a, -0.55f), (b, 0.55f)]);
    }

    // (Made elsewhere: the frame of who counts would hold the last one itself.)
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Puppet[] Two() => [Pairs.Bare("soren"), Pairs.Bare("mira")];

    static int Held(List<WeakReference> those) { for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } return those.Count(w => w.IsAlive); }

    [Theory]
    [InlineData(End.Own)] [InlineData(End.CutShort)] [InlineData(End.Dropped)] [InlineData(End.Replaced)] [InlineData(End.Gone)] [InlineData(End.Onward)]
    public void NothingOfATouchThatIsOverIsKept(End how)
    {
        BodiesInMotionTests.Person("jeans"); var touches = new List<WeakReference>(); var gone = new List<WeakReference>(); var pairs = new List<Puppet[]>();
        // (Twenty pairs who live on, and one pair at it again and again.)
        for (int i = 0; i < 20; i++) { var two = Two(); pairs.Add(two); Once(how, i % 2 == 0, two, touches, gone); }
        var again = Two(); pairs.Add(again); for (int i = 0; i < 20; i++) Once(how, false, again, touches, gone);
        int held = Held(touches), people = Held(gone);
        Assert.True(held == 0 && people == 0, $"{how}: {held} of {touches.Count} touches are still held, and {people} of {gone.Count} people who are gone"); GC.KeepAlive(pairs);
    }
}
