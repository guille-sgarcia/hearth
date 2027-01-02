using System;
using System.Linq;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>
/// The bath and the toilet. Over the rim of a tub the view carries the body (<see cref="BathWay.Over"/>), and the feet and
/// hands here are put where they go in the room, worked back from that: drawn in metres from the middle of the rim, the way
/// they face ahead.
/// </summary>
public static partial class ActClips
{
    /// <summary>Where the body is over the room at <paramref name="t"/> of a step over the rim, from the rim's middle.</summary>
    static float Rimward(float t, bool into) => into ? BathWay.Over(t) * (BathWay.Outside + BathWay.Inside) - BathWay.Outside : BathWay.Over(t) * (BathWay.Outside + BathWay.Inside) - BathWay.Inside;

    /// <summary>A way through the room, as it is from the moving body: a key every fortieth.</summary>
    static Put[] Seen(bool into, params Put[] way)
    {
        var track = new FootTrack { Side = 1, Spots = way };
        return Enumerable.Range(0, 41).Select(i => { float t = i / 40f; var a = track.At(t, false, 1); return new Put(t, a.At.X, a.At.Y, a.At.Z - Rimward(t, into), a.Pitch); }).ToArray();
    }

    static Stop[] Seen(bool into, params Stop[] way)
    {
        var x = new Track { Bone = 0, Ch = Ch.PX, Keys = way.Select(s => new Key(s.T, s.X)).ToArray() };
        var y = new Track { Bone = 0, Ch = Ch.PX, Keys = way.Select(s => new Key(s.T, s.Y)).ToArray() };
        var z = new Track { Bone = 0, Ch = Ch.PX, Keys = way.Select(s => new Key(s.T, s.Z)).ToArray() };
        return Enumerable.Range(0, 41).Select(i => { float t = i / 40f; return new Stop(t, x.Sample(t, false), y.Sample(t, false), z.Sample(t, false) - Rimward(t, into), way.Last(s => s.T <= t).Hold); }).ToArray();
    }

    static readonly Hold OnRim = new(V(-0.15f, -0.25f, 0.95f), V(-0.05f, -0.98f, -0.2f), V(0.7f, -0.3f, -0.6f), Fist.Grip);
    static readonly Hold OutFor = new(V(0.55f, -0.2f, 0.6f), V(-0.1f, -0.95f, 0.1f), V(0.7f, -0.6f, -0.3f), Fist.Open);
    const float TubFloor = BathWay.Floor, Clear = BathWay.Rim + 0.10f;

    /// <summary>One leg over the rim and then the other, a hand on it: <paramref name="hop"/> how much higher someone small has to come.</summary>
    static Clip BathIn(string name, float hop) => Step(name, BathWay.In)
        .Borne(Bear.Limbs, new Put(0, 0, 1, 0), new Put(0.14f, -0.05f, 0.985f, 0, 0.10f), new Put(0.30f, -0.05f, 1.0f + hop * 0.5f, 0, 0.16f), new Put(0.46f, 0, 1.05f + hop, 0, 0.22f), new Put(0.62f, 0.05f, 1.12f + hop, 0, 0.18f), new Put(0.78f, 0.03f, 1.13f, 0, 0.10f), new Put(1, 0, 1.135f, 0, 0.04f))
        .Foot(L, false, Seen(true, new Put(0, 0.10f, 0, -0.26f), new Put(0.10f, 0.10f, 0, -0.26f, 0.2f), new Put(0.22f, 0.12f, 0.50f, -0.24f, 0.7f), new Put(0.30f, 0.12f, Clear + 0.02f, -0.06f, 0.35f), new Put(0.36f, 0.11f, Clear - 0.03f, 0.16f, 0.1f), new Put(0.46f, 0.10f, TubFloor, 0.36f), new Put(1, 0.10f, TubFloor, 0.36f)))
        .Foot(R, false, Seen(true, new Put(0, 0.10f, 0, -0.26f), new Put(0.44f, 0.10f, 0, -0.26f, 0.35f), new Put(0.52f, 0.11f, 0.10f, -0.30f, 0.9f), new Put(0.62f, 0.12f, Clear - 0.06f, -0.24f, 1.0f), new Put(0.70f, 0.12f, Clear, 0.0f, 0.5f), new Put(0.77f, 0.11f, Clear - 0.10f, 0.20f, 0.2f), new Put(0.88f, 0.10f, TubFloor, 0.34f), new Put(1, 0.10f, TubFloor, 0.34f)))
        .Hand(L, Space.Floor, Seen(true, S(0, 0.26f, 0.80f, -0.24f, OutFor), S(0.14f, 0.30f, 0.62f, -0.05f, OnRim), S(0.24f, 0.31f, BathWay.Rim + 0.035f, -0.02f, OnRim), S(0.52f, 0.31f, BathWay.Rim + 0.035f, -0.02f, OnRim), S(0.76f, 0.38f, 0.92f, 0.22f, OutFor), S(1, 0.33f, 0.80f, 0.42f, OutFor)))
        .Hand(R, Space.Floor, Seen(true, S(0, 0.26f, 0.80f, -0.24f, OutFor), S(0.14f, 0.28f, 0.62f, -0.05f, OnRim), S(0.24f, 0.29f, BathWay.Rim + 0.035f, -0.02f, OnRim), S(0.60f, 0.29f, BathWay.Rim + 0.035f, -0.02f, OnRim), S(0.80f, 0.38f, 0.88f, 0.22f, OutFor), S(1, 0.33f, 0.80f, 0.42f, OutFor)))
        .Keys(Rig.Spine, Ch.RX, (0, 0.05f), (0.2f, 0.34f), (0.5f, 0.42f), (0.75f, 0.2f), (1, 0.08f)).Keys(Rig.Chest, Ch.RX, (0, 0), (0.24f, 0.16f), (0.55f, 0.18f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0.1f), (0.5f, -0.05f), (1, 0.12f));

