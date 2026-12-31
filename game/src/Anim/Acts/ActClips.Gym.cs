using System;
using System.Linq;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>
/// Training. Machines have their own measures (the gym's makers and docs/acts.md agree on them), so hands, feet and hips go to
/// places in metres from where <see cref="Station"/> stands the body; what is done on a mat goes with the body's size. A move
/// called "<c>name, new</c>" is how someone who is not fit does it (<see cref="For(string, float)"/>).
/// </summary>
public static partial class ActClips
{
    /// <summary>Someone less fit than this does a move as a beginner does.</summary>
    public const float Beginner = 0.3f;

    static readonly Hold OnRail = Stick(V(-1, 0, 0), V(0, 0.15f, 1), V(0.7f, -0.7f, -0.3f));

    static Clip TreadmillWalk(string name, bool held)
    {
        var c = Loop(name, 4); c.Belt = held ? 1.0f : 1.45f;
        c.Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.5f, -0.05f));
        if (!held) return c.Set(Rig.Chest, Ch.RX, -0.02f);
        // (Leaning on the bar, eyes on the belt.)
        return c.Set(Rig.Hips, Ch.PZ, 0.03f).Set(Rig.Spine, Ch.RX, 0.16f).Set(Rig.Neck, Ch.RX, 0.08f).Keys(Rig.Head, Ch.RX, (0, 0.14f), (0.5f, 0.06f))
            .Hand(L, Space.Floor, With(0, default, 0.30f, 0.9f, 0.34f, OnRail)).Hand(R, Space.Floor, With(0, default, 0.30f, 0.9f, 0.34f, OnRail));
    }

    static Clip TreadmillRun(string name, bool beginner)
    {
        var c = Loop(name, 3); c.Belt = beginner ? 3.0f : 3.2f;
        // (Unused to it: heavy, rolling from side to side, the head going back for air.)
        // (On the spot the gait has nothing to lean into: a little from the ankles up, and the elbows shut to a right angle.)
        float shut = beginner ? -0.6f : -0.25f;
        c.Set(Rig.ForeL, Ch.RX, shut).Set(Rig.ForeR, Ch.RX, shut);
        if (!beginner) return c.Set(Rig.Spine, Ch.RX, 0.07f).Set(Rig.Neck, Ch.RX, -0.05f).Keys(Rig.Head, Ch.RX, (0, 0), (0.5f, 0.03f));
        return c.Set(Rig.Spine, Ch.RX, 0.1f).Keys(Rig.Head, Ch.RX, (0, 0.08f), (0.5f, -0.16f)).Keys(Rig.Head, Ch.RZ, (0, 0.08f), (0.5f, -0.08f)).Keys(Rig.Spine, Ch.RZ, (0, 0.05f), (0.5f, -0.05f));
    }

    static readonly Hold Bars = Stick(V(-0.96f, 0.28f, 0), V(0, -0.1f, 1), V(0.75f, -0.6f, -0.3f));
    static Clip Bike(string name, float seconds, float lean, float sway)
    {
        const float axleY = 0.30f, axleZ = 0.30f, crank = 0.17f;
        // The balls of the feet round with the pedals, the heel dropped through the push and lifted on the way up.
        Put[] Round(float from) => Enumerable.Range(0, 12).Select(i => i / 12f).Select(t =>
        {
            float turn = MathF.Tau * (t + from);
            return new Put(t, 0.11f, axleY + crank * MathF.Cos(turn) + 0.012f, axleZ + crank * MathF.Sin(turn), 0.2f - 0.22f * MathF.Sin(turn));
        }).ToArray();
        return Loop(name, seconds)
            .Borne(Bear.Seat, new Put(0, sway, 0.92f, 0, lean), new Put(0.5f, -sway, 0.92f, 0, lean))
            .Foot(L, false, Round(0)).Foot(R, false, Round(0.5f))
            .Set(Rig.Spine, Ch.RX, lean * 0.8f).Set(Rig.Chest, Ch.RX, lean * 0.5f).Set(Rig.Neck, Ch.RX, -lean * 0.9f).Set(Rig.Head, Ch.RX, -lean * 0.6f)
            .Keys(Rig.Spine, Ch.RZ, (0, -sway * 3), (0.5f, sway * 3)).Keys(Rig.Head, Ch.RZ, (0, sway * 2), (0.5f, -sway * 2))
            .Hand(L, Space.Floor, With(0, default, 0.21f, 1.08f, 0.60f, Bars)).Hand(R, Space.Floor, With(0, default, 0.21f, 1.08f, 0.60f, Bars));
    }

    /// <summary>A way through the room round a saddle, as it is from the body while that is taken over it (<see cref="MachineVisit.Over"/>); x is out to that side.</summary>
    static Put[] Beside(int side, params Put[] way)
    {
        var track = new FootTrack { Side = side, Spots = way };
        return Enumerable.Range(0, 41).Select(i => { float t = i / 40f; var a = track.At(t, false, 1).At; var o = MachineVisit.Over(t); return new Put(t, a.X - side * o.X, a.Y, a.Z - o.Y, track.At(t, false, 1).Pitch); }).ToArray();
    }

    static Stop[] Beside(int side, params Stop[] way)
    {
        Track Of(Func<Stop, float> part) => new() { Bone = 0, Ch = Ch.PX, Keys = way.Select(s => new Key(s.T, part(s))).ToArray() };
        var (x, y, z) = (Of(s => s.X), Of(s => s.Y), Of(s => s.Z));
        return Enumerable.Range(0, 41).Select(i => { float t = i / 40f; var o = MachineVisit.Over(t); return new Stop(t, x.Sample(t, false) - side * o.X, y.Sample(t, false), z.Sample(t, false) - o.Y, way.Last(s => s.T <= t).Hold); }).ToArray();
    }

    static readonly Hold ToBars = new(V(-0.25f, -0.35f, 0.9f), V(-0.2f, -0.9f, -0.3f), V(0.7f, -0.6f, -0.3f), Fist.Open);
    /// <summary>
    /// Onto a bike from its left: the near hand to the bars, the right foot up and through between them and the saddle and
    /// down on its pedal, the body over and up onto the seat after it, and the left foot last. Backwards it is the way off.
    /// Places from the saddle.
    /// </summary>
    static Clip BikeOn() => Step(MachineVisit.GetOn, MachineVisit.On)
        .Borne(Bear.Limbs, new Put(0, 0, 1, 0), new Put(0.13f, 0.04f, 0.985f, 0, 0.06f), new Put(0.32f, 0.07f, 1.0f, -0.03f, 0.02f), new Put(0.46f, 0.06f, 1.01f, -0.02f, 0.06f), new Put(0.62f, 0.02f, 1.04f, 0, 0.16f), new Put(0.76f, 0, 1.10f, 0, 0.24f), new Put(0.88f, 0, 1.08f, 0, 0.28f), new Put(1, 0, 1.07f, 0, 0.28f))
        .Foot(R, false, Beside(R, new Put(0, -0.24f, 0, 0.10f), new Put(0.10f, -0.24f, 0, 0.10f, 0.2f), new Put(0.20f, -0.28f, 0.24f, 0.08f, 0.8f), new Put(0.31f, -0.22f, 0.56f, 0.24f, 0.45f), new Put(0.39f, -0.08f, 0.62f, 0.33f, 0.15f), new Put(0.47f, 0.08f, 0.58f, 0.34f, 0.1f), new Put(0.57f, 0.15f, 0.36f, 0.32f, 0.15f), new Put(0.66f, 0.11f, 0.145f, 0.30f, 0.2f), new Put(1, 0.11f, 0.142f, 0.30f, 0.2f)))
        .Foot(L, false, Beside(L, new Put(0, 0.44f, 0, 0.10f), new Put(0.56f, 0.44f, 0, 0.10f), new Put(0.66f, 0.43f, 0.04f, 0.10f, 0.6f), new Put(0.76f, 0.30f, 0.30f, 0.14f, 0.6f), new Put(0.87f, 0.15f, 0.49f, 0.25f, 0.2f), new Put(0.95f, 0.11f, 0.482f, 0.30f, 0.2f), new Put(1, 0.11f, 0.482f, 0.30f, 0.2f)))
        .Hand(R, Space.Floor, Beside(R, S(0, -0.14f, 0.84f, 0.18f, ToBars), With(0.20f, default, -0.09f, 1.08f, 0.60f, Bars), With(0.60f, default, -0.09f, 1.08f, 0.60f, Bars), S(0.70f, 0.08f, 1.12f, 0.50f, ToBars), With(0.80f, default, 0.21f, 1.08f, 0.60f, Bars), With(1, default, 0.21f, 1.08f, 0.60f, Bars)))
        .Hand(L, Space.Floor, Beside(L, S(0, 0.58f, 0.80f, 0.10f, ToBars), S(0.26f, 0.56f, 0.86f, 0.22f, ToBars), With(0.42f, default, 0.21f, 1.08f, 0.60f, Bars), With(1, default, 0.21f, 1.08f, 0.60f, Bars)))
        .Keys(Rig.Spine, Ch.RX, (0, 0.02f), (0.15f, 0.16f), (0.36f, 0.05f), (0.6f, 0.2f), (1, 0.24f)).Keys(Rig.Spine, Ch.RZ, (0, 0), (0.35f, -0.12f), (0.6f, 0)).Keys(Rig.Chest, Ch.RX, (0, 0), (0.6f, 0.1f), (1, 0.14f))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.5f, -0.05f), (1, -0.25f)).Keys(Rig.Head, Ch.RX, (0, 0.10f), (0.4f, 0.22f), (0.7f, 0.12f), (1, -0.17f));

    static readonly Hold OnSideRail = Stick(V(0.1f, 0.05f, 1), V(-0.35f, -0.93f, 0.05f), V(0.8f, -0.4f, -0.5f));
    /// <summary>Both hands down on the rails at the sides while the belt gathers speed.</summary>
    static Clip HoldTheRails() => Once("hold the rails", 2.6f).To(Rig.Head, Ch.RX, 0.18f, 0.2f, 0.6f).To(Rig.Spine, Ch.RX, 0.08f, 0.2f, 0.7f)
        .Reach(L, Space.Floor, 0.16f, 0.72f, With(0, default, 0.34f, 0.90f, 0.30f, OnSideRail)).Reach(R, Space.Floor, 0.16f, 0.72f, With(0, default, 0.34f, 0.90f, 0.30f, OnSideRail));

    static readonly Hold Pressed = Stick(V(-1, 0, 0), V(0, 0.55f, -0.83f), V(0.85f, -0.5f, 0.3f));
    static Clip BenchPress(string name, float seconds, float down, bool shakes)
    {
        // (Lying the body's front is up: the bar goes from over the shoulders to the breastbone and back in a slight curve.)
        Stop At(float t, float y, float z, float x = 0.40f) => With(t, default, x, y, z, Pressed);
        const float top = 0.885f; float mid = (top + down) / 2;
        Stop[] Bar(float off) => shakes
            ? [At(0, top, -0.45f), At(0.10f, top, -0.45f), At(0.38f, down, -0.36f), At(0.46f, down, -0.36f), At(0.58f, mid - 0.04f + off, -0.42f), At(0.66f, mid - 0.02f - off, -0.43f), At(0.76f, mid + 0.06f + off, -0.45f), At(0.92f, top, -0.45f)]
            : [At(0, top, -0.45f), At(0.08f, top, -0.45f), At(0.42f, down, -0.36f), At(0.5f, down, -0.36f), At(0.84f, top, -0.45f)];
        return Loop(name, seconds)
            .Borne(Bear.Back, new Put(0, 0, 0.44f, 0, -MathF.PI / 2))
            .Foot(L, false, new Put(0, 0.26f, 0, 0.44f)).Foot(R, false, new Put(0, 0.26f, 0, 0.44f))
            .Keys(Rig.Chest, Ch.RX, (0, -0.03f), (0.45f, -0.12f), (0.8f, -0.05f)).Keys(Rig.Head, Ch.RX, (0, 0.05f), (0.45f, 0.16f), (0.62f, shakes ? 0.24f : 0.12f), (0.85f, 0.05f))
            .Hand(L, Space.Floor, Bar(shakes ? 0.014f : 0)).Hand(R, Space.Floor, Bar(shakes ? -0.014f : 0));
    }

    static readonly Hold Hammer = Stick(V(0, 0.05f, 1), V(0, -1, 0.05f), V(0.25f, -0.6f, -0.9f)), Curled = Stick(V(1, 0.1f, 0), V(0, 0.85f, -0.35f), V(0.2f, -1, -0.25f));
    static readonly Hold Halfway = Stick(V(0.6f, 0.05f, 0.7f), V(0, 0.05f, 1), V(0.2f, -1, -0.4f));
    /// <summary>One arm up and down, then the other, the body steady over its feet; unused to it the back swings along.</summary>
    static Clip Dumbbells(string name, float seconds, float swing)
    {
        Stop[] Curl(float o) => new Stop[] { S(0 + o, 0.05f, -0.43f, 0.06f, Hammer), S(0.13f + o, 0.05f, -0.27f, 0.25f, Halfway), S(0.24f + o, 0.02f, -0.08f, 0.2f, Curled), S(0.30f + o, 0.02f, -0.08f, 0.2f, Curled), S(0.42f + o, 0.05f, -0.28f, 0.25f, Halfway), S(0.54f + o, 0.05f, -0.43f, 0.06f, Hammer), S(0.78f + o, 0.05f, -0.435f, 0.055f, Hammer) }.Select(s => s with { T = s.T % 1 }).ToArray();
        return Loop(name, seconds)
            .Hand(L, Space.Chest, Curl(0)).Hand(R, Space.Chest, Curl(0.5f))
            // (Onto the foot under the weight as it goes up, the knees giving as it comes down; in on the way down, out on the way up.)
            .Keys(Rig.Hips, Ch.PX, (0.02f, -0.02f), (0.22f, 0.038f), (0.52f, 0.02f), (0.72f, -0.038f)).Keys(Rig.Hips, Ch.PY, (0.04f, -0.045f), (0.24f, -0.014f), (0.42f, -0.024f), (0.54f, -0.045f), (0.74f, -0.014f), (0.92f, -0.024f))
            .Keys(Rig.Hips, Ch.RZ, (0.22f, 0.035f), (0.72f, -0.035f)).Keys(Rig.Spine, Ch.RZ, (0.22f, -0.075f), (0.72f, 0.075f)).Keys(Rig.Hips, Ch.RY, (0.2f, 0.05f), (0.7f, -0.05f))
            .Keys(Rig.Chest, Ch.RX, (0.02f, -0.06f), (0.24f, 0.015f), (0.52f, -0.06f), (0.74f, 0.015f))
            .Keys(Rig.Spine, Ch.RX, (0, 0.02f + swing * 0.5f), (0.2f, -swing), (0.5f, 0.02f + swing * 0.5f), (0.7f, -swing)).Keys(Rig.Chest, Ch.RY, (0.2f, -0.05f - swing * 0.4f), (0.7f, 0.05f + swing * 0.4f))
            .Keys(Rig.Head, Ch.RY, (0.2f, 0.14f), (0.7f, -0.14f)).Set(Rig.Head, Ch.RX, 0.06f);
    }

    static readonly Hold OnBar = Stick(V(-1, 0, 0), V(0, 1, 0.12f), V(0.75f, -0.75f, 0.1f));
    /// <summary>Hung from the bar and up till the chin is over it. Unused to it: only the forehead gets there, the legs kicking, and down again.</summary>
    static Clip PullUps(string name, float seconds, float high, float kick)
    {
        var c = Loop(name, seconds)
            .Borne(Bear.Hang, 2.20f, new Put(0, 0, 0.92f, 0, 0.02f), new Put(0.08f, 0, 0.92f, 0, 0.02f), new Put(0.42f, 0, high, -0.03f, -0.06f), new Put(0.52f, 0, high, -0.03f, -0.06f), new Put(0.86f, 0, 0.91f, 0, 0.05f))
            .Hand(L, Space.Floor, With(0, default, 0.30f, 2.20f, 0, OnBar)).Hand(R, Space.Floor, With(0, default, 0.30f, 2.20f, 0, OnBar))
            .Keys(Rig.Head, Ch.RX, (0, 0.04f), (0.3f, -0.2f), (0.47f, -0.12f), (0.8f, 0.02f)).Keys(Rig.Chest, Ch.RX, (0, 0), (0.45f, -0.12f), (0.86f, 0));
        if (kick <= 0)
            return c.Keys(Rig.LegL, Ch.RX, (0, -0.18f), (0.45f, -0.3f)).Keys(Rig.LegR, Ch.RX, (0, -0.12f), (0.45f, -0.2f)).Keys(Rig.ShinL, Ch.RX, (0, 1.1f), (0.45f, 1.35f)).Keys(Rig.ShinR, Ch.RX, (0, 0.95f), (0.45f, 1.2f)).Set(Rig.FootL, Ch.RX, 0.4f).Set(Rig.FootR, Ch.RX, 0.4f).Set(Rig.LegL, Ch.RZ, -0.06f).Set(Rig.LegR, Ch.RZ, 0.06f);
        return c.Keys(Rig.LegL, Ch.RX, (0, -0.1f), (0.15f, -0.1f - kick), (0.27f, 0.05f), (0.4f, -0.1f - kick), (0.6f, -0.1f)).Keys(Rig.LegR, Ch.RX, (0, -0.1f), (0.15f, 0.05f), (0.27f, -0.1f - kick), (0.4f, 0.05f), (0.6f, -0.1f))
            .Keys(Rig.ShinL, Ch.RX, (0, 0.3f), (0.15f, 1), (0.27f, 0.4f), (0.4f, 1), (0.6f, 0.3f)).Keys(Rig.ShinR, Ch.RX, (0, 0.3f), (0.15f, 0.4f), (0.27f, 1), (0.4f, 0.4f), (0.6f, 0.3f)).Set(Rig.FootL, Ch.RX, 0.4f).Set(Rig.FootR, Ch.RX, 0.4f);
    }

    static readonly Hold Guard = Stick(V(-0.35f, 0.25f, -0.9f), V(-0.45f, 0.85f, 0.3f), V(0.35f, -1, 0)), Struck = Stick(V(-1, 0.05f, 0), V(0, 0, 1), V(0.7f, -0.6f, -0.2f)), Low = Stick(V(-0.5f, 0.85f, 0), V(-0.2f, -0.1f, 1), V(0.4f, -0.9f, -0.4f));
    /// <summary>When a blow of the punch bag's round lands (0..1), and how hard it sets the bag going (rad/s).</summary>
    public static readonly (float At, float Hard)[] BLOWS = [(0.1f, 0.35f), (0.3f, 0.35f), (0.44f, 0.75f), (0.7f, 0.5f)];
    /// <summary>Two with the left, one with the right behind it, one low; up on the toes between, the hips behind every blow.</summary>
    static Clip PunchBag(string name, float seconds, float late)
    {
        const float hit = 0.515f; // (the wrist when the knuckles are on the leather)
        return Loop(name, seconds)
            .Foot(L, true, new Put(0, 0.13f, 0, 0.29f), new Put(0.1f, 0.13f, 0, 0.33f), new Put(0.22f, 0.13f, 0, 0.30f), new Put(0.5f, 0.13f, 0, 0.33f), new Put(0.75f, 0.13f, 0, 0.29f)).Foot(R, true, new Put(0, 0.18f, 0, -0.27f, 0.3f), new Put(0.32f, 0.18f, 0, -0.26f, 0.3f), new Put(0.44f, 0.15f, 0, -0.20f, 0.75f), new Put(0.62f, 0.18f, 0, -0.27f, 0.3f))
            // (Low in the knees all through, lower as a blow is loaded, and up into it.)
            .Keys(Rig.Hips, Ch.PY, (0, -0.125f), (0.1f, -0.10f), (0.2f, -0.13f), (0.3f, -0.10f), (0.36f, -0.15f), (0.44f, -0.09f), (0.57f, -0.13f), (0.7f, -0.215f), (0.85f, -0.12f))
            .Keys(Rig.Hips, Ch.PZ, (0, -0.04f), (0.1f, 0.03f), (0.2f, -0.03f), (0.3f, 0.03f), (0.36f, -0.03f), (0.44f, 0.09f), (0.58f, -0.02f), (0.7f, 0.08f), (0.85f, -0.04f))
            .Keys(Rig.Hips, Ch.PX, (0, -0.025f), (0.1f, 0.02f), (0.2f, -0.02f), (0.3f, 0.02f), (0.36f, -0.035f), (0.44f, 0.03f), (0.6f, 0.0f), (0.7f, 0.03f), (0.85f, -0.03f))
            .Keys(Rig.Hips, Ch.RY, (0, -0.28f), (0.1f, -0.50f), (0.2f, -0.28f), (0.3f, -0.50f), (0.37f, -0.45f), (0.44f, 0.42f), (0.58f, -0.12f), (0.7f, -0.55f), (0.85f, -0.3f))
            .Keys(Rig.Spine, Ch.RY, (0, 0), (0.1f, -0.14f), (0.2f, 0.02f), (0.3f, -0.14f), (0.44f, 0.18f), (0.6f, 0.06f), (0.7f, -0.12f), (0.85f, 0))
            .Keys(Rig.Chest, Ch.RY, (0, -0.06f), (0.1f, -0.34f), (0.2f, -0.02f), (0.3f, -0.34f), (0.44f, 0.42f), (0.6f, 0.04f), (0.7f, -0.34f), (0.85f, -0.04f))
            .Keys(Rig.Head, Ch.RY, (0, 0.34f), (0.1f, 0.88f), (0.2f, 0.28f), (0.3f, 0.88f), (0.44f, -0.92f), (0.58f, 0.04f), (0.7f, 0.92f), (0.85f, 0.34f))
            .Keys(Rig.Spine, Ch.RX, (0, 0.13f), (0.1f, 0.19f), (0.2f, 0.12f), (0.3f, 0.19f), (0.44f, 0.22f), (0.58f, 0.16f), (0.7f, 0.26f), (0.85f, 0.12f))
            .Keys(Rig.Spine, Ch.RZ, (0, 0), (0.44f, -0.06f), (0.62f, 0.02f), (0.7f, 0.12f), (0.85f, 0)).Set(Rig.Chest, Ch.RX, 0.08f).Set(Rig.Neck, Ch.RX, -0.04f).Set(Rig.Head, Ch.RX, 0.04f)
            .Hand(L, Space.Floor, S(0, 0.09f, 1.33f, 0.20f, Guard), S(0.1f, 0.03f, 1.29f, hit, Struck), S(0.2f, 0.09f, 1.32f, 0.17f, Guard), S(0.3f, 0.03f, 1.29f, hit, Struck), S(0.41f, 0.10f, 1.28f, 0.26f, Guard), S(0.57f, 0.12f, 1.20f, 0.20f, Guard), S(0.7f, 0.06f, 0.95f, hit - 0.02f, Low), S(0.86f, 0.10f, 1.30f, 0.18f, Guard))
            .Hand(R, Space.Floor, S(0, 0.10f, 1.32f, 0.10f + late, Guard), S(0.31f, 0.10f, 1.28f, 0.17f, Guard), S(0.44f, 0.02f, 1.30f, hit, Struck), S(0.58f, 0.10f, 1.33f, 0.12f, Guard), S(0.8f, 0.10f, 1.27f, 0.18f, Guard));
    }

    static readonly Hold ToSky = new(V(-0.12f, 0.98f, 0), V(-0.97f, -0.1f, 0), V(0.9f, 0, 0.2f), Fist.Flat);
    static readonly Hold OnMat = new(V(0.05f, 0, 1), V(0, -1, 0), V(0.7f, 0.2f, -0.6f), Fist.Flat);
    /// <summary>Up tall, folded over, hands walked out to a plank, the hips up and back, and the way back again: breath by breath, the feet staying.</summary>
    static Clip Yoga(string name, float seconds, float deep)
    {
        const float back = -0.5f, lift = 0.06f; // (the wrist over a flat palm)
        Put[] Sole() => [new(0, 0.10f, 0, back), new(0.3f, 0.10f, 0, back), new(0.45f, 0.10f, 0, back, 0.95f), new(0.56f, 0.10f, 0, back, 0.95f), new(0.68f, 0.10f, 0, back, 0.25f), new(0.80f, 0.10f, 0, back, 0.1f), new(0.9f, 0.10f, 0, back)];
        Stop[] Palms() =>
        [
            S(0, 0.09f, 1.76f, back + 0.02f, ToSky), S(0.10f, 0.09f, 1.78f, back - 0.02f, ToSky), S(0.19f, 0.22f, 1.10f, back + 0.52f, OnMat),
            S(0.28f, 0.15f, lift + 0.03f + deep, back + 0.32f, OnMat), S(0.34f, 0.17f, lift, back + 0.62f, OnMat), S(0.45f, 0.19f, lift, 0.82f, OnMat), S(0.78f, 0.19f, lift, 0.82f, OnMat),
            S(0.86f, 0.17f, lift + 0.05f, back + 0.5f, OnMat), S(0.93f, 0.26f, 1.05f, back + 0.42f, OnMat),
        ];
        return Loop(name, seconds)
            .Borne(Bear.Limbs, new Put(0, 0, 0.995f, back - 0.04f), new Put(0.10f, 0, 1.0f, back - 0.04f, -0.04f), new Put(0.19f, 0, 0.98f, back - 0.14f, 0.7f), new Put(0.28f, 0, 0.96f, back - 0.12f, 1.45f), new Put(0.34f, 0, 0.86f, back - 0.02f, 1.6f),
                new Put(0.45f, 0, 0.47f, 0.33f, 1.38f), new Put(0.55f, 0, 0.47f, 0.33f, 1.38f), new Put(0.66f, 0, 0.80f, 0.0f, 2.2f), new Put(0.78f, 0, 0.82f, -0.02f, 2.25f), new Put(0.86f, 0, 0.92f, back - 0.05f, 1.55f), new Put(0.93f, 0, 0.98f, back - 0.13f, 0.6f))
            .Foot(L, true, Sole()).Foot(R, true, Sole())
            .Keys(Rig.Spine, Ch.RX, (0, -0.02f), (0.10f, -0.10f), (0.19f, 0.25f), (0.28f, 0.6f - deep), (0.36f, 0.35f), (0.45f, 0.02f), (0.56f, 0), (0.7f, -0.02f), (0.86f, 0.5f), (0.94f, 0.2f))
            .Keys(Rig.Chest, Ch.RX, (0, -0.02f), (0.10f, -0.12f), (0.28f, 0.3f), (0.45f, 0), (0.7f, 0.05f), (0.86f, 0.25f))
            .Keys(Rig.Neck, Ch.RX, (0, -0.02f), (0.10f, -0.14f), (0.28f, 0.2f), (0.45f, -0.18f), (0.7f, 0.15f), (0.86f, 0.15f)).Keys(Rig.Head, Ch.RX, (0, 0), (0.10f, -0.16f), (0.28f, 0.2f), (0.45f, -0.22f), (0.7f, 0.15f), (0.86f, 0.15f))
            .Hand(L, Space.Mat, Palms()).Hand(R, Space.Mat, Palms());
    }

    /// <summary>A long low lunge, the arms up and the chest open, breathing in it.</summary>
    static Clip Lunge() => Loop("yoga lunge", 6)
        .Borne(Bear.Limbs, new Put(0, 0, 0.60f, 0.10f, 0.02f), new Put(0.5f, 0, 0.57f, 0.12f, -0.02f))
        .Foot(L, true, new Put(0, 0.09f, 0, 0.52f)).Foot(R, true, new Put(0, 0.09f, 0, -0.62f, 1.0f))
        .Keys(Rig.Spine, Ch.RX, (0, -0.04f), (0.5f, -0.10f)).Keys(Rig.Chest, Ch.RX, (0, -0.06f), (0.5f, -0.14f)).Keys(Rig.Head, Ch.RX, (0, -0.06f), (0.5f, -0.16f))
        .Hand(L, Space.Chest, S(0, -0.08f, 0.44f, 0.05f, ToSky), S(0.5f, -0.08f, 0.45f, 0.02f, ToSky)).Hand(R, Space.Chest, S(0, -0.08f, 0.44f, 0.05f, ToSky), S(0.5f, -0.08f, 0.45f, 0.02f, ToSky));

    static readonly Hold OnShin = new(V(-0.35f, -0.35f, 0.87f), V(-0.35f, -0.9f, -0.2f), V(0.9f, -0.3f, -0.2f), Fist.Relaxed);
    /// <summary>Sat with the legs along the mat, folded over them toward the toes, a little further with each breath out.</summary>
    static Clip StretchDown() => Loop("stretch down", 7)
        .Borne(Bear.Seat, new Put(0, 0, 0.02f, -0.45f, 0.10f), new Put(0.5f, 0, 0.02f, -0.45f, 0.24f))
        .Foot(L, true, new Put(0, 0.10f, 0.23f, 0.42f, -1.45f)).Foot(R, true, new Put(0, 0.10f, 0.23f, 0.42f, -1.45f))
        .Keys(Rig.Spine, Ch.RX, (0, 0.38f), (0.5f, 0.62f)).Keys(Rig.Chest, Ch.RX, (0, 0.2f), (0.5f, 0.34f)).Keys(Rig.Neck, Ch.RX, (0, 0.05f), (0.5f, 0.18f)).Keys(Rig.Head, Ch.RX, (0, 0), (0.5f, 0.14f))
        .Hand(L, Space.Mat, S(0, 0.10f, 0.24f, 0.10f, OnShin), S(0.5f, 0.10f, 0.23f, 0.26f, OnShin)).Hand(R, Space.Mat, S(0, 0.10f, 0.24f, 0.10f, OnShin), S(0.5f, 0.10f, 0.23f, 0.26f, OnShin));

    static Clip[] Gym() =>
    [
        TreadmillWalk("treadmill walk", false), TreadmillWalk("treadmill walk, new", true), TreadmillRun("treadmill run", false), TreadmillRun("treadmill run, new", true),
        BikeOn(), HoldTheRails(), Bike("bike", 0.8f, 0.30f, 0.010f), Bike("bike, new", 1.15f, 0.28f, 0.022f),
        BenchPress("bench press", 3.0f, 0.70f, false), BenchPress("bench press, new", 4.2f, 0.71f, true),
        Dumbbells("dumbbells", 3.6f, 0.01f), Dumbbells("dumbbells, new", 4.4f, 0.09f),
        PullUps("pull ups", 2.8f, 0.34f, 0), PullUps("pull ups, new", 3.8f, 0.50f, 0.35f),
        PunchBag("punch bag", 2.4f, 0), PunchBag("punch bag, new", 3.3f, 0.03f),
        Yoga("yoga", 18, 0), Yoga("yoga, new", 20, 0.14f), Lunge(), StretchDown(),
    ];

    /// <summary>A clip as someone this fit does it.</summary>
    public static Clip For(string name, float fit) => fit < Beginner && NAMED.TryGetValue(name + ", new", out var beginner) ? beginner : NAMED[name];
}
