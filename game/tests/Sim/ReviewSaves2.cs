using System;
using System.IO;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
namespace Hearth.Core.Tests.Sim;
/// <summary>Review tool: HEARTH_SAVE=1 writes saves for playing: the family with a baby as its childcare card comes up, and the same lane a week on.</summary>
[Collection("Walk field")]
public class ReviewSaves2
{
    [Fact]
    public void Write()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_SAVE") == null) return;
        var to = Environment.GetEnvironmentVariable("HEARTH_OUT")!;
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
        for (var i = 0; i < 4000 && Director.Waiting(w)?.Kind != "minding"; i++) SimLoop.Simulate(w, 0.05);
        Assert.Equal("minding", Director.Waiting(w)?.Kind);
        File.WriteAllText(Path.Combine(to, "minding.json"), SaveFormat.SaveWorld(w, "2026-12-31T10:00:00.000Z"));
        var saved = 0;
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        while (w.Clock.Day < 9) { SimLoop.Simulate(w, 0.3); if (Director.Waiting(w) is { } card) { if (w.Clock.Day >= 4 && saved == 0) { saved++; File.WriteAllText(Path.Combine(to, "later.json"), SaveFormat.SaveWorld(w, "2026-12-31T10:00:00.000Z")); } Director.Answer(w, card.Id, card.Choices[0].Id); } }
    }
}
