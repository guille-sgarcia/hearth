using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Long-term goals: every step is asked of real state and can be reached by the sim's own calls, perks do what
/// they say, changing keeps what was done, residents have goals of their own, and all of it saves.
/// </summary>
[Collection("Walk field")]
public class LifeGoalsTests
{
    readonly ITestOutputHelper output;
    public LifeGoalsTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);

    static World Lane(double seed = 3)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        foreach (var agent in w.Agents)
        {
            agent.Action = null;
            agent.Channels = null;
            agent.Queue = new List<QueuedUse>();
        }
        w.Society.Groups.Clear();
        return w;
    }

    static void Play(World w, string id)
    {
        foreach (var agent in w.Agents) agent.Role = agent.Id == id ? "player" : "resident";
    }

    static SimObject Piece(World w, Agent who, params string[] fixtures) =>
        w.Objects.First((o) => o.ChunkId == who.HomeChunkId && fixtures.Contains(ObjectActions.FixtureOf(o)));

    // ---- the sim's own calls that bring a step about

    static void CookOne(World w, Agent who)
    {
        var at = Piece(w, who, "larder", "cupboard", "counter");
        if (at.Servings != null) at.Servings = 8;
        w.Clock.Day++; // A daily meal: repeated cooking on one day no longer teaches a whole level.
        LiveOffers.OnFinished(w, who, "work", "cook", at, "Cook for everyone");
        Life.OnUseFinished(w, who, "work", "cook", at);
    }

    static void Feed(World w, Agent cook)
    {
        CookOne(w, cook);
        var eater = w.Agents.First((a) => a.HouseholdId == cook.HouseholdId && a.Id != cook.Id);
        LiveOffers.OnFinished(w, eater, "eat", "eat", w.Objects.First((o) => o.ChunkId == eater.HomeChunkId && ObjectActions.FixtureOf(o) is "table" or "cupboard"), "Eat");
    }

    static void Learn(Agent who, string skill, int level)
    {
        while (Skills.Level(who, skill) < level) Skills.Practice(who, skill, 4);
    }

    static void Host(World w, Agent who, int guests)
    {
        if (guests > 0) foreach (var other in w.Agents.Where((a) => a.Id != who.Id)) SocialModel.Nudge(w, other.Id, who.Id, ("familiarity", 30));
        Link.DepositWage(w, who, 20);
        w.Clock.Minute = 12 * 60;
        var (ok, line) = LifeGoals.HostOne(w, who);
        Assert.True(ok, line);
        var item = LifeGoals.Hosting(w, who)!;
        w.Clock.Minute = item.Start + 1;
        Happenings.Advance(w);
        Assert.Equal("on", item.State);
        item.Came = w.Agents.Where((a) => a.HouseholdId != who.HouseholdId).Take(guests).Select((a) => a.Id).ToList();
        w.Clock.Minute = item.End + 1;
        Happenings.Advance(w);
        Assert.Equal("over", item.State);
        w.Clock.Day += 1;
    }

    static void Like(World w, Agent a, Agent b, params (string, double)[] by)
    {
        SocialModel.Nudge(w, a.Id, b.Id, by);
        SocialModel.Nudge(w, b.Id, a.Id, by);
    }

    static List<Agent> Neighbours(World w, Agent who) => w.Agents.Where((a) => a.HouseholdId != who.HouseholdId).ToList();

    static void Court(World w, Agent who, Agent other, string to)
    {
        (who.X, who.Z, who.Story) = (other.X, other.Z, other.Story);
        Like(w, who, other, ("attraction", 80), ("friendship", 60), ("closeness", 70), ("familiarity", 50));
        SocialOffers.PerformSocial(w, who, other, to);
    }

    static void Raise(World w, Agent who)
    {
        // The economy's own rung, noticed by the life layer at the half hour.
        var home = w.Economy.Households.First((h) => h.Employments.Any((j) => j.CharacterId == who.Id));
        w.Economy = w.Economy with
        {
            Households = w.Economy.Households.Select((h) => h.Id != home.Id ? h : h with { Employments = h.Employments.Select((j) => j.CharacterId == who.Id ? j with { StepIndex = j.StepIndex + 1 } : j).ToList() }).ToList(),
        };
        SimLoop.Simulate(w, 22);
    }

    void Furnish(World w, string house)
    {
        BuildLife.ResetPublished();
        var session = new BuildingSession("cinder-lane", w.Building);
        session.Replace(BuildLife.AdoptStructure(session.Model, house));
        BuildPlayTests.Commit(w, session);
        var serial = 0;
        for (var story = 0; story <= 1; story++)
        {
            foreach (var room in Rooms.DeriveRooms(session.Model, story))
            {
                if (story > 0) break;
                foreach (var id in new[] { "floor-lamp", "wall-art", "rug", "floor-lamp", "house-plant", "framed-print", "floor-lamp", "wall-art", "house-plant", "framed-print", "wall-art", "floor-lamp", "wall-art" }) Lay(session, id, room, serial++);
            }
        }
        BuildPlayTests.Commit(w, session);
        foreach (var room in HomeRooms.Of(w, house)) output.WriteLine($"{house} {room.Title} {room.Score}: {RoomScores.FactorLine(room, 6)}");
    }

    static void Lay(BuildingSession session, string shelfId, Room room, int serial)
    {
        var entry = Catalog.FURNISH_SHELF.Concat(Catalog.KIT_SHELF).Concat(Catalog.CITY_SHELF).First((e) => e.Id == shelfId);
        var minX = room.Polygon.Min((p) => p.X);
        var maxX = room.Polygon.Max((p) => p.X);
        var minZ = room.Polygon.Min((p) => p.Z);
        var maxZ = room.Polygon.Max((p) => p.Z);
        for (var x = minX; x <= maxX; x += 0.25)
            for (var z = minZ; z <= maxZ; z += 0.25)
            {
                var at = new Vec2(Math.Round(x * 4) / 4, Math.Round(z * 4) / 4);
                if (!Geom.PointInPolygon(at, room.Polygon)) continue;
                if (session.AddFurniture(new FurniturePiece { Id = $"{shelfId}-{serial}", Kind = entry.Kind!, Catalog = entry.Catalog, Position = at, Rotation = 0, Footprint = entry.Footprint!, Story = 0 }).Ok) return;
            }
    }

    /// <summary>What brings each step of each goal about: the sim's calls, never the step's own mark.</summary>
    static void Pupil(Agent me, Action<Youth> change) => change(me.Life!.Youth ??= new Youth());

    Dictionary<string, Action<World, Agent, Agent>[]> Ways() => new()
    {
        ["family"] = new Action<World, Agent, Agent>[]
        {
            (w, me, other) => Assert.NotNull(Expect.Give(w, me.Id, other.Id, 2)),
            (w, me, _) => { for (var i = 0; i < 15; i++) LifeGoals.NoteCared(w, me); },
            (w, me, other) => P(w, Expect.Give(w, me.Id, other.Id, 9)!).Life!.Youth = new Youth { Grade = 70 },
        },
        ["school"] = new Action<World, Agent, Agent>[]
        {
            (_, me, _) => Pupil(me, (youth) => youth.SchoolDays = 5),
            (w, me, _) => { for (var i = 0; i < 3; i++) { Upbringing.HomeworkDone(w, me); w.Clock.Day += 1; } },
            (_, me, _) => Pupil(me, (youth) => youth.Grade = 80),
        },
        ["playmates"] = new Action<World, Agent, Agent>[]
        {
            (w, me, other) => { for (var i = 0; i < 5; i++) Upbringing.Played(w, me, other); },
            (w, me, other) => Like(w, me, other, ("friendship", 40)),
            (w, me, _) => { foreach (var one in Neighbours(w, me).Take(2)) Like(w, me, one, ("friendship", 60)); },
        },
        ["cook"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => { for (var i = 0; i < 3; i++) CookOne(w, me); },
            (w, me, _) => { for (var i = 0; i < 40 && Skills.Level(me, "cooking") < 2; i++) CookOne(w, me); },
            (w, me, _) => { for (var i = 0; i < 80 && me.Life!.Goals!.Fed < 10; i++) Feed(w, me); },
            (w, me, _) => { for (var i = 0; i < 80 && Skills.Level(me, "cooking") < 4; i++) CookOne(w, me); },
        },
        ["home"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => { for (var i = 0; i < 3; i++) Life.OnUseFinished(w, me, "work", "tidy", Piece(w, me, "bed")); },
            (w, me, _) => { Link.DepositWage(w, me, 60); Assert.True(HomeHousing.SetTenure(w, me.HouseholdId, "own").Ok); },
            (w, me, _) => Furnish(w, me.HomeChunkId),
            (w, me, _) => { for (var i = 0; i < 3; i++) Host(w, me, 2); },
        },
        ["mend"] = new Action<World, Agent, Agent>[]
        {
            (w, me, other) => Like(w, me, other, ("resentment", -80)),
            (w, me, other) => Like(w, me, other, ("trust", 60)),
            (w, me, other) => Like(w, me, other, ("friendship", 70)),
        },
        ["friend"] = new Action<World, Agent, Agent>[]
        {
            (w, me, other) => Like(w, me, other, ("familiarity", 40)),
            (w, me, other) => Like(w, me, other, ("trust", 60)),
            (w, me, other) => Like(w, me, other, ("friendship", 80)),
        },
        ["love"] = new Action<World, Agent, Agent>[]
        {
            (w, me, other) => Court(w, me, other, "fond"),
            (w, me, other) => Court(w, me, other, "kiss"),
            (w, me, other) => { w.Clock.Day += 2; Court(w, me, other, "partner"); },
        },
        ["work"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => { for (var i = 0; i < 3; i++) Life.OnShiftKept(w, me); },
            (w, me, _) => { for (var i = 0; i < 6; i++) Life.OnShiftKept(w, me); },
            (w, me, _) => { if (me.Id is "mira" or "adele") Raise(w, me); else for (var i = 0; i < 4; i++) Life.OnShiftKept(w, me); },
        },
        ["street"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => { foreach (var other in Neighbours(w, me).Take(3)) Like(w, me, other, ("familiarity", 30)); },
            (w, me, _) => Host(w, me, 2),
            (w, me, _) => { foreach (var other in Neighbours(w, me).Take(2)) Like(w, me, other, ("friendship", 60)); },
            (w, me, _) => Host(w, me, 4),
        },
        ["listen"] = new Action<World, Agent, Agent>[] { (w, me, _) => { foreach (var other in Neighbours(w, me).Take(3)) Like(w, me, other, ("friendship", 30)); } }.Concat(Skill("charisma", 3)).ToArray(),
        ["write"] = Desk("write", "writing"),
        ["mind"] = Desk("study", "logic"),
        ["save"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => Link.CreditWage(w, me, 220, "harbor", "clerk", 3600),
            (w, me, _) => Link.CreditWage(w, me, 320, "harbor", "clerk", 3600),
            (w, me, _) => Link.CreditWage(w, me, 700, "harbor", "clerk", 3600),
        },
        ["table"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => { for (var i = 0; i < 150 && me.Life!.Goals!.Fed < 25; i++) Feed(w, me); },
            (w, me, _) => Learn(me, "cooking", 5),
            (w, me, _) => Host(w, me, 4),
        },
        ["showpiece"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => Furnish(w, me.HomeChunkId),
            (w, me, _) => { },
            (w, me, _) => Host(w, me, 4),
        },
        ["pillar"] = new Action<World, Agent, Agent>[]
        {
            (w, me, _) => { foreach (var other in Neighbours(w, me).Take(4)) Like(w, me, other, ("friendship", 70)); },
            (w, me, _) => { for (var i = 0; i < 4; i++) Host(w, me, 2); },
            (w, me, _) => Learn(me, "charisma", 4),
        },
    };

    static Action<World, Agent, Agent>[] Desk(string offer, string skill)
    {
        void Sit(World w, Agent me) => LiveOffers.OnFinished(w, me, "work", offer, Piece(w, me, "desk"), LiveOffers.Find(w, me, Piece(w, me, "desk"), offer)!.Label);
        Action<World, Agent, Agent> To(int level) => (w, me, _) =>
        {
            for (var day = 0; day < 20 && Skills.Level(me, skill) < level; day++, w.Clock.Day++)
                for (var i = 0; i < 30 && Skills.Level(me, skill) < level; i++) Sit(w, me);
        };
        return new[] { To(1), To(2), (w, me, _) => { for (var i = 0; i < 7; i++) { Sit(w, me); w.Clock.Day += 1; } }, To(4) };
    }

    static Action<World, Agent, Agent>[] Skill(string id, int levels) =>
        Enumerable.Range(1, levels).Select((level) => (Action<World, Agent, Agent>)((_, me, _) => Learn(me, id, level))).ToArray();

    public static IEnumerable<object[]> Goals() => LifeGoals.ALL.Select((def) => new object[] { def.Id });

    [Theory]
    [MemberData(nameof(Goals))]
    public void EveryStepIsOpenUntilTheSimBringsItAboutAndThenDone(string id)
    {
        try
        {
            var w = Lane();
            var me = P(w, id switch { "showpiece" or "home" => "tess", "love" => "nia", _ => "mira" });
            Play(w, me.Id);
            // (The goals of someone at school belong to someone young.)
            if (id is "school" or "playmates") (me.AgeYears, me.Life!.Stage, me.Life.Youth) = (12, "child", new Youth());
            // Nothing true beforehand: nobody knows anyone, the house is a mess, the purse is thin.
            foreach (var row in w.Society.Feelings) row.Familiarity = row.Friendship = row.Trust = row.Closeness = 5;
            w.Life!.Tidy[me.HouseholdId] = 40;
            Assert.True(Link.SpendPurse(w, me, w.Economy.Households.First((h) => h.Id == me.HouseholdId).Marks, me.HomeChunkId, "test"));
            var other = P(w, id == "love" ? "ren" : "soren");
            if (id == "mend") Like(w, me, other, ("resentment", 60));
            var def = LifeGoals.Def(id)!;
            var key = def.Targeted ? $"{id}:{other.Id}" : id;
            if (id == "home") Assert.True(HomeHousing.SetTenure(w, me.HouseholdId, "rent").Ok);
            if (def.After != null) me.Life!.Goals = new GoalBook { Held = { new HeldGoal { Key = def.After, Finished = 1 } } };
            Assert.True(LifeGoals.Choose(w, me, key));
            Assert.Equal(key, LifeGoals.Current(me));
            // (Where it forks, this goes the first way: the second is GoalForksTests'.)
            if (LifeGoals.StepsOf(w, me, key)[^1].Label.StartsWith("Then a choice", StringComparison.Ordinal)) me.Life!.Goals!.Held.First((h) => h.Key == key).Path = "a";
            var ways = Ways()[id];
            var steps = LifeGoals.StepsOf(w, me, key);
            Assert.InRange(steps.Count, 3, 4);
            Assert.Equal(steps.Count, ways.Length);
            Assert.False(LifeGoals.Check(w, me));
            for (var i = 0; i < ways.Length; i++)
            {
                var before = LifeGoals.StepsOf(w, me, key);
                Assert.True(before[i].Have < before[i].Need || before[i].Done || i > 0, $"{key} step {i + 1} was true from the start");
                ways[i](w, me, other);
                while (LifeGoals.Check(w, me)) { }
                var after = me.Life!.Goals!.Held.First((h) => h.Key == key);
                Assert.True(after.Done.Contains(i), $"{key} step {i + 1} \"{before[i].Label}\": {LifeGoals.StepsOf(w, me, key)[i]}");
            }
            var held = me.Life!.Goals!.Held.First((h) => h.Key == key);
            Assert.NotNull(held.Finished);
            Assert.Null(LifeGoals.Current(me));
            // It is a moment: remembered, felt, in the lane's news, and it opens others.
            Assert.Contains(me.Memory, (m) => m.Kind == "goal_done");
            Assert.Contains(me.Life.Moodlets, (m) => m.Id == "goal-done");
            Assert.Contains(w.Life.Log, (e) => e.About.Contains(me.Id) && e.Text.StartsWith(Life.First(me)));
            var offers = LifeGoals.Suggest(w, me);
            Assert.InRange(offers.Count, 3, 5);
            Assert.DoesNotContain(offers, (o) => o.Key == key);
            Assert.False(LifeGoals.Choose(w, me, key));
            foreach (var next in LifeGoals.ALL.Where((g) => g.After == id && !g.PlayedOnly)) Assert.Contains(offers, (o) => o.Key == next.Id);
        }
        finally
        {
            BuildLife.ResetPublished();
            Occupy.SetWalkField(null);
        }
    }

    [Fact]
    public void AStepAsksRealStateAndUndoingItLaterDoesNotTakeItBack()
    {
        var w = Lane();
        // The second starting bed now satisfies the room step. Isolate the tidiness step.
        w.Objects.RemoveAll(o => o.Id == "ash-spare-bed-1");
        var mira = P(w, "mira");
        w.Life!.Tidy["ash"] = 40;
        Assert.True(LifeGoals.Choose(w, mira, "home"));
        Assert.False(LifeGoals.Check(w, mira));
        w.Life.Tidy["ash"] = 90;
        Assert.True(LifeGoals.Check(w, mira));
        w.Life.Tidy["ash"] = 10;
        Assert.True(LifeGoals.StepsOf(w, mira, "home")[0].Done);
        Assert.Equal(new[] { 0.0 }, mira.Life!.Goals!.Held[0].Done);
    }

    [Fact]
    public void SomeoneLivingAloneCanBeTheBestCookAndAJobWithNoLadderCanBeRisenIn()
    {
        var w = Lane();
        var nia = P(w, "nia");
        var steps = LifeGoals.StepsOf(w, nia, "cook");
        Assert.Contains(steps, (s) => s.Label == "Cook on 7 different days");
        Assert.DoesNotContain(steps, (s) => s.Label.Contains("someone else"));
        var tess = P(w, "tess");
        Assert.True(LifeGoals.Choose(w, tess, "work"));
        tess.Life!.Goals!.Held.First((h) => h.Key == "work").Path = "a";
        Assert.Equal("Keep 10 shifts running", LifeGoals.StepsOf(w, tess, "work")[2].Label);
        for (var i = 0; i < 10; i++) Life.OnShiftKept(w, tess);
        while (LifeGoals.Check(w, tess)) { }
        Assert.True(Perks.Has(tess, "well_placed"));
    }

    // ---- what is offered

    [Fact]
    public void EveryoneIsOfferedThreeToFiveAndTheyComeFromWhoTheyAre()
    {
        foreach (var seed in new double[] { 1, 2, 3 })
        {
            var w = Lane(seed);
            foreach (var agent in w.Agents)
            {
                Play(w, agent.Id);
                var offers = LifeGoals.Suggest(w, agent);
                if (seed == 1) output.WriteLine($"{agent.Id}: {string.Join(" | ", offers.Select((o) => $"{o.Title} ({o.Why})"))}");
                Assert.InRange(offers.Count, 3, 5);
                Assert.Equal(offers.Count, offers.Select((o) => o.Key).Distinct().Count());
                Assert.All(offers, (o) => { Assert.InRange(o.Steps.Count, 3, 4); Assert.NotEmpty(o.Why); Assert.NotEmpty(o.Title); });
            }
        }
        // The same person, with other traits, is offered other things.
        var one = Lane();
        var me = P(one, "nia");
        Play(one, "nia");
        me.Traits.Sociability = 1;
        var outgoing = LifeGoals.Suggest(one, me).Select((o) => o.Key).ToList();
        me.Traits.Sociability = 0;
        var shy = LifeGoals.Suggest(one, me).Select((o) => o.Key).ToList();
        Assert.True(outgoing.Contains("street"));
        Assert.False(shy.Take(2).Contains("street"));
        // A falling-out offers its mending, and a crush its own.
        var ren = P(one, "ren");
        Assert.DoesNotContain(LifeGoals.Suggest(one, me), (o) => o.Key == "mend:ren");
        SocialModel.Nudge(one, "nia", "ren", ("resentment", 70));
        Assert.Contains(LifeGoals.Suggest(one, me), (o) => o.Key == "mend:ren");
        SocialModel.Nudge(one, "nia", "ren", ("resentment", -100), ("attraction", 95));
        Assert.Contains(LifeGoals.Suggest(one, me), (o) => o.Key == "love:ren");
        Assert.NotNull(ren);
    }

    // ---- changing

    [Fact]
    public void ChangingGoalsLosesNothing()
    {
        var w = Lane();
        var mira = P(w, "mira");
        Assert.True(LifeGoals.Choose(w, mira, "cook"));
        for (var i = 0; i < 3; i++) CookOne(w, mira);
        Assert.True(LifeGoals.Check(w, mira));
        Learn(mira, "cooking", 2);
        Assert.True(LifeGoals.Check(w, mira));
        Assert.True(Perks.Has(mira, "tidy_cook"));
        var before = LifeGoals.StepsOf(w, mira, "cook");
        Assert.True(LifeGoals.Choose(w, mira, "street"));
        Assert.Equal("street", LifeGoals.Current(mira));
        Assert.True(Perks.Has(mira, "tidy_cook"));
        // Put down, it heads the list with what was done.
        var offer = LifeGoals.Suggest(w, mira)[0];
        Assert.Equal("cook", offer.Key);
        Assert.Equal(2, offer.Done);
        Assert.True(LifeGoals.Choose(w, mira, null));
        Assert.Null(LifeGoals.Current(mira));
        Assert.True(LifeGoals.Choose(w, mira, "cook"));
        Assert.Equal(before, LifeGoals.StepsOf(w, mira, "cook"));
        // And what a goal counts goes on being counted while another is held.
        Assert.True(LifeGoals.Choose(w, mira, "street"));
        var cooked = mira.Life!.Goals!.Cooked;
        CookOne(w, mira);
        Assert.Equal(cooked + 1, mira.Life.Goals.Cooked);
    }

    [Fact]
    public void WantsFollowTheOpenStep()
    {
        var w = Lane();
        var mira = P(w, "mira");
        LifeGoals.Choose(w, mira, "cook");
        Assert.Contains(mira.Life!.Wants, (want) => want.Kind == "cook");
        // Met, it comes back while the step is open, whatever was wanted lately.
        Wants.Fulfil(w, mira, (want) => want.Kind == "cook");
        mira.Life.Wants.Clear();
        mira.Life.WantAt = 0;
        Wants.Maintain(w, mira);
        Assert.Contains(mira.Life.Wants, (want) => want.Kind == "cook");
        LifeGoals.Choose(w, mira, "friend:soren");
        Assert.DoesNotContain(mira.Life.Wants, (want) => want.Kind == "cook");
        Assert.Contains(mira.Life.Wants, (want) => want is { Kind: "talk", Target: "soren" });
    }

    // ---- perks

    static void Give(Agent who, string perk)
    {
        who.Life!.Goals ??= new GoalBook();
        who.Life.Goals.Perks.Add(perk);
    }

    [Fact]
    public void EveryPerkIsGivenBySomeGoalAndNoneIsUnknown()
    {
        var w = Lane();
        var mira = P(w, "mira");
        var given = LifeGoals.ALL.SelectMany((def) => LifeGoals.StepsOf(w, mira, def.Targeted ? $"{def.Id}:nia" : def.Id)).Select((s) => s.Reward).ToHashSet();
        Assert.All(Perks.ALL, (perk) => Assert.Contains(perk.Label, given));
    }

    [Fact]
    public void AQuickStudyLearnsFasterAndASureHandCooksBetter()
    {
        var w = Lane();
        var a = P(w, "mira");
        var b = P(w, "nia");
        Give(b, "quick_study");
        for (var i = 0; i < 5; i++) { Skills.Practice(a, "logic", 4); Skills.Practice(b, "logic", 4); }
        Assert.True(Skills.Points(b, "logic") > Skills.Points(a, "logic") * 1.15);
        var plain = LiveOffers.Quality(w, a, "cook-quick");
        Give(a, "sure_hand");
        Assert.True(LiveOffers.Quality(w, a, "cook-quick") > plain);
    }

    [Fact]
    public void ATidyCookLeavesLessMessAndTheHouseProudKeepItLonger()
    {
        var w = Lane();
        var mira = P(w, "mira");
        double Mess()
        {
            w.Life!.Tidy["ash"] = 80;
            Life.OnUseFinished(w, mira, "work", "cook", Piece(w, mira, "larder", "counter", "cupboard"));
            return 80 - Life.TidyOf(w, "ash");
        }
        var before = Mess();
        Give(mira, "tidy_cook");
        Assert.True(Mess() < before / 2);
        double Drift(World world)
        {
            foreach (var agent in world.Agents) agent.Life!.Autonomy = "off";
            world.Life!.Tidy["ash"] = 80;
            SimLoop.Simulate(world, 40);
            return 80 - Life.TidyOf(world, "ash");
        }
        var plain = Lane();
        var proud = Lane();
        Give(P(proud, "jonah"), "homely");
        Assert.True(Drift(proud) < Drift(plain) * 0.75);
    }

    [Fact]
    public void AWarmHelloCountsWithNewPeopleOnlyAndAPeacemakersGrudgesFade()
    {
        double Gain(double familiarity, bool perk)
        {
            var w = Lane();
            if (perk) Give(P(w, "mira"), "warm_hello");
            var row = SocialModel.Feelings(w, "tess", "mira");
            row.Familiarity = familiarity;
            var had = row.Friendship;
            SocialModel.Nudge(w, "tess", "mira", ("friendship", 4));
            return row.Friendship - had;
        }
        Assert.Equal(4, Gain(5, false));
        Assert.Equal(4 * Perks.HELLO_RATE, Gain(5, true));
        Assert.Equal(4, Gain(60, true));

        double Left(bool perk)
        {
            var w = Lane();
            foreach (var agent in w.Agents) agent.Life!.Autonomy = "off";
            if (perk) Give(P(w, "mira"), "peacemaker");
            SocialModel.Feelings(w, "hugo", "mira").Resentment = 50;
            w.Clock.Minute = 23.9 * 60;
            SimLoop.Simulate(w, 10);
            return SocialModel.Feelings(w, "hugo", "mira").Resentment;
        }
        Assert.True(Left(true) <= Left(false) - 2);
    }

    [Fact]
    public void ALightHeartShowsInTheMoodAndTheWellPlacedAndCarefulGetMoreFromWork()
    {
        var w = Lane();
        var mira = P(w, "mira");
        Moods.Refresh(w, mira);
        var mood = mira.Life!.Mood;
        Give(mira, "light_heart");
        Moods.Refresh(w, mira);
        Assert.Equal(mood + Perks.HEART, mira.Life.Mood, 1);
        Life.OnShiftKept(w, mira);
        var first = mira.Life.Standing;
        Give(mira, "well_placed");
        Life.OnShiftKept(w, mira);
        Assert.Equal(first + Perks.SHIFT_STANDING, mira.Life.Standing - first, 6);
        var step = Life.PaidStep(w, "mira", Economy_Career("harbor-clerk"))!;
        var wage = Life.WageOf(mira, step);
        Give(mira, "good_with_money");
        Assert.Equal(wage + 1, Life.WageOf(mira, step));
    }

    static Hearth.Core.Economy.Career Economy_Career(string id) => Hearth.Core.Economy.Catalog.CAREERS.First((c) => c.Id == id);

    [Fact]
    public void AnOpenDoorDrawsMoreToAGathering()
    {
        double Pull(bool perk)
        {
            var w = Lane();
            var mira = P(w, "mira");
            if (perk) Give(mira, "open_door");
            foreach (var other in w.Agents) SocialModel.Nudge(w, other.Id, "mira", ("familiarity", 40));
            w.Clock.Minute = 12 * 60;
            Assert.True(LifeGoals.HostOne(w, mira).Ok);
            w.Clock.Minute = 17.6 * 60;
            Happenings.Advance(w);
            var hugo = P(w, "hugo");
            double best = 0;
            Happenings.Offer(w, hugo, Calendar.DayPlanOf(w.Clock.Day, w.Clock.Minute), (score, _) => best = score);
            return best;
        }
        Assert.Equal(Pull(false) + Perks.DOOR_PULL, Pull(true), 6);
    }

    // ---- work and the house

    [Fact]
    public void ThePlayedPersonsOwnShiftCountsOnceADayAndARaisePays()
    {
        var w = Lane();
        var mira = P(w, "mira");
        w.Clock.Minute = 10 * 60;
        var site = Workplaces.WorkSiteById("harbor")!;
        void Work()
        {
            mira.X = site.UseX;
            mira.Z = site.UseZ;
            Shift.BeginShift(mira, "harbor", w);
            SimLoop.Simulate(w, 100);
        }
        var purse = Link.PurseMarks(w);
        Work();
        Assert.Equal(1, mira.Life!.Goals!.Shifts);
        Assert.Equal(1, mira.Life.Streak);
        var step = Economy_Career("harbor-clerk").Steps;
        Assert.Equal(step[0], Life.PaidStep(w, "mira", Economy_Career("harbor-clerk")));
        Assert.True(Link.PurseMarks(w) > purse);
        Raise(w, mira);
        Assert.Equal(1, mira.Life.Goals.Raises);
        Assert.Equal(step[1], Life.PaidStep(w, "mira", Economy_Career("harbor-clerk")));
        // Somewhere that is not their work pays, but is not their shift.
        var ren = P(w, "ren");
        Play(w, "ren");
        var kept = ren.Life!.Goals?.Shifts ?? 0;
        Life.NoteWorked(w, ren, "no-such-career");
        Assert.Equal(kept, ren.Life.Goals?.Shifts ?? 0);
    }

    [Fact]
    public void HavingPeopleRoundCostsAsksThoseTheyKnowAndIsHeldOnce()
    {
        var w = Lane();
        var mira = P(w, "mira");
        w.Clock.Minute = 12 * 60;
        foreach (var other in w.Agents) SocialModel.Nudge(w, other.Id, "mira", ("familiarity", 30));
        var purse = Link.PurseMarks(w);
        var (ok, line) = LifeGoals.HostOne(w, mira);
        Assert.True(ok, line);
        Assert.Equal(purse - LifeGoals.HostCost(w), Link.PurseMarks(w));
        var item = LifeGoals.Hosting(w, mira)!;
        Assert.Equal(w.Clock.Day, item.Day);
        Assert.DoesNotContain("jonah", item.Invited!);
        Assert.False(LifeGoals.HostOne(w, mira).Ok);
        Assert.Equal(purse - LifeGoals.HostCost(w), Link.PurseMarks(w));
        // Too poor: nothing is taken, nothing is planned.
        var nia = P(w, "nia");
        foreach (var other in w.Agents) SocialModel.Nudge(w, other.Id, "nia", ("familiarity", 30));
        Assert.True(Link.SpendPurse(w, nia, w.Economy.Households.First((h) => h.Id == "maple").Marks - 1, "maple-house", "test"));
        Assert.False(LifeGoals.HostOne(w, nia).Ok);
        Assert.Null(LifeGoals.Hosting(w, nia));
        Assert.Equal(1, w.Economy.Households.First((h) => h.Id == "maple").Marks);
    }

    // ---- residents

    [Fact]
    public void ResidentsTakeUpGoalsAndThePlayedHouseholdWaitsForThePlayer()
    {
        var w = Worlds.CreateLane(5);
        for (var i = 0; i < 12; i++) SimLoop.Simulate(w, 40);
        foreach (var agent in w.Agents)
        {
            output.WriteLine($"{agent.Id}: {LifeGoals.Current(agent)} → {agent.Life!.Goals?.NextLabel}");
            if (agent.HouseholdId == "ash") Assert.Null(LifeGoals.Current(agent));
            else Assert.NotNull(LifeGoals.Current(agent));
        }
        Assert.True(w.Agents.Select(LifeGoals.Current).Where((k) => k != null).Distinct().Count() >= 3);
        Assert.DoesNotContain(w.Agents, (a) => LifeGoals.Def(LifeGoals.Current(a))?.PlayedOnly == true);
    }

    [Fact]
    public void AGoalLeansAChoiceGently()
    {
        var w = Lane();
        var nia = P(w, "nia");
        nia.Life!.Wants.Clear();
        var seek = new Intent { Type = "seek", PartnerId = "soren" };
        var other = new Intent { Type = "seek", PartnerId = "tess" };
        var before = Life.IntentBias(w, nia, seek);
        var aside = Life.IntentBias(w, nia, other);
        LifeGoals.Choose(w, nia, "friend:soren");
        nia.Life.Wants.Clear();
        var lean = Life.IntentBias(w, nia, seek) - before;
        Assert.InRange(lean, 2, 8);
        Assert.Equal(aside, Life.IntentBias(w, nia, other));
    }

    // ---- saves

    [Fact]
    public void GoalsRoundTripAndABrokenBookIsRepaired()
    {
        var w = Lane();
        var mira = P(w, "mira");
        LifeGoals.Choose(w, mira, "save");
        LifeGoals.Choose(w, mira, "cook");
        for (var i = 0; i < 3; i++) CookOne(w, mira);
        LifeGoals.Check(w, mira);
        Give(mira, "light_heart");
        Guide.Begin(w);
        Guide.Do(w, "look");
        var text = SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z");
        var loaded = SaveFormat.LoadWorld(text);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(text), JsonNode.Parse(SaveFormat.SaveWorld(loaded, "2026-01-01T00:00:00.000Z"))));
        var book = P(loaded, "mira").Life!.Goals!;
        Assert.Equal("cook", book.Now);
        Assert.Equal(3, book.Cooked);
        Assert.Equal(new[] { 0.0 }, book.Held.First((h) => h.Key == "cook").Done);
        Assert.NotNull(book.Held.First((h) => h.Key == "save").Size);
        Assert.True(Perks.Has(P(loaded, "mira"), "light_heart"));
        Assert.Equal(new[] { "look" }, loaded.Life!.Guide!.Done);

        var broken = JsonNode.Parse(text)!;
        var agent = broken["world"]?["agents"]?.AsArray() ?? broken["agents"]!.AsArray();
        var life = agent.First((a) => a!["id"]!.GetValue<string>() == "mira")!["life"]!;
        life["goals"]!["now"] = "conquer";
        life["goals"]!["perks"]!.AsArray().Add("wings");
        life["goals"]!["cooked"] = -4;
        life["goals"]!["held"]!.AsArray().Add(JsonNode.Parse("{\"key\":\"mend\",\"since\":1,\"done\":[0]}"));
        life["goals"]!["held"]![0]!["done"] = JsonNode.Parse("[0,0,9,1.5]");
        var repaired = SaveFormat.LoadWorld(broken.ToJsonString());
        book = P(repaired, "mira").Life!.Goals!;
        Assert.Null(book.Now);
        Assert.DoesNotContain("wings", book.Perks);
        Assert.Contains("light_heart", book.Perks);
        Assert.Equal(0, book.Cooked);
        Assert.DoesNotContain(book.Held, (h) => h.Key == "mend");
        Assert.Equal(new[] { 0.0 }, book.Held[0].Done);
        SimLoop.Simulate(repaired, 40);
    }

    [Fact]
    public void AnOldSaveHasNoGuideAndTakesUpGoals()
    {
        var world = SaveFormat.LoadWorld(System.IO.File.ReadAllText(GoldenTests.Fixture("save-seed7-6h.json")));
        for (var i = 0; i < 8; i++) SimLoop.Simulate(world, 40);
        Assert.False(Guide.Showing(world));
        Assert.Contains(world.Agents, (a) => LifeGoals.Current(a) != null);
        var player = world.Agents.First((a) => a.Role == "player");
        Assert.Null(LifeGoals.Current(player));
        Assert.True(LifeGoals.Choose(world, player, LifeGoals.Suggest(world, player)[0].Key));
    }
}
