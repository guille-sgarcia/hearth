using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.View;
using Xunit;

namespace Hearth.Core.Tests.View;

/// <summary>The game ends its own process: with the code it was to end with, and not in the middle of the shaders' file.</summary>
public class WayOutTests
{
    [Fact]
    public void WhoeverEndsTheGameWithACodeTellsTheWayOut()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at!.FullName, "Hearth.csproj"))) at = at.Parent;
        var direct = Directory.EnumerateFiles(Path.Combine(at.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where((file) => Regex.IsMatch(File.ReadAllText(file), @"(?<!WayOut)\.Quit\(\s*[^)\s]"))
            .Select((file) => Path.GetFileName(file)).ToList();
        // (The studio is a scene of its own, without the game's way out: the engine ends it, with the code it was given.)
        Assert.Equal(["Studio.cs", "WayOut.cs"], direct.Order(StringComparer.Ordinal));
    }

    static MemoryStream Kept(uint magic, uint says, int holds)
    {
        var file = new MemoryStream(new byte[ShaderFile.HEADER + holds]);
        file.Write(BitConverter.GetBytes(magic));
        file.Write(BitConverter.GetBytes(says));
        return file;
    }

    [Theory]
    [InlineData(1000, 1000, true)]
    // (The engine keeps the room it asked for, and may need less.)
    [InlineData(900, 1000, true)]
    [InlineData(1000, 999, false)]
    [InlineData(1000, 0, false)]
    public void ACutFileIsNotWhole(uint says, int holds, bool whole) => Assert.Equal(whole, ShaderFile.Whole(Kept(ShaderFile.MAGIC, says, holds)));

    [Fact]
    public void AnEmptyFileIsNotWholeAndAStrangersIsLeftAlone()
    {
        Assert.False(ShaderFile.Whole(new MemoryStream()));
        Assert.True(ShaderFile.Whole(Kept(7, uint.MaxValue, 10)));
    }
}
