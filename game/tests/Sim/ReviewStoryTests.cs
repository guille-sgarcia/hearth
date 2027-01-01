using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>A review of 0152e25b: each of these says what docs/story.md promises, and fails where it is not kept.</summary>
[Collection("Walk field")]
public class ReviewStoryTests : IDisposable
{
    readonly ITestOutputHelper _out;
    public ReviewStoryTests(ITestOutputHelper output) => _out = output;
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static StoryState S(World w) => w.Life!.Story!;
    static void Minute(World w, bool half = false) { w.Clock.Minute += 1; Director.Tick(w, half); }
    static void Forever(World w) => (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
    static World Card(string kind, out string me, out StoryAsk ask)
    {
        var w = SituationsTests.Set(kind, out me);
        Assert.True(Director.Start(w, kind, me));
        Forever(w);
        ask = S(w).Open[0];
        return w;
    }
    static StoryView View(World w, StoryAsk ask) => new(w, Situations.Def(ask.Kind)!, P(w, ask.Me), ask.Other == null ? null : P(w, ask.Other), ask.Third == null ? null : P(w, ask.Third), ask.What) { Id = ask.Id, Since = ask.Since, Ref = ask.Ref };

    static World Home(out Agent mira, out Agent jonah)
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        Director.StateOf(w);
        Forever(w);
        foreach (var a in w.Agents) (a.Action, a.Channels, a.Queue) = (null, null, new());
        (mira, jonah) = (P(w, "mira"), P(w, "jonah"));
        foreach (var a in w.Agents) a.Role = a.Id == "mira" ? "player" : "resident";
        w.Clock.Minute = 12 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        return w;
    }

    /// <summary>Two orders on things at home, the first some way off.</summary>
    static (string First, string Then) Order(World w, Agent who)
    {
        var given = new List<string>();
        foreach (var obj in w.Objects.Where((o) => o.ChunkId == who.HomeChunkId && (o.Story ?? 0) == (who.Story ?? 0)).OrderByDescending((o) => Math.Abs(o.UseX - who.X) + Math.Abs(o.UseZ - who.Z)))
        {
            if (given.Count == 2) break;
            if (ObjectActions.OffersFor(obj).FirstOrDefault() is { } offer && Actions.QueueUse(w, who, obj.Id, offer.Id).Ok) given.Add(obj.Id);
        }
        Assert.Equal(2, given.Count);
        return (given[0], given[1]);
    }

    static string Doing(Agent a) => $"{a.Action?.Type}/{a.Action?.ObjectId ?? a.Action?.Next?.ObjectId}/{a.Action?.Label ?? a.Action?.Next?.Label} queue {string.Join(",", a.Queue?.Select((q) => q.ObjectId) ?? new List<string>())}";

    [Fact]
    public void OrdersOutliveTabToAHousemateAndBack()
    {
        var w = Home(out var mira, out var jonah);
        var (first, then) = Order(w, mira);
        for (var i = 0; i < 4; i++) SimLoop.Simulate(w, 0.05);
        var before = Doing(mira);
        Consent.Control(w, jonah);
        for (var i = 0; i < 4; i++) SimLoop.Simulate(w, 0.05);
        Consent.Control(w, mira);
        _out.WriteLine($"{before} -> {Doing(mira)}");
        Assert.True((mira.Action?.ObjectId ?? mira.Action?.Next?.ObjectId) == first && mira.Queue!.Any((q) => q.ObjectId == then), $"was {before}, is {Doing(mira)}");
    }

    [Fact]
    public void AHousemateALittleHungryFinishesWhatThePlayerSaid()
    {
        var w = Home(out var mira, out var jonah);
        w.Clock.Minute = 20 * 60;
        (mira.Needs.Hunger, mira.Needs.Energy) = (40, 60);
        var (first, then) = Order(w, mira);
        Consent.Control(w, jonah);
        Assert.True(Consent.Told(mira));
        var before = Doing(mira);
        w.Clock.Minute += 1;
        Hearth.Core.Sim.Hunger.Tick(w);
        Assert.True(mira.Queue!.Any((q) => q.ObjectId == then) && (mira.Action?.ObjectId ?? mira.Action?.Next?.ObjectId) == first, $"was {before}, is {Doing(mira)}");
    }

