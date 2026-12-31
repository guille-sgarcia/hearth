using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Hearth.Core.Tests.View;

/// <summary>A drawn mesh whose layers are set directly can crash the game once a lamp near it is gone, so everyone goes through <c>RenderLayers.Set</c>, which says why.</summary>
public class RenderLayersTests
{
    [Fact]
    public void NobodySetsAMeshesLayersDirectly()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at!.FullName, "Hearth.csproj"))) at = at.Parent;
        var set = Directory.EnumerateFiles(Path.Combine(at.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where((file) => Regex.IsMatch(File.ReadAllText(file), @"\.Layers\s*[|&^]?=(?![=>])|SetLayerMaskValue\(|InstanceSetLayerMask\("))
            .Select((file) => Path.GetFileName(file)).ToList();
        Assert.Equal(["RenderLayers.cs"], set);
    }
}
