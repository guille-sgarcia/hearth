using System;
using System.Linq;
using Hearth.Anim;
using Xunit;

namespace Hearth.Tests.Anim;

public class ClipTests
{
    static Clip Saw(bool loop) => new Clip { Name = "t", Loop = loop }.Keys(Rig.Spine, Ch.RX, (0, 0), (0.5f, 1), (0.75f, 0.5f));

    [Fact]
    public void SampleHitsEveryKey()
    {
        foreach (var loop in new[] { true, false })
        {
            var c = Saw(loop);
            Assert.Equal(0, c.Value(Rig.Spine, Ch.RX, 0), 4);
            Assert.Equal(1, c.Value(Rig.Spine, Ch.RX, 0.5f), 4);
            Assert.Equal(0.5f, c.Value(Rig.Spine, Ch.RX, 0.75f), 4);
        }
    }

    [Fact]
    public void LoopWrapsSmoothly()
    {
        var c = Saw(true);
        // Across the seam (0.999 -> 0.001) the value hardly moves, and t and t+1 agree.
        Assert.InRange(MathF.Abs(c.Value(Rig.Spine, Ch.RX, 0.999f) - c.Value(Rig.Spine, Ch.RX, 0.001f)), 0, 0.02f);
        Assert.Equal(c.Value(Rig.Spine, Ch.RX, 0.3f), c.Value(Rig.Spine, Ch.RX, 1.3f), 4);
        Assert.Equal(c.Value(Rig.Spine, Ch.RX, 0.3f), c.Value(Rig.Spine, Ch.RX, -0.7f), 4);
    }

    [Fact]
    public void OneShotHoldsItsEnds()
    {
        var c = Saw(false);
        Assert.Equal(0, c.Value(Rig.Spine, Ch.RX, -1), 5);
        Assert.Equal(0.5f, c.Value(Rig.Spine, Ch.RX, 2), 5);
        // Eased into the ends: flat tangent at the first key.
        float early = c.Value(Rig.Spine, Ch.RX, 0.01f);
        Assert.InRange(early, 0, 0.01f);
    }

    [Fact]
    public void CurvesAreContinuous()
    {
        foreach (var clip in Clips.All())
            foreach (var tr in clip.Tracks)
                for (int i = 0; i < 400; i++)
                {
                    float a = tr.Sample(i / 400f, clip.Loop), b = tr.Sample((i + 1) / 400f, clip.Loop);
                    Assert.True(MathF.Abs(a - b) < 0.12f, $"{clip.Name} bone {tr.Bone} {tr.Ch} jumps at {i / 400f}: {a} -> {b}");
                }
    }

    [Fact]
    public void OneShotsStartAndEndAtRest()
    {
        foreach (var clip in Clips.All().Where(c => !c.Loop))
        {
            var d = new PoseDelta();
            clip.Sample(0, d);
            Assert.True(d.IsZero, $"{clip.Name} starts away from its base");
            d.Clear();
            clip.Sample(1, d);
            Assert.True(d.Rot.All(v => MathF.Abs(v) < 1e-5f), $"{clip.Name} ends away from its base");
        }
    }

    [Fact]
    public void WalkLimbsMirrorHalfACycleApart()
    {
        foreach (var t in new[] { 0f, 0.1f, 0.37f, 0.8f })
        {
            Assert.Equal(Clips.Walk.Value(Rig.LegL, Ch.RX, t), Clips.Walk.Value(Rig.LegR, Ch.RX, t + 0.5f), 4);
            Assert.Equal(Clips.Walk.Value(Rig.ArmL, Ch.RX, t), Clips.Walk.Value(Rig.ArmR, Ch.RX, t + 0.5f), 4);
        }
        // Arms swing against the legs: the left arm is back as the left leg is forward.
        Assert.True(Clips.Walk.Value(Rig.LegL, Ch.RX, 0) < 0);
        Assert.True(Clips.Walk.Value(Rig.ArmL, Ch.RX, 0.03f) > 0);
    }

