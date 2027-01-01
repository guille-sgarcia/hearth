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

    static Box Head(float x, float y, float half) => new(x - half, y - half, half * 2, half * 2);

    [Fact]
    public void TheListStandsBesideSomebodyWhoLeansOutOfThePicture()
    {
        // Their head is past the right edge, their feet are not; the whole left is free.
        List<Box> keeps = [Head(1940, 455, 75)], bodies = KitRules.Body(1940, 455, 1770, 760, 75);
        var at = ChoiceRing.Beside(324, 526, 1940, 455, keeps, bodies, Room);
        Assert.True(Room.Holds(at));
        Assert.All(keeps.Concat(bodies), (b) => Assert.False(b.Meets(at)));
    }

    [Fact]
    public void TheListCoversABodyBeforeAFace()
    {
        // Bodies everywhere, one face in the middle.
        List<Box> keeps = [Head(960, 540, 60)];
        var at = ChoiceRing.Beside(300, 500, 960, 540, keeps, [Room], Room);
        Assert.False(keeps[0].Meets(at));
    }

    [Fact]
    public void TheRingOfAThingKeepsOffWhoStandsBesideIt()
    {
        List<Box> keeps = [Head(830, 600, 48)], bodies = KitRules.Body(830, 600, 850, 850, 48);
        var ring = ChoiceRing.Best([(208, 56), (262, 122)], 764, 737, 44, false, keeps, bodies, Room, (162, 45), null, 80, false)!.Value;
        Box disc = new(ring.X - 40, ring.Y - 40, 80, 80);
        Assert.All(ring.Pills.Append(ring.Crown).Append(disc), (b) => Assert.DoesNotContain(keeps.Concat(bodies), b.Meets));
    }

    [Fact]
    public void WithNoFreePlaceItCoversTheLeastOfABody()
    {
        // Bodies all over but for the left: only the near places there cover little.
        List<Box> bodies = [new(900, 20, 1000, 1040)];
        var ring = ChoiceRing.Place([(200, 56)], 960, 500, 44, false, [], Room, furthest: 72, bodies: bodies)!.Value;
        Assert.True(ring.X < 900);
        Assert.True(ring.Cost > 1000);
    }

    static readonly List<(float W, float H)> Friendly = [(256, 56), (223, 56), (234, 56), (211, 56), (208, 56), (261, 56), (316, 56), (137, 56)];

    [Fact]
    public void EightChoicesStandRoundTwoWhoTalk()
    {
        // As two stand who talk, at 1920x1080: the closed ring has no place near them, one that opens has.
        List<Box> keeps = [Head(840, 605, 50), Head(970, 475, 50)], bodies = [.. KitRules.Body(840, 605, 850, 860, 50), .. KitRules.Body(970, 475, 965, 705, 50)];
        Assert.Null(ChoiceRing.Place(Friendly, 840, 605, 50, false, keeps, Room, (200, 119), (970, 475), noneUnder: true, furthest: 264));
        var ring = ChoiceRing.Best(Friendly, 840, 605, 50, true, keeps, bodies, Room, (200, 119), (970, 475), 0, true)!.Value;
        Assert.InRange(ring.Cost, 0, 264);
        Assert.All(ring.Pills.Append(ring.Crown), (b) => Assert.DoesNotContain(keeps.Concat(bodies), b.Meets));
        Apart(ring.Pills);
    }

    [Fact]
    public void InASmallWindowTheyAreStillARing()
    {
        // 1280x720, with what stands on the screen there.
        Box room = new(16, 16, 1485, 822);
        List<Box> heads = [Head(666, 290, 44), Head(760, 395, 34)], bodies = [.. KitRules.Body(666, 290, 685, 420, 34), .. KitRules.Body(760, 395, 755, 510, 34)];
        List<Box> keeps = [new(14, 12, 408, 247), new(1054, 12, 452, 94), new(14, 592, 492, 251), new(551, 694, 416, 148), new(1009, 749, 498, 94), new(14, 504, 351, 82), .. heads];
        var ring = ChoiceRing.Best(Friendly, 666, 290, 44, true, keeps, bodies, room, (200, 119), (760, 395), 0, true)!.Value;
        Assert.InRange(ring.Cost, 0, 264);
        Assert.All(ring.Pills.Append(ring.Crown), (b) => Assert.True(room.Holds(b) && !keeps.Exists(b.Meets)));
    }
}
