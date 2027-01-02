using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>What the lane's homes have bought and when they were last billed. Kept with the world's life; null until there is something in it.</summary>
public sealed class HomeBook : JsObject
{
    /// <summary>The last morning the day's costs were taken (a day number).</summary>
    public double Day { get; set; } = -1;
    /// <summary>Object id → 1 (good) or 2 (fine): the pieces somebody has bought a better one of.</summary>
    public OrderedMap<double> Better { get; set; } = new();
    /// <summary>"household:treat" → the day it was last had.</summary>
    public OrderedMap<double> Had { get; set; } = new();
}

/// <summary>A line of the day's costs.</summary>
public sealed record HomeCost(string Id, string Label, double Marks);

/// <summary>Something the purse can buy now: a better piece, a supper sent in, a treat. <paramref name="Why"/>: why not, when it cannot.</summary>
public sealed record HomeBuy(string Kind, string Target, string Label, string Effect, double Marks, string Why);

/// <summary>A better piece the shop would take back, and for how much.</summary>
public sealed record HomeSale(string ObjectId, string Label, double Marks);

/// <summary>
/// What a home costs and what its marks are good for. Each morning at six the food, the upkeep of a home that is
/// owned and of its better pieces, and the lane's dues on a good day's pay come out of the purse. Nothing here is
/// ever owed: a purse that is short buys less, the day is a little worse for it, and tomorrow starts even. What is
/// left can go on better beds, kitchens, baths, desks and ways to pass an evening, each with a real effect, or on a
/// supper sent in, a treat or a present.
/// <para>
/// The costs are a new game's (<see cref="TownState.Costs"/>); an older save keeps the prices it had, and can buy.
/// </para>
/// </summary>
public static class HomePurse
{
    /// <summary>The id of an object card's "a better one" row.</summary>
    public const string OFFER = "better";
    const double BILL_MINUTE = 6 * 60;
    public const double FOOD = 3, FOOD_CHILD = 2;
    /// <summary>Of a day's wages over the first <see cref="DUES_OVER"/>, one mark in this many goes to the lane.</summary>
    public const double DUES_OVER = 24, DUES_SHARE = 3;
    /// <summary>Owning a home costs this part of its rent a day.</summary>
    public const double UPKEEP_SHARE = 3;
    /// <summary>A home costs this many days' rent (it was four).</summary>
    public const double PRICE_DAYS = 25;
    /// <summary>A resident's household keeps this much by when it buys.</summary>
    const double KEEP_BY = 45;

    /// <summary>What a better piece is good for: its price, what it is called, and what each step adds.</summary>
    sealed record Line(double Marks, string Name, string Good, string Fine);

    static readonly Dictionary<string, Line> LINES = new()
    {
        ["bed"] = new(90, "bed", "Sleep restores a quarter faster", "Sleep restores half as fast again, and they wake in good heart"),
        ["counter"] = new(90, "kitchen", "Meals come out better, with less mess", "Meals come out much better, and hardly a mess"),
        ["larder"] = new(80, "larder", "Meals from it come out better, with less mess", "Meals from it come out much better, and hardly a mess"),
        ["cupboard"] = new(70, "kitchen cupboard", "Meals from it come out better, with less mess", "Meals from it come out much better, and hardly a mess"),
        ["shower"] = new(70, "shower", "Gets them clean a third faster", "Gets them clean in little over half the time"),
        ["tub"] = new(70, "bath", "Gets them clean a third faster", "Gets them clean in little over half the time"),
        ["sink"] = new(40, "sink", "Gets them clean a third faster", "Gets them clean in little over half the time"),
        ["television"] = new(80, "television", "A quarter more fun", "Half as much fun again"),
        ["stereo"] = new(60, "record player", "A quarter more fun", "Half as much fun again"),
        ["radio"] = new(60, "record player", "A quarter more fun", "Half as much fun again"),
        ["bookcase"] = new(50, "bookcase", "A quarter more fun, and books worth reading", "Half as much fun again"),
        ["desk"] = new(70, "desk", "Writing and study come on a quarter faster", "Writing and study come on half as fast again"),
    };

    static readonly HashSet<string> KITCHEN = new() { "counter", "larder", "cupboard" };

    /// <summary>Whether the day's costs are taken in this world (a new game's).</summary>
    public static bool Costs(World world) => world.Town?.Costs == true && !world.LifeOff;

    static bool Buys(World world) => !world.LifeOff && Rhythm.On(world);

    static HomeBook Book(World world) => (world.Life ?? Life.Ensure(world)).Purse ??= new HomeBook();

