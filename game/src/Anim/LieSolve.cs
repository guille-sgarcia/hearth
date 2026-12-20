using System;

namespace Hearth.Anim;

/// <summary>Small solvers for settling a lying body (Godot-free, tested).</summary>
public static class LieSolve
{
    /// <summary>
    /// A root of a monotonic gap in [lo, hi] by bisection: where the gap crosses zero. With no crossing,
    /// the end nearer zero (a leg that cannot reach the mattress stops where it comes closest).
    /// </summary>
    public static float Root(Func<float, float> gap, float lo, float hi, int steps = 20)
    {
        float fLo = gap(lo), fHi = gap(hi);
        if (fLo == 0) return lo;
        if (fHi == 0) return hi;
        if (fLo * fHi > 0) return MathF.Abs(fLo) < MathF.Abs(fHi) ? lo : hi;
        bool rising = fLo < 0;
        for (int step = 0; step < steps; step++)
        {
            float mid = (lo + hi) / 2;
            if ((gap(mid) < 0) == rising) lo = mid; else hi = mid;
        }
        return (lo + hi) / 2;
    }
}