    [Fact]
    public void MirroredGestureSwapsHands()
    {
        var m = Clips.Beat.Mirrored("beat left");
        Assert.Equal(Clips.Beat.Value(Rig.ForeR, Ch.RX, 0.22f), m.Value(Rig.ForeL, Ch.RX, 0.22f), 5);
        Assert.Equal(0, m.Value(Rig.ForeR, Ch.RX, 0.22f), 5);
    }

    [Fact]
    public void BreathRisesFasterThanItFalls()
    {
        Assert.Equal(0, Clips.Breath(0), 4);
        Assert.Equal(1, Clips.Breath(0.4f), 4);
        Assert.Equal(0, Clips.Breath(0.95f), 4);
        Assert.True(Clips.Breath(0.2f) > 0.4f && Clips.Breath(0.65f) > 0.4f);
    }

    [Fact]
    public void PickFollowsWeights()
    {
        var picked = Enumerable.Range(0, 1000).Select(i => Clips.Pick(Clips.Listening, i / 1000.0)).ToList();
        Assert.Equal(600, picked.Count(c => c == Clips.Nod));
        Assert.Equal(400, picked.Count(c => c == Clips.Tilt));
    }
}

public class MixerTests
{
    enum S { A, B, C }

    [Fact]
    public void CrossfadeWeightsAddToOne()
    {
        var m = new Mixer<S>(S.A);
        m.Play(S.B, 0.5f);
        for (int i = 0; i < 40; i++)
        {
            m.Tick(1 / 60f);
            Assert.Equal(1, m.Entries.Sum(e => e.Weight), 4);
            Assert.All(m.Entries, e => Assert.InRange(e.Weight, 0, 1));
        }
        Assert.True(m.Settled);
        Assert.Equal(1, m.WeightOf(S.B), 5);
        Assert.Equal(0, m.WeightOf(S.A), 5);
    }

    [Fact]
    public void CrossfadeIsEasedAndMonotone()
    {
        var m = new Mixer<S>(S.A);
        m.Play(S.B, 1);
        float last = 0;
        var steps = new float[10];
        for (int i = 0; i < 10; i++)
        {
            m.Tick(0.1f);
            float w = m.WeightOf(S.B);
            Assert.True(w >= last);
            steps[i] = w - last;
            last = w;
        }
        // Soft at the start and at the end, quickest in the middle.
        Assert.True(steps[0] < steps[4] && steps[9] < steps[5]);
    }

    [Fact]
    public void ComingBackMidFadeKeepsItsClock()
    {
        var m = new Mixer<S>(S.A);
        m.Tick(1);
        m.Play(S.B, 1);
        m.Tick(0.3f);
        m.Play(S.A, 1);
        var a = m.Entries.Single(e => e.State == S.A);
        Assert.True(a.Time > 1.2f);
        Assert.InRange(m.WeightOf(S.A), 0.5f, 1);
    }

    [Fact]
    public void AFadeTurnedAboutMidWayDoesNotJolt()
    {
        // Off to B, back to A at its quickest, then on to C: the shares go smoothly through all of it.
        var m = new Mixer<S>(S.A);
        m.Play(S.B, 0.4f);
        float a = 0, b = 0;
        for (int i = 0; i < 90; i++)
        {
            if (i == 12) m.Play(S.A, 0.4f);
            if (i == 24) m.Play(S.C, 0.4f);
            m.Tick(1 / 60f);
            float now = m.WeightOf(S.B);
            Assert.InRange(now, 0, 1);
            if (i > 1) Assert.True(Math.Abs(now - 2 * b + a) < 0.02f, $"step {i}: {a:0.000} {b:0.000} {now:0.000}");
            a = b; b = now;
        }
        Assert.Equal(1, m.WeightOf(S.C), 4);
    }

    [Fact]
    public void ThreeWayFadeStaysNormalised()
    {
        var m = new Mixer<S>(S.A);
        m.Play(S.B, 0.4f);
        m.Tick(0.1f);
        m.Play(S.C, 0.4f);
        for (int i = 0; i < 30; i++)
        {
            m.Tick(0.03f);
            Assert.Equal(1, m.Entries.Sum(e => e.Weight), 4);
        }
        Assert.Equal(1, m.WeightOf(S.C), 4);
    }

