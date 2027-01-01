using System.Linq;
using Godot;
using Hearth.People;
using Hearth.Tests.Anim;
using Xunit;

namespace Hearth.Core.Tests.View;

/// <summary>
/// A cut figure is written to disk with everything that moves it (its <see cref="Posing"/>). A field <see cref="Freezer"/> cannot write shows nowhere
/// but in a warning: every figure is cut again at every start, and an export has none to ship.
/// </summary>
public class KeptFigureTests
{
    [Theory, InlineData("shirt"), InlineData("jeans"), InlineData("tee-slim")]
    public void WhatMovesAFigureCanBeWrittenDownAndReadBack(string wardrobe)
    {
        var posing = FigureParts.Of(BodiesInMotionTests.Person(wardrobe).Person.Look).Posing;
        // (As it is cut, and once every field that is filled in on the way has something in it.)
        Same(posing);
        posing.KeepIn(new Cabin(Vector2.Zero, new Vector2(0, 1), 0.2f, true), Transform3D.Identity, 1 / 60f);
        Same(posing);
    }

    static void Same(Posing posing)
    {
        var bytes = Freezer.Freeze(posing).ToArray();
        var back = (Posing)Freezer.Thaw(bytes, bytes.Length)!;
        Assert.NotSame(posing, back);
        Assert.Equal(posing.Frames().ToArray(), back.Frames().ToArray());
    }
}
