using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>The fourth look, at 7faf01e9: what can be done to the dead, whom a false trace protects, and what an ordinary week says.</summary>
[Collection("Walk field")]
public class ReviewFourthTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static Agent Me(World world) => world.Agents.First((agent) => agent.Role == "player");

    /// <summary>A lane on its eighth day, and somebody of it: a housemate, somebody who lives alone, or a neighbour who does not.</summary>
    static (World World, string Victim) Lane(string how, int seed, double minute = 1100)
    {
        BuildLife.ResetPublished();
        var world = CrimeSample.NewGame(seed);
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        while (world.Clock.Day < 7 || world.Clock.Minute < minute) SimLoop.Simulate(world, 1);
        var me = Me(world);
        var victim = world.Agents.Where((agent) => agent != me && Grown.Is(agent) && !Plots.OnlyCarer(world, agent)).OrderBy((agent) => (agent.HouseholdId == me.HouseholdId) == (how == "mate") ? 0 : 1).First();
        if (how == "mate" && victim.HouseholdId != me.HouseholdId) Life.Relocate(world, victim, me.HouseholdId);
        if (how == "alone") foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == victim.HouseholdId && agent != victim).ToList()) Life.Relocate(world, other, me.HouseholdId);
        foreach (var (a, b) in new[] { (me, victim), (victim, me) }) { var row = SocialModel.Feelings(world, a.Id, b.Id); (row.Familiarity, row.Friendship, row.Resentment) = (Math.Max(60, row.Familiarity), Math.Max(50, row.Friendship), 0); }
        Wants.Offer(world, me, "gift", victim.Id, $"Bring {Life.First(victim)} a small gift", true);
        if (SocialModel.GroupOf(world, victim.Id) != null) Actions.LeaveTalk(world, victim);
        return (world, victim.Id);
    }

    static World Copy(World world) { BuildLife.ResetPublished(); var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x")); foreach (var agent in back.Agents) Moods.Refresh(back, agent); return back; }

    static void Kill(World world, string who)
    {
        var victim = Kit.P(world, who);
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, victim.Story ?? 0, who, world.Agents.First((agent) => agent.Role != "player" && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
    }

    static List<string> Words(World world)
    {
        HudCapture.Invalidate(world);
        return Kit.Words(HudCapture.Capture(world, Me(world).Id)).Select((row) => $"{row.Where}: {row.Text}").ToList();
    }

    static (string Says, List<string> Come, List<string> Gone) Press(World world, Func<World, HudCommand?> what)
    {
        if (what(world) is not { } command) return ("(no such button)", new(), new());
        Actions.TakeNotices(world);
        var before = Words(world);
        var said = new List<string>();
        HudSimCommands.Apply(world, command, said.Add);
        said.AddRange(Actions.TakeNotices(world));
        var after = Words(world);
        List<string> Less(List<string> one, List<string> two) { var left = two.ToList(); return one.Where((line) => !left.Remove(line)).ToList(); }
        return (string.Join(" / ", said), Less(after, before), Less(before, after));
    }

    [Theory]
    [InlineData("good_news")]
    [InlineData("records")]
    public void AStoryStillShowsButWaitsForDiscoveryInTheSimulation(string kind)
    {
        var world = SituationsTests.Set(kind, out var me);
        Assert.True(Director.Start(world, kind, me));
        var pressing = Director.Pressing(world);
        var card = Director.Waiting(world)!;
        var who = card.Other!;
        Kill(world, who);
        world = Copy(world);
        Director.Tick(world, false);
        Assert.Null(Director.Waiting(world));
        Assert.Equal(pressing, Director.Pressing(world));
        Assert.Equal(card.Id, HudCapture.Capture(world, me)!.Story!.Id);
        Assert.DoesNotContain(world.Agents, a => a.Id == who);
        Assert.Empty(Director.StateOf(world).Past);
        var item = Assert.Single(Crime.StateOf(world).Cases);
        Aftermath.Alarm(world, item, Me(world), Life.Now(world));
        Director.Tick(world, false);
        HudCapture.Invalidate(world);
        Assert.NotEqual(card.Id, HudCapture.Capture(world, me)!.Story?.Id);
        Assert.Equal(card.Id, Assert.Single(Director.StateOf(world).Past).Id);
    }

    [Fact]
    public void APrivateConversationDoesNotEndOnOneCardBeforeTheClockMoves()
    {
        var world = SituationsTests.Set("good_news", out var me);
        var one = Kit.P(world, "nia");
        var other = Kit.P(world, "adele");
        one.Action = new() { Type = "talk", PartnerId = other.Id, Remaining = 10 };
        other.Action = new() { Type = "talk", PartnerId = one.Id, Remaining = 10 };
        string Note() => HudCapture.CardFor(world, Kit.P(world, me), "person:" + other.Id)!.Note;
        var before = Note();
        Assert.Contains("Talking", before);
        Kill(world, one.Id);
        Assert.Null(other.Action);
        Assert.Equal(before, Note());
        Assert.Null(other.Action);
        world = Copy(world);
        Assert.Equal(before, Note());
        world.Clock.Minute++;
        Assert.DoesNotContain("Talking", Note());
        Assert.Null(Kit.P(world, other.Id).Action);
    }

    [Fact]
    public void AHouseholdCanStillSellTheMissingMakersWorkAfterReload()
    {
        var world = CrimeSample.Lane();
        var home = Me(world).HouseholdId;
        var maker = world.Agents.First(a => a.Role != "player" && Grown.Is(a));
        Life.Relocate(world, maker, home);
        var sell = Selling.Make(world, maker, "story", "Story for the paper", 0.6);
        var keep = Selling.Make(world, maker, "painting", "A painting", 0.7);
        Kill(world, maker.Id);
        world = Copy(world);
        Selling.Morning(world, world.Life!.Works!, Math.Floor(world.Clock.Day));
        Assert.Contains(Selling.Goods(world, home), piece => piece.Id == keep.Id);
        Assert.True(Selling.Sell(world, Me(world), sell.Id).Ok);
        Assert.False(Selling.Sell(world, Me(world), sell.Id).Ok);
        Aftermath.Alarm(world, Assert.Single(Crime.StateOf(world).Cases), Me(world), Life.Now(world));
        Assert.DoesNotContain(world.Life!.Works!.Made, piece => piece.By == maker.Id);
    }

    /// <summary>Every button that names somebody, pressed on a lane where they live and on the same lane a moment after they were killed, and nobody knows.</summary>
    [Theory]
    [InlineData("mate", 997001)] [InlineData("mate", 997002)] [InlineData("alone", 997003)] [InlineData("alone", 997004)] [InlineData("other", 997005)]
    public void AButtonDoesTheSameForTheDead(string how, int seed)
    {
        var (world, who) = Lane(how, seed);
        var outfit = Hearth.Core.Sim.Look.LookSlots.OCCASIONS.Last();
        var buttons = new (string Name, Func<World, HudCommand?> Of)[]
        {
            ("change into", (w) => how == "mate" ? new HudCommand.Dress(who, outfit) : null),
            ("goal", (w) => how == "mate" && HudCapture.Capture(w, Me(w).Id)!.Aims.FirstOrDefault((aim) => aim.AgentId == who)?.Offers.FirstOrDefault()?.Key is { } key ? new HudCommand.Goal(who, key) : null),
            ("goal down", (w) => how == "mate" ? new HudCommand.Goal(who, null) : null),
            ("autonomy", (w) => how == "mate" ? new HudCommand.Autonomy(who, "low") : null),
            ("stop", (w) => how == "mate" ? new HudCommand.Stop(who) : null),
            ("pin", (w) => HudCapture.Capture(w, Me(w).Id)!.Life?.Wants.FirstOrDefault((want) => want.Id.EndsWith(":" + who, StringComparison.Ordinal)) is { } want ? new HudCommand.PinWant(Me(w).Id, want.Id) : null),
            ("people round", (w) => new HudCommand.Host(Me(w).Id)),
            ("play their home", (w) => how == "mate" ? null : new HudCommand.SwitchHome(w.Households.First((home) => home.MemberIds.Contains(who) || home.Id == w.Life!.Crime!.Bodies.Find((body) => body.Who == who)?.HouseholdId).Id)),
            ("next home", (w) => new HudCommand.SwitchHome(null)),
            ("tenure", (w) => new HudCommand.Tenure()),
        };
        var bad = new List<string>();
        foreach (var (name, of) in buttons)
        {
            var living = Copy(world);
            var one = Press(living, of);
            var dead = Copy(world);
            Kill(dead, who);
            var two = Press(dead, of);
            bool Fine(string line) => line.StartsWith("Bonds.Place", StringComparison.Ordinal) || line.StartsWith("Bonds.Activity", StringComparison.Ordinal);
            var come = string.Join(" ¦ ", one.Come.Where((line) => !Fine(line)).Except(two.Come).Take(4));
            var more = string.Join(" ¦ ", two.Come.Where((line) => !Fine(line)).Except(one.Come).Take(4));
            Kit.Out($"BUTTON {how} {seed} {name}: living “{one.Says}” dead “{two.Says}”{(come + more == "" ? "" : $" | only living {come} | only dead {more}")}");
            // (Ours: a house with somebody left in it is played, as that one; a house of one answers or does not, and that it is said of the living as often
            // has a count of its own, NobodyAnswersIsSaidOfTheLivingAtEveryHour. What follows from playing somebody else follows.)
            if (one.Says == "(no such button)" && two.Says == one.Says) continue;
            if (name == "next home" && (one.Says == two.Says || two.Says.StartsWith("Nobody answers at ", StringComparison.Ordinal))) continue;
            if (name == "play their home")
            {
                if (how == "alone" ? !(two.Says.StartsWith("Nobody answers at ", StringComparison.Ordinal) && two.Says.EndsWith(" just now. Try again later", StringComparison.Ordinal)) : !two.Says.StartsWith("Playing ", StringComparison.Ordinal)) bad.Add($"{name}: “{two.Says}”");
                continue;
            }
            if (one.Says != two.Says || come != "" || more != "") bad.Add($"{name}: living “{one.Says}”, dead “{two.Says}”; {come} / {more}");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>A date or a supper with somebody who lies unfound: what the screens and the button say in the hour before it and after.</summary>
    [Fact]
    public void AnEveningArrangedWithSomebodyWhoIsDead()
    {
        var (world, who) = Lane("alone", 997011, 600);
        var me = Me(world);
        me.Life!.Autonomy = "off";
        var bond = Life.BondOf(world, me.Id, who);
        var supper = Happenings.HostGathering(world, who, "supper", $"{Life.First(Kit.P(world, who))}'s supper", world.Clock.Day, 18 * 60, 20 * 60, null, new List<string> { me.Id });
        if (bond != null && supper != null) bond.MeetingId = supper.Id;
        Kit.Out($"EVENING bond {bond?.Stage} supper {supper?.Id} {supper?.State}");
        foreach (var minute in new[] { 17 * 60 + 40, 18 * 60 + 10, 19 * 60, 20 * 60 + 30 })
        {
            var living = Copy(world);
            var dead = Copy(world);
            Kill(dead, who);
            foreach (var one in new[] { living, dead }) one.Clock.Minute = minute;
            List<string> Less(List<string> one, List<string> two) { var left = two.ToList(); return one.Where((line) => !left.Remove(line)).ToList(); }
            var (a, b) = (Words(living), Words(dead));
            Kit.Out($"EVENING {Time.FormatClock(minute)} only living: {string.Join(" ¦ ", Less(a, b).Take(8))} || only dead: {string.Join(" ¦ ", Less(b, a).Take(8))}");
            foreach (var (one, name) in new[] { (living, "living"), (dead, "dead") })
            {
                var reminder = HudCapture.Capture(one, Me(one).Id)!.Reminder;
                if (reminder == null) { Kit.Out($"EVENING {Time.FormatClock(minute)} {name}: no reminder"); continue; }
                var said = Press(one, (w) => new HudCommand.GoToMeeting(reminder.EventId));
                Kit.Out($"EVENING {Time.FormatClock(minute)} {name}: “{reminder.Line}”, pressed: “{said.Says}” then {Me(one).Action?.Type} {Me(one).Action?.Label}");
            }
        }
    }

    /// <summary>The played person is killed: who goes on, what they are told and what their lists say. With housemates, alone, with a child, and as the last grown one.</summary>
    [Theory]
    [InlineData("mates", 997021)] [InlineData("alone", 997022)] [InlineData("child", 997023)]
    public void ThePlayedPersonIsKilled(string how, int seed)
    {
        var (world, other) = Lane("other", seed);
        var me = Me(world);
        if (how is "alone" or "child") foreach (var mate in world.Agents.Where((agent) => agent != me && agent.HouseholdId == me.HouseholdId).ToList()) Life.Relocate(world, mate, Kit.P(world, other).HouseholdId);
        if (how == "child") Expect.Give(world, me.Id, other, 8, "Pip");
        if (SocialModel.GroupOf(world, me.Id) != null) Actions.LeaveTalk(world, me);
        Actions.TakeNotices(world);
        var home = me.HouseholdId;
        Kit.Out($"PLAYED {how} before: {me.Id} at {home}, members {string.Join(",", Households.HouseholdById(world, home)!.MemberIds)}");
        Kill(world, me.Id);
        var now = Me(world);
        var notices = string.Join(" / ", Actions.TakeNotices(world));
        HudCapture.Invalidate(world);
        var hud = HudCapture.Capture(world, now.Id)!;
        Kit.Out($"PLAYED {how} after: {now.Id} at {now.HouseholdId}; told “{notices}”; members {string.Join(",", hud.Members.Select((row) => $"{row.Name} {row.Missing}"))}; knows {string.Join(",", hud.Bonds.Select((row) => $"{row.FirstName} {row.Stage} {row.Activity}"))}; homes {string.Join(",", hud.Homes.Select((row) => $"{row.Name}{(row.Played ? "*" : "")}"))}");
        Assert.NotEqual(me.Id, now.Id);
        Assert.Contains(hud.Homes, (row) => row.Id == home);
        // Read back, and a day and a half on: they are found, the house is closed, nobody hangs about.
        world = Copy(world);
        var end = Life.Now(world) + 36 * 60;
        var said = new List<string>();
        while (Life.Now(world) < end) { SimLoop.Simulate(world, 1); said.AddRange(Actions.TakeNotices(world).Where((line) => line.Contains(Life.First(me), StringComparison.Ordinal)).Select((line) => $"{Time.FormatClock(world.Clock.Minute)} {line}")); }
        var item = Crime.StateOf(world).Cases[^1];
        Kit.Out($"PLAYED {how} later: found {item.Found - item.At:0} min by {item.FoundBy ?? "constable"}; bodies {Crime.StateOf(world).Bodies.Count}; home there {world.Households.Exists((row) => row.Id == home)}; said {string.Join(" ¦ ", said.Take(6))}");
        Assert.Empty(Crime.StateOf(world).Bodies);
        Assert.Null(Believed.Unfound(world, me.Id));
    }

    /// <summary>A save out of the middle: somebody lies unfound, it is saved, read back, and both go on for a day and a half.</summary>
    [Theory]
    [InlineData("mate", 997031)] [InlineData("alone", 997032)] [InlineData("other", 997033)]
    public void SavedWhileSomebodyLiesUnfound(string how, int seed)
    {
        var (world, who) = Lane(how, seed);
        Kill(world, who);
        for (var n = 0; n < 3; n++) SimLoop.Simulate(world, 1);
        var text = SaveFormat.SaveWorld(world, "x");
        var back = SaveFormat.LoadWorld(text);
        Kit.Out($"UNFOUND {how} {seed} bodies {Crime.StateOf(world).Bodies.Count} at once: {string.Join("; ", ReviewSaves.Parts(text, SaveFormat.SaveWorld(back, "x")).Select((row) => row.Key + " " + row.Value))} size {text.Length / 1024} kB");
        back.Clock.TimeScale = world.Clock.TimeScale;
        var end = Life.Now(world) + 36 * 60;
        while (Life.Now(back) < end) SimLoop.Simulate(back, 1);
        BuildLife.PublishHousehold(world);
        while (Life.Now(world) < end) SimLoop.Simulate(world, 1);
        var parts = ReviewSaves.Parts(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(back, "x"));
        Kit.Out($"UNFOUND {how} {seed} a day and a half on: {(parts.Count == 0 ? "the same" : string.Join("; ", parts.Take(8).Select((row) => row.Key + " " + row.Value)))}");
        Assert.DoesNotContain(parts.Keys, (path) => !System.Text.RegularExpressions.Regex.IsMatch(path, @"occasions|meals|journal\.days"));
    }

    /// <summary>
    /// Ordinary weeks with nobody harmed: how often the People menu says of a housemate that they have not been seen, and where they truly are then.
    /// <c>REVIEW_DAILY="seed count"</c>.
    /// </summary>
    [Fact]
    public void AnOrdinaryWeek()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_DAILY") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ').Select(int.Parse).ToArray();
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            var world = Hearth.Core.Menu.NewGames.Begin(seed, null);
            if (Environment.GetEnvironmentVariable("REVIEW_DARK") is { Length: > 0 } dark) Crime.SetDark(world, dark);
            Kit.Out($"DAILY {seed} dark {Crime.DarkOf(world)} members {Households.HouseholdById(world, Me(world).HouseholdId)!.MemberIds.Count}");
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var (end, next) = (Life.Now(world) + 10 * 1440, 0.0);
            while (Life.Now(world) < end)
            {
                SimLoop.Simulate(world, 1);
                if (Life.Now(world) < next) continue;
                next = Life.Now(world) + 30;
                HudCapture.Invalidate(world);
                var me = Me(world);
                var hud = HudCapture.Capture(world, me.Id)!;
                foreach (var row in hud.Members.Where((row) => row.Id != me.Id))
                {
                    var mate = Kit.P(world, row.Id);
                    var place = Trail.PlaceOf(mate);
                    var job = Careers.JobOf(world, mate.Id)?.CareerId;
                    Kit.Out($"DAILY {seed} {world.Clock.Day:0} {Time.FormatClock(world.Clock.Minute)} mate {row.Id} {(row.Missing ?? "-").Replace(' ', '_')} at {(place == mate.HomeChunkId ? "home" : mate.Action?.Type == "shift" ? "work" : Grown.Is(mate) ? "out" : "child-out")} job {job ?? "none"} me {(Trail.PlaceOf(me) == me.HomeChunkId ? "home" : "out")} plans {world.Life?.Crime?.Plans.Count((plan) => plan.State != "over") ?? 0}");
                }
            }
        }
    }

    /// <summary>
    /// The one who did it is the player, and lays a false trace. Real cases; the same lane without it, with it, and with it after going through their
    /// own things and putting the place straight; worked by the constable and by a resident officer for two weeks. <c>REVIEW_PLANT="seed count"</c>.
    /// </summary>
    [Fact]
    public void AFalseTrace()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_PLANT") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ').Select(int.Parse).ToArray();
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            if (NaturalCases.Natural(seed, 1).FirstOrDefault() is not { } real) { Kit.Out($"PLANT {seed} empty"); continue; }
            foreach (var what in new[] { "nothing", "plant", "all" })
                foreach (var how in new[] { "town", "resident" })
                {
                    BuildLife.ResetPublished();
                    var world = SaveFormat.LoadWorld(real.Save);
                    world.Clock.TimeScale = Time.PACE_SCALE[3];
                    var state = world.Life!.Crime!;
                    state.Calm = double.MaxValue;
                    var item = Crime.CaseOf(world, real.CaseId)!;
                    var doer = Kit.P(world, real.Doer);
                    var officer = world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != real.Doer && agent.Id != real.Victim && Crime.MayLead(world, item.Id, agent.Id) == null && !Disposition.Has(agent, "loner"))
                        .OrderBy((agent) => Life.Hash(world, agent.Id, "review-officer")).FirstOrDefault();
                    if (officer == null) continue;
                    foreach (var agent in world.Agents) agent.Role = agent == doer ? "player" : "resident";
                    if (how == "resident") Kit.Detective(world, officer, false);
                    var start = Life.Now(world);
                    var done = new List<string>();
                    string? rival = null;
                    var errands = what == "nothing" ? new Queue<string>() : new Queue<string>(what == "plant" ? new[] { "plant" } : new[] { "burn", "clean", "clean", "plant" });
                    var (ended, solved, framed) = ("open", -1.0, "");
                    var arrests = new HashSet<string>();
                    while (Life.Now(world) < start + 14 * 1440)
                    {
                        if (item.Errand == null && errands.Count > 0 && world.Agents.Contains(doer) && !Law.Kept(world, doer.Id))
                        {
                            var next = errands.Dequeue();
                            string? to = null;
                            if (next == "plant")
                            {
                                // (They have been in each other's houses, as neighbours are.)
                                foreach (var other in world.Agents.Where((other) => other != doer && other.Id != real.Victim && Grown.Is(other))) Life.Remember(world, doer, "visited", $"Looked in on {Life.First(other)}", other.Id, 0.1, 40);
                                to = After.Of(world, doer)?.Choices.FirstOrDefault((choice) => choice.Id == "plant" && choice.Not == null)?.To;
                                rival = to;
                                if (to == null) { done.Add("nobody to lay it on"); continue; }
                            }
                            done.Add($"{next}:{After.Do(world, doer, next, to) ?? "went"}");
                        }
                        var hearing = item.Hearing is { Guilty: null } set ? set : null;
                        SimLoop.Simulate(world, 1);
                        Actions.TakeNotices(world);
                        foreach (var row in state.Custody.Where((row) => row.CaseId == item.Id)) arrests.Add(row.Who);
                        if (hearing is { Guilty: true }) { solved = (Life.Now(world) - start) / 1440; ended = hearing.Who == real.Doer ? "right" : "WRONG"; break; }
                    }
                    var laid = state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Planted == true);
                    var found = state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Planted == true && clue.State == "found");
                    var weight = world.Agents.Contains(doer) ? Law.Weigh(world, item, doer.Id) : null;
                    Kit.Out($"PLANT {seed} {real.Kind} {real.Way} {what} {how} {ended} day {solved:0.0} arrested {string.Join(",", arrests.Select((id) => id == real.Doer ? "DOER" : id == rival ? "FRAMED" : "other"))} laid {laid} found {found} doer {weight?.Total} means {weight?.Means:0.00} framed {(rival != null && world.Agents.Exists((agent) => agent.Id == rival) ? Law.Weigh(world, item, rival).Total : -1)} state {item.State} why {(weight == null || ended == "right" ? "-" : Law.MayArrest(world, item.Id, doer.Id, Crime.TOWN) ?? "could be arrested")} did {string.Join(",", done)}");
                }
        }
    }

    /// <summary>Saves of older versions read here, and gone on with for four days. <c>REVIEW_OLD=folder</c> of saves.</summary>
    [Fact]
    public void AnOldSave()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_OLD") is not { Length: > 0 } folder) return;
        var bad = new List<string>();
        foreach (var file in System.IO.Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            BuildLife.ResetPublished();
            var name = System.IO.Path.GetFileNameWithoutExtension(file);
            try
            {
                var world = SaveFormat.LoadWorld(System.IO.File.ReadAllText(file));
                var state = world.Life?.Crime;
                var dark = Crime.DarkOf(world);
                HudCapture.Invalidate(world);
                var hud = HudCapture.Capture(world, Me(world).Id)!;
                var bodies = state?.Bodies.Select((body) => $"{body.Name} left {body.Left != null}").ToList() ?? new();
                Kit.Out($"OLD {name} day {world.Clock.Day:0} dark {dark} people {world.Agents.Count} bodies {string.Join(",", bodies)} cases {string.Join(",", state?.Cases.Select((one) => one.State) ?? Array.Empty<string>())} members {string.Join(",", hud.Members.Select((row) => $"{row.Name} {row.Missing}"))}");
                var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
                var parts = ReviewSaves.Parts(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(again, "x"));
                if (parts.Count > 0) bad.Add($"{name} twice: {string.Join("; ", parts.Keys.Take(5))}");
                world.Clock.TimeScale = Time.PACE_SCALE[3];
                var end = Life.Now(world) + 4 * 1440;
                while (Life.Now(world) < end) SimLoop.Simulate(world, 1);
                HudCapture.Invalidate(world);
                HudCapture.Capture(world, Me(world).Id);
                Kit.Out($"OLD {name} four days on: people {world.Agents.Count} bodies {world.Life?.Crime?.Bodies.Count} cases {string.Join(",", world.Life?.Crime?.Cases.Select((one) => one.State) ?? Array.Empty<string>())} money {(world.Economy != null)} dark {Crime.DarkOf(world)}");
                if (world.Life?.Crime?.Bodies.Count > 0) bad.Add($"{name}: still unfound after four days");
            }
            catch (Exception wrong) { bad.Add($"{name}: {wrong.GetType().Name} {wrong.Message}"); }
        }
        foreach (var line in bad) Kit.Out($"OLD WRONG {line}");
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
