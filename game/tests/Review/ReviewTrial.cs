using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>
/// Justice, by a player who only ever reads the duty board and presses its lines. <c>REVIEW_TRIAL="first count [days]"</c>: a sealed case each
/// (<see cref="NaturalCases"/>), worked three ways on copies. "patient" goes through everything the board offers and charges somebody last;
/// "prompt" charges the moment the board says there is enough for a hearing; "critic" is <see cref="PoliceRound.Next"/>, for old seeds.
/// </summary>
[Collection("Walk field")]
public class ReviewTrial : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    [Fact]
    public void Justice()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_TRIAL") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ').Select(int.Parse).ToArray();
        var days = parts.Length > 2 ? parts[2] : 10;
        for (var seed = parts[0]; seed < parts[0] + parts[1]; seed++)
        {
            BuildLife.ResetPublished();
            if (NaturalCases.Natural(seed, 1).FirstOrDefault() is not { } real) { Kit.Out($"JUST {seed} empty"); continue; }
            var world = SaveFormat.LoadWorld(real.Save);
            var item = Crime.CaseOf(world, real.CaseId)!;
            Traces(world, item, seed);
            // (And as it stands three hours after the deed, when everybody has come in who will: on a copy, with every sample read and everybody asked.)
            BuildLife.ResetPublished();
            if (Environment.GetEnvironmentVariable("REVIEW_ASK") != "0") {
            var late = SaveFormat.LoadWorld(real.Save);
            late.Clock.TimeScale = Time.PACE_SCALE[3];
            var then = Crime.CaseOf(late, real.CaseId)!;
            while (Life.Now(late) < then.At + 200) SimLoop.Simulate(late, 1);
            Traces(late, then, seed, "LATE");
            Told(SaveFormat.LoadWorld(SaveFormat.SaveWorld(late, "x")), real.CaseId, seed);
            Asked(late, then, seed);
            }
            BuildLife.ResetPublished();
            var officer = world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != real.Doer && agent.Id != real.Victim && Crime.MayLead(world, item.Id, agent.Id) == null && !Disposition.Has(agent, "loner"))
                .OrderBy((agent) => Life.Hash(world, agent.Id, "review-officer")).FirstOrDefault();
            if (officer == null) { Kit.Out($"JUST {seed} unstaffed"); continue; }
            foreach (var how in new[] { "patient", "critic", "resident", "town" })
            {
                // (The old way only where it was asked for: its own choice of officer.)
                var who = officer.Id;
                Kit.Out($"JUST {seed} {real.Kind} {real.Way} story {item.Story:0} best {real.Best:0} innocent {real.Innocent:0} {how} {Work(real, who, how, parts.Length > 2 || how == "patient" ? days : 7, seed)}");
            }
        }
    }

    /// <summary>What there is, whom it points at, and whether it is so: for what the wording gives away.</summary>
    static void Asked(World world, Case item, int seed)
    {
        var names = (world.Life!.Family?.People ?? new()).ToDictionary((person) => person.Id, (person) => person.Name.Split(' ')[0]);
        foreach (var agent in world.Agents) names[agent.Id] = Life.First(agent);
        foreach (var agent in world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != item.Victim))
            foreach (var topic in new[] { "where", "saw", "heard" })
            {
                if (Detecting.Ask(world, item.Id, agent.Id, Crime.TOWN, topic, "calm", 0.9).Statement is not { } said) continue;
                var text = said.Clues.Count > 0 ? "tells something" : Kit.Shape(world, names, said.Text, agent.Id, item.Victim);
                Kit.Out($"ASK {seed} {(agent.Id == item.Doer ? "doer" : "innocent")} {topic} {(said.Uneasy ? "uneasy" : "calm")} | {text}");
            }
    }

    /// <summary>One line for each thing somebody tells: who tells it, of whom, how far from the hour of the deed, whether it is so, and how it sits with where they say they were. And one line for each person.</summary>
    static void Told(World world, string caseId, int seed)
    {
        var item = Crime.CaseOf(world, caseId)!;
        var names = (world.Life!.Family?.People ?? new()).ToDictionary((person) => person.Id, (person) => person.Name.Split(' ')[0]);
        foreach (var agent in world.Agents) names[agent.Id] = Life.First(agent);
        string? At(string who, double at) => Crime.StateOf(world).Trail.Concat(item.Stays).LastOrDefault((stay) => stay.Who == who && stay.From <= at + 1 && stay.Until >= at - 1)?.Place;
        var number = 0;
        foreach (var agent in world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != item.Victim).ToList())
        {
            var side = agent.Id == item.Doer ? "doer" : "innocent";
            var line = $"PERSON {seed} {side} n{number++}";
            string? claims = null;
            foreach (var topic in new[] { "where", "saw", "heard" })
            {
                if (Detecting.Ask(world, item.Id, agent.Id, Crime.TOWN, topic, "calm", 0.6).Statement is not { } said) { line += $" {topic}=none"; continue; }
                if (topic == "where") { claims = said.Claims; line += $" where={(claims == null ? "lost" : claims == agent.HomeChunkId ? "home" : claims == "cinder-street" ? "lane" : claims == item.Place ? "there" : "other")}:{(said.Uneasy ? "uneasy" : "calm")}"; continue; }
                line += $" {topic}={said.Clues.Count}:{(said.Uneasy ? "uneasy" : "calm")}";
                foreach (var id in said.Clues)
                {
                    var clue = Crime.ClueOf(world, id)!;
                    var mine = At(agent.Id, clue.At);
                    var theirs = clue.Points == null ? null : At(clue.Points, clue.At);
                    var outside = theirs == "cinder-street" || theirs != null && theirs == clue.Place;
                    Kit.Out($"TOLD {seed} {side} n{number - 1} {topic} of {(clue.Points == null ? "nobody" : clue.Points == item.Doer ? "doer" : "innocent")} {clue.Source.Split(':')[0]}{(clue.Mistaken == true ? "-mistaken" : "")} at {clue.At - item.At:0} {clue.Strength:0.00} claims {(claims == null ? "lost" : claims == agent.HomeChunkId ? "home" : claims == "cinder-street" ? "lane" : "other")} was {(mine == null ? "?" : mine == agent.HomeChunkId ? "home" : mine == "cinder-street" ? "lane" : mine == item.Place ? "there" : "other")} so {(clue.Source != "sight" || clue.Points == null ? "-" : theirs == null ? "?" : outside ? "yes" : $"no")} | {Kit.Shape(world, names, clue.Text, clue.Points ?? "", item.Victim)}");
                }
            }
            Kit.Out(line);
        }
    }

    static void Traces(World world, Case item, int seed, string tag = "TRACE")
    {
        var names = (world.Life!.Family?.People ?? new()).ToDictionary((person) => person.Id, (person) => person.Name.Split(' ')[0]);
        foreach (var agent in world.Agents) names[agent.Id] = Life.First(agent);
        foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id))
        {
            var about = clue.Points ?? "";
            Kit.Out($"{tag} {seed} {(clue.Points == null ? "nobody" : clue.Points == item.Doer ? "doer" : "innocent")} {clue.Kind}/{clue.Shows}/{clue.Strength:0.00}/{clue.Source.Split(':')[0]}{(clue.Mistaken == true ? "/mistaken" : "")}/{clue.At - item.At:0}/{(clue.Lab == true ? "lab" : "plain")} | {Kit.Shape(world, names, clue.Text, about, item.Victim)} | {Kit.Shape(world, names, clue.Reading ?? "", about, item.Victim)}");
        }
    }

    static string Work(NaturalCases.Real real, string officerId, string how, int days, int seed)
    {
        BuildLife.ResetPublished();
        var world = SaveFormat.LoadWorld(real.Save);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var state = world.Life!.Crime!;
        state.Calm = double.MaxValue;
        var me = Kit.P(world, officerId);
        var hands = how is "patient" or "critic";
        if (how != "town") Kit.Detective(world, me, hands);
        if (how == "resident") foreach (var agent in world.Agents) agent.Role = "resident";
        var item = Crime.CaseOf(world, real.CaseId)!;
        var start = Life.Now(world);
        double next = start, shift = -1;
        var (blocked, orders, refused) = (0, 0, 0);
        var (led, lost) = (false, 0);
        var story = new List<string>();
        var hearings = new List<string>();
        var ended = "open";
        var heard = 0;
        var solved = -1.0;
        string Hour() => $"{Math.Floor(world.Clock.Day):0} {Time.FormatClock(world.Clock.Minute)}";
        while (Life.Now(world) < start + days * 1440)
        {
            var now = Life.Now(world);
            var minute = world.Clock.Minute;
            if (hands && shift != world.Clock.Day && minute is >= 460 and < 870 && Town.WorkDay(Careers.Police, world.Clock.Day)) { shift = world.Clock.Day; Actions.AttendWork(world, me, Station.Id, "follow"); }
            if (hands && me.Action is { Type: "shift", WorkplaceId: Station.Id, Waypoints: null, PoliceOrder: null } && now >= next)
            {
                next = now + 3;
                if (how == "critic") { if (Crime.File(world, item.Id) is { } file) PoliceRound.Next(world, me, file, true); }
                else if (Pick(world, item.Id, how, now - start) is { } pick)
                {
                    orders++;
                    var quick = pick.Id.StartsWith("tone|", StringComparison.Ordinal) || pick.Id.StartsWith("more|", StringComparison.Ordinal);
                    if (!quick) story.Add($"{Hour()} > {pick.Label}{(pick.Detail != null ? $" ({pick.Detail})" : "")}");
                    Duties.ChooseDuty(world, Station.Id, pick.Id);
                    if (quick) next = now;
                    else if (me.Action?.PoliceOrder == null) { refused++; next = now + 20; }
                }
            }
            var order = me.Action?.PoliceOrder;
            // (The file was theirs, and has gone to somebody else.)
            if (item.Lead == me.Id) led = true; else if (led) { led = false; lost++; }
            // (Who stands how, just before a hearing is held.)
            var hearing = item.State == "charged" && item.Hearing is { Guilty: null } set && set.At - now is < 12 and > -40 ? item.Hearing : null;
            var before = hearing != null ? Standing(world, item) : "";
            SimLoop.Simulate(world, 1);
            if (order != null && me.Action?.PoliceOrder == null && me.Action?.Label == "The way is blocked") blocked++;
            foreach (var said in Actions.TakeNotices(world)) story.Add($"{Hour()} {said}");
            if (hearing is { Guilty: { } guilty })
            {
                heard++;
                hearings.Add($"[{(hearing.Who == real.Doer ? "right" : "WRONG")} {(guilty ? "guilty" : "free")} {hearing.Proof:0} day {(now - start) / 1440:0.0} of {before}]");
                if (guilty) { solved = (now - start) / 1440; ended = hearing.Who == real.Doer ? "right" : "WRONG"; break; }
            }
        }
        var arrests = state.Custody.Where((row) => row.CaseId == item.Id).Select((row) => row.Who).Distinct().ToList();
        if (ended == "WRONG" || Environment.GetEnvironmentVariable("REVIEW_TELL") == "1")
        {
            Kit.Out($"TELL {seed} {how} TRUTH {real.Doer} did it to {real.Victim}, {real.Way}, {real.Place}, at {real.Hour}, care {real.Care:0.00}");
            foreach (var line in story) Kit.Out($"TELL {seed} {how} {line}");
            foreach (var line in PoliceDay.View(world)!.Choices.Where((choice) => choice.NoteOnly)) Kit.Out($"TELL {seed} {how} BOARD {line.Label}");
            foreach (var row in Crime.File(world, item.Id)!.Suspects) Kit.Out($"TELL {seed} {how} SUSPECT {row.Who} {row.State} {row.Weight.Total} m{row.Weight.Motive:0.00} c{row.Weight.Chance:0.00} w{row.Weight.Means:0.00} vouched {row.Weight.Vouched} acquitted {row.Acquitted} risks {string.Join("; ", row.Risks)}");
            foreach (var clue in state.Clues.Where((clue) => clue.CaseId == item.Id)) Kit.Out($"TELL {seed} {how} CLUE {clue.State} {clue.Kind}/{clue.Shows} {clue.Strength:0.00} points {clue.Points} holder {clue.Holder} src {clue.Source}{(clue.Mistaken == true ? " MISTAKEN" : "")}: {clue.Text} / {clue.Reading}");
            foreach (var said in item.Statements) Kit.Out($"TELL {seed} {how} SAID {said.Who} {said.Topic} {said.About} claims {said.Claims} backs {said.Backs} denies {said.Denies} false {said.False} kept {said.Kept}: {said.Text}");
        }
        return $"{ended}{(ended == "open" && item.State != "open" ? "-" + item.State : "")} arrests {arrests.Count(who => who != real.Doer)}/{arrests.Count} heard {heard} orders {orders} refused {refused} blocked {blocked} lost {lost} manner {state.Clues.Count((clue) => clue.CaseId == item.Id && clue.Kind == "manner" && clue.Source == "guilt")}/{state.Clues.Count((clue) => clue.CaseId == item.Id && clue.Kind == "manner" && clue.Source == "fear")} {string.Join(" ", hearings)} END {Standing(world, item)} SOLVED {solved:0.00} WHY {(ended == "right" || !world.Agents.Exists((agent) => agent.Id == real.Doer) ? "-" : Law.MayArrest(world, item.Id, real.Doer, Crime.TOWN) ?? "could be arrested")} best {(world.Agents.Exists((agent) => agent.Id == real.Doer) ? NaturalCases.Most(world, item.Id, real.Doer) : 0):0}";
    }

    /// <summary>Everybody's weight, the highest first: "doer 71 named, nia 40".</summary>
    static string Standing(World world, Case item) => string.Join(",", world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != item.Victim)
        .Select((agent) => (agent.Id, Weight: Law.Weigh(world, item, agent.Id), Board: item.Suspects.Find((row) => row.Who == agent.Id)?.State)).Where((row) => row.Weight.Total >= 8).OrderByDescending((row) => row.Weight.Total).Take(5)
        .Select((row) => FormattableString.Invariant($"{(row.Id == item.Doer ? "DOER" : row.Id)}:{row.Weight.Total}:{row.Weight.Motive:0.00}/{row.Weight.Chance:0.00}/{row.Weight.Means:0.00}:{(row.Weight.Vouched ? "v" : "-")}{(row.Weight.Named ? "n" : "-")}{(item.Victim != null && Crime.StateOf(world).Clues.Exists((clue) => clue.CaseId == item.Id && clue.State == "found" && clue.Holder == item.Victim && clue.Points == row.Id && clue.Shows == "chance") ? "V" : "-")}:{row.Board ?? "off"}")));

    /// <summary>What this player presses next, from the lines of the board and nothing else.</summary>
    static DutyChoice? Pick(World world, string caseId, string how, double since)
    {
        var lines = PoliceDay.View(world)!.Choices.Where((choice) => !choice.NoteOnly && choice.Id.Contains($"|{caseId}", StringComparison.Ordinal)).ToList();
        DutyChoice? Of(params string[] starts) => starts.Select((start) => lines.FirstOrDefault((line) => line.Id.StartsWith(start + "|", StringComparison.Ordinal))).FirstOrDefault((line) => line != null);
        if (Of("take", "reopen", "name", "lab") is { } first) return first;
        double Score(DutyChoice line) => double.Parse(line.Label.Split(" · ")[1].Split('/')[0], System.Globalization.CultureInfo.InvariantCulture);
        var charges = lines.Where((line) => line.Id.StartsWith("arrest|", StringComparison.Ordinal)).OrderByDescending(Score).ToList();
        bool Enough(DutyChoice line) => line.Detail == "Enough for a hearing as it stands";
        if (how == "prompt" && charges.FirstOrDefault(Enough) is { } now) return now;
        // Somebody's tone, once opened, is answered calmly; what is nearest first.
        if (lines.FirstOrDefault((line) => line.Id.StartsWith("compare|", StringComparison.Ordinal) && line.Label.Trim() == "Calmly") is { } calm) return calm;
        // (Ours: where somebody was, once more, is one press and no choice of tone.)
        if (lines.FirstOrDefault((line) => line.Id.StartsWith("compare|", StringComparison.Ordinal) && line.Label.EndsWith("once more where they were", StringComparison.Ordinal)) is { } again) return again;
        if (Of("statement", "follow", "search", "tone") is { } more) return more;
        if (lines.FirstOrDefault((line) => line.Id.StartsWith("more|", StringComparison.Ordinal) && line.Label.StartsWith("Ask further", StringComparison.Ordinal)) is { } far) return far;
        // Nothing left to ask or to look through: the one with the most against them, if it is enough; and where another is close behind, a day's sleep on it first.
        if (charges.Count > 0 && Enough(charges[0]) && (charges.Count == 1 || Score(charges[0]) - Score(charges[1]) >= 15 || since > 5 * 1440)) return charges[0];
        return null;
    }
}
