using System.Linq;
using Hearth.Core.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Hud;

public class OverheadLampTests
{
    [Fact]
    public void TheFloorUnderACeilingLampHasItsSwitch()
    {
        var world = Worlds.CreateFurnishedLane(1);
        var player = world.Agents.First((a) => a.Role == "player");
        var lamp = world.Objects.First((o) => BuildLife.Overhead(o));
        var floor = HudCapture.GroundTarget(lamp.X + .5, .34, lamp.Z, lamp.Story ?? 0);

        var card = HudCapture.CardFor(world, player, floor)!;
        Assert.Equal(new[] { "go", "overhead" }, card.Items.Select((i) => i.Id.Split(':')[0]));
        Assert.StartsWith("Turn off the ", card.Items[1].Label);

        var (id, offer) = HudCapture.OverheadOf(card.Items[1].Id)!.Value;
        Assert.True(Actions.QueueUse(world, player, id, offer).Ok);
        Assert.Equal(false, lamp.Lit);
        Assert.StartsWith("Turn on the ", HudCapture.CardFor(world, player, floor)!.Items[1].Label);

        Assert.Single(HudCapture.CardFor(world, player, HudCapture.GroundTarget(lamp.X + 40, 0, lamp.Z + 40, 0))!.Items);
        Assert.Null(HudCapture.OverheadOf("go"));
    }

    [Fact]
    public void OnlyWhatHangsIsOverhead()
    {
        var world = Worlds.CreateFurnishedLane(1);
        var overhead = world.Objects.Where(BuildLife.Overhead).ToList();
        Assert.NotEmpty(overhead);
        Assert.All(overhead, (o) => Assert.Matches("light|endant|handelier", o.Label));
        Assert.DoesNotContain(world.Objects, (o) => o.Id == "ash-lamp" && BuildLife.Overhead(o));
    }

    [Fact]
    public void TheNextRoomsLampIsNotOffered()
    {
        var world = Worlds.CreateFurnishedLane(1);
        var player = world.Agents.First((a) => a.Role == "player");
        var (near, far) = (0, 0);
        foreach (var lamp in world.Objects.Where(BuildLife.Overhead).ToList())
            for (var turn = 0; turn < 16; turn++)
            {
                var (x, z) = (lamp.X + 1.1 * System.Math.Cos(turn * System.Math.PI / 8), lamp.Z + 1.1 * System.Math.Sin(turn * System.Math.PI / 8));
                var same = HomeRooms.RoomAt(world, x, z, lamp.Story ?? 0)?.RoomId == HomeRooms.RoomAt(world, lamp.X, lamp.Z, lamp.Story ?? 0)?.RoomId;
                var offered = HudCapture.CardFor(world, player, HudCapture.GroundTarget(x, .34, z, lamp.Story ?? 0))!.Items.Any((i) => i.Id.StartsWith($"overhead:{lamp.Id}|"));
                if (!same) { far++; Assert.False(offered); } else if (offered) near++;
            }
        Assert.True(near > 0 && far > 0, $"{near} in the lamp's room, {far} outside it");
    }
}
