using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Sim;

namespace Hearth.Core.Menu;

/// <summary>Someone who can be played first.</summary>
/// <param name="Line">"29 · works at the Harbor".</param>
public sealed record StartPerson(string Id, string Name, string Line, Appearance Look, bool Grown, string Wool = "")
{
    /// <summary>The stage and years they are drawn at (<see cref="LifeStages.Drawn"/>): for their picture.</summary>
    public string Stage { get; init; } = "adult";
}

/// <summary>A household to begin with: who lives there and what they have.</summary>
public sealed record StartHome(string Id, string Name, string Tenure, double Marks, List<StartPerson> People)
{
    /// <summary>Who they are to each other, in a line: "Partners, and a child of nine".</summary>
    public string About { get; init; } = "";
}

/// <summary>A house a household of the player's own could move into: who has it now ("" when it stands empty), and how many it sleeps.</summary>
public sealed record StartHouse(string Id, string Name, string Occupants, int Sleeps);

/// <summary>What a new game begins as.</summary>
/// <param name="Lane"><see cref="NewGames.CLASSIC"/> or <see cref="NewGames.FRESH"/>.</param>
/// <param name="Seed">Which lane: the classic's own, or any whole number for another cast.</param>
public sealed record NewGame(string Lane, double Seed)
{
    public string Dark { get; init; } = Crime.NEW_GAMES;
    public bool Petty { get; init; } = true;
    public string? HouseholdId { get; init; }
    public string? AgentId { get; init; }
    /// <summary>A household of the player's own, moved in on the first morning; it is played instead of <see cref="HouseholdId"/>.</summary>
    public HouseholdPlan? Own { get; init; }
    /// <summary>Which of <see cref="Own"/> is played first (a grown one, if this is not).</summary>
    public int Play { get; init; }
}

/// <summary>A new game from the title screen: the households to choose from, and the lane begun with one of them.</summary>
public static class NewGames
{
    /// <summary>The nine people the game has always had, and a cast made from the seed.</summary>
    public const string CLASSIC = "classic", FRESH = "fresh";
    /// <summary>The seed of the classic lane.</summary>
    public const double CLASSIC_SEED = 7;

    /// <summary>The lane as it stands before anybody is chosen.</summary>
    public static World Lane(string lane, double seed, HouseholdPlan? own = null) => lane == FRESH ? Casts.CreateLane(seed, own?.People.Select((person) => person.First.Trim()).ToArray() ?? Array.Empty<string>()) : Worlds.CreateFurnishedLane(seed);

    /// <summary>The houses a household of one's own could have, empty ones first, then by how few would be displaced.</summary>
    public static List<StartHouse> Houses(World world) => Lodging.HOUSES
        .Select((house) =>
        {
            var home = world.Households.FirstOrDefault((one) => one.HomeChunkId == house && one.MemberIds.Count > 0);
            var names = home?.MemberIds.Select((id) => Life.NameOf(world, id)).ToList() ?? new List<string>();
            return (House: new StartHouse(house, Layout.StructureById(house)?.Name ?? house, names.Count > 0 ? Journal.And(names) : "", Beds(world, house)), names.Count);
        })
        .OrderBy((row) => row.Count).ThenByDescending((row) => row.House.Sleeps).Select((row) => row.House).ToList();

    /// <summary>How many it sleeps when the game begins: a house that is not fitted out yet will be.</summary>
    static int Beds(World world, string house) => world.Buildings.ContainsKey(house) ? Casting.Sleeps(world, house) : LaneInteriors.Sleeps(house);

    /// <summary>The house a plan moves into: its own choice, else the first that sleeps them all, of the empty ones and then of the least lived in.</summary>
    public static StartHouse HouseFor(World world, HouseholdPlan plan)
    {
        var houses = Houses(world);
        var beds = plan.People.Count((person) => person.Years >= 5);
        return houses.FirstOrDefault((house) => house.Id == plan.House)
            ?? houses.FirstOrDefault((house) => house.Occupants.Length == 0 && house.Sleeps >= beds)
            ?? houses.FirstOrDefault((house) => house.Sleeps >= beds) ?? houses[0];
    }