    static Clip BathOut(string name, float hop) => Step(name, BathWay.Out)
        .Borne(Bear.Limbs, new Put(0, 0, 1.135f, 0, 0.04f), new Put(0.14f, -0.05f, 1.12f, 0, 0.12f), new Put(0.30f, -0.05f, 1.13f + hop * 0.6f, 0, 0.18f), new Put(0.46f, 0, 1.05f + hop, 0, 0.2f), new Put(0.62f, 0.05f, 1.0f + hop * 0.3f, 0, 0.14f), new Put(0.80f, 0.03f, 0.98f, 0, 0.08f), new Put(1, 0, 1, 0, 0))
        .Foot(L, false, Seen(false, new Put(0, 0.10f, TubFloor, -0.23f), new Put(0.10f, 0.10f, TubFloor, -0.23f, 0.2f), new Put(0.22f, 0.12f, 0.54f, -0.22f, 0.7f), new Put(0.30f, 0.12f, Clear + 0.02f, -0.04f, 0.35f), new Put(0.36f, 0.11f, Clear - 0.04f, 0.17f, 0.1f), new Put(0.49f, 0.10f, 0, 0.46f), new Put(1, 0.10f, 0, 0.46f)))
        .Foot(R, false, Seen(false, new Put(0, 0.10f, TubFloor, -0.23f), new Put(0.44f, 0.10f, TubFloor, -0.23f, 0.4f), new Put(0.52f, 0.11f, 0.26f, -0.28f, 0.9f), new Put(0.61f, 0.12f, Clear - 0.05f, -0.24f, 1.0f), new Put(0.69f, 0.12f, Clear, 0.0f, 0.5f), new Put(0.76f, 0.11f, Clear - 0.12f, 0.22f, 0.2f), new Put(0.89f, 0.10f, 0, 0.44f), new Put(1, 0.10f, 0, 0.44f)))
        .Hand(L, Space.Floor, Seen(false, S(0, 0.30f, 0.80f, -0.10f, OutFor), S(0.16f, 0.31f, BathWay.Rim + 0.035f, 0.0f, OnRim), S(0.54f, 0.31f, BathWay.Rim + 0.035f, 0.0f, OnRim), S(0.78f, 0.36f, 0.86f, 0.24f, OutFor), S(1, 0.25f, 0.80f, 0.42f, OutFor)))
        .Hand(R, Space.Floor, Seen(false, S(0, 0.30f, 0.80f, -0.10f, OutFor), S(0.16f, 0.29f, BathWay.Rim + 0.035f, 0.0f, OnRim), S(0.60f, 0.29f, BathWay.Rim + 0.035f, 0.0f, OnRim), S(0.82f, 0.36f, 0.86f, 0.26f, OutFor), S(1, 0.25f, 0.80f, 0.42f, OutFor)))
        .Keys(Rig.Spine, Ch.RX, (0, 0.08f), (0.2f, 0.32f), (0.5f, 0.40f), (0.78f, 0.12f), (1, 0.02f)).Keys(Rig.Chest, Ch.RX, (0, 0), (0.24f, 0.14f), (0.55f, 0.16f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0.1f), (0.5f, -0.02f), (1, 0));

