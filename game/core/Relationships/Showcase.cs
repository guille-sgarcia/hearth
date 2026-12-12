using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Relationships;

/// <summary>relationships/src/showcase.ts: three small scenes (who visits, who avoids, who sits together) and their picture.</summary>
public static class Showcase
{
    static readonly NeighborhoodPlace[] PLACES =
    {
        new("ada-home", "North Walk house", "residence", 40, 50),
        new("beck-home", "Cinder Court house", "residence", 240, 50),
        new("cho-home", "East Lane house", "residence", 40, 230),
        new("kiln-market", "Kiln market", "shop", 140, 140),
        new("harbor-desk", "Harbor desk", "workplace", 250, 220),
        new("cinder-park", "Cinder Park", "park", 140, 250),
    };

    static readonly NeighborhoodHome[] HOMES = { new("ada", "ada-home"), new("beck", "beck-home"), new("cho", "cho-home") };

    static readonly SeatSpot[] SEATS =
    {
        new("ada-0", "ada-home", "ada-sofa", 0), new("ada-1", "ada-home", "ada-sofa", 1),
        new("beck-0", "beck-home", "beck-sofa", 0), new("beck-1", "beck-home", "beck-sofa", 1),
        new("cho-0", "cho-home", "cho-sofa", 0), new("cho-1", "cho-home", "cho-sofa", 1),
        new("market-0", "kiln-market", "market-bench", 0), new("market-1", "kiln-market", "market-bench", 1), new("market-2", "kiln-market", "market-bench", 2),
        new("desk-0", "harbor-desk", "harbor-desk", 0), new("desk-1", "harbor-desk", "harbor-desk", 1),
        new("park-0", "cinder-park", "park-bench", 0), new("park-1", "cinder-park", "park-bench", 1), new("park-2", "cinder-park", "park-side", 0),
    };

    public static NeighborhoodMap ShowcaseMap(IReadOnlyList<string>? people = null)
    {
        people ??= new[] { "ada", "beck", "cho" };
        return new NeighborhoodMap { Places = PLACES.ToList(), Homes = HOMES.Where((h) => people.Contains(h.PersonId)).ToList(), Seats = SEATS.ToList() };
    }

    static CityRelationships CityWith(IEnumerable<string> people)
    {
        var city = Bonds.CreateCity("cinder-reach");
        var households = new Dictionary<string, string> { ["ada"] = "north-walk", ["beck"] = "cinder-court", ["cho"] = "east-lane" };
        foreach (var personId in people)
        {
            if (!households.TryGetValue(personId, out var householdId)) throw new InvalidOperationException($"unknown person {personId}");
            city = Bonds.AddPerson(city, personId, householdId, null);
        }
        city = Bonds.AddPlace(city, "ada-home", "North Walk house", "residence", "north-walk");
        city = Bonds.AddPlace(city, "beck-home", "Cinder Court house", "residence", "cinder-court");
        city = Bonds.AddPlace(city, "cho-home", "East Lane house", "residence", "east-lane");
        city = Bonds.AddPlace(city, "kiln-market", "Kiln market", "shop");
        city = Bonds.AddPlace(city, "harbor-desk", "Harbor desk", "workplace");
        city = Bonds.AddPlace(city, "cinder-park", "Cinder Park", "park");
        return city;
    }

    static CityRelationships Meet(CityRelationships city, string placeId, string a, string b, string kind, double simSeconds)
    {
        var next = Bonds.Arrive(city, a, placeId, simSeconds);
        next = Bonds.Arrive(next, b, placeId, simSeconds);
        return Bonds.ApplyInteraction(next, new Interaction(placeId, a, b, kind, simSeconds + 30)).City;
    }

    /// <summary>Two long talks. One of them goes to the other's house and they share the sofa.</summary>
    public static CityRelationships FriendsVisit()
    {
        var city = CityWith(new[] { "ada", "beck" });
        city = Meet(city, "kiln-market", "ada", "beck", "pleasant_talk", 1000);
        return Meet(city, "kiln-market", "ada", "beck", "pleasant_talk", 2000);
    }

    /// <summary>The same warmth, then a broken promise. The harmed person stays away.</summary>
    public static CityRelationships AfterBetrayal() => Meet(FriendsVisit(), "kiln-market", "ada", "beck", "betray", 4000);

    /// <summary>Shared work builds respect. They sit at the desk and do not visit a home.</summary>
    public static CityRelationships Colleagues()
    {
        var city = CityWith(new[] { "ada", "beck" });
        for (var shift = 0; shift < 5; shift++) city = Meet(city, "harbor-desk", "ada", "beck", "shared_work", 5000 + shift * 1000);
        return city;
    }

    public static string RenderShowcaseSvg()
    {
        var panels = new[]
        {
            ("Who visits", FriendsVisit()),
            ("Who avoids", AfterBetrayal()),
            ("Who sits together", Colleagues()),
        };
        const int width = 640;
        const int height = 420;
        const int gap = 20;
        var people = new[] { "ada", "beck" };
        var body = string.Concat(panels.Select((panel, index) =>
        {
            var scene = Neighborhood.ArrangeNeighborhood(panel.Item2, ShowcaseMap(people));
            var svg = Neighborhood.RenderNeighborhoodSvg(scene, ShowcaseMap(people), panel.Item1);
            return $"<g transform=\"translate({index * (width + gap)} 0)\">{svg}</g>";
        }));
        var total = panels.Length * width + (panels.Length - 1) * gap;
        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{total}\" height=\"{height}\" viewBox=\"0 0 {total} {height}\">{body}</svg>\n";
    }
}
