using Hearth.Core;
using Xunit;

public class SmokeTests
{
    [Fact]
    public void CoreLoads() => Assert.Equal("Hearth.Core", CoreInfo.Name);
}