    const float SideRim = 0.345f, OnTop = BathWay.Rim + 0.035f, Heel = 0.72f;
    /// <summary>Down with a hand on either side, the seat back and the legs slid out ahead.</summary>
    static Clip BathDown() => Step("bath down", BathWay.Down)
        .Borne(Bear.Limbs, new Put(0, 0, 1.135f, 0, 0.04f), new Put(0.3f, 0, 1.08f, -0.03f, 0.20f), new Put(0.58f, 0, 0.70f, -0.08f, 0.30f), new Put(0.86f, 0, 0.30f, 0, -0.08f), new Put(1, 0, 0.27f, 0, -0.28f))
        .Foot(L, false, new Put(0, 0.10f, TubFloor, 0.04f), new Put(0.12f, 0.10f, TubFloor + 0.05f, 0.05f, 0.2f), new Put(0.24f, 0.10f, TubFloor, 0.10f), new Put(0.55f, 0.10f, TubFloor, 0.26f), new Put(0.85f, 0.10f, TubFloor + 0.03f, 0.56f, -0.3f), new Put(1, 0.09f, TubFloor + 0.05f, Heel, -0.55f))
        .Foot(R, false, new Put(0, 0.10f, TubFloor, 0.02f), new Put(0.2f, 0.10f, TubFloor, 0.04f, 0.1f), new Put(0.31f, 0.10f, TubFloor + 0.05f, 0.08f, 0.2f), new Put(0.42f, 0.10f, TubFloor, 0.18f), new Put(0.60f, 0.10f, TubFloor, 0.28f), new Put(0.88f, 0.10f, TubFloor + 0.03f, 0.56f, -0.3f), new Put(1, 0.09f, TubFloor + 0.05f, Heel - 0.02f, -0.55f))
        .Hand(L, Space.Floor, S(0, 0.33f, 0.80f, 0.09f, OutFor), S(0.36f, SideRim, OnTop, 0.12f, OnRim), S(0.86f, SideRim, OnTop, 0.02f, OnRim), S(1, SideRim, OnTop, 0.06f, OnRim))
        .Hand(R, Space.Floor, S(0, 0.33f, 0.80f, 0.09f, OutFor), S(0.36f, SideRim, OnTop, 0.12f, OnRim), S(0.86f, SideRim, OnTop, 0.02f, OnRim), S(1, SideRim, OnTop, 0.06f, OnRim))
        .Keys(Rig.Spine, Ch.RX, (0, 0.08f), (0.35f, 0.36f), (0.65f, 0.30f), (1, -0.10f)).Keys(Rig.Chest, Ch.RX, (0, 0), (0.4f, 0.12f), (1, 0)).Keys(Rig.Neck, Ch.RX, (0, 0.05f), (1, 0.12f)).Keys(Rig.Head, Ch.RX, (0, 0.12f), (0.6f, 0.05f), (1, 0.04f));

