using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>What the critic's look at 5b58077e found: each of these failed there.</summary>
public class RoundFiveTests(ITestOutputHelper output)
{
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static StoryState S(World w) => w.Life!.Story!;
    static double Marks(World w, string home) => w.Economy.Households.Single((one) => one.Id == home).Marks;
    static double All(World w) => w.Economy.Households.Sum((one) => one.Marks);

    static World Card(string kind, out string me)
    {
        var w = SituationsTests.Set(kind, out me);
        Assert.True(Director.Start(w, kind, me), kind);
        return w;
    }

    static void Answer(World w, string choice) => Assert.True(Director.Answer(w, S(w).Open[0].Id, choice).Ok, choice);

    // ---- 1: a card changes nothing by being there

    static string Without(World w)
    {
        var node = JsonNode.Parse(SaveFormat.SaveWorld(w, "x"))!;
        // (All but the stories' own book, and the notice that there is something to decide.)
        var world = node["world"]!.AsObject();
        world["life"]!.AsObject().Remove("story");
        world.Remove("notices");
        return node.ToJsonString();
    }

    [Theory]
    [MemberData(nameof(SituationsTests.Kinds), MemberType = typeof(SituationsTests))]
    public void ACardChangesNothingByComingUp(string kind)
    {
        var w = SituationsTests.Set(kind, out var id);
        Director.StateOf(w);
        var before = Without(w);
        Assert.True(Director.Start(w, kind, id));
        Assert.Single(S(w).Open);
        Assert.Null(Soak.Difference(before, Without(w)));
    }

    [Fact]
    public void ANeighboursPurseIsStillTheirsWhateverTheNeighbourWhoFoundItDoes()
    {
        for (var day = 0; day < 20; day++)
        {
            var w = SituationsTests.Set("found_purse", out var id);
            foreach (var agent in w.Agents) agent.Role = agent.Id == "adele" ? "player" : "resident";
            w.Clock.Day += day;
            foreach (var item in w.Town!.Events) item.Day += day;
            (P(w, id).Traits.Diligence, P(w, id).Traits.Neatness) = (day % 3 * 0.45, day % 2 * 0.9);
            w.Life!.Minute = Math.Floor(Life.Now(w));
            var home = P(w, "adele").HouseholdId;
            var had = Marks(w, home);
            Assert.True(Director.Start(w, "found_purse", id));
            Assert.Equal(had, Marks(w, home));
            Assert.NotEqual("keep", S(w).Past[^1].Answer);
            foreach (var errand in S(w).Errands.ToList())
            {
                var view = new StoryView(w, Situations.Def("found_purse")!, P(w, id), P(w, "adele"), null, errand.What) { Id = errand.Id, Since = errand.Since };
                view.Def.Doing(errand.Key)!.Then(view);
                Assert.Equal(had, Marks(w, home));
            }
        }
    }

    // ---- 2 and 8: what was bought and not given goes back to the shop, once

    static readonly (string Kind, string Choice, double Price)[] BOUGHT = Situations.ALL.SelectMany((def) => def.Answers.Where((one) => one.Price > 0).Select((one) => (def.Id, one.Id, one.Price))).ToArray();

    public static IEnumerable<object[]> Ends() => BOUGHT.SelectMany((row) => new[] { "death", "moved", "buyer gone", "lapse", "overtaken", "nobody left", "who gone", "twice", "twice and broken", "no such house" }.Select((end) => new object[] { row.Kind, row.Choice, end }));

