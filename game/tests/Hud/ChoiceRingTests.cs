using System.Collections.Generic;
using System.Linq;
using Hearth.Hud.Glass;
using Xunit;
using Box = Hearth.Hud.Glass.ChoiceRing.Box;

namespace Hearth.Core.Tests;

public class ChoiceRingTests
{
    static readonly Box Room = new(20, 20, 1880, 1040);
    static List<(float W, float H)> Pills(int n) => Enumerable.Range(0, n).Select((i) => (150f + i * 37 % 170, 54f)).ToList();

    static void Apart(IReadOnlyList<Box> boxes)
    {
        for (var i = 0; i < boxes.Count; i++)
            for (var j = i + 1; j < boxes.Count; j++) Assert.False(boxes[i].Meets(boxes[j]), $"{i} lies on {j}");
    }

    [Theory]
    [InlineData(40)]
    [InlineData(70)]
    [InlineData(130)]
    public void NoPillLiesOnAnotherOrOnTheMiddle(float clear)
    {
        for (var n = 1; n <= 9; n++)
            foreach (var last in new[] { false, true })
            {
                var ring = ChoiceRing.Round(Pills(n), clear, last);
                Assert.Equal(n, ring.Count);
                Apart(ring);
                Assert.All(ring, (b) => Assert.False(b.Meets(new Box(-clear, -clear, clear * 2, clear * 2))));
            }
    }

    [Fact]
    public void TheLikeliestIsOverItAndTheLastUnderIt()
    {
        var ring = ChoiceRing.Round(Pills(8), 60, true);
        Assert.Equal(0, ring[0].X + ring[0].W / 2, 3);
        Assert.Equal(ring[0].Y, ring.Min((b) => b.Y));
        Assert.Equal(ring[^1].Y, ring.Max((b) => b.Y));
    }

    [Fact]
    public void WithRoomItStaysRoundItsThing()
    {
        var placed = ChoiceRing.Place(Pills(6), 960, 500, 60, false, [], Room)!.Value;
        Assert.Equal((960f, 500f), (placed.X, placed.Y));
    }

    [Theory]
    [InlineData(30, 500)]
    [InlineData(1895, 30)]
    [InlineData(960, 1075)]
    [InlineData(21, 1050)]
    public void AtTheWindowsEdgeItMovesInWhole(float x, float y)
    {
        var placed = ChoiceRing.Place(Pills(9), x, y, 70, true, [], Room)!.Value;
        Assert.All(placed.Pills, (b) => Assert.True(Room.Holds(b)));
        Apart(placed.Pills);
    }

    [Fact]
    public void ItKeepsOffBothFaces()
    {
        Box me = new(900, 330, 120, 130), them = new(760, 340, 120, 130);
        var placed = ChoiceRing.Place(Pills(9), 820, 400, 66, true, [me, them], Room)!.Value;
        Assert.All(placed.Pills, (b) => Assert.False(b.Meets(me) || b.Meets(them)));
    }

    [Fact]
    public void TheNameStandsOverTheRingAndMovesWithIt()
    {
        var placed = ChoiceRing.Place(Pills(8), 960, 40, 60, true, [], Room, (300, 90))!.Value;
        Assert.True(Room.Holds(placed.Crown));
        Assert.True(placed.Crown.Y + placed.Crown.H < placed.Pills[0].Y);
        Assert.Equal(8, placed.Pills.Count);
    }

    [Fact]
    public void WhereThereIsNoRoomItSaysSo() => Assert.Null(ChoiceRing.Place(Pills(9), 200, 200, 60, true, [], new Box(0, 0, 400, 300)));

    [Fact]
    public void ARingThatHasToMoveStaysNearerToItsOwnPersonThanToTheOther()
    {
        // One at the window's edge, the other to the left of them: round the other would be the nearest free place.
        var (x, y) = (1800f, 560f);
        var other = (X: 1290f, Y: 540f);
        var keeps = new List<Box> { new(x - 60, y - 60, 120, 120), new(other.X - 60, other.Y - 60, 120, 120) };
        if (ChoiceRing.Place(Pills(6), x, y, 60, true, keeps, Room, (300, 100), other) is not { } ring) return;
        float Far(float ax, float ay) => (ring.X - ax) * (ring.X - ax) + (ring.Y - ay) * (ring.Y - ay);
        Assert.True(Far(x, y) < Far(other.X, other.Y));
    }
}
