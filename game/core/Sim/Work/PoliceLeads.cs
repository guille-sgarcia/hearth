using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

public sealed record SearchLead(string File, string Reason, SearchSpot Spot)
{
    public string Choice => $"follow|{File}|{Spot.Id}";
}

/// <summary>The same next places for the duty panel and a resident detective.
/// Nothing here asks whether a search will actually turn anything up.</summary>
public static class PoliceLeads
{
    public static IEnumerable<SearchLead> Places(World world, CaseFile file)
    {
        if (file.State is not ("open" or "charged") || file.Kind is "lost" or "noise" or "brawl") yield break;
        SearchLead? Next(string place, string reason)
        {
            if (place == file.Place || Detecting.MaySearch(world, file.Id, place) != null) return null;
            var spot = Detecting.Spots(world, file.Id, place).FirstOrDefault(s => s.Id == place + "/ground" && s.Done < 1);
            return spot == null ? null : new(file.Id, reason, spot);
        }

        // Money leaves an envelope, and goods end up on somebody's table.
        if (file.Kind == "theft")
        {
            if (Next("cinder-street", "Whoever it was went that way. Search the street") is { } way) yield return way;
            if (Next("ellison-stall", "Has anybody sold it on? Check the dealer's book") is { } book) yield return book;
        }
        bool sale = file.Kind != "theft" && file.Clues.Any(c => c.Kind == "bought" || c is { Kind: "seen", Shows: "means", Place: "ellison-stall" });
        if (sale && Next("ellison-stall", "A sale came up. Check the stall register") is { } shop) yield return shop;
        bool missing = file.Clues.Any(c => c is { Kind: "thing", Shows: "means", Place: "", Witness: not null });
        bool away = file.Clues.Any(c => c is { Kind: "seen" or "trace", Place: "cinder-street" }) ||
            file.Statements.Any(s => s.Topic == "where" && s.Claims == "cinder-street");
        string? reason = missing ? "A missing object was reported. Check the street" : away ? "Someone was on the lane. Search the street" : null;
        if (reason == null && file.Kind is "killing" or "attempt" && !file.Clues.Any(c => c.Kind == "thing"))
        {
            var scene = Detecting.Spots(world, file.Id);
            if (sale || scene.Count > 0 && scene.All(s => s.Done >= 1))
                reason = "No object recovered. Look along the street";
        }
        if (reason != null && Next("cinder-street", reason) is { } street) yield return street;
        var offered = new HashSet<string>();
        foreach (var suspect in file.Suspects.OrderByDescending(s => s.Weight.Total))
        {
            if (suspect.State == "cleared" || suspect.Weight.Total < Detecting.WARRANT ||
                Life.Find(world, suspect.Who)?.HomeChunkId is not { } home || !offered.Add(home)) continue;
            if (Next(home, $"Warrant · Search {Family.NameOf(world, suspect.Who)}’s home") is { } house)
                yield return house;
        }
    }

    internal static SearchSpot? Find(World w, CaseFile file, string spot) =>
        Detecting.Spots(w, file.Id).FirstOrDefault(s => s.Id == spot) ??
        Places(w, file).FirstOrDefault(lead => lead.Spot.Id == spot)?.Spot;
}
