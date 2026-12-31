using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Hearth.Core.Tests.View;

/// <summary>Lit mist crashes a card that cannot draw it, so whoever switches it on asks <c>Mist.Can</c>. (What the game then does: game/tools/mist.sh, on the exported builds.)</summary>
public class MistTests
{
    /// <summary>These only take it away, or give back what was there.</summary>
    static readonly HashSet<string> Restoring = ["src/Play/Bench.cs", "src/View/Look/LookCost.cs", "src/View/Look/LookPreview.cs"];

    [Fact]
    public void NobodySwitchesTheMistOnWithoutAskingWhetherTheCardCan()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at!.FullName, "Hearth.csproj"))) at = at.Parent;
        var set = Directory.EnumerateFiles(Path.Combine(at.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany((file) => Regex.Matches(File.ReadAllText(file), @"VolumetricFogEnabled\s*=(?!=)[^;,]*").Select((one) => (File: Path.GetRelativePath(at.FullName, file).Replace('\\', '/'), one.Value))).ToList();
        Assert.Contains(set, (one) => one.File == "src/View/PictureRecipe.cs");
        Assert.All(set.Where((one) => !Restoring.Contains(one.File)), (one) => Assert.Contains("Mist.Can", one.Value));
    }
}