    /// <summary>What to know about beds before moving these people into this house, plainly; "" when there is one for everybody and will be.</summary>
    public static string Beds(StartHouse house, HouseholdPlan plan)
    {
        var (grown, little) = (plan.People.Count((person) => person.Years >= 5), plan.People.Count((person) => person.Years < 5));
        var (short_, later) = (Math.Max(0, grown - house.Sleeps), Math.Max(0, grown + little - house.Sleeps));
        var lines = new List<string>();
        if (short_ > 0) lines.Add($"{house.Name} has {Beds(house.Sleeps)} for {Count(grown)} people. {Capital(Count(short_))} of them will sleep on the sofa, in a chair or on the floor, and wake the worse for it.");
        if (later > short_)
        {
            var more = later - short_;
            var soon = plan.People.Where((person) => person.Years < 5).Max((person) => person.Years);
            lines.Add($"{(little == 1 ? "The little one wants" : $"The {Count(little)} little ones want")} a bed at five{(soon >= 3 ? ", which is days away" : ", which is a week or so away")}, and there {(house.Sleeps - grown <= 0 ? "is none" : $"{(house.Sleeps - grown == 1 ? "is" : "are")} only {Count(house.Sleeps - grown)}")} to spare: {Count(more)} more will go without.");
        }
        if (little > 1) lines.Add($"{Capital(Count(little))} little ones share one cot.");
        return string.Join(" ", lines);

        static string Beds(int n) => n switch { 0 => "no beds", 1 => "one bed", _ => $"{Count(n)} beds" };
        static string Capital(string word) => char.ToUpperInvariant(word[0]) + word[1..];
    }

    /// <summary>
    /// A new game's first morning. With a household of the player's own, it moves in: into an empty house, or into one
    /// whose people then never lived on this lane.
    /// </summary>
    /// <exception cref="ArgumentException">The household cannot begin (<see cref="HouseholdPlan.Problem"/> says why).</exception>
    public static World Begin(NewGame game, double? chance = null)
    {
        if (game.Own == null && game.Lane != FRESH) return Start(Worlds.CreateFurnishedLane(game.Seed), game.HouseholdId, game.AgentId, chance, game);
        if (game.Own?.Problem() is { } wrong) throw new ArgumentException(wrong);
        var world = Lane(game.Lane, game.Seed, game.Own);
        if (game.Own is not { } plan)
        {
            Fit(world, game);
            return Start(world, game.HouseholdId, game.AgentId, chance, game);
        }
        var house = HouseFor(world, plan).Id;
        Casting.Vacate(world, house);
        // (Two posts to a place: a neighbour who had one of theirs never did.)
        foreach (var crew in plan.People.Where((person) => person.Career != null).GroupBy((person) => person.Career!)) Casting.Spare(world, crew.Key, HouseholdPlan.POSTS - crew.Count());
        var ids = Casting.Place(world, plan.Cast(house));
        var played = ids.ElementAtOrDefault(game.Play);
        if (world.Agents.FirstOrDefault((agent) => agent.Id == played) is not { } chosen || !Grown.Is(chosen)) played = ids.First((id) => world.Agents.Any((agent) => agent.Id == id && Grown.Is(agent)));
        Casting.Open(world, played);
        Casting.MovedIn(world, ids);
        Fit(world, game);
        foreach (var agent in world.Agents) Moods.Refresh(world, agent);
        return Start(world, null, null, chance, game);
    }

    /// <summary>The houses of a lane of other people, fitted out for whoever lives in them by now. (The classic lane's are already.)</summary>
    static void Fit(World world, NewGame game)
    {
        if (game.Lane != FRESH) return;
        LaneInteriors.Live(world);
        foreach (var agent in world.Agents) Moods.Refresh(world, agent);
    }

    static World Start(World world, string? householdId, string? agentId, double? chance, NewGame? game = null)
    {
        if (chance is { } luck && double.IsFinite(luck)) world.Rng = Math.Floor(Math.Clamp(luck, 0, 1) * 2147483646) + 1;
        if (householdId != null) Households.SwitchHousehold(world, householdId);
        var player = world.Agents.FirstOrDefault((agent) => agent.Role == "player");
        var asked = world.Agents.FirstOrDefault((agent) => agent.Id == agentId);
        if (player != null && asked != null && asked != player && asked.HouseholdId == player.HouseholdId)
        {
            player.Role = "resident";
            if (player.Action?.Type == "go" && player.Action.Next?.Type == "idle") player.Action = null;
            if (asked.Action?.Type == "go") Actions.CancelAction(world, asked);
            asked.Role = "player";
        }
        Guide.Begin(world);
        Care.Begin(world);
        Crime.Begin(world, game?.Dark ?? Crime.NEW_GAMES, game?.Petty ?? true);
        return world;
    }

