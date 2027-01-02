using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The one gate for romance: adults only. Every offer, answer, topic, crush, tie, backstory and goal that
/// could be romantic asks here (through <see cref="LifeStages.RomanceFits"/>, <see cref="Life.TieFits"/> or
/// <see cref="Allows"/>), feelings of attraction toward or from anyone under eighteen are held at nothing
/// (<see cref="SocialModel"/>), and <see cref="Guard"/> clears anything that slipped into a save.
/// </summary>
public static class Grown
{
    public const double YEARS = 18;
    /// <summary>The most years between two people who may come together.</summary>
    public const double GAP = 16;

    /// <summary>The offers that are romantic, or lead to a family.</summary>
    static readonly HashSet<string> ROMANTIC = new() { "fond", "kiss", "partner", "movein", "child", "adopt", "flirt", "topic:flirt", "plan_date", "propose", "wedding" };

    public static bool Is(double years) => years >= YEARS;

    public static bool Is(Agent agent) => Is(Aging.YearsOf(agent)) && !(agent.Life is { } life && LifeStages.Young(life.Stage));

    /// <summary>Two ages that may be romantic: both grown, not too far apart, and nearer still while the younger is barely grown.</summary>
    public static bool Fits(double a, double b)
    {
        if (!Is(a) || !Is(b) || Math.Abs(a - b) > GAP) return false;
        var younger = Math.Min(a, b);
        return younger >= 25 || younger >= Math.Max(a, b) / 2 + 7;
    }

    /// <summary>
    /// One of them was already grown on the lane while the other was a child here: that is never a romance,
    /// whatever their ages come to be. (Two who grew up here together, or someone who came after, may.)
    /// </summary>
    public static bool SawGrowUp(World world, string a, string b)
    {
        if (world.Life?.Family is not { } family) return false;
        bool Saw(TreePerson? child, TreePerson? other) =>
            child?.Grew is { } grew && !(other?.Grew is { } own && Math.Abs(own - grew) <= 14) && !(other?.Came is { } came && came >= grew);
        var one = Family.PersonOf(family, a);
        var two = Family.PersonOf(family, b);
        return Saw(one, two) || Saw(two, one);
    }

    public static bool IsRomantic(string offerId) => ROMANTIC.Contains(offerId);

    /// <summary>May this be said by the one to the other at all? Anything not romantic may.</summary>
    public static bool Allows(Agent a, Agent b, string offerId) => !IsRomantic(offerId) || (Is(a) && Is(b));

    /// <summary>
    /// Clears romance and attraction that involve anyone who is not grown: on load, and every half hour as
    /// the sim runs. Returns how many things it had to clear (nothing, unless a save was tampered with).
    /// </summary>
    public static int Guard(World world)
    {
        HashSet<string>? minors = null;
        foreach (var agent in world.Agents) if (!Is(agent)) (minors ??= new()).Add(agent.Id);
        if (minors == null) return 0;
        var cleared = 0;
        foreach (var row in world.Society?.Feelings ?? new List<DirectedFeelings>())
        {
            if (row.Attraction == 0 || (!minors.Contains(row.From) && !minors.Contains(row.To))) continue;
            row.Attraction = 0;
            cleared++;
        }
        foreach (var bond in world.Life?.Bonds ?? new List<PairBond>())
        {
            if (bond.Romance == "" || (!minors.Contains(bond.A) && !minors.Contains(bond.B))) continue;
            bond.Romance = "";
            bond.Union = bond.MeetingId = null;
            bond.Mover = null;
            bond.LeftHome = null;
            cleared++;
        }
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null) continue;
            cleared += agent.Life.Wants.RemoveAll((want) => want.Kind is "date" or "kiss" or "partner" or "movein" or "child"
                && (minors.Contains(agent.Id) || (want.Target != null && minors.Contains(want.Target))));
        }
        return cleared;
    }
}
