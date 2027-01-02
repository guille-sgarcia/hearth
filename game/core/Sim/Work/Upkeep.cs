using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// Things wear with use and in the end break. A broken one still works, badly: slower to wash at, duller to watch,
/// meals the worse for it. It can be mended by hand for nothing but time (surer the handier they are), or somebody
/// can be paid to come; a better piece wears slower and costs more to put right. So a home that has more has more
/// to keep, and a poor one is never stuck: it mends, or makes do.
/// <para>
/// And how a home keeps its table: plain costs nothing over the food, well and fine cost more for each at home and
/// are felt all day. Living plain on a full purse is felt too.
/// </para>
/// </summary>
public static class Upkeep
{
    /// <summary>What can break: what having it seen to costs, and how much a use wears it.</summary>
    static readonly Dictionary<string, (double Marks, double Wear)> KEPT = new()
    {
        ["washer"] = (18, 7), ["dryer"] = (16, 7), ["shower"] = (16, 5), ["tub"] = (16, 5), ["sink"] = (10, 3.5), ["toilet"] = (12, 2.5),
        ["television"] = (18, 6), ["stereo"] = (14, 6), ["radio"] = (14, 6), ["counter"] = (18, 5), ["larder"] = (16, 2.5), ["cupboard"] = (10, 2.5),
        ["phone"] = (12, 5), ["grill"] = (12, 7),
    };

    public const string BROKEN = " (broken)";
    public const string MEND = "Mend it", SERVICE = "Look it over";
    /// <summary>What each at the table costs a day over the plain food.</summary>
    public const double WELL = 4, FINE = 10;
    /// <summary>Marks put by over the first of these owe the lane rates of a twenty-fifth a day; over the second, a tenth and that besides.</summary>
    public const double PUT_BY = 200, WELL_OFF = 500;

    /// <summary>A day's rates on this many marks. A good year's purse levels off rather than piling up.</summary>
    public static double Rates(double marks) => Math.Max(0, marks - PUT_BY) * 0.04 + Math.Max(0, marks - WELL_OFF) * 0.1;

    public static bool Breaks(SimObject obj) => KEPT.ContainsKey(ObjectActions.FixtureOf(obj));

    public static bool Broken(World world, string? objectId) => objectId != null && world.Life?.Works is { } works && works.Broken.ContainsKey(objectId);

    public static double Worn(World world, string objectId) => world.Life?.Works is { } works && works.Worn.TryGetValue(objectId, out var worn) ? worn : 0;

    /// <summary>What somebody asks to come and put it right.</summary>
    public static double Price(World world, SimObject obj) => KEPT.TryGetValue(ObjectActions.FixtureOf(obj), out var kept) ? Math.Round(kept.Marks * (1 + 0.6 * HomePurse.Grade(world, obj.Id))) : 0;

    static void Label(World world, SimObject obj)
    {
        var bare = obj.Label.Replace(BROKEN, "");
        var next = Broken(world, obj.Id) ? bare + BROKEN : bare;
        if (next != obj.Label) obj.Label = next;
    }

    /// <summary>Broken pieces say so after a load, as they did before it.</summary>
    internal static void Labels(World world)
    {
        if (world.Life?.Works is not { Broken.Count: > 0 }) return;
        foreach (var obj in world.Objects) if (Broken(world, obj.Id)) Label(world, obj);
    }

    internal static string Bare(SimObject obj) => obj.Label.Replace(BROKEN, "").ToLowerInvariant();

    /// <summary>A use wears the piece; past halfway it may give.</summary>
    internal static void Used(World world, Agent agent, SimObject obj)
    {
        if (!Works.On(world) || !obj.ChunkId.EndsWith("-house", StringComparison.Ordinal) || !KEPT.TryGetValue(ObjectActions.FixtureOf(obj), out var kept) || Broken(world, obj.Id)) return;
        var works = Works.State(world);
        var worn = Worn(world, obj.Id) + kept.Wear * (0.35 + 0.35 * Life.Hash(world, obj.Id, "wear", Life.Now(world))) / (1 + 0.4 * HomePurse.Grade(world, obj.Id));
        works.Worn[obj.Id] = Math.Min(100, worn);
        if (worn < 45 || Life.Hash(world, obj.Id, "breaks", Life.Now(world)) > (worn - 40) / 260) return;
        works.Broken[obj.Id] = Works.Today(world);
        Label(world, obj);
        var home = world.Households.FirstOrDefault((h) => h.HomeChunkId == obj.ChunkId);
        if (home == null) return;
        Life.AddMoodlet(world, agent, "broke", $"The {Bare(obj)} gave out", -3, "tense", 360);
        Life.Tell(world, $"The {Bare(obj)} at {home.Name} has broken", home.MemberIds.ToList(), world.Agents.Any((a) => a.Role == "player" && a.HouseholdId == home.Id), "broke", 34);
    }

