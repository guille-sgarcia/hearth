using System;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Core.Tests.Sim;

// A measuring instrument for the matched trial. Restores the evidence before
// returning control to play. No officer policy receives any of these scores.
internal sealed class PoliceProof
{
    double serial = -1, opening, peak, collected, innocent;
    bool vouched;
    string gaps = "";

    internal void Measure(World w, string id)
    {
        var state = Crime.StateOf(w);
        if (serial == state.NextEvent) return;
        const string doer = CrimePathTests.DOER;
        var actual = Law.Weigh(w, id, doer);
        collected = Math.Max(collected, actual.Total);
        vouched = actual.Vouched;
        var clues = state.Clues.Where(c => c.CaseId == id && c.State is "there" or "found")
            .Select(c => (Clue: c, c.State, c.Read)).ToArray();
        try
        {
            foreach (var row in clues)
                if (row.State == "there") (row.Clue.State, row.Clue.Read) = ("found", true);
            if (serial < 0)
            {
                // Same opening test as InvestigationTrial.Most on 7e7dd2ca.
                var atReport = Law.Weigh(w, id, doer);
                opening = atReport.Total;
                gaps = $"{atReport.Motive:F2}/{atReport.Chance:F2}/{atReport.Means:F2}";
                foreach (var b in w.Agents.Where(b => b.Id != doer && b.Id != CrimePathTests.TARGET && Grown.Is(b)))
                    innocent = Math.Max(innocent, Law.Weigh(w, id, b.Id).Total);
            }
            foreach (var row in clues) row.Clue.Read = true;
            peak = Math.Max(peak, Law.Weigh(w, id, doer).Total);
        }
        finally
        {
            foreach (var row in clues) (row.Clue.State, row.Clue.Read) = (row.State, row.Read);
        }
        serial = state.NextEvent;
    }

    public override string ToString() => $"{opening} {peak} {collected} {vouched} {gaps} {innocent}";
}