    [Theory]
    [MemberData(nameof(Ends))]
    public void WhatWasBoughtAndNotGivenIsPaidBackOnce(string kind, string choice, string end)
    {
        var w = Card(kind, out var me);
        // (Two at home, so that there is a purse to pay back into when one of them is gone.)
        var home = P(w, me).HouseholdId;
        Assert.True(w.Households.Single((one) => one.Id == home).MemberIds.Count >= 2);
        var (had, price, other) = (Marks(w, home), BOUGHT.Single((row) => row.Kind == kind && row.Choice == choice).Price, S(w).Open[0].Other!);
        Answer(w, choice);
        Assert.Equal(had - price, Marks(w, home));
        var errand = S(w).Errands.Single();
        // (Whoever dies leaves their own purse to somebody: only this one is looked at, and only the price.)
        double Now() => Marks(w, home);
        World Broken(Action<JsonObject> how, bool twice = false)
        {
            var node = JsonNode.Parse(SaveFormat.SaveWorld(w, "x"))!;
            var list = node["world"]!["life"]!["story"]!["errands"]!.AsArray();
            if (twice) list.Add(list[0]!.DeepClone());
            foreach (var row in list) how(row!.AsObject());
            return SaveFormat.LoadWorld(node.ToJsonString());
        }
        switch (end)
        {
            case "death": Passing.Die(w, P(w, other)); break;
            case "moved": w.Agents.RemoveAll((a) => a.Id == other); break;
            case "buyer gone": w.Agents.RemoveAll((a) => a.Id == me); w.Agents[0].Role = "player"; break;
            case "lapse": (errand.From, errand.Until) = (Life.Now(w) - 5, Life.Now(w) - 1); break;
            case "overtaken":
                errand.From = Life.Now(w) - 5;
                if (kind == "birthday") errand.Ref = $"{Math.Floor(w.Clock.Day) - 5}";
                else { var (a, b) = string.CompareOrdinal(me, other) < 0 ? (me, other) : (other, me); w.Life!.Bonds.RemoveAll((bond) => bond.A == a && bond.B == b); w.Life.Bonds.Add(new PairBond { A = a, B = b, Feud = "rivals" }); }
                break;
            case "nobody left": w = Broken((row) => row["other"] = null); break;
            case "who gone": w = Broken((row) => row["who"] = new JsonArray()); break;
            case "no such house": w = Broken((row) => row["at"] = null); break;
            case "twice": w = Broken((_) => { }, twice: true); Assert.Single(S(w).Errands); (S(w).Errands[0].From, S(w).Errands[0].Until) = (Life.Now(w) - 5, Life.Now(w) - 1); break;
            case "twice and broken": w = Broken((row) => row["other"] = null, twice: true); break;
        }
        SimLoop.Simulate(w, 2);
        Assert.Empty(S(w).Errands);
        output.WriteLine($"{had} -> {Now()}: {S(w).Past.LastOrDefault()?.Line} / {S(w).Past.LastOrDefault()?.Came}");
        Assert.Equal(had, Now());
        // And not again, on the next load.
        w = Copy(w);
        SimLoop.Simulate(w, 2);
        Assert.Equal(had, Now());
        foreach (var line in S(w).Past.SelectMany((row) => new[] { row.Line, row.Came })) Assert.DoesNotContain("had not decided", line ?? "");
    }

    [Fact]
    public void WhatWasNeverPaidForIsNotPaidBack()
    {
        foreach (var (kind, choice, price) in BOUGHT)
            foreach (var paid in new double?[] { null, 0, -8, 5000 })
            {
                var w = Card(kind, out var me);
                Answer(w, choice);
                var home = P(w, me).HouseholdId;
                var had = Marks(w, home);
                var node = JsonNode.Parse(SaveFormat.SaveWorld(w, "x"))!;
                var list = node["world"]!["life"]!["story"]!["errands"]!.AsArray();
                list.Add(list[0]!.DeepClone());
                foreach (var row in list) { if (paid is { } marks) row!["paid"] = marks; else row!.AsObject().Remove("paid"); row!["other"] = null; }
                w = SaveFormat.LoadWorld(node.ToJsonString());
                Assert.Empty(S(w).Errands);
                Assert.Equal(had + (paid > 0 ? price : 0), Marks(w, home));
            }
    }

    [Fact]
    public void WhatIsGivenIsNotPaidBack()
    {
        foreach (var (kind, choice, price) in BOUGHT)
        {
            var w = Card(kind, out var me);
            var home = P(w, me).HouseholdId;
            w.Economy = w.Economy with { Households = w.Economy.Households.Select((one) => one with { Employments = new() }).ToList() };
            Answer(w, choice);
            // (They may earn something meanwhile: it is the minute it is given in that is looked at.)
            var (last, given) = (Marks(w, home), Marks(w, home));
            SituationsTests.Until(w, 6, () => { (last, given) = (given, Marks(w, home)); return S(w).Errands.Count == 0; });
            Assert.True(S(w).Past.Single((row) => row.Kind == kind).Done, S(w).Past[^1].Line);
            Assert.True(given - last < price, $"{kind}: {last} -> {given}");
        }
    }

    // ---- 5 to 7

