using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;

namespace Hearth.Core.Tests;

/// <summary>No script of <c>game/tools</c> may start the game on the folder where somebody plays: it would write among that player's saves.</summary>
public class ToolsApartTests
{
    static string Tools([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "tools"));

    [Fact]
    public void EveryScriptThatStartsTheGameSetsAFolderApartFirst()
    {
        var starters = Directory.GetFiles(Tools(), "*.sh")
            // (A script given the program to start runs it as "$@". export.sh makes the program, sync-models.sh copies files, apart.sh is what the others go by.)
            .Where((path) => Path.GetFileName(path) is not ("export.sh" or "sync-models.sh" or "apart.sh"))
            .Select((path) => (Name: Path.GetFileName(path), Lines: File.ReadAllLines(path).Where((line) => !line.TrimStart().StartsWith('#')).ToList()))
            .Where((script) => script.Lines.Any((line) => line.Contains("\"$@\"")))
            .ToList();
        Assert.Contains(starters, (script) => script.Name == "memory.sh");
        Assert.All(starters, (script) =>
        {
            Assert.True(script.Lines.Any((line) => line.TrimStart().StartsWith(". ", StringComparison.Ordinal) && line.Contains("apart.sh")), $"{script.Name} does not read apart.sh");
            Assert.True(script.Lines.Any((line) => line.Contains("apart \"")), $"{script.Name} sets no folder apart");
            Assert.True(script.Lines.Any((line) => line.Split(';', ' ').Contains("alone")), $"{script.Name} does not ask before it starts");
        });
    }
}
