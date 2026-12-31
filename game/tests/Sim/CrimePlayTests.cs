using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Whole stories, played as a player plays them: by the cards, the notices and the duty board alone, with the lane going on around
/// them. What is on the screen is written out in its very words (run with a detailed logger to read it).
/// </summary>
[Collection("Walk field")]
public class CrimePlayTests : IDisposable
{
    readonly ITestOutputHelper output;
    public CrimePlayTests(ITestOutputHelper output) => this.output = output;
    public void Dispose() { BuildLife.ResetPublished(); Hearth.Core.Building.Occupy.SetWalkField(null); }

    const string DOER = CrimePathTests.DOER, TARGET = CrimePathTests.TARGET;
    static Agent P(World world, string id) => CrimeSample.P(world, id);
    static CrimeState S(World world) => world.Life!.Crime!;

    /// <summary>What a player has on the screen of all this. Only what is new is written.</summary>
    sealed class Screen
    {
        public readonly List<string> Lines = new();
        readonly Dictionary<string, string> last = new();
        readonly HashSet<string> told = new();
        public Agent Me(World world) => world.Agents.First((agent) => agent.Role == "player");

        string? group;
        public string Board(IEnumerable<DutyChoice> rows)
        {
            group = null;
            return string.Join("", rows.Select((row) => (row.Group != group ? $"\n      {group = row.Group}" : "") + $"\n        {(row.NoteOnly ? "·" : ">")} {row.Label}{(row.Detail != null ? $" — {row.Detail}" : "")}"));
        }

        public void Say(World world, string line) => Lines.Add($"   [day {world.Clock.Day:0} {Time.FormatClock(world.Clock.Minute)}] {line}");

        void Card(World world, string id, string? text)
        {
            if (text == null) { if (last.Remove(id)) Say(world, $"({id} is gone)"); return; }
            if (last.TryGetValue(id, out var was) && was == text) return;
            last[id] = text;
            Say(world, $"{id.ToUpperInvariant()}: {text}");
        }

        static string Choices(IEnumerable<CrimeChoice> choices) => string.Join("", choices.Select((row) => $"\n        > {row.Label} — {row.Hint}{(row.Not != null ? $" [not now: {row.Not}]" : "")}"));

        public void Look(World world)
        {
            var me = Me(world);
            foreach (var text in Actions.TakeNotices(world)) Say(world, $"NOTICE: {text}");
            Card(world, "plan card", PlotCards.Of(world, me) is { } plan
                ? $"{Family.NameOf(world, plan.Target)}. {plan.Over}. {plan.Next}. [{plan.State}, way {plan.Way ?? "-"}] "
                    + string.Join(", ", plan.Steps.Select((step) => $"{Plots.StepName(step.Id)}: {step.State}")) + string.Join("", plan.Choices.Select((row) => $"\n        > {row.Label} — {row.Note}{(row.Not != null ? $" [not now: {row.Not}]" : "")}"))
                    + $"\n        risk {plan.Risk:0.0}: {string.Join("; ", plan.Why.Select((row) => (row.Worse ? "+ " : "- ") + row.Text))}" : null);
            foreach (var other in Family.GrownAt(world, me.HouseholdId).Concat(new[] { me }).DistinctBy((agent) => agent.Id))
                Card(world, $"danger card {Life.First(other)}", Danger.Cards(world).FirstOrDefault((card) => card.Target == other.Id) is { } danger
                    ? $"{string.Join("; ", danger.Signs.Select((sign) => sign.Text))}{string.Join("", danger.Out.Select((way) => $"\n        > {way.Label} — {way.Note}"))}" : null);
            Card(world, "asked", After.Waiting(world) is { } asked ? $"{asked.Title} | {asked.Cause} | {asked.Text}{Choices(asked.Choices)}\n        {asked.By}" : null);
            Card(world, "after card", After.Of(world, me) is { } after ? $"{after.Title} | {after.Cause} | {after.Text}{Choices(after.Choices)}" : null);
            Card(world, "custody card", Jail.Card(world, me.Id) is { } jail
                ? $"{jail.State}, {jail.Days:0} days, served {Math.Floor(jail.Served)}, conduct {Math.Round(jail.Conduct / 10) * 10}, way {jail.Way}{(jail.Early ? ", may be out early" : "")}, visitors {string.Join(" ", jail.Visitors)}{string.Join("", jail.Choices.Select((row) => $"\n        > {row.Label}{(row.Not != null ? $" [not now: {row.Not}]" : "")}"))}{(jail.MayGoOn ? "\n        > (go on with the household)" : "")}" : null);
            Card(world, "scene", Crime.Scenes(world) is { Count: > 0 } scenes ? string.Join(", ", scenes.Select((scene) => $"{scene.Kind} at {scene.Place}")) : null);
            foreach (var mood in me.Life!.Moodlets.Where((mood) => mood.Id.StartsWith("dark:") || mood.Id.StartsWith("jail:") || mood.Id.StartsWith("petty:")))
                if (told.Add($"mood {mood.Label}")) Say(world, $"feeling: {mood.Label} ({mood.Value:0})");
            foreach (var row in world.Life!.Journal?.Today.Where((row) => row.Kind == "dark") ?? Enumerable.Empty<JournalEntry>())
                if (told.Add($"journal {row.Text}")) Say(world, $"journal: {row.Text}");
        }