    /// <summary>What a broken piece takes off its use this step.</summary>
    internal static void Hamper(World world, Agent agent, string? objectId, string verb, string clip, double simMinutes)
    {
        if (!Broken(world, objectId) || agent.Motives is not { } side) return;
        var gain = Needs.UseGain(verb, clip);
        if (gain.Fun > 0) side.Fun = Needs.ClampNeed(side.Fun - gain.Fun * 0.5 * simMinutes);
        if (gain.Hygiene > 0) side.Hygiene = Needs.ClampNeed(side.Hygiene - gain.Hygiene * 0.4 * simMinutes);
    }

    /// <summary>Taken off how a meal comes out at a broken cooker.</summary>
    internal static double CookLoss(World world, SimObject? obj) => Broken(world, obj?.Id) ? 0.16 : 0;

    internal static void Fix(World world, string objectId, double worn = 0)
    {
        var works = Works.State(world);
        works.Broken.Remove(objectId);
        works.Worn[objectId] = worn;
        works.Repairs.RemoveAll((job) => job.ObjectId == objectId);
        if (world.Objects.FirstOrDefault((obj) => obj.Id == objectId) is { } piece) Label(world, piece);
    }

    /// <summary>How likely a mend by hand is to hold.</summary>
    public static double MendChance(World world, Agent agent) => Math.Clamp(0.45 + Skills.Level(agent, "handiness") * 0.15 + (Crafts.MoodNow(world, agent) > 15 ? 0.05 : 0), 0, 1);

