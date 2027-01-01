using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

public sealed record PoliceContact(string Who, string Reason, double Distance, bool Phone);

/// <summary>Use the report, present whereabouts and known relationships, never hidden sightings.</summary>
public static class PoliceRound
{
    public static IEnumerable<PoliceContact> Contacts(World w, Agent officer, CaseFile file)
    {
        PoliceContact Contact(Agent b)
        {
            var distance = double.Hypot(b.X - officer.X, b.Z - officer.Z);
            bool Friendly(string who) => who != b.Id && SocialModel.Feelings(w, b.Id, who).Friendship >= 40;
            string reason = b.Id == file.Victim ? "Survivor" : b.Id == file.ReportedBy ? "Reported it" :
                b.HomeChunkId == file.Place ? "Lives there" :
                double.Hypot(b.X - file.X, b.Z - file.Z) < 12 ? "Nearby now" :
                file.Victim is { } v && Friendly(v) && file.Suspects.Any(s => Friendly(s.Who)) ? "Mutual friend" :
                file.Victim is { } victim && Friendly(victim) ? "Friend" : "Neighbour";
            return new(b.Id, reason, distance, distance > 2.4 || (b.Story ?? 0) != (officer.Story ?? 0));
        }
        return w.Agents.Where(b => b != officer && Grown.Is(b) && Law.CustodyOf(w, b.Id)?.State is not ("held" or "jail"))
            .Select(Contact).OrderBy(c => c.Reason switch { "Survivor" => 0, "Reported it" => 1, "Neighbour" => 3, _ => 2 })
            .ThenBy(c => c.Distance).ThenBy(c => c.Who, StringComparer.Ordinal);
    }

    /// <summary>
    /// The same people for the board to list, in an order that stays as it is while they walk about: by what they have to do with it and
    /// how far off they live. Who passes by just now says so nowhere, or a line would change under the hand that presses it.
    /// </summary>
    public static IEnumerable<PoliceContact> Listed(World w, Agent officer, CaseFile file)
    {
        double Lives(string who) => Crime.Find(w, who) is { } b && Households.DoorStep(b.HomeChunkId) is { } door ? Math.Abs(door.X - file.X) + Math.Abs(door.Z - file.Z) : 999;
        return Contacts(w, officer, file).Select(c => c.Reason == "Nearby now" ? c with { Reason = "Neighbour" } : c)
            .OrderBy(c => c.Reason switch { "Survivor" => 0, "Reported it" => 1, "Lives there" => 2, "Neighbour" => 4, _ => 3 })
            .ThenBy(c => Lives(c.Who)).ThenBy(c => c.Who, StringComparer.Ordinal);
    }

    public static string Thin(Weight weight) =>
        weight.Motive <= Math.Min(weight.Chance, weight.Means) ? "motive" : weight.Chance <= weight.Means ? "opportunity" : "means";

    public sealed record FollowUp(string Who, string Topic, string Way, string? About, string Reason, bool VerifyTime = false);

    // All follow-ups come from the displayed report. The caller chooses a tone.
    public static IEnumerable<FollowUp> Compare(CaseFile f, IEnumerable<PoliceContact> contacts, Func<string, string>? called = null)
    {
        var people = contacts.ToArray();
        called ??= id => id;
        foreach (var suspect in f.Suspects.Where(s => s.State == "named").OrderByDescending(s => s.Weight.Total))
        {
            var who = suspect.Who;
            var account = f.Statements.LastOrDefault(s => s.Who == who && s.Topic == "where");
            if (account == null)
            {
                yield return new(who, "where", "calm", null, $"They have not said yet where they were at {Time.FormatClock(f.At % 1440)}");
                continue;
            }
            // (It is not so, or somebody says it is not: they may think better of it, once.)
            if (f.Clashes.Any(c => c.StatementId == account.Id) && f.Statements.Count(s => s.Who == who && s.Topic == "where") == 1)
                yield return new(who, "where", "clever", null, $"{called(who)} said: “{account.Text}” That does not hold. Ask them once more");
            foreach (var person in people)
            {
                if (person.Who == who) continue;
                var replies = f.Statements.Where(s => s.Who == person.Who).ToArray();
                if (account.Claims != null && account.Claims != f.Place && account.Claims != "cinder-street" &&
                    replies.FirstOrDefault(s => s.Topic == "where" && s.Claims == account.Claims) is { } voucher)
                {
                    if (!replies.Any(s => s.Topic == "about" && s.About == who))
                        yield return new(person.Who, "about", "clever", who,
                            $"{called(person.Who)} said: “{voucher.Text}” So did {called(who)}. Did they see one another at {Time.FormatClock(f.At % 1440)}?", true);
                    continue;
                }
                if (replies.Any(s => s.Topic == "about" && s.About == who)) continue;
                foreach (var reply in replies)
                {
                    var conflict = f.Clashes.FirstOrDefault(c => c.StatementId == reply.Id);
                    var later = f.Clues.FirstOrDefault(c => c.FoundAt > reply.At && c.Points == who && !reply.Clues.Contains(c.Id));
                    // (Whose words are whose has to be plain: what came later is somebody else's, or was found.)
                    var said = $"{called(person.Who)} said: “{reply.Text}”";
                    var reason = conflict?.Text
                        ?? (later != null ? later.Witness is { } witness ? witness == person.Who ? null : $"{said} Since then {called(witness)} has said: “{later.Text}”" : $"{said} Since then this has been found: {later.Text}" : null)
                        ?? (reply.Uneasy ? $"{said} They sounded unsure" : null);
                    if (reason == null) continue;
                    yield return new(person.Who, "about", "clever", who, reason);
                    break;
                }
            }
        }
    }