        public bool Play(World world, double days, Func<bool> until, System.Action? each = null, double step = 0.5)
        {
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var end = Life.Now(world) + days * 1440;
            while (Life.Now(world) < end)
            {
                if (until()) { Look(world); return true; }
                SimLoop.Simulate(world, step);
                each?.Invoke();
                if (!world.Agents.Exists((agent) => agent.Role == "player")) return false;
                Look(world);
            }
            return false;
        }
    }

    /// <summary>Play the story with one luck after another until it goes all the way, and write out that one.</summary>
    void Story(string title, int from, int most, Func<int, Screen, string?> play)
    {
        var ended = new List<string>();
        for (var n = from; n < from + most; n++)
        {
            BuildLife.ResetPublished();
            var screen = new Screen();
            var why = play(n, screen);
            if (why != null)
            {
                ended.Add($"{n}: {why}");
                if (Environment.GetEnvironmentVariable("HEARTH_PLAYS") == "all") foreach (var line in screen.Lines.TakeLast(60)) output.WriteLine($"PLAY({n}) {line}");
                continue;
            }
            output.WriteLine($"PLAY {title}, luck {n} (before it: {string.Join("; ", ended)})");
            foreach (var line in screen.Lines) output.WriteLine($"PLAY {line}");
            return;
        }
        Assert.Fail($"{title}: never went all the way. {string.Join("; ", ended)}");
    }

    // ---- (a) the player does it

