using System.Linq;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>What a small child is drawn in follows the child, not the name: a loaded day's Ollie stood there in the dress of the one before.</summary>
public class LittleLooksTests
{
    static LookV2 Made(int seed) => LookRandom.RandomLook(LookData.CATALOGUE, new RngStream((uint)seed).Next);
    static string Key(Appearance look) => System.Text.Json.JsonSerializer.Serialize(look.ToRender());

    [Fact]
    public void AnotherDaysChildUnderTheSameNameAndAgeIsDrawnAsThemselves()
    {
        var kept = new LittleLooks(); LookV2 here = Made(3), there = Made(11);
        var one = kept.Of("ollie", here, 2); Assert.Same(one, kept.Of("ollie", here, 2));
        var two = kept.Of("ollie", there, 2);
        Assert.NotSame(one, two); Assert.NotEqual(Key(one), Key(two));
        Assert.Equal(Key(new LittleLooks().Of("ollie", there, 2)), Key(two)); // (as a fresh start would have it)
        Assert.NotSame(two, kept.Of("ollie", there, 3));
    }

    /// <summary>Dressed anew in the same world, by a new look or in the one there is; the same look read in again is no new one.</summary>
    [Fact]
    public void AChangeIsSeenWithoutLoading()
    {
        var kept = new LittleLooks(); var look = Made(3); var one = kept.Of("ollie", look, 2);
        var again = System.Text.Json.JsonSerializer.Deserialize<LookV2>(System.Text.Json.JsonSerializer.Serialize(look, LookJson()), LookJson())!;
        Assert.Same(one, kept.Of("ollie", again, 2));
        look = again; look.Person.Skin.Tone = "#3b2519"; Appearance? now = null; int asked = 0;
        while (asked++ <= LittleLooks.Every && ReferenceEquals(now = kept.Of("ollie", look, 2), one)) { }
        Assert.NotSame(one, now); Assert.Equal("#3b2519", now!.Skin); Assert.Same(now, kept.Of("ollie", look, 2));
        kept.Forget("ollie"); Assert.NotSame(now, kept.Of("ollie", look, 2));
    }

    static System.Text.Json.JsonSerializerOptions LookJson() => new();
}