    [Fact]
    public void TheSavingsCardSaysWhatIsInThePurseNow()
    {
        var w = Card("savings", out var me);
        Assert.Contains("There are 160 marks", Director.Waiting(w)!.Cause);
        Assert.True(Link.SpendPurse(w, P(w, me), 40, P(w, me).HomeChunkId, "test"));
        Assert.Contains("There are 120 marks", Director.Waiting(w)!.Cause);
    }

    [Theory]
    [InlineData("feud")]
    [InlineData("gone")]
    public void TheThirdGuestIsLookedAtAgainBeforeSupperIsAsked(string how)
    {
        var w = Card("host", out var me);
        var last = S(w).Open[0].What!;
        if (how == "gone") w.Agents.RemoveAll((a) => a.Id == last);
        else
        {
            var (a, b) = string.CompareOrdinal(me, last) < 0 ? (me, last) : (last, me);
            w.Life!.Bonds.RemoveAll((bond) => bond.A == a && bond.B == b);
            w.Life.Bonds.Add(new PairBond { A = a, B = b, Feud = "rivals" });
        }
        var (ok, line) = Director.Answer(w, S(w).Open[0].Id, "supper");
        output.WriteLine(line);
        Assert.False(ok);
        Assert.DoesNotContain(w.Town!.Events, (item) => item.HostId == me);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatIsToldIsOfThisSupper(bool came)
    {
        var w = Card("host", out var me);
        Answer(w, "supper");
        var supper = w.Town!.Events.Single((item) => item.HostId == me);
        (supper.State, supper.Came) = ("over", came ? new() { me, "nia" } : new() { me });
        // Another one since, which went the other way.
        w.Town.Events.Add(new TownEvent { Id = "ev900", Kind = "supper", Title = "Another supper", Place = supper.Place, Venue = supper.Venue, Day = supper.Day + 1, Start = supper.Start, End = supper.End, HostId = me, State = "over", Came = came ? new() { me } : new() { me, "adele", "ren" } });
        var row = S(w).Later.Single();
        // (It is still on the calendar when it is told of.)
        Assert.True(row.Due < supper.EndsAt + 2 * 1440, $"{row.Due - supper.EndsAt:0}");
        row.Due = Life.Now(w);
        w.Clock.Minute = 12 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        row.Due = Life.Now(w) - 1;
        Director.Tick(w, true);
        var told = S(w).Past.Single((past) => past.Kind == "host").Came!;
        output.WriteLine(told);
        Assert.Contains(came ? "Nia came to Mira's supper" : "Nobody came to Mira's supper", told);
    }

    [Fact]
    public void TheShoppingIsCarriedHome()
    {
        var w = Card("old_neighbour", out var me);
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((one) => one with { Employments = new() }).ToList() };
        var (mira, nia) = (P(w, me), P(w, S(w).Open[0].Other!));
        foreach (var one in new[] { mira, nia }) (one.Action, one.Channels) = (null, null);
        (nia.X, nia.Z, nia.Story, mira.X, mira.Z, mira.Story) = (26, 9, 0, 22, 9, 0);
        Answer(w, "carry");
        SituationsTests.Until(w, 2, () => S(w).Errands.Count == 0);
        var past = S(w).Past.Single((row) => row.Kind == "old_neighbour");
        output.WriteLine($"{past.Line} ({nia.X:0.0},{nia.Z:0.0})");
        Assert.True(past.Done);
        Assert.Contains("home to Maple House", past.Line);
        Assert.Equal(nia.HomeChunkId, Layout.InsideClosedHouse(nia.X, nia.Z)?.Id);
        Assert.Equal(nia.HomeChunkId, Layout.InsideClosedHouse(mira.X, mira.Z)?.Id);
    }

    // ---- a goal at its turning

    [Fact]
    public void AGoalAtItsTurningWaitsAndSaysSo()
    {
        var w = GoalForksTests.AtATurning(out var me);
        var card = Director.Waiting(w)!;
        Assert.Equal("goal", card.Kind);
        Assert.Contains("nothing is decided", card.By);
        SituationsTests.Until(w, 6, () => false);
        Assert.Equal(card.Id, Director.Waiting(w)!.Id);
        Assert.Null(P(w, me).Life!.Goals!.Held.Single((held) => held.Key == P(w, me).Life!.Goals!.Now).Path);
        Assert.True(Director.Answer(w, card.Id, "b").Ok);
        Assert.Equal("b", P(w, me).Life!.Goals!.Held.Single((held) => held.Key == P(w, me).Life!.Goals!.Now).Path);
    }

