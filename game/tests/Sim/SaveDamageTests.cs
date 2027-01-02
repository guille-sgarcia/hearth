using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Saves that went wrong: cut short, with parts missing or of the wrong kind, and the save slot that must never lose the
/// player's day over one. A damaged save is refused with <see cref="InvalidDataException"/> or loads and plays.
/// </summary>
[Collection("Walk field")]
public class SaveDamageTests
{
    readonly ITestOutputHelper _output;
    public SaveDamageTests(ITestOutputHelper output) => _output = output;

    static string Fixture(string name) => File.ReadAllText(Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", name));

    /// <summary>A lane an afternoon in, with people walking, using, talking and a house built on.</summary>
    static string Busy()
    {
        BuildLife.ResetPublished();
        var soak = new Soak(5);
        soak.Run(1, reloadEvery: 0);
        return SaveFormat.SaveWorld(soak.World, "2026-01-01T00:00:00.000Z");
    }

    static void Done()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    /// <summary>Null when it was refused politely or loads, plays three hours and saves again; else what broke.</summary>
    static string? Try(string raw)
    {
        World world;
        try { world = SaveFormat.LoadWorld(raw); }
        catch (InvalidDataException) { return null; }
        try
        {
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            for (var i = 0; i < 30; i++) SimLoop.Simulate(world, 1);
            var snap = new SimThread(world).Latest();
            if (snap.Agents.Any((a) => !double.IsFinite(a.X) || !double.IsFinite(a.Z) || !double.IsFinite(a.Hunger))) return "somebody is nowhere";
            SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            return null;
        }
        catch (Exception error)
        {
            var at = error.StackTrace?.Split('\n').FirstOrDefault((l) => l.Contains("Hearth.Core.Sim"))?.Trim() ?? "";
            return $"{error.GetType().Name} {at[..Math.Min(170, at.Length)]}";
        }
    }

    [Fact]
    public void AStreetMissingFromTheMeetingPlacesIsRefusedBeforeAnyoneMeets()
    {
        var raw = JsonNode.Parse(SaveFormat.SaveWorld(Worlds.CreateLane()))!;
        raw["world"]!["bondCity"]!.AsObject().Remove("places");
        Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld(raw.ToJsonString()));
    }

