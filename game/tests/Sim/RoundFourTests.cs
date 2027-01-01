using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>What the critic's look at the third round found (e51480af): each of these failed before its fix.</summary>
public class RoundFourTests(ITestOutputHelper output)
{
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static StoryState S(World w) => w.Life!.Story!;

    static World Card(string kind, out string me)
    {
        var w = SituationsTests.Set(kind, out me);
        Assert.True(Director.Start(w, kind, me), kind);
        return w;
    }

    static void Answer(World w, string choice) => Assert.True(Director.Answer(w, S(w).Open[0].Id, choice).Ok, choice);

    static void Fed(World w)
    {
        foreach (var agent in w.Agents) (agent.Needs.Hunger, agent.Needs.Energy) = (Math.Max(agent.Needs.Hunger, 60), Math.Max(agent.Needs.Energy, 55));
    }

    /// <summary>On until this is so, a step at a time; false when it is not within so many minutes.</summary>
    static bool Till(World w, double minutes, Func<bool> so, System.Action? each = null)
    {
        w.Clock.TimeScale = Time.PACE_SCALE[1];
        for (var end = Life.Now(w) + minutes; Life.Now(w) < end;)
        {
            if (so()) return true;
            Fed(w);
            SimLoop.Simulate(w, 0.1);
            each?.Invoke();
        }
        return so();
    }

