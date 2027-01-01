using System;
using System.IO;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool: HEARTH_SAVE=1 writes a new lane with all seven houses lived in, at its first morning, into HEARTH_OUT, and says where the houses are.</summary>
[Collection("Walk field")]
public class ReviewSaves
{
    [Fact]
    public void Write()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_SAVE") == null) return;
        for (var seed = 1; seed < 60; seed++)
        {
            var plan = HouseholdPlan.Fresh(3).Add(2, 31).Add(4, 9).Add(5, 1).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(0, 3, "parent");
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.5);
            if (Lodging.HOUSES.Any((h) => w.Households.All((x) => x.HomeChunkId != h))) continue;
            File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("HEARTH_OUT")!, "save.json"), SaveFormat.SaveWorld(w, "2026-12-31T10:00:00.000Z"));
            Console.WriteLine($"SAVE seed {seed}, {w.Agents.Count} people");
            foreach (var h in w.Households) { var s = Hearth.Core.Sim.Layout.StructureById(h.HomeChunkId)!; Console.WriteLine($"HOUSE {h.HomeChunkId} {(s.MinX + s.MaxX) / 2:0.0},{(s.MinZ + s.MaxZ) / 2:0.0} for {h.MemberIds.Count} infants {Family.InfantsAt(w, h.Id).Count()} {(h.MemberIds.Any((id) => w.Agents.First((a) => a.Id == id).Role == "player") ? "played" : "")}"); }
            return;
        }
    }
}
