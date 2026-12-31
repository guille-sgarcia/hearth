using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Leaving build mode, a load and an edit, each in the order that once lost or delayed the house.</summary>
public class HouseFetchTests
{
    static System.Threading.Tasks.Task<(long World, double Revision)> Read(SimThread sim) =>
        sim.Ask(world => (sim.CommandWorldVersion, world.BuildRevision));

    static FetchResult Judge((long World, double Revision) read, SimSnapshot seen, bool dirty, bool immediate = true) =>
        HouseFetch.Judge(false, immediate, dirty, read.World, read.Revision, seen.WorldVersion, seen.BuildRevision);

    [Fact]
    public void TheHouseLeftInBuildModeShowsWhicheverComesFirstTheReplyOrTheSnapshot()
    {
        using var sim = new SimThread(Worlds.CreateWorld(7)) { Pace = 0 };
        sim.Advance(0);
        var before = sim.Latest();
        var edited = Worlds.CreateWorld(7);
        edited.BuildRevision = before.BuildRevision + 3;
        // The click's own frame: the new world is posted, then the houses are asked for with the old snapshot in hand.
        sim.ReplaceWorld(edited);
        var asked = Read(sim);
        Assert.False(asked.IsCompleted);
        sim.Advance(0);
        Assert.True(asked.IsCompletedSuccessfully);
        var read = asked.Result;
        // The reply first: the view still holds the old snapshot.
        Assert.Equal(FetchResult.Present, Judge(read, before, dirty: false));
        // The snapshot first: seeing the new world has asked for another reading.
        var after = sim.Latest();
        Assert.True(after.WorldVersion > before.WorldVersion);
        Assert.Equal((after.WorldVersion, after.BuildRevision), read);
        Assert.Equal(FetchResult.Present, Judge(read, after, dirty: true));
        // With a house of ours standing there is no hurry: the fresh reading is waited for.
        Assert.Equal(FetchResult.Retry, Judge(read, after, dirty: true, immediate: false));
        Assert.Equal(FetchResult.Defer, Judge(read, after, dirty: false, immediate: false));
    }

    [Fact]
    public void HousesReadBeforeALoadOrAnEditAreNeverShownAfterIt()
    {
        using var sim = new SimThread(Worlds.CreateWorld(7)) { Pace = 0 };
        var old = Read(sim);
        var loaded = Worlds.CreateWorld(8);
        // (A loaded world may have been edited less often than the one it replaces.)
        sim.Post(world => { world.BuildRevision = 40; return world; });
        var edited = Read(sim);
        sim.ReplaceWorld(loaded);
        sim.Advance(0);
        var now = sim.Latest();
        Assert.True(edited.Result.Revision > now.BuildRevision);
        foreach (var immediate in new[] { true, false })
        foreach (var dirty in new[] { true, false })
        {
            Assert.Equal(FetchResult.Retry, Judge(old.Result, now, dirty, immediate));
            Assert.Equal(FetchResult.Retry, Judge(edited.Result, now, dirty, immediate));
        }
        var stale = Read(sim);
        sim.Post(world => { world.BuildRevision += 1; return world; });
        sim.Advance(0);
        Assert.Equal(FetchResult.Retry, Judge(stale.Result, sim.Latest(), dirty: false));
    }
}
