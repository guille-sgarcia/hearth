using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.People;
using Hearth.People.LookData;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>
/// A new figure of the same person (other clothes, another style) goes on where the old one was, in the same frame. A child carried jumped ninety
/// centimetres out of the arms, and both had let go.
/// </summary>
public class TakeOverTests
{
    static FigureParts Of(string wardrobe, string top) { var look = BodiesInMotionTests.Person(wardrobe).Person.Look.Clone(); look.TopStyle = top; look.Top = "#336699"; var p = FigureParts.Of(look); return p; }
    static Puppet Body(FigureParts of, bool grown) { var posing = new Posing(of.Person.Plan) { Mouth = of.Posing.Mouth, Skirted = of.Posing.Skirted, Short = of.Posing.Short }; var p = new Puppet { Grown = grown }; p.Wear(posing, of.Person.Plan, new Animator(posing, of.Person.Plan, 3)); return p; }
    static readonly int[] Seen = [Bone.Hips, Bone.Head, Bone.HandL, Bone.HandR, Bone.FootL, Bone.FootR];
    static Vector3[] Where(Puppet p) { var g = p.Posing.Frames(); return Seen.Select(b => p.Skeleton * g[b].Origin).ToArray(); }
    static float Most(Vector3[] a, Vector3[] b) => a.Zip(b, (x, y) => (x - y).Length()).Max();

    public static IEnumerable<object[]> Every() => from act in PairActs.All.Keys from role in new[] { 0, 1 } select new object[] { act, role };

    [Theory]
    [MemberData(nameof(Every))]
    public void ATouchGoesOnWithTheNewFigure(string kind, int role)
    {
        var act = PairActs.For(kind)!; bool child = kind == "pick up"; Vector2 ha = new(-0.55f, 0), hb = new(0.55f, 0);
        foreach (float at in new[] { act.In * 0.6f, act.In + 0.35f, act.In + act.Seconds * 0.6f })
        {
            // The same twice: once left alone, for how far anything goes in a frame of it by itself.
            var alone = Run(false); var changed = Run(true);
            for (int f = 0; f < alone.Count; f++) Assert.True(changed[f] < alone[f] + 0.035f, $"{kind}, {(role == 0 ? "who leads" : "the other")} replaced at {at:0.0} s: something went {changed[f] * 1000:0} mm in frame {f} (by itself {alone[f] * 1000:0})");

            List<float> Run(bool change)
            {
                var went = new List<float>(); var who = new[] { Body(Of("shirt", "collar"), true), Body(Of(child ? "tee-slim" : "jeans", "tee"), !child) }; var touch = new Touch(act, who[0], who[1]);
                void Frame()
                {
                    touch.Step(1 / 60f, true);
                    for (int i = 0; i < 2; i++)
                    {
                        var p = who[i]; var (to, turn) = touch.Place(p, i == 0 ? ha : hb, act.Beside ? 0 : i == 0 ? MathF.PI / 2 : -MathF.PI / 2, i == 0 ? hb : ha);
                        var (_, sat, seat) = touch.Carried(p);
                        if (sat) { p.SeatHeight = seat; p.SetPose(PoseKind.Sit, 0.5f); } else if (act.Beside) p.SetPose(PoseKind.Sit, 0); else if (p.Kind == PoseKind.Sit) p.SetPose(PoseKind.Idle, 0.35f);
                        p.MoveTo(to.X, to.Y, turn); p.Step(1 / 60f);
                    }
                }
                while (touch.Time < at) Frame();
                var was = who.Select(Where).ToArray(); float time = touch.Time;
                if (change)
                {
                    var old = who[role]; who[role] = Body(Of(role == 0 ? "shirt" : child ? "tee-slim" : "jeans", role == 0 ? "sweater" : "hoodie"), false); who[role].TakeFrom(old);
                    Assert.Same(touch, who[0].Touch); Assert.Same(touch, who[1].Touch); Assert.Null(old.Touch); Assert.Equal(role, touch.RoleOf(who[role])); Assert.Same(who[role], touch.Partner(who[1 - role]));
                }
                for (int f = 0; f < 12; f++) { Frame(); var now = who.Select(Where).ToArray(); went.Add(MathF.Max(Most(was[0], now[0]), Most(was[1], now[1]))); was = now; }
                Assert.True(!touch.Done && touch.Alive && touch.Time > time, $"{kind}: they let go");
                return went;
            }
        }
    }

    /// <summary>Whoever may not be at a touch as the person they are now is let out of it.</summary>
    [Fact]
    public void AFigureTakesOverWhoTheyAreAsWell()
    {
        var a = Body(Of("shirt", "tee"), true); var b = Body(Of("jeans", "tee"), true); var touch = new Touch(PairActs.For("kiss")!, a, b);
        var now = Body(Of("jeans", "hoodie"), false); now.TakeFrom(b); Assert.True(now.Grown && touch.Alive);
        now.Grown = false; Assert.False(Touch.May(touch.Act, a, now));
    }

    /// <summary>Walking, sitting down, sat: the step, the pose and the place go on.</summary>
    [Theory]
    [InlineData("walk")] [InlineData("sitting down")] [InlineData("sat")]
    public void SomebodyByThemselvesGoesOnToo(string at)
    {
        var p = Body(Of("jeans", "tee"), true); var way = 0f;
        void Frame(int f)
        {
            if (at == "walk") { way += 1.65f / 60; p.MoveTo(way, 0, MathF.PI / 2); }
            else { p.MoveTo(0, 0, 0); if (at == "sat" ? f == 0 : f == 50) p.SetPose(PoseKind.Sit, at == "sat" ? 0 : 0.5f); }
            p.Step(1 / 60f);
        }
        float usual = 0; Vector3[] was = [];
        for (int f = 0; f < 65; f++) { if (f > 0) was = Where(p); Frame(f); if (f > 45) usual = MathF.Max(usual, Most(was, Where(p))); }
        was = Where(p); float cycles = p.Anim.Cycles; var next = Body(Of("jeans", "sweater"), false); next.TakeFrom(p); p = next; Assert.Equal(cycles, p.Anim.Cycles);
        for (int f = 65; f < 80; f++) { Frame(f); var now = Where(p); Assert.True(Most(was, now) < usual + 0.02f, $"{at}: {Most(was, now) * 1000:0} mm in frame {f} (up to {usual * 1000:0} before)"); was = now; }
    }
}