    [Fact]
    public void ACutIsImmediate()
    {
        var m = new Mixer<S>(S.A);
        m.Play(S.C, 0);
        Assert.Equal(1, m.WeightOf(S.C));
        Assert.True(m.Settled);
    }

    [Fact]
    public void BlendSpaceSharesBetweenNeighbours()
    {
        var w = Clips.Locomotion.Weights(1.05f);
        Assert.Equal(0.5f, w[0], 3);
        Assert.Equal(0.5f, w[1], 3);
        Assert.Equal(0, w[2]);
        Assert.Equal(new[] { 1f, 0, 0 }, Clips.Locomotion.Weights(0.1f));
        Assert.Equal(new[] { 0f, 0, 1 }, Clips.Locomotion.Weights(9));
    }

    [Fact]
    public void OneShotEnvelopeFadesAndEnds()
    {
        var shots = new OneShots();
        var s = shots.Play(Clips.Nod, 1, 0.2f, 0.2f);
        Assert.Equal(0, s.Envelope, 4);
        shots.Tick(0.5f);
        Assert.Equal(1, s.Envelope, 4);
        shots.Tick(0.7f);
        Assert.False(shots.Busy);
    }

    [Fact]
    public void CancelFadesOutQuickly()
    {
        var shots = new OneShots();
        shots.Play(Clips.Stretch);
        shots.Tick(1);
        shots.Cancel(0.2f);
        shots.Tick(0.21f);
        Assert.False(shots.Busy);
    }
}

public class GaitTests
{
    const float Thigh = 0.44f, Shank = 0.43f;

    static Func<float, (float, float, float, float)> Legs(BlendSpace1D space, float speed) => Gait.LegsOf(t =>
    {
        var d = new PoseDelta();
        space.Sample(speed, t, d);
        return d;
    });

    [Fact]
    public void StraightLegsHangUnderTheHip()
    {
        var (fwd, up) = Gait.Ankle(Thigh, Shank, 0, 0);
        Assert.Equal(0, fwd, 5);
        Assert.Equal(-(Thigh + Shank), up, 5);
        // Swung forward (negative), the ankle is ahead.
        Assert.True(Gait.Ankle(Thigh, Shank, -0.3f, 0).Fwd > 0);
        // A bent knee lifts the ankle and draws it back.
        var bent = Gait.Ankle(Thigh, Shank, 0, 1);
        Assert.True(bent.Up > up && bent.Fwd < 0);
    }

    [Fact]
    public void CycleLengthGrowsWithSpeed()
    {
        float stroll = Gait.CycleLength(Legs(Clips.Locomotion, 0.6f), Thigh, Shank);
        float walk = Gait.CycleLength(Legs(Clips.Locomotion, 1.5f), Thigh, Shank);
        float run = Gait.CycleLength(Legs(Clips.Locomotion, 3.4f), Thigh, Shank);
        Assert.True(stroll < walk && walk < run, $"{stroll} {walk} {run}");
        // A human walk covers roughly 1.1 to 1.7 m a cycle (two steps).
        Assert.InRange(walk, 1.0f, 1.8f);
    }

    [Fact]
    public void SpeedMatchedCadenceIsHuman()
    {
        float walk = Gait.CycleLength(Legs(Clips.Locomotion, 1.5f), Thigh, Shank);
        float steps = 2 * Gait.CycleRate(1.5f, walk) * 60;
        Assert.InRange(steps, 85, 135);
    }

