using System;
using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>
/// Hearth's motion library, authored here as keyframes. Values are offsets over each body's own base
/// pose (its arm hang, stance and seat), turned about the parent's axes: x forward/back (negative
/// swings a limb forward, bends the spine back; positive bends a knee, flexes the spine forward, points
/// the toes), y about up, z out to the side. Hips offsets are body metres.
/// <para>A walk cycle starts at the left heel's strike. Its feet are drawn by the angle they make with
/// the ground (<see cref="FootWorld"/>), and the foot bone's own turn is worked out from the leg above.</para>
/// </summary>
public static class Clips
{
    // ---- Locomotion ------------------------------------------------------------------------------

    /// <summary>A slow amble (about 0.7 m/s).</summary>
    public static readonly Clip Stroll = Gaits("stroll",
        leg: [(0, -0.27f), (0.15f, -0.17f), (0.3f, -0.03f), (0.45f, 0.12f), (0.56f, 0.2f), (0.66f, 0.1f), (0.8f, -0.15f), (0.92f, -0.29f)],
        knee: [(0, 0.04f), (0.1f, 0.13f), (0.3f, 0.05f), (0.48f, 0.15f), (0.64f, 0.72f), (0.8f, 0.42f), (0.93f, 0.06f)],
        foot: [(0, -0.18f), (0.08f, 0), (0.42f, 0), (0.54f, 0.25f), (0.62f, 0.55f), (0.72f, 0.25f), (0.86f, -0.05f), (0.95f, -0.15f)],
        arm: 0.14f, elbow: -0.08f, elbowSwing: 0.1f, twist: 0.05f, tilt: 0.025f, shift: 0.014f, lean: 0.025f);

    /// <summary>The everyday walk (about 1.5 m/s).</summary>
    public static readonly Clip Walk = Gaits("walk",
        leg: [(0, -0.46f), (0.15f, -0.27f), (0.3f, -0.05f), (0.45f, 0.19f), (0.55f, 0.34f), (0.65f, 0.17f), (0.8f, -0.29f), (0.92f, -0.51f)],
        knee: [(0, 0.04f), (0.1f, 0.2f), (0.3f, 0.08f), (0.5f, 0.3f), (0.65f, 1.05f), (0.8f, 0.65f), (0.92f, 0.1f)],
        foot: [(0, -0.25f), (0.08f, 0), (0.4f, 0), (0.52f, 0.35f), (0.6f, 0.75f), (0.7f, 0.35f), (0.85f, -0.05f), (0.95f, -0.2f)],
        arm: 0.3f, elbow: -0.18f, elbowSwing: 0.22f, twist: 0.09f, tilt: 0.035f, shift: 0.012f, lean: 0.045f);

    /// <summary>A run (about 3.4 m/s): a short stance, a high heel in the swing, bent elbows and a forward lean.</summary>
    public static readonly Clip Run = Gaits("run",
        leg: [(0, -0.55f), (0.1f, -0.38f), (0.25f, 0.08f), (0.38f, 0.42f), (0.5f, 0.3f), (0.65f, -0.3f), (0.82f, -0.75f), (0.93f, -0.65f)],
        knee: [(0, 0.2f), (0.1f, 0.5f), (0.25f, 0.3f), (0.38f, 0.35f), (0.55f, 1.6f), (0.7f, 1.75f), (0.84f, 0.9f), (0.95f, 0.3f)],
        foot: [(0, -0.12f), (0.08f, 0), (0.22f, 0.1f), (0.36f, 0.8f), (0.5f, 0.7f), (0.7f, 0.1f), (0.88f, -0.1f)],
        arm: 0.6f, elbow: -1.15f, elbowSwing: 0.18f, twist: 0.12f, tilt: 0.03f, shift: 0.008f, lean: 0.14f);

    /// <summary>The three gaits along the ground speed (m/s).</summary>
    public static readonly BlendSpace1D Locomotion = new((0.6f, Stroll), (1.5f, Walk), (3.4f, Run));

