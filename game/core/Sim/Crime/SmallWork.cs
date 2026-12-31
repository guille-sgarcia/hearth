using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Working a small case, from the file alone and by the same calls and refusals as a big one. <see cref="Leads"/> is what the
/// constable from the town and the lane's own officers go by; <see cref="Choices"/> is the same work on the player's duty board.
/// </summary>
public static class SmallWork
{
    /// <summary>What it takes to be given it: lost things are a cadet's, the rest a constable's.</summary>
    public static PoliceDuty Rank(string kind) => kind == "lost" ? PoliceDuty.LostProperty : PoliceDuty.Calls;

    /// <summary>Hours an own player's officer has it to themselves before the others take it up.</summary>
    const double YOURS = 26;

    /// <summary>It is left for the player's person, who could work it and has not had the time.</summary>
    static bool ForPlayer(World world, CaseFile file, Agent officer) => officer.Role != "player" && world.Agents.Find((agent) => agent.Role == "player") is { } me && Careers.HasPoliceRank(world, me, Rank(file.Kind))
        && Crime.MayLead(world, file.Id, me.Id) == null && !file.Suspects.Any((row) => row.State == "named" && Crime.Find(world, row.Who)?.HouseholdId == me.HouseholdId) && Life.Now(world) - (file.Reported ?? 0) < YOURS * 60;

    /// <summary>What is worth doing now, best first.</summary>
    internal static IEnumerable<Lead> Leads(World world, CaseFile file, string by)
    {
        if (file.State != "open") yield break;
        Lead? Ask(string? who, string topic, string? about = null) => who == null || who == by || file.Statements.Any((said) => said.Who == who && said.Topic == topic && said.About == about)
            || Detecting.MayAsk(world, file.Id, who, topic, "calm", about) != null ? null : new("ask", who, topic, "calm", about);
        // Where it happened, the way in, and the one or two things that stand nearest: nobody goes through the lamps.
        var spots = Detecting.Spots(world, file.Id).Where((spot, n) => n < (file.Kind == "lost" ? 7 : 2) || spot.Id.EndsWith("/way", StringComparison.Ordinal)).Where((spot) => spot.Done < 1).OrderBy((spot) => spot.Done)
            .ThenBy((spot) => spot.Id.EndsWith("/ground", StringComparison.Ordinal) ? 0 : spot.Id.EndsWith("/way", StringComparison.Ordinal) ? 1 : 2).ToList();
        if (file.Kind == "lost")
        {
            if (Settling.MayReturn(world, file.Id, by) == null) yield return new("return", file.Victim!);
            if (Ask(file.Victim, "saw") is { } owner) yield return owner;
            foreach (var spot in spots.Take(5)) yield return new("search", spot.Id);
            foreach (var other in Near(world, file, by)) if (Ask(other, "saw") is { } one) yield return one;
            yield break;
        }
        foreach (var clue in file.Clues) if (clue.NeedsLab) yield return new("lab", clue.Id);
        foreach (var clue in file.Clues) if (clue.Points is { } points && points != file.Victim && points != by && !file.Suspects.Any((row) => row.Who == points) && Crime.Find(world, points) is { } known && Grown.Is(known)) yield return new("name", points);
        var ranked = file.Suspects.Where((row) => row.State == "named" && Crime.Find(world, row.Who) != null).OrderByDescending((row) => row.Weight.Total).ThenBy((row) => row.Who, StringComparer.Ordinal).ToList();
        Lead? Settle(double least) => ranked.Count > 0 && ranked[0].Weight.Total >= least && ranked[0].Weight.Total - (ranked.Count > 1 ? ranked[1].Weight.Total : 0) >= 6
            && Settling.Fit(world, Crime.CaseOf(world, file.Id)!, ranked[0].Who, by) is var how && Settling.May(world, file.Id, ranked[0].Who, how, by) == null ? new("settle", ranked[0].Who, how) : null;
        if (Settle(Settling.SURE) is { } sure) yield return sure;
        foreach (var who in new[] { file.Victim, file.ReportedBy }) foreach (var topic in file.Kind == "noise" ? new[] { "heard", "saw" } : new[] { "saw", "heard" }) if (Ask(who, topic) is { } first) yield return first;
        var near = Near(world, file, by).ToList();
        // A word about the noise needs no more than somebody who is sure of it.
        if (file.Kind == "noise")
        {
            foreach (var who in near.Take(2)) if (Ask(who, "saw") is { } next) yield return next;
            if (Settle(Law.ARREST) is { } word) yield return word;
        }
        foreach (var spot in spots.Take(3)) yield return new("search", spot.Id);
        foreach (var who in near.Take(4)) foreach (var topic in new[] { "saw", "heard" }) if (Ask(who, topic) is { } next) yield return next;
        if (file.Kind == "theft") foreach (var place in new[] { "cinder-street", "ellison-stall" }) if (Detecting.Spots(world, file.Id, place).FirstOrDefault() is { Done: < 1 } away) yield return new("search", away.Id);
        foreach (var row in ranked.Take(2)) if (Ask(row.Who, "where") is { } where) yield return where;
        if (Settle(Law.ARREST) is { } settle) yield return settle;
        foreach (var who in near.Skip(4).Take(5)) foreach (var topic in new[] { "saw", "heard" }) if (Ask(who, topic) is { } more) yield return more;
    }

