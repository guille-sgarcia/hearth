using System.Globalization;
using System.Runtime.CompilerServices;

namespace Hearth;

/// <summary>
/// Numbers are written and read the same way on every machine. Left to the system's language, 1.06 became "1,06" on a Spanish
/// one: the names of the figures that ship ready-cut then never matched, and a new player's own machine cut all nine again.
/// Set as the game's code is loaded, before any of it runs, for every thread.
/// </summary>
static class Neutral
{
#pragma warning disable CA2255 // (This is the game itself, not a library somebody else loads.)
    [ModuleInitializer]
    internal static void Set() => CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
#pragma warning restore CA2255
}