    [Fact]
    public void WhatWasOrderedBehindAnErrandIsStillToBeDoneAfterTab()
    {
        var w = Card("chores", out var me, out var ask);
        Assert.True(Director.Answer(w, ask.Id, "wash").Ok);
        var who = P(w, me);
        for (var i = 0; i < 4000 && S(w).Errands.All((e) => e.Met == null); i++) SimLoop.Simulate(w, 0.1);
        Assert.Contains(S(w).Errands, (e) => e.Met != null);
        var other = w.Objects.First((o) => o.ChunkId == who.HomeChunkId && ObjectActions.FixtureOf(o) == "bed");
        Assert.True(Actions.QueueUse(w, who, other.Id, ObjectActions.OffersFor(other)[0].Id).Ok);
        Assert.Contains(who.Queue!, (q) => q.ObjectId == other.Id);
        var before = Doing(who);
        Consent.Control(w, w.Agents.First((a) => a.HouseholdId == who.HouseholdId && a != who && Grown.Is(a)));
        for (var i = 0; i < 4000 && S(w).Errands.Count > 0; i++) SimLoop.Simulate(w, 0.1);
        Assert.Empty(S(w).Errands);
        Assert.True(who.Queue!.Any((q) => q.ObjectId == other.Id) || (who.Action?.ObjectId ?? who.Action?.Next?.ObjectId) == other.Id, $"was {before}, is {Doing(who)}");
    }

    [Fact]
    public void SomebodySetToDoNothingIsNotWalkedAboutWhenAnotherHouseIsPlayed()
    {
        var w = Card("hard_time", out var me, out var ask);
        S(w).Open.Clear();
        Assert.True(Autonomy.Set(w, P(w, me), "off"));
        Consent.Control(w, w.Agents.First((a) => a.HouseholdId != P(w, me).HouseholdId && a.Id != ask.Other && Grown.Is(a)));
        (P(w, me).Action, P(w, me).Channels, P(w, me).Queue) = (null, null, new());
        Director.Raise(w, View(w, ask));
        for (var i = 0; i < 200; i++) { Minute(w); Assert.True(P(w, me).Action == null, $"{me} set to off goes: {Doing(P(w, me))}; {S(w).Past.LastOrDefault()?.Answer}"); }
    }

    [Fact]
    public void ANeighboursStoryDoesNotSayThePlayedPersonDidWhatTheyDidNot()
    {
        var made = SituationsTests.Set("keepsake", out var me);
        var found = Situations.Def("keepsake")!.Find(new StoryView(made, Situations.Def("keepsake")!, P(made, me), null, null, null))!;
        var other = found.Other!.Id;
        for (var i = 0; i < 40; i++)
        {
            var w = Copy(made);
            foreach (var a in w.Agents) a.Role = a.Id == other ? "player" : "resident";
            Forever(w);
            var view = new StoryView(w, Situations.Def("keepsake")!, P(w, me), P(w, other), null, found.What) { Id = $"s9{i}", Since = 1000 + i * 77, Ref = found.Ref };
            S(w).Past.Add(new StoryPast { Id = view.Id, Kind = "keepsake", Me = me, Other = other, Answer = "lane", Day = 12, At = view.Since, Line = "Asked" });
            view.Def.Answer("lane")!.Later!(view);
            if (S(w).Errands.FirstOrDefault((e) => e.Key == "brings") is not { } errand) continue;
            errand.Until = Life.Now(w);
            Minute(w); Minute(w);
            var line = S(w).Past.Last().Came ?? S(w).Past.Last().Line;
            Assert.False(line.StartsWith(Life.First(P(w, other))) && line.Contains("found"), $"{other} is played and was never asked: \"{line}\"");
            return;
        }
        Assert.Fail("never came to it");
    }

