using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using EconomyMoney = Hearth.Core.Economy.Money;
using SimAction = Hearth.Core.Sim.Action;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// A lane left running with a player who does anything at all: uses, walks, talks, calls things off, changes clothes,
/// goals, homes and paces, shops, furnishes a house, saves and loads. Every sim hour it asks whether what must always
/// hold still does (<see cref="Look"/>), and every few days whether a save is the world it was taken from
/// (<see cref="Reload"/>). What it finds goes in <see cref="Faults"/>, once a kind and person, with the day.
/// <para>The player's choices come from their own numbers, so a seed always gives the same run.</para>
/// </summary>
public sealed class Soak
{
    const string SAVED_AT = "2026-01-01T00:00:00.000Z";
    /// <summary>Sim minutes between looks.</summary>
    const double LOOK_EVERY = 60;

    public World World { get; private set; }
    public List<string> Faults { get; } = new();
    /// <summary>Each time the net under the walks was used (<see cref="Headway"/>): nobody stayed stuck, but what they were after has a fault.</summary>
    public List<string> Nets { get; } = new();
    /// <summary>What was asked, by kind: how many were taken and how many refused.</summary>
    public SortedDictionary<string, (int Done, int Refused)> Asked { get; } = new(StringComparer.Ordinal);

    /// <summary>Why build mode's edits were refused.</summary>
    public SortedDictionary<string, int> Refusals { get; } = new(StringComparer.Ordinal);

    readonly double _seed;
    readonly HashSet<string> _told = new();
    readonly Dictionary<string, Track> _tracks = new();
    int _built;

    sealed class Track
    {
        /// <summary>The spot they last got away from, when, and the minutes of walking and of standing in something since.</summary>
        public double X, Z, Story, Walked, Walled;
        public double SinceAct, SinceIdle, HeadAt;
        /// <summary>What they are doing, itself and not in words: two naps on one bed are two naps.</summary>
        public SimAction? Act;
        public string Head = "";
    }

    /// <param name="lane">The lane it is run on; null: Cinder Lane classic.</param>
    /// <param name="poor">Leave the purses as they are: whoever is hungry then is hungry on what they have.</param>
    public Soak(double seed, Func<double, World>? lane = null, bool poor = false)
    {
        _seed = seed;
        World = lane != null ? lane(seed) : Worlds.CreateLane(seed);
        Guide.Begin(World);
        if (poor) return;
        // (Something to spend, or the shops and the builder refuse everything.)
        World.Economy = World.Economy with { Households = World.Economy.Households.Select((h) => h with { Marks = 400, Envelopes = EconomyMoney.Allocate(400, h.BudgetShares) }).ToList() };
        foreach (var agent in World.Agents) if (World.Economy.Households.Any((h) => h.Id == agent.HouseholdId)) agent.Money = 400;
    }

