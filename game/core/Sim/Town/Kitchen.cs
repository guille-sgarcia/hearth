using System.Linq;

namespace Hearth.Core.Sim;

internal static class Kitchen
{
    // Resolve the place after choosing the offer, so that cooking from a
    // fridge, cupboard or worktop keeps the same recipe, cost and duration.
    internal static SimObject Station(World world, Agent person, SimObject source, ObjectOffer? offer)
    {
        var cook = offer?.Clip == "cook" && ObjectActions.FixtureOf(source) is "counter" or "larder" or "cupboard";
        var wash = offer is { Clip: "rinse", Id: "wash" or "wash-dishes" } && person.Carried?.Kind == "dish";
        if ((!cook && !wash) || !world.Buildings.TryGetValue(source.ChunkId, out var home)) return source;
        SimObject? fallback = null;
        foreach (var piece in home.Furniture)
        {
            bool stove = piece.Catalog is "range" or "kitchen/stove" or "kitchen/oven" or
                "home/stove-plain" or "home/stove-good" or "home/stove-fine";
            bool sink = piece.Catalog == "kitchen/sink";
            bool counter = piece.Kind == "counter" || piece.Catalog is "kitchen/counter" or "kitchen/island";
            if (!(cook ? stove : sink) && !counter) continue;
            var id = Builtins.SimId(piece, home);
            var obj = world.Objects.FirstOrDefault(o => o.Id == id);
            if (obj == null || obj.Unreachable == true) continue;
            if (!counter) return obj;
            if (fallback == null || id == source.Id) fallback = obj;
        }
        return fallback ?? source;
    }
}
