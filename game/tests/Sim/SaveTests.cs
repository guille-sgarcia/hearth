using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The JSON save. A TypeScript save (fixtures from game/tools/save-fixture.ts, five residents) loads
/// and saves again to the text the TypeScript wrote after its own load, so old saves carry over. A world
/// the C# sim made saves to its C#-owned snapshot (<c>snapshot-save-*.json</c>, rewritten with
/// <c>HEARTH_REGEN_GOLDEN=1</c>, see <see cref="Snapshots"/>).
/// </summary>
public class SaveTests
{
    const string SAVED_AT = "2026-01-01T00:00:00.000Z";

    static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", name));

    /// <summary>The first place two JSON texts part, as a path and both values, for a readable failure.</summary>
    internal static string? FirstDifference(string expected, string actual)
    {
        if (expected == actual) return null;
        using var a = JsonDocument.Parse(expected);
        using var b = JsonDocument.Parse(actual);
        return Walk(a.RootElement, b.RootElement, "$") ?? "same JSON values, different text";
    }

    static string Short(JsonElement value)
    {
        var text = value.GetRawText();
        return text.Length > 160 ? text[..160] + "..." : text;
    }

    static string? Walk(JsonElement a, JsonElement b, string path)
    {
        if (a.ValueKind != b.ValueKind) return $"{path}: {Short(a)} vs {Short(b)}";
        switch (a.ValueKind)
        {
            case JsonValueKind.Object:
                {
                    var ak = new List<string>();
                    var bk = new List<string>();
                    foreach (var p in a.EnumerateObject()) ak.Add(p.Name);
                    foreach (var p in b.EnumerateObject()) bk.Add(p.Name);
                    foreach (var key in ak)
                    {
                        if (!b.TryGetProperty(key, out var bv)) return $"{path}.{key}: missing in C# (keys {string.Join(",", bk)})";
                        var inner = Walk(a.GetProperty(key), bv, $"{path}.{key}");
                        if (inner != null) return inner;
                    }
                    foreach (var key in bk)
                    {
                        if (!a.TryGetProperty(key, out _)) return $"{path}.{key}: extra in C#";
                    }
                    if (string.Join(",", ak) != string.Join(",", bk)) return $"{path}: key order {string.Join(",", ak)} vs {string.Join(",", bk)}";
                    return null;
                }
            case JsonValueKind.Array:
                {
                    var al = a.GetArrayLength();
                    var bl = b.GetArrayLength();
                    for (var i = 0; i < Math.Min(al, bl); i++)
                    {
                        var inner = Walk(a[i], b[i], $"{path}[{i}]");
                        if (inner != null) return inner;
                    }
                    return al != bl ? $"{path}: length {al} vs {bl}" : null;
                }
            default:
                return a.GetRawText() == b.GetRawText() ? null : $"{path}: {a.GetRawText()} vs {b.GetRawText()}";
        }
    }

    static void Same(string expected, string actual)
    {
        var difference = FirstDifference(expected, actual);
        Assert.True(difference == null, difference);
    }

    [Theory]
    [InlineData(7, 0)]
    [InlineData(7, 6)]
    [InlineData(42, 30)]
    [InlineData(7, 48)]
    public void AWorldTheSimMadeSavesLikeItsSnapshot(int seed, int hours)
    {
        // The base sim, without the life layer, still saves byte for byte as the TypeScript build did.
        var world = Worlds.CreateWorld(seed);
        world.LifeOff = true;
        for (var hour = 0; hour < hours; hour++) SimLoop.Simulate(world, 40);
        // (The town block, Hearth's own, is left out: TownTests checks it saves and loads.)
        var actual = SaveFormat.SaveWorld(world, SAVED_AT, typeScriptOnly: true);
        var expected = Snapshots.Expect($"snapshot-save-seed{seed}-{hours}h.json", actual);
        Same(expected, actual);
    }

