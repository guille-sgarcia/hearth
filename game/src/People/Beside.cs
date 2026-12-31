using System.Collections.Generic;
using System.Threading.Tasks;

namespace Hearth;

/// <summary>
/// Work beside the main thread that touches the engine's objects (meshes, pictures, arrays). The way out waits for it: the engine takes
/// every such object back from C# as it closes, and one still in another thread's hands then ended the process with an access violation.
/// </summary>
public static class Beside
{
    static readonly List<Task> Working = new();

    public static T Run<T>(T work) where T : Task
    {
        lock (Working)
        {
            Working.RemoveAll((one) => one.IsCompleted);
            Working.Add(work);
        }
        return work;
    }

    /// <summary>None of it is still going.</summary>
    public static bool Resting { get { lock (Working) return Working.TrueForAll((one) => one.IsCompleted); } }
}
