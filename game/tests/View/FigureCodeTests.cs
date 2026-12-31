using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Hearth.People;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.View;

/// <summary>
/// Cut figures are kept, and shipped, under a name made of the code that cut them (<c>FigureCode</c> in <c>Hearth.csproj</c>) and of
/// what else has a say (<c>FigureCache.Version</c>). Something left out of that name would show players last week's figures, so it is
/// found here and not left to memory: what the cut can come to is read out of the compiled code.
/// </summary>
public class FigureCodeTests(ITestOutputHelper output)
{
    static readonly string Game = Find();
    static string Find()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at != null; at = at.Parent) if (File.Exists(Path.Combine(at.FullName, "Hearth.csproj"))) return at.FullName;
        throw new DirectoryNotFoundException("game/Hearth.csproj");
    }

    /// <summary>Files the cut comes to that cannot change a figure, and why.</summary>
    static readonly Dictionary<string, string> Harmless = new()
    {
        ["src/View/OneShader.cs"] = "it hands back the shader of the code it is given; that code is written in files that are named",
    };

    static Reach Cut() => new Reach(typeof(FigureCodeTests).Assembly, typeof(Hearth.Core.Sim.World).Assembly)
        .From("Hearth.People.FigureCut", "Of").From("Hearth.People.ReliefMap", "Picture").From("Hearth.People.HumanAsset", "Load");

    /// <summary>The files named in the project's FigureCode.</summary>
    static HashSet<string> Named()
    {
        static Regex Glob(string of) => new("^" + Regex.Escape(of.Trim()).Replace(@"\*\*/", "(?:.*/)?").Replace(@"\*", "[^/]*") + "$");
        static List<Regex> Globs(XAttribute? of) => (of?.Value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Glob).ToList();
        var lines = XDocument.Load(Path.Combine(Game, "Hearth.csproj")).Descendants("FigureCode").Select((one) => (In: Globs(one.Attribute("Include")), Out: Globs(one.Attribute("Exclude")))).ToList();
        return new[] { "src", "core" }.SelectMany((part) => Directory.EnumerateFiles(Path.Combine(Game, part), "*", SearchOption.AllDirectories))
            .Select((file) => Path.GetRelativePath(Game, file).Replace('\\', '/')).Where((file) => lines.Any((line) => line.In.Any((one) => one.IsMatch(file)) && !line.Out.Any((one) => one.IsMatch(file)))).ToHashSet();
    }

    [Fact]
    public void EveryFileTheCutComesToHasASayInTheFiguresName()
    {
        var named = Named();
        var game = Game.Replace('\\', '/') + "/";
        var reached = Cut().Files.Where((file) => file.StartsWith(game)).Select((file) => file[game.Length..]).Where((file) => !file.Contains("/obj/")).OrderBy((file) => file).ToList();
        output.WriteLine($"{reached.Count} files reached, {named.Count} named");
        Assert.True(reached.Count > 40, "The way through the code was lost");
        var missing = reached.Where((file) => !named.Contains(file) && !Harmless.ContainsKey(file)).ToList();
        Assert.True(missing.Count == 0, $"These have a say in how a figure is cut. Add them to FigureCode in game/Hearth.csproj (or, if they cannot change one, to Harmless here, with the reason):\n{string.Join('\n', missing)}");
    }

    /// <summary>Askers that only print or write down what they see.</summary>
    static readonly HashSet<string> Printing = ["FacePaint", "HairBuilder", "HairLocks"];

    /// <summary>What a run is told from outside (a flag, a file in user://) changes a figure without changing the code: whoever asks must be in the key.</summary>
    [Theory]
    [InlineData("FigureCut", "Of", "src/People/FigureCache.cs", @"Lazy<string> Version = new\(\(\) =>(.*?)\);\s", "Style")]
    [InlineData("ReliefMap", "Picture", "src/People/Form/SkinRelief.cs", @"static string Kept => (.*?);\s", null)]
    public void EverySwitchTheCutAsksIsInTheKey(string type, string method, string file, string at, string? surely)
    {
        var key = Regex.Match(File.ReadAllText(Path.Combine(Game, file)), at, RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("FigureCode.Hash", key);
        Assert.Contains("FigureCode.Body", key);
        var asks = Callers(type, method, "Godot.OS.GetCmdlineUserArgs", "Godot.OS.GetCmdlineArgs", "Godot.OS.GetEnvironment", "System.Environment.GetEnvironmentVariable", "Godot.ProjectSettings.GetSetting");
        output.WriteLine($"asked by: {string.Join(", ", asks)}");
        if (surely != null) Assert.Contains(surely, asks);
        var missing = asks.Where((one) => !Printing.Contains(one) && !key.Contains(one + ".")).ToList();
        Assert.True(missing.Count == 0, $"These are set from outside and change what is cut. Put them in the key in {file} (as {{Style.Step}} is): {string.Join(", ", missing)}");
    }

    /// <summary>Who reads a file on the way, and how that file is in the figures' name.</summary>
    static readonly Dictionary<string, string> Reading = new()
    {
        ["HumanAsset"] = "models/human.bin: FigureCode.Body",
        ["Style"] = "user://people-style.txt: Style.Step in the key",
        ["Sculpt"] = "people/heads.bin: FigureCode in Hearth.csproj",
    };

    [Fact]
    public void EveryFileTheCutReadsIsInTheFiguresName()
    {
        var reads = Callers("FigureCut", "Of", "Godot.FileAccess.GetFileAsBytes", "Godot.FileAccess.GetFileAsString", "Godot.FileAccess.Open", "Godot.FileAccess.OpenCompressed", "System.IO.File.ReadAllBytes", "System.IO.File.ReadAllText", "System.IO.File.OpenRead", "Godot.GD.Load", "Godot.ResourceLoader.Load");
        output.WriteLine($"read by: {string.Join(", ", reads)}");
        Assert.Contains("HumanAsset", reads);
        var missing = reads.Where((one) => !Reading.ContainsKey(one)).ToList();
        Assert.True(missing.Count == 0, $"These read files a figure is cut from. Name the files in FigureCode in game/Hearth.csproj, then say so here: {string.Join(", ", missing)}");
    }

    static List<string> Callers(string type, string method, params string[] of) => new Reach(typeof(FigureCodeTests).Assembly, typeof(Hearth.Core.Sim.World).Assembly).From($"Hearth.People.{type}", method).From("Hearth.People.HumanAsset", "Load").Outside
        .Where((one) => of.Contains(one.Key)).SelectMany((one) => one.Value).Select((one) => one[(one.LastIndexOf('.') + 1)..]).Distinct().OrderBy((one) => one, StringComparer.Ordinal).ToList();

    /// <summary>A Spanish or German machine writes 1.06 with a comma.</summary>
    [Theory]
    [InlineData("es-ES")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void AFiguresNameIsTheSameInEveryLanguage(string language)
    {
        string Name() => FigureCache.VersionOf("code", "body", false, 2, true, true, 1.06f);
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            var plain = Name();
            Assert.EndsWith(" 1.06", plain);
            System.Globalization.CultureInfo.CurrentCulture = new(language);
            Assert.Equal(plain, Name());
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    /// <summary>The same three faces as Linux, Windows and a Mac reckoned them, one last digit apart; and a face that is another one.</summary>
    [Theory]
    [InlineData("0.22434539202993048", "0.22434539202993053", true)]
    [InlineData("0.35177621545535065", "0.3517762154553507", true)]
    [InlineData("0.33884249572895786", "0.3388424957289578", true)]
    [InlineData("0.4202785461805559", "0.4202785461805558", true)]
    [InlineData("0.5", "0.50000000000000011", true)]
    [InlineData("-1.2E-17", "0.0", true)]
    [InlineData("0.35177621", "0.35177622", false)]
    [InlineData("0.5", "0.55", false)]
    public void TheLastDigitOfAFractionIsNotInAFiguresName(string here, string there, bool same)
    {
        string Look(string number) => $"{{\"frame\":\"feminine\",\"earHeight\":{number},\"skin\":\"#1.25e3\",\"id\":\"v1.2.3\"}}";
        Assert.Equal(same, FigureCache.Alike(Look(here)) == FigureCache.Alike(Look(there)));
        Assert.Contains("\"skin\":\"#1.25e3\",\"id\":\"v1.2.3\"", FigureCache.Alike(Look(here)));
    }
}
