using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// Where people live and what they live on as the generations turn: beds, setting up in an empty house,
/// first jobs and retiring, and a newcomer now and then to a house nobody has wanted.
/// </summary>
public static class Lodging
{
    public const double RETIRES = 70;
    /// <summary>Fewer grown people than this, and a house empty for a few days finds someone from elsewhere.</summary>
    const int FEW = 11;
    const double STANDS_EMPTY = 2;

    public static readonly string[] HOUSES = { "birch-house", "maple-house", "cedar-house", "willow-house", "moss-house", "orchard-house", "ash-house" };

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    /// <summary>How many more people a house has beds, or places for beds, for: counting the little ones and those on the way.</summary>
    public static int BedRoom(World world, string house)
    {
        var home = world.Households.FirstOrDefault((item) => item.HomeChunkId == house);
        var state = world.Life?.Family;
        var heads = (home?.MemberIds.Count ?? 0) + (home == null ? 0 : (state?.Infants.Count((infant) => infant.HouseholdId == home.Id) ?? 0) + (state?.Expecting.Count((row) => Find(world, row.A)?.HouseholdId == home.Id) ?? 0));
        // (In a house with walls of its own, as many as would still go in, found as Furnish would find the place.)
        if (world.Buildings.TryGetValue(house, out var model) && model.Walls.Count > 0) return Furnish.BedsFor(world, house, heads + 1) - heads;
        var beds = world.Objects.Count((obj) => obj.ChunkId == house && obj.Unreachable != true && ObjectActions.FixtureOf(obj) == "bed");
        // (A house nobody lives in has not got all its own yet: Furnish.Ensure sees to that as somebody comes.)
        beds += Furnish.PIECES.Concat(Furnish.SPARES).Count((piece) => piece.ChunkId == house && piece.Kind == "bed" && !world.Objects.Any((obj) => obj.Id == piece.Id));
        return beds - heads;
    }

    /// <summary>More of them than there are beds, and places for a bed. Whoever sleeps in a cot takes up none.</summary>
    static bool Crowded(World world, Household home) => world.Buildings.TryGetValue(home.HomeChunkId, out var model) && model.Walls.Count > 0
        ? Furnish.BedsFor(world, home.HomeChunkId, home.MemberIds.Count) < home.MemberIds.Count
        : BedRoom(world, home.HomeChunkId) + (world.Life?.Family?.Infants.Count((infant) => infant.HouseholdId == home.Id) ?? 0) + (world.Life?.Family?.Expecting.Count((row) => Find(world, row.A)?.HouseholdId == home.Id) ?? 0) < 0;

    public static IEnumerable<string> EmptyHouses(World world) => HOUSES.Where((house) => world.Households.All((home) => home.HomeChunkId != house || home.MemberIds.Count == 0) && !Mourning.Shunned(world, house) && !Crime.Unfound(world, house));

    internal static void NewDay(World world)
    {
        Work(world);
        var state = Family.StateOf(world);
        var empty = EmptyHouses(world).ToList();
        foreach (var house in empty) if (!state.Empty.ContainsKey(house)) state.Empty[house] = world.Clock.Day;
        foreach (var house in state.Empty.Select((row) => row.Key).Where((house) => !empty.Contains(house)).ToList()) state.Empty.Remove(house);
        if (empty.Count == 0) return;
        if (MoveOut(world, empty)) return;
        Newcomer(world, state, empty);
    }

    // ---- work