    [Fact]
    public void ThePlayerPlansItIsSeenPaysIsCaughtServesAndComesHome() => Story("the player does it", 18, 16, (n, screen) =>
    {
        var world = CrimePathTests.Bad();
        // (With nothing coming up between neighbours meanwhile: this is one lane, played again and again for the plan's own cards. Both together is CrimeAndStoriesTests.)
        (Director.StateOf(world).NextAt, Director.StateOf(world).NextOwn) = (1e9, 1e9);
        CrimePathTests.MakePlayer(world, DOER);
        var me = P(world, DOER);
        Life.Spend(world, me, Life.PurseOf(world, me) - 80);
        // (Somebody on this lane would rather have a few marks than a clear conscience; who it is, and what they see, the days decide.)
        foreach (var other in world.Agents.Where((agent) => agent.Id is not (DOER or TARGET))) if (!Disposition.Has(other, "ambitious")) other.Life!.Traits = new() { "ambitious", "lazy" };
        S(world).NextId += 13 * n;
        foreach (var (target, over) in PlotCards.Thoughts(world, me)) screen.Say(world, $"THOUGHTS: dark thoughts about {Family.NameOf(world, target)}: {over}");
        var (plan, why) = Plots.Begin(world, me, P(world, TARGET));
        Assert.True(plan != null, why);
        plan!.Id = $"p{900 + n}";
        screen.Look(world);
        foreach (var step in new[] { "habits", "way", "alibi" })
        {
            string? Not() => PlotCards.Of(world, me)?.Choices.FirstOrDefault((row) => row.Step == step && row.Way is null or "candlestick")?.Not;
            for (var tries = 0; tries < 5 && !Plots.Done(plan, step); tries++)
            {
                if (!screen.Play(world, 3, () => plan.State != "planning" || Not() == null && Plots.Free(world, me))) return $"{step}: {Not()}";
                screen.Say(world, $"-- the player chooses: {step}");
                if (PlotCards.Do(world, me, step, step == "way" ? "candlestick" : null) is { } refused) { screen.Say(world, $"refused: {refused}"); continue; }
                screen.Play(world, 1, () => plan.Errand == null);
            }
            if (!Plots.Done(plan, step)) return $"{step} never done";
        }
        if (!screen.Play(world, 8, () => plan.State == "over") || plan.End != "killing") return $"ended {plan.End ?? "never"}";
        var item = Crime.CaseOf(world, plan.CaseId)!;
        if (!screen.Play(world, 9, () => item.Press != null || item.State == "charged") || item.Press == null) return "nobody asked";
        screen.Say(world, "-- the player pays");
        if (After.Do(world, me, "pay") is { } no) return no;
        screen.Look(world);
        if (!screen.Play(world, 24, () => Law.Kept(world, DOER))) return $"not caught ({item.State})";
        if (!screen.Play(world, 3, () => Law.CustodyOf(world, DOER)?.State != "held") || !Law.Kept(world, DOER)) return "let go by the hearing";
        screen.Say(world, "-- the player works in the laundry, and writes");
        Assert.Null(Jail.Do(world, me, "work"));
        if (Jail.Card(world, DOER)!.Choices.FirstOrDefault((row) => row.Id == "letter" && row.Not == null) is { } letter) Assert.Null(Jail.Do(world, me, "letter", letter.To));
        if (!screen.Play(world, 24, () => !Law.Kept(world, DOER))) return "never out";
        if (!screen.Play(world, 3, () => Trail.PlaceOf(me) == me.HomeChunkId)) return "not home";
        foreach (var said in Repute.Of(world, DOER)) screen.Say(world, $"person card: {said.Label} ({said.Reason})");
        Assert.Contains(Repute.Of(world, DOER), (said) => said.Id == "jailed");
        screen.Play(world, 2, () => false);
        Assert.Equal("parole", Law.CustodyOf(world, DOER)?.State);
        return null;
    });

    // ---- (b) it is meant for the player

    static (World World, Plan Plan) Meant(int n)
    {
        var world = CrimePathTests.Bad();
        CrimePathTests.MakePlayer(world, TARGET);
        var plan = CrimePathTests.Begin(world);
        plan.Id = $"p{900 + n}";
        return (world, plan);
    }

    // (Nothing softens her but what the player does.)
    static void Set(World world, Plan plan) { if (plan.State != "over") { CrimePathTests.Hold(world, 90); plan.Doubt = Math.Min(plan.Doubt, 45); } }

    [Fact]
    public void ThePlayerSeesItComingAndTellsThePolice() => Story("the player is warned", 1, 16, (n, screen) =>
    {
        var (world, plan) = Meant(n);
        if (!screen.Play(world, 14, () => plan.State == "over" || Danger.Cards(world).Any((card) => card.Signs.Any((sign) => sign.About != null)), () => Set(world, plan))) return "no sign that names anybody";
        if (plan.State == "over") return $"ended {plan.End}";
        screen.Say(world, "-- the player tells the police");
        var item = Danger.TellPolice(world, P(world, TARGET));
        if (item == null) return "nothing to tell";
        // (And again, if it goes on after they have put it away.)
        void Again()
        {
            if (Danger.Cards(world).FirstOrDefault()?.Out.Any((way) => way.Label.Contains("goes on")) != true) return;
            screen.Say(world, "-- the player tells them that it goes on");
            Danger.TellPolice(world, P(world, TARGET));
        }
        if (!screen.Play(world, 16, () => plan.State == "over", Again))
        {
            screen.Say(world, $"(still {plan.State}, doubt {plan.Doubt:0}, case {item.State}, said {string.Join(",", item.Statements.Select((row) => row.Who))}, names {string.Join(",", item.Suspects.Select((row) => row.Who))}, lead {item.Lead})");
            return $"still {plan.State}";
        }
        screen.Say(world, $"(ended {plan.End}, doubt {plan.Doubt:0}, case {item.State}, names {string.Join(",", item.Suspects.Select((row) => row.Who))})");
        if (plan.End != "warned") return $"ended {plan.End}";
        Assert.Contains(world.Agents, (agent) => agent.Id == TARGET);
        Assert.DoesNotContain(S(world).Cases, (row) => row.Kind is "attempt" or "killing");
        screen.Play(world, 1, () => false);
        Assert.Empty(Danger.Cards(world));
        return null;
    });