    static Hearth.Core.Economy.Household? Purse(World world, string householdId) => world.Economy?.Households.FirstOrDefault((h) => h.Id == householdId);

    static double Today(World world) => Math.Floor((Life.Now(world) - BILL_MINUTE) / 1440);

    // ---- what a day costs --------------------------------------------------------------------------

    const double LITTLE = 2;

    /// <summary>What the coming morning would take from this household, as things stand.</summary>
    public static List<HomeCost> CostsOf(World world, string householdId)
    {
        var list = new List<HomeCost>();
        var home = world.Households.FirstOrDefault((h) => h.Id == householdId);
        if (home == null || !Costs(world) || home.MemberIds.Count == 0) return list;
        double food = 0;
        foreach (var agent in world.Agents) if (agent.HouseholdId == householdId) food += LifeStages.StageOf(agent) == "child" ? FOOD_CHILD : FOOD;
        if (food > 0) list.Add(new("food", "Food", food));
        var little = Family.On(world) ? Family.InfantsAt(world, householdId).Count((infant) => !Care.Away(world, infant)) : 0;
        if (little > 0) list.Add(new("little", little == 1 ? "Milk and nappies" : "Milk and nappies for two", little * LITTLE));
        if (home.Tenure == "own") list.Add(new("upkeep", "Upkeep of the house", Math.Max(1, JsMath.Round(HomeHousing.RentMarks(home.HomeChunkId) / UPKEEP_SHARE))));
        double better = 0;
        foreach (var obj in world.Objects) if (obj.ChunkId == home.HomeChunkId) better += Grade(world, obj.Id);
        if (better > 0) list.Add(new("better", "Care of the better pieces", better));
        var dues = Math.Floor(Dues(EarnedToday(world, householdId)) * (1 - Crafts.AccountsOff(world, householdId)));
        if (dues > 0) list.Add(new("dues", "Lane dues on good pay", dues));
        Upkeep.Costs(world, householdId, list);
        return list;
    }

    /// <summary>What the lane asks of a day's wages: a third over the first <see cref="DUES_OVER"/>, half over 72, two thirds over 120.</summary>
    public static double Dues(double earned) =>
        (Math.Clamp(earned, DUES_OVER, 72) - DUES_OVER) / DUES_SHARE + (Math.Clamp(earned, 72, 120) - 72) / 2 + Math.Max(0, earned - 120) * 2 / 3;

    /// <summary>The household's wages over the last day.</summary>
    public static double EarnedToday(World world, string householdId)
    {
        if (world.Economy == null) return 0;
        var from = Link.ClockSeconds(world) - 86400;
        double sum = 0;
        for (var i = world.Economy.Ledger.Count - 1; i >= 0; i--)
        {
            if (world.Economy.Ledger[i] is not Hearth.Core.Economy.WageEntry wage) continue;
            if (wage.At <= from) break;
            if (wage.HouseholdId == householdId) sum += wage.Marks;
        }
        return sum;
    }

    /// <summary>Once a morning, for every home. Called each life minute.</summary>
    public static void Tick(World world)
    {
        if (!Costs(world)) return;
        var today = Today(world);
        if (world.Life!.Purse is not { } book)
        {
            // The first morning of a game is on the house.
            Book(world).Day = today;
            return;
        }
        if (today <= book.Day) return;
        book.Day = today;
        var played = world.Agents.FirstOrDefault((a) => a.Role == "player")?.HouseholdId;
        foreach (var home in world.Households.ToList())
        {
            Bill(world, home);
            if (home.Id != played) Treat(world, home, today);
        }
    }

    static void Bill(World world, Hearth.Core.Sim.Household home)
    {
        var member = world.Agents.FirstOrDefault((a) => a.HouseholdId == home.Id);
        if (member == null || Purse(world, home.Id) is not { } purse) return;
        var left = purse.Marks;
        double paid = 0;
        foreach (var cost in CostsOf(world, home.Id))
        {
            // Food first; what cannot be paid is gone without, not owed.
            var can = Math.Min(cost.Marks, Math.Floor(left));
            left -= can;
            paid += can;
            if (can >= cost.Marks) continue;
            if (cost.Id == "food")
            {
                foreach (var agent in world.Agents) if (agent.HouseholdId == home.Id) Life.AddMoodlet(world, agent, "thin-meals", "Thin meals, a thin purse", -5, "sad", 1440);
            }
            else if (cost.Id is "upkeep" or "better") Life.Untidy(world, home.Id, 8);
        }
        if (paid > 0) Link.SpendPurse(world, member, paid, home.HomeChunkId, "home");
    }

    // ---- better things -----------------------------------------------------------------------------

