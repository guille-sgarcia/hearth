using Hearth.Core.View;
using Xunit;

namespace Hearth.Core.Tests.View;

public class LightHistoryTests
{
    [Theory]
    [InlineData(-1, 12, false)]
    [InlineData(23.99f, 0.01f, false)]
    [InlineData(0.01f, 23.99f, false)]
    [InlineData(12, 12.25f, false)]
    [InlineData(23.8f, 0.1f, true)]
    [InlineData(12, 2, true)]
    [InlineData(2, 12, true)]
    public void OnlyLargeClockChangesRestartLighting(float previous, float hour, bool jumped)
        => Assert.Equal(jumped, LightHistory.Jumped(previous, hour));

    [Fact]
    public void AnotherJumpRestartsTheFullWait()
    {
        var history = new LightHistory(100);
        Assert.False(history.Ready(123));
        Assert.True(history.Ready(124));
        history.Restart(130);
        history.Restart(145);
        Assert.False(history.Ready(168));
        Assert.True(history.Ready(169));
    }
}