    static void Work(World world)
    {
        if (world.Economy == null) return;
        foreach (var agent in world.Agents)
        {
            // (Nobody is taken on, or hangs up their coat, from a cell.)
            if (agent.Life == null || !Grown.Is(agent) || Law.Kept(world, agent.Id)) continue;
            var years = Aging.YearsOf(agent);
            var job = Life.EconomyHomeOf(world, agent.Id)?.Employments.FirstOrDefault((item) => item.CharacterId == agent.Id);
            if (job != null)
            {
                if (years < RETIRES || agent.Role == "player") continue;
                Life.SetEmployment(world, agent.Id, (had, _) => (null, had != null));
                (agent.Life.Step, agent.Life.Standing, agent.Life.LostCareer) = (-1, 0, null);
                Life.Remember(world, agent, "retired", $"Hung up my coat at the {Life.WorkName(job.CareerId)} for good", null, 0.6, 72);
                Life.AddMoodlet(world, agent, "retired", "Every day is mine now", 8, "happy", 2880);
                Life.Tell(world, $"{Life.First(agent)} has retired from the {Life.WorkName(job.CareerId)}", new List<string> { agent.Id }, true, "work", 74);
                continue;
            }
            // (Nobody is taken on to hang their coat up again the same week.)
            if (years >= RETIRES - 4 || agent.Life.LostCareer != null || agent.Role == "player" || Family.InfantsAt(world, agent.HouseholdId).Any() && Family.GrownAt(world, agent.HouseholdId).Count > 1) continue;
            if (Life.Hash(world, agent.Id, "work", world.Clock.Day) > 0.3 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 0.4) continue;
            var open = OpenWork(world);
            if (open.Count == 0 || Mourning.TurnedDown(world, agent)) continue;
            Hire(world, agent, open[(int)(Life.Hash(world, agent.Id, "career") * open.Count)]);
        }
    }

    /// <summary>The lane's jobs nobody holds.</summary>
    public static List<string> OpenWork(World world)
    {
        var held = world.Economy.Households.SelectMany((home) => home.Employments).Select((job) => job.CareerId).ToHashSet();
        return Workplaces.WORK_SITES.Select((site) => site.CareerId).Distinct().Where((career) => !held.Contains(career) && Catalog.CAREERS.Any((item) => item.Id == career)).ToList();
    }

    internal static void Hire(World world, Agent agent, string careerId)
    {
        var site = Workplaces.WORK_SITES.First((item) => item.CareerId == careerId);
        Life.SetEmployment(world, agent.Id, (_, _) => (new Employment { CharacterId = agent.Id, CareerId = careerId, WorkplacePlaceId = site.Id, StepIndex = 0, BlocksOnStep = 0, BankedSimSeconds = 0 }, true));
        agent.Life!.Step = 0;
        // (Taken on at midnight, in their sleep: when to get up is worked out again, or they slept till their old hour, three hours into a baker's day.)
        if ((agent.Channels?.Posture ?? agent.Action) is { Verb: "sleep", UntilRested: false } sleep) sleep.UntilRested = true;
        Life.Remember(world, agent, "hired", $"Started at the {Life.WorkName(careerId)}", null, 0.6, 58);
        Life.AddMoodlet(world, agent, "hired", "A new job", 7, "happy", 1440);
        Life.Tell(world, $"{Life.First(agent)} has started at the {Life.WorkName(careerId)}", new List<string> { agent.Id }, true, "work", 66);
    }

    // ---- moving out

    static bool MoveOut(World world, List<string> empty)
    {
        foreach (var agent in world.Agents.ToList())
        {
            if (agent.Role == "player" || Why(world, agent) is not { } why) continue;
            if (Life.Hash(world, agent.Id, "leave", world.Clock.Day) > (why == "crowded" ? 0.6 : 0.22)) continue;
            // (Out of the played household nobody goes, unless the player has said so: "own_place" asks.)
            if (LifeGoals.Played(world, agent))
            {
                // Give the household a chance to answer before another mover or newcomer takes the house.
                if (Director.Start(world, "own_place", agent.Id)) return true;
                continue;
            }
            Settle(world, agent, empty[0], true);
            return true;
        }
        return false;
    }