    [Fact]
    public void ACutOffSaveIsRefusedWhereverItWasCut()
    {
        var raw = Fixture("save-seed42-30h.json");
        for (var i = 0; i < 60; i++)
            Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld(raw[..(raw.Length * i / 60)]));
        foreach (var junk in new[] { "", "null", "[]", "7", "{}", "\0\0\0\0", "{\"schemaVersion\":\"9\",\"world\":{}}" })
            Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld(junk));
    }

    /// <summary>Every place in the tree, one example of each path (list items and map entries counted as one).</summary>
    static List<string[]> Places(JsonNode root)
    {
        var list = new List<string[]>();
        var seen = new HashSet<string>();
        void Walk(JsonNode? node, List<string> path, string shape)
        {
            if (path.Count > 0 && seen.Add(shape + (node is JsonObject ? "{}" : node is JsonArray ? "[]" : ""))) list.Add(path.ToArray());
            if (node is JsonObject o) foreach (var (key, value) in o) Walk(value, path.Append(key).ToList(), $"{shape}.{key}");
            if (node is JsonArray a) for (var i = 0; i < a.Count; i++) Walk(a[i], path.Append(i.ToString()).ToList(), shape + "[]");
        }
        Walk(root, new(), "");
        return list;
    }

    static void Damage(JsonNode root, string[] path, string how)
    {
        var at = root;
        foreach (var step in path[..^1]) at = at is JsonArray l ? l[int.Parse(step)]! : at[step]!;
        JsonNode? with = how switch { "null" => null, "number" => JsonValue.Create(-7), "text" => JsonValue.Create("nonsense"), "list" => new JsonArray(), "object" => new JsonObject(), _ => null };
        if (at is JsonArray list) { if (how == "gone") list.RemoveAt(int.Parse(path[^1])); else list[int.Parse(path[^1])] = with; }
        else if (how == "gone") ((JsonObject)at).Remove(path[^1]);
        else at[path[^1]] = with;
    }

    /// <summary>
    /// Any one thing gone or turned into something else. (A share of them each run is too few to trust, and all of them too many:
    /// <c>HEARTH_DAMAGE=all</c> tries every one.)
    /// </summary>
    [Fact]
    public void AnyOnePartDamagedIsRefusedOrPlays()
    {
        try
        {
            var raw = Busy();
            var places = Places(JsonNode.Parse(raw)!["world"]!);
            var hows = new[] { "gone", "null", "number", "text", "list", "object" };
            var all = Environment.GetEnvironmentVariable("HEARTH_DAMAGE") == "all";
            var broke = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            var tried = 0;
            for (var i = 0; i < places.Count; i++)
                foreach (var how in all ? hows : new[] { hows[i % hows.Length] })
                {
                    if (!all && i % 6 != 0) continue;
                    tried++;
                    var root = JsonNode.Parse(raw)!;
                    Damage(root["world"]!, places[i], how);
                    BuildLife.ResetPublished();
                    if (Try(root.ToJsonString()) is not { } fault) continue;
                    if (!broke.TryGetValue(fault, out var where)) broke[fault] = where = new();
                    where.Add($"{string.Join(".", places[i])} {how}");
                }
            _output.WriteLine($"{places.Count} places, {tried} tried, {broke.Values.Sum((w) => w.Count)} broke");
            var text = string.Join("\n", broke.Select((b) => $"{b.Value.Count}x {b.Key}\n      {string.Join(", ", b.Value.Take(4))}"));
            Assert.True(broke.Count == 0, text);
        }
        finally { Done(); }
    }

    /// <summary>A walk to a ride or to the end of a trip that no longer says where the trip goes is dropped; it stopped the day at its first step.</summary>
    [Theory]
    [InlineData("board")]
    [InlineData("arrive")]
    public void ATripWithNowhereToGoIsDropped(string leg)
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(7);
            var soren = world.Agents.First((a) => a.Id == "soren");
            Actions.CancelAction(world, soren);
            Channels.Place(Channels.EnsureChannels(soren), new Hearth.Core.Sim.Action { Type = "go", Waypoints = new List<Waypoint> { new(soren.X + 5, soren.Z, 0) }, Next = new Followup { Type = leg }, Stuck = 0 });
            Channels.Mirror(soren);
            var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-01-01T00:00:00.000Z"));
            Assert.Null(copy.Agents.First((a) => a.Id == "soren").Action);
        }
        finally { Done(); }
    }

    /// <summary>What trying every place found and the share of them each run passes by.</summary>
    [Theory]
    [InlineData("economy.stalls")]
    [InlineData("economy.households.0.employments.0.characterId")]
    [InlineData("economy.ledger")]
    [InlineData("clock")]
    [InlineData("activeChunks")]
    public void ThesePartsDamagedAreRefusedOrPlay(string place)
    {
        try
        {
            var raw = Busy();
            foreach (var how in new[] { "gone", "null", "number", "text", "list", "object" })
            {
                var root = JsonNode.Parse(raw)!;
                Damage(root["world"]!, place.Split('.'), how);
                BuildLife.ResetPublished();
                Assert.Null(Try(root.ToJsonString()));
            }
        }
        finally { Done(); }
    }

    [Theory]
    [InlineData("save-seed42-30h.json")]
    [InlineData("save-seed7-0h.json")]
    [InlineData("save-seed7-48h.json")]
    [InlineData("save-seed7-6h.json")]
    [InlineData("save-seed7-6h-broken.json")]
    public void AnOldSavePlaysOn(string name)
    {
        try
        {
            BuildLife.ResetPublished();
            var world = SaveFormat.LoadWorld(Fixture(name));
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            for (var i = 0; i < 400; i++) SimLoop.Simulate(world, 1);
            var text = SaveFormat.SaveWorld(world, "x");
            Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), "x")));
        }
        finally { Done(); }
    }

    // ---- The slot ----------------------------------------------------------------------------------

    static void InSlot(Action<string> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"hearth-slot-{Guid.NewGuid():N}");
        try { test(folder); }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    static string OnDay(double day)
    {
        var world = Worlds.CreateWorld(7);
        world.Clock.Day = day;
        return SaveFormat.SaveWorld(world);
    }

    [Fact]
    public void ADamagedSaveFallsBackToTheOneBeforeAndIsPutAside() => InSlot((folder) =>
    {
        Assert.Null(AppSave.OpenSave(folder));
        AppSave.WriteSave(folder, OnDay(3));
        AppSave.WriteSave(folder, OnDay(4));
        Assert.Equal(4, AppSave.OpenSave(folder)!.Clock.Day);
        var path = Path.Combine(folder, AppSave.FILE_NAME);
        File.WriteAllText(path, OnDay(4)[..5000]);
        var said = new List<string>();
        Assert.Equal(3, AppSave.OpenSave(folder, said.Add)!.Clock.Day);
        Assert.Single(said);
        // Opening moves nothing. The next save, once written, puts the damaged one aside and leaves the good one within reach.
        Assert.Equal(5000, new FileInfo(path).Length);
        AppSave.WriteSave(folder, OnDay(5));
        Assert.Equal(5000, new FileInfo(Path.Combine(folder, AppSave.DAMAGED_NAME)).Length);
        Assert.Equal(5, AppSave.OpenSave(folder)!.Clock.Day);
        File.WriteAllText(path, "{");
        Assert.Equal(3, AppSave.OpenSave(folder)!.Clock.Day);
    });

    [Fact]
    public void ADamagedOnlySaveIsKeptAsideAndRefused() => InSlot((folder) =>
    {
        AppSave.WriteSave(folder, "{\"schemaVersion\":");
        Assert.Throws<InvalidDataException>(() => AppSave.OpenSave(folder));
        AppSave.WriteSave(folder, OnDay(1));
        Assert.Equal("{\"schemaVersion\":", File.ReadAllText(Path.Combine(folder, AppSave.DAMAGED_NAME)));
    });

    [Fact]
    public void ShutBetweenTheTwoMovesOfASaveTheOneBeforeIsOpened() => InSlot((folder) =>
    {
        AppSave.WriteSave(folder, OnDay(3));
        File.Move(Path.Combine(folder, AppSave.FILE_NAME), Path.Combine(folder, AppSave.PREVIOUS_NAME));
        Assert.Equal(3, AppSave.OpenSave(folder)!.Clock.Day);
    });
}
