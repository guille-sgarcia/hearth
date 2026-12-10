using System;

namespace Hearth.Core.Sim;

/// <summary>JavaScript's integer conversions, so bit operations give the same numbers.</summary>
public static class JsInt
{
    /// <summary>ECMAScript ToUint32 (`x >>> 0`).</summary>
    public static uint ToUint32(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
        var t = Math.Truncate(value);
        var m = t % 4294967296.0;
        if (m < 0) m += 4294967296.0;
        return (uint)m;
    }

    /// <summary>ECMAScript ToInt32 (`x | 0`).</summary>
    public static int ToInt32(double value) => unchecked((int)ToUint32(value));

    /// <summary>`Math.imul`.</summary>
    public static int Imul(double a, double b) => unchecked(ToInt32(a) * ToInt32(b));
}

public readonly record struct RngRoll(double Value, double State);

/// <summary>rng.ts: Mulberry32. State is a uint32 stored on the world so saves resume the same stream.</summary>
public static class Rng
{
    public static RngRoll NextRng(double state)
    {
        var a = JsInt.ToUint32(state);
        a = unchecked(a + 0x6d2b79f5u);
        var t = unchecked((int)(a ^ (a >> 15)) * (int)(1u | a));
        t = unchecked((t + unchecked((int)((uint)t ^ ((uint)t >> 7)) * (int)(61u | (uint)t))) ^ t);
        var value = ((uint)t ^ ((uint)t >> 14)) / 4294967296.0;
        return new RngRoll(value, a);
    }

    public static RngRoll RangeRng(double state, double min, double max)
    {
        var roll = NextRng(state);
        return new RngRoll(min + (max - min) * roll.Value, roll.State);
    }
}