    /// <summary>0 as it came, 1 good, 2 fine: bought better from the purse, or a good one off the shelf (<c>ShelfEntry.Grade</c>).</summary>
    public static int Grade(World world, string? objectId) =>
        objectId == null ? 0 : Math.Max(ShelfGrade(world, objectId), world.Life?.Purse is { } book && book.Better.TryGetValue(objectId, out var grade) ? (int)grade : 0);

    static int ShelfGrade(World world, string objectId)
    {
        const string built = "raised-";
        if (!objectId.StartsWith(built, StringComparison.Ordinal)) return 0;
        foreach (var model in world.Buildings.Values)
        foreach (var piece in model.Furniture)
            if (Builtins.SimId(piece, model) == objectId) return Hearth.Core.Building.Catalog.EntryOf(piece)?.Grade ?? 0;
        return 0;
    }

    static double Price(Line line, int grade) => grade <= 1 ? line.Marks : JsMath.Round(line.Marks * 2.2 / 5) * 5;

    /// <summary>The next better one of this piece, for whoever lives with it; null when there is none to be had.</summary>
    public static HomeBuy? BetterOf(World world, Agent agent, SimObject obj)
    {
        if (!Buys(world) || obj.ChunkId != agent.HomeChunkId || !LINES.TryGetValue(ObjectActions.FixtureOf(obj), out var line)) return null;
        var next = Grade(world, obj.Id) + 1;
        if (next > 2) return null;
        var marks = Price(line, next);
        var why = (Purse(world, agent.HouseholdId)?.Marks ?? 0) >= marks ? "" : $"The purse holds {JsNumber.Format(Math.Floor(Purse(world, agent.HouseholdId)?.Marks ?? 0))}";
        return new(OFFER, obj.Id, $"A {(next == 1 ? "good" : "fine")} {line.Name}", next == 1 ? line.Good : line.Fine, marks, why);
    }