    static double Now(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    void Fault(string kind, string who, string text)
    {
        if (_told.Add($"{kind}|{who}")) Faults.Add($"seed {_seed} day {World.Clock.Day:0} {Time.FormatClock(World.Clock.Minute)} {kind} {who}: {text}");
    }

    /// <summary>Run this many days. A save is checked at the end of every <paramref name="reloadEvery"/>th day, and the run goes on from the loaded copy.</summary>
    /// <summary>Something to look at after every step (a test that follows one person).</summary>
    public System.Action<World>? Each { get; init; }

    public void Run(int days, int reloadEvery = 3)
    {
        for (var day = 1; day <= days && Faults.Count < 40; day++)
        {
            var random = new Random((int)(_seed * 7919 + day * 104729));
            RunHours(World, random, 24, look: true);
            Totals();
            // (Each world is asked once, at its end: a reload goes on in a copy, which starts its own list.)
            Net();
            if (reloadEvery > 0 && day % reloadEvery == 0) Reload(random.Next(), adopt: true);
        }
    }

    int _netted;
    readonly List<(string Who, string Key, double At)> _gaveUp = new();

    /// <summary>How often somebody gave up the same thing again within two hours.</summary>
    public int Repeats { get; private set; }

    void Net()
    {
        var uses = Headway.UsesOf(World);
        foreach (var use in uses.Skip(_netted))
        {
            Nets.Add($"seed {_seed} net {use}");
            // (Past a tight place, or out of one, is through: nothing was given up.)
            if (use.Why.Contains("squeezed past", StringComparison.Ordinal)) continue;
            // (Once is the net doing its work. The same two, or the same thing, again within two hours is somebody sent back to it.)
            var now = use.Day * 1440 + use.Minute;
            var again = _gaveUp.Count((row) => row.Who == use.Who && row.Key == use.Key && now - row.At is > 0 and < Headway.AVOID);
            var person = World.Agents.Any((agent) => agent.Id == use.Key);
            _gaveUp.Add((use.Who, use.Key, now));
            if (again == 0) continue;
            Repeats++;
            if (person || again >= 2) Fault("again", use.Who, $"gave up {use.Key} {again + 1} times in two hours, last at {use.X:0.0},{use.Z:0.0}");
        }
        _netted = uses.Count;
    }

    void RunHours(World world, Random random, double hours, bool look)
    {
        var end = Now(world) + hours * 60;
        var nextAct = Now(world) + random.Next(5, 40);
        var nextLook = Now(world) + LOOK_EVERY;
        while (Now(world) < end)
        {
            // (The camera is where the player is, as in play.)
            if (world.Agents.FirstOrDefault((a) => a.Role == "player") is { } me) world.Watch = new Watch { X = me.X, Z = me.Z };
            if (world.Clock.TimeScale <= 0) world.Clock.TimeScale = Time.PACE_SCALE[3];
            var before = Now(world);
            SimLoop.Simulate(world, 1);
            if (look) foreach (var agent in world.Agents) Follow(agent, Now(world), Now(world) - before);
            if (look) Each?.Invoke(world);
            if (Now(world) >= nextAct)
            {
                nextAct = Now(world) + random.Next(3, 60);
                Act(world, random, look);
            }
            if (look && Now(world) >= nextLook)
            {
                nextLook = Now(world) + LOOK_EVERY;
                Look();
            }
        }
    }

    // ---- The player ------------------------------------------------------------------------------------

    static T? Pick<T>(IReadOnlyList<T> list, Random random) => list.Count == 0 ? default : list[random.Next(list.Count)];

    /// <summary>The first sim second at which a loaded copy parts from the world it was saved from, and how: for finding what a save leaves out.</summary>
    public string? FirstParting(int choices, double hours = 6)
    {
        var copy = SaveFormat.LoadWorld(Text(World));
        var (one, two) = (new Random(choices), new Random(choices));
        var built = _built;
        for (var i = 0; i < hours * 60 / 0.45; i++)
        {
            foreach (var (world, random) in new[] { (World, one), (copy, two) })
            {
                _built = built;
                if (world.Agents.FirstOrDefault((a) => a.Role == "player") is { } me) world.Watch = new Watch { X = me.X, Z = me.Z };
                if (world.Clock.TimeScale <= 0) world.Clock.TimeScale = Time.PACE_SCALE[3];
                SimLoop.Simulate(world, 1);
                if (i % 60 == 59) Act(world, random, false);
            }
            if (Difference(Text(World), Text(copy)) is { } parted) return $"day {World.Clock.Day} {Time.FormatClock(World.Clock.Minute)} (step {i}): {parted}";
        }
        return null;
    }

    void Act(World world, Random random, bool count)
    {
        var me = world.Agents.FirstOrDefault((a) => a.Role == "player");
        if (me == null) return;
        void Said(string kind, bool ok)
        {
            if (!count) return;
            var was = Asked.GetValueOrDefault(kind);
            Asked[kind] = ok ? (was.Done + 1, was.Refused) : (was.Done, was.Refused + 1);
        }
        switch (random.Next(100))
        {
            case < 34:
            {
                // Mostly at home, now and then anywhere at all.
                var near = random.Next(8) > 0 ? world.Objects.Where((o) => o.ChunkId == me.HomeChunkId).ToList() : world.Objects;
                if (Pick(near, random) is not { } obj) return;
                var offers = ObjectActions.OffersFor(obj).Concat(LiveOffers.For(world, me, obj)).ToList();
                if (Pick(offers, random) is { } offer) Said("use", Actions.QueueUse(world, me, obj.Id, offer.Id).Ok);
                return;
            }
            case < 44:
                Said("walk", Actions.QueueWalk(world, me, me.X + random.Next(-20, 21), me.Z + random.Next(-20, 21), random.Next(6) == 0 ? 1 : 0).Ok);
                return;
            case < 64:
            {
                var them = random.Next(3) > 0
                    ? world.Agents.Where((a) => a.Id != me.Id).OrderBy((a) => Math.Abs(a.X - me.X) + Math.Abs(a.Z - me.Z)).ThenBy((a) => a.Id, StringComparer.Ordinal).First()
                    : Pick(world.Agents.Where((a) => a.Id != me.Id).ToList(), random)!;
                var offers = SocialOffers.SocialMenuOf(world, me, them).Offers.Select((o) => o.Id).ToList();
                if (Channels.LiveTalk(me)?.PartnerId == them.Id) offers.AddRange(Chatter.TopicsFor(world, me, them).Select((t) => Chatter.TOPIC_PREFIX + t.Id));
                if (Pick(offers, random) is { } offer) Said("social", Actions.OfferSocial(world, me, them.Id, offer).Length > 0);
                return;
            }
            case < 69: Actions.StopAction(world, me); Said("stop", true); return;
            case < 72: Actions.DropQueued(me, random.Next(3)); Said("drop", true); return;
            case < 74: Live.RaiseQueued(me, random.Next(3)); Said("raise", true); return;
            case < 77: Dress.ChangeInto(world, me, Pick(Hearth.Core.Sim.Look.LookSlots.OCCASIONS, random)!, "player"); Said("dress", true); return;
            case < 82:
                if (Pick(Workplaces.WORK_SITES, random) is { } site) Actions.PerformDuty(world, me, new DutyOrder("attend", site.Id, Attendance: "follow"));
                Said("duty", true);
                return;
            case < 85:
                // The next person (Tab), anyone's.
                if (Pick(world.Agents.Where((a) => a.Role != "player" && a.HouseholdId != "").ToList(), random) is { } next)
                {
                    me.Role = "resident";
                    if (me.Action?.Type == "go" && me.Action.Next?.Type == "idle") me.Action = null;
                    if (next.Action?.Type == "go") Actions.CancelAction(world, next);
                    next.Role = "player";
                }
                Said("control", true);
                return;
            case < 87: Said("home", Pick(world.Households, random) is { } other && HomeHousing.SwitchHousehold(world, other.Id).Ok); return;
            case < 89:
            {
                var home = world.Households.FirstOrDefault((h) => h.Id == me.HouseholdId);
                if (home != null) Said("tenure", HomeHousing.SetTenure(world, home.Id, home.Tenure == "own" ? "rent" : "own").Ok);
                return;
            }
            case < 91: Said("host", LifeGoals.HostOne(world, me).Ok); return;
            case < 93:
                if (Pick(LifeGoals.Suggest(world, me), random) is { } goal) Said("goal", LifeGoals.Choose(world, me, goal.Key));
                return;
            case < 95:
                if (Pick(HomePurse.Offers(world, me).Concat(HomePurse.Extras(world, me)).ToList(), random) is { } buy) Said("buy", HomePurse.Buy(world, me, buy.Kind, buy.Target).Ok);
                return;
            case < 96: Autonomy.Set(world, me, Autonomy.Next(Autonomy.LevelOf(me))); Said("autonomy", true); return;
            case < 98: world.Clock.TimeScale = Time.PACE_SCALE[random.Next(4) == 0 ? 1 : 3]; Said("pace", true); return;
            default: Said("build", Furnish(world, me, random)); return;
        }
    }

    static readonly (string Kind, string? Catalog, double Width, double Depth)[] SHELF =
    {
        ("bed", "bed", 1.15, 1.85), ("table", null, 1.2, 0.8), ("seat", null, 0.5, 0.5), ("cupboard", "cupboard", 0.7, 0.55), ("prop", "sink", 1.3, 0.58), ("desk", null, 1.2, 0.6),
    };

    /// <summary>One edit of the house they stand in, paid from the purse: a piece put down, moved, turned or cleared.</summary>
    bool Furnish(World world, Agent me, Random random)
    {
        var model = world.Building;
        if (model.Walls.Count == 0)
        {
            if (Hearth.Core.Sim.Layout.InsideClosedHouse(me.X, me.Z) is not { } house) return false;
            model = BuildLife.AdoptStructure(model, house.Id, BuildLife.AshBathOn(world));
        }
        if (model.AdoptedStructureId != null) model = Builtins.Adopt(model, world);
        var session = new BuildingSession("soak", world.Building);
        session.Replace(model);
        var walls = model.Walls.Where((w) => (w.Story ?? 0) == 0).ToList();
        var at = Edit.Snap(new Vec2(
            walls.Min((w) => Math.Min(w.A.X, w.B.X)) + random.NextDouble() * (walls.Max((w) => Math.Max(w.A.X, w.B.X)) - walls.Min((w) => Math.Min(w.A.X, w.B.X))),
            walls.Min((w) => Math.Min(w.A.Z, w.B.Z)) + random.NextDouble() * (walls.Max((w) => Math.Max(w.A.Z, w.B.Z)) - walls.Min((w) => Math.Min(w.A.Z, w.B.Z)))));
        var turn = random.Next(4) * Math.PI / 2;
        BuildingResult<HouseholdModel> edit;
        if (random.Next(3) > 0 || Pick(model.Furniture, random) is not { } piece)
        {
            var (kind, catalog, width, depth) = SHELF[random.Next(SHELF.Length)];
            string id;
            do id = $"soak-{++_built}"; while (model.Furniture.Any((p) => p.Id == id));
            edit = Validate.TryAddFurniture(model, new FurniturePiece { Id = id, Kind = kind, Catalog = catalog, Position = at, Rotation = turn, Footprint = new Footprint(width, depth), Story = 0, Paid = Cost.FurniturePrice(kind) });
        }
        else edit = random.Next(3) switch
        {
            0 => Validate.TryRemoveFurniture(model, piece.Id),
            1 => Revise.TryTurnFurniture(model, piece.Id, piece.Rotation + Math.PI / 2),
            _ => Revise.TryMoveFurniture(model, piece.Id, at, piece.Rotation),
        };
        var done = Hearth.Core.Building.Play.ApplyEdit(session, edit, BuildLife.PursePort(world));
        if (!done.Ok)
        {
            foreach (var issue in done.Issues) Refusals[issue.Code] = Refusals.GetValueOrDefault(issue.Code) + 1;
            return false;
        }
        world.Building = session.Model;
        world.BuildRevision += 1;
        BuildLife.PublishHousehold(world);
        return true;
    }

    // ---- What must always hold -------------------------------------------------------------------------

    /// <summary>Look over the lane as it stands.</summary>
    public void Look()
    {
        var world = World;
        var now = Now(world);
        if (world.Agents.Count((a) => a.Role == "player") != 1) Fault("player", "", $"{world.Agents.Count((a) => a.Role == "player")} people are played");
        if (world.Agents.Select((a) => a.Id).Distinct().Count() != world.Agents.Count) Fault("twice", "", "two people share an id");
        foreach (var agent in world.Agents)
        {
            var id = agent.Id;
            foreach (var (name, value) in Levels(agent))
                if (!double.IsFinite(value) || value < 0 || value > 100) Fault("need", id, $"{name} is {value}");
            if (!double.IsFinite(agent.X) || !double.IsFinite(agent.Z) || !double.IsFinite(agent.Yaw)) Fault("place", id, $"at {agent.X},{agent.Z} facing {agent.Yaw}");
            var b = Hearth.Core.Sim.Layout.BOUNDS;
            if (agent.X < b.MinX - 2 || agent.X > b.MaxX + 2 || agent.Z < b.MinZ - 2 || agent.Z > b.MaxZ + 2) Fault("place", id, $"off the lane at {agent.X:0.0},{agent.Z:0.0}");
            if ((agent.Story ?? 0) is not (0 or 1 or 2)) Fault("place", id, $"on story {agent.Story}");
            Stuck(world, agent, now);

            // One household, and the same one everywhere.
            var homes = world.Households.Where((h) => h.MemberIds.Contains(id)).ToList();
            if (homes.Count != 1 || homes[0].Id != agent.HouseholdId || homes[0].HomeChunkId != agent.HomeChunkId || homes[0].MemberIds.Count((m) => m == id) != 1)
                Fault("home", id, $"says {agent.HouseholdId}/{agent.HomeChunkId}, listed in {string.Join(", ", homes.Select((h) => h.Id))}");
            var purses = world.Economy.Households.Where((h) => h.MemberIds.Contains(id)).ToList();
            if (purses.Count != 1 || purses[0].Id != agent.HouseholdId) Fault("purse", id, $"lives with {agent.HouseholdId}, in the purses of {string.Join(", ", purses.Select((h) => h.Id))}");
            if (world.Economy.Households.SelectMany((h) => h.Employments).Count((j) => j.CharacterId == id) > 1) Fault("job", id, "has two jobs");

            // In one place, doing one thing with their body.
            foreach (var action in Channels.ActivitiesOf(agent).Where(a => a.Type == "use"))
            {
                // The hands channel points at the shift site for packed meals.
                // Validate that reference against both the job in progress and the site list.
                var use = action.ObjectId;
                if (action.Label == Workday.Lunch && action.Verb == "eat" && action.Clip == "eat" &&
                    agent.Action is { Type: "shift" } shift && shift.WorkplaceId == use && Workplaces.WorkSiteById(use) != null) continue;
                if (action.From == null && world.Objects.All(o => o.Id != use)) Fault("gone", id, $"uses {use}, which is not there");
            }
            if ((agent.Queue?.Count ?? 0) > 60) Fault("queue", id, $"{agent.Queue!.Count} things listed");
        }
        foreach (var obj in world.Objects)
        {
            if (string.IsNullOrEmpty(obj.OccupantId)) continue;
            if (world.Agents.FirstOrDefault((a) => a.Id == obj.OccupantId) is not { } who) Fault("held", obj.Id, $"held by {obj.OccupantId}, who is not here");
            else if (!Channels.ActivitiesOf(who).Any() && who.Queue?.Any((q) => q.ObjectId == obj.Id || ObjectActions.SpotMates(world, obj).Any((m) => m.Id == q.ObjectId)) != true) Fault("held", obj.Id, $"held by {who.Id}, who is doing nothing");
        }
        if (world.Objects.Select((o) => o.Id).Distinct().Count() != world.Objects.Count) Fault("twice", "object", string.Join(", ", world.Objects.GroupBy((o) => o.Id).Where((g) => g.Count() > 1).Select((g) => g.Key)));
        // One body in one bed.
        foreach (var bed in world.Agents.Where((a) => a.Action is { Type: "use", Stage: "hold", UntilRested: true }).GroupBy((a) => a.Action!.ObjectId).Where((g) => g.Count() > 1))
            Fault("shared", bed.Key ?? "", string.Join(" and ", bed.Select((a) => $"{a.Id} ({a.Action!.Verb})")));
        foreach (var row in world.Society.Feelings)
            foreach (var axis in DirectedFeelings.FEELINGS)
                if (!double.IsFinite(row[axis]) || row[axis] < 0 || row[axis] > 100) Fault("feeling", $"{row.From}>{row.To}", $"{axis} is {row[axis]}");
        foreach (var bond in world.Relationships)
            if (!double.IsFinite(bond.Affinity) || bond.Affinity < -100 || bond.Affinity > 100) Fault("affinity", $"{bond.A}|{bond.B}", $"{bond.Affinity}");
        foreach (var group in world.Society.Groups)
            if (group.MemberIds.Count < 2 || group.MemberIds.Any((m) => world.Agents.All((a) => a.Id != m))) Fault("group", group.Id, $"has {string.Join(", ", group.MemberIds)}");
        foreach (var twice in world.Society.Groups.SelectMany((g) => g.MemberIds).GroupBy((m) => m).Where((g) => g.Count() > 1)) Fault("twice", twice.Key, "is in two conversations");
        foreach (var bondWith in world.Life?.Bonds ?? new())
            if (world.Agents.All((a) => a.Id != bondWith.A) || world.Agents.All((a) => a.Id != bondWith.B)) Fault("bond", $"{bondWith.A}|{bondWith.B}", "with somebody who is not here");
    }

    static IEnumerable<(string, double)> Levels(Agent agent)
    {
        foreach (var need in NeedValues.Ids) yield return (need, agent.Needs[need]);
        var side = Needs.MotiveLevelsOf(agent);
        yield return ("fun", side.Fun);
        yield return ("hygiene", side.Hygiene);
        yield return ("comfort", side.Comfort);
    }

    Track TrackOf(Agent agent, double now)
    {
        if (!_tracks.TryGetValue(agent.Id, out var t)) _tracks[agent.Id] = t = new Track { X = agent.X, Z = agent.Z, Story = agent.Story ?? 0, SinceAct = now, SinceIdle = now, HeadAt = now };
        return t;
    }

    /// <summary>
    /// Minutes below five, and at nothing, for everybody, sorted by whose doing it could be: "free" (a resident who chooses for themselves,
    /// four hours and more after anybody last steered them), "after" (the same within those four hours), "low" and "off" (what the player
    /// has them choose for themselves), "played". Kept over a reload: it is the same hunger.
    /// </summary>
    public sealed class Hungry
    {
        public double Low, Empty, Longest;
        public string Where = "";
    }

    public Dictionary<string, Hungry> Unfed { get; } = new() { ["free"] = new(), ["after"] = new(), ["low"] = new(), ["off"] = new(), ["played"] = new() };
    readonly Dictionary<string, (double? Free, double Empty)> _fed = new();
    readonly Dictionary<string, string> _sort = new();

    void Hunger(Agent agent, double now, double minutes)
    {
        var (free, empty) = _fed.GetValueOrDefault(agent.Id);
        var own = agent.Role != "player" && Autonomy.Full(agent);
        free = own ? free ?? now : null;
        // (Everybody is their own at the start of a run.)
        if (own && !_fed.ContainsKey(agent.Id)) free = now - 241;
        var sort = agent.Role == "player" ? "played" : !own ? Autonomy.LevelOf(agent) : now - free > 240 ? "free" : "after";
        var row = Unfed[sort];
        // (A stretch is counted from when it became theirs: what came of being steered is the player's.)
        if (_sort.TryGetValue(agent.Id, out var was) && was != sort && !(was == "after" && sort == "free")) empty = 0;
        _sort[agent.Id] = sort;
        empty = agent.Needs.Hunger <= 0.01 ? empty + minutes : 0;
        _fed[agent.Id] = (free, empty);
        if (agent.Needs.Hunger < 5) row.Low += minutes;
        if (empty <= 0) return;
        row.Empty += minutes;
        if (empty > row.Longest) (row.Longest, row.Where) = (empty, $"{agent.Id} day {World.Clock.Day:0} {Time.FormatClock(World.Clock.Minute)} {Describe(agent.Action)} at {agent.X:0.0},{agent.Z:0.0}");
        if (sort == "free" && empty > 10) Fault("empty", agent.Id, $"nothing in them for {empty:0} min, {Describe(agent.Action)} at {agent.X:0.0},{agent.Z:0.0}");
    }

    /// <summary>Every step: nobody walks for an hour and a half and is still within a metre of where they were, nor stands in a wall.</summary>
    void Follow(Agent agent, double now, double minutes)
    {
        var t = TrackOf(agent, now);
        if (Math.Abs(agent.X - t.X) + Math.Abs(agent.Z - t.Z) > 1 || (agent.Story ?? 0) != t.Story) (t.X, t.Z, t.Story, t.Walked, t.Walled) = (agent.X, agent.Z, agent.Story ?? 0, 0, 0);
        if (!ReferenceEquals(agent.Action, t.Act)) (t.Act, t.SinceAct) = (agent.Action, now);
        if (agent.Action != null) t.SinceIdle = now;
        // (Having talked, or used something, they have got somewhere, without going far.)
        if (agent.Action?.Type is "go" or "ride") t.Walked += minutes;
        else if (agent.Action != null) t.Walked = 0;
        if (agent.Action?.Type != "use" && Grid.BodyBlocked(agent.X, agent.Z, 0.05, agent.Story ?? 0)) t.Walled += minutes;
        Hunger(agent, now, minutes);
        if (t.Walked > 90) Fault("stuck", agent.Id, $"{Describe(agent.Action)}, {t.Walked:0} min of walking at {agent.X:0.00},{agent.Z:0.00} s{agent.Story}");
        if (t.Walled > 120) Fault("walled", agent.Id, $"{Describe(agent.Action)} inside something for {t.Walled:0} min at {agent.X:0.00},{agent.Z:0.00} s{agent.Story}");
    }

    /// <summary>Nobody does one thing for a day, nor nothing for half of one, nor waits as long for what is next on their list.</summary>
    void Stuck(World world, Agent agent, double now)
    {
        var t = TrackOf(agent, now);
        // (Something they were set to since the last step has only just begun.)
        if (!ReferenceEquals(agent.Action, t.Act)) (t.Act, t.SinceAct) = (agent.Action, now);
        var act = Describe(agent.Action);
        var head = agent.Queue is { Count: > 0 } queue ? $"{queue[0].ObjectId}{queue[0].Verb}{queue[0].Label}" : "";
        if (head != t.Head) (t.Head, t.HeadAt) = (head, now);
        if (act != "" && now - t.SinceAct > 20 * 60) Fault("long", agent.Id, $"{act} for {(now - t.SinceAct) / 60:0} h");
        if (act == "" && agent.Role == "resident" && Autonomy.LevelOf(agent) == "full" && now - t.SinceIdle > 6 * 60 && Channels.LiveTalk(agent) == null) Fault("idle", agent.Id, $"did nothing for {(now - t.SinceIdle) / 60:0} h at {agent.X:0.0},{agent.Z:0.0} s{agent.Story}");
        if (head != "" && now - t.SinceIdle > 6 * 60 && now - t.HeadAt > 6 * 60) Fault("queue", agent.Id, $"free, with {head} next for {(now - t.HeadAt) / 60:0} h; it is held by {ObjectActions.UsedBy(world, agent.Queue![0].ObjectId, agent.Id)?.Id ?? "nobody"}");
    }

    static string Describe(SimAction? action) => action == null ? "" : $"{action.Type}:{action.ObjectId ?? action.Next?.ObjectId ?? action.Next?.Type}:{action.Verb ?? action.Next?.Verb}:{action.PartnerId ?? action.Next?.PartnerId}{action.WorkplaceId}{action.EventId}";

    /// <summary>The purses: whole marks, nothing below nought, the envelopes and everybody's own figure agreeing with them.</summary>
    void Totals()
    {
        foreach (var home in World.Economy.Households)
        {
            if (!double.IsFinite(home.Marks) || home.Marks < 0 || home.Marks != Math.Floor(home.Marks)) Fault("marks", home.Id, $"{home.Marks}");
            if (EconomyMoney.EnvelopeSum(home.Envelopes) != home.Marks) Fault("envelopes", home.Id, $"hold {EconomyMoney.EnvelopeSum(home.Envelopes)} of {home.Marks}");
            if (!double.IsFinite(home.Arrears) || home.Arrears < 0) Fault("arrears", home.Id, $"{home.Arrears}");
            foreach (var agent in World.Agents.Where((a) => a.HouseholdId == home.Id))
                if (agent.Money != home.Marks) Fault("money", agent.Id, $"shows {agent.Money}, the purse has {home.Marks}");
        }
    }

    // ---- Saving ----------------------------------------------------------------------------------------

    static string Text(World world) => SaveFormat.SaveWorld(world, SAVED_AT);

    /// <summary>
    /// Save and load: the copy must save to the same text, and played on for a while with the same choices it must stay the
    /// same as the world it was taken from. With <paramref name="adopt"/> the run goes on in the copy, as after F9.
    /// </summary>
    public void Reload(int choices, double hours = 6, bool adopt = false)
    {
        var text = Text(World);
        World copy;
        try { copy = SaveFormat.LoadWorld(text); }
        catch (Exception error)
        {
            Fault("load", "", $"{error.GetType().Name}: {error.Message}");
            return;
        }
        // (An edited house's own pieces are put back where they were moved to as the shell is published, which play does on loading.)
        BuildLife.PublishHousehold(copy);
        if (Difference(text, Text(copy)) is { } changed) Fault("reload", Where(changed), changed + Named(World, changed));
        var on = World;
        var built = _built;
        RunHours(on, new Random(choices), hours, look: false);
        _built = built;
        RunHours(copy, new Random(choices), hours, look: false);
        if (Difference(Text(on), Text(copy)) is { } parted) Fault("goes on", Where(parted), parted);
        if (adopt)
        {
            // (What the net did in the hours played on is the copy's.)
            World = copy;
            _netted = 0;
            Net();
            _tracks.Clear();
        }
    }

    /// <summary>
    /// Where two saves part, whatever order their keys are in: a load puts some of a look's keys in the order the TypeScript
    /// wrote them, and an order that mattered would show as another value soon after.
    /// </summary>
    internal static string? Difference(string a, string b) => a == b ? null : SaveTests.FirstDifference(Sorted(a), Sorted(b));

    static string Sorted(string json)
    {
        static JsonNode? Sort(JsonNode? node) => node switch
        {
            // (An empty list and none at all are the same to the sim, and a load drops some.)
            JsonObject o => new JsonObject(o.Where((p) => p.Value is not JsonArray { Count: 0 }).OrderBy((p) => p.Key, StringComparer.Ordinal).Select((p) => KeyValuePair.Create(p.Key, Sort(p.Value)))),
            // (Publishing the house puts its own pieces last, so pieces are held side by side by their names.)
            JsonArray list when list.Count > 0 && list[0] is JsonObject first && first.ContainsKey("useX") => new JsonArray(list.OrderBy((o) => (string?)o!["id"], StringComparer.Ordinal).Select(Sort).ToArray()),
            JsonArray list => new JsonArray(list.Select(Sort).ToArray()),
            null => null,
            _ => node.DeepClone(),
        };
        return Sort(JsonNode.Parse(json))!.ToJsonString();
    }

    /// <summary>Which piece a difference is about.</summary>
    static string Named(World world, string difference) =>
        System.Text.RegularExpressions.Regex.Match(difference, @"objects\[(\d+)\]") is { Success: true } at && int.Parse(at.Groups[1].Value) < world.Objects.Count ? $" ({world.Objects.Select((o) => o.Id).OrderBy((id) => id, StringComparer.Ordinal).ElementAt(int.Parse(at.Groups[1].Value))})" : "";

    /// <summary>A difference's path without its numbers, so one cause is told once.</summary>
    static string Where(string difference) => System.Text.RegularExpressions.Regex.Replace(difference.Split(':')[0], @"\d+", "");
}