    [Fact]
    public void StandingFootDoesNotSlide()
    {
        // At the matched rate, the standing ankle's ground speed (the body moving at v, the ankle moving
        // back under it) averages to nothing over each stance.
        const float v = 1.5f;
        var legs = Legs(Clips.Locomotion, v);
        float length = Gait.CycleLength(legs, Thigh, Shank);
        float rate = Gait.CycleRate(v, length);
        int n = 240;
        float drift = 0, moved = 0;
        for (int i = 0; i < n; i++)
        {
            float t0 = i / (float)n, t1 = (i + 1) / (float)n;
            var (a0, b0, c0, d0) = legs(t0);
            var (a1, b1, c1, d1) = legs(t1);
            var l0 = Gait.Ankle(Thigh, Shank, a0, b0); var r0 = Gait.Ankle(Thigh, Shank, c0, d0);
            var l1 = Gait.Ankle(Thigh, Shank, a1, b1); var r1 = Gait.Ankle(Thigh, Shank, c1, d1);
            bool left = l0.Up <= r0.Up;
            if (left != (l1.Up <= r1.Up)) continue;
            float dt = (t1 - t0) / rate;
            float ground = v * dt + (left ? l1.Fwd - l0.Fwd : r1.Fwd - r0.Fwd);
            drift += ground;
            moved += v * dt;
        }
        Assert.InRange(MathF.Abs(drift) / moved, 0, 0.03f);
    }

    [Fact]
    public void TwoStrikesACycle()
    {
        var legs = Legs(Clips.Locomotion, 1.5f);
        var (l, r) = Gait.Strikes(legs, Thigh, Shank);
        float apart = MathF.Abs(l - r);
        Assert.InRange(apart, 0.4f, 0.6f);
        Assert.True(Gait.Crossed(0.9f, 1.1f, 0.0f));
        Assert.True(Gait.Crossed(2.45f, 2.55f, 0.5f));
        Assert.False(Gait.Crossed(0.1f, 0.4f, 0.5f));
        Assert.False(Gait.Crossed(0.5f, 0.5f, 0.5f));
    }
}

public class FaceTests
{
    [Fact]
    public void EverySimEmotionHasAFace()
    {
        foreach (var name in new[] { "content", "cheerful", "hungry", "tired", "bored", "grubby", "lonely", "restless", "uneasy" })
            Assert.True(FaceMap.Table.ContainsKey(name), name);
    }

    [Fact]
    public void UnknownEmotionIsNeutral() => Assert.Equal(Expression.Neutral, FaceMap.For("bewildered", 1));

    [Fact]
    public void StrongerIsMore()
    {
        var weak = FaceMap.For("lonely", 0.1f);
        var strong = FaceMap.For("lonely", 1);
        Assert.True(strong.Frown > weak.Frown && weak.Frown > 0);
        Assert.Equal(FaceMap.Table["lonely"], strong);
    }

    [Fact]
    public void FacesReadTheRightWay()
    {
        Assert.True(FaceMap.For("cheerful", 1).Smile > 0.5f);
        Assert.True(FaceMap.For("tired", 1).Lids > 0.3f);
        Assert.True(FaceMap.For("tired", 1).Droop > 0.3f);
        Assert.True(FaceMap.For("angry", 1).BrowDown > FaceMap.For("angry", 1).BrowUp);
        Assert.True(FaceMap.For("lonely", 1).Frown > FaceMap.For("lonely", 1).Smile);
        Assert.All(FaceMap.Table.Values, e => Assert.InRange(e.Lids, 0, 1));
    }

    [Fact]
    public void StrengthFollowsTheNeed()
    {
        Assert.Equal(1, FaceMap.StrengthFrom("hungry", 10, 80, 80, 80, 80, 80, 80), 4);
        Assert.Equal(0, FaceMap.StrengthFrom("hungry", 70, 80, 80, 80, 80, 80, 80), 4);
        Assert.Equal(0.5f, FaceMap.StrengthFrom("tired", 80, 42, 80, 80, 80, 80, 80), 4);
        Assert.Equal(1, FaceMap.StrengthFrom("content", 100, 100, 100, 100, 100, 100, 100), 4);
    }

