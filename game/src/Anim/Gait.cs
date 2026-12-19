using System;

namespace Hearth.Anim;

/// <summary>
/// Matching a walk cycle to the ground speed so the feet do not slide. The legs of a cycle are run
/// through a side-on (sagittal) forward kinematics of the body's own thigh and shank: whichever ankle
/// is lowest is the one standing, and how far it travels back under the hips over a cycle is how far
/// the body must move in one. The cycle then plays at <c>speed / distance</c> cycles a second.
/// </summary>
public static class Gait
{
    /// <summary>Thigh angle a (turn about x, negative swings forward) and knee bend b: the ankle's (forward, up) from the hip.</summary>
    public static (float Fwd, float Up) Ankle(float thigh, float shank, float a, float b)
    {
        float kz = -thigh * MathF.Sin(a), ky = -thigh * MathF.Cos(a);
        float az = kz - shank * MathF.Sin(a + b), ay = ky - shank * MathF.Cos(a + b);
        return (az, ay);
    }

    /// <summary>
    /// How far the body travels in one cycle of <paramref name="legs"/> (which gives, for a time 0..1,
    /// each leg's thigh and knee angle): the summed backward travel of the standing ankle.
    /// </summary>
    public static float CycleLength(Func<float, (float aL, float bL, float aR, float bR)> legs, float thigh, float shank, int samples = 96)
    {
        float travel = 0;
        int lastFoot = 0;
        float lastFwd = 0;
        for (int i = 0; i <= samples; i++)
        {
            float t = i / (float)samples;
            var (aL, bL, aR, bR) = legs(t);
            var l = Ankle(thigh, shank, aL, bL);
            var r = Ankle(thigh, shank, aR, bR);
            int foot = l.Up <= r.Up ? 1 : -1;
            float fwd = foot > 0 ? l.Fwd : r.Fwd;
            if (i > 0 && foot == lastFoot) travel += MathF.Max(0, lastFwd - fwd);
            else if (i > 0)
            {
                // The weight passes from one foot to the other: count this sample's move of the new foot.
                var prev = legs((i - 1) / (float)samples);
                float before = foot > 0 ? Ankle(thigh, shank, prev.aL, prev.bL).Fwd : Ankle(thigh, shank, prev.aR, prev.bR).Fwd;
                travel += MathF.Max(0, before - fwd);
            }
            lastFoot = foot;
            lastFwd = fwd;
        }
        return travel;
    }

    /// <summary>The leg angles of a clip (and its knee bend), for <see cref="CycleLength"/>.</summary>
    public static Func<float, (float, float, float, float)> LegsOf(Func<float, PoseDelta> sample) => t =>
    {
        var d = sample(t);
        return (d[Rig.LegL, 0], d[Rig.ShinL, 0], d[Rig.LegR, 0], d[Rig.ShinR, 0]);
    };

    /// <summary>Cycles a second for a ground speed and a cycle's length.</summary>
    public static float CycleRate(float speed, float cycleLength) => cycleLength <= 1e-4f ? 0 : speed / cycleLength;

    /// <summary>
    /// The times through a cycle (0..1) at which each foot strikes: where its ankle becomes the lowest.
    /// </summary>
    public static (float Left, float Right) Strikes(Func<float, (float aL, float bL, float aR, float bR)> legs, float thigh, float shank, int samples = 96)
    {
        float left = -1, right = -1;
        int last = 0;
        for (int i = 0; i <= samples * 2; i++)
        {
            float t = i / (float)samples;
            var (aL, bL, aR, bR) = legs(t - MathF.Floor(t));
            int foot = Ankle(thigh, shank, aL, bL).Up <= Ankle(thigh, shank, aR, bR).Up ? 1 : -1;
            if (i > 0 && foot != last && i > samples / 2)
            {
                float at = t - MathF.Floor(t);
                if (foot > 0 && left < 0) left = at;
                if (foot < 0 && right < 0) right = at;
            }
            last = foot;
        }
        return (Math.Max(0, left), Math.Max(0, right));
    }

    /// <summary>
    /// Whether a strike at <paramref name="at"/> (0..1) falls in the phase step from <paramref name="from"/> to
    /// <paramref name="to"/> (a cycle position that only grows, unwrapped).
    /// </summary>
    public static bool Crossed(float from, float to, float at)
    {
        if (to <= from) return false;
        float k = MathF.Floor(from - at) + 1;
        return at + k > from && at + k <= to;
    }
}
