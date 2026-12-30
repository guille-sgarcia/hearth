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

    public static string Thin(Weight weight) =>
        weight.Motive <= Math.Min(weight.Chance, weight.Means) ? "motive" : weight.Chance <= weight.Means ? "opportunity" : "means";

    // Ask for an account first. A named person's claim gives witnesses a
    // specific new question, including somebody who sounded uneasy earlier.
    public static IEnumerable<(string Who, string Topic, string Way, string? About)> Compare(CaseFile f, IEnumerable<PoliceContact> contacts)
    {
        foreach (var suspect in f.Suspects.Where(s => s.State == "named").OrderByDescending(s => s.Weight.Total))
        {
            var who = suspect.Who;
            var account = f.Statements.FirstOrDefault(s => s.Who == who && s.Topic == "where");
            if (account == null)
            {
                yield return (who, "where", "calm", null);
                continue;
            }
            if (account.Claims == null && !account.Uneasy) continue;
            foreach (var person in contacts)
            {
                if (person.Who == who || f.Statements.Any(s => s.Who == person.Who && s.About == who)) continue;
                var replies = f.Statements.Where(s => s.Who == person.Who);
                if (replies.Any(s => s.Uneasy || s.Claims == account.Claims && s.Claims != null || f.Clashes.Any(c => c.StatementId == s.Id)))
                    yield return (person.Who, "about", "clever", who);
            }
        }
    }

    internal static bool Next(World w, Agent a, CaseFile f, bool careful)
    {
        bool Try(string task, string target = "", string topic = "saw") =>
            Investigation.Start(w, a, f.Id, task, target, topic) == null;
        var detective = Careers.HasPoliceRank(w, a, PoliceDuty.SearchScene);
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
        if (Ask(contacts.Take(4), "saw", "heard")) return true;
        if (!detective) return Ask(contacts, "saw", "heard");
        foreach (var who in f.Clues.Select(c => c.Points).OfType<string>()
                     .Concat(f.Statements.Where(s => s.Topic == "confess").Select(s => s.Who)).Distinct())
            if (who != a.Id && who != f.Victim && !f.Suspects.Any(s => s.Who == who) && Try("name", who)) return true;
        var ranked = f.Suspects.Where(s => s.State == "named").OrderByDescending(s => s.Weight.Total).ToArray();
        if (careful)
        {
            foreach (var q in Compare(f, contacts))
                if (Investigation.Start(w, a, f.Id, "ask", q.Who, q.Topic, q.Way, q.About) == null) return true;
            if (Ask(contacts.Skip(4), "saw", "heard")) return true;
            if (f.Clues.Any(c => c.NeedsLab) && ranked.Any(s => s.Weight.Holds))
                foreach (var sample in f.Clues.Where(c => c.NeedsLab))
                    if (Try("lab", sample.Id)) return true;
        }
        foreach (var suspect in ranked)
            if (suspect.Weight.Holds && (!careful || !suspect.Weight.Vouched) && Try("arrest", suspect.Who)) return true;
        // The duty officer canvasses the household, reporter and neighbours
        // near the scene. Following up the rest of the lane is a player choice.
        if (!careful && Ask(contacts.Skip(4).Where(c => c.Reason != "Neighbour"), "saw", "heard")) return true;
        // Finish the scene in one visit and carry the samples back together.
        foreach (var spot in Detecting.Spots(w, f.Id).OrderBy(s => s.Id.EndsWith("/way") ? 0 : s.Id.EndsWith("/ground") ? 1 : 2))
            if (spot.Done < 1 && Try("search", spot.Id)) return true;
        foreach (var lead in PoliceLeads.Places(w, f))
            if (Try("search", lead.Spot.Id)) return true;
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
