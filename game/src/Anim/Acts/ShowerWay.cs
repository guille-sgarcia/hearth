using System;
using Hearth.Core.Sim;

namespace Hearth.Anim;

/// <summary>What someone has on for the moment, whatever the sim has them dressed in.</summary>
public enum Costume { Own, Towel, Swim, Sport, Lowered }

/// <summary>
/// The way through a shower, from the clothes to the towel: where they stand, which way they face, the door, the water and
/// what they have on, all from how far the use is (its stage, and what is behind and ahead of it in seconds). It asks the
/// sim for no more time than the use has, and is drawn quicker where there is little. Places are in the shower's own frame
/// (docs/swarm/FITTINGS.md): metres, the entrance toward +Z, x to the right of someone looking out of it.
/// </summary>
public static class ShowerWay
{
    /// <summary>The floor of the tray and the top of its rim, above the room's floor.</summary>
    public const float Tray = 0.073f, Rim = 0.131f;
    /// <summary>Half the tray's width and depth, and how wide the rim is.</summary>
    public const float HalfWide = 0.46f, HalfDeep = 0.44f, RimWide = 0.06f;
    /// <summary>The door's hinge (x, z) and how far it reaches from there.</summary>
    public const float HingeX = -0.431f, HingeZ = 0.428f, DoorWide = 0.86f;
    /// <summary>Where the door is opened from: past its swing.</summary>
    public const float AsideX = 0.46f, AsideZ = 1.02f;

    /// <summary>A door that folds (the stall of the furnished homes): its leaves on a track, each this wide, and how far each turns when it is open (radians).</summary>
    public const int Leaves = 4;
    public const float LeafWide = 0.212f, Folded = 1.47f;

    /// <summary>How people come to a shower: where they stand for it (its use point, in its own frame), and whether its door folds, so that nobody steps out of its way.</summary>
    public readonly record struct Approach(float X, float Z, bool Folds)
    {
        /// <summary>Straight before it, past a door that swings.</summary>
        public static readonly Approach Plain = new(0, 0.95f, false);
        /// <summary>Where the door is opened from.</summary>
        public (float X, float Z) Aside => Folds ? (X * 0.6f, 0.82f) : (AsideX, AsideZ);
        /// <summary>What the way in bends toward, between there and the middle of the tray.</summary>
        public (float X, float Z) Bend => Folds ? (0, 0.60f) : (0.1f, 0.72f);
    }

    /// <summary>Leaf <paramref name="i"/> of a folding door a share <paramref name="open"/> open: how far it turns (radians, about Y), and where its left edge is from the hinge.</summary>
    public static (float Turn, float X, float Z) Leaf(int i, float open)
    {
        float turn = Folded * open;
        return (i % 2 == 0 ? -turn : turn, i * LeafWide * MathF.Cos(turn), i % 2 == 0 ? 0 : LeafWide * MathF.Sin(turn));
    }

    /// <summary>Whether somebody there (the middle of them) stands in the way of the door as it shuts.</summary>
    public static bool InTheWay(float x, float z, bool folds)
    {
        if (z < HingeZ - 0.12f) return false;
        if (folds) return z < HingeZ + LeafWide + 0.14f && MathF.Abs(x) < 0.60f;
        float dx = x - HingeX, dz = z - HingeZ;
        return MathF.Sqrt(dx * dx + dz * dz) < DoorWide + 0.14f;
    }

    /// <summary>The nearest place out of the door's way for somebody who stands in it.</summary>
    public static (float X, float Z) Clear(float x, float z, bool folds)
    {
        if (!InTheWay(x, z, folds)) return (x, z);
        if (folds) return (x, HingeZ + LeafWide + 0.15f);
        float dx = x - HingeX, dz = MathF.Max(0.05f, z - HingeZ), by = (DoorWide + 0.15f) / MathF.Sqrt(dx * dx + dz * dz);
        return (HingeX + dx * by, HingeZ + dz * by);
    }

    public struct Moment
    {
        public float X, Z, Yaw;
        /// <summary>How far open the door is wanted, 0..1.</summary>
        public float Door;
        public bool Water;
        /// <summary>Under the water and at it: the washing itself plays (<see cref="Acts"/>).</summary>
        public bool Washing;
        public Costume Wears;
        /// <summary>The gesture that belongs here (a clip's name; "": none). Each is played once.</summary>
        public string Gesture;
    }

    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    /// <summary>How much quicker than drawn the ways in and out have to go for a hold this long (1: as drawn).</summary>
    public static float Pace(float hold) => Math.Clamp(hold / 4.2f, 0.2f, 1);
    /// <summary>Seconds of the hold (as drawn) before the water is on, and after it is off.</summary>
    public const float In = 1.25f, Out = 1.05f;

    /// <summary>Where in the way in it is drawn for whoever set about it <paramref name="late"/> seconds after the sim had them do so.</summary>
    public static (string Stage, float At) Later(string stage, float at, float late)
    {
        float enter = (float)ObjectActions.ENTER_SECONDS["bathe"], since = MathF.Max(0, (stage == "hold" ? enter + at : at) - late);
        return since < enter ? ("enter", since) : ("hold", since - enter);
    }

