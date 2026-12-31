using System.IO;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Hud;

/// <summary>On a first start nobody is the pale stand-in: the portraits of all who live in the lane come with the game.</summary>
public class ShippedPortraitsTests
{
    static string Folder()
    {
        for (var at = new DirectoryInfo(System.AppContext.BaseDirectory); at != null; at = at.Parent)
            foreach (var to in new[] { Path.Combine(at.FullName, "portraits"), Path.Combine(at.FullName, "game", "portraits") })
                if (Directory.Exists(to) && Directory.GetFiles(to, "*.face").Length > 0) return to;
        throw new DirectoryNotFoundException("game/portraits");
    }

    [Fact]
    public void EveryoneOfANewGameHasAPortraitThatIsShipped()
    {
        var shipped = Directory.GetFiles(Folder(), "*.face").Select(Path.GetFileNameWithoutExtension).ToHashSet();
        var world = Worlds.CreateLane(7); Life.Ensure(world);
        // As the game asks for them: by what the view is told of each.
        var snap = new SimSnapshot(); snap.Fill(world, 1, 1, 1, 1);
        Assert.Equal(9, snap.Agents.Count);
        var names = snap.Agents.Select(a => (a.Id, Name: PortraitName.Of(a.Appearance, a.Id, a.DrawnStage))).ToList();
        foreach (var (id, name) in names)
            foreach (var mood in new[] { "calm", "flirty", "glad", "low", "sharp", "tired" })
                Assert.True(shipped.Contains($"{name}-{mood}"), $"{id}'s {mood} portrait is not shipped: run game/tools/portraits.sh");
        // And none is carried along that nobody asks for.
        Assert.Equal(names.Count * 6, shipped.Count);
    }
}
