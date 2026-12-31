using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Hud.Cloth;

/// <summary>The kit's rules that need no engine (tests: game/tests/Hud/KitRulesTests.cs).</summary>
public static class KitRules
{
    /// <summary>The needs in the order they always stand in.</summary>
    static readonly string[] ORDER = { "hunger", "energy", "fun", "hygiene", "social", "comfort", "purpose" };

    /// <summary>A need is low under 25, and stays low until it is back at 30, so it does not flicker.</summary>
    public static bool IsLow(double value, bool was) => value < (was ? 30 : 25);

    /// <summary>
    /// Which needs stand under the name: the four lowest, in their usual order. One that is there gives way only to one lower by
    /// more than five, so the row does not shuffle as they drain.
    /// </summary>
    public static List<string> Row(IReadOnlyList<(string Id, double Value)> needs, IReadOnlyCollection<string> before, int most = 4)
    {
        return needs.OrderBy((n) => n.Value - (before.Contains(n.Id) ? 5 : 0)).ThenBy((n) => Place(n.Id)).Take(most)
            .OrderBy((n) => Place(n.Id)).Select((n) => n.Id).ToList();
    }

    static int Place(string id) => Array.IndexOf(ORDER, id) is >= 0 and var at ? at : ORDER.Length;
}
