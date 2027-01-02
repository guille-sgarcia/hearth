using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class CaseViewTests
{
    [Fact]
    public void ThePublishedSceneFollowsDiscoveryAndExpiresWithoutReusingOldRecords()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        var frame = new SimSnapshot();
        void Publish() => frame.Fill(w, 1, 0, 1, 0);
        item.Found = null;
        Publish();
        Assert.Empty(frame.Scenes);
        item.Found = Life.Now(w);
        Publish();
        var first = frame.Scenes;
        Assert.Equal("sheet", Assert.Single(first).Kind);
        item.Found -= 180;
        Publish();
        Assert.Equal("outline", Assert.Single(frame.Scenes).Kind);
        Assert.Equal("sheet", Assert.Single(first).Kind);
        item.Found = Life.Now(w) - 4*1440;
        Publish();
        Assert.Empty(frame.Scenes);
    }
}
