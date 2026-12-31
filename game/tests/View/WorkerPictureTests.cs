using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Hearth.Core.Tests;

/// <summary>
/// A picture a worker has made a texture of goes through <c>Pictures.LetGo</c>: without a screen the engine still holds it, and one let go of by hand while the
/// main thread did the same had its handle freed twice.
/// </summary>
public class WorkerPictureTests
{
    static string People([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "People"));

    [Theory, InlineData("Freezer.cs"), InlineData("Surface/SurfaceMaps.cs")]
    public void APictureMadeIntoATextureIsNotLetGoOfByHand(string file)
    {
        var text = File.ReadAllText(Path.Combine(People(), file));
        var made = Regex.Matches(text, @"CreateFromImages?\((\w+)\)").Select((one) => one.Groups[1].Value).ToList();
        Assert.NotEmpty(made);
        Assert.All(made, (name) => Assert.DoesNotMatch($@"using var {name}\b[^;]*;\s*(return|var|kept)[^;]*CreateFromImage|\b{name}\) image\.Dispose", text));
        Assert.Contains("Pictures.LetGo(image)", text);
    }
}
