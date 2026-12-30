using System;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Core.Tests.Sim;

// Post-run audit only. Never hand this world back to the investigator.
internal static class PoliceLoss
{
    internal static string Score(World world, string id, string doer)
    {
        var item = Crime.CaseOf(world, id)!;
        var clues = Crime.StateOf(world).Clues.Where(c => c.CaseId == id).ToArray();
        string Describe(Clue c)
        {
            string reason;
            if (c.State == "found") reason = Detecting.Waits(c) ? "lab" : "read";
            else if (c.State != "there") reason = c.State;
            else if (c.Holder is { } who)
                reason = item.Statements.Any(s => s.Who == who &&
                    (s.Topic == (c.Kind == "seen" ? "saw" : "heard") || s.Topic == "about" && s.About == c.Points))
                    ? "withheld" : "unasked";
            else reason = item.Looked.ContainsKey(c.Spot) ? "partial" : "unsearched";
            return $"{c.Id}.{c.Kind}.{(c.Points == doer ? "+" : "-")}.{reason}@{c.Holder ?? c.Spot}";
        }
        var notes = string.Join(",", clues.Select(Describe));
        var found = Law.Weigh(world, id, doer).Total;
        var cleared = item.Suspects.Any(s => s.Who == doer && s.State == "cleared");
        var hearing = item.Hearing is { Guilty: not null } h ? h.Proof.ToString("F0") : "-";
        foreach (var clue in clues) { clue.State = "found"; clue.Read = true; }
        return $"{Law.Weigh(world, id, doer).Total}|{found}|{hearing}|{(cleared ? "cleared" : "-")}|{notes}";
    }
}