    /// <summary>Below this speed the body stands; above it, it walks.</summary>
    public const float WalkFrom = 0.3f;

    /// <summary>The foot bone's turn for a ground angle at a key, given the leg and knee above it.</summary>
    static Clip Gaits(string name, (float, float)[] leg, (float, float)[] knee, (float, float)[] foot,
        float arm, float elbow, float elbowSwing, float twist, float tilt, float shift, float lean)
    {
        var c = new Clip { Name = name, Seconds = 1, Loop = true };
        c.Keys(Rig.LegL, Ch.RX, leg);
        c.Keys(Rig.ShinL, Ch.RX, knee);
        // The foot as the ground sees it: its own turn is that less the leg's and the knee's.
        var footKeys = new (float, float)[foot.Length];
        for (int i = 0; i < foot.Length; i++)
        {
            var (t, world) = foot[i];
            footKeys[i] = (t, FootWorld(world, c.Value(Rig.LegL, Ch.RX, t), c.Value(Rig.ShinL, Ch.RX, t)));
        }
        c.Keys(Rig.FootL, Ch.RX, footKeys);
        // Arms swing against the legs, a touch late; the elbow bends more as the arm comes forward.
        c.Keys(Rig.ArmL, Ch.RX, (0.03f, arm), (0.28f, 0), (0.53f, -arm), (0.78f, 0));
        c.Keys(Rig.ForeL, Ch.RX, (0.03f, elbow + elbowSwing * 0.4f), (0.28f, elbow), (0.53f, elbow - elbowSwing), (0.78f, elbow));
        c.Keys(Rig.HandL, Ch.RX, (0.1f, 0.08f), (0.6f, -0.08f));
        c.MirrorLimbs(0.5f);
        // The pelvis turns with the leg that swings forward and drops on the swinging side; the
        // shoulders turn against it; the weight moves over the standing foot.
        c.Keys(Rig.Hips, Ch.RY, (0, -twist), (0.25f, 0), (0.5f, twist), (0.75f, 0));
        c.Keys(Rig.Spine, Ch.RY, (0, twist * 0.8f), (0.25f, 0), (0.5f, -twist * 0.8f), (0.75f, 0));
        c.Keys(Rig.Chest, Ch.RY, (0, twist * 0.75f), (0.25f, 0), (0.5f, -twist * 0.75f), (0.75f, 0));
        c.Keys(Rig.Head, Ch.RY, (0, -twist * 0.5f), (0.25f, 0), (0.5f, twist * 0.5f), (0.75f, 0));
        c.Keys(Rig.Hips, Ch.RZ, (0.15f, tilt), (0.4f, 0), (0.65f, -tilt), (0.9f, 0));
        c.Keys(Rig.LegL, Ch.RZ, (0.15f, -tilt), (0.4f, 0), (0.65f, tilt), (0.9f, 0));
        c.Keys(Rig.LegR, Ch.RZ, (0.15f, -tilt), (0.4f, 0), (0.65f, tilt), (0.9f, 0));
        c.Keys(Rig.Spine, Ch.RZ, (0.15f, -tilt * 0.7f), (0.4f, 0), (0.65f, tilt * 0.7f), (0.9f, 0));
        c.Keys(Rig.Hips, Ch.PX, (0.2f, shift), (0.45f, 0), (0.7f, -shift), (0.95f, 0));
        c.Keys(Rig.Spine, Ch.RX, (0, lean));
        c.Keys(Rig.Head, Ch.RX, (0, -lean * 0.6f), (0.25f, -lean * 0.6f + 0.012f), (0.5f, -lean * 0.6f), (0.75f, -lean * 0.6f + 0.012f));
        return c;
    }

    /// <summary>The foot bone's own turn that sets the sole at <paramref name="world"/> to the ground (toes down positive).</summary>
    public static float FootWorld(float world, float leg, float knee) => world - leg - knee;

    // ---- Standing, sitting, lying ----------------------------------------------------------------