    [Fact]
    public void ThePlayerIsAttackedAndLives() => Story("the player gets away", 1, 24, (n, screen) =>
    {
        var (world, plan) = Meant(n);
        if (!screen.Play(world, 20, () => plan.State == "over" || !world.Agents.Exists((agent) => agent.Id == TARGET), () => Set(world, plan))) return $"nothing in 20 days ({plan.State})";
        if (plan.End != "attempt" || P(world, TARGET).Role != "player") return $"ended {plan.End}";
        Assert.True(S(world).Signs.Count > 0 || screen.Lines.Any((line) => line.Contains("DANGER")), "never out of the blue");
        var item = Crime.CaseOf(world, plan.CaseId)!;
        if (!screen.Play(world, 16, () => item.State == "solved")) return $"never solved ({item.State})";
        screen.Play(world, 0.3, () => false);
        Assert.Equal(DOER, item.Hearing!.Who);
        return null;
    });

    // ---- (c) the player is the police

    void Police(string title, bool careful) => Story(title, 1, 12, (n, screen) =>
    {
        const string OFFICER = "mira";
        var tries = 0;
        var (world, plan) = CrimeDeedTests.Going("attempt", n % 2 == 0 ? "stairs" : "candlestick", OFFICER, (lane) => tries++ >= n / 2);
        world.Town!.Costs = true;
        PoliceDay.Register(world);
        var me = P(world, OFFICER);
        Careers.TakeOn(world, me, Careers.Police);
        for (var i = 0; i < 3; i++) Careers.StepUp(world, me);
        Skills.Practice(me, "logic", 60);
        Skills.Practice(me, "charisma", 45);
        S(world).Calm = double.MaxValue;
        var item = Crime.CaseOf(world, plan.CaseId)!;
        Crime.Reported(world, item, TARGET);
        // (Another who is on the force would take the case off the player's hands: here there is only the one.)
        var came = -1.0;
        var board = "";
        void Shift()
        {
            var minute = world.Clock.Minute;
            if (minute is >= 480 and < 510 && came != world.Clock.Day && Commute.Today(world, me) != null)
            {
                came = world.Clock.Day;
                Actions.CancelAction(world, me);
                (me.X, me.Z, me.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);
                Actions.AttendWork(world, me, Station.Id, "follow");
                screen.Say(world, "-- on shift");
            }
            if (me.Action is not { Type: "shift", WorkplaceId: Station.Id, PoliceOrder: null, Waypoints: null } || minute > 930) return;
            var choices = PoliceDay.View(world)!.Choices.Where((row) => row.Id.Contains('|')).ToList();
            var text = screen.Board(choices.Take(26)) + (choices.Count > 26 ? $"\n        … {choices.Count - 26} more" : "");
            DutyChoice? First(string kind, Func<DutyChoice, bool>? also = null) => choices.FirstOrDefault((row) => !row.NoteOnly && row.Id.StartsWith(kind + "|", StringComparison.Ordinal) && also?.Invoke(row) != false);
            var pick = First("take", (row) => row.Group!.Contains("attempt") || row.Group.Contains("killing")) ?? First("arrest", (row) => careful ? row.Detail?.StartsWith("Enough", StringComparison.Ordinal) == true : row.Detail?.Contains("can arrest now") == true || row.Detail?.StartsWith("Enough", StringComparison.Ordinal) == true)
                ?? First("name") ?? First("statement");
            if (careful) pick ??= First("lab") ?? First("search", (row) => row.Id.EndsWith("/ground", StringComparison.Ordinal) || row.Id.EndsWith("/way", StringComparison.Ordinal)) ?? First("compare", (row) => row.Id.Contains("|clever|")) ?? First("tone");
            pick ??= First("more", (row) => row.Label.StartsWith("Ask further", StringComparison.Ordinal));
            if (careful) pick ??= First("search") ?? First("follow");
            if (pick == null) return;
            if (board == "" || pick.Id.StartsWith("arrest", StringComparison.Ordinal)) screen.Say(world, $"DUTY BOARD:{text}");
            board = text;
            screen.Say(world, $"-- the player picks: {pick.Label}{(pick.Detail != null ? $" — {pick.Detail}" : "")}");
            PoliceDay.Order(world, pick.Id);
        }
        if (!screen.Play(world, 14, () => item.Hearing != null, Shift, 0.25)) return $"nobody charged ({item.State})";
        if (!screen.Play(world, 3, () => item.Hearing?.Guilty != null || item.State == "open", null, 0.25) || item.Hearing?.Guilty is not bool guilty) return "no hearing";
        screen.Play(world, 0.4, () => false);
        foreach (var row in Crime.EventsSince(world, 0).TakeLast(5)) screen.Say(world, $"case events: {row.Kind}: {row.Text}");
        if (careful != guilty) return $"the hearing: {(guilty ? "guilty" : "not enough")}";
        if (careful) Assert.Equal(DOER, item.Hearing.Who);
        else Assert.Equal("open", item.State);
        return null;
    });