    // ---- 4: a talk that does not come about

    static World Three(out Agent a, out Agent b, out Agent c)
    {
        var w = Worlds.CreateLane(3);
        Life.Ensure(w);
        foreach (var agent in w.Agents) (agent.Role, agent.Action, agent.Channels, agent.Needs.Hunger, agent.Needs.Energy) = (agent.Id == "mira" ? "player" : "resident", null, null, 80, 80);
        (a, b, c) = (P(w, "nia"), P(w, "adele"), P(w, "ren"));
        foreach (var (one, x, z) in new[] { (a, 22.0, 9.0), (b, 25.5, 9.0), (c, 24.0, 11.5) }) (one.X, one.Z, one.Story) = (x, z, 0);
        return w;
    }

    [Fact]
    public void NobodyIsSentWalkingInTheMiddleOfATalk()
    {
        // (In each other's arms, and a third has joined. House lane 2102: thirty-seven walks to one spot, put by while he talked and walked one after the other when he had done.)
        var w = Three(out var a, out var b, out var c);
        SocialModel.FormGroup(w, new List<string> { a.Id, b.Id, c.Id }, "stand", "chat", a.Id, b.Id, 30);
        foreach (var (one, two) in new[] { (a, b), (b, c), (c, a) })
        {
            one.Action = new Hearth.Core.Sim.Action { Type = "talk", PartnerId = two.Id, Remaining = 30, Stage = "touch", StageTime = Life.Now(w), Label = "hug" };
            Channels.EnsureChannels(one);
        }
        for (var i = 0; i < 30; i++) Actions.ApplyGroupShift(w);
        foreach (var one in new[] { a, b, c }) Assert.Empty(one.Channels!.Paused);
    }

    [Fact]
    public void TwoWhoGaveUpOnATalkDoNotBeginItAgainForTwoHours()
    {
        var w = Three(out var a, out var b, out var c);
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((one) => one with { Employments = new() }).ToList() };
        w.Clock.Minute = 14 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        var item = Happenings.HostGathering(w, "mira", "gathering", "An afternoon out", w.Clock.Day, 13 * 60, 19 * 60, "cinder-green", new[] { a.Id, b.Id })!;
        (item.State, item.X, item.Z) = ("on", 24, 9);
        SocialModel.Nudge(w, a.Id, b.Id, ("friendship", 60), ("familiarity", 60));
        SocialModel.Nudge(w, b.Id, a.Id, ("friendship", 60), ("familiarity", 60));
        // Walking to each other, and getting nowhere.
        foreach (var (one, two) in new[] { (a, b), (b, a) })
            one.Action = new Hearth.Core.Sim.Action { Type = "go", Next = new Followup { Type = "talk", PartnerId = two.Id }, Waypoints = new() { new Waypoint { X = 23.7, Z = 9 } } };
        a.Life!.Walk = new WalkWatch { Key = b.Id, X = a.X, Z = a.Z, Left = 2, Round = 2, Pressed = Headway.PATIENCE, Slipped = true };
        Headway.Tick(w);
        var gave = Life.Now(w);
        var together = 0.0;
        w.Clock.TimeScale = Time.PACE_SCALE[2];
        while (Life.Now(w) < gave + 115)
        {
            // (Side by side at the same thing all the while, with nobody else to turn to.)
            foreach (var (one, x) in new[] { (a, 23.0), (b, 24.6) })
            {
                if (one.Action?.Type != "linger") (one.X, one.Z, one.Story, one.Channels, one.Action) = (x, 9, 0, null, new Hearth.Core.Sim.Action { Type = "linger", EventId = item.Id, Remaining = 60, Clip = "idle", Label = item.Title });
                (one.SocialCooldown, one.ThinkAt, one.Needs.Hunger, one.Needs.Energy) = (0, Life.Now(w) + 60, 80, 80);
            }
            foreach (var other in w.Agents.Where((one) => one != a && one != b)) (other.X, other.Z, other.Action, other.Channels, other.ThinkAt) = (-20, -14, null, null, Life.Now(w) + 60);
            SimLoop.Simulate(w, 0.5);
            if (SocialModel.GroupOf(w, a.Id) is { } group && group.MemberIds.Contains(b.Id)) together++;
        }
        Assert.Equal(0, together);
    }
}
