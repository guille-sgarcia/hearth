using Hearth.Core.View;
using Xunit;

namespace Hearth.Core.Tests.View;

public class SkyRefreshTests
{
    static readonly float[] Blue = [0.1f, 0.3f, 0.7f], Up = [0f, 1f, 0f], Night = [0f], Still = [0f, 0f];

    static SkyRefresh Shown()
    {
        var refresh = new SkyRefresh();
        Assert.True(refresh.Due(Blue, Up, Night, Still));
        return refresh;
    }

    [Fact]
    public void ASkyThatStandsStillIsDoneOnce()
    {
        var refresh = Shown();
        for (int i = 0; i < 100; i++) Assert.False(refresh.Due(Blue, Up, Night, Still));
    }

    [Fact]
    public void SlowDriftAddsUp()
    {
        // (Held against the last one done, not the last one seen, or a slow change would never be drawn.)
        var refresh = Shown();
        int done = 0;
        for (int i = 1; i <= 1000; i++) if (refresh.Due(Blue, Up, Night, [i * 0.0002f, 0])) done++;
        Assert.InRange(done, 8, 10);
    }

    [Fact]
    public void EachKindOfChangeCounts()
    {
        Assert.True(Shown().Due([0.1f, 0.3f, 0.71f], Up, Night, Still));
        Assert.True(Shown().Due(Blue, [0.02f, 1f, 0f], Night, Still));
        Assert.True(Shown().Due(Blue, Up, [0.02f], Still));
        Assert.True(Shown().Due(Blue, Up, Night, [0f, 0.03f]));
        Assert.True(Shown().Due(Blue, Up, [float.NaN], Still));
    }

    [Fact]
    public void AfterAJumpItIsDue()
    {
        var refresh = Shown();
        refresh.Forget();
        Assert.True(refresh.Due(Blue, Up, Night, Still));
    }
}