    [Fact]
    public void AnOrderTurnsRoundSomebodyOnAnErrandAlsoWithAutonomyOff()
    {
        var w = Card("hard_time", out var me, out var ask);
        Assert.True(Autonomy.Set(w, P(w, me), "off"));
        Assert.True(Director.Answer(w, ask.Id, "listen").Ok);
        for (var i = 0; i < 15 && P(w, me).Action == null; i++) Minute(w);
        Assert.StartsWith("To see how", P(w, me).Action?.Next?.Label);
        var who = P(w, me);
        Assert.True(Actions.QueueWalk(w, who, who.X + 1.5, who.Z, 0).Ok || Actions.QueueWalk(w, who, who.X, who.Z + 1.5, 0).Ok);
        for (var i = 0; i < 20; i++) SimLoop.Simulate(w, 0.05);
        Assert.False(who.Action?.Next?.Label?.StartsWith("To see how") == true, $"still {Doing(who)} with the order waiting ({who.Queue?.Count})");
    }

    [Fact]
    public void ErrandsKeepTheirOrderOverASave()
    {
        var w = SituationsTests.Set("good_news", out var me);
        Director.StateOf(w);
        var other = Situations.Def("good_news")!.Find(new StoryView(w, Situations.Def("good_news")!, P(w, me), null, null, null))!.Other!.Id;
        var now = Life.Now(w);
        S(w).Errands.Add(new StoryErrand { Id = "s1", Kind = "hard_time", Key = "listen", Me = me, Other = other, Who = new() { me }, At = "person:" + other, Label = "a", Minutes = 20, Since = now, From = now, Until = now + 900 });
        S(w).Errands.Add(new StoryErrand { Id = "s2", Kind = "good_news", Key = Situations.Def("good_news")!.Answers.First((a) => a.Price > 0).Goes!, Me = me, Other = other, Who = new() { me }, At = "person:" + other, Label = "b", Minutes = 20, Since = now, From = now, Until = now + 900, Paid = 5, PaidBy = P(w, me).HouseholdId });
        _out.WriteLine(string.Join(" ", S(Copy(w)).Errands.Select((e) => $"{e.Id} {e.Kind}/{e.Key} paid {e.Paid}")) + " from " + string.Join(" ", S(w).Errands.Select((e) => $"{e.Id} paid {e.Paid}")));
        Assert.Equal(new[] { "s1", "s2" }, S(Copy(w)).Errands.Select((e) => e.Id));
    }