    /// <summary>Everything the household could buy now, the cheaper first.</summary>
    public static List<HomeBuy> Offers(World world, Agent agent)
    {
        var list = new List<HomeBuy>();
        if (!Buys(world)) return list;
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || BetterOf(world, agent, obj) is not { } buy) continue;
            // (Two beds are told apart by their names; two sinks, that are both only "Sink", by the room they stand in.)
            var twins = world.Objects.Where((o) => o != obj && o.ChunkId == obj.ChunkId && ObjectActions.FixtureOf(o) == ObjectActions.FixtureOf(obj)).ToList();
            if (twins.Count > 0)
            {
                var named = !buy.Label.EndsWith(obj.Label, StringComparison.OrdinalIgnoreCase);
                var alike = twins.Exists((o) => o.Label.Equals(obj.Label, StringComparison.OrdinalIgnoreCase));
                var room = alike ? HomeRooms.RoomAt(world, obj.UseX, obj.UseZ, obj.Story ?? 0)?.Kind ?? "" : "";
                var which = string.Join(", ", new[] { named ? obj.Label.ToLowerInvariant() : "", room }.Where((word) => word.Length > 0));
                if (which.Length > 0) buy = buy with { Label = $"{buy.Label} ({which})" };
            }
            list.Add(buy);
        }
        // (Two in one room, or in two bedrooms, are still alike: they are counted, in the order they stand in the house.)
        foreach (var alike in list.GroupBy((buy) => buy.Label).Where((group) => group.Count() > 1).ToList())
        {
            var count = 0;
            foreach (var buy in alike.ToList())
            {
                count++;
                list[list.IndexOf(buy)] = buy with { Label = buy.Label.EndsWith(')') ? $"{buy.Label[..^1]}, {count})" : $"{buy.Label} ({count})" };
            }
        }
        return list.OrderBy((buy) => buy.Marks).ToList();
    }

    /// <summary>Buy a better one. Returns the line to show.</summary>
    public static (bool Ok, string Line) Better(World world, Agent agent, string objectId)
    {
        var obj = world.Objects.FirstOrDefault((o) => o.Id == objectId);
        if (obj == null || BetterOf(world, agent, obj) is not { } buy) return (false, "There is no better one to be had");
        if (!Link.SpendPurse(world, agent, buy.Marks, agent.HomeChunkId, "better")) return (false, $"{buy.Label} is {JsNumber.Format(buy.Marks)} marks. {buy.Why}");
        Book(world).Better[obj.Id] = Grade(world, obj.Id) + 1;
        HomeRooms.Forget(world);
        foreach (var other in world.Agents)
            if (other.HouseholdId == agent.HouseholdId) Life.AddMoodlet(world, other, "new-piece", $"{buy.Label}, new", 5, "happy", 1440);
        var home = world.Households.FirstOrDefault((h) => h.Id == agent.HouseholdId)?.Name ?? "home";
        Life.Tell(world, $"{buy.Label} for {home}", new List<string> { agent.Id }, notice: false, kind: "bought", weight: 30,
            story: $"{Life.First(agent)} bought {char.ToLowerInvariant(buy.Label[0])}{buy.Label[1..]} for {home}");
        return (true, $"{buy.Label}: {char.ToLowerInvariant(buy.Effect[0])}{buy.Effect[1..]}");
    }

    /// <summary>The dearest thing the household bought better, and what the shop gives for it back: half.</summary>
    internal static HomeSale? Sellable(World world, Agent agent)
    {
        if (world.Life?.Purse is not { } book) return null;
        return world.Objects.Where((obj) => obj.ChunkId == agent.HomeChunkId && book.Better.TryGetValue(obj.Id, out var grade) && grade >= 1 && LINES.ContainsKey(ObjectActions.FixtureOf(obj)))
            .Select((obj) => new HomeSale(obj.Id, $"{(book.Better[obj.Id] >= 2 ? "fine" : "good")} {LINES[ObjectActions.FixtureOf(obj)].Name}", Math.Floor(Price(LINES[ObjectActions.FixtureOf(obj)], (int)book.Better[obj.Id]) / 2)))
            .OrderByDescending((sale) => sale.Marks).ThenBy((sale) => sale.ObjectId, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>It goes back to the shop, and the one before it comes home. (The marks are for whoever asked to pay out.)</summary>
    internal static bool SellBack(World world, HomeSale sale)
    {
        if (world.Life?.Purse is not { } book || !book.Better.TryGetValue(sale.ObjectId, out var grade) || grade < 1) return false;
        if (grade <= 1) book.Better.Remove(sale.ObjectId); else book.Better[sale.ObjectId] = grade - 1;
        HomeRooms.Forget(world);
        return true;
    }
    internal const double HygieneBonus = .35;

    /// <summary>What a better piece adds to its use this step, over what it gave before.</summary>
    public static void Boost(World world, Agent agent, string? objectId, string verb, string clip, double simMinutes)
    {
        var grade = Grade(world, objectId);
        if (grade == 0) return;
        var gain = Needs.UseGain(verb, clip);
        if (verb == "sleep" && gain.Energy > 0) agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy + gain.Energy * 0.25 * grade * simMinutes);
        if (agent.Motives is not { } side) return;
        if (gain.Fun > 0) side.Fun = Needs.ClampNeed(side.Fun + gain.Fun * 0.25 * grade * simMinutes);
        if (gain.Hygiene > 0) side.Hygiene = Needs.ClampNeed(side.Hygiene + gain.Hygiene * HygieneBonus * grade * simMinutes);
    }

    /// <summary>A resident's night in a better bed is this much shorter (minutes): they are rested sooner.</summary>
    public static double SleepLess(World world, string? bedId) => 35 * Grade(world, bedId);

    /// <summary>Added to how a meal comes out when it is cooked at this piece.</summary>
    public static double CookQuality(World world, SimObject? obj) => obj != null && KITCHEN.Contains(ObjectActions.FixtureOf(obj)) ? 0.11 * Grade(world, obj.Id) : 0;

    /// <summary>How much of a cook's mess is left (of 1).</summary>
    public static double CookMess(World world, SimObject? obj) => obj != null && KITCHEN.Contains(ObjectActions.FixtureOf(obj)) ? Grade(world, obj.Id) switch { 1 => 0.6, 2 => 0.25, _ => 1 } : 1;

    /// <summary>How fast a skill comes on at this piece (of 1).</summary>
    public static double Practice(World world, SimObject? obj) => 1 + 0.25 * (obj != null && ObjectActions.FixtureOf(obj) == "desk" ? Grade(world, obj.Id) : 0);

    /// <summary>A night in a fine bed is felt all morning.</summary>
    public static void Woke(World world, Agent agent, SimObject? obj)
    {
        if (obj != null && Grade(world, obj.Id) == 2 && ObjectActions.FixtureOf(obj) == "bed") Life.AddMoodlet(world, agent, "slept-deep", "Slept deep", 4, "happy", 420);
    }

    // ---- treats ------------------------------------------------------------------------------------

    public const double TREAT = 10, PRESENT = 15;

    public static double SupperMarks(World world, Agent agent) => 6 + 3 * world.Agents.Count((a) => a.HouseholdId == agent.HouseholdId);

    static bool HadToday(World world, string householdId, string kind) => world.Life?.Purse is { } book && book.Had.TryGetValue($"{householdId}:{kind}", out var day) && day >= Math.Floor(world.Clock.Day);

    /// <summary>The day's extras: a supper sent in, and something small for whoever is played.</summary>
    public static List<HomeBuy> Extras(World world, Agent agent)
    {
        var list = new List<HomeBuy>();
        if (!Buys(world)) return list;
        string Short(double marks) => (Purse(world, agent.HouseholdId)?.Marks ?? 0) >= marks ? "" : "The purse is short";
        var supper = SupperMarks(world, agent);
        list.Add(new("supper", "", "A supper sent in", "Everyone at home and up is fed, with nothing to wash", supper,
            HadToday(world, agent.HouseholdId, "supper") ? "Once a day is plenty" : AtHome(world, agent) ? Short(supper) : "Nobody is there to eat it"));
        list.Add(new("treat", "", "A small treat", $"Something nice for {Life.First(agent)}: fun now, and a lift for the day", TREAT,
            HadToday(world, agent.HouseholdId, "treat") ? "Once a day is plenty" : Short(TREAT)));
        list.AddRange(Upkeep.Offers(world, agent));
        return list;
    }

    static bool AtHome(World world, Agent agent) => Layout.InsideClosedHouse(agent.X, agent.Z)?.Id == agent.HomeChunkId;

    /// <summary>Buy one of the purse's offers, by kind. Returns the line to show.</summary>
    public static (bool Ok, string Line) Buy(World world, Agent agent, string kind, string target)
    {
        if (kind == OFFER) return Better(world, agent, target);
        if (kind == "mend") return Upkeep.Call(world, agent, target);
        if (Extras(world, agent).FirstOrDefault((item) => item.Kind == kind) is not { } buy) return (false, "");
        if (buy.Why.Length > 0) return (false, buy.Why);
        if (!Link.SpendPurse(world, agent, buy.Marks, agent.HomeChunkId, kind)) return (false, "The purse is short");
        Book(world).Had[$"{agent.HouseholdId}:{kind}"] = Math.Floor(world.Clock.Day);
        if (kind == "treat")
        {
            Lift(agent, fun: 30);
            Life.AddMoodlet(world, agent, "treat", "A small treat", 6, "happy", 600);
            Wants.Fulfil(world, agent, (want) => want.Kind == "fun");
            return (true, $"{Life.First(agent)} has a little something");
        }
        foreach (var other in world.Agents)
        {
            if (other.HouseholdId != agent.HouseholdId || !AtHome(world, other) || other.Action?.Verb == "sleep") continue;
            other.Needs.Hunger = Needs.ClampNeed(other.Needs.Hunger + 55);
            Lift(other, fun: 8);
            Life.AddMoodlet(world, other, "supper-in", "A supper sent in", 5, "happy", 360);
        }
        return (true, "Supper comes to the door, hot");
    }

    static void Lift(Agent agent, double fun)
    {
        if (agent.Motives is { } side) side.Fun = Needs.ClampNeed(side.Fun + fun);
    }

    /// <summary>An unplayed household spends too: a better piece now and then, when there is enough by for it.</summary>
    static void Treat(World world, Hearth.Core.Sim.Household home, double today)
    {
        var agent = world.Agents.FirstOrDefault((a) => a.HouseholdId == home.Id && !LifeStages.Young(LifeStages.StageOf(a)) && !Law.Kept(world, a.Id));
        if (agent == null || Purse(world, home.Id) is not { } purse || Life.Hash(world, home.Id, "buys", today) > 0.4) return;
        var picks = Offers(world, agent).Where((buy) => buy.Marks + KEEP_BY <= purse.Marks).ToList();
        if (picks.Count == 0) return;
        Better(world, agent, picks[(int)Math.Min(picks.Count - 1, Math.Floor(Life.Hash(world, home.Id, "which", today) * picks.Count))].Target);
    }

    // ---- reading from a save -----------------------------------------------------------------------

    public static void Clean(LifeState state, HashSet<string> homes)
    {
        if (state.Purse is not { } book) return;
        if (!double.IsFinite(book.Day)) book.Day = -1;
        var better = new OrderedMap<double>();
        foreach (var (id, grade) in book.Better ?? new()) if (!string.IsNullOrEmpty(id) && grade is 1 or 2) better[id] = grade;
        book.Better = better;
        var had = new OrderedMap<double>();
        foreach (var (key, day) in book.Had ?? new()) if (double.IsFinite(day) && homes.Contains(key.Split(':')[0])) had[key] = day;
        book.Had = had;
    }
}
