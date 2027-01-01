using System;
using System.Numerics;
using Hearth.Core.Sim;

namespace Hearth.Anim;

/// <summary>
/// The way through a bath: up to the tub in swimwear (a towel does not climb: it rides up over a raised leg), over its rim, down into the foam, a soak, and out again. As in
/// <see cref="ShowerWay"/> all of it comes from how far the use is, and it is drawn quicker where there is little time. The
/// clips (<see cref="ActClips"/>) and the view take the body's own way over the rim from the same two curves
/// (<see cref="Over"/>), so the feet and hands stay where they are put while it goes.
/// </summary>
public static class BathWay
{
    /// <summary>The top of the rim, and the floor inside, above the room's (metres; art/fittings/bath.py).</summary>
    public const float Rim = 0.56f, Floor = 0.14f;
    /// <summary>From the middle of the rim that is stepped over to where they stand inside, and to where they stand before it.</summary>
    public const float Inside = 0.33f, Outside = 0.36f;
    /// <summary>The hips sat in it: how far back from the tub's middle, along the way they face.</summary>
    public const float Sat = 0.36f;
    /// <summary>The height of the water, over the room's floor.</summary>
    public const float Water = 0.40f;

    /// <summary>Seconds as drawn: getting in, down, up again, out; and what of the getting in and out is done outside the hold.</summary>
    public const float In = 1.5f, Down = 1.15f, Up = 1.05f, Out = 1.25f, Early = 0.72f, Late = 0.72f;

    public struct Moment
    {
        /// <summary>From where people come to it (0) to before the rim (1), and from there to inside (0..1).</summary>
        public float Up, In;
        /// <summary>From where they stand inside to where they sit, and how far they are turned from the way they came in to the way they sit (0..1).</summary>
        public float Down, Turned;
        /// <summary>Turned to go out again.</summary>
        public bool Leaving;
        /// <summary>The move of the act ("": none), and how far on it is (less than nothing: it goes round by itself).</summary>
        public string Move;
        public float Round;
        public bool Runs, Whirls;
        public Costume Wears;
    }

    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    /// <summary>How far over the rim the body is, a share <paramref name="round"/> into the step: a pause astride it.</summary>
    public static float Over(float round) => 0.42f * Smooth((round - 0.12f) / 0.34f) + 0.58f * Smooth((round - 0.46f) / 0.36f);

    public static float Pace(float hold) => Math.Clamp(hold / 4.9f, 0.2f, 1);

    public static Moment At(string? stage, float at, float left)
    {
        var m = new Moment { Move = "", Wears = Costume.Swim, Round = -1 };
        if (stage == "enter")
        {
            float whole = (float)ObjectActions.ENTER_SECONDS["soak"];
            m.Runs = true;
            m.Up = Smooth(at / (whole - Early));
            m.Whirls = at < whole * 0.45f;
            m.Wears = at < 0.24f ? Costume.Own : Costume.Swim;
            if (at > whole - Early) { (m.Move, m.Round) = ("bath in", (at - whole + Early) / In); m.In = Over(m.Round); }
            return m;
        }
        m.Up = 1;
        if (stage == "exit")
        {
            float whole = (float)ObjectActions.EXIT_SECONDS["soak"];
            m.Leaving = true;
            if (at < Late) { (m.Move, m.Round) = ("bath out", 1 - (Late - at) / Out); m.In = 1 - Over(m.Round); }
            else m.Up = 1 - Smooth((at - Late) / (whole - Late));
            return m;
        }
        float k = Pace(at + left), inside = (In - Early) * k, up = Up * k, off = (Out - Late) * k;
        if (left < off) { (m.Move, m.Round, m.Leaving) = ("bath out", (off - left) / k / Out, true); m.In = 1 - Over(m.Round); return m; }
        m.In = 1;
        if (left < off + up)
        {
            float r = (off + up - left) / up;
            (m.Move, m.Round, m.Leaving) = ("bath rise", r, r > 0.5f);
            m.Down = 1 - Smooth((r - 0.35f) / 0.5f);
            m.Turned = 1 - Smooth((r - 0.55f) / 0.43f);
            m.Runs = r < 0.3f;
            return m;
        }
        m.Runs = true;
        if (at < inside) { (m.Move, m.Round) = ("bath in", (Early + at / k) / In); m.In = Over(m.Round); return m; }
        float t = at - inside;
        if (t < Down * k)
        {
            float r = t / (Down * k);
            (m.Move, m.Round) = ("bath down", r);
            m.Turned = Smooth(r / 0.42f); m.Down = Smooth((r - 0.3f) / 0.55f);
            return m;
        }
        m.Turned = m.Down = 1;
        t -= Down * k;
        // What there is to do in it: a leg washed, a soak, the arms, and so on for as long as it lasts.
        float middle = t + left - off - up, first = MathF.Min(3.2f, middle * 0.55f);
        float round = t < first ? 0 : (t - first) % 17;
        m.Move = t < first ? "wash leg seated" : round is > 7.5f and < 11.1f ? "scrub arms seated" : round > 14.5f ? "wash leg seated" : "soak";
        return m;
    }
}

/// <summary>
/// The end of a visit to the toilet: up off the seat, the trousers drawn up, round to it, and the button on the cistern
/// pressed. (Getting down onto it is any seat's; <c>Placing</c> has that.) Metres from the piece's middle toward the use point.
/// </summary>
public static class ToiletWay
{
    /// <summary>Where the hips are sat, and where they stand to press the button.</summary>
    public const float Seat = 0.12f, Stand = 0.52f;
    public const float Up = 1.9f;

    public struct Moment
    {
        public bool Stands, Flushes;
        public float Z, Yaw;
        /// <summary>The trousers are down.</summary>
        public bool Lowered;
        public string Gesture;
    }

    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    /// <param name="use">How far the use point is from the piece's middle.</param>
    public static Moment At(string? stage, float at, float left, float use)
    {
        var m = new Moment { Z = Seat, Gesture = "" };
        if (stage == "enter")
        {
            // (Down as they sit: the hands at the waistband on the way.)
            float u = at / (float)ObjectActions.ENTER_SECONDS["toilet"];
            m.Lowered = u > 0.58f; m.Gesture = u > 0.2f ? "lower trousers" : "";
            return m;
        }
        if (stage == "exit")
        {
            float u = Smooth(at / (float)ObjectActions.EXIT_SECONDS["toilet"] / 0.9f);
            return m with { Stands = true, Z = Stand + (use - Stand) * u, Yaw = MathF.PI * (1 - Smooth(u * 1.6f)) };
        }
        float whole = at + left, up = Up * Math.Clamp(whole / 3.4f, 0.2f, 1), w = 1 - left / up;
        // (Drawn up as they rise: what lies round the ankles goes with the seat.)
        m.Lowered = w <= 0;
        if (w <= 0) return m;
        m.Stands = w > 0.03f;
        m.Z = Seat + (Stand - Seat) * Smooth(w / 0.28f);
        m.Yaw = MathF.PI * Smooth((w - 0.3f) / 0.3f);
        // (No time to be seen at it: they only get up.)
        if (whole > 2.2f) m.Gesture = w < 0.3f ? "draw up trousers" : w > 0.5f ? "press flush" : "";
        m.Flushes = w > 0.8f;
        return m;
    }
}