    public static List<StartHome> Homes(World world)
    {
        // (Who is whose brother is written down as their lives are: without that, they were friends sharing.)
        Life.Ensure(world);
        return HomesOf(world);
    }

    static List<StartHome> HomesOf(World world) => world.Households
        .Select((home) =>
        {
            var people = home.MemberIds.Select((id) => world.Agents.FirstOrDefault((agent) => agent.Id == id)).Where((agent) => agent != null).Select((agent) => agent!).ToList();
            var purse = world.Economy?.Households.FirstOrDefault((one) => one.Id == home.Id);
            return new StartHome(home.Id, home.Name, home.Tenure == "own" ? "Their own home" : "Rented", Math.Floor(purse?.Marks ?? people.Sum((agent) => agent.Money)),
                people.OrderBy((agent) => Grown.Is(agent) ? 0 : 1).Select((agent) => new StartPerson(agent.Id, agent.Name, Line(world, agent), agent.Appearance, Grown.Is(agent), Hearth.Core.Sim.Look.Wools.For(world, agent).Name) { Stage = LifeStages.Drawn(agent) }).ToList()) { About = About(world, home) };
        })
        .Where((home) => home.People.Count > 0)
        .ToList();

    static string Line(World world, Agent agent)
    {
        var years = $"{(long)Math.Floor(Aging.YearsOf(agent))}";
        // (A lane without the day's costs goes by the first nine's list.)
        var site = Careers.JobNow(world, agent.Id) is { } job ? Workplaces.WORK_SITES.FirstOrDefault((one) => one.Id == job.WorkplaceId) : null;
        return site != null ? $"{years} · {site.Name}" : years;
    }

    static string Count(int n) => n switch { 1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", _ => $"{n}" };

    /// <summary>Who the people of a house are to each other.</summary>
    static string About(World world, Household home)
    {
        var people = home.MemberIds.Select((id) => world.Agents.FirstOrDefault((agent) => agent.Id == id)).Where((agent) => agent != null).Select((agent) => agent!).ToList();
        var little = Family.InfantsAt(world, home.Id).ToList();
        string Rel(string a, string b) => Family.Relation(world, a, b);
        var heads = people.Where((agent) => Grown.Is(agent)).OrderByDescending(Aging.YearsOf).ToList();
        var children = people.Where((agent) => !Grown.Is(agent)).Select((agent) => agent.Id).Concat(little.Select((infant) => infant.Id)).ToList();
        var kids = children.Count == 0 ? "" : children.Count == 1 ? "a child" : $"{Count(children.Count)} children";
        if (heads.Count == 0) return "";
        if (heads.Count == 1) return kids.Length == 0 ? "On their own" : heads.Any((head) => children.All((id) => Rel(head.Id, id) is "son" or "daughter")) ? $"A parent and {kids}" : $"A relative and {kids}";
        var (one, two) = (heads[0], heads[1]);
        var word = Life.RomanceOf(world, one.Id, two.Id) is "living" or "partners" || heads.Count > 2 && Life.PartnerOf(world, one.Id) != null ? "Partners"
            : Rel(one.Id, two.Id) switch { "son" or "daughter" => children.Count > 0 ? "Three generations" : "A parent and a grown child", "brother" or "sister" => "Brothers and sisters", "" => "Friends sharing", _ => "Family" };
        if (word == "Brothers and sisters" && heads.Count == 2) word = (one.Look?.Person.Frame, two.Look?.Person.Frame) switch { ("feminine", "feminine") => "Two sisters", ("masculine", "masculine") => "Two brothers", _ => "Brother and sister" };
        return word == "Three generations" || kids.Length == 0 ? word : $"{word}, and {kids}";
    }

    /// <summary>
    /// The lane on its first morning, played from this household, by this member of it (null or unknown: its first).
    /// The people and the houses are the seed's; <paramref name="chance"/> (0..1) sets the days' own luck, so two games
    /// on the same lane go different ways. Null leaves the seed's.
    /// </summary>
    public static World Begin(double seed, string? householdId, string? agentId = null, double? chance = null)
    {
        return Start(Worlds.CreateFurnishedLane(seed), householdId, agentId, chance);
    }
}
