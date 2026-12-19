using System;
using System.IO;
using Hearth.Core.Tests.Building;

namespace Hearth.Core.Tests;

/// <summary>
/// C#-owned regression snapshots in <c>tests/fixtures</c>. A test compares what the sim makes now with the
/// snapshot; when a change to the sim is meant to change it, run the suite once with
/// <c>HEARTH_REGEN_GOLDEN=1</c> and the tests write their fixtures instead of failing:
/// <code>HEARTH_REGEN_GOLDEN=1 dotnet test tests --filter "FullyQualifiedName~GoldenTests|FullyQualifiedName~SaveTests"</code>
/// Then read the diff of <c>tests/fixtures</c> before committing it. The TypeScript sim stopped being the
/// reference for these when the lane got its nine residents (see game/README.md).
/// </summary>
public static class Snapshots
{
    public const string REGEN_VARIABLE = "HEARTH_REGEN_GOLDEN";

    /// <summary>True while the suite is asked to write its snapshots.</summary>
    public static bool Regenerating => Environment.GetEnvironmentVariable(REGEN_VARIABLE) == "1";

    public static string PathOf(string name) => Path.Combine(Gltf.RepoRoot(), "game", "tests", "fixtures", name);

    public static string Read(string name) => File.ReadAllText(PathOf(name));

    /// <summary>Writes the snapshot when regenerating; returns the text the test should compare against.</summary>
    public static string Expect(string name, string actual)
    {
        if (Regenerating) File.WriteAllText(PathOf(name), actual);
        return Read(name);
    }
}