    /// <summary>Hands have been laid on it (the mend or the look over is done).</summary>
    internal static void Mended(World world, Agent agent, SimObject obj, bool service)
    {
        if (service)
        {
            if (Skills.Practice(agent, "handiness", 1.2)) LiveOffers.LevelUp(world, agent, "handiness");
            Works.State(world).Worn[obj.Id] = Math.Max(0, Worn(world, obj.Id) - 45 - Skills.Level(agent, "handiness") * 8);
            return;
        }
        if (!Broken(world, obj.Id)) return;
        var held = Life.Hash(world, agent.Id, "mend", Life.Now(world)) < MendChance(world, agent);
        if (Skills.Practice(agent, "handiness", held ? 3.5 : 3)) LiveOffers.LevelUp(world, agent, "handiness");
        if (held)
        {
            Fix(world, obj.Id, Math.Max(0, 30 - Skills.Level(agent, "handiness") * 6));
            Life.AddMoodlet(world, agent, "mended", $"Mended the {Bare(obj)}", 5, "happy", 480);
            Life.Remember(world, agent, "mended", $"Mended the {Bare(obj)} with my own hands", null, 0.4, 30);
            if (agent.Role == "player") Actions.Notify(world, $"The {Bare(obj)} works again");
            return;
        }
        var shock = Skills.Level(agent, "handiness") < 2 && Life.Hash(world, agent.Id, "shock", Life.Now(world)) < 0.25;
        if (shock)
        {
            agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy - 15);
            agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose - 10);
        }
        Life.AddMoodlet(world, agent, "mended", shock ? $"The {Bare(obj)} bit back" : "It still does not work", shock ? -5 : -3, "tense", 240);
        if (agent.Role == "player") Actions.Notify(world, shock ? $"The {Bare(obj)} bit back, and is no better" : $"The {Bare(obj)} is still broken. They learnt something, all the same");
    }

    /// <summary>What the purse can put right today: somebody to come for each broken piece at home.</summary>
    public static List<HomeBuy> Offers(World world, Agent agent)
    {
        var list = new List<HomeBuy>();
        if (world.Life?.Works is not { Broken.Count: > 0 } || !Works.On(world)) return list;
        var purse = Purse(world, agent.HouseholdId);
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || !Broken(world, obj.Id)) continue;
            var marks = Price(world, obj);
            list.Add(new("mend", obj.Id, $"Have the {Bare(obj)} mended", "Somebody comes and puts it right. Or mend it by hand, for nothing", marks, purse >= marks ? "" : "The purse is short"));
        }
        return list;
    }

    internal static double Purse(World world, string householdId) => world.Economy?.Households.FirstOrDefault((h) => h.Id == householdId)?.Marks ?? 0;

    public static (bool Ok, string Line) Call(World world, Agent agent, string objectId)
    {
        var obj = world.Objects.FirstOrDefault((o) => o.Id == objectId);
        if (obj == null || !Broken(world, objectId)) return (false, "It works as it is");
        var name = Bare(obj);
        if (!Link.SpendPurse(world, agent, Price(world, obj), agent.HomeChunkId, "mend")) return (false, "The purse is short");
        Fix(world, objectId);
        return (true, $"The {name} is as good as new");
    }

    // ---- the table ---------------------------------------------------------------------------------

    public static string TableOf(World world, string householdId) => world.Life?.Works is { } works && works.Table.TryGetValue(householdId, out var how) ? how : "plain";

    public static void SetTable(World world, string householdId, string how)
    {
        if (!Works.On(world) || how is not ("plain" or "well" or "fine")) return;
        if (how == "plain") Works.State(world).Table.Remove(householdId);
        else Works.State(world).Table[householdId] = how;
    }

    /// <summary>The lines this adds to a morning's bill.</summary>
    internal static void Costs(World world, string householdId, List<HomeCost> list)
    {
        var heads = world.Agents.Count((agent) => agent.HouseholdId == householdId);
        var how = TableOf(world, householdId);
        if (how != "plain") list.Add(new("table", how == "fine" ? "Living finely" : "Living well", heads * (how == "fine" ? FINE : WELL)));
        var rates = Math.Floor(Rates(Purse(world, householdId)) * (1 - Crafts.AccountsOff(world, householdId)));
        if (rates > 0) list.Add(new("rates", "Lane rates on marks put by", rates));
    }

    /// <summary>The morning after the bill: what the table was like, and for homes not played, what is worth having.</summary>
    internal static void Morning(World world, WorksState works, double today)
    {
        foreach (var id in works.Worn.Keys.ToList()) if (world.Objects.All((obj) => obj.Id != id)) works.Worn.Remove(id);
        foreach (var id in works.Broken.Keys.ToList()) if (world.Objects.All((obj) => obj.Id != id)) works.Broken.Remove(id);
        foreach (var obj in world.Objects) if (Breaks(obj)) Label(world, obj);
        var played = world.Agents.FirstOrDefault((agent) => agent.Role == "player")?.HouseholdId;
        foreach (var home in world.Households)
        {
            var purse = Purse(world, home.Id);
            var how = TableOf(world, home.Id);
            foreach (var agent in world.Agents)
            {
                if (agent.HouseholdId != home.Id || agent.Life == null) continue;
                if (how == "fine") Life.AddMoodlet(world, agent, "table", "Living finely", 6, "happy", 1440);
                else if (how == "well") Life.AddMoodlet(world, agent, "table", "Living well", 3, "content", 1440);
                else if (purse > PUT_BY * 1.5 && !LifeStages.Young(agent.Life.Stage)) Life.AddMoodlet(world, agent, "table", "All that put by, and nothing to show", purse > WELL_OFF ? -5 : -3, "sad", 1440);
            }
            if (home.Id == played || home.MemberIds.Count == 0) continue;
            SetTable(world, home.Id, purse > 90 + home.MemberIds.Count * 60 ? "fine" : purse > 50 + home.MemberIds.Count * 20 ? "well" : "plain");
            // Something broken a day or more: a handy one has had their chance at it.
            var head = world.Agents.FirstOrDefault((agent) => agent.HouseholdId == home.Id && agent.Life != null && !LifeStages.Young(agent.Life.Stage) && !Law.Kept(world, agent.Id));
            if (head == null) continue;
            foreach (var buy in Offers(world, head))
                if (works.Broken.TryGetValue(buy.Target, out var since) && today - since >= 2 && purse >= buy.Marks + 15 && works.Repairs.All((job) => job.ObjectId != buy.Target || job.TakenBy == null))
                    if (Call(world, head, buy.Target).Ok) purse -= buy.Marks;
        }
    }
}