    /// <summary>
    /// The moment at <paramref name="stage"/>: <paramref name="at"/> seconds into it, <paramref name="left"/> to go of the hold.
    /// <paramref name="move"/>: the step of the washing under way, which says the way they face.
    /// </summary>
    public static Moment At(string? stage, float at, float left, string move = "") => At(Approach.Plain, stage, at, left, move);

    public static Moment At(in Approach from, string? stage, float at, float left, string move = "")
    {
        var (asideX, asideZ) = from.Aside;
        var m = new Moment { Yaw = MathF.PI, Gesture = "", Wears = Costume.Towel };
        if (stage == "enter")
        {
            float whole = (float)ObjectActions.ENTER_SECONDS["bathe"], u = at / whole;
            float aside = Smooth((u - 0.05f) / 0.6f);
            (m.X, m.Z) = (from.X + (asideX - from.X) * aside, from.Z + (asideZ - from.Z) * aside);
            // Once round on the spot, and the clothes are a towel.
            m.Yaw = MathF.PI + MathF.Tau * Smooth(u / 0.55f);
            m.Wears = u < 0.26f ? Costume.Own : Costume.Towel;
            m.Door = u > 0.78f ? 1 : 0;
            m.Gesture = u < 0.5f ? "whirl" : u > 0.56f ? "pull door" : "";
            return m;
        }
        if (stage == "exit")
        {
            float whole = (float)ObjectActions.EXIT_SECONDS["bathe"], on = Math.Clamp(at / whole / 0.9f, 0, 1), u = Smooth(on);
            // (Further to go, round whatever stands there: at a steadier pace.)
            if (from.Folds) u = (on + u) / 2;
            // (Straight out between the leaves, and then to the side, where there is a basin before it.)
            m.X = from.Folds ? from.X * Smooth((u - 0.25f) / 0.5f) : from.X * u + 0.14f * MathF.Sin(MathF.PI * u);
            (m.Z, m.Yaw, m.Door) = (from.Z * u, 0, 1);
            return m;
        }
        float k = Pace(at + left);
        if (left <= Out * k && at > In * k)
        {
            float u = 1 - left / (Out * k);
            m.Yaw = 0;
            m.Wears = u < 0.42f ? Costume.Swim : Costume.Towel;
            m.Door = u > 0.72f ? 1 : 0;
            m.Gesture = u < 0.2f ? "" : u < 0.9f ? "tuck towel" : "";
            return m;
        }
        float w = at / (In * k);
        // Round the open door and over the rim.
        float p = Smooth(w / 0.72f), q = 1 - p;
        var (bendX, bendZ) = from.Bend;
        (m.X, m.Z) = (q * q * asideX + 2 * q * p * bendX, q * q * asideZ + 2 * q * p * bendZ);
        m.Door = w < 0.62f ? 1 : 0;
        m.Wears = w < 0.95f ? Costume.Towel : Costume.Swim;
        m.Gesture = w is > 0.55f and < 0.8f ? "draw door to" : "";
        m.Water = w >= 1;
        m.Washing = w >= 1.04f;
        // The hair is washed with the back to the water, the face rinsed in it; between them they turn about.
        if (m.Washing) (m.Yaw, _, _) = Room(move);
        return m;
    }

    /// <summary>
    /// Which way they face for a step of the washing and how far off the middle they stand (metres), so that the elbows have the
    /// cabin's corners and nobody's come through the glass, whatever they are built like.
    /// </summary>
    public static (float Yaw, float X, float Z) Room(string move) => move switch
    {
        "wash hair" or "wash front" => (0.65f, -0.05f, -0.02f),
        "scrub arms" => (MathF.PI / 2 + 0.5f, -0.10f, 0.02f),
        "wash back" => (3.54f, -0.04f, -0.04f),
        "sing to the bottle" => (-0.3f, -0.05f, -0.08f),
        "rinse" => (2.5f, 0, 0),
        _ => (MathF.PI, 0, 0),
    };

    /// <summary>How far from the middle a joint may be, for the arm round it to stay off the glass.</summary>
    public const float Reach = 0.385f;
    /// <summary>In the cabin, and whether the door is shut behind them: from when they are over the rim until it is opened to them.</summary>
    public static (bool In, bool Shut) Cabin(string? stage, in Moment m) => (stage == "hold" && m.Z < 0.12f, m.Door == 0 && (m.Water || m.Wears == Costume.Towel && m.Yaw == 0 || m.Wears == Costume.Swim));

    /// <summary>How far off the middle they stand after <paramref name="dt"/> more seconds: shifted over from one step to the next rather than stood somewhere else.</summary>
    public static (float X, float Z) Shift((float X, float Z) off, in Moment m, string move, float dt)
    {
        var (_, x, z) = m.Washing ? Room(move) : default;
        float dx = x - off.X, dz = z - off.Z, far = MathF.Sqrt(dx * dx + dz * dz), most = 0.14f * dt;
        return far <= most ? (x, z) : (off.X + dx / far * most, off.Z + dz / far * most);
    }

    /// <summary>The ground there, above the room's floor: the tray, its rim, or nothing.</summary>
    public static float Ground(float x, float z)
    {
        float over = MathF.Max(MathF.Abs(x) - HalfWide, MathF.Abs(z) - HalfDeep);
        return over > 0 ? 0 : over > -RimWide ? Rim : Tray;
    }
}