    internal static bool Next(World w, Agent a, CaseFile f, bool careful)
    {
        bool Try(string task, string target = "", string topic = "saw") =>
            Investigation.Start(w, a, f.Id, task, target, topic) == null;
        var detective = Careers.HasPoliceRank(w, a, PoliceDuty.SearchScene);
        if (!detective && f.Lead == null && Try("secure")) return true;
        if (detective && f.Lead != a.Id && Try("take")) return true;
        var contacts = Contacts(w, a, f).ToArray();
        bool Ask(IEnumerable<PoliceContact> people, params string[] topics)
        {
            foreach (var person in people)
                foreach (var topic in topics)
                    if (!f.Statements.Any(s => s.Who == person.Who && s.Topic == topic) &&
                        Try("statement", person.Who, topic)) return true;
            return false;
        }
        // Routine duty starts with the report and the people at the scene.
        // The played round can canvass the rest of the lane as well.
        var local = contacts.Where(c => c.Reason is "Survivor" or "Reported it" or "Lives there" or "Nearby now");
        if (Ask(careful ? contacts.Take(4) : local, "saw", "heard")) return true;
        if (!detective) return careful && Ask(contacts, "saw", "heard");
        foreach (var who in f.Clues.Select(c => c.Points).OfType<string>()
                     .Concat(f.Statements.Where(s => s.Topic == "confess").Select(s => s.Who)).Distinct())
            if (who != a.Id && who != f.Victim && !f.Knows(who) && Try("name", who)) return true;
        var ranked = f.Suspects.Where(s => s.State == "named").OrderByDescending(s => s.Weight.Total).ToArray();
        foreach (var q in Compare(f, contacts))
            if ((careful || q.VerifyTime || q is { Topic: "where", Way: "clever" } || q.Topic == "about" && f.Clashes.Any(c => f.Statements.Any(s => s.Id == c.StatementId && s.Who == q.Who))) &&
                Investigation.Start(w, a, f.Id, "ask", q.Who, q.Topic, q.Way, q.About) == null) return true;
        if (careful)
        {
            // A corroborated account already reduces the public score. Finish
            // checking evidence in hand before deciding whether it still holds.
            if (f.Clues.Any(c => c.NeedsLab) && ranked.Any(s => s.Weight.Holds))
                foreach (var sample in f.Clues.Where(c => c.NeedsLab))
                    if (Try("lab", sample.Id)) return true;
        }
        foreach (var suspect in ranked)
            if (suspect.Weight.Holds && Try("arrest", suspect.Who)) return true;
        if (careful && Ask(contacts.Skip(4), "saw", "heard")) return true;
        // Finish the scene in one visit and carry the samples back together.
        foreach (var spot in Detecting.Spots(w, f.Id).OrderBy(s => s.Id.EndsWith("/way", StringComparison.Ordinal) ? 0 : s.Id.EndsWith("/ground", StringComparison.Ordinal) ? 1 : 2))
            if (spot.Done < 1 && Try("search", spot.Id)) return true;
        // Follow reports on public ground. A warrant search in another
        // household takes a dedicated investigation.
        foreach (var lead in PoliceLeads.Places(w, f))
            if ((careful || lead.Spot.Place is "ellison-stall" or "cinder-street") &&
                Try("search", lead.Spot.Id)) return true;
        foreach (var clue in f.Clues)
            if (clue.NeedsLab && Try("lab", clue.Id)) return true;
        foreach (var suspect in ranked)
            if (!f.Statements.Any(s => s.Who == suspect.Who && s.Topic == "where") && Try("ask", suspect.Who, "where")) return true;
        if (careful && ranked.Any(s => !s.Weight.Holds))
            foreach (var person in contacts)
                if (!f.Statements.Any(s => s.Who == person.Who && s.Topic == "where") && Try("ask", person.Who, "where")) return true;
        return false;
    }
}