    /// <summary>Standing at rest: a slow sway over the standing leg, the shoulders settling, the hands easing.</summary>
    public static readonly Clip Idle = new Clip { Name = "idle", Seconds = 9.5f, Loop = true }
        .Keys(Rig.Hips, Ch.PX, (0, 0), (0.3f, 0.006f), (0.55f, 0.002f), (0.8f, -0.004f))
        .Keys(Rig.Hips, Ch.RZ, (0, 0), (0.3f, 0.008f), (0.55f, 0.002f), (0.8f, -0.006f))
        .Keys(Rig.Spine, Ch.RZ, (0, 0), (0.3f, -0.01f), (0.55f, -0.002f), (0.8f, 0.008f))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.4f, 0.012f), (0.7f, -0.006f))
        .Keys(Rig.Chest, Ch.RY, (0, 0), (0.35f, 0.025f), (0.7f, -0.02f))
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.25f, 0.02f), (0.6f, -0.015f))
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.45f, -0.02f), (0.8f, 0.015f))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.5f, -0.06f))
        .Keys(Rig.ForeR, Ch.RX, (0, -0.04f), (0.65f, 0.02f))
        .Keys(Rig.HandL, Ch.RZ, (0, 0), (0.4f, 0.05f), (0.75f, -0.03f))
        .Keys(Rig.HandR, Ch.RZ, (0, 0), (0.55f, -0.05f), (0.85f, 0.03f));

    /// <summary>Seated at rest: settling into the seat and out, the hands shifting on the thighs.</summary>
    public static readonly Clip SitIdle = new Clip { Name = "sit idle", Seconds = 11, Loop = true }
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.3f, 0.035f), (0.6f, 0.01f), (0.85f, -0.015f))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.35f, 0.02f), (0.7f, -0.01f))
        .Keys(Rig.Spine, Ch.RZ, (0, 0), (0.45f, 0.015f), (0.8f, -0.01f))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.3f, -0.03f), (0.6f, 0.02f))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.5f, -0.07f))
        .Keys(Rig.ForeR, Ch.RX, (0, -0.05f), (0.6f, 0.02f))
        .Keys(Rig.HandL, Ch.RX, (0, 0), (0.4f, 0.06f));

    /// <summary>Asleep: the chest rising slowly (the breath layer runs deeper), a small settling of the head.</summary>
    public static readonly Clip SleepIdle = new Clip { Name = "sleep idle", Seconds = 14, Loop = true }
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.5f, 0.03f))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.5f, 0.02f));

    /// <summary>Talking where they stand: a slow weight shift and a living chest under the gestures.</summary>
    public static readonly Clip TalkIdle = new Clip { Name = "talk idle", Seconds = 6, Loop = true }
        .Keys(Rig.Hips, Ch.PX, (0, 0), (0.4f, 0.004f), (0.75f, -0.003f))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.3f, 0.015f), (0.7f, -0.01f))
        .Keys(Rig.Chest, Ch.RY, (0, 0), (0.5f, 0.03f))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.3f, -0.1f), (0.65f, 0.05f))
        .Keys(Rig.HandR, Ch.RZ, (0, 0), (0.4f, 0.08f), (0.8f, -0.05f));

    /// <summary>At a desk or a counter: the hands working in small bursts, the head following them.</summary>
    public static readonly Clip WorkIdle = new Clip { Name = "work idle", Seconds = 4, Loop = true }
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.3f, 0.06f), (0.55f, -0.04f), (0.8f, 0.02f))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.5f, 0.04f))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.5f, 0.02f))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.1f, -0.05f), (0.2f, 0.02f), (0.3f, -0.04f), (0.5f, 0), (0.62f, -0.05f), (0.75f, 0.01f))
        .Keys(Rig.ForeR, Ch.RX, (0.05f, 0), (0.15f, -0.05f), (0.27f, 0.02f), (0.45f, -0.03f), (0.7f, 0), (0.82f, -0.05f));

    // ---- Transitions (keyed by how far the change has gone, 0..1) --------------------------------

    /// <summary>Sitting down: lean forward over the knees as the hips drop, hands reaching for the seat, then sit back.</summary>
    public static readonly Clip SitDown = new Clip { Name = "sit down", Seconds = 1 }
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.45f, 0.32f), (0.8f, 0.12f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.45f, 0.1f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.45f, -0.22f), (1, 0))
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.5f, -0.35f), (1, 0))
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.5f, -0.35f), (1, 0))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.5f, -0.25f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.5f, -0.25f), (1, 0));

    /// <summary>Standing up: weight forward over the feet, a push from the hands, then upright.</summary>
    public static readonly Clip StandUp = new Clip { Name = "stand up", Seconds = 1 }
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.35f, 0.42f), (0.7f, 0.15f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.35f, 0.12f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.35f, -0.25f), (1, 0))
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.3f, 0.15f), (0.6f, -0.1f), (1, 0))
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.3f, 0.15f), (0.6f, -0.1f), (1, 0))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.3f, -0.3f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.3f, -0.3f), (1, 0));

    // ---- Gestures (one-shots over the upper body) ------------------------------------------------

    /// <summary>A beat with the talking hand, twice.</summary>
    public static readonly Clip Beat = new Clip { Name = "beat", Seconds = 1.3f, Upper = true }
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.22f, -0.28f), (0.42f, 0.06f), (0.62f, -0.22f), (0.82f, 0.03f), (1, 0))
        .Keys(Rig.HandR, Ch.RX, (0, 0), (0.22f, 0.15f), (0.42f, -0.1f), (0.62f, 0.12f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.42f, 0.05f), (0.82f, 0.03f), (1, 0));

    /// <summary>Both hands open, palms up, a little apart: "you see?"</summary>
    public static readonly Clip Open = new Clip { Name = "open", Seconds = 1.9f, Upper = true }
        .Keys(Rig.ArmL, Ch.RZ, (0, 0), (0.3f, -0.22f), (0.7f, -0.2f), (1, 0))
        .Keys(Rig.ArmR, Ch.RZ, (0, 0), (0.3f, 0.12f), (0.7f, 0.1f), (1, 0))
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.3f, -0.25f), (0.7f, -0.22f), (1, 0))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.3f, -0.75f), (0.7f, -0.7f), (1, 0))
        .Keys(Rig.ForeL, Ch.RY, (0, 0), (0.3f, 0.5f), (0.7f, 0.5f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.3f, 0.12f), (0.7f, 0.1f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.3f, -0.03f), (1, 0))
        .Keys(Rig.Head, Ch.RZ, (0, 0), (0.35f, 0.06f), (1, 0));

    /// <summary>A shrug: shoulders up (the chest and neck stand in for them), head tipped, hands out.</summary>
    public static readonly Clip Shrug = new Clip { Name = "shrug", Seconds = 1.4f, Upper = true }
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.35f, -0.05f), (0.65f, -0.05f), (1, 0))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.35f, -0.06f), (0.65f, -0.06f), (1, 0))
        .Keys(Rig.Head, Ch.RZ, (0, 0), (0.35f, 0.13f), (0.65f, 0.12f), (1, 0))
        .Keys(Rig.ArmL, Ch.RZ, (0, 0), (0.35f, -0.16f), (0.65f, -0.16f), (1, 0))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.35f, -0.5f), (0.65f, -0.5f), (1, 0))
        .Keys(Rig.ForeL, Ch.RY, (0, 0), (0.35f, 0.4f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.35f, 0.15f), (1, 0));

    /// <summary>A point with the talking hand toward the one listening.</summary>
    public static readonly Clip Point = new Clip { Name = "point", Seconds = 1.6f, Upper = true }
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.3f, -0.35f), (0.7f, -0.32f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.3f, 0.3f), (0.45f, 0.2f), (0.6f, 0.3f), (1, 0))
        .Keys(Rig.Chest, Ch.RY, (0, 0), (0.3f, 0.06f), (1, 0));

    /// <summary>A hand to the chest: "me", or "I mean it".</summary>
    public static readonly Clip Heart = new Clip { Name = "heart", Seconds = 2, Upper = true }
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.3f, -0.3f), (0.7f, -0.3f), (1, 0))
        .Keys(Rig.ArmL, Ch.RZ, (0, 0), (0.3f, 0.2f), (0.7f, 0.2f), (1, 0))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.3f, -1.35f), (0.7f, -1.35f), (1, 0))
        .Keys(Rig.ForeL, Ch.RY, (0, 0), (0.3f, -0.4f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.35f, 0.03f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.35f, 0.05f), (1, 0));

    /// <summary>A nod: listening, agreeing.</summary>
    public static readonly Clip Nod = new Clip { Name = "nod", Seconds = 1.1f, Upper = true }
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.2f, 0.1f), (0.4f, -0.02f), (0.6f, 0.08f), (0.8f, 0), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.2f, 0.08f), (0.4f, -0.02f), (0.6f, 0.06f), (1, 0));

    /// <summary>The head tipped while listening.</summary>
    public static readonly Clip Tilt = new Clip { Name = "tilt", Seconds = 2.4f, Upper = true }
        .Keys(Rig.Head, Ch.RZ, (0, 0), (0.25f, 0.11f), (0.75f, 0.1f), (1, 0))
        .Keys(Rig.Neck, Ch.RZ, (0, 0), (0.25f, 0.04f), (1, 0));

    /// <summary>A laugh: the head back, the chest bouncing.</summary>
    public static readonly Clip Laugh = new Clip { Name = "laugh", Seconds = 1.7f, Upper = true }
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.18f, -0.16f), (0.6f, -0.1f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.15f, -0.04f), (0.27f, 0.03f), (0.39f, -0.03f), (0.51f, 0.03f), (0.63f, -0.02f), (0.75f, 0.02f), (1, 0))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.5f, 0.03f), (1, 0))
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.3f, -0.08f), (1, 0))
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.3f, -0.08f), (1, 0));

    /// <summary>A sigh: chest down, head down, shoulders let go.</summary>
    public static readonly Clip Sigh = new Clip { Name = "sigh", Seconds = 2.2f, Upper = true }
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.25f, -0.04f), (0.6f, 0.06f), (1, 0))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.6f, 0.1f), (1, 0))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.6f, 0.04f), (1, 0));

    /// <summary>Looking up from the work and leaning back, then down to it again.</summary>
    public static readonly Clip LookUp = new Clip { Name = "look up", Seconds = 2.8f, Upper = true }
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.3f, -0.07f), (0.7f, -0.06f), (1, 0))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.3f, -0.1f), (0.7f, -0.09f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.3f, -0.12f), (0.7f, -0.1f), (1, 0))
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.4f, 0.15f), (0.7f, 0.12f), (1, 0));

    /// <summary>A stretch: the shoulders rolled back, the chest open, the neck turned.</summary>
    public static readonly Clip Stretch = new Clip { Name = "stretch", Seconds = 3, Upper = true }
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.35f, -0.1f), (0.65f, -0.1f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.35f, -0.08f), (0.65f, -0.08f), (1, 0))
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.35f, 0.25f), (0.65f, 0.25f), (1, 0))
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.35f, 0.25f), (0.65f, 0.25f), (1, 0))
        .Keys(Rig.Neck, Ch.RZ, (0, 0), (0.4f, 0.12f), (0.6f, -0.1f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.35f, -0.12f), (1, 0));

    /// <summary>Asleep, a turn and a settle.</summary>
    public static readonly Clip Stir = new Clip { Name = "stir", Seconds = 3.2f, Upper = true }
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.4f, -0.12f), (1, 0))
        .Keys(Rig.Chest, Ch.RY, (0, 0), (0.4f, 0.04f), (1, 0))
        .Keys(Rig.ArmR, Ch.RZ, (0, 0), (0.4f, -0.08f), (1, 0));

    /// <summary>Glancing at a wrist: standing and waiting.</summary>
    public static readonly Clip Watch = new Clip { Name = "watch", Seconds = 2.4f, Upper = true }
        .Keys(Rig.ArmL, Ch.RX, (0, 0), (0.3f, -0.45f), (0.7f, -0.45f), (1, 0))
        .Keys(Rig.ArmL, Ch.RZ, (0, 0), (0.3f, 0.25f), (0.7f, 0.25f), (1, 0))
        .Keys(Rig.ForeL, Ch.RX, (0, 0), (0.3f, -1.2f), (0.7f, -1.2f), (1, 0))
        .Keys(Rig.ForeL, Ch.RY, (0, 0), (0.3f, -0.9f), (0.7f, -0.9f), (1, 0))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.35f, 0.14f), (0.7f, 0.14f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.35f, 0.18f), (0.7f, 0.16f), (1, 0))
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.35f, 0.18f), (0.7f, 0.18f), (1, 0));

    /// <summary>The hand to the back of the neck: tired, unsure.</summary>
    public static readonly Clip RubNeck = new Clip { Name = "rub neck", Seconds = 2.6f, Upper = true }
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.3f, -0.6f), (0.75f, -0.6f), (1, 0))
        .Keys(Rig.ArmR, Ch.RZ, (0, 0), (0.3f, 0.9f), (0.75f, 0.9f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.3f, -1.9f), (0.45f, -1.8f), (0.6f, -1.95f), (0.75f, -1.9f), (1, 0))
        .Keys(Rig.Neck, Ch.RX, (0, 0), (0.35f, 0.12f), (0.75f, 0.1f), (1, 0))
        .Keys(Rig.Head, Ch.RZ, (0, 0), (0.4f, -0.08f), (1, 0));

    /// <summary>A wave: the hand up beside the head, the forearm swung side to side.</summary>
    public static readonly Clip Wave = new Clip { Name = "wave", Seconds = 1.9f, Upper = true }
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.22f, -0.25f), (0.78f, -0.25f), (1, 0))
        .Keys(Rig.ArmR, Ch.RZ, (0, 0), (0.22f, -0.8f), (0.78f, -0.8f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.22f, -0.35f), (0.78f, -0.35f), (1, 0))
        .Keys(Rig.ForeR, Ch.RZ, (0, 0), (0.24f, -1.85f), (0.36f, -2.25f), (0.48f, -1.8f), (0.6f, -2.25f), (0.74f, -1.9f), (1, 0))
        .Keys(Rig.Chest, Ch.RZ, (0, 0), (0.3f, 0.03f), (0.75f, 0.03f), (1, 0))
        .Keys(Rig.Head, Ch.RZ, (0, 0), (0.3f, -0.06f), (0.75f, -0.05f), (1, 0));

    /// <summary>Turning the face away and down: not meeting someone's eye.</summary>
    public static readonly Clip LookAway = new Clip { Name = "look away", Seconds = 2.6f, Upper = true }
        .Keys(Rig.Neck, Ch.RY, (0, 0), (0.2f, 0.3f), (0.75f, 0.28f), (1, 0))
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.2f, 0.4f), (0.75f, 0.38f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.3f, 0.1f), (0.75f, 0.12f), (1, 0))
        .Keys(Rig.Chest, Ch.RY, (0, 0), (0.25f, 0.12f), (0.75f, 0.1f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.35f, 0.03f), (1, 0));

    /// <summary>A hand held out to someone's arm, and the head leaned to them.</summary>
    public static readonly Clip Comfort = new Clip { Name = "comfort", Seconds = 3.2f, Upper = true }
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.25f, -0.95f), (0.5f, -0.9f), (0.75f, -0.95f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.25f, -0.35f), (0.38f, -0.25f), (0.5f, -0.38f), (0.62f, -0.25f), (0.75f, -0.35f), (1, 0))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.3f, 0.07f), (0.75f, 0.07f), (1, 0))
        .Keys(Rig.Head, Ch.RZ, (0, 0), (0.3f, 0.1f), (0.75f, 0.1f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.3f, 0.06f), (0.75f, 0.06f), (1, 0));

    /// <summary>A bite: the hand brought up to the mouth and down again, the head meeting it.</summary>
    public static readonly Clip Bite = new Clip { Name = "bite", Seconds = 2.4f, Upper = true }
        .Keys(Rig.ArmR, Ch.RX, (0, 0), (0.35f, -0.55f), (0.6f, -0.55f), (0.85f, -0.05f), (1, 0))
        .Keys(Rig.ArmR, Ch.RZ, (0, 0), (0.35f, -0.3f), (0.6f, -0.3f), (1, 0))
        .Keys(Rig.ForeR, Ch.RX, (0, 0), (0.35f, -1.25f), (0.6f, -1.25f), (0.85f, -0.1f), (1, 0))
        .Keys(Rig.ForeR, Ch.RY, (0, 0), (0.35f, 0.5f), (0.6f, 0.5f), (1, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.35f, 0.1f), (0.6f, 0.08f), (1, 0))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.35f, 0.05f), (1, 0));

    /// <summary>Gestures a talker picks from, with how often each comes up.</summary>
    public static readonly (Clip Clip, float Weight)[] Talking =
    [
        (Beat, 3), (Beat.Mirrored("beat left"), 1), (Open, 2), (Shrug, 1), (Point, 1), (Heart, 1), (Open.Mirrored("open right"), 1),
    ];

    /// <summary>What a listener does.</summary>
    public static readonly (Clip Clip, float Weight)[] Listening = [(Nod, 3), (Tilt, 2)];

    /// <summary>What someone standing about does now and then.</summary>
    public static readonly (Clip Clip, float Weight)[] Waiting = [(Watch, 1), (RubNeck, 1), (Stretch, 1)];

    /// <summary>Pick one of <paramref name="from"/> by weight, with <paramref name="roll"/> in 0..1.</summary>
    public static Clip Pick((Clip Clip, float Weight)[] from, double roll)
    {
        float total = 0;
        foreach (var (_, w) in from) total += w;
        float at = (float)roll * total;
        foreach (var (clip, w) in from)
        {
            if (at < w) return clip;
            at -= w;
        }
        return from[^1].Clip;
    }

    // ---- Breath ----------------------------------------------------------------------------------

    /// <summary>
    /// The breath at a point of its cycle (0..1): in over the first 40%, out over the rest, a short rest
    /// before the next. 0 is empty, 1 full.
    /// </summary>
    public static float Breath(float t)
    {
        t -= MathF.Floor(t);
        if (t < 0.4f) { float u = t / 0.4f; return u * u * (3 - 2 * u); }
        if (t < 0.9f) { float u = (t - 0.4f) / 0.5f; return 1 - u * u * (3 - 2 * u); }
        return 0;
    }

    /// <summary>The breath as a pose: the chest lifting, the spine easing back, the shoulders rising.</summary>
    public static void Breathe(PoseDelta into, float t, float depth)
    {
        float b = Breath(t) * depth;
        into[Rig.Chest, 0] -= 0.03f * b;
        into[Rig.Spine, 0] -= 0.008f * b;
        into[Rig.Neck, 0] += 0.02f * b;
        into[Rig.ArmL, 2] -= 0.012f * b;
        into[Rig.ArmR, 2] += 0.012f * b;
    }

    /// <summary>All the clips, by name (tests, and the studio's --clip=).</summary>
    public static IEnumerable<Clip> All()
    {
        yield return Stroll; yield return Walk; yield return Run;
        yield return Idle; yield return SitIdle; yield return SleepIdle; yield return TalkIdle; yield return WorkIdle;
        yield return SitDown; yield return StandUp;
        yield return Beat; yield return Open; yield return Shrug; yield return Point; yield return Heart; yield return Nod;
        yield return Tilt; yield return Laugh; yield return Sigh; yield return LookUp; yield return Stretch; yield return Stir;
        yield return Watch; yield return RubNeck; yield return Bite;
        yield return Wave; yield return LookAway; yield return Comfort;
    }
}
