using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>What this review found: each of these fails on e4c9b680 and says what a player sees.</summary>
[Collection("Walk field")]
public class ReviewFoundTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Lane(double seed)
    {
        var world = CrimeSample.Lane(seed);
        world.Town!.Costs = true;
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        return world;
    }

    static void Hold(World world, Case item, string kind, string shows, double strength, string who, string? holder, string text)
    {
        var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = kind, Shows = shows, Strength = strength, Points = who, Maker = who, Holder = holder, Source = "review", Text = text, Place = item.Place, X = item.X, Z = item.Z, Spot = $"{item.Place}/ground", At = item.At });
        (clue.State, clue.FoundBy, clue.FoundAt) = ("found", Crime.TOWN, Life.Now(world));
    }

    /// <summary>Lane 950189 in small: the one who was attacked says whom they looked in the face, and somebody else goes to jail for it.</summary>
    [Fact]
    public void NobodyIsConvictedWhenTheVictimSawAnother()
    {
        var world = Lane(61);
        var item = Crime.Happened(world, "attempt", Kit.P(world, "nia").HomeChunkId, 10, -17, 0, "nia", "ren");
        Crime.Reported(world, item, "nia");
        Hold(world, item, "seen", "chance", 0.95, "ren", "nia", "It was Ren. I looked Ren in the face");
        Hold(world, item, "quarrel", "motive", 0.55, "ren", "nia", "Ren and I have been at odds for a long while");
        foreach (var (strength, holder) in new[] { (0.55, "nia"), (0.62, "soren"), (0.62, "hugo") }) Hold(world, item, "quarrel", "motive", strength, "maren", holder, "I saw Maren have a row with Nia");
        Hold(world, item, "seen", "chance", 0.6, "maren", "tess", "I saw somebody by Maple House. I took it for Maren");
        Hold(world, item, "print", "chance", 0.4, "maren", null, "Another hand print, by the door");
        item.Statements.Add(new Statement { Id = "s900", Who = "maren", TakenBy = Crime.TOWN, Topic = "where", Way = "calm", Text = "I was at home", Claims = Kit.P(world, "maren").HomeChunkId, At = Life.Now(world) });
        Detecting.Name(world, item.Id, "maren", Crime.TOWN);
        // (Ours: it does not come to an arrest any more. Were she held all the same, the hearing would let her go.)
        Assert.Equal("Nia says that it was Ren", Law.Arrest(world, item.Id, "maren", Crime.TOWN).Refused);
        Assert.Contains("Nia says that it was Ren", Law.Weigh(world, item.Id, "maren").Lacks);
        var custody = new Custody { Id = "j900", Who = "maren", CaseId = item.Id, By = Crime.TOWN, From = Life.Now(world), Until = Life.Now(world) + 1440 };
        Crime.StateOf(world).Custody.Add(custody);
        (item.State, item.Hearing) = ("charged", new Hearing { Who = "maren", At = Life.Now(world) + 600 });
        while (item.Hearing is { Guilty: null }) SimLoop.Simulate(world, 1);
        Assert.False(custody.State == "jail", $"Maren was found guilty with {item.Hearing?.Proof} although Nia had said: It was Ren. I looked Ren in the face");
    }

    /// <summary>The words of a clue must be the same whoever left it. "Another hand print" is only ever said of somebody who did not do it.</summary>
    [Theory]
    [InlineData("print")] [InlineData("trace")]
    public void APrintDoesNotSayWhoseItIsBeforeTheLab(string kind)
    {
        var (doer, others) = (new System.Collections.Generic.HashSet<string>(), new System.Collections.Generic.HashSet<string>());
        for (var n = 1; n < 160; n++)
        {
            var (world, plan) = CrimeDeedTests.Eve(kind == "print" ? "candlestick" : "dark", $"p{n}");
            // Two neighbours have looked in that afternoon, as neighbours do.
            var now = Life.Now(world);
            var place = Trail.PlaceOf(Kit.P(world, plan.Target));
            foreach (var who in new[] { "nia", "tess" }) Crime.StateOf(world).Trail.Add(new Stay { Who = who, Place = place, From = now - 200, Until = now - 150 });
            if (kind == "trace")
            {
                foreach (var who in new[] { plan.Who, plan.Target }) { var one = Kit.P(world, who); (one.X, one.Z) = (who == plan.Who ? 25.9 : 25, 4.2); }
                foreach (var who in new[] { "nia", "tess" }) Crime.StateOf(world).Trail.Add(new Stay { Who = who, Place = "cinder-green", From = now - 200, Until = now - 150 });
            }
            for (var i = 0; i < 6 && plan.CaseId == null && plan.State != "over"; i++) { world.Clock.Minute += 1; Trail.Minute(world, Crime.StateOf(world), Life.Now(world)); Plots.Minute(world, Crime.StateOf(world), Life.Now(world)); }
            if (plan.CaseId == null) continue;
            foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == plan.CaseId && clue.Kind == kind && clue.Shows == "chance" && clue.Lab == true)) (clue.Points == plan.Who ? doer : others).Add(clue.Text);
            if (doer.Count > 0 && others.Count > 0) break;
        }
        Assert.NotEmpty(doer);
        Assert.NotEmpty(others);
        Assert.True(doer.SetEquals(others), $"the one who did it: “{string.Join("”, “", doer)}”; people who had nothing to do with it: “{string.Join("”, “", others)}”");
    }

    /// <summary>Asked where they were, somebody who truly was on the move says they cannot tell. The board goes on as if nobody had asked, and their name can never come off it.</summary>
    [Fact]
    public void WhoCannotSayWhereTheyWereHasStillBeenAsked()
    {
        var world = Lane(62);
        var item = Crime.Happened(world, "attempt", Kit.P(world, "hugo").HomeChunkId, 26, -17, 0, "hugo", "maren");
        Crime.Reported(world, item, "hugo");
        Hold(world, item, "seen", "chance", 0.5, "nia", "tess", "I saw Nia not far from there");
        Detecting.Name(world, item.Id, "nia", Crime.TOWN);
        var said = Detecting.Ask(world, item.Id, "nia", Crime.TOWN, "where", "calm", 0.7).Statement!;
        Assert.Equal("I could not tell you where I was, not to the minute", said.Text);
        Assert.DoesNotContain("Nobody has asked where they were", Law.Risks(world, item.Id, "nia"));
        Assert.DoesNotContain("has not said yet where they were", Detecting.MayClear(world, item.Id, "nia", Crime.TOWN) ?? "");
    }

    /// <summary>Only the innocent ever say it: the one who did it always has a place ready.</summary>
    [Fact]
    public void NotToKnowWhereOneWasIsNoProofOfInnocence()
    {
        var couldNot = 0;
        for (var n = 1; n < 120; n++)
        {
            var (world, plan) = CrimeDeedTests.Eve(id: $"p{n}");
            for (var i = 0; i < 6 && plan.CaseId == null && plan.State != "over"; i++) { world.Clock.Minute += 1; Trail.Minute(world, Crime.StateOf(world), Life.Now(world)); Plots.Minute(world, Crime.StateOf(world), Life.Now(world)); }
            if (Crime.CaseOf(world, plan.CaseId) is not { } item) continue;
            Crime.Reported(world, item, null);
            if (Detecting.Ask(world, item.Id, plan.Who, Crime.TOWN, "where", "calm", 0.7).Statement is { Claims: null }) couldNot++;
        }
        Assert.True(couldNot > 0, "the one who did it never once says that they could not tell where they were; only people who had nothing to do with it do");
    }

    /// <summary>"A child is told that they are gone, and no more" (Passing.Mourn). Then comes the verdict.</summary>
    [Fact]
    public void AChildIsNotToldWhoKilledWhom()
    {
        var world = Lane(63);
        var child = world.Agents.First((agent) => agent.Id == "ren");
        (child.AgeYears, child.Life!.Stage) = (8, "child");
        var victim = Kit.P(world, "hugo");
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, 0, "hugo", "maren");
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        Aftermath.Alarm(world, item, Kit.P(world, "nia"), Life.Now(world));
        foreach (var shows in new[] { "motive", "chance", "means" }) Hold(world, item, "thing", shows, 0.9, "maren", null, "A thing");
        Detecting.Name(world, item.Id, "maren", Crime.TOWN);
        Assert.Null(Law.Arrest(world, item.Id, "maren", Crime.TOWN).Refused);
        while (item.Hearing is { Guilty: null }) SimLoop.Simulate(world, 1);
        Assert.DoesNotContain(child.Memory.Select((memory) => memory.Text), (text) => text.Contains("killed", StringComparison.Ordinal));
    }

    /// <summary>Somebody with a plan is arrested for something else: what they bought for it stays in the books for ever.</summary>
    [Fact]
    public void APlanThatEndsInACellLeavesNoClueOfNoCase()
    {
        var world = CrimePathTests.Bad();
        var plan = CrimePathTests.Begin(world);
        (plan.Way, plan.Place) = ("cup", "home");
        Traces.Bought(world, plan, Kit.P(world, plan.Who), Life.Now(world));
        var other = Crime.Happened(world, "attempt", "maple-house", 10, -17, 0, "nia", plan.Who);
        Crime.Reported(world, other, "nia");
        foreach (var shows in new[] { "motive", "chance", "means" }) Hold(world, other, "thing", shows, 0.9, plan.Who, null, "A thing");
        Detecting.Name(world, other.Id, plan.Who, Crime.TOWN);
        Assert.Null(Law.Arrest(world, other.Id, plan.Who, Crime.TOWN).Refused);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        for (var n = 0; n < 400; n++) SimLoop.Simulate(world, 1);
        Assert.Equal("over", plan.State);
        Assert.DoesNotContain(Crime.StateOf(world).Clues, (clue) => clue.CaseId == "" && clue.PlanId == plan.Id);
    }

    /// <summary>The card of somebody who saw is open for a day. After midnight it still speaks of tomorrow.</summary>
    [Fact]
    public void TheHourOfAnAnswerIsTheRightDay()
    {
        var world = Lane(64);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var from = world.Agents.First((agent) => agent != me && Grown.Is(agent));
        var victim = world.Agents.First((agent) => agent != me && agent != from && Grown.Is(agent));
        world.Clock.Minute = 10 * 60;
        var item = Crime.Happened(world, "attempt", victim.HomeChunkId, 0, 0, 0, victim.Id, me.Id);
        Crime.Reported(world, item, victim.Id);
        After.Press(world, item, from, Life.Now(world));
        Assert.Contains("10:00 tomorrow", After.Waiting(world)!.By);
        world.Clock.Day += 1;
        world.Clock.Minute = 7 * 60;
        Assert.DoesNotContain("tomorrow", After.Waiting(world)!.By);
    }

    /// <summary>For up to fourteen hours nobody knows. The list of people knows at once.</summary>
    [Fact]
    public void TheListOfPeopleDoesNotKnowItBeforeAnybodyDoes()
    {
        var world = Lane(65);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var victim = Kit.P(world, "hugo");
        SocialModel.Feelings(world, me.Id, victim.Id).Familiarity = 60;
        SocialModel.Feelings(world, victim.Id, me.Id).Familiarity = 60;
        bool Listed() { Hearth.Hud.HudCapture.Invalidate(world); return Hearth.Hud.HudCapture.Capture(world, me.Id)!.Bonds.Exists((bond) => bond.AgentId == victim.Id); }
        Assert.True(Listed());
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, 0, "hugo", "maren");
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        Assert.True(Listed(), "Hugo is off the list of people though nobody has found them yet, or misses them");
    }

    /// <summary>The list of people says what everybody is at. A neighbour out on a dark errand is the only one of whom it says "Go here", the words for a walk the player ordered.</summary>
    [Fact]
    public void TheListOfPeopleDoesNotPointAtWhoeverHasAPlan()
    {
        var world = CrimePathTests.Bad(seed: 19);
        var me = world.Agents.First((agent) => agent.Role == "player");
        foreach (var other in world.Agents.Where((agent) => agent != me)) SocialModel.Feelings(world, me.Id, other.Id).Familiarity = 60;
        var plan = CrimePathTests.Begin(world);
        var (them, others) = (0, 0);
        CrimePathTests.Play(world, 4, null, (w) =>
        {
            CrimePathTests.Hold(w, 90);
            plan.Doubt = Math.Min(plan.Doubt, 20);
            foreach (var bond in Hearth.Hud.HudCapture.Capture(w, me.Id)!.Bonds) if (bond.Activity == "Go here") { if (bond.AgentId == plan.Who) them++; else others++; }
        });
        Assert.True(them == 0 || others > 0, $"“Go here” stood beside the name of the one with the plan {them} times in four days, and never beside anybody else's");
    }

    /// <summary>After four weeks a small case goes out of the books, but what was said of it stays in the feed until the lane is read back: then it is gone.</summary>
    [Fact]
    public void ACasePutOutOfTheBooksTakesItsLinesWithIt()
    {
        var world = Lane(66);
        Crime.SetPetty(world, true);
        var item = Crime.Happened(world, "lost", "cinder-green", 25, 4, 0, "nia", null, "Nia's keys");
        Crime.Reported(world, item, "nia");
        Crime.Close(world, item.Id, Crime.TOWN);
        item.Closed = Life.Now(world) - 29 * 1440;
        Crime.Tick(world);
        Assert.Null(Crime.CaseOf(world, item.Id));
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        Assert.Equal(Crime.EventsSince(back, 0).Count, Crime.EventsSince(world, 0).Count);
    }

    /// <summary>The constable from the town charges from 50 on; a hearing wants 60, and adds up the very same file. So the same neighbour is taken in and let go, again and again.</summary>
    [Fact]
    public void TheConstableDoesNotChargeWhatCannotHold()
    {
        var world = Lane(67);
        var item = Crime.Happened(world, "attempt", Kit.P(world, "nia").HomeChunkId, 10, -17, 0, "nia", "maren");
        Crime.Reported(world, item, "nia");
        Hold(world, item, "seen", "chance", 0.95, "maren", "nia", "It was Maren. I looked Maren in the face");
        Hold(world, item, "quarrel", "motive", 0.55, "maren", "nia", "Maren and I have been at odds for a long while");
        double proof = -1;
        for (var n = 0; n < 1500 && proof < 0; n++) { SimLoop.Simulate(world, 1); if (item.Hearing is { Guilty: not null } heard) proof = heard.Proof; }
        Assert.True(proof is < 0 or >= Law.PROVED, $"charged by the constable and let go with {proof} of the {Law.PROVED} it takes, though the victim had named the one who did it");
    }
}