    /// <summary>Nobody has work to be at: whoever is wanted can be had.</summary>
    static void Holiday(World w)
    {
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((home) => home with { Employments = new() }).ToList() };
        foreach (var agent in w.Agents) if (agent.Action?.Type is "shift" or "go") (agent.Action, agent.Channels) = (null, null);
    }

    static double Off(Agent a, double x, double z) => Math.Abs(a.X - x) + Math.Abs(a.Z - z);

    // ---- 1: the player's order comes first

    [Fact]
    public void AnOrderGivenRightAfterAnAnswerIsCarriedOutBeforeTheErrand()
    {
        var w = Card("loan", out _);
        Holiday(w);
        var (mira, nia) = (P(w, "mira"), P(w, "nia"));
        (mira.X, mira.Z, mira.Story, nia.X, nia.Z, nia.Story) = (24, 8, 0, 32, 16, 0);
        Answer(w, "lend");
        Assert.True(Actions.QueueWalk(w, mira, 10, 10).Ok);
        Assert.True(Till(w, 60, () => Off(mira, 10, 10) < 1.5, () => Assert.DoesNotContain(Channels.RunningActivities(mira), (action) => action.Next?.Label?.StartsWith("Taking") == true)), $"{mira.X:0.0},{mira.Z:0.0} {mira.Action?.Next?.Label}");
        // It waited, and is done afterwards.
        Assert.Single(S(w).Errands);
        Assert.True(Till(w, 1900, () => S(w).Errands.Count == 0));
        output.WriteLine(S(w).Past[^1].Line);
        Assert.True(S(w).Past[^1].Done);
    }

    [Fact]
    public void WhatWasPlannedForTheEveningDoesNotTakeThemOffWhatTheyWereToldToDo()
    {
        var w = Card("late_lamp", out _);
        Answer(w, "knock");
        var errand = S(w).Errands.Single();
        errand.From = Life.Now(w) + 5;
        var mira = P(w, "mira");
        (mira.X, mira.Z, mira.Story) = (24, 8, 0);
        Till(w, 4, () => false);
        Assert.True(Actions.QueueWalk(w, mira, -6, 10).Ok);
        Assert.True(Actions.QueueWalk(w, mira, 10, 10).Ok);
        Assert.True(Till(w, 120, () => Off(mira, 10, 10) < 1.5, () => Assert.True(Channels.RunningActivities(mira).All((action) => action.Next?.Label != errand.Label))), $"{mira.X:0.0},{mira.Z:0.0} {mira.Action?.Next?.Label}");
    }

    [Fact]
    public void SomebodyComingWithAnErrandDoesNotBreakIntoAnOrder()
    {
        // (A neighbour comes to talk to the player's person, who has been told to sit.)
        var w = Card("loan", out _);
        Holiday(w);
        Answer(w, "lend");
        var (mira, nia) = (P(w, "mira"), P(w, "nia"));
        (mira.Role, nia.Role) = ("resident", "player");
        var bench = w.Objects.First((o) => o.Id == "green-bench");
        (nia.X, nia.Z, nia.Story, mira.X, mira.Z, mira.Story) = (bench.UseX, bench.UseZ, 0, bench.UseX + 5, bench.UseZ, 0);
        Assert.True(Actions.QueueUse(w, nia, bench.Id, "sit").Ok);
        Assert.True(Till(w, 5, () => nia.Action?.Type == "use"));
        var order = nia.Action;
        Till(w, 15, () => nia.Action?.Type != "use" || nia.Action.Stage == "exit", () => { if (nia.Action?.Type != "use") Assert.Null(S(w).Errands.SingleOrDefault()?.Met); });
        Assert.True(S(w).Errands.Count == 1 && S(w).Errands[0].Met == null || nia.Action?.ObjectId != bench.Id);
        Assert.Same(order, nia.Action);
    }

    // ---- 2: no answer is not a yes

    /// <summary>What nobody settles for the player: money, work, who lives where, and who is what to whom.</summary>
    static string Big(World w, string household)
    {
        var home = w.Economy.Households.Single((one) => one.Id == household);
        var ours = w.Agents.Where((a) => a.HouseholdId == household).Select((a) => a.Id).OrderBy((id) => id, StringComparer.Ordinal).ToList();
        return $"{home.Marks} owing {home.Arrears}; {string.Join(",", home.Employments.Select((job) => job.CharacterId + job.CareerId + job.StepIndex))}; lives {string.Join(",", ours)}; little {string.Join(",", w.Life!.Family!.Infants.Where((one) => one.HouseholdId == household).Select((one) => one.Id + one.StaysWith))}; "
            + string.Join(",", w.Life.Bonds.Where((bond) => ours.Contains(bond.A) || ours.Contains(bond.B)).Select((bond) => $"{bond.A}{bond.B}{bond.Romance}{bond.Union}{bond.Feud}"))
            + "; " + string.Join(",", w.Life.Family.Keepsakes.Where((thing) => ours.Contains(thing.Holder)).Select((thing) => thing.What + thing.Holder));
    }

    [Theory]
    [MemberData(nameof(SituationsTests.Kinds), MemberType = typeof(SituationsTests))]
    public void ACardNobodyAnswersDoesNothing(string kind)
    {
        var w = SituationsTests.Set(kind, out var id);
        var home = P(w, id).HouseholdId;
        var was = Big(w, home);
        Assert.True(Director.Start(w, kind, id));
        var card = Director.Waiting(w)!;
        Assert.Contains(Situations.Def(kind)!.Else, card.By);
        var ask = S(w).Open[0];
        // (Its time is up, with what it came of still so.)
        ask.Until = Life.Now(w) - 1;
        (S(w).NextAt, S(w).NextOwn) = (1e12, 1e12);
        Director.Tick(w, false);
        var past = S(w).Past.Single((row) => row.Id == ask.Id);
        output.WriteLine($"{card.By}. {past.Line}.");
        Assert.Equal((Director.NONE, 0, 0, 0), (past.Answer, S(w).Open.Count, S(w).Errands.Count, S(w).Later.Count));
        Assert.Equal(was, Big(w, home));
        Assert.Equal(Director.NONE, S(Copy(w)).Past[^1].Answer);
    }

    [Theory]
    [MemberData(nameof(SituationsTests.Kinds), MemberType = typeof(SituationsTests))]
    public void ANeighboursCardTakesNothingFromThePlayersHouseholdUnasked(string kind)
    {
        var set = SituationsTests.Set(kind, out var id);
        var def = Situations.Def(kind)!;
        if (def.Find(new StoryView(set, def, P(set, id), null, null, null)) is not { } at) return;
        foreach (var whose in new[] { at.Other, at.Third }.Where((one) => one != null && one.HouseholdId != P(set, id).HouseholdId && Grown.Is(one)).Select((one) => one!.Id))
            foreach (var answer in def.Answers)
            {
                var w = Copy(set);
                foreach (var agent in w.Agents) agent.Role = agent.Id == whose ? "player" : "resident";
                var home = P(w, whose).HouseholdId;
                // (Enough to be asked for.)
                w.Economy = w.Economy with { Households = w.Economy.Households.Select((one) => one.Id == home ? one with { Marks = Math.Max(one.Marks, 60) } : one).ToList() };
                var view = new StoryView(w, def, P(w, id), at.Other == null ? null : P(w, at.Other.Id), at.Third == null ? null : P(w, at.Third.Id), at.What) { Ref = at.Ref, Id = "s1", Since = Life.Now(w) };
                if (answer.If?.Invoke(view) == false || answer.Asks) continue;
                string Theirs() { var all = Big(w, home); return all[all.IndexOf(';')..]; }
                double Marks() => w.Economy.Households.Single((one) => one.Id == home).Marks;
                var (was, marks) = (Theirs(), Marks());
                void Same(string what, string line)
                {
                    Assert.True(Marks() >= marks, $"{kind}/{answer.Id} {what}: took {marks - Marks()} marks. {line}");
                    // (A quarrel made up between them is no loss to them.)
                    Assert.True(Theirs() == was || kind is "peacemaker" or "old_row", $"{kind}/{answer.Id} {what}: {was} -> {Theirs()}. {line}");
                }
                Same("answered", answer.Do(view).Line);
                for (var key = answer.Goes; key != null;)
                {
                    Same(key, def.Doing(key)!.Then(view).Line);
                    key = S(w).Errands.LastOrDefault()?.Key;
                    S(w).Errands.Clear();
                }
                if (answer.Later == null) continue;
                Same("later", answer.Later(view));
                foreach (var errand in S(w).Errands.ToList()) Same(errand.Key, def.Doing(errand.Key)!.Then(view).Line);
            }
    }

    [Fact]
    public void ANeighbourLeftToThemselvesPicksNothingThatIsThePlayersToGive()
    {
        foreach (var (kind, answer) in Situations.ALL.SelectMany((def) => def.Answers.Where((one) => one.Asks).Select((one) => (def.Id, one.Id))))
        {
            var w = SituationsTests.Set(kind, out var id);
            var def = Situations.Def(kind)!;
            var at = def.Find(new StoryView(w, def, P(w, id), null, null, null))!;
            foreach (var agent in w.Agents) agent.Role = agent == at.Other ? "player" : "resident";
            for (var day = 0; day < 30; day++)
            {
                w.Clock.Day++;
                Assert.NotEqual(answer, Director.ByNature(new StoryView(w, def, P(w, id), at.Other, at.Third, at.What) { Ref = at.Ref })?.Id);
            }
        }
    }

    // ---- 3: a birthday is a birthday all day

    /// <summary>Nia turns fifty two days on, at this hour.</summary>
    static World Birthday(double hour)
    {
        var w = SituationsTests.Set("birthday", out _);
        var nia = P(w, "nia");
        var pace = Lifespan.PaceOf(w, 49);
        nia.AgeYears = 50 - ((Math.Floor(w.Clock.Day) + 2) * 1440 + hour * 60 - Life.Now(w)) / 1440 * pace;
        Holiday(w);
        Assert.True(Director.Start(w, "birthday", "mira"));
        return w;
    }

    [Theory]
    [InlineData("gift", 21.6)]
    [InlineData("cake", 21.6)]
    [InlineData("gift", 3)]
    [InlineData("cake", 12)]
    public void ABirthdayPresentIsGivenWhateverHourTheyWereBornAt(string choice, double hour)
    {
        var w = Birthday(hour);
        var day = Math.Floor(w.Clock.Day);
        Answer(w, choice);
        SituationsTests.Until(w, 6, () => S(w).Errands.Count == 0);
        output.WriteLine($"day {w.Clock.Day - day:0} {Time.FormatClock(w.Clock.Minute)}: {S(w).Past[^1].Line}");
        Assert.True(S(w).Past.Single((row) => row.Kind == "birthday").Done, S(w).Past[^1].Line);
        Assert.Equal(day + 2, Math.Floor(w.Clock.Day));
    }

    [Fact]
    public void APresentThatCouldNotBeGivenIsPaidBack()
    {
        var w = Birthday(12);
        double Marks() => w.Economy.Households.Single((home) => home.Id == "ash").Marks;
        var marks = Marks();
        Answer(w, "gift");
        Assert.Equal(marks - 8, Marks());
        // (She stops growing older, and has no birthday after all; or is never to be had, and the days run out.)
        foreach (var never in new[] { false, true })
        {
            var one = Copy(w);
            var errand = S(one).Errands.Single();
            var def = Situations.Def("birthday")!;
            var view = new StoryView(one, def, P(one, "mira"), P(one, "nia"), null, "50") { Id = errand.Id, Since = errand.Since, Ref = errand.Ref };
            if (never) (errand.From, errand.Until) = (Life.Now(one) - 2, Life.Now(one) - 1);
            else
            {
                P(one, "nia").AgeYears = 41;
                Assert.False(def.Doing("gift")!.Then(view).Done);
                (errand.From, errand.Met) = (Life.Now(one) - 60, Life.Now(one) - 50);
            }
            SimLoop.Simulate(one, 2);
            Assert.False(S(one).Past[^1].Done);
            Assert.Equal(marks, one.Economy.Households.Single((home) => home.Id == "ash").Marks);
        }
    }

    // ---- 6: what it came of is asked again

    static void Know(World w, string a, string b, double familiarity, double friendship)
    {
        foreach (var row in new[] { SocialModel.Feelings(w, a, b), SocialModel.Feelings(w, b, a) }) (row.Familiarity, row.Friendship, row.Resentment) = (familiarity, friendship, 0);
    }

    static void Rivals(World w, string a, string b) => Bond(w, a, b).Feud = "rivals";

    static PairBond Bond(World w, string a, string b)
    {
        if (Life.BondOf(w, a, b) is { } bond) return bond;
        var made = string.CompareOrdinal(a, b) < 0 ? new PairBond { A = a, B = b } : new PairBond { A = b, B = a };
        w.Life!.Bonds.Add(made);
        return made;
    }

    [Theory]
    [InlineData("hardly_known", "word", false)]
    [InlineData("hardly_known", "ask", true)]
    [InlineData("introduce", "both", false)]
    [InlineData("introduce", "say", true)]
    [InlineData("lost_touch", "call", false)]
    [InlineData("lost_touch", "letter", true)]
    public void ACardWhoseCauseHasGoneIsNeitherAnsweredNorCarriedOut(string kind, string choice, bool feud)
    {
        void Gone(World w)
        {
            var (a, b) = kind == "introduce" ? ("adele", "nia") : ("mira", "adele");
            if (feud) Rivals(w, a, b);
            else if (kind == "lost_touch") Bond(w, a, b).Stage = "good_friend";
            else Know(w, a, b, 70, 60);
        }
        // While the card lies open.
        var open = Card(kind, out _);
        Holiday(open);
        Gone(open);
        var id = S(open).Open[0].Id;
        var (ok, line) = Director.Answer(open, id, choice);
        output.WriteLine(line);
        Assert.False(ok);
        Assert.Empty(S(open).Errands);
        // Between the answer and the visit.
        var going = Card(kind, out _);
        Holiday(going);
        Answer(going, choice);
        Gone(going);
        S(going).Errands[0].From = Life.Now(going);
        Till(going, 3, () => S(going).Errands.Count == 0);
        Assert.Empty(S(going).Errands);
        Assert.False(S(going).Past[^1].Done);
        Assert.Empty(S(going).Later);
    }

    [Theory]
    [InlineData("hardly_known", "ask", true)]
    [InlineData("hardly_known", "word", null)]
    [InlineData("introduce", "both", true)]
    [InlineData("introduce", "both", false)]
    [InlineData("lost_touch", "call", null)]
    [InlineData("lost_touch", "letter", null)]
    public void NoGoodIsToldOfTwoWhoHaveFallenOutSince(string kind, string choice, bool? well)
    {
        var w = Card(kind, out _);
        var ask = S(w).Open[0];
        var def = Situations.Def(kind)!;
        var view = new StoryView(w, def, P(w, ask.Me), P(w, ask.Other!), ask.Third == null ? null : P(w, ask.Third), ask.What) { Id = "s1", Since = Life.Now(w), Ref = ask.Ref, Well = well };
        Rivals(w, kind == "introduce" ? ask.Other! : ask.Me, kind == "introduce" ? ask.Third! : ask.Other!);
        var line = def.Answer(choice)!.Later!(view);
        output.WriteLine(line);
        Assert.Contains("fallen out", line);
    }

    // ---- 7: an evening takes an evening, and nobody is said not to have met who has

    [Fact]
    public void PractisingTakesTheEvening()
    {
        var w = Card("learn", out _);
        Holiday(w);
        var mira = P(w, "mira");
        var skill = S(w).Open[0].What!;
        var (before, began) = (Skills.Points(mira, skill), Life.Now(w));
        Answer(w, "alone");
        Assert.Equal(before, Skills.Points(mira, skill));
        SituationsTests.Until(w, 2, () => S(w).Errands.SingleOrDefault()?.Met != null);
        var met = Life.Now(w);
        Assert.True(met - began > 60 && Commute.AtHome(mira));
        SituationsTests.Until(w, 1, () => S(w).Errands.Count == 0);
        output.WriteLine($"{Life.Now(w) - met:0} min: {S(w).Past[^1].Line}");
        Assert.InRange(Life.Now(w) - met, 30, 70);
        Assert.True(S(w).Past[^1].Done);
        Assert.True(Skills.Points(mira, skill) > before);
    }

    [Fact]
    public void AFailedEveningSaysOnlyHowTheyStand()
    {
        foreach (var friends in new[] { false, true })
        {
            var w = Card("introduce", out _);
            var ask = S(w).Open[0];
            var def = Situations.Def("introduce")!;
            if (friends) Know(w, ask.Other!, ask.Third!, 60, 55);
            var line = def.Answer("both")!.Later!(new StoryView(w, def, P(w, ask.Me), P(w, ask.Other!), P(w, ask.Third!), ask.What) { Id = "s1", Since = Life.Now(w), Well = false });
            output.WriteLine(line);
            Assert.DoesNotContain("not met again", line);
            Assert.Equal(friends, line.Contains("come to like each other"));
        }
    }

    // ---- 4: with no kitchen, out at something, and nobody by

    [Theory]
    [InlineData("gathering")]
    [InlineData("invite")]
    public void SomebodyWithNoKitchenLeavesAnEveningOutToEat(string kind)
    {
        // (Fresh 1346: the cupboard sold, nothing at home counted as food to go to, and she stood at it with nothing in her from six till nine.)
        var w = Worlds.CreateLane(4);
        Life.Ensure(w);
        Holiday(w);
        var (hugo, tess) = (P(w, "hugo"), P(w, "tess"));
        foreach (var agent in w.Agents) agent.Role = agent.Id == "mira" ? "player" : "resident";
        w.Objects = w.Objects.Where((o) => o.ChunkId != hugo.HomeChunkId || ObjectActions.FixtureOf(o) is not ("larder" or "cupboard" or "table" or "counter")).ToList();
        w.Clock.Minute = 17.5 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        var item = Happenings.HostGathering(w, "hugo", kind, "An evening out", w.Clock.Day, 18 * 60, 21 * 60, "cinder-green", new[] { "tess" })!;
        (item.X, item.Z) = (33.7, 16.2);
        if (kind == "invite") Bond(w, "hugo", "tess").MeetingId = item.Id;
        // (Everybody else is at home, and has nothing by them to share.)
        foreach (var agent in w.Agents.Where((a) => a != hugo)) { var door = Commute.HomeDoor(agent); (agent.X, agent.Z, agent.Story, agent.Action, agent.Channels) = (door.X, door.Z, 0, null, null); }
        (hugo.X, hugo.Z, hugo.Story, hugo.Channels, hugo.Needs.Hunger, hugo.Needs.Energy) = (33.7, 16.2, 0, null, 20, 80);
        hugo.Action = new Hearth.Core.Sim.Action { Type = "linger", EventId = item.Id, Remaining = 40, Clip = "idle", Label = item.Title };
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var (least, ate) = (100.0, false);
        for (var end = Life.Now(w) + 210; Life.Now(w) < end;)
        {
            SimLoop.Simulate(w, 1);
            least = Math.Min(least, hugo.Needs.Hunger);
            ate |= hugo.Action is { Type: "use", Verb: "eat" };
            foreach (var other in w.Agents.Where((a) => a != hugo)) other.Needs.Hunger = 90;
            // (The other one never comes.)
            var hers = Commute.HomeDoor(tess);
            (tess.X, tess.Z, tess.Action, tess.Channels, tess.ThinkAt) = (hers.X, hers.Z, null, null, Life.Now(w) + 60);
        }
        output.WriteLine($"least {least:0.0}, now {hugo.Needs.Hunger:0}, {hugo.Life!.Why} {hugo.Life.WhyWhat}");
        Assert.True(ate && least > 3, $"least {least:0.0}, ate {ate}");
    }

    // ---- 5: in class is in class

    [Fact]
    public void APupilKeptFromTheirPlaceStaysInTheRoom()
    {
        // (Own lane 1315: the walk to her place let go of, she chose somebody down the street, was turned round at the gate, and so on for two hours.)
        var w = Worlds.CreateLane(3);
        Life.Ensure(w);
        while (!Upbringing.SchoolDay(w.Clock.Day) || Math.Floor(w.Clock.Day) < 2) w.Clock.Day++;
        w.Clock.Minute = 8.6 * 60;
        var id = Expect.Give(w, "nia", null, 15, "Dot")!;
        w.Life!.Minute = Math.Floor(Life.Now(w)) - 1;
        w.Clock.TimeScale = Time.PACE_SCALE[2];
        while (w.Clock.Minute < 9.2 * 60) SimLoop.Simulate(w, 1);
        var dot = P(w, id);
        var school = w.Town!.Events.Single((item) => item.Kind == "school" && item.Day == Math.Floor(w.Clock.Day));
        // At the edge of the room, with company a few steps outside it.
        var una = w.Agents.First((a) => Grown.Is(a) && a.Role != "player");
        (dot.X, dot.Z, dot.Story, dot.Action, dot.Channels, dot.ThinkAt, dot.Needs.Social, dot.Needs.Hunger) = (128.7, 3.4, 0, null, null, 0, 10, 80);
        (una.X, una.Z, una.Story, una.Action, una.Channels, una.ThinkAt) = (126.4, 4.4, 0, null, null, Life.Now(w) + 200);
        SocialModel.Nudge(w, id, una.Id, ("friendship", 70), ("familiarity", 70));
        (dot.Life!.Avoid ??= new())[$"To {Happenings.Named(w, school)}"] = Life.Now(w) + 120;
        var (walked, x, z) = (0.0, dot.X, dot.Z);
        for (var end = Life.Now(w) + 60; Life.Now(w) < end;)
        {
            dot.Life.Avoid[$"To {Happenings.Named(w, school)}"] = Life.Now(w) + 120;
            SimLoop.Simulate(w, 0.5);
            walked += Math.Abs(dot.X - x) + Math.Abs(dot.Z - z);
            (x, z) = (dot.X, dot.Z);
        }
        output.WriteLine($"walked {walked:0.0} m, {dot.Action?.Type} {dot.Action?.Label}, there {Happenings.Stayed(school, id):0} min");
        Assert.True(Upbringing.AtSchool(dot) && walked < 4, $"walked {walked:0.0}");
        Assert.True(Happenings.Stayed(school, id) > 40);
    }

    // ---- and what the runs turned up

    [Fact]
    public void TwoWhoCannotReachEachOtherToTalkBothGiveItUp()
    {
        // (House lane 2102, a birthday with a crowd: let go of by the one, he was called back by the other, for an hour and a half.)
        var w = Worlds.CreateLane(3);
        Life.Ensure(w);
        Holiday(w);
        foreach (var agent in w.Agents) agent.Role = agent.Id == "mira" ? "player" : "resident";
        var (a, b) = (P(w, "nia"), P(w, "adele"));
        foreach (var (one, two, x) in new[] { (a, b, 20.0), (b, a, 24.0) })
        {
            (one.X, one.Z, one.Story, one.Channels, one.Needs.Hunger, one.Needs.Energy) = (x, 8, 0, null, 80, 80);
            one.Action = new Hearth.Core.Sim.Action { Type = "go", Next = new Followup { Type = "talk", PartnerId = two.Id }, Waypoints = new() { new Waypoint { X = 22, Z = 8 } } };
        }
        SocialModel.FormGroup(w, new List<string> { a.Id, b.Id }, "stand", "chat", a.Id, b.Id, 20);
        a.Life!.Walk = new WalkWatch { Key = b.Id, X = a.X, Z = a.Z, Left = 2, Round = 2, Pressed = Headway.PATIENCE, Slipped = true };
        Headway.Tick(w);
        Assert.Null(SocialModel.GroupOf(w, a.Id));
        Assert.True(Headway.Avoids(w, a, b.Id) && Headway.Avoids(w, b, a.Id));
        Assert.DoesNotContain(new[] { a, b }.SelectMany((one) => Channels.RunningActivities(one)), (action) => action.Next?.Type == "talk");
    }
}