    /// <summary>Why somebody might set up a home of their own: "raised" (they live with whoever raised them, and it is time), "crowded" (the house is fuller than its beds), or null.</summary>
    internal static string? Why(World world, Agent agent)
    {
        var years = Aging.YearsOf(agent);
        if (agent.Life == null || Law.Kept(world, agent.Id) || years < 20 || years >= 60 || Expect.Of(world, agent.Id) != null || Households.HouseholdById(world, agent.HouseholdId) is not { } home || home.MemberIds.Count < 2) return null;
        if (Life.RomanceOf(world, agent.Id, Life.PartnerOf(world, agent.Id) ?? "") == "living") return null;
        if (Crowded(world, home) && !Family.ChildrenOf(world, agent.Id).Any((child) => child.Died == null)) return "crowded";
        return home.MemberIds.Any((id) => Family.Relation(world, agent.Id, id) is "mother" or "father" or "grandmother" or "grandfather") ? "raised" : null;
    }

    /// <summary>A person of the lane sets up a household in an empty house, their partner with them where there is one free to come.</summary>
    public static Household? Settle(World world, Agent agent, string house, bool tell)
    {
        if (!EmptyHouses(world).Contains(house)) return null;
        var from = Households.HouseholdById(world, agent.HouseholdId);
        // A start in life: a share of what home has.
        var purse = world.Economy?.Households.FirstOrDefault((home) => home.Id == agent.HouseholdId);
        var start = purse != null ? Math.Floor(Math.Min(30, purse.Marks / 3)) : 0;
        if (start > 0 && !Link.SpendPurse(world, agent, start, agent.HomeChunkId, "start-in-life")) start = 0;
        var made = Found(world, house, Math.Max(12, start));
        Life.Relocate(world, agent, made.Id);
        Family.Count(world, "founded");
        Life.Remember(world, agent, "own_home", $"Moved into {made.Name}, a place of my own", null, 0.8, 76);
        Life.AddMoodlet(world, agent, "own-home", "A place of my own", 9, "happy", 2880);
        if (tell) Life.Tell(world, $"{Life.First(agent)} has moved into {made.Name}", new List<string> { agent.Id }, true, "moved", 78, from == null ? null : $"{Life.First(agent)} moved out of {from.Name} and into {made.Name}");
        return made;
    }

    /// <summary>An empty household in a house, with a purse and a lease.</summary>
    internal static Household Found(World world, string house, double marks)
    {
        // (The first household is never struck off, even with nobody left in it: it takes new people as it is.)
        if (world.Households.FirstOrDefault((home) => home.HomeChunkId == house) is { } kept)
        {
            if (world.Economy != null) world.Economy = world.Economy with { Households = world.Economy.Households.Select((item) => item.Id == kept.Id ? item with { Marks = item.Marks + marks, Envelopes = Money.AddEnvelopes(item.Envelopes, Money.Allocate(marks, item.BudgetShares)) } : item).ToList() };
            return kept;
        }
        var name = Layout.StructureById(house)?.Name ?? house;
        var id = house.Replace("-house", "", StringComparison.Ordinal);
        for (var n = 2; world.Households.Any((home) => home.Id == id) || world.Economy?.Households.Any((home) => home.Id == id) == true; n++) id = $"{house.Replace("-house", "", StringComparison.Ordinal)}-{n}";
        var made = new Household { Id = id, Name = name, HomeChunkId = house, Tenure = "rent" };
        world.Households.Add(made);
        if (world.Economy != null)
        {
            var rent = HomeHousing.RentMarks(house);
            var homes = world.Economy.Households.Append(Money.BuildHousehold(new HouseholdDraft
            {
                Id = id, ResidencePlaceId = house, MemberIds = new(), Marks = marks, WeeklyRentMarks = rent, BudgetShares = Catalog.DEFAULT_BUDGET_SHARES, Employments = new(),
            })).ToList();
            var leases = world.Economy.Leases.Where((lease) => lease.PlaceId != house).Append(new ResidenceLease { PlaceId = house, WeeklyRentMarks = rent, OccupantHouseholdId = id }).ToList();
            var city = world.Economy.City;
            if (city.Places.All((place) => place.Id != house) && Layout.StructureById(house) is { } at)
                city = city with { Places = city.Places.Append(new CityPlace { Id = house, Name = name, Kind = "residence", X = (at.MinX + at.MaxX) / 2, Z = (at.MinZ + at.MaxZ) / 2, Radius = 8 }).ToList() };
            world.Economy = world.Economy with { Households = homes, Leases = leases, City = city };
        }
        return made;
    }