    /// <summary>A constable's ordinary weeks: whatever the lane brings, worked off the board, the first thing on it first.</summary>
    [Fact]
    public void AConstablesOrdinaryWeeks() => Story("the constable", 1, 4, (n, screen) =>
    {
        var world = CrimeSample.NewGame(63000 + n, null);
        Life.Ensure(world);
        Crime.SetDark(world, "off");
        var me = screen.Me(world);
        PoliceDay.Register(world);
        Careers.TakeOn(world, me, Careers.Police);
        Careers.StepUp(world, me);
        double came = -1;
        var shown = new HashSet<string>();
        void Shift()
        {
            var minute = world.Clock.Minute;
            if (minute is >= 480 and < 510 && came != world.Clock.Day && Commute.Today(world, me) != null)
            {
                came = world.Clock.Day;
                Actions.CancelAction(world, me);
                (me.X, me.Z, me.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);
                Actions.AttendWork(world, me, Station.Id, "follow");
            }
            if (me.Action is not { Type: "shift", WorkplaceId: Station.Id, PoliceOrder: null, Waypoints: null } || minute > 930) return;
            var choices = PoliceDay.View(world)!.Choices.Where((row) => row.Id.Contains('|')).ToList();
            var pick = choices.FirstOrDefault((row) => !row.NoteOnly);
            if (pick == null) return;
            // (The board of each case when it is new, and when something can be done about somebody.)
            var key = pick.Group + (choices.Any((row) => row.Group == pick.Group && row.Id.StartsWith("settle|", StringComparison.Ordinal)) ? "/settle" : "");
            if (shown.Add(key)) screen.Say(world, $"DUTY BOARD:{screen.Board(choices.Where((row) => row.Group == pick.Group).Take(24))}");
            screen.Say(world, $"-- the player picks: {pick.Label}");
            PoliceDay.Order(world, pick.Id);
        }
        screen.Play(world, 21, () => S(world).Cases.Count((row) => row.Settled != null && row.Settled != "returned") >= 2, Shift, 0.25);
        foreach (var row in Crime.EventsSince(world, 0)) screen.Say(world, $"case events: {row.Kind}: {row.Text}");
        return S(world).Cases.Count((row) => row.Settled != null && row.Settled != "returned") >= 2 ? null : "too quiet";
    });

    [Fact]
    public void ThePlayerWorksACaseToTheEndAndIsRight() => Police("the detective is right", true);

    [Fact]
    public void ThePlayerArrestsOnTooLittle() => Police("the detective is hasty", false);
}
