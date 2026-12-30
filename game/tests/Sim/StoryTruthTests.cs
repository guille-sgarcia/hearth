using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// What a story says has happened has happened: whoever pays has paid, what is settled is not settled again, nobody is
/// told of a thing that went otherwise, and what cannot be finished is said not to be.
/// </summary>
[Collection("Walk field")]
public class StoryTruthTests
{
    readonly ITestOutputHelper output;
    public StoryTruthTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static double Purse(World w, string id) => w.Economy.Households.Single((h) => h.Id == P(w, id).HouseholdId).Marks;
    static double Owed(World w, string id) => w.Economy.Households.Single((h) => h.Id == P(w, id).HouseholdId).Arrears;
    static double All(World w) => w.Economy.Households.Sum((h) => h.Marks);

    static World Card(string kind, out string id)
    {
        var w = SituationsTests.Set(kind, out id);
        Assert.True(Director.Start(w, kind, id));
        return w;
    }

    static (bool Ok, string Line) Answer(World w, string choice) => Director.Answer(w, w.Life!.Story!.Open[0].Id, choice);
    static StoryPast Last(World w) => w.Life!.Story!.Past[^1];

    /// <summary>What was set going, on its day, with nobody else's affairs in between.</summary>
    static string Comes(World w)
    {
        var id = Last(w).Id;
        var row = w.Life!.Story!.Later.Single((one) => one.Id == id);
        row.Due = (Math.Floor(w.Clock.Day) + 1) * 1440 + 11 * 60;
        SituationsTests.Until(w, 4, () => !w.Life!.Story!.Later.Contains(row));
        SituationsTests.Until(w, 4, () => w.Life!.Story!.Errands.Count == 0);
        return w.Life!.Story!.Past.Single((one) => one.Id == id).Came!;
    }

    // ---- marks

    /// <summary>Every answer, errand and result of every situation, called one after another: the marks on the lane are the marks there were.</summary>
    [Fact]
    public void WhoeverPaysHasPaidAndNothingComesOfNothing()
    {
        // (Out of the lane: across the water, or to the rent agent. Into it: the shop, by name.)
        var leaves = new Dictionary<string, double> { ["relative/money"] = -15, ["rent/pay"] = -14 };
        var moved = 0;
        foreach (var def in Situations.ALL)
        {
            var start = Card(def.Id, out var id);
            var ask = start.Life!.Story!.Open[0];
            foreach (var answer in def.Answers.Where((one) => one.Id is not ("settled" or "again")))
            {
                var w = Copy(start);
                StoryView View() => new(w, def, P(w, ask.Me), ask.Other == null ? null : P(w, ask.Other), ask.Third == null ? null : P(w, ask.Third), ask.What) { Id = ask.Id, Since = ask.Since, Ref = ask.Ref };
                if (answer.If?.Invoke(View()) == false) continue;
                var before = All(w);
                var mirrored = w.Agents.Where((agent) => Purse(w, agent.Id) == agent.Money).Select((agent) => agent.Id).ToList();
                var shop = 0.0;
                void Same(string what, string line)
                {
                    var by = All(w) - before;
                    if (Math.Abs(by) > 0.01 || line.Contains(" marks")) moved++;
                    var allowed = leaves.TryGetValue($"{def.Id}/{answer.Id}", out var out_) ? out_ : 0;
                    if (line.Contains("the shop for ")) shop = by;
                    allowed += shop;
                    Assert.True(Math.Abs(by - allowed) < 0.01 || Math.Abs(by) < 0.01, $"{def.Id}/{answer.Id} {what}: {by:+0;-0} marks out of nowhere. {line}");
                    foreach (var one in mirrored) Assert.Equal(Purse(w, one), P(w, one).Money);
                }
                Same("answered", answer.Do(View()));
                for (var key = answer.Goes; key != null;)
                {
                    var line = def.Doing(key)!.Then(View());
                    Same(key, line);
                    var next = w.Life!.Story!.Errands.LastOrDefault()?.Key;
                    w.Life.Story.Errands.Clear();
                    key = next;
                }
                if (answer.Later == null) continue;
                Same("later", answer.Later(View()));
                foreach (var errand in w.Life!.Story!.Errands.ToList()) Same(errand.Key, def.Doing(errand.Key)!.Then(View()));
            }
        }
        Assert.True(moved >= 8, $"{moved}");
    }

