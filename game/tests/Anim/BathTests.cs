using System;
using System.Linq;
using Hearth.Anim;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>A bath and a visit to the toilet, at any length of them: covered all the way, over the rim and not through it, and no jumps.</summary>
public class BathTests
{
    const float Dt = 1 / 120f;

    static T[] Whole<T>(string clip, float hold, Func<string, float, float, T> at)
    {
        int a = (int)(ObjectActions.ENTER_SECONDS[clip] / Dt), b = (int)(hold / Dt), c = (int)(ObjectActions.EXIT_SECONDS[clip] / Dt);
        return Enumerable.Range(0, a).Select(i => at("enter", i * Dt, hold)).Concat(Enumerable.Range(0, b).Select(i => at("hold", i * Dt, hold - i * Dt))).Concat(Enumerable.Range(0, c).Select(i => at("exit", i * Dt, 0))).ToArray();
    }

    [Theory]
    [InlineData(2.7f)]
    [InlineData(5.3f)]
    [InlineData(12f)]
    [InlineData(30f)]
    public void ABathIsGotIntoAndOutOfWithoutAJump(float hold)
    {
        var all = Whole("soak", hold, BathWay.At);
        // (In a hurry it is drawn quicker, as everything is.)
        float most = 4.2f * Dt / BathWay.Pace(hold);
        for (int i = 1; i < all.Length; i++)
        {
            var (m, w) = (all[i], all[i - 1]);
            foreach (var (now, was) in new[] { (m.Up * 0.5f, w.Up * 0.5f), (m.In, w.In), (m.Down, w.Down), (m.Turned, w.Turned) }) Assert.True(MathF.Abs(now - was) < most, $"{MathF.Abs(now - was):0.000} at {i * Dt:0.00} s ({m.Move})");
            if (m.Move == w.Move && m.Round >= 0) Assert.True(m.Round >= w.Round - 1e-3f && m.Round - w.Round < 0.03f, $"{m.Move} {w.Round:0.00} to {m.Round:0.00}");
        }
        Assert.All(all.Skip(40), m => Assert.Equal(Costume.Swim, m.Wears));
        Assert.Contains(all, m => m.Down == 1);
        Assert.All(all.Where(m => m.Down == 1), m => Assert.Equal(1, m.In));
        Assert.True(all[^1].Up < 0.05f && all[^1].In < 1e-3f);
        foreach (var move in all.Select(m => m.Move).Distinct().Where(m => m != "")) Assert.Contains(Acts.ById("bath").Moves, m => m.Clip == move);
    }

    /// <summary>Each foot is above the rim for as long as it is over it, and set down on the floor at either side.</summary>
    [Theory]
    [InlineData("bath in")]
    [InlineData("bath in, small")]
    [InlineData("bath out")]
    [InlineData("bath out, small")]
    public void NoFootGoesThroughTheRim(string name)
    {
        var clip = ActClips.All[name]; bool into = name.StartsWith("bath in");
        foreach (var foot in clip.Feet)
            for (int i = 0; i <= 200; i++)
            {
                float t = i / 200f, z = foot.At(t, false, 1).At.Z + BathWay.Over(t) * (BathWay.Outside + BathWay.Inside) - (into ? BathWay.Outside : BathWay.Inside), y = foot.At(t, false, 1).At.Y;
                if (MathF.Abs(z) < 0.07f) Assert.True(y > BathWay.Rim, $"{name}: the {(foot.Side > 0 ? "left" : "right")} foot is {y:0.00} high over the rim at {t:0.00}");
            }
    }

    [Theory]
    [InlineData(1.3f)]
    [InlineData(4f)]
    [InlineData(9f)]
    public void TheToiletIsGotUpFromAndLeftDressed(float hold)
    {
        var all = Whole("toilet", hold, (s, a, l) => ToiletWay.At(s, a, l, 0.8f));
        int enter = (int)(ObjectActions.ENTER_SECONDS["toilet"] / Dt) + 1;
        for (int i = enter + 1; i < all.Length; i++) Assert.True(MathF.Abs(all[i].Z - all[i - 1].Z) < 0.06f, $"{all[i].Z - all[i - 1].Z:0.00} m at {i * Dt:0.00} s");
        // Dressed again before they are half way up, and never undone on their feet away from it.
        Assert.All(all.Where(m => m.Z > 0.3f), m => Assert.False(m.Lowered));
        Assert.Equal(0.8f, all[^1].Z, 1);
        if (hold > 3) Assert.Contains(all, m => m.Flushes);
    }
}
