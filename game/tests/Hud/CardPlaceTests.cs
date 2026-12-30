using Godot;
using Xunit;
using Hearth.Hud;

namespace Hearth.Core.Tests.Hud;

/// <summary>The action card finds room among the HUD's panels.</summary>
public class CardPlaceTests
{
    static readonly Rect2 Screen = new(8, 8, 1264, 704);

    [Fact]
    public void StaysWhereItIsWithNothingInTheWay() =>
        Assert.Equal(new Vector2(500, 200), CardPlace.Nearest(new Rect2(500, 200, 196, 140), [new Rect2(16, 380, 340, 214)], Screen));

    [Fact]
    public void GoesToTheNearestFreeSide()
    {
        // The guide and alerts bottom right, as at 1280 by 720: the bed's card stood 121 px into them.
        var aside = new Rect2(996, 294, 274, 322);
        var at = CardPlace.Nearest(new Rect2(921, 316, 196, 140), [aside], Screen);
        Assert.False(new Rect2(at, new Vector2(196, 140)).Intersects(aside));
        Assert.Equal(new Vector2(800, 316), at);
    }

    [Fact]
    public void ClearOfEverythingAtOnce()
    {
        // Moving off one must not land it on the next.
        Rect2[] keeps = [new(300, 480, 400, 100), new(700, 200, 300, 400), new(0, 0, 290, 720)];
        var card = new Rect2(560, 400, 196, 300);
        var at = CardPlace.Nearest(card, keeps, Screen);
        foreach (var k in keeps) Assert.False(new Rect2(at, card.Size).Intersects(k));
        Assert.True(Screen.Encloses(new Rect2(at, card.Size)));
    }

    [Fact]
    public void WithNoRoomItStaysOnTheScreen()
    {
        var at = CardPlace.Nearest(new Rect2(1200, 600, 196, 300), [new Rect2(0, 0, 1280, 720)], Screen);
        Assert.Equal(new Vector2(1076, 412), at);
    }

    [Theory]
    [InlineData(500, 20, 500, 20)]  // clear of it
    [InlineData(950, 20, 900, 20)]  // half over its edge: slid left
    [InlineData(1150, 80, 1150, 100)] // well inside, near its foot: goes under
    public void WhatFollowsAPersonKeepsOffTheBoard(float x, float y, float toX, float toY)
    {
        var at = CardPlace.Beside(new Rect2(x, y, 100, 40), new Rect2(1000, 0, 280, 100));
        Assert.Equal(new Vector2(toX, toY), at);
    }

    [Theory]
    [InlineData(-100, 360, 0, 333)]
    [InlineData(1400, 360, 980, 333)]
    [InlineData(640, -100, 490, 0)]
    [InlineData(640, 900, 490, 666)]
    [InlineData(640, 360, 490, 0)]
    public void EdgeKeepsTheEntireNeedLabelVisible(float x, float y, float left, float top)
    {
        var at = CardPlace.Edge(new Vector2(1280, 720), new Vector2(x, y), new Vector2(300, 54));
        Assert.True(at.DistanceTo(new Vector2(left, top)) < .01f);
    }
}