    [Fact]
    public void HalfForgivenIsHalfOwed()
    {
        for (var day = 12; day < 40; day++)
        {
            var w = Card("rent", out _);
            w.Life!.Story!.Open[0].Since = day * 1440;
            var line = Answer(w, "talk").Line;
            Assert.Equal(line.Contains("half of it") ? 7 : 14, Owed(w, "mira"));
            Assert.Contains(line.Contains("half of it") ? "7 marks" : "14 marks", line);
            Assert.Equal(40, Purse(w, "mira"));
        }
        var paid = Card("rent", out _);
        Assert.True(Answer(paid, "pay").Ok);
        Assert.Equal((26, 0), (Purse(paid, "mira"), Owed(paid, "mira")));
    }

    // ---- what has moved on

    [Fact]
    public void ACardSettledSomeOtherWaySaysSoAndGivesNothing()
    {
        // The rent is paid while the letter lies there.
        var w = Card("rent", out _);
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Arrears = 0 }).ToList() };
        var before = All(w);
        var (ok, line) = Answer(w, "talk");
        Assert.False(ok);
        Assert.Contains("paid up", line);
        Assert.Equal(before, All(w));
        Assert.Null(Director.Waiting(w));
        Assert.Equal(("", line), (Last(w).Answer, Last(w).Line));
        Assert.Empty(w.Life!.Story!.Later);

        // The promise is kept, the record player mended, the two at odds are not, the post is another, the couple has parted, the storm is over.
        foreach (var (kind, choice, change) in new (string, string, Action<World>)[]
        {
            ("promise", "keep", (x) => x.Life!.Promises.Clear()),
            ("mend_theirs", "mend", (x) => x.Life!.Works!.Broken.Remove("birch-stereo")),
            ("peacemaker", "table", (x) => Life.BondOf(x, "adele", "nia")!.Feud = ""),
            ("poach", "take", (x) => Careers.TakeOn(x, P(x, "mira"), "ferry")),
            ("jealous", "supper", (x) => Life.BondOf(x, "nia", "soren")!.Romance = "ex"),
            ("ex", "meet", (x) => Life.BondOf(x, "nia", "ren")!.Romance = ""),
            ("storm", "in", (x) => { var door = Commute.HomeDoor(P(x, "adele")); (P(x, "adele").X, P(x, "adele").Z) = (door.X, door.Z); }),
            ("loan", "lend", (x) => x.Economy = x.Economy with { Households = x.Economy.Households.Select((h) => h with { Marks = h.Marks + 90 }).ToList() }),
            ("borrowed_arms", "take", (x) => { var little = x.Life!.Family!.Infants[0]; (little.StaysWith, little.StaysUntil) = ("adele", Life.Now(x) + 900); }),
            ("chores", "wash", (x) => x.Life!.Tidy["ash"] = 95),
        })
        {
            var world = Card(kind, out _);
            change(world);
            var said = Answer(world, choice);
            Assert.False(said.Ok, $"{kind}: {said.Line}");
            Assert.True(said.Line.Length > 20, said.Line);
            Assert.Empty(world.Life!.Story!.Errands);
            Assert.Empty(world.Life.Story.Later);
            output.WriteLine($"{kind}: {said.Line}.");
            // And left alone, the card goes by itself.
            var alone = Card(kind, out _);
            change(alone);
            SimLoop.Simulate(alone, 2);
            Assert.True(Director.Waiting(alone) == null, $"{kind} still waits");
        }
    }

    [Fact]
    public void WhatComesOfItGoesByHowThingsStandThen()
    {
        // They changed jobs after saying no to another: nobody has heard that they stayed.
        var w = Card("poach", out _);
        Assert.True(Answer(w, "stay").Ok);
        Careers.TakeOn(w, P(w, "mira"), "ferry");
        Assert.DoesNotContain("and stayed", Comes(w));
        Assert.Contains("is not there any more", Last(w).Came);
        // The marks lent are not there to be paid back, and are not.
        for (var tries = 0; tries < 6; tries++)
        {
            var loan = Card("loan", out _);
            P(loan, "nia").Traits.Diligence = 0.95;
            loan.Life!.Story!.Open[0].Since += tries;
            Assert.True(Answer(loan, "lend").Ok);
            SituationsTests.Until(loan, 2, () => loan.Life!.Story!.Errands.Count == 0);
            if (loan.Life!.Story!.Later.All((one) => one.Id != Last(loan).Id)) continue;
            loan.Economy = loan.Economy with { Households = loan.Economy.Households.Select((h) => h.Id == P(loan, "nia").HouseholdId ? h with { Marks = 0, Envelopes = Hearth.Core.Economy.Money.Allocate(0, h.BudgetShares), Employments = new() } : h).ToList() };
            var mira = Purse(loan, "mira");
            var came = Comes(loan);
            Assert.DoesNotContain("brought", came);
            Assert.True(Purse(loan, "mira") <= mira + 200);
        }
    }

    [Fact]
    public void ToBedMeansOutOfTheShift()
    {
        var w = SituationsTests.Set("illness", out var id);
        while (!Town.WorkDay(Careers.JobNow(w, id)!.CareerId, w.Clock.Day)) w.Clock.Day++;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        var mira = P(w, id);
        Actions.AttendWork(w, mira, Careers.JobNow(w, id)!.WorkplaceId, "attend");
        var site = Workplaces.WORK_SITES.First((one) => one.CareerId == Careers.JobNow(w, id)!.CareerId);
        (mira.X, mira.Z, mira.Action, mira.Channels) = (site.UseX, site.UseZ, null, null);
        Actions.AttendWork(w, mira, site.Id, "attend");
        Assert.Equal("shift", mira.Action?.Type);
        Assert.True(Director.Start(w, "illness", id));
        Assert.Contains("gone to bed", Answer(w, "bed").Line);
        Assert.NotEqual("shift", mira.Action?.Type);
        Assert.Equal(w.Clock.Day, mira.Life!.OffDay);
        SituationsTests.Until(w, 0.3, () => mira.Action is { Verb: "sleep" });
        Assert.Equal("sleep", mira.Action?.Verb);
    }

    // ---- no story just stops

    [Fact]
    public void WhenSomebodyDiesOrLeavesItIsSaidToStopThere()
    {
        foreach (var stage in new[] { "open", "errand", "later" })
        {
            var w = Card("loan", out _);
            if (stage != "open") Assert.True(Answer(w, stage == "errand" ? "lend" : "no").Ok);
            var id = w.Life!.Story!.Past.LastOrDefault()?.Id;
            Passing.Die(w, P(w, "nia"));
            w = Copy(w);
            SimLoop.Simulate(w, 2);
            var story = w.Life!.Story!;
            Assert.True(story.Open.Count + story.Errands.Count + story.Later.Count == 0, stage);
            Assert.Contains(w.Life.Log, (entry) => entry.Text.Contains("Nia died with something still open between them and Mira"));
            if (id != null) Assert.Contains("Nia died", story.Past.Single((row) => row.Id == id).Came);
            Assert.Contains(P(w, "mira").Memory, (memory) => memory.Text.Contains("the end of it with Nia"));
        }
    }

    [Fact]
    public void AnErrandNotDoneIsSaidNotToHaveBeen()
    {
        var w = Card("loan", out _);
        Assert.True(Answer(w, "lend").Ok);
        // The player keeps her at home, and Nia goes nowhere near.
        var errand = w.Life!.Story!.Errands.Single();
        errand.Until = Life.Now(w) + 5;
        var before = (Purse(w, "mira"), Purse(w, "nia"));
        SimLoop.Simulate(w, 12);
        Assert.Empty(w.Life.Story.Errands);
        Assert.False(Last(w).Done);
        Assert.Contains("came home again", Last(w).Line);
        Assert.Equal(before, (Purse(w, "mira"), Purse(w, "nia")));
        Assert.Empty(w.Life.Story.Later);
    }

    // ---- who is not to be asked

    [Fact]
    public void NobodyIsAskedAsleepAtWorkAtAWeddingOrInTheHouseOfANewborn()
    {
        bool Comes(Action<World> how)
        {
            var w = SituationsTests.Set("late_lamp", out _);
            how(w);
            Director.StateOf(w).NextOwn = Life.Now(w);
            for (var i = 0; i < 40 && w.Life!.Story!.Open.Count == 0; i++) { how(w); SimLoop.Simulate(w, 1); }
            return w.Life!.Story!.Open.Count > 0;
        }
        Assert.True(Comes((w) => { foreach (var one in w.Agents.Where((a) => a.HouseholdId == "ash")) (one.Action, one.Channels) = (null, null); }));
        Assert.False(Comes((w) =>
        {
            foreach (var one in w.Agents.Where((a) => a.HouseholdId == "ash" && a.Action?.Verb != "sleep")) { (one.Channels, one.Action) = (null, new Hearth.Core.Sim.Action { Type = "use", ObjectId = "ash-bed", Verb = "sleep", Clip = "sleep", Remaining = 900, UntilRested = false, Stage = "hold", StageTime = 0, Label = "Sleep" }); Channels.EnsureChannels(one); }
        }));
        Assert.False(Comes((w) => { if (w.Life!.Family!.People.All((p) => p.Name != "Pip Ellison")) w.Life.Family.People.Add(new TreePerson { Id = "pip", Name = "Pip Ellison", Born = w.Clock.Day, Parents = { "mira" } }); }));
        Assert.False(Comes((w) =>
        {
            foreach (var one in w.Agents.Where((a) => a.HouseholdId == "ash")) (one.Action, one.Channels) = (null, null);
            if (w.Town!.Events.All((e) => e.Kind != "wedding")) w.Town.Events.Add(new TownEvent { Id = "ev-w", Kind = "wedding", Title = "A wedding", Venue = "cinder-green", X = 35, Z = 17, Day = w.Clock.Day, Start = 600, End = 1400, State = "on", HostId = "adele", Invited = w.Agents.Select((a) => a.Id).ToList() });
        }));
    }

    // ---- work

    [Fact]
    public void WhatComesBackFromWorkIsWhatHappened()
    {
        var checkedBoth = 0;
        foreach (var (id, choice, good, bad) in new[]
        {
            ("clinic.splinter", "Ask the splinter", "six fingers", "it did have a name"),
            ("dye-works.own colour", "See what they can do", "front window", "waistcoat"),
            ("stall-keeper.cheese", "Sell it as a rarity", "four more", "another dog"),
            ("print-shop.misprint", "Say nothing", "{B} knew".Replace("{B}", "Lorne"), "Harvest Marker is what everyone calls it"),
            ("orchard.graft", "Do the cut", "mouse's ear", "did not take"),
        })
        {
            var (won, lost) = (0, 0);
            for (var seed = 1; seed <= 40 && (won == 0 || lost == 0); seed++)
            {
                var career = id[..id.IndexOf('.')];
                var w = WorkTradesTests.At(career, seed);
                var me = P(w, "mira");
                (me.Life!.Work!.Ask, me.Life.Work.AskUntil) = (id, Life.Now(w) + 60);
                var ask = WorkMoments.Of(w, me)!;
                Assert.True(WorkMoments.Take(w, me, ask.First.Label.StartsWith(choice, StringComparison.Ordinal)).Ok);
                var row = w.Life!.Story!.Later.Single();
                var well = row.Well!.Value;
                w = Copy(w);
                me = P(w, "mira");
                WorkMoments.Return(w, me, id, w.Life!.Story!.Later.Single().Answer, w.Life.Story.Later.Single().Well);
                var said = w.Life.Log[^1].Text;
                Assert.Contains(well ? good : bad, said);
                Assert.DoesNotContain(well ? bad : good, said);
                if (well) won++; else lost++;
            }
            Assert.True(won > 0 && lost > 0, $"{id}: {won} {lost}");
            checkedBoth++;
        }
        Assert.Equal(5, checkedBoth);
        // From a save that did not write it down, nothing is said, rather than the wrong thing.
        var old = WorkTradesTests.At("clinic");
        var before = old.Life!.Log.Count;
        WorkMoments.Return(old, P(old, "mira"), "clinic.splinter", "first", null);
        Assert.Equal(before, old.Life.Log.Count);
    }

    [Fact]
    public void NeitherAnswerIsTheGoodOneAndTheOrderSaysNothing()
    {
        var sums = new Dictionary<bool, (double Boss, double Crew, int Echo, double Ease)>();
        var better = 0;
        var turned = 0;
        var moments = WorkMoments.OfTrades().ToList();
        foreach (var moment in moments)
        {
            var score = new Dictionary<bool, double>();
            foreach (var first in new[] { true, false })
            {
                double boss = 0, crew = 0, rest = 0, echo = 0;
                const int SEEDS = 6;
                for (var seed = 1; seed <= SEEDS; seed++)
                {
                    var w = WorkTradesTests.At(moment.CareerId, seed * 7);
                    var me = P(w, "mira");
                    var (b0, c0, e0) = (me.Life!.Work!.Boss, me.Life.Work.Crew, me.Needs.Energy);
                    (me.Life.Work.Ask, me.Life.Work.AskUntil) = (moment.Id, Life.Now(w) + 60);
                    if (WorkMoments.Of(w, me)!.First.Label != moment.Answers[0]) turned++;
                    WorkMoments.Take(w, me, (WorkMoments.Of(w, me)!.First.Label == moment.Answers[0]) == first);
                    if (w.Life!.Story!.Later.SingleOrDefault() is { } row) { echo++; WorkMoments.Return(w, me, moment.Id, row.Answer, row.Well); }
                    boss += (me.Life.Work.Boss - b0) / SEEDS; crew += (me.Life.Work.Crew - c0) / SEEDS; rest += (me.Needs.Energy - e0) / SEEDS;
                }
                Assert.True(echo > 0, $"{moment.Id}: nothing ever comes of \"{moment.Answers[first ? 0 : 1]}\"");
                var had = sums.TryGetValue(first, out var sum) ? sum : default;
                sums[first] = (had.Boss + boss, had.Crew + crew, had.Echo + (echo > 0 ? 1 : 0), had.Ease + rest);
                score[first] = boss + crew + rest * 0.4;
            }
            if (score[true] > score[false]) better++;
        }
        output.WriteLine($"first {sums[true]}; second {sums[false]}; the first is the better of the two in {better} of {moments.Count}; put second {turned} times in {moments.Count * 12}");
        // (What the bold answer wins over the careful one, it costs in rest.)
        Assert.InRange((sums[true].Boss + sums[true].Crew + sums[true].Ease * 0.4) / (sums[false].Boss + sums[false].Crew + sums[false].Ease * 0.4), 0.8, 1.25);
        Assert.InRange(better, moments.Count * 0.35, moments.Count * 0.65);
        Assert.InRange(turned, moments.Count * 12 * 0.35, moments.Count * 12 * 0.65);
    }
}
