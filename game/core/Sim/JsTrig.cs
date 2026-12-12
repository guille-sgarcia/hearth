using System;

namespace Hearth.Core.Sim;

/// <summary>
/// Math.sin, Math.cos and Math.atan2 for the sim. V8 computes these with its fdlibm port; .NET calls the
/// platform's libm. Both are within an ulp, and they can differ in the last bit. Every trig call of the
/// sim goes through here so the golden-trace comparison names one place.
/// </summary>
public static class JsTrig
{
    public static double Sin(double x) => Math.Sin(x);

    public static double Cos(double x) => Math.Cos(x);

    public static double Atan2(double y, double x) => Math.Atan2(y, x);
}
