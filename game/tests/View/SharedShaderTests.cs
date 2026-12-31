using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Hearth.Core.Tests;

/// <summary>
/// A figure's pieces are made side by side, and share their shaders. <c>_cloth ??= new Shader</c> gave two pieces that came at once a shader each: twice the
/// pipelines, and a figure's file that differed from one cut to the next (twice in five builds the export was refused for it).
/// </summary>
public class SharedShaderTests
{
    static string People([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "People"));

    [Fact]
    public void NoShaderOfTheFiguresIsMadeByWhoeverFindsNoneYet() =>
        Assert.Empty(Directory.GetFiles(People(), "*.cs", SearchOption.AllDirectories)
            .Where((file) => Regex.IsMatch(File.ReadAllText(file), @"\?\?=\s*(new Shader\b|(Surfaces\.)?CutOut\.Made\()"))
            .Select(Path.GetFileName));
}