    // ---- new faces

    static void Newcomer(World world, FamilyState state, List<string> empty)
    {
        if (Family.Heads(world) >= Expect.ROOM - 2 || world.Agents.Count((agent) => Grown.Is(agent)) >= FEW) return;
        var house = empty.FirstOrDefault((item) => state.Empty.TryGetValue(item, out var since) && world.Clock.Day - since >= STANDS_EMPTY && !Mourning.Shunned(world, item));
        if (house == null || Life.Hash(world, house, "newcomer", world.Clock.Day) > 0.4) return;
        // A lane with no children on it draws a family sooner than anyone else.
        var young = world.Agents.Any((agent) => !Grown.Is(agent)) || state.Infants.Count > 0;
        var kind = Life.Hash(world, house, "couple", world.Clock.Day);
        var couple = kind < 0.6;
        var child = young ? kind < 0.25 : kind < 0.75;
        var made = Found(world, house, 24);
        var family = Family.SURNAMES[(int)(Life.Hash(world, house, "surname", world.Clock.Day) * Family.SURNAMES.Length)];
        // A change to the catalogue must not change who arrived or how old they are.
        Func<double> LookStream(string salt) =>
            new RngStream((uint)(Life.Hash(world, house, $"look-{salt}", world.Clock.Day) * uint.MaxValue)).Next;
        Agent Come(string salt)
        {
            var seed = Life.Hash(world, house, salt, world.Clock.Day);
            var next = new RngStream((uint)(seed * uint.MaxValue)).Next;
            var frame = next() < 0.5 ? "feminine" : "masculine";
            var look = Natural.Settle(LookRandom.RandomLook(LookData.CATALOGUE, LookStream(salt), frame), FormattableString.Invariant($"{house}{salt}{world.Clock.Day}"));
            var first = Family.FreshName(world, frame, house + salt);
            var id = Family.FreshId(world, first);
            var traits = new Traits { Sociability = Math.Round(0.2 + next() * 0.7, 2), Diligence = Math.Round(0.2 + next() * 0.7, 2), Playfulness = Math.Round(0.2 + next() * 0.7, 2), Neatness = Math.Round(0.2 + next() * 0.7, 2), NightOwl = next() < 0.2 };
            return NewPerson(world, made, id, $"{first} {family}", look, (child ? 28 : 22) + Math.Floor(next() * 12), traits);
        }
        var one = Come("one");
        var other = couple ? Come("two") : null;
        Family.Ensure(world);
        foreach (var agent in new[] { one, other }) if (agent != null) Family.PersonOf(world, agent.Id)!.Came = world.Clock.Day;
        foreach (var agent in new[] { one, other }) if (agent != null) { Life.EnsureAgent(world, agent); Family.Count(world, "came"); }
        if (other != null)
        {
            foreach (var (a, b) in new[] { (one, other), (other, one) })
            {
                var row = SocialModel.Feelings(world, a.Id, b.Id);
                (row.Friendship, row.Familiarity, row.Closeness, row.Trust) = (70, 85, 68, 72);
                if (Grown.Fits(Aging.YearsOf(a), Aging.YearsOf(b))) row.Attraction = 66;
            }
            Relationships.ShiftAffinity(world, one.Id, other.Id, 60 - Relationships.AffinityBetween(world, one.Id, other.Id));
            if (Grown.Fits(Aging.YearsOf(one), Aging.YearsOf(other))) Life.Couple(world, one, other, "living");
            Family.Pair(world, one.Id, other.Id);
        }
        if (child)
        {
            // (A child of theirs, old enough to have started school somewhere else.)
            var next = new RngStream((uint)(Life.Hash(world, house, "child", world.Clock.Day) * uint.MaxValue)).Next;
            var frame = next() < 0.5 ? "feminine" : "masculine";
            var years = 5 + Math.Floor(next() * 5);
            var look = Genetics.ChildOf(one.Look!.Person, (other ?? one).Look!.Person, LookData.CATALOGUE, LookStream("child"), frame);
            var first = Family.FreshName(world, frame, house + "child");
            var id = Family.FreshId(world, first);
            state.People.Add(new TreePerson { Id = id, Name = $"{first} {family}", Frame = frame, Came = world.Clock.Day, Parents = other == null ? new() { one.Id } : new() { one.Id, other.Id } });
            var kid = NewPerson(world, made, id, $"{first} {family}", look, years, Expect.Nature(world, id, one.Traits, (other ?? one).Traits));
            Life.EnsureAgent(world, kid);
            Family.Count(world, "came");
            foreach (var parent in other == null ? new[] { one } : new[] { one, other }) Upbringing.Dear(world, kid, parent, 0.8);
        }
        var names = child ? $"{(other == null ? Life.First(one) : $"{Life.First(one)}, {Life.First(other)}")} and {Life.First(world.Agents[^1])} {family}" : other == null ? one.Name : $"{Life.First(one)} and {Life.First(other)} {family}";
        Life.Tell(world, $"{names} {(other == null && !child ? "has" : "have")} moved into {made.Name}", new List<string> { one.Id }, true, "moved", 80, $"{names} moved to the lane, into {made.Name}");
    }