    static Clip BathRise() => Step("bath rise", BathWay.Up)
        .Borne(Bear.Limbs, new Put(0, 0, 0.27f, 0, -0.28f), new Put(0.18f, 0, 0.28f, 0.03f, 0.10f), new Put(0.36f, 0, 0.52f, 0.02f, 0.42f), new Put(0.58f, 0, 0.98f, -0.02f, 0.26f), new Put(0.8f, 0, 1.12f, 0, 0.10f), new Put(1, 0, 1.135f, 0, 0.04f))
        .Foot(L, false, new Put(0, 0.09f, TubFloor + 0.05f, Heel, -0.55f), new Put(0.2f, 0.10f, TubFloor + 0.02f, 0.40f, -0.1f), new Put(0.36f, 0.10f, TubFloor, 0.24f), new Put(0.62f, 0.10f, TubFloor, 0.14f), new Put(0.72f, 0.10f, TubFloor + 0.05f, 0.12f, 0.2f), new Put(0.82f, 0.10f, TubFloor, 0.10f), new Put(1, 0.10f, TubFloor, 0.10f))
        .Foot(R, false, new Put(0, 0.09f, TubFloor + 0.05f, Heel - 0.02f, -0.55f), new Put(0.2f, 0.10f, TubFloor + 0.02f, 0.36f, -0.1f), new Put(0.36f, 0.10f, TubFloor, 0.20f), new Put(0.74f, 0.10f, TubFloor, 0.12f, 0.1f), new Put(0.86f, 0.10f, TubFloor + 0.05f, 0.11f, 0.2f), new Put(0.97f, 0.10f, TubFloor, 0.10f), new Put(1, 0.10f, TubFloor, 0.10f))
        .Hand(L, Space.Floor, S(0, SideRim, OnTop, 0.06f, OnRim), S(0.2f, SideRim, OnTop, 0.10f, OnRim), S(0.56f, SideRim, OnTop, 0.12f, OnRim), S(0.8f, 0.34f, 0.80f, 0.16f, OutFor), S(1, 0.30f, 0.80f, 0.23f, OutFor))
        .Hand(R, Space.Floor, S(0, SideRim, OnTop, 0.06f, OnRim), S(0.2f, SideRim, OnTop, 0.10f, OnRim), S(0.52f, SideRim, OnTop, 0.12f, OnRim), S(0.8f, 0.34f, 0.80f, 0.16f, OutFor), S(1, 0.30f, 0.80f, 0.23f, OutFor))
        .Keys(Rig.Spine, Ch.RX, (0, -0.10f), (0.25f, 0.30f), (0.5f, 0.38f), (0.8f, 0.14f), (1, 0.08f)).Keys(Rig.Chest, Ch.RX, (0, 0), (0.35f, 0.14f), (1, 0)).Keys(Rig.Neck, Ch.RX, (0, 0.12f), (0.4f, 0), (1, 0.05f)).Keys(Rig.Head, Ch.RX, (0, 0.04f), (0.35f, -0.12f), (1, 0.12f));

    static Clip InTub(this Clip c, float lean, float breath, params Put[] left) => c
        .Borne(Bear.Limbs, new Put(0, 0, 0.27f, 0, lean), new Put(0.5f, 0, 0.27f + breath, 0, lean + breath))
        .Foot(L, false, left.Length > 0 ? left : [new Put(0, 0.09f, TubFloor + 0.05f, Heel, -0.55f)])
        .Foot(R, false, new Put(0, 0.09f, TubFloor + 0.05f, Heel - 0.02f, -0.55f));

    /// <summary>Back against the end, an arm along either side, and now and then a foot out of the foam.</summary>
    static Clip Soak() => Loop("soak", 9)
        .InTub(-0.28f, 0.015f, new Put(0, 0.09f, TubFloor + 0.05f, Heel, -0.55f), new Put(0.3f, 0.09f, TubFloor + 0.05f, Heel, -0.55f), new Put(0.42f, 0.10f, 0.47f, Heel - 0.02f, -1.1f), new Put(0.52f, 0.10f, 0.49f, Heel - 0.02f, -0.75f), new Put(0.60f, 0.10f, 0.48f, Heel - 0.02f, -1.15f), new Put(0.75f, 0.09f, TubFloor + 0.05f, Heel, -0.55f))
        .Keys(Rig.Spine, Ch.RX, (0, -0.10f), (0.5f, -0.07f)).Set(Rig.Neck, Ch.RX, 0.12f).Keys(Rig.Head, Ch.RX, (0, 0.02f), (0.2f, -0.08f), (0.5f, 0.08f), (0.8f, -0.06f)).Keys(Rig.Head, Ch.RZ, (0, 0.07f), (0.5f, -0.04f))
        .Hand(L, Space.Floor, S(0, SideRim, OnTop, 0.07f, OnRim), S(0.5f, SideRim, OnTop, 0.075f, OnRim))
        .Hand(R, Space.Floor, S(0, SideRim, OnTop, 0.05f, OnRim), S(0.5f, SideRim, OnTop, 0.055f, OnRim));

    static readonly Hold AroundShin = new(V(-0.55f, -0.8f, 0.2f), V(-0.5f, 0.1f, -0.85f), V(0.8f, -0.4f, -0.3f), Fist.Relaxed);
    /// <summary>One knee drawn up out of the foam and washed from there to the ankle and back with both hands.</summary>
    static Clip WashLegSeated() => Loop("wash leg seated", 3.2f)
        .InTub(-0.02f, 0.02f, new Put(0, 0.08f, 0.44f, 0.56f, -0.35f), new Put(0.5f, 0.08f, 0.47f, 0.57f, -0.5f))
        .Keys(Rig.Spine, Ch.RX, (0, 0.20f), (0.5f, 0.42f)).Keys(Rig.Chest, Ch.RX, (0, 0.06f), (0.5f, 0.16f)).Keys(Rig.Head, Ch.RX, (0, 0.12f), (0.5f, 0.05f)).Keys(Rig.Chest, Ch.RY, (0, 0.08f), (0.5f, 0.12f))
        .Hand(L, Space.Knee, S(0, 0.055f, -0.02f, 0.03f, AroundShin), S(0.5f, 0.055f, -0.10f, 0.19f, AroundShin))
        .Hand(R, Space.Floor, S(0, -0.02f, 0.62f, 0.38f, AroundShin), S(0.5f, -0.02f, 0.58f, 0.52f, AroundShin));