    [Theory]
    [InlineData("maple-house")]
    [InlineData("willow-house")]
    public void AHouseWithBedsToSpareKeepsItsPeople(string house)
    {
        var plan = HouseholdPlan.Fresh(1).Add(2, 30).Add(3, 30).Add(4, 33).Add(5, 1).Add(6, 2).Relate(0, 1, "partners").Relate(0, 4, "parent").Relate(0, 5, "parent") with { House = house };
        Assert.Null(plan.Problem());
        for (var seed = 1; seed < 40; seed++)
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.5);
            var home = w.Households.Single((h) => h.HomeChunkId == house);
            if (Lodging.HOUSES.All((id) => w.Households.Any((h) => h.HomeChunkId == id && h.MemberIds.Count > 0))) continue;
            var started = home.MemberIds.ToList();
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
            var until = Life.Now(w) + 5 * 1440;
            var told = NewGames.Beds(NewGames.Houses(NewGames.Lane(NewGames.FRESH, seed)).Single((h) => h.Id == house), plan);
            while (Life.Now(w) < until) SimLoop.Simulate(w, 1);
            var now = w.Households.Single((h) => h.HomeChunkId == house).MemberIds;
            Assert.True(started.All(now.Contains), $"seed {seed}: {string.Join(",", started.Except(now))} gone within five days; the menu said of beds: \"{told}\"; {string.Join(" | ", w.Life!.Log.Where((l) => l.Text.Contains("moved")).Select((l) => l.Text))}");
            return;
        }
    }

    [Fact]
    public void NoLittleOneIsLeftByThemselvesOnTheFirstDay()
    {
        var (looked, bad) = (0, new List<string>());
        for (var seed = 1; seed <= 60; seed++)
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed), 0.5);
            var homes = w.Households.Where((h) => Family.InfantsAt(w, h.Id).Any() && h.MemberIds.All((id) => P(w, id).Role != "player")).Select((h) => h.Id).ToList();
            if (homes.Count == 0) continue;
            looked++;
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
            var alone = new Dictionary<string, double>();
            while (w.Clock.Day < 2)
            {
                var was = Life.Now(w);
                SimLoop.Simulate(w, 0.3);
                foreach (var id in homes) if (w.Agents.Where((a) => a.HouseholdId == id && Grown.Is(a)).All((a) => !Commute.AtHome(a))) alone[id] = alone.GetValueOrDefault(id) + Life.Now(w) - was;
            }
            foreach (var id in homes) if (w.Life!.Family!.Infants.Any((i) => i.HouseholdId == id && i.Missed > 0) || alone.GetValueOrDefault(id) > 180) bad.Add($"seed {seed} {id}: alone {alone.GetValueOrDefault(id):0} min, missed {w.Life!.Family!.Infants.Where((i) => i.HouseholdId == id).Sum((i) => i.Missed):0.0}");
        }
        _out.WriteLine($"{looked} lanes with a little one, {bad.Count} left alone");
        Assert.True(bad.Count == 0, $"{bad.Count} of {looked}: {string.Join("; ", bad.Take(8))}");
    }

    [Fact]
    public void NobodyBeginsWithTheirOwnFamilyAsAnEx()
    {
        var bad = new List<string>();
        var kinds = new Dictionary<string, string>();
        for (var seed = 1; seed <= 1500; seed++)
        {
            var w = Casts.CreateLane(seed);
            foreach (var bond in w.Life!.Bonds.Where((b) => b.Romance is "partners" or "living" or "dating" or "ex" or "attracted"))
                if (Family.Relation(w, bond.A, bond.B) is { Length: > 0 } word && word is not ("partner" or "wife" or "husband" or "spouse" or "ex")) bad.Add($"{seed}: {bond.A} {bond.B} {bond.Romance}, and {word}");
        }
        _out.WriteLine($"{bad.Count} of 1500 lanes: {string.Join("; ", bad.Take(12))}");
        Assert.Empty(bad);
    }

    [Fact]
    public void WhatATalkCameToIsNotTurnedRoundLater()
    {
        for (var i = 0; i < 60; i++)
        {
            var w = Card("old_row", out var me, out var ask);
            foreach (var (a, b, by) in new[] { (me, ask.Other!, 10.0), (ask.Other!, me, 0.0) }) SocialModel.Feelings(w, a, b).Resentment = by;
            ask.Since += i * 13;
            var line = Situations.Def("old_row")!.Doing("face")!.Then(View(w, ask)).Line;
            if (!line.Contains("another")) continue;
            var came = Situations.Def("old_row")!.Answer("go")!.Later!(View(w, ask));
            Assert.False(came.Contains("better terms"), $"\"{line}\", and days later \"{came}\"");
            return;
        }
        Assert.Fail("never failed");
    }

    [Fact]
    public void NobodysShoppingIsCarriedHomeFromTheirOwnSittingRoom()
    {
        var w = Card("old_neighbour", out var me, out var ask);
        var old = P(w, ask.Other!);
        var room = w.Objects.First((o) => o.ChunkId == old.HomeChunkId && (o.Story ?? 0) == 0 && ObjectActions.FixtureOf(o) is "table" or "seat" or "lounge" or "bed");
        (old.X, old.Z, old.Story, old.Action) = (room.UseX, room.UseZ, 0, null);
        Assert.True(Commute.AtHome(old));
        Assert.False(Director.Waiting(w)!.Choices.Any((c) => c.Label.Contains("shopping")), $"{old.Id} is at home: \"{Director.Waiting(w)!.Choices.First((c) => c.Id == "carry").Label}\"");
    }

    [Fact]
    public void ThePastIsNoLongerThanItIsKept()
    {
        var w = Card("late_lamp", out var me, out var ask);
        for (var i = 0; i < Director.KEEP; i++) S(w).Past.Add(new StoryPast { Id = $"old{i}", Kind = "loan", Me = me, Answer = "no", Line = "x", Day = 1, At = 1440 });
        for (var i = 0; i < 5; i++)
        {
            if (S(w).Open.Count == 0) S(w).Open.Add(new StoryAsk { Id = $"n{i}", Kind = ask.Kind, Me = ask.Me, Other = ask.Other, Third = ask.Third, What = ask.What, Ref = ask.Ref, Since = Life.Now(w), Until = Life.Now(w) + 900 });
            P(w, ask.Other!).Needs.Social = 95;
            Minute(w);
        }
        Assert.InRange(S(w).Past.Count, 0, Director.KEEP);
    }

    [Fact]
    public void AGoalsTurningIsOnlyTakenByTheHouseholdPlayed()
    {
        var w = Home(out var mira, out _);
        foreach (var goal in LifeGoals.Suggest(w, mira))
        {
            if (!LifeGoals.Choose(w, mira, goal.Key)) continue;
            mira.Life!.Goals!.Held[^1].Done = new List<double> { 0, 1 };
            if (LifeGoals.Turning(w, mira) != null) break;
        }
        if (Director.Waiting(w) is not { Kind: "goal" } card) { _out.WriteLine("no turning made"); return; }
        Consent.Control(w, w.Agents.First((a) => a.HouseholdId != mira.HouseholdId && Grown.Is(a)));
        Assert.False(Director.Answer(w, card.Id, card.Choices[0].Id).Ok);
    }

    [Fact]
    public void AnErrandOfOnesOwnGoesOnWhenSomebodyNeverAskedIsGone()
    {
        var w = Card("rent", out var me, out var ask);
        Assert.NotNull(ask.Other);
        var answer = Director.Waiting(w)!.Choices.First((c) => Situations.Def("rent")!.Answer(c.Id)!.Goes is { } key && Situations.Def("rent")!.Doing(key)!.Go(View(w, ask))?.Who.All((a) => a.Id == me) == true && !c.Label.Contains(Life.First(P(w, ask.Other!))));
        Assert.True(Director.Answer(w, ask.Id, answer.Id).Ok);
        Assert.Single(S(w).Errands);
        w.Agents.Remove(P(w, ask.Other!));
        Minute(w);
        Assert.True(S(w).Errands.Count == 1, $"\"{answer.Label}\" was dropped: {S(w).Past.Last().Came ?? S(w).Past.Last().Line}");
    }

    [Fact]
    public void ClearingAHouseFittedOutPaysNothing()
    {
        foreach (var house in Lodging.HOUSES)
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, 5) { Own = HouseholdPlan.Fresh(3).Add(2, 30) with { House = house } }, 0.5);
            var me = w.Agents.Single((a) => a.Role == "player");
            double Marks() => w.Economy.Households.Single((h) => h.Id == me.HouseholdId).Marks;
            var before = Marks();
            var model = w.Buildings[house];
            var session = new BuildingSession("review", model);
            foreach (var piece in model.Furniture.ToList()) Hearth.Core.Building.Play.ApplyEdit(session, Validate.TryRemoveFurniture(session.Model, piece.Id), BuildLife.PursePort(w));
            foreach (var opening in session.Model.Openings.ToList()) Hearth.Core.Building.Play.ApplyEdit(session, Validate.TryRemoveOpening(session.Model, opening.Id), BuildLife.PursePort(w));
            foreach (var wall in session.Model.Walls.ToList()) Hearth.Core.Building.Play.ApplyEdit(session, Validate.TryRemoveWall(session.Model, wall.Id), BuildLife.PursePort(w));
            _out.WriteLine($"{house}: {model.Furniture.Count} pieces, {session.Model.Furniture.Count} left, purse {before} -> {Marks()}; no price kept on {model.Furniture.Count((p) => p.Paid == null)} pieces, {model.Walls.Count((p) => p.Paid == null)} walls, {model.Openings.Count((p) => p.Paid == null)} openings");
            Assert.Equal(before, Marks());
        }
    }

    [Fact]
    public void TheCotGoesWhenTheLastLittleOneIsFive()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 6) { Own = HouseholdPlan.Fresh(1).Add(2, 1).Relate(0, 1, "parent") }, 0.5);
        var child = w.Life!.Family!.Infants.Single((i) => i.HouseholdId == w.Agents.Single((a) => a.Role == "player").HouseholdId);
        var house = w.Agents.Single((a) => a.Role == "player").HomeChunkId;
        child.Years = 4.9999;
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        for (var i = 0; i < 400 && w.Life.Family.Infants.Contains(child); i++) SimLoop.Simulate(w, 1);
        Assert.DoesNotContain(w.Life.Family.Infants, (i) => i.Id == child.Id);
        Assert.DoesNotContain(w.Objects, (o) => o.ChunkId == house && ObjectActions.FixtureOf(o) == "cot");
    }

    /// <summary>What stands on a table has a table under it: Cedar's side table is taken away for the sofa, and its vase stays.</summary>
    [Fact]
    public void NothingIsLeftInTheAirWhereATableWasTakenAway()
    {
        var bad = new List<string>();
        foreach (var house in Lodging.HOUSES)
            foreach (var people in new[] { 1, 2, 4 })
            {
                var plan = HouseholdPlan.Fresh(people);
                for (var i = 1; i < people; i++) plan = plan.Add(i, 25);
                var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = plan with { House = house } }, 0.5);
                var all = w.Buildings[house].Furniture;
                foreach (var small in all.Where((p) => p.Catalog != null && (p.Catalog.Contains("vase") || p.Catalog.Contains("books-stack") || p.Catalog.Contains("fruit-bowl") || p.Catalog.Contains("photo-frame") || p.Catalog.Contains("globe") || p.Catalog.Contains("jars") || p.Catalog.Contains("table-lamp")) && Math.Max(p.Footprint.Width, p.Footprint.Depth) < 0.5))
                {
                    var under = all.Where((p) => p != small && (p.Story ?? 0) == (small.Story ?? 0) && Math.Abs(p.Position.X - small.Position.X) < Math.Max(p.Footprint.Width, p.Footprint.Depth) / 2 && Math.Abs(p.Position.Z - small.Position.Z) < Math.Max(p.Footprint.Width, p.Footprint.Depth) / 2).Select((p) => p.Catalog ?? p.Kind).ToList();
                    if (under.Count == 0 || under.All((u) => u.Contains("bed") && !u.Contains("bedside") || u.Contains("rug"))) bad.Add($"{house} for {people}: {small.Catalog} at {small.Position.X:0.0},{small.Position.Z:0.0} over {(under.Count == 0 ? "nothing" : string.Join("+", under))}");
                }
            }
        _out.WriteLine(string.Join("\n", bad));
        Assert.Empty(bad);
    }

    [Fact]
    public void WhereTheCedarBenchIs()
    {
        foreach (var (name, w) in new[] { ("classic", NewGames.Begin(7, null, null, 0.5)), ("fresh", NewGames.Begin(new NewGame(NewGames.FRESH, 5) { Own = HouseholdPlan.Fresh(3) with { House = "cedar-house" } }, 0.5)) })
        {
            foreach (var o in w.Objects.Where((o) => o.ChunkId == "cedar-house")) _out.WriteLine($"{name} {o.Id} {ObjectActions.FixtureOf(o)} at {o.X:0.0},{o.Z:0.0} use {o.UseX:0.0},{o.UseZ:0.0} s{o.Story} {(o.Unreachable == true ? "UNREACHABLE" : "")} offers {string.Join("/", ObjectActions.OffersFor(o).Select((x) => x.Label))} path {(Grid.FindPath(Workplaces.WORK_SITES[0].UseX, Workplaces.WORK_SITES[0].UseZ, o.UseX, o.UseZ, lived: true) != null)}");
        }
    }

    public static IEnumerable<object[]> Kinds() => Situations.ALL.Select((def) => new object[] { def.Id });

    /// <summary>Saved with the card up, just answered, on the way, and with the result still to come: the copy goes the same way as the lane it was taken from.</summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void ASaveInTheMiddleOfAnythingGoesOnTheSame(string kind)
    {
        var first = Copy(SituationsTests.Set(kind, out var id));
        Assert.True(Director.Start(first, kind, id));
        var faults = new List<string>();
        void Compare(World one, World two, double minutes, string where)
        {
            one.Clock.TimeScale = two.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[2];
            var until = Life.Now(one) + minutes;
            while (Life.Now(one) < until) { SimLoop.Simulate(one, 0.5); SimLoop.Simulate(two, 0.5); }
            if (Soak.Difference(SaveFormat.SaveWorld(one, "x"), SaveFormat.SaveWorld(two, "x")) is { } parted) faults.Add($"{where}: {parted}");
        }
        Compare(Copy(first), Copy(Copy(first)), 120, "card up");
        foreach (var choice in Director.Waiting(first)!.Choices)
        {
            var world = Copy(first);
            Assert.True(Director.Answer(world, Director.Waiting(world)!.Id, choice.Id).Ok);
            Compare(world, Copy(world), 25, choice.Id + " just answered");
            Compare(world, Copy(world), 400, choice.Id + " under way");
            foreach (var row in S(world).Later) row.Due = Math.Min(row.Due, Life.Now(world) + 60);
            Compare(world, Copy(world), 900, choice.Id + " result to come");
            if (faults.Count > 0) break;
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Fact]
    public void EveryPieceOfEveryHouseCanBeReachedAndLeavesDoorsFree()
    {
        var bad = new List<string>();
        foreach (var house in Lodging.HOUSES)
            for (var people = 1; people <= LaneInteriors.Sleeps(house); people++)
                foreach (var little in new[] { 0, 1 })
                {
                    if (people + little > 8) continue;
                    var plan = HouseholdPlan.Fresh(people);
                    for (var i = 1; i < people; i++) plan = plan.Add(i, 25);
                    if (little > 0) plan = plan.Add(99, 1).Relate(0, people, "parent");
                    var w = NewGames.Begin(new NewGame(NewGames.FRESH, 5) { Own = plan with { House = house } }, 0.5);
                    var why = $"{house} for {people}+{little}";
                    var model = w.Buildings[house];
                    foreach (var obj in w.Objects.Where((o) => o.ChunkId == house && o.Unreachable == true)) bad.Add($"{why}: {obj.Id} cannot be reached");
                    foreach (var obj in w.Objects.Where((o) => o.ChunkId == house && (o.Story ?? 0) == 0 && ObjectActions.OffersFor(o).Count > 0))
                        if (Grid.FindPath(Workplaces.WORK_SITES[0].UseX, Workplaces.WORK_SITES[0].UseZ, obj.UseX, obj.UseZ, lived: true) == null) bad.Add($"{why}: no way to {obj.Id}");
                    var (x0, x1) = (model.Walls.Min((q) => Math.Min(q.A.X, q.B.X)), model.Walls.Max((q) => Math.Max(q.A.X, q.B.X)));
                    var (z0, z1) = (model.Walls.Min((q) => Math.Min(q.A.Z, q.B.Z)), model.Walls.Max((q) => Math.Max(q.A.Z, q.B.Z)));
                    foreach (var piece in model.Furniture)
                        if (piece.Position.X < x0 || piece.Position.X > x1 || piece.Position.Z < z0 || piece.Position.Z > z1) bad.Add($"{why}: {piece.Id} outside the house at {piece.Position.X:0.0},{piece.Position.Z:0.0}");
                    foreach (var opening in model.Openings.Where((o) => o.Kind == "door"))
                    {
                        var wall = model.Walls.Single((q) => q.Id == opening.WallId);
                        var len = Geom.Dist(wall.A, wall.B);
                        var (dx, dz) = ((wall.B.X - wall.A.X) / len, (wall.B.Z - wall.A.Z) / len);
                        var at = new Vec2(wall.A.X + dx * (opening.Along + opening.Width / 2), wall.A.Z + dz * (opening.Along + opening.Width / 2));
                        foreach (var side in new[] { -0.45, 0.45 })
                            if (at.X - dz * side > x0 && at.X - dz * side < x1 && at.Z + dx * side > z0 && at.Z + dx * side < z1 && Grid.BodyBlocked(at.X - dz * side, at.Z + dx * side, 0.12, wall.Story ?? 0)) bad.Add($"{why}: door {opening.Id} is blocked at {at.X - dz * side:0.0},{at.Z + dx * side:0.0}");
                    }
                    var short_ = w.Agents.Where((a) => a.HomeChunkId == house && Grid.BodyBlocked(a.X, a.Z, 0.05, a.Story ?? 0)).Select((a) => a.Id).ToList();
                    if (short_.Count > 0) bad.Add($"{why}: {string.Join(",", short_)} stand in something");
                    var seats = w.Objects.Count((o) => o.ChunkId == house && ObjectActions.FixtureOf(o) is "seat" or "bench" or "lounge");
                    if (seats < Math.Min(people, 4)) bad.Add($"{why}: {seats} seats");
                }
        _out.WriteLine(string.Join("\n", bad.Take(60)));
        Assert.True(bad.Count == 0, $"{bad.Count}\n{string.Join("\n", bad.Take(30))}");
    }
}