    /// <summary>
    /// A new resident of a household, standing just inside its door: everything a person needs to live here, and
    /// nothing of anyone else's. Their id is given (someone who grew up here keeps the one in the tree).
    /// </summary>
    internal static Agent NewPerson(World world, Household home, string id, string name, LookV2 look, double years, Traits traits)
    {
        var next = new RngStream((uint)(Life.Hash(world, id, "clothes") * uint.MaxValue)).Next;
        var agent = new Agent
        {
            Id = id, Name = name, Role = "resident", HouseholdId = home.Id, HomeChunkId = home.HomeChunkId, AgeYears = years, Traits = traits,
            LifeStage = Aging.LifeStageOf(years), Look = look, Needs = new NeedValues { Hunger = 72, Energy = 82, Social = 58, Purpose = 60 }, Memory = new(), Story = 0,
        };
        var door = Commute.HomeDoor(agent);
        (agent.X, agent.Z) = (door.X + (Life.Hash(world, id, "door") - 0.5) * 0.8, door.Z);
        agent.Motives = Needs.StartingMotives(agent.Needs);
        if (look.Outfits.Count == 0 || years < Grown.YEARS) look.Outfits = LookDefaults.DefaultOutfits(look.Person, LookData.CATALOGUE, next);
        Heads.Fill(world, id, look, true);
        PlayWardrobe.Arriving(world.Agents, look, years, next);
        LookApply.SetLook(agent, look);
        LookApply.SetWearing(agent, new Wearing { Occasion = "everyday", Outfit = look.Outfits["everyday"][0].Id });
        // (With what they want from the first minute, or a day saved just then would go on differently.)
        agent.Goals ??= Goals.SeedGoals(agent, Life.Now(world));
        world.Agents.Add(agent);
        home.MemberIds.Add(id);
        if (world.Economy != null)
            world.Economy = world.Economy with { Households = world.Economy.Households.Select((item) => item.Id == home.Id && !item.MemberIds.Contains(id) ? item with { MemberIds = item.MemberIds.Append(id).ToList() } : item).ToList() };
        agent.Money = world.Economy?.Households.FirstOrDefault((item) => item.Id == home.Id)?.Marks ?? 0;
        Link.AddBondPerson(world, agent);
        SocialModel.EnsureSociety(world);
        Family.LinkKin(world, id);
        Furnish.Settle(world, home.Id);
        return agent;
    }
}