    // ---- the toilet ------------------------------------------------------------------------------

    static readonly Hold Waistband = new(V(-0.25f, -0.9f, 0.2f), V(-0.95f, 0.15f, 0.1f), V(0.6f, 0.2f, -0.9f), Fist.Grip);
    /// <summary>The thumbs in the waistband and down with it, the body bending after.</summary>
    static Clip LowerTrousers() => Once("lower trousers", 0.95f).To(Rig.Spine, Ch.RX, 0.24f, 0.45f, 0.7f).To(Rig.Head, Ch.RX, 0.14f)
        .Reach(L, Space.Chest, 0.26f, 0.74f, S(0.1f, 0.0f, -0.42f, 0.04f, Waistband), S(0.3f, 0.0f, -0.42f, 0.05f, Waistband), S(0.8f, 0.0f, -0.50f, 0.26f, Waistband))
        .Reach(R, Space.Chest, 0.26f, 0.74f, S(0.1f, 0.0f, -0.42f, 0.04f, Waistband), S(0.3f, 0.0f, -0.42f, 0.05f, Waistband), S(0.8f, 0.0f, -0.50f, 0.26f, Waistband));
    /// <summary>Up again with it, a tug and a wriggle at the end.</summary>
    static Clip DrawUpTrousers() => Once("draw up trousers", 0.9f).To(Rig.Spine, Ch.RX, 0.16f, 0.2f, 0.4f).To(Rig.Head, Ch.RX, 0.16f).Keys(Rig.Hips, Ch.RY, (0, 0), (0.5f, 0.08f), (0.7f, -0.08f), (1, 0))
        .Reach(L, Space.Chest, 0.26f, 0.73f, S(0.05f, 0.0f, -0.50f, 0.2f, Waistband), S(0.45f, 0.0f, -0.40f, 0.05f, Waistband), S(0.75f, 0.0f, -0.38f, 0.05f, Waistband))
        .Reach(R, Space.Chest, 0.26f, 0.73f, S(0.05f, 0.0f, -0.50f, 0.2f, Waistband), S(0.45f, 0.0f, -0.40f, 0.05f, Waistband), S(0.75f, 0.0f, -0.37f, 0.05f, Waistband));
    static readonly Hold OnButton = new(V(-0.1f, -0.45f, 0.9f), V(0, -0.9f, -0.45f), V(0.6f, -0.6f, -0.4f), Fist.Flat);
    /// <summary>Bent over the seat to the button on top of the cistern (0.81 high, 0.73 ahead of where they stand).</summary>
    static Clip PressFlush() => Once("press flush", 1.0f).Keys(Rig.Hips, Ch.PZ, (0, 0), (0.45f, -0.05f), (0.7f, -0.05f), (1, 0)).To(Rig.Hips, Ch.RX, 0.26f, 0.42f, 0.7f).To(Rig.Spine, Ch.RX, 0.34f, 0.42f, 0.7f).To(Rig.Chest, Ch.RX, 0.12f, 0.42f, 0.7f).To(Rig.Chest, Ch.RY, 0.28f, 0.42f, 0.7f).To(Rig.Head, Ch.RX, -0.12f, 0.42f, 0.7f)
        .Reach(R, Space.Floor, 0.4f, 0.72f, S(0.1f, 0.06f, 0.90f, 0.50f, OnButton), S(0.44f, 0.0f, 0.865f, 0.645f, OnButton), S(0.56f, 0.0f, 0.848f, 0.65f, OnButton), S(0.70f, 0.0f, 0.875f, 0.645f, OnButton));

    static Clip[] Washroom() => [BathIn("bath in", 0), BathIn("bath in, small", 0.24f), BathDown(), WashLegSeated(), BathRise(), BathOut("bath out", 0), BathOut("bath out, small", 0.24f)];
}
