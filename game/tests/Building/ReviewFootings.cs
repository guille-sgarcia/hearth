using System;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Building;

/// <summary>Found in review of swarm/terrain 19c70bb0, and fails there: grass comes up through the flagstone a bench stands on, behind a ready-made house whose
/// yard is shaped with the build tool's own rises. YardGround.Under asks every 20 cm and misses the ridge the levelling round the house makes.</summary>
[Collection("Walk field")]
public class ReviewFootings
{
    [Fact]
    public void TheLawnStaysUnderTheFlagstone()
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null);
        try
        {
            var world = Worlds.CreateLane(7);
            var home = BuildLife.ShellFor(world, "ash", "ash-house");
            var lot = Layout.ChunkById("ash-house")!.Bounds;
            var n = 0;
            foreach (var x in new[] { lot.MinX + 3.2, (lot.MinX + lot.MaxX) / 2, lot.MaxX - 3.2 })
            {
                var shaped = Revise.TryAddTerrain(home, new TerrainPatch { Id = $"hill{n++}", Kind = "rise", X = x, Z = lot.MaxZ - 3.2, Radius = 3.2, Height = 1.1 });
                Assert.True(shaped.Ok && !BuildLife.OutsideLot(shaped.Value, home));
                home = shaped.Value;
            }
            var lawn = FieldTerrain.Of(home);
            var most = 0.0;
            for (var x = 4.0; x <= 16; x += .5)
            {
                var stand = YardGround.Under(lawn, new(x, 13.8), 0, 1.4, .62);
                if (!stand.HasFooting) continue;
                for (var u = -.7; u <= .7; u += .02)
                    for (var v = -.31; v <= .31; v += .02) most = Math.Max(most, Occupy.TerrainHeight(lawn, x + u, 13.8 + v) - stand.Rise);
            }
            Assert.True(most < .01, FormattableString.Invariant($"the lawn is up to {most * 100:0.0} cm over the flagstone"));
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
