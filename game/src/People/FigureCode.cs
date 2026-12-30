using System.Linq;
using System.Reflection;

namespace Hearth.People;

/// <summary>
/// Names the state of the code that cuts figures: a hash of its files, put on the game's assembly as it is built
/// (<c>Hearth.csproj</c>, NameFigureCode). The tests and tools that take these files in without it keep no figures.
/// </summary>
static class FigureCode
{
    public static readonly string Hash = typeof(FigureCode).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault((one) => one.Key == "FigureCode")?.Value ?? "unnamed";
}
