using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Hearth.Core.Tests.Hud;

/// <summary>Everything that opens in play is made of the light glass kit (game/src/Hud/Glass): no card is left in the old look, and none comes back.</summary>
public class OneLookTests
{
    static string Source([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src");

    /// <summary>The old look's own parts and its theme.</summary>
    static readonly Regex Old = new(@"HudTheme\.(Get|Build|Box|Green|Ink|Paper)\b|Prefs\.Theme\(\)|\bMake<|\b(HudParts\.)?(Text|Button|Composed|IconButton)\(""[A-Z]\w*(Label|Title|Pill|Button|Card|Item)""|HudIcons\.Tile\(");

    [Fact]
    public void NothingInPlayIsMadeOfTheOldParts()
    {
        // (The old parts themselves, still used by the creator, and the tool that saves their theme.)
        string[] own = ["HudParts.cs", "HudTheme.cs", "HudIcons.cs", "HudPreview.cs", "Prefs.cs"];
        var found = new List<string>();
        foreach (var folder in new[] { "Hud", "Menu", "Build", "Play" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Source(), folder), "*.cs", SearchOption.AllDirectories))
                if (!own.Contains(Path.GetFileName(file)))
                    found.AddRange(File.ReadLines(file).Select((line, i) => (line, i)).Where((l) => Old.IsMatch(l.line)).Select((l) => $"{Path.GetFileName(file)}:{l.i + 1} {l.line.Trim()}"));
        Assert.True(found.Count == 0, string.Join("\n", found));
    }

    /// <summary>A box or a control of the engine's own, not the kit's.</summary>
    static readonly Regex Plain = new(@"new (PanelContainer|StyleBoxFlat|Button|Label|CheckBox|OptionButton|LineEdit|RichTextLabel)\b");

    [Fact]
    public void NothingInPlayIsMadeByHandBesideTheKit()
    {
        // (The kit itself; the old parts; previews; and the chips and tiles inside the building shelf and the frame of a save's picture: plain on purpose, glass on glass is blurred twice. The loading screen stands before the kit is there.)
        string[] own = ["HudParts.cs", "HudTheme.cs", "HudIcons.cs", "HudPreview.cs", "BuildHud.cs", "BuildDiagram.cs", "MenuLayer.Saves.cs", "LoadingLook.cs"];
        var found = new List<string>();
        foreach (var folder in new[] { "Hud", "Menu", "Build", "Play" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Source(), folder), "*.cs", SearchOption.AllDirectories))
                if (!own.Contains(Path.GetFileName(file)) && Path.GetFileName(Path.GetDirectoryName(file)) != "Glass")
                    found.AddRange(File.ReadLines(file).Select((line, i) => (line, i)).Where((l) => Plain.IsMatch(l.line)).Select((l) => $"{Path.GetFileName(file)}:{l.i + 1} {l.line.Trim()}"));
        Assert.True(found.Count == 0, string.Join("\n", found));
    }
}
