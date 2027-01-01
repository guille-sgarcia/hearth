using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using BuildLife = Hearth.Core.Sim.BuildLife;
using Occupy = Hearth.Core.Building.Occupy;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Building;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Games written by the versions before this one, by those versions themselves, opened from a slot as a player opens them, and lived on in.</summary>
[Collection("Walk field")]
public class OldSavesTests
{
    static string Written(string name)
    {
        using var file = new StreamReader(new GZipStream(File.OpenRead(Path.Combine(Gltf.RepoRoot(), "game", "tests", "fixtures", name + ".json.gz")), CompressionMode.Decompress));
        return file.ReadToEnd();
    }

    static void In(string name, Action<World, World> look)
    {
        var root = Path.Combine(Path.GetTempPath(), "hearth-old-" + Guid.NewGuid().ToString("N"));
        try
        {
            BuildLife.ResetPublished();
            Directory.CreateDirectory(root);
            var text = Written(name);
            File.WriteAllText(Path.Combine(root, AppSave.NAME + ".json"), text);
            var warned = "";
            var world = AppSave.OpenSave(root, (said) => warned += said)!;
            Assert.Equal("", warned);
            look(SaveFormat.LoadWorld(text), world);
            Same(world);
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Same(World world)
    {
        var text = SaveFormat.SaveWorld(world, "x");
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), "x")));
    }

    static void Live(World world, double days)
    {
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = Life.Now(world) + days * 1440;
        while (Life.Now(world) < end) SimLoop.Simulate(world, 1);
    }

    /// <summary>A day saved by main (932869db), which knows nothing of any of this: opened, lived on in, and with everything turned on.</summary>
    [Fact]
    public void ADaySavedByMainGoesOn() => In("roles-932869db", (was, world) =>
    {
        Assert.Equal(was.Agents.Select((agent) => agent.Id), world.Agents.Select((agent) => agent.Id));
        Assert.Equal(was.Clock.Day, world.Clock.Day);
        Live(world, 2);
        Same(world);
        Crime.SetDark(world, "everyone");
        Crime.SetPetty(world, true);
        Live(world, 4);
        Assert.All(world.Households.Where((home) => home.Id != "ash"), (home) => Assert.NotEmpty(home.MemberIds));
        foreach (var agent in world.Agents.Where((agent) => agent.Role != "player")) { Believed.Seek(world, agent.Id); Believed.Out(world, agent.Id); }
    });

    [Fact]
    public void AGameFromBeforeCrimeHasItOnlyIfThePlayerStartsIt() => In("next-7a2ee557-d20", (was, world) =>
    {
        Assert.Equal("mine", Crime.DarkOf(world));
        Assert.Equal("Only if I start it", Crime.DarkLabel(Crime.DarkOf(world)));
        Assert.Equal(was.Agents.Select((agent) => agent.Id), world.Agents.Select((agent) => agent.Id));
        Assert.Equal(was.Clock.Day, world.Clock.Day);
        // (The station and its small cases come with the settings row, or with the first who takes work there.)
        Assert.Equal(Crime.NEW_GAMES == "everyone", world.Life!.Police != null);
        Assert.Equal(Crime.NEW_GAMES == "everyone", Crime.Petty(world));
        Live(world, 14);
        Assert.Equal("mine", Crime.DarkOf(world));
        Assert.Empty(world.Life!.Crime?.Plans ?? new());
        Assert.DoesNotContain(world.Life!.Crime?.Cases ?? new(), (item) => Crime.IsDark(item.Kind));
    });

    [Fact]
    public void ACaseFromTheVersionBeforeGoesOn() => In("crime-257d0733-case", (was, world) =>
    {
        Assert.Equal("everyone", Crime.DarkOf(world));
        Assert.Equal(was.Life!.Crime!.Cases.Select((item) => $"{item.Id} {item.Kind} {item.State} {item.Doer}"), world.Life!.Crime!.Cases.Select((item) => $"{item.Id} {item.Kind} {item.State} {item.Doer}"));
        var open = Assert.Single(world.Life.Crime.Cases, (item) => item.State == "open" && item.Kind is "killing" or "attempt");
        Live(world, 12);
        Assert.NotEqual("open", Crime.CaseOf(world, open.Id)?.State ?? "gone");
    });

    [Fact]
    public void SomebodyInJailInTheVersionBeforeSitsItOutAndComesHome() => In("crime-257d0733-jail", (was, world) =>
    {
        var row = Assert.Single(world.Life!.Crime!.Custody, (one) => one.State == "jail");
        Assert.Equal(was.Life!.Crime!.Custody.Single((one) => one.State == "jail").Days, row.Days);
        Assert.True(Law.Kept(world, row.Who));
        Live(world, 2);
        Assert.True(Law.Kept(world, row.Who));
        Live(world, row.Days);
        Assert.False(Law.Kept(world, row.Who));
        Assert.Contains(world.Agents, (agent) => agent.Id == row.Who);
    });
}
