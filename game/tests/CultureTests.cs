using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests;

/// <summary>A game plays, saves and loads the same whatever language the machine speaks: where 1.5 is written 1,5, where a minus is another sign, where i is not I's small letter.</summary>
public sealed class CultureTests
{
    static readonly DateTime Now = new(2026, 5, 1, 9, 30, 15, DateTimeKind.Utc);

    static T In<T>(string language, Func<T> what)
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = language.Length == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
        try { return what(); }
        finally { CultureInfo.CurrentCulture = was; }
    }

    /// <summary>A lane that has lived through a day and a half.</summary>
    static World Lived()
    {
        var world = Worlds.CreateLane(7);
        world.Game = "thisgame";
        var step = 1 / Time.DEFAULT_TIMESCALE;
        var end = world.Clock.Day * 1440 + world.Clock.Minute + 36 * 60;
        while (world.Clock.Day * 1440 + world.Clock.Minute < end) SimLoop.Simulate(world, step);
        return world;
    }

    static string Text(World world) => SaveFormat.SaveWorld(world, Now.ToString("o"));

    [Fact]
    public void NothingInTheSimulationWritesOrReadsFractionsOrDatesTheMachinesWay()
    {
        // (Whole numbers are the same everywhere but for a minus sign. string.Format puts names in sentences, never numbers.)
        string[] whole = ["int", "uint", "long", "ulong", "short", "ushort", "byte", "sbyte"];
        var wrong = Culture.Places(typeof(World).Assembly.Location)
            .Where((p) => !whole.Any((w) => p.Calls.Contains($"AppendFormatted<{w}>") || p.Calls.StartsWith($"System.{Named(w)}.ToString", StringComparison.Ordinal)))
            .Where((p) => p.Calls is not "System.String.Format(string,Object)" and not "System.Text.StringBuilder.Insert(int,Char)").ToList();
        Assert.True(wrong.Count == 0, "Say CultureInfo.InvariantCulture (or JsNumber, or an ordinal comparison) in:\n" + string.Join("\n", wrong));
    }
    static string Named(string type) => type switch { "int" => "Int32", "uint" => "UInt32", "long" => "Int64", "ulong" => "UInt64", "short" => "Int16", "ushort" => "UInt16", "byte" => "Byte", _ => "SByte" };

    [Fact]
    public void ThePeopleTheClothesAreTriedOnAreTheSameInEveryLanguage()
    {
        // ("weight:0.95" was read as 95 where a comma parts the fraction.)
        static string All() => string.Join("\n", Hearth.MotionTool.Wardrobes.All().Select((one) => $"{one.Name} {one.Look.Weight.ToString("R", CultureInfo.InvariantCulture)} {one.Look.Height.ToString("R", CultureInfo.InvariantCulture)}"));
        var plain = In("", All);
        Assert.Contains("dress-heavy 0.95 ", plain);
        foreach (var language in new[] { "es-ES", "de-DE", "tr-TR" }) Assert.Equal(plain, In(language, All));
    }

    [Fact]
    public void AMadePersonHasTheSameFaceInEveryLanguage()
    {
        // (The creator's draws come from a fraction, written into the text the head is drawn from: "made-0.37" was "made-0,37" in Spanish, and that is another head.)
        static string Made() => string.Join("\n", Enumerable.Range(1, 12).Select((n) =>
        {
            var look = Hearth.Core.Creator.CreatorDraft.FreshLook(n % 2 == 0 ? "feminine" : "masculine", n / 13.0);
            var again = Hearth.Core.Creator.CreatorDraft.Shuffle(look, new System.Collections.Generic.HashSet<string> { "face", "hair", "brows" }, new Hearth.Core.Sim.Look.Wearing(), n / 17.0);
            return System.Text.Json.JsonSerializer.Serialize(look) + System.Text.Json.JsonSerializer.Serialize(again);
        }));
        var plain = In("", Made);
        foreach (var language in new[] { "es-ES", "de-DE" }) Assert.Equal(plain, In(language, Made));
    }

    [Theory]
    [InlineData("es-ES")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    [InlineData("tr-TR")]
    public void ADayIsLivedSavedAndLoadedTheSameInEveryLanguage(string language)
    {
        // (If the machine knows no languages at all this proves nothing.)
        if (language != "ar-SA") Assert.NotEqual("1.5", In(language, () => 1.5.ToString()));
        var plain = In("", () => Text(Lived()));
        var there = In(language, () => Text(Lived()));
        Assert.Equal(plain, there);
        // Written in one, opened in the other, and written again: not a byte moves.
        Assert.Equal(In("", () => Text(SaveFormat.LoadWorld(plain))), In(language, () => Text(SaveFormat.LoadWorld(plain))));
        Assert.Equal(In("", () => Text(SaveFormat.LoadWorld(there))), In("", () => Text(SaveFormat.LoadWorld(plain))));

        var root = Path.Combine(Path.GetTempPath(), "hearth-language-" + Guid.NewGuid().ToString("N"));
        try
        {
            // (All but the moment the disk says it was written.)
            string Files(string named, string inLanguage) => In(inLanguage, () =>
            {
                var slots = new SaveSlots(Path.Combine(root, named));
                slots.Write("one", plain, SaveSlots.Describe(SaveFormat.LoadWorld(plain), Now));
                return Directory.GetFiles(Path.Combine(root, named), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select((path) =>
                    System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)), "\"written\": [0-9]+", "")).Aggregate(string.Concat);
            });
            Assert.Equal(Files("plain", ""), Files("there", language));
            // (A played game from before the police station is given it as it is opened, once that is for everybody.)
            var opened = SaveFormat.LoadWorld(plain);
            if (Crime.NEW_GAMES == "everyone") PoliceDay.Register(opened);
            Assert.Equal(Text(opened), In("", () => Text(new SaveSlots(Path.Combine(root, "there")).Open("one")!)));
            Assert.Equal(In("", () => new SaveSlots(Path.Combine(root, "plain")).List().Single().Card with { Written = 0 }), In(language, () => new SaveSlots(Path.Combine(root, "there")).List().Single().Card with { Written = 0 }));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
