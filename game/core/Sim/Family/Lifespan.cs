using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The lane's calendar: how many days each stage of a life lasts (docs/families.md). A baby is a few days,
/// childhood and the teens two weeks each, the long middle of a life quicker by the year, so a player sees
/// a child grow up and a generation turn in an evening or two of play. The world's setting
/// (<see cref="FamilyState.Span"/>) halves or doubles the days, or stops ageing.
/// </summary>
public static class Lifespan
{
    public static readonly string[] SPANS = { "short", "normal", "long", "off" };

    /// <summary>Stage by stage: the years it runs to, and the days it takes on "normal".</summary>
    static readonly (double Until, double Days)[] STAGES = { (1, 3), (5, 5), (13, 14), (18, 14), (30, 28), (65, 84) };
    /// <summary>Past sixty-five: half a year a day.</summary>
    const double ELDER_PACE = 0.5;

    /// <summary>The years a birthday is kept at: a new stage or a round number.</summary>
    static readonly double[] MARKS = { 5, 10, 13, 16, 18, 21, 30, 40, 50, 60, 65, 70, 75, 80, 85, 90, 95, 100 };

    public static string Of(World world) => world.Life?.Family?.Span is { } span && Array.IndexOf(SPANS, span) >= 0 ? span : "normal";

    public static bool Set(World world, string span)
    {
        if (Array.IndexOf(SPANS, span) < 0 || !Family.On(world)) return false;
        Family.StateOf(world).Span = span == "normal" ? null : span;
        // A speed set by hand gives way to the setting.
        world.AgeYearsPerDay = Life.YEARS_PER_DAY;
        return true;
    }

    public static string Label(string span) => span switch { "short" => "Short", "long" => "Long", "off" => "Off", _ => "Normal" };

    /// <summary>The stages set the pace here: families are on, and nobody set a speed by hand.</summary>
    public static bool On(World world) => world.AgeYearsPerDay == Life.YEARS_PER_DAY && world.Life != null && Family.On(world);

    static double Scale(string span) => span switch { "short" => 2, "long" => 0.5, "off" => 0, _ => 1 };

    /// <summary>How fast someone of this age grows older, in years a day, where the stages set the pace.</summary>
    public static double YearsPerDay(World world, double years)
    {
        var span = Of(world);
        // Little ones grow even with ageing off: nobody wants a baby for ever.
        var scale = span == "off" && years < 5 ? 1 : Scale(span);
        double from = 0;
        foreach (var (until, days) in STAGES)
        {
            if (years < until) return (until - from) / days * scale;
            from = until;
        }
        return ELDER_PACE * scale;
    }

    /// <summary>How fast this person ages now, whoever set the pace (years a day).</summary>
    public static double PaceOf(World world, double years) => On(world) ? YearsPerDay(world, years) : world.AgeYearsPerDay > 0 ? world.AgeYearsPerDay : 0;

    /// <summary>A birthday between these whole years is one to keep. (At a speed set by hand, every one is.)</summary>
    public static bool Marked(World world, double was, double now) => !On(world) || MARKS.Any((mark) => mark > was && mark <= now);

    /// <summary>The next birthday that will be kept, and the days until it (null when nobody ages).</summary>
    public static (double Years, double Days)? NextBirthday(World world, double years)
    {
        if (!(PaceOf(world, years) > 0)) return null;
        var next = On(world) ? MARKS.FirstOrDefault((mark) => mark > years) : Math.Floor(years) + 1;
        if (next <= years) return null;
        return (next, DaysUntil(world, years, next));
    }

    /// <summary>Days for someone of one age to reach another.</summary>
    public static double DaysUntil(World world, double years, double target)
    {
        double days = 0;
        var at = years;
        for (var guard = 0; at < target - 1e-9 && guard < 12; guard++)
        {
            var pace = PaceOf(world, at);
            if (!(pace > 0)) return double.PositiveInfinity;
            var edge = target;
            if (On(world)) foreach (var (until, _) in STAGES) if (at < until) { edge = Math.Min(target, until); break; }
            days += (edge - at) / pace;
            at = edge;
        }
        return days;
    }

    /// <summary>The age this person dies at, of old age: from seventy-eight to ninety-four, theirs from the start.</summary>
    public static double LastYear(World world, string id) => Family.PersonOf(world, id)?.Until ?? 78 + (Life.Hash(world, id, "last-year") + Life.Hash(world, id, "last-year", 1)) * 8;

    /// <summary>Days somebody has at least, who is old already when the game begins.</summary>
    public const double AT_LEAST = 24;

    /// <summary>Somebody put on the lane near or past the age they would die at has some time yet: three weeks and more.</summary>
    internal static void Settle(World world, string id)
    {
        if (world.Agents.FirstOrDefault((agent) => agent.Id == id) is not { } agent || Family.PersonOf(world, id) is not { Until: null } person) return;
        var years = Aging.YearsOf(agent);
        if (years + AT_LEAST * ELDER_PACE < LastYear(world, id)) return;
        person.Until = years + (AT_LEAST + Math.Floor(Life.Hash(world, id, "yet") * 24)) * ELDER_PACE;
    }
}
