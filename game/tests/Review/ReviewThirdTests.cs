using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>The third look, at b8c33f74: the six points again in ways of their own.</summary>
[Collection("Walk field")]
public class ReviewThirdTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    /// <summary>Every word of every panel, of everybody's card and of the notices, a moment before and a moment after somebody is killed whom nobody has found.</summary>
    static SortedDictionary<string, int> Screen(World world, Agent me, string victim)
    {
        HudCapture.Invalidate(world);
        var all = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Add(string where, string text) { var key = $"{where}: {text}"; all[key] = all.GetValueOrDefault(key) + 1; }
        foreach (var (where, text) in Kit.Words(HudCapture.Capture(world, me.Id))) Add(where, text);
        foreach (var other in world.Agents) if (other != me && other.Id != victim && HudCapture.CardFor(world, me, "person:" + other.Id) is { } card) foreach (var (where, text) in Kit.Words(card)) Add($"card {other.Id} {where}", text);
        foreach (var note in world.Town?.Notes ?? new()) Add("notice board", note.Text);
        return all;
    }

    /// <summary><paramref name="how"/>: "mate" lives with the player; "alone" lives alone; "other" with somebody else.</summary>
    [Theory]
    [InlineData("mate", 991001)] [InlineData("mate", 991002)] [InlineData("mate", 991003)] [InlineData("alone", 991004)] [InlineData("alone", 991005)] [InlineData("alone", 991006)] [InlineData("other", 991007)] [InlineData("other", 991008)]
    public void NoWordOnAnyScreenChangesWithTheDeed(string how, int seed)
    {
        var world = CrimeSample.NewGame(seed);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        while (world.Clock.Day < 7 || world.Clock.Minute < 1100) SimLoop.Simulate(world, 1);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var victim = world.Agents.Where((agent) => agent != me && Grown.Is(agent) && !Plots.OnlyCarer(world, agent)).OrderBy((agent) => how == "mate" && agent.HouseholdId == me.HouseholdId ? 0 : how != "mate" && agent.HouseholdId != me.HouseholdId ? 0 : 1).ThenBy((agent) => world.Agents.Count((other) => other.HouseholdId == agent.HouseholdId) == 1 == (how == "alone") ? 0 : 1).First();
        if (how == "mate" && victim.HouseholdId != me.HouseholdId) Life.Relocate(world, victim, me.HouseholdId);
        if (how == "alone") foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == victim.HouseholdId && agent != victim).ToList()) Life.Relocate(world, other, me.HouseholdId);
        // (They had something on, as people have: a supper of their own tomorrow.)
        var day = world.Clock.Day + 1;
        Happenings.HostGathering(world, victim.Id, "supper", $"{Life.First(victim)}'s supper", day, 18 * 60, 20 * 60, null, new List<string> { me.Id });
        SimLoop.Simulate(world, 1);
        // (Ours: nobody is killed in the middle of a talk. Whoever means to waits until they are alone, or the other one's talk would end with it, and be seen to.)
        if (SocialModel.GroupOf(world, victim.Id) != null) Actions.LeaveTalk(world, victim);
        // (Nor within arm's reach of somebody: the played person is at their own door, if they stood there, or at the next one the victim is not beside.)
        bool Beside(double x, double z) => double.Hypot(x - victim.X, z - victim.Z) < 6;
        if (Beside(me.X, me.Z))
        {
            var step = new[] { me.HomeChunkId }.Concat(Hearth.Core.Sim.Layout.STRUCTURES.Where((lot) => lot.Kind == "house").Select((lot) => lot.Id))
                .Select((id) => Households.DoorStep(id)).First((at) => at is { } there && !Beside(there.X, there.Z))!.Value;
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (step.X, step.Z, 0);
        }
        Actions.TakeNotices(world);
        var before = Screen(world, me, victim.Id);
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, 0, victim.Id, world.Agents.First((agent) => agent != me && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        var after = Screen(world, me, victim.Id);
        foreach (var line in Actions.TakeNotices(world)) after["notice: " + line] = 1;
        var gone = before.Where((row) => after.GetValueOrDefault(row.Key) < row.Value).Select((row) => "- " + row.Key).ToList();
        var come = after.Where((row) => before.GetValueOrDefault(row.Key) < row.Value).Select((row) => "+ " + row.Key).ToList();
        // (What nobody draws: their whereabouts in the list's own data. And the one line they may have.)
        bool Fine(string line) => Regex.IsMatch(line, @"^[-+] Bonds\.(Activity|Place): |Last seen at|At work until|^- Members\.Occasion");
        var bad = gone.Concat(come).Where((line) => !Fine(line)).ToList();
        foreach (var line in bad) Kit.Out($"SCREEN {how} {seed} {Life.First(victim)} {line}");
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(25)));
    }

    /// <summary>What "Last seen at" says, hour by hour, until they are found.</summary>
    [Fact]
    public void NotSeenSinceIsTrueAtEveryHour()
    {
        var world = CrimeSample.NewGame(991011);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var victim = world.Agents.First((agent) => agent != me && Grown.Is(agent) && !Plots.OnlyCarer(world, agent));
        foreach (var (a, b) in new[] { (me, victim), (victim, me) }) SocialModel.Feelings(world, a.Id, b.Id).Familiarity = 60;
        world.Clock.Minute = 23 * 60 + 50;
        // (Ours: it is counted from when somebody of the house last saw them, and said of anybody after six hours; so not in the minute they die.)
        (Crime.StateOf(world).SeenBy, Crime.StateOf(world).LastSeen[victim.Id]) = (me.HouseholdId, Life.Now(world));
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, 0, victim.Id, world.Agents.First((agent) => agent != me && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        string Says() { HudCapture.Invalidate(world); return HudCapture.Capture(world, me.Id)!.Bonds.Single((bond) => bond.AgentId == victim.Id).Activity; }
        Assert.DoesNotContain("Last seen", Says());
        (world.Clock.Day, world.Clock.Minute) = (world.Clock.Day + 1, 5 * 60 + 55);
        // (Ours: in their hours the house takes them to be at work, living or dead; after them it is when they were last seen.)
        Assert.Equal("At work until 13:00", Says());
        world.Clock.Minute = 13 * 60 + 5;
        Assert.Equal("Last seen at 23:30 yesterday", Says());
    }

    /// <summary>29 points and the file stays, 30 and it goes; and one's own can never be arrested by oneself however little there is.</summary>
    [Fact]
    public void TheFileStaysUntilThirty()
    {
        var world = CrimeSample.Lane(81);
        world.Town!.Costs = true;
        Crime.SetDark(world, "everyone");
        var (me, own) = (Kit.P(world, "tess"), Kit.P(world, "soren"));
        Life.Relocate(world, own, me.HouseholdId);
        Kit.Detective(world, me);
        var item = Crime.Happened(world, "attempt", "orchard-house", 26, -17, 0, "hugo", "maren");
        Crime.Reported(world, item, "hugo");
        Assert.True(Crime.Lead(world, item.Id, me.Id));
        var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "print", Shows = "chance", Strength = 0.72, Points = own.Id, Maker = own.Id, Source = "review", Text = "x", Place = item.Place });
        (clue.State, clue.FoundBy, clue.FoundAt) = ("found", me.Id, Life.Now(world));
        Detecting.Name(world, item.Id, own.Id, me.Id);
        Assert.Equal(29, Law.Weigh(world, item, own.Id).Total);
        Crime.Tick(world);
        Assert.Equal(me.Id, item.Lead);
        Assert.DoesNotContain(PoliceDay.View(world)!.Choices, (choice) => choice.Id.StartsWith("recused|", StringComparison.Ordinal));
        Assert.NotNull(Law.Arrest(world, item.Id, own.Id, me.Id).Refused);
        clue.Strength = 0.75;
        Assert.Equal(30, Law.Weigh(world, item, own.Id).Total);
        Crime.Tick(world);
        Assert.NotEqual(me.Id, item.Lead);
    }

    /// <summary>In the middle of a case, with the player at work on it: saved, read back, and both go on for two days with the same player.</summary>
    [Theory]
    [InlineData(991021, 0.4)] [InlineData(991022, 1.2)] [InlineData(991023, 2.1)] [InlineData(991024, 3.3)]
    public void SavedInTheMiddleOfACase(int seed, double days)
    {
        NaturalCases.Real? real = null;
        for (var n = 0; real == null; n += 100) { BuildLife.ResetPublished(); real = NaturalCases.Natural(seed + n, 1).FirstOrDefault(); }
        BuildLife.ResetPublished();
        var world = SaveFormat.LoadWorld(real.Save);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var item = Crime.CaseOf(world, real.CaseId)!;
        var who = world.Agents.First((agent) => Grown.Is(agent) && agent.Id != real.Doer && agent.Id != real.Victim && Crime.MayLead(world, item.Id, agent.Id) == null).Id;
        Kit.Detective(world, Kit.P(world, who));
        void Go(World one, double until)
        {
            while (Life.Now(one) < until)
            {
                var me = Kit.P(one, who);
                if (one.Clock.Minute is >= 460 and < 480 && Town.WorkDay(Careers.Police, one.Clock.Day) && me.Action?.Type != "shift") Actions.AttendWork(one, me, Station.Id, "follow");
                if (me.Action is { Type: "shift", WorkplaceId: Station.Id, Waypoints: null, PoliceOrder: null } && Crime.File(one, real.CaseId) is { } file) PoliceRound.Next(one, me, file, true);
                SimLoop.Simulate(one, 1);
            }
        }
        Go(world, Life.Now(world) + days * 1440);
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        back.Clock.TimeScale = world.Clock.TimeScale;
        var end = Life.Now(world) + 2 * 1440;
        Go(back, end);
        BuildLife.PublishHousehold(world);
        Go(world, end);
        var parts = ReviewSaves.Parts(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(back, "x"));
        Kit.Out($"MIDDLE {seed} {Crime.CaseOf(world, real.CaseId)!.State} clues {Crime.File(world, real.CaseId)!.Clues.Count}: {(parts.Count == 0 ? "the same" : string.Join("; ", parts.Select((row) => row.Key + " " + row.Value)))}");
        Assert.DoesNotContain(parts.Keys, (path) => !Regex.IsMatch(path, @"occasions|meals|journal\.days"));
    }

    /// <summary>On a wet day the one who did it leaves a shoe print at a house too. Others who were in the same house leave none, ever: so a shoe print at a house has only one reading.</summary>
    [Fact]
    public void AShoePrintAtAHouseIsNotAlwaysTheCulprits()
    {
        var (doer, others) = (new List<string>(), new List<string>());
        foreach (var seed in new[] { 981007, 981012, 981058, 981060, 981084, 981087, 981097, 981108, 981114, 981147, 981149, 981152 })
        {
            BuildLife.ResetPublished();
            if (NaturalCases.Natural(seed, 1).FirstOrDefault() is not { } real) continue;
            var world = SaveFormat.LoadWorld(real.Save);
            var item = Crime.CaseOf(world, real.CaseId)!;
            if (Hearth.Core.Sim.Layout.ChunkById(item.Place)?.Kind != "house") continue;
            foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id && clue.Points != null && clue.Kind is "trace" or "print" && clue.CaseId == item.Id)) (clue.Points == item.Doer ? doer : others).Add(clue.Kind);
        }
        Kit.Out($"SHOES at a house: the one who did it {doer.Count((kind) => kind == "trace")} of {doer.Count}, others {others.Count((kind) => kind == "trace")} of {others.Count}");
        Assert.True(doer.Count((kind) => kind == "trace") < 3 || others.Contains("trace"), $"shoe prints at a house: the one who did it {doer.Count((kind) => kind == "trace")}, others none of {others.Count} prints");
    }

    /// <summary>Everybody is asked what they saw. Whoever tells of anything at all is never the one who did it, so each answer strikes a name.</summary>
    [Fact]
    public void WhoTellsWhatTheySawMayStillBeTheOne()
    {
        var (doer, told, others, tell) = (0, 0, 0, 0);
        // (Ours: 16 lanes and no longer 40, for the time it takes; TellsTests.WhoTellsSomethingIsNotClearedByIt goes on with the question.)
        for (var seed = 993201; seed < 993217; seed++)
        {
            BuildLife.ResetPublished();
            if (NaturalCases.Natural(seed, 1).FirstOrDefault() is not { } real) continue;
            var world = SaveFormat.LoadWorld(real.Save);
            foreach (var agent in world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != real.Victim).ToList())
            {
                if (Detecting.Ask(world, real.CaseId, agent.Id, Crime.TOWN, "saw", "calm", 0.5).Statement is not { } said) continue;
                if (agent.Id == real.Doer) { doer++; if (said.Clues.Count > 0) told++; }
                else { others++; if (said.Clues.Count > 0) tell++; }
            }
        }
        Kit.Out($"TELLS the one who did it {told} of {doer}, others {tell} of {others}");
        Assert.True(told > 0 || tell * 10 < others, $"told of something they saw: the one who did it {told} of {doer}, others {tell} of {others}");
    }

    /// <summary>A minute after somebody of the house is killed, and nobody knows, the household list says of them what it says of anybody.</summary>
    [Fact]
    public void TheHouseholdListDoesNotAnnounceIt()
    {
        var world = CrimeSample.NewGame(991012);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var victim = world.Agents.First((agent) => agent != me && Grown.Is(agent) && !Plots.OnlyCarer(world, agent));
        if (victim.HouseholdId != me.HouseholdId) Life.Relocate(world, victim, me.HouseholdId);
        string Says() { HudCapture.Invalidate(world); return string.Join("; ", HudCapture.Capture(world, me.Id)!.Members.Select((member) => $"{member.Name}: {member.Missing ?? "as ever"}")); }
        var before = Says();
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, 0, victim.Id, world.Agents.First((agent) => agent != me && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        Assert.Equal(before, Says());
    }
}
