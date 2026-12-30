using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>time.ts</summary>
public static class Time
{
    public const double SUBSTEP = 0.05;
    public const double DEFAULT_TIMESCALE = 1.5;

    /// <summary>Hold, then the normal day, then two faster paces.</summary>
    public static readonly double[] PACE_SCALE = { 0, DEFAULT_TIMESCALE, DEFAULT_TIMESCALE * 3, DEFAULT_TIMESCALE * 6 };

    public static int MatchingPace(double timeScale) => Array.FindIndex(PACE_SCALE, (scale) => Math.Abs(scale - timeScale) < 1e-6);

    public static void AdvanceClock(Clock clock, double realSeconds)
    {
        var simMinutes = realSeconds * clock.TimeScale;
        clock.Minute += simMinutes;
        while (clock.Minute >= 1440)
        {
            clock.Minute -= 1440;
            clock.Day += 1;
        }
        while (clock.Minute < 0)
        {
            clock.Minute += 1440;
            clock.Day = Math.Max(1, clock.Day - 1);
        }
    }

    public static double HourOf(double minute) => Math.Floor(minute / 60) % 24;

    public static string FormatClock(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        var h = Math.Floor(m / 60);
        var min = Math.Floor(m % 60);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{h:00}:{min:00}");
    }

    public static string PhaseOf(double minute)
    {
        var h = HourOf(minute) + (minute % 60) / 60;
        if (h >= 5 && h < 7) return "dawn";
        if (h >= 7 && h < 12) return "morning";
        if (h >= 12 && h < 17) return "afternoon";
        if (h >= 17 && h < 20) return "dusk";
        return "night";
    }

    public static string PhaseLabel(string phase) => phase switch
    {
        "dawn" => "Dawn",
        "morning" => "Morning",
        "afternoon" => "Afternoon",
        "dusk" => "Dusk",
        _ => "Night",
    };

    /// <summary>-1 at midnight, 0 at 06:00 and 18:00, +1 at noon.</summary>
    public static double SunAltitude(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        var turns = (m / 1440) * Math.PI * 2;
        return Math.Sin(turns - Math.PI / 2);
    }

    public static (double X, double Y, double Z) SunDirection(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        var alt = Math.Asin(Math.Max(-1, Math.Min(1, SunAltitude(m))));
        var az = (m / 1440 - 0.25) * Math.PI * 2;
        var y = Math.Sin(alt);
        var r = Math.Cos(alt);
        return (Math.Cos(az) * r, y, Math.Sin(az) * r);
    }

    public static bool IsNight(double minute)
    {
        var phase = PhaseOf(minute);
        return phase == "night" || phase == "dusk";
    }

    public static bool IsDayWork(double minute)
    {
        var phase = PhaseOf(minute);
        return phase == "morning" || phase == "afternoon";
    }

    /// <summary>Interior and street lamps, 0 at noon and 1 in full night.</summary>
    public static double Darkness(double minute)
    {
        var alt = SunAltitude(minute);
        return 1 - Math.Min(1, Math.Max(0, (alt + 0.08) / 0.55));
    }

    public static double LampIntensity(double minute) => 0.35 + Darkness(minute) * 7.5;
}

/// <summary>calendar.ts</summary>
public static class Calendar
{
    public static readonly string[] WEEKDAYS = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

    public static double WeekdayIndex(double day) => ((Math.Floor(day) - 1) % 7 + 7) % 7;

    public static string WeekdayName(double day)
    {
        var i = WeekdayIndex(day);
        return i >= 0 && i < 7 ? WEEKDAYS[(int)i] : "Monday";
    }

    public static double HourClock(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        return m / 60;
    }

    public sealed record DayPlan(bool Weekend, double NightRest, double Work, double Social, double Fun, double Outing, double Home, double Meal);

    public static DayPlan DayPlanOf(double day, double minute)
    {
        var weekend = WeekdayIndex(day) >= 5;
        var h = HourClock(minute);
        var deepNight = h >= 22 || h < 6;
        var evening = h >= 17 && h < 22;
        var shift = !weekend && h >= 7 && h < 17;
        if (deepNight) return new(weekend, weekend ? 26 : 36, -24, -16, -8, -14, 10, 0);
        if (evening && weekend) return new(weekend, -8, -22, 20, 16, 14, -2, 0);
        if (evening) return new(weekend, 12, -10, 6, 8, 2, 6, 8);
        if (!weekend && h >= 7 && h < 9) return new(weekend, 0, -8, -4, -4, -10, 8, 14);
        if (!weekend && h >= 12 && h < 13.5) return new(weekend, 0, -6, 2, 0, 2, 4, 16);
        if (shift) return new(weekend, 0, 0, 0, 0, 0, 0, 0);
        if (weekend)
        {
            var breakfast = h >= 7 && h < 10;
            return new(weekend, 0, -16, 8, 10, 8, breakfast ? 6 : 2, breakfast ? 12 : 0);
        }
        return new(weekend, 0, 0, 0, 0, 0, 0, 0);
    }

    public static bool MorningWindow(double minute)
    {
        var h = HourClock(minute);
        return h >= 5 && h < 11;
    }

    private static readonly string[] MORNING_KINDS = { "eat", "wash", "fun", "work", "social", "comfort" };

    public readonly record struct MorningLean(string Up, string Down);

    private static uint MixId(uint n)
    {
        var x = unchecked((uint)JsInt.Imul(n, 0x9e3779b1));
        x ^= x >> 16;
        x = unchecked((uint)JsInt.Imul(x, 0x85ebca6b));
        return x ^ (x >> 13);
    }

    public static MorningLean MorningLeanOf(double seed, double day, string personId)
    {
        var fd = Math.Floor(day);
        var dayTerm = JsInt.Imul(fd == 0 || double.IsNaN(fd) ? 1 : fd, 0x45d9f3b);
        var h = unchecked((uint)(JsInt.ToInt32(Math.Floor(seed)) ^ dayTerm));
        foreach (var ch in personId) h = unchecked((uint)JsInt.Imul(h ^ ch, 16777619));
        var roll = MixId(h);
        var up = MORNING_KINDS[roll % MORNING_KINDS.Length];
        var down = MORNING_KINDS[(roll >> 8) % MORNING_KINDS.Length];
        if (down == up) down = MORNING_KINDS[(Array.IndexOf(MORNING_KINDS, up) + 1) % MORNING_KINDS.Length];
        return new MorningLean(up, down);
    }

    public static bool PlaceOpen(string id, double day, double minute)
    {
        var sunday = WeekdayIndex(day) == 6;
        var weekend = WeekdayIndex(day) >= 5;
        var h = HourClock(minute);
        if (id == "cinder-green") return h >= 8 && h < 21;
        if (sunday) return false;
        if (weekend) return (id == "bakery" || id == "kiln-market" || id == "ellison-stall") && h >= 9 && h < 16;
        if (id == "bakery") return h >= 5 && h < 13;
        return h >= 8 && h < 17;
    }
}