    /// <summary>A save from before the lane had nine residents keeps its five people and keeps running.</summary>
    [Theory]
    [InlineData(7, 6)]
    [InlineData(7, 48)]
    public void ASaveFromBeforeTheNewResidentsLoadsAndKeepsSimulating(int seed, int hours)
    {
        var world = SaveFormat.LoadWorld(Fixture($"save-seed{seed}-{hours}h.json"));
        Assert.Equal(new[] { "mira", "jonah", "adele", "ren", "nia" }, world.Agents.Select((agent) => agent.Id));
        Assert.Equal(new[] { "ash", "birch", "maple" }, world.Households.Select((home) => home.Id));
        var day = world.Clock.Day;
        var minute = world.Clock.Minute;
        for (var hour = 0; hour < 3; hour++) SimLoop.Simulate(world, 40);
        Assert.True(world.Clock.Day > day || world.Clock.Minute > minute);
        Assert.All(world.Agents, (agent) => Assert.True(double.IsFinite(agent.X) && double.IsFinite(agent.Z), agent.Id));
        var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, SAVED_AT));
        Assert.Equal(5, again.Agents.Count);
    }

    [Theory]
    [InlineData(7, 0)]
    [InlineData(7, 6)]
    [InlineData(42, 30)]
    [InlineData(7, 48)]
    public void ATypeScriptSaveLoadsAndSavesAgainLikeTheTypeScript(int seed, int hours)
    {
        var save = Fixture($"save-seed{seed}-{hours}h.json");
        var expected = Fixture($"save-seed{seed}-{hours}h-reloaded.json");
        var actual = SaveFormat.SaveWorld(SaveFormat.LoadWorld(save), SAVED_AT, typeScriptOnly: true);
        Same(expected, actual);
    }

    /// <summary>game/tools/save-repair-fixture.ts: values of the wrong JSON type are repaired as the TypeScript repairs them.</summary>
    [Fact]
    public void ValuesOfTheWrongTypeAreRepairedLikeTheTypeScript()
    {
        var save = Fixture("save-seed7-6h-broken.json");
        var expected = Fixture("save-seed7-6h-broken-reloaded.json");
        Same(expected, SaveFormat.SaveWorld(SaveFormat.LoadWorld(save), SAVED_AT, typeScriptOnly: true));
    }

    [Fact]
    public void ALoadedSaveRoundTripsToIdenticalJson()
    {
        var reloaded = Fixture("save-seed7-6h-reloaded.json");
        Same(reloaded, SaveFormat.SaveWorld(SaveFormat.LoadWorld(reloaded), SAVED_AT, typeScriptOnly: true));
    }

    [Fact]
    public void ALoadedSaveKeepsSimulatingLikeTheWorldItCameFrom()
    {
        var world = Worlds.CreateWorld(7);
        for (var hour = 0; hour < 6; hour++) SimLoop.Simulate(world, 40);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, SAVED_AT));
        Assert.Equal(world.Agents.Count, loaded.Agents.Count);
        Assert.Equal(world.Clock.Minute, loaded.Clock.Minute);
        SimLoop.Simulate(loaded, 40);
        Assert.True(loaded.Clock.Minute > world.Clock.Minute || loaded.Clock.Day > world.Clock.Day);
    }

    [Fact]
    public void BadSavesAreRefused()
    {
        Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld("not json"));
        Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld("{\"schemaVersion\":99,\"world\":{}}"));
        Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld("{\"schemaVersion\":2,\"world\":{\"agents\":[]}}"));
        Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld("{\"schemaVersion\":2,\"world\":{\"agents\":[{}],\"objects\":[],\"relationships\":[]}}"));
    }

    [Fact]
    public void TheAppSaveSlotKeepsTheText()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hearth-save-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Null(AppSave.ReadSave(dir));
            AppSave.WriteSave(dir, "{\"a\":1}");
            Assert.Equal(SaveCheck.Seal("{\"a\":1}"), AppSave.ReadSave(dir));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