    [Fact]
    public void WarmMemoryMakesASmile()
    {
        var (face, w) = FaceMap.Reaction(0.4f);
        Assert.True(face.Smile > 0.8f && w > 0.5f);
        var (hurt, hw) = FaceMap.Reaction(-0.4f);
        Assert.True(hurt.Frown > 0.5f && hw > 0.5f);
        Assert.Equal(0, FaceMap.Reaction(0).Weight);
        var mood = FaceMap.For("bored", 1);
        Assert.True(mood.Over(face, 1).Smile > 0.9f);
        Assert.Equal(mood, mood.Over(face, 0));
    }

    [Fact]
    public void ReactionRisesHoldsAndGoes()
    {
        Assert.Equal(0, FaceMap.ReactionEnvelope(0));
        Assert.Equal(1, FaceMap.ReactionEnvelope(1.5f), 4);
        Assert.Equal(0, FaceMap.ReactionEnvelope(4));
    }

    [Fact]
    public void BabbleTalksInPhrases()
    {
        var b = new Babble(7);
        int pauses = 0;
        bool was = false;
        float most = 0;
        for (int i = 0; i < 60 * 20; i++)
        {
            var (jaw, round, wide) = b.Step(1 / 60f);
            Assert.InRange(jaw, 0, 1); Assert.InRange(round, 0, 1); Assert.InRange(wide, 0, 1);
            most = MathF.Max(most, jaw);
            if (b.Pausing && !was) pauses++;
            was = b.Pausing;
        }
        Assert.InRange(pauses, 5, 40);
        Assert.True(most > 0.4f);
    }

    [Fact]
    public void BabbleIsSeeded()
    {
        var a = new Babble(3); var b = new Babble(3);
        for (int i = 0; i < 100; i++) Assert.Equal(a.Step(0.016f), b.Step(0.016f));
    }

    [Fact]
    public void OneOfTwoHoldsTheFloor()
    {
        int a = 0;
        for (int i = 0; i < 400; i++)
        {
            double t = i * 0.9;
            bool x = Turns.Speaks("ada", "ben", t), y = Turns.Speaks("ben", "ada", t);
            Assert.NotEqual(x, y);
            if (x) a++;
        }
        Assert.InRange(a, 120, 280);
        Assert.True(Turns.Speaks("ada", "", 3));
    }
}

public class SpringTests
{
    [Fact]
    public void ReachesWithoutOvershoot()
    {
        var s = new Spring(0);
        float most = 0;
        for (int i = 0; i < 300; i++) most = MathF.Max(most, s.Step(1, 0.2f, 1 / 60f));
        Assert.Equal(1, s.Value, 3);
        Assert.True(most <= 1.0001f);
    }

    [Fact]
    public void HalfLifeHalvesTheGap()
    {
        var s = new Spring(0);
        // From rest the first half-life covers a little less than half (it has to speed up); a steady chase halves it.
        for (int i = 0; i < 12; i++) s.Step(1, 0.2f, 1 / 60f);
        Assert.InRange(s.Value, 0.3f, 0.6f);
    }

    [Fact]
    public void FrameRateDoesNotMatter()
    {
        var a = new Spring(0); var b = new Spring(0);
        for (int i = 0; i < 30; i++) a.Step(2, 0.3f, 1 / 30f);
        for (int i = 0; i < 120; i++) b.Step(2, 0.3f, 1 / 120f);
        Assert.Equal(a.Value, b.Value, 3);
    }

    [Fact]
    public void AnglesTakeTheShortWay()
    {
        var s = new Spring(3.0f);
        s.StepAngle(-3.0f, 0.1f, 0.05f);
        Assert.True(s.Value > 3.0f);
    }

    [Fact]
    public void LookIsSharedAndLimited()
    {
        var (chest, neck, head, nx, hx) = LookAt.Share(0.9f, 0.2f);
        Assert.Equal(0.9f, chest + neck + head, 4);
        Assert.True(head > neck && neck >= chest);
        Assert.Equal(0.2f, nx + hx, 4);
        var behind = LookAt.Share(2.5f, 0);
        Assert.Equal(0, behind.HeadY);
        var (yaw, pitch) = LookAt.Angles(1, -1, 1);
        Assert.Equal(MathF.PI / 4, yaw, 4);
        Assert.True(pitch > 0);
    }
}
