using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;

namespace Hearth.Build;

/// <summary>
/// Authoritative preview price quote computed from the exact same before/after
/// <see cref="Cost.ChargedTotal"/> difference as <see cref="Play.ApplyEdit"/>,
/// with an itemized breakdown (e.g. "Walls 16 + roof 6") whenever an edit adds
/// more than one category of charged structure (such as an automatic roof).
/// </summary>
public readonly record struct PriceQuote(double Total, string Breakdown);

public static class BuildQuote
{
    public static PriceQuote Of(HouseholdModel before, HouseholdModel after)
    {
        var total = Cost.ChargedTotal(after) - Cost.ChargedTotal(before);
        var parts = new List<(string Name, double Delta)>();

        void Add(string name, double prev, double next)
        {
            var d = next - prev;
            if (d > 0.01) parts.Add((name, d));
        }

        Add("walls", Sum(before.Walls), Sum(after.Walls));
        Add("roof", Sum(before.Roofs), Sum(after.Roofs));
        Add("floor", Sum(before.Floors), Sum(after.Floors));
        Add("openings", Sum(before.Openings), Sum(after.Openings));
        Add("stairs", Sum(before.Stairs), Sum(after.Stairs));
        Add("furniture", Sum(before.Furniture), Sum(after.Furniture));
        Add("foundation", before.Foundation?.Paid ?? 0, after.Foundation?.Paid ?? 0);
        Add("yard", YardPaid(before), YardPaid(after));
        Add("ground", Sum(before.Terrain), Sum(after.Terrain));
        Add("address", Sum(before.Addresses), Sum(after.Addresses));

        if (parts.Count < 2) return new PriceQuote(total, "");

        var joined = string.Join(" + ", parts.Select((p, i) =>
        {
            var label = i == 0 ? char.ToUpperInvariant(p.Name[0]) + p.Name[1..] : p.Name;
            return $"{label} {p.Delta:0.#}";
        }));
        return new PriceQuote(total, joined);
    }

    static double Sum<T>(IEnumerable<T>? items) where T : IPaid
    {
        if (items == null) return 0;
        double s = 0;
        foreach (var item in items) s += item.Paid ?? 0;
        return s;
    }

    static double YardPaid(HouseholdModel m)
    {
        if (m.Yard is not { } y) return 0;
        return Sum(y.Paths) + Sum(y.Rails) + Sum(y.Fences) + Sum(y.Hedges) + (y.PlantPaid ?? 0);
    }
}
