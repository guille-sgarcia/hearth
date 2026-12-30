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
        foreach (var suspect in ranked)
            if (suspect.Weight.Total >= Law.PROVED && Try("arrest", suspect.Who)) return true;
        if (Ask(contacts.Skip(4), "saw", "heard")) return true;
        // Finish the scene in one visit and carry the samples back together.
        foreach (var spot in Detecting.Spots(w, f.Id).OrderBy(s => s.Id.EndsWith("/way") ? 0 : s.Id.EndsWith("/ground") ? 1 : 2))
            if (spot.Done < 1 && Try("search", spot.Id)) return true;
        foreach (var lead in PoliceLeads.Places(w, f))
            if (Try("search", lead.Spot.Id)) return true;
        foreach (var clue in f.Clues)
            if (clue.NeedsLab && Try("lab", clue.Id)) return true;
        foreach (var suspect in ranked)
            if (!f.Statements.Any(s => s.Who == suspect.Who && s.Topic == "where") && Try("ask", suspect.Who, "where")) return true;
        if (careful)
            foreach (var person in contacts)
                if (!f.Statements.Any(s => s.Who == person.Who && s.Topic == "where") && Try("ask", person.Who, "where")) return true;
        return false;
    }
}
