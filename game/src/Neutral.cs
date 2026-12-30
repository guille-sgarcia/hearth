using System.Globalization;
using System.Runtime.CompilerServices;

namespace Hearth;

/// <summary>
/// Numbers are written and read the same way on every machine, whatever its language makes of 1.06: names of files, seeds and saves are made from
/// them. Set as the game's code is loaded, before any of it runs, for this thread and every other. What is meant for the player's eye in their own
/// way asks for <see cref="Own"/>.
/// </summary>
static class Neutral
{
    /// <summary>The way the player's own system writes.</summary>
    public static CultureInfo Own { get; private set; } = CultureInfo.InvariantCulture;

#pragma warning disable CA2255 // (This is the game itself, not a library somebody else loads.)
    [ModuleInitializer]
    internal static void Set()
    {
        Own = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
    }
#pragma warning restore CA2255
}
