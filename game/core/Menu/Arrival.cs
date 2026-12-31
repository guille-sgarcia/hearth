using System.Threading.Tasks;

namespace Hearth.Core.Menu;

/// <summary>What is read beside the thread that draws, for a screen that is being put up meanwhile.</summary>
public static class Arrival
{
    /// <summary>
    /// The work's result, never before the caller has gone on: a plain await goes straight on when the work got done just before it, and what comes after
    /// then finds a screen that is not up yet. (The title had no Continue for as long as it stood, when the saves were read in that very moment.)
    /// </summary>
    public static async Task<T> Later<T>(Task<T> work)
    {
        await Task.Yield();
        return await work;
    }
}
