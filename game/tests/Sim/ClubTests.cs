using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>The Bellows: reached on foot, paid for at the door, one to a machine, shut at closing time, saved, and there for an older save too.</summary>
[Collection("Walk field")]
public class ClubTests
{
    static void Done()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static World Lane(double seed = 7, double day = 2, double minute = 600)
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        BuildLife.PublishHousehold(world);
        (world.Clock.Day, world.Clock.Minute) = (day, minute);
        return world;
    }

    static string TownOf(string save) => JsonNode.Parse(save)!["world"]!["town"]!.ToJsonString();

    static void Put(Agent agent, double x, double z) => (agent.X, agent.Z, agent.Story, agent.Action, agent.Channels, agent.Queue) = (x, z, null, null, null, new List<QueuedUse>());

    static void Fresh(Agent agent)
    {
        (agent.Needs.Hunger, agent.Needs.Energy, agent.Needs.Social, agent.Needs.Purpose) = (90, 90, 80, 80);
        agent.Motives = new Motives { Fun = 80, Hygiene = 90, Comfort = 90 };
    }

    static bool Until(World world, Func<bool> done, int steps = 6000)
    {
        for (var i = 0; i < steps && !done(); i++) SimLoop.Simulate(world, Time.SUBSTEP);
        return done();
    }

    [Fact]
    public void EveryPieceIsReachedFromTheLaneAndBack()
    {
        try
        {
            var world = Lane();
            var shut = new List<string>();
            foreach (var piece in ClubPlan.PIECES)
            {
                if (Grid.BodyBlocked(piece.UseX, piece.UseZ)) shut.Add(piece.Id + " (blocked)");
                var path = Grid.FindPath(38, 1.5, piece.UseX, piece.UseZ);
                if (path is not { Count: > 0 } || Math.Abs(path[^1].X - piece.UseX) + Math.Abs(path[^1].Z - piece.UseZ) > 0.6) shut.Add(piece.Id);
                else if (Grid.FindPath(piece.UseX, piece.UseZ, 38, 1.5) == null) shut.Add(piece.Id + " (out)");
            }
            Assert.Empty(shut);
            // The walls hold, but for the doors.
            Assert.True(Grid.BodyBlocked(42.5, ClubPlan.MinZ, 0.05));
            Assert.True(Grid.BodyBlocked(48, ClubPlan.LoungeZ, 0.05));
            Assert.False(Grid.BodyBlocked(ClubPlan.DoorX, ClubPlan.MinZ, 0.05));
            // Nobody's use point is on another's.
            foreach (var a in ClubPlan.PIECES)
                foreach (var b in ClubPlan.PIECES)
                    if (string.CompareOrdinal(a.Id, b.Id) < 0) Assert.True(Math.Abs(a.UseX - b.UseX) + Math.Abs(a.UseZ - b.UseZ) > 0.6, a.Id + " " + b.Id);
        }
        finally { Done(); }
    }

    [Fact]
    public void AFreshCastHasTheClubBeforeItsFirstSave()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Casts.CreateLane(7);
            BuildLife.PublishHousehold(world);
            Assert.True(Club.On(world));
            Assert.True(ClubPlan.Stands);
            var pieces = ClubPlan.PIECES.Select(piece => piece.Id).Order().ToArray();
            Assert.Equal(pieces, world.Objects.Where(Club.Is).Select(obj => obj.Id).Order());
            var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            Assert.Equal(pieces, loaded.Objects.Where(Club.Is).Select(obj => obj.Id).Order());
        }
        finally { Done(); }
    }

    [Fact]
    public void TheParityWorldHasNone()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateWorld(7);
            BuildLife.PublishHousehold(world);
            Assert.DoesNotContain(world.Objects, Club.Is);
            Assert.False(Grid.BodyBlocked(42.5, ClubPlan.MinZ, 0.05));
            Assert.DoesNotContain("bellows", SaveFormat.SaveWorld(world));
        }
        finally { Done(); }
    }

    [Fact]
    public void EveryPieceCanBeUsedAndTrainingTiresAndTeaches()
    {
        try
        {
            foreach (var piece in ClubPlan.PIECES)
            {
                var world = Lane();
                var mira = world.Agents.First((a) => a.Id == "mira");
                Put(mira, 45.6, 5.5);
                Fresh(mira);
                var obj = world.Objects.Single((o) => o.Id == piece.Id);
                var offer = ObjectActions.OffersFor(obj)[0];
                var set = Workouts.ALL.FirstOrDefault((row) => row.OfferId == offer.Id);
                var (energy, fitness) = (mira.Needs.Energy, Skills.Points(mira, "fitness"));
                Assert.True(Actions.QueueUse(world, mira, piece.Id, offer.Id).Ok, piece.Id);
                Assert.True(Until(world, () => mira.Action?.Type == "use" && mira.Action.ObjectId == piece.Id), piece.Id);
                // (Paying at the desk is not a visit yet: that begins with the first thing used.)
                Assert.Equal(piece.Kind != "clubdesk", Club.VisitOf(world, mira) != null);
                Assert.True(Until(world, () => mira.Action?.ObjectId != piece.Id), piece.Id);
                if (set == null) continue;
                Assert.True(Skills.Points(mira, "fitness") > fitness, piece.Id);
                Assert.True(mira.Needs.Energy < energy - set.Tires, piece.Id);
                Assert.Equal(1, Club.VisitOf(world, mira)!.Done);
            }
        }
        finally { Done(); }
    }

    static void Take(World world, Agent agent, string id, string offer)
    {
        var said = Actions.QueueUse(world, agent, id, offer);
        Assert.True(said.Ok, $"{id} {offer}: {said.Reason}");
        Assert.True(Until(world, () => agent.Action?.Type == "use" && agent.Action.ObjectId == id), $"{id} {offer}");
        Assert.True(Until(world, () => agent.Action?.ObjectId != id), $"{id} {offer}");
    }

    [Fact]
    public void EveryOfferOfEveryPieceDoesSomething()
    {
        try
        {
            var idle = new List<string>();
            foreach (var piece in ClubPlan.PIECES)
                foreach (var offer in ObjectActions.OffersFor(ClubPlan.ObjectOf(piece)))
                {
                    var world = Lane();
                    var mira = world.Agents.First((a) => a.Id == "mira");
                    Put(mira, 45.6, 5.5);
                    Fresh(mira);
                    if (offer.Id == "club-back") Take(world, mira, "club-lockers", "club-change");
                    (mira.Needs.Hunger, mira.Needs.Energy, mira.Motives) = (60, 60, new Motives { Fun = 50, Hygiene = 50, Comfort = 50 });
                    double Marks() => world.Economy.Households.Single((h) => h.Id == mira.HouseholdId).Marks;
                    var (marks, fitness, worn, paidBefore) = (Marks(), Skills.Points(mira, "fitness"), mira.Wearing.Occasion, Club.VisitOf(world, mira) != null);
                    Take(world, mira, piece.Id, offer.Id);
                    var trains = offer.Clip == "exercise";
                    // (Needs only run down by themselves: one that stands higher was met here.)
                    var side = mira.Motives!;
                    var met = mira.Needs.Hunger > 60 || mira.Needs.Energy > 60 || side.Fun > 50 || side.Hygiene > 50 || side.Comfort > 50;
                    var done = piece.Kind switch
                    {
                        "clubdesk" => Marks() < marks,
                        "clublocker" => mira.Wearing.Occasion != worn,
                        "clubboard" => true,
                        _ => trains ? Skills.Points(mira, "fitness") > fitness && mira.Needs.Energy < 60 && Club.VisitOf(world, mira)!.Done == 1 : met,
                    };
                    if (!done) idle.Add($"{piece.Id} {offer.Id}");
                }
            Assert.True(idle.Count == 0, string.Join(", ", idle));
        }
        finally { Done(); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoeverChangedThereGoesBackIntoExactlyWhatTheyCameIn(bool atTheLocker)
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            Fresh(mira);
            // (The player's own choice, the last of the list and not the one she has on.)
            var pick = mira.Look.Outfits["everyday"].Last((o) => o.Id != mira.Wearing.Outfit || mira.Look.Outfits["everyday"].Count == 1).Id;
            Dress.ChangeInto(world, mira, "everyday", "player", pick);
            var (locked, came) = (mira.DressLock, mira.Wearing);
            Assert.Equal(pick, came.Outfit);
            Put(mira, 45.6, 5.5);
            Take(world, mira, "club-lockers", "club-change");
            Assert.Equal("active", mira.Wearing.Occasion);
            Assert.False(Actions.QueueUse(world, mira, "club-lockers", "club-change").Ok);
            foreach (var (id, offer) in new[] { ("club-bike", "cycle"), ("club-treadmill-1", "tread-walk"), ("club-shower-1", "wash-up") })
            {
                Take(world, mira, id, offer);
                Assert.Equal("active", mira.Wearing.Occasion);
            }
            if (atTheLocker) Take(world, mira, "club-lockers", "club-back");
            else
            {
                // Called away as they are, and the town is saved on the way.
                BuildLife.ResetPublished();
                world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
                BuildLife.PublishHousehold(world);
                mira = world.Agents.First((a) => a.Id == "mira");
                Assert.True(Actions.QueueWalk(world, mira, 45.4, 1.5).Ok);
                Assert.Equal("active", mira.Wearing.Occasion);
                Assert.True(Until(world, () => !ClubPlan.Within(mira.X, mira.Z, 0.4)));
                // (In the street, a minute from the door and nowhere near home.)
                var out_ = world.Clock.Minute;
                Assert.True(Until(world, () => mira.Wearing.Occasion != "active", 400));
                Assert.InRange(world.Clock.Minute - out_, 0, 2.5);
                Assert.False(Commute.AtHome(mira));
            }
            Assert.Equal((came.Occasion, came.Outfit), (mira.Wearing.Occasion, mira.Wearing.Outfit));
            Assert.Equal(locked, mira.DressLock);
            Assert.Empty(world.Town!.Club!.Kit);
        }
        finally { Done(); }
    }

    [Fact]
    public void WhenManyComeAtOnceEverybodyTrainsOrIsNotCharged()
    {
        try
        {
            var world = Lane(day: 1, minute: 17 * 60);
            var people = world.Agents.Where((a) => a.Role != "player" && LifeStages.StageOf(a) != "child").ToList();
            var (trained, changes) = (new HashSet<string>(), new Dictionary<string, int>());
            foreach (var (agent, i) in people.Select((a, i) => (a, i)))
            {
                Put(agent, 45.2 + i % 3 * 0.6, 4.4 + i / 3 * 0.7);
                Fresh(agent);
                Club.Arrived(world, agent);
                Club.VisitOf(world, agent)!.Goal = 2;
            }
            var paid = people.Where((a) => Club.VisitOf(world, a)!.Paid).Select((a) => a.Id).ToHashSet();
            var at = new Dictionary<string, string?>();
            for (var step = 0; step < 12000 && world.Town!.Club!.In.Count > 0; step++)
            {
                SimLoop.Simulate(world, Time.SUBSTEP);
                foreach (var agent in people)
                {
                    if (Club.VisitOf(world, agent) is { Done: > 0 }) trained.Add(agent.Id);
                    var label = agent.Action?.Type == "use" ? agent.Action.Label : null;
                    if (label == Club.CHANGE && at.GetValueOrDefault(agent.Id) != label) changes[agent.Id] = changes.GetValueOrDefault(agent.Id) + 1;
                    at[agent.Id] = label;
                }
            }
            Assert.True(trained.Count >= people.Count - 1, $"{trained.Count} of {people.Count} trained");
            foreach (var agent in people.Where((a) => paid.Contains(a.Id) && !trained.Contains(a.Id)))
                Assert.False(world.Town!.Club!.Paid.ContainsKey(agent.Id), agent.Id + " paid for nothing");
            Assert.All(changes, (row) => Assert.Equal(1, row.Value));
        }
        finally { Done(); }
    }

    [Fact]
    public void TheOfferSaysWhatIsNotForThemAndWhy()
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            Put(mira, 45.6, 5.5);
            Fresh(mira);
            string? Why(string id, string label) => Club.WhyNot(world, mira, world.Objects.Single((o) => o.Id == id), label);
            void Marks(double marks) => world.Economy = world.Economy with { Households = world.Economy.Households.Select((h) =>
                h.Id == mira.HouseholdId ? h with { Marks = marks, Envelopes = Hearth.Core.Economy.Money.Allocate(marks, h.BudgetShares) } : h).ToList() };
            Marks(5);
            Assert.Contains("10 marks", Why("club-desk", Club.JOIN));
            Assert.Contains("10 marks", Actions.QueueUse(world, mira, "club-desk", "club-join").Reason);
            Assert.Null(Why("club-desk", Club.PAY));
            Marks(3);
            Assert.Contains("costs", Why("club-bar", Club.DRINK));
            Assert.Null(Why("club-bar", Club.WATER));
            Marks(200);
            Assert.Null(Why("club-desk", Club.JOIN));
            // What it costs is on the card, and only where there is something to pay.
            string Card(string id, string label) => Club.Priced(world, mira, world.Objects.Single((o) => o.Id == id), label);
            Assert.Equal("Join the Bellows · 10 marks", Card("club-desk", Club.JOIN));
            Assert.Equal("Pay for the day · 3 marks", Card("club-desk", Club.PAY));
            Assert.Equal("Have a drink · 1 mark", Card("club-bar", Club.DRINK));
            Assert.Equal("Have a snack · 2 marks", Card("club-bar", Club.SNACK));
            Assert.Equal(Club.WATER, Card("club-bar", Club.WATER));
            world.Town!.Club!.Paid[mira.Id] = Works.Today(world);
            Assert.Equal(Club.PAY, Card("club-desk", Club.PAY));
            world.Town.Club.Paid.Clear();
            mira.Life!.Expecting = Life.Now(world);
            foreach (var row in Workouts.ALL)
            {
                var piece = ClubPlan.PIECES.First((p) => p.Fixture == row.Fixture);
                Assert.Equal(row.OfferId is "tread-walk" or "cycle" or "yoga" or "stretch", Why(piece.Id, row.Label) == null);
            }
            mira.Life.Expecting = null;
            mira.Life.Stage = "child";
            mira.AgeYears = 12;
            Assert.Null(Why("club-bike", "Ride the exercise bike"));
            mira.AgeYears = 11;
            Assert.Contains("twelve", Why("club-bike", "Ride the exercise bike"));
            Assert.Contains("twelve", Why("club-chair-1", Club.CHESS));
        }
        finally { Done(); }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("club-sofa-1", "sit")]
    [InlineData("club-chair-1", "club-chess")]
    [InlineData("club-floor-1", "club-dance")]
    [InlineData("club-cooler", "club-water")]
    [InlineData("club-shower-1", "wash-up")]
    public void TheDayIsGivenBackOnlyToWhoeverUsedNothing(string? piece, string? offer)
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            double Marks() => world.Economy.Households.Single((h) => h.Id == mira.HouseholdId).Marks;
            Put(mira, 45.6, 5.5);
            Fresh(mira);
            var had = Marks();
            Club.Arrived(world, mira);
            // (Whoever acts for themselves comes in meaning to train.)
            Club.VisitOf(world, mira)!.Goal = 2;
            Assert.Equal(had - Club.DAY_MARKS, Marks());
            if (piece != null)
            {
                // Broken off half way: used all the same.
                var id = piece == "club-sofa-1" ? ObjectActions.OffersFor(world.Objects.Single((o) => o.Id == piece)).First((o) => o.Verb == "sit").Id : offer!;
                Assert.True(Actions.QueueUse(world, mira, piece, id).Ok);
                Assert.True(Until(world, () => mira.Action?.Type == "use" && mira.Action.ObjectId == piece));
            }
            Actions.CancelAction(world, mira);
            Put(mira, 45.4, 1.5);
            Assert.True(Until(world, () => Club.VisitOf(world, mira) == null, 400));
            Assert.Equal(piece == null ? had : had - Club.DAY_MARKS, Marks());
            Assert.Equal(piece != null, world.Town!.Club!.Paid.ContainsKey(mira.Id));
        }
        finally { Done(); }
    }

    [Fact]
    public void WithABabyOnTheWayNobodyRunsOrLiftsAtHomeEither()
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            foreach (var agent in world.Agents)
                foreach (var kind in new[] { "treadmill", "press" })
                    world.Objects.Add(new SimObject { Id = $"{kind}:{agent.Id}", Kind = kind, Fixture = kind, ChunkId = agent.HomeChunkId, Label = kind, X = agent.X, Z = agent.Z, UseX = agent.X, UseZ = agent.Z });
            SimObject Of(Agent agent, string kind) => world.Objects.Single((o) => o.Id == $"{kind}:{agent.Id}");
            HashSet<string?> Chosen()
            {
                var found = new HashSet<string?>();
                foreach (var agent in world.Agents)
                {
                    Fresh(agent);
                    agent.Motives!.Fun = 5;
                    Crafts.Offer(world, agent, (_, intent) => { if (intent.ObjectId == Of(agent, "treadmill").Id || intent.ObjectId == Of(agent, "press").Id) found.Add(intent.OfferId); });
                }
                return found;
            }
            Assert.Equal(new HashSet<string?> { "tread-run", "press" }, Chosen());
            foreach (var agent in world.Agents.Where((a) => a.Life != null)) agent.Life!.Expecting = Life.Now(world);
            Assert.Equal(new HashSet<string?> { "tread-walk" }, Chosen());
            // The order: greyed with its reason, and not taken; the same words as in the club.
            foreach (var (kind, offer, label) in new[] { ("treadmill", "tread-run", "Run on the treadmill"), ("press", "press", "Lift weights") })
            {
                var sorry = Club.WhyNot(world, mira, Of(mira, kind), label);
                Assert.Contains("baby", sorry);
                Assert.Equal(sorry, Club.WhyNot(world, mira, world.Objects.First((o) => Club.Is(o) && ObjectActions.FixtureOf(o) == kind), label));
                var said = Actions.QueueUse(world, mira, Of(mira, kind).Id, offer);
                Assert.Equal((false, sorry), (said.Ok, said.Reason));
            }
            Assert.Null(Club.WhyNot(world, mira, Of(mira, "treadmill"), "Walk on the treadmill"));
            // Learnt on the way there: not begun either.
            mira.Life!.Expecting = null;
            Fresh(mira);
            Put(mira, 9.9, 1.5);
            var run = Of(mira, "treadmill");
            (run.UseX, run.UseZ) = (9.4, 4.6);
            var order = Actions.QueueUse(world, mira, run.Id, "tread-run");
            Assert.True(order.Ok, order.Reason);
            Assert.Equal(run.Id, mira.Action?.Next?.ObjectId);
            // (Set anew each step: the town strikes out what is in nobody's family book.)
            Assert.True(Until(world, () => { mira.Life.Expecting = 1; return mira.Action?.Next?.ObjectId != run.Id; }, 2000));
            Assert.False(mira.Action is { Type: "use" } at && at.ObjectId == run.Id, "begun all the same");
        }
        finally { Done(); }
    }

    [Theory]
    [InlineData("food")]
    [InlineData("dish")]
    public void NobodyTakesAPlateToTheShowerOrTheWeights(string kind)
    {
        try
        {
            foreach (var (piece, offer) in new[] { ("club-shower-1", "wash-up"), ("club-press", "press") })
            {
                var world = Lane();
                var mira = world.Agents.First((a) => a.Id == "mira");
                Put(mira, 45.6, 5.5);
                Fresh(mira);
                mira.Carried = new Carried { Kind = kind, From = kind == "food" ? "fridge" : null, Dirty = kind == "dish" ? true : null };
                Assert.True(Actions.QueueUse(world, mira, piece, offer).Ok);
                Assert.True(Until(world, () => mira.Action?.Type == "use" && mira.Action.ObjectId == piece));
                Assert.Null(mira.Carried);
            }
        }
        finally { Done(); }
    }

    [Fact]
    public void TheYoungestSitEatAndPlayOnTheClubEveningAndNothingElse()
    {
        try
        {
            var day = Enumerable.Range(0, 7).First((d) => Calendar.WeekdayIndex(d) == 3);
            var world = Lane(day: day, minute: 18 * 60 + 40);
            var mira = world.Agents.First((a) => a.Id == "mira");
            Put(mira, 45.6, 5.5);
            Fresh(mira);
            (mira.Life!.Stage, mira.AgeYears) = ("child", 8);
            string? Why(ClubPlan.Piece p) { var obj = world.Objects.Single((o) => o.Id == p.Id); return Club.WhyNot(world, mira, obj, ObjectActions.OffersFor(obj)[0].Label); }
            foreach (var piece in ClubPlan.PIECES)
                Assert.Equal(piece.Kind is "sofa" or "clubchair" or "clubbar" or "clubstool" or "clubfloor" or "clubboard", Why(piece) == null);
            var marks = world.Economy.Households.Single((h) => h.Id == mira.HouseholdId).Marks;
            Take(world, mira, "club-chair-1", "club-chess");
            Assert.Equal(marks, world.Economy.Households.Single((h) => h.Id == mira.HouseholdId).Marks);
            // By themselves: something in the lounge, and never a piece that turns them away.
            var ids = new HashSet<string>();
            Club.VisitOf(world, mira)!.Lounged = false;
            mira.Traits.Sociability = 1;
            Club.Offer(world, mira, (_, intent) => { if (intent.ObjectId != null) ids.Add(intent.ObjectId); });
            Assert.Contains("club-chair-1", ids);
            Assert.All(ids, (id) => Assert.Null(Why(ClubPlan.PIECES.Single((p) => p.Id == id))));
            // Over: nothing there is offered them any more.
            world.Clock.Minute = 21 * 60 + 1;
            ids.Clear();
            Club.Offer(world, mira, (_, intent) => ids.Add(intent.ObjectId ?? ""));
            Assert.Empty(ids);
            Assert.NotNull(Why(ClubPlan.PIECES.Single((p) => p.Id == "club-chair-1")));
        }
        finally { Done(); }
    }

    [Fact]
    public void TheTableInTheLoungeIsCalledWhatStandsOnIt()
    {
        var table = ClubPlan.STILL.Single((p) => p.Id == "club-game");
        Assert.Contains("chess", table.Model);
        Assert.Equal("Chess table", table.Label);
        foreach (var chair in ClubPlan.PIECES.Where((p) => p.Kind == "clubchair"))
        {
            Assert.Equal(table.Label, chair.Label);
            Assert.Equal("Play chess", Assert.Single(ObjectActions.OffersFor(ClubPlan.ObjectOf(chair))).Label);
        }
    }

    [Fact]
    public void ADayIsPaidOnceAndAWeekCoversTheDays()
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            double Marks() => world.Economy.Households.Single((h) => h.Id == mira.HouseholdId).Marks;
            void Use(string id, string offer)
            {
                Assert.True(Actions.QueueUse(world, mira, id, offer).Ok);
                Assert.True(Until(world, () => mira.Action?.Type == "use" && mira.Action.ObjectId == id));
                Assert.True(Until(world, () => mira.Action?.ObjectId != id));
            }
            Put(mira, 45.6, 5.5);
            Fresh(mira);
            var had = Marks();
            Use("club-lockers", "club-change");
            Assert.Equal(had - Club.DAY_MARKS, Marks());
            Assert.Equal("active", mira.Wearing.Occasion);
            Use("club-bar", "club-water");
            Assert.Equal(had - Club.DAY_MARKS, Marks());
            Use("club-desk", "club-join");
            Assert.Equal(had - Club.DAY_MARKS - Club.WEEK_MARKS, Marks());
            Assert.True(Club.Member(world, mira));
            world.Clock.Day += Club.MEMBER_DAYS - 1;
            Assert.True(Club.Member(world, mira));
            world.Clock.Day += 1;
            Assert.False(Club.Member(world, mira));
        }
        finally { Done(); }
    }

    [Fact]
    public void AShutDoorSaysSoAndClosingTimeSeesEverybodyOut()
    {
        try
        {
            var world = Lane(minute: 21 * 60 + 20);
            var mira = world.Agents.First((a) => a.Id == "mira");
            var other = world.Agents.First((a) => a.Role != "player");
            Put(mira, 45.6, 5.5);
            Put(other, 45.6, 11);
            Fresh(mira);
            Fresh(other);
            Assert.True(Actions.QueueUse(world, mira, "club-sofa-1", ObjectActions.OffersFor(world.Objects.Single((o) => o.Id == "club-sofa-1"))[0].Id).Ok);
            Assert.True(Actions.QueueUse(world, other, "club-bike", "cycle").Ok);
            Assert.True(Until(world, () => world.Clock.Minute >= 21 * 60 + 50));
            Assert.DoesNotContain(world.Agents, (a) => ClubPlan.Within(a.X, a.Z));
            Assert.Empty(world.Town!.Club!.In);
            Assert.DoesNotContain(world.Objects, (o) => Club.Is(o) && !string.IsNullOrEmpty(o.OccupantId));
            var sorry = Actions.QueueUse(world, mira, "club-bike", "cycle");
            Assert.False(sorry.Ok);
        }
        finally { Done(); }
    }

    [Fact]
    public void AtFullSpeedAPersonLivingTheirOwnDayIsOutInMinutes()
    {
        try
        {
            var world = Lane(minute: 21 * 60 + 25);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var mira = world.Agents.First((a) => a.Id == "mira");
            Assert.True(Autonomy.Set(world, mira, "full"));
            Put(mira, 46.9, 17.85);
            Fresh(mira);
            mira.Life!.SelfDirected = true;
            Assert.True(Until(world, () => world.Clock.Minute >= 21 * 60 + 55));
            Assert.False(ClubPlan.Within(mira.X, mira.Z));
        }
        finally { Done(); }
    }

    [Fact]
    public void ASaveMidVisitGoesOnAsItWasAndAnOlderSaveGetsTheBuilding()
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            Put(mira, 45.6, 5.5);
            Fresh(mira);
            Assert.True(Actions.QueueUse(world, mira, "club-bike", "cycle").Ok);
            Assert.True(Until(world, () => mira.Action?.ObjectId == "club-bike" && mira.Action.Type == "use"));
            var text = SaveFormat.SaveWorld(world);
            BuildLife.ResetPublished();
            var loaded = SaveFormat.LoadWorld(text);
            BuildLife.PublishHousehold(loaded);
            Assert.Equal(TownOf(text), TownOf(SaveFormat.SaveWorld(loaded)));
            Assert.Equal("club-bike", loaded.Agents.First((a) => a.Id == "mira").Action?.ObjectId);

            // The same save from before there was one: somebody is standing on the grass where it goes.
            var save = JsonNode.Parse(text)!;
            var town = save["world"]!["town"]!.AsObject();
            Assert.True(town.Remove("club"));
            foreach (var item in town["events"]!.AsArray().Where((e) => (string?)e!["kind"] == "club").ToList()) town["events"]!.AsArray().Remove(item);
            var objects = save["world"]!["objects"]!.AsArray();
            foreach (var item in objects.Where((o) => (string?)o!["chunkId"] == Club.ID).ToList()) objects.Remove(item);
            BuildLife.ResetPublished();
            var old = SaveFormat.LoadWorld(save.ToJsonString());
            BuildLife.PublishHousehold(old);
            Assert.Equal(ClubPlan.PIECES.Count, old.Objects.Count(Club.Is));
            Assert.All(old.Agents, (a) => Assert.False(ClubPlan.Within(a.X, a.Z)));
            Assert.True(Until(old, () => old.Clock.Day > 2, 40000));
        }
        finally { Done(); }
    }

    [Fact]
    public void ASaveFromBeforeTheArmchairsGetsThemAndNobodyStandsInOne()
    {
        try
        {
            string[] later = ["club-armchair-1", "club-armchair-2", "club-stool-1", "club-stool-2", "club-board", "club-cooler"];
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            var other = world.Agents.First((a) => a.Role != "player");
            Put(other, 45.6, 5.5);
            Fresh(other);
            Assert.True(Actions.QueueUse(world, other, "club-bike", "cycle").Ok);
            Assert.True(Until(world, () => other.Action?.ObjectId == "club-bike" && other.Action.Type == "use"));
            var chair = ClubPlan.PIECES.Single((p) => p.Id == later[0]);
            Put(mira, chair.X, chair.Z);
            var save = JsonNode.Parse(SaveFormat.SaveWorld(world))!;
            var objects = save["world"]!["objects"]!.AsArray();
            foreach (var item in objects.Where((o) => later.Contains((string?)o!["id"])).ToList()) objects.Remove(item);
            BuildLife.ResetPublished();
            var loaded = SaveFormat.LoadWorld(save.ToJsonString());
            BuildLife.PublishHousehold(loaded);
            Assert.Equal(ClubPlan.PIECES.Count, loaded.Objects.Count(Club.Is));
            mira = loaded.Agents.First((a) => a.Id == "mira");
            Assert.False(Grid.BodyBlocked(mira.X, mira.Z));
            // (Whoever is at something goes on with it.)
            Assert.Equal("club-bike", loaded.Agents.First((a) => a.Id == other.Id).Action?.ObjectId);
            Fresh(mira);
            Assert.True(Actions.QueueUse(loaded, mira, later[0], "sit").Ok);
            Assert.True(Until(loaded, () => mira.Action?.Type == "use" && mira.Action.ObjectId == later[0]));
        }
        finally { Done(); }
    }

    [Fact]
    public void TheStreetTreeStandsClearOfItsFrontAndNobodyFromAnOlderSaveIsInIt()
    {
        try
        {
            var (was, now) = (Layout.TREES[Layout.MOVED_TREE], Layout.MOVED_TO);
            Occupy.SetWalkField(null);
            Assert.True(Grid.BodyBlocked(was.X, was.Z));
            Assert.False(Grid.BodyBlocked(now.X, now.Z));
            var world = Lane();
            Assert.False(Grid.BodyBlocked(was.X, was.Z));
            Assert.True(Grid.BodyBlocked(now.X, now.Z));
            var (ix, iz) = Grid.CellOf(now.X, now.Z);
            Assert.True(Grid.CellBlocked(ix, iz));
            // No trunk or crown before the building.
            foreach (var tree in new Hearth.Core.View.Flora.FloraPlan().StreetTrees.Where((t) => t.Z < ClubPlan.MinZ))
                Assert.False(tree.X + tree.Crown > ClubPlan.MinX + 0.5 && tree.X - tree.Crown < ClubPlan.MaxX - 0.5, $"a tree before the front at {tree.X:0.0}");
            // One who stood where it is now, and one on the way through.
            var mira = world.Agents.First((a) => a.Id == "mira");
            var other = world.Agents.First((a) => a.Role != "player");
            Put(mira, now.X, now.Z);
            Put(other, now.X - 3, now.Z);
            Fresh(other);
            Assert.True(Actions.QueueWalk(world, other, now.X + 3, now.Z).Ok);
            other.Channels!.Posture!.Waypoints = new List<Waypoint> { new(now.X + 3, now.Z) };
            BuildLife.ResetPublished();
            var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            BuildLife.PublishHousehold(loaded);
            foreach (var id in new[] { mira.Id, other.Id })
            {
                var agent = loaded.Agents.First((a) => a.Id == id);
                Assert.False(Grid.BodyBlocked(agent.X, agent.Z), id);
                Assert.True(Grid.FindPath(agent.X, agent.Z, ClubPlan.Inside.X, ClubPlan.Inside.Z) is { Count: > 0 }, id);
            }
        }
        finally { Done(); }
    }

    [Fact]
    public void WhoeverComesToTheClubEveningStandsClearOfTheChessPlayers()
    {
        try
        {
            var day = Enumerable.Range(0, 7).First((d) => Calendar.WeekdayIndex(d) == 3);
            var world = Lane(day: day, minute: 19 * 60);
            var evening = Club.EveningOn(world, day)!;
            evening.Id = "club-evening";
            foreach (var agent in world.Agents) Put(agent, 10, 1.5);
            var spots = new List<Spot>();
            foreach (var agent in world.Agents.Take(8))
            {
                var spot = Happenings.SpotFor(world, evening, agent);
                Assert.False(ClubPlan.ByTheGame(spot.X, spot.Z), $"{agent.Id} at {spot.X:0.0},{spot.Z:0.0}");
                Assert.False(Grid.BodyBlocked(spot.X, spot.Z, 0.32), agent.Id);
                Assert.All(spots, (s) => Assert.True(Math.Abs(s.X - spot.X) + Math.Abs(s.Z - spot.Z) > 0.5, agent.Id + " where somebody stands"));
                spots.Add(spot);
                Put(agent, spot.X, spot.Z);
            }
        }
        finally { Done(); }
    }

    [Fact]
    public void TheBoardTellsWhatIsOnAndKeepsOtherPeoplesEveningsToThemselves()
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            Put(mira, 45.6, 5.5);
            Fresh(mira);
            world.Town!.Events.Clear();
            Assert.Equal("Nothing new on the board", Club.Notices(world, mira));
            var evening = Enumerable.Range(3, 7).Select((day) => Club.EveningOn(world, day)).First((e) => e != null)!;
            evening.Id = "ev901";
            world.Town.Events.Add(evening);
            world.Town.Events.Add(new TownEvent { Id = "ev900", Kind = "gathering", Title = "Somebody's gathering", Day = 2, Start = 1100, End = 1200, Invited = new List<string>() });
            Actions.TakeNotices(world);
            Assert.True(Actions.QueueUse(world, mira, "club-board", "club-notices").Ok);
            Assert.True(Until(world, () => mira.Action?.ObjectId == "club-board" && mira.Action.Type == "use"));
            Assert.True(Until(world, () => mira.Action?.ObjectId != "club-board"));
            // (The lane plans things of its own meanwhile.)
            var told = Assert.Single(Actions.TakeNotices(world), (line) => line.StartsWith("On the board: ", StringComparison.Ordinal));
            Assert.Contains($"Club evening {Happenings.When(world, evening)}", told);
            Assert.DoesNotContain("Somebody's", told);
        }
        finally { Done(); }
    }

    [Fact]
    public void AFriendAskedAlongComesAndTrains()
    {
        try
        {
            var world = Lane();
            var mira = world.Agents.First((a) => a.Id == "mira");
            var friend = world.Agents.First((a) => a.Role != "player" && a.HouseholdId != mira.HouseholdId && LifeStages.StageOf(a) != "child");
            foreach (var agent in world.Agents) agent.Life!.OffDay = world.Clock.Day;
            Put(mira, 38, 1.5);
            Put(friend, 37, 1.5);
            Fresh(mira);
            Fresh(friend);
            SocialModel.Nudge(world, friend.Id, mira.Id, ("friendship", 60), ("trust", 40));
            Assert.Contains(SocialOffers.SocialMenuOf(world, mira, friend).Offers, (o) => o.Id == Club.ASK);
            var result = SocialOffers.PerformSocial(world, mira, friend, Club.ASK);
            Assert.False(result.Refused, result.Line);
            Assert.True(Until(world, () => Club.VisitOf(world, mira) != null && Club.VisitOf(world, friend) != null));
            Assert.Equal(mira.Id, Club.VisitOf(world, friend)!.By);
            Assert.True(Until(world, () => Club.VisitOf(world, friend) is not { Done: < 1 }, 12000));
        }
        finally { Done(); }
    }

    [Fact]
    public void FriendsWhoWantToTalkStillLeaveAtClosingTime()
    {
        try
        {
            foreach (var feeling in new[] { "", "sad" })
            {
                var world = Lane(minute: 21 * 60 + 29.5);
                var people = world.Agents.Where((a) => a.Role != "player" && LifeStages.StageOf(a) != "child").Take(6).ToList();
                for (var i = 0; i < people.Count; i++)
                {
                    // In twos, close by each other, fond of each other and short of company.
                    Put(people[i], 45.1, 6.2 + i / 2 * 3.2 + i % 2 * 0.6);
                    Fresh(people[i]);
                    people[i].Needs.Social = 5;
                    people[i].SocialCooldown = 0;
                    if (feeling != "" && i % 2 == 0) Life.AddMoodlet(world, people[i], "test-low", "Low", -30, feeling, 600);
                    SocialModel.Nudge(world, people[i].Id, people[i ^ 1].Id, ("friendship", 90), ("closeness", 60), ("trust", 70), ("familiarity", 90));
                    Hearth.Core.Sim.Relationships.ShiftAffinity(world, people[i].Id, people[i ^ 1].Id, 60);
                }
                Assert.True(Until(world, () => world.Clock.Minute >= 21 * 60 + 50));
                Assert.DoesNotContain(world.Agents, (a) => ClubPlan.Within(a.X, a.Z));
            }
        }
        finally { Done(); }
    }

    [Fact]
    public void AWeekHasVisitsAnEveningAndNeverTwoOnAPiece()
    {
        try
        {
            string Week(int seed, out int visits)
            {
                BuildLife.ResetPublished();
                var world = Worlds.CreateLane(seed);
                BuildLife.PublishHousehold(world);
                world.Clock.TimeScale = Time.PACE_SCALE[3];
                var seen = new HashSet<string>();
                var evening = false;
                while (world.Clock.Day < 7)
                {
                    SimLoop.Simulate(world, Time.SUBSTEP);
                    foreach (var id in world.Town!.Club!.In.Keys) seen.Add($"{id}:{world.Clock.Day}");
                    var uses = world.Agents.Select((a) => a.Action).Where((a) => a is { Type: "use", ObjectId: not null } && a.ObjectId.StartsWith("club-", StringComparison.Ordinal)).Select((a) => a!.ObjectId).ToList();
                    Assert.Equal(uses.Count, uses.Distinct().Count());
                    evening |= world.Town.Events.Any((e) => e.Kind == "club" && e.State == "on");
                }
                visits = seen.Count;
                Assert.True(evening);
                return SaveFormat.SaveWorld(world, "same");
            }
            var first = Week(31, out var visits);
            Assert.Equal(first, Week(31, out _));
            // (One lane's week says little: a quiet one is made up for by the next.)
            var weeks = new List<int> { visits };
            foreach (var seed in new[] { 32, 33, 34, 35, 36 })
            {
                Week(seed, out visits);
                weeks.Add(visits);
            }
            Assert.All(weeks, (week) => Assert.InRange(week, 2, 40));
            Assert.True(weeks.Average() >= 5, $"On average {weeks.Average():0.0} visits in the first week: {string.Join(", ", weeks)}");
        }
        finally { Done(); }
    }

    [Fact]
    public void WhoeverBeginsTrainingCarriesItThroughToTheShower()
    {
        try
        {
            var (begun, trained, washed) = (0, 0, 0);
            foreach (var seed in new[] { 31, 32, 33, 34, 35, 36 })
            {
                BuildLife.ResetPublished();
                var world = Worlds.CreateLane(seed);
                BuildLife.PublishHousehold(world);
                world.Clock.TimeScale = Time.PACE_SCALE[3];
                var open = new Dictionary<string, ClubVisit>();
                while (world.Clock.Day < 7)
                {
                    SimLoop.Simulate(world, Time.SUBSTEP);
                    var inside = world.Town!.Club!.In;
                    foreach (var (id, visit) in inside) if (visit.Goal > 0) open[id] = visit;
                    foreach (var id in open.Keys.Where((id) => !inside.ContainsKey(id)).ToList())
                    {
                        begun++;
                        if (open[id].Done > 0) trained++;
                        if (open[id].Showered) washed++;
                        open.Remove(id);
                    }
                }
            }
            Assert.True(begun >= 8, $"{begun} visits to train");
            Assert.True(trained >= begun * 0.9 && washed >= begun * 0.7, $"{begun} came to train, {trained} did, {washed} washed after");
        }
        finally { Done(); }
    }

    [Fact]
    public void EveryPieceAndTheBuildingHaveAModel()
    {
        var models = System.IO.Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "public", "models");
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(models, "shells", "bellows-club.glb")));
        // (A place on the dance floor is only a place.)
        foreach (var piece in ClubPlan.PIECES.Concat(ClubPlan.STILL).Where((p) => p.Model != ""))
            Assert.True(System.IO.File.Exists(System.IO.Path.Combine(models, "props", piece.Model)), piece.Id);
    }

    [Fact]
    public void EveryWayOfTrainingHasAnActOrStandsInForOne()
    {
        Assert.Equal(new[] { "treadmill walk", "treadmill run", "bike", "bench press", "dumbbells", "pull ups", "punch bag", "yoga", "stretch down" }, Workouts.ALL.Select((row) => row.ActId));
        Assert.All(Workouts.ALL, (row) => Assert.True(Acts.Has(Workouts.ActOf(row)), row.ActId));
        // (Asked of the machine alone, it is the first of its ways, under the club's own name for the machine.)
        Assert.All(Workouts.ALL.Where((row) => row.Fixture != "mat").GroupBy((row) => row.Fixture), (ways) =>
            Assert.Equal(Workouts.ActOf(ways.First()), Acts.ForUse("exercise", ways.Key).Id));
    }
}