    static IEnumerable<string> Near(World world, CaseFile file, string by) => world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != by && agent.Id != file.Victim && !Law.Kept(world, agent.Id))
        .OrderBy((agent) => agent.HomeChunkId == file.Place ? 0 : 1).ThenBy((agent) => file.Suspects.Any((row) => Crime.Find(world, row.Who)?.HouseholdId == agent.HouseholdId) ? 0 : 1)
        .ThenBy((agent) => Households.DoorStep(agent.HomeChunkId) is { } door ? Math.Abs(door.X - file.X) + Math.Abs(door.Z - file.Z) : 999).ThenBy((agent) => agent.Id, StringComparer.Ordinal).Select((agent) => agent.Id);

    /// <summary>A resident officer on duty takes the next step that can be taken now.</summary>
    internal static bool Decide(World world, Agent officer, CaseFile file)
    {
        if (!Careers.HasPoliceRank(world, officer, Rank(file.Kind)) || ForPlayer(world, file, officer)) return false;
        foreach (var lead in Leads(world, file, officer.Id))
        {
            var why = lead.Task switch
            {
                "ask" => Investigation.Start(world, officer, file.Id, lead.Topic is "saw" or "heard" ? "statement" : "ask", lead.Target, lead.Topic, lead.Way, lead.About),
                _ => Investigation.Start(world, officer, file.Id, lead.Task, lead.Target, lead.Topic),
            };
            if (why != null) continue;
            Crime.Lead(world, file.Id, officer.Id);
            return true;
        }
        return false;
    }

    /// <summary>" · 80% gone through", or nothing for a spot nobody has touched.</summary>
    internal static string Looked(SearchSpot spot) => spot.Done > 0 ? $" · {Math.Round(spot.Done * 100):0}% gone through" : "";

    /// <summary>What the player's officer may do about it, for the duty board.</summary>
    internal static IEnumerable<(DutyChoice Choice, string File, string Task, string Target)> Choices(World world, Agent me, CaseFile file)
    {
        if (file.State != "open" || !Careers.HasPoliceRank(world, me, Rank(file.Kind))) yield break;
        (DutyChoice, string, string, string) Line(string id, string label, string task, string target, string? detail = null) => (new DutyChoice(id, label) { Detail = detail }, file.Id, task, target);
        (DutyChoice, string, string, string) Note(string id, string label) => (new DutyChoice(id, label) { NoteOnly = true }, file.Id, "", "");
        if (file.Lead != me.Id) yield return Line($"take|{file.Id}", $"Take case · {file.Title}", "take", "");
        if (Settling.MayReturn(world, file.Id, me.Id) == null) yield return Line($"return|{file.Id}|{file.Victim}", $"Take it back to {Family.NameOf(world, file.Victim)} · {file.Title}", "return", file.Victim!);
        foreach (var said in file.Statements)
        {
            var clash = file.Clashes.FirstOrDefault((one) => one.StatementId == said.Id);
            yield return Note($"note|{file.Id}|{said.Id}", $"{Family.NameOf(world, said.Who)} · “{said.Text}”" + (clash != null ? $" Conflict · {clash.Text}" : ""));
        }
        foreach (var clue in file.Clues) if (clue.Witness == null) yield return Note($"clue|{file.Id}|{clue.Id}", clue.Text);
        foreach (var row in file.Suspects.Where((row) => row.State == "named").OrderByDescending((row) => row.Weight.Total))
        {
            var refusal = Settling.May(world, file.Id, row.Who, "word", me.Id);
            var sure = row.Weight.Total >= Settling.SURE ? "Enough to go by" : "They may still say it was not them";
            if (refusal != null) { yield return Note($"thin|{file.Id}|{row.Who}", $"{Family.NameOf(world, row.Who)} · {row.Weight.Total}/100 · {refusal}"); continue; }
            foreach (var how in Settling.HOW)
                if (Settling.May(world, file.Id, row.Who, how, me.Id) == null)
                    yield return Line($"settle|{file.Id}|{row.Who}|{how}", $"{Settling.Label(world, file.Id, row.Who, how)} · {row.Weight.Total}/100", "settle", row.Who, $"{sure}. {Settling.Note(file.Kind, how)}");
        }
        var contacts = PoliceRound.Contacts(world, me, file).ToArray();
        // (Whoever lives with somebody on the board is worth asking too, however far off.)
        foreach (var contact in contacts.Take(6).Concat(contacts.Skip(6).Where((one) => file.Suspects.Any((row) => Crime.Find(world, row.Who)?.HouseholdId == Crime.Find(world, one.Who)?.HouseholdId))))
            foreach (var topic in file.Kind switch { "lost" => new[] { "saw" }, "noise" => new[] { "heard", "saw" }, _ => new[] { "saw", "heard" } })
                if (!file.Statements.Any((said) => said.Who == contact.Who && said.Topic == topic))
                    yield return Line($"statement|{file.Id}|{contact.Who}|{topic}", $"{(contact.Phone ? "Call" : "Ask")} {Family.NameOf(world, contact.Who)} · {(contact.Reason == "Survivor" ? file.Kind == "lost" ? "Lost it" : "It was done to them" : contact.Reason)} · What they {topic}", "statement", contact.Who);
        foreach (var who in file.Clues.Select((clue) => clue.Points).OfType<string>().Distinct())
            if (who != me.Id && who != file.Victim && !file.Suspects.Any((row) => row.Who == who)) yield return Line($"name|{file.Id}|{who}", $"Name {Family.NameOf(world, who)} · {file.Title}", "name", who);
        foreach (var ask in PoliceRound.Compare(file, contacts))
            yield return Line($"compare|{file.Id}|{ask.Who}|{ask.Topic}|calm|{ask.About}", $"Ask {Life.NameOf(world, ask.Who)} {(ask.About == null ? "where they were" : $"again about {Life.NameOf(world, ask.About)}")}", "ask", ask.Who, ask.Reason);
        foreach (var spot in Detecting.Spots(world, file.Id).Where((spot) => spot.Done < 1).Take(6)) yield return Line($"search|{file.Id}|{spot.Id}", $"Search · {spot.Label}{Looked(spot)}", "search", spot.Id);
        foreach (var clue in file.Clues.Where((clue) => clue.NeedsLab)) yield return Line($"lab|{file.Id}|{clue.Id}", "Read the sample in the lab", "lab", clue.Id, clue.Text);
        foreach (var lead in PoliceLeads.Places(world, file)) yield return Line(lead.Choice, $"{file.Title} · {lead.Reason}", "search", lead.Spot.Id);
    }
}
