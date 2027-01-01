using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Hearth.Core.Js;

/// <summary>
/// JavaScript number semantics the TypeScript build relies on, so the port computes the same values.
/// </summary>
public static class JsMath
{
    /// <summary>`Math.round`: halves go toward +Infinity (C#'s default rounds halves to even).</summary>
    public static double Round(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return value;
        var floor = Math.Floor(value);
        return value - floor >= 0.5 ? floor + 1 : floor;
    }

    /// <summary>`Math.hypot` as V8 computes it: normalised to the largest argument, Kahan-summed.</summary>
    public static double Hypot(params double[] values)
    {
        if (values.Length == 0) return 0;
        var abs = new double[values.Length];
        var nan = false;
        double max = 0;
        for (var i = 0; i < values.Length; i += 1)
        {
            var value = values[i];
            if (double.IsNaN(value))
            {
                nan = true;
                continue;
            }
            abs[i] = Math.Abs(value);
            if (abs[i] > max) max = abs[i];
        }
        if (double.IsPositiveInfinity(max)) return double.PositiveInfinity;
        if (nan) return double.NaN;
        if (max == 0) return 0;
        double sum = 0;
        double compensation = 0;
        for (var i = 0; i < abs.Length; i += 1)
        {
            var n = abs[i] / max;
            var summand = n * n - compensation;
            var preliminary = sum + summand;
            compensation = (preliminary - sum) - summand;
            sum = preliminary;
        }
        return Math.Sqrt(sum) * max;
    }

    /// <summary>Two-argument `Math.hypot`, the same arithmetic without the array.</summary>
    public static double Hypot(double x, double z)
    {
        if (double.IsInfinity(x) || double.IsInfinity(z)) return double.PositiveInfinity;
        if (double.IsNaN(x) || double.IsNaN(z)) return double.NaN;
        var ax = Math.Abs(x);
        var az = Math.Abs(z);
        var max = ax > az ? ax : az;
        if (max == 0) return 0;
        var a = ax / max;
        var b = az / max;
        var sum = a * a;
        var compensation = (sum - 0) - a * a;
        sum += b * b - compensation;
        return Math.Sqrt(sum) * max;
    }

    public static double Hypot(double x, double y, double z) => Hypot(new[] { x, y, z });

    /// <summary>`Math.sign`: NaN stays NaN and zeros keep their sign.</summary>
    public static double Sign(double value) => value > 0 ? 1 : value < 0 ? -1 : value;

    /// <summary>`Number.isFinite`.</summary>
    public static bool IsFinite(double value) => double.IsFinite(value);

    /// <summary>`Number.isInteger`.</summary>
    public static bool IsInteger(double value) => double.IsFinite(value) && Math.Floor(value) == value;

    /// <summary>`Number.isSafeInteger`.</summary>
    public static bool IsSafeInteger(double value) => IsInteger(value) && Math.Abs(value) <= 9007199254740991d;

    /// <summary>A number as JavaScript writes it in a template string or JSON.</summary>
    public static string Str(double value) => JsNumber.Format(value);

    /// <summary>`Array.prototype.sort` with a comparator: stable, unlike `List.Sort`.</summary>
    public static void StableSort<T>(List<T> list, Func<T, T, double> compare)
    {
        // (Short lists, sorted every minute for everybody: put each in its place, after its equals, and nothing made for it.)
        if (list.Count <= 32)
        {
            for (var i = 1; i < list.Count; i++)
            {
                var item = list[i];
                var at = i;
                while (at > 0 && compare(list[at - 1], item) > 0) { list[at] = list[at - 1]; at--; }
                list[at] = item;
            }
            return;
        }
        var sorted = list.Select((item, index) => (item, index)).ToList();
        sorted.Sort((left, right) =>
        {
            var order = compare(left.item, right.item);
            if (order < 0) return -1;
            if (order > 0) return 1;
            return left.index.CompareTo(right.index);
        });
        for (var i = 0; i < list.Count; i += 1) list[i] = sorted[i].item;
    }

    /// <summary>`Array.prototype.sort()` with no comparator on strings: UTF-16 code unit order.</summary>
    public static List<string> SortStrings(IEnumerable<string> values)
    {
        // Equal strings cannot be told apart, so an unstable ordinal sort gives the same list.
        var list = values.ToList();
        list.Sort(string.CompareOrdinal);
        return list;
    }

    /// <summary>`String.prototype.localeCompare` with the default locale.</summary>
    public static int LocaleCompare(string left, string right) =>
        CultureInfo.InvariantCulture.CompareInfo.Compare(left, right, CompareOptions.None);

    /// <summary>`Math.max(...values)`: -Infinity for none.</summary>
    public static double Max(IEnumerable<double> values)
    {
        var max = double.NegativeInfinity;
        foreach (var value in values)
        {
            if (double.IsNaN(value)) return double.NaN;
            max = Math.Max(max, value);
        }
        return max;
    }

    /// <summary>`Math.min(...values)`: Infinity for none.</summary>
    public static double Min(IEnumerable<double> values)
    {
        var min = double.PositiveInfinity;
        foreach (var value in values)
        {
            if (double.IsNaN(value)) return double.NaN;
            min = Math.Min(min, value);
        }
        return min;
    }
}

/// <summary>ECMAScript `Number::toString` for doubles (the form `JSON.stringify` writes).</summary>
public static class JsNumber
{
    public static string Format(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsPositiveInfinity(value)) return "Infinity";
        if (double.IsNegativeInfinity(value)) return "-Infinity";
        if (value == 0) return "0";
        var negative = value < 0;
        // .NET Core 3.0+ "R" is the shortest string that round-trips, as ECMAScript requires.
        var text = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        var exponentAt = text.IndexOfAny(new[] { 'E', 'e' });
        var mantissa = exponentAt >= 0 ? text[..exponentAt] : text;
        var exponent = exponentAt >= 0 ? int.Parse(text[(exponentAt + 1)..], CultureInfo.InvariantCulture) : 0;
        var dot = mantissa.IndexOf('.');
        var intPart = dot >= 0 ? mantissa[..dot] : mantissa;
        var fracPart = dot >= 0 ? mantissa[(dot + 1)..] : string.Empty;
        var digits = (intPart + fracPart).TrimStart('0');
        var leadingZeros = (intPart + fracPart).Length - digits.Length;
        digits = digits.TrimEnd('0');
        if (digits.Length == 0) return "0";
        // value = 0.digits * 10^n
        var n = intPart.Length + exponent - leadingZeros;
        var k = digits.Length;
        string result;
        if (k <= n && n <= 21) result = digits + new string('0', n - k);
        else if (0 < n && n <= 21) result = digits[..n] + "." + digits[n..];
        else if (-6 < n && n <= 0) result = "0." + new string('0', -n) + digits;
        else
        {
            var e = n - 1;
            var head = k == 1 ? digits : digits[..1] + "." + digits[1..];
            result = head + "e" + (e >= 0 ? "+" : "-") + Math.Abs(e).ToString(CultureInfo.InvariantCulture);
        }
        return negative ? "-" + result : result;
    }
}
