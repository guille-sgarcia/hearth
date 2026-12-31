using System;
using System.Diagnostics;

namespace Hearth.People;

/// <summary>
/// The rule that resources are loaded, and what is in them taken out, on the main thread only, checked while developing. Two
/// threads that take the same resource at once can bring the engine down: Godot 4.7 lets one of them see the C# side of it
/// half made. What we make ourselves (a figure's own meshes) may be made on any thread.
/// </summary>
public static class MainThread
{
    /// <summary>Throws off the main thread, in debug builds only; an exported game does not carry the call.</summary>
    [Conditional("DEBUG")]
    public static void Only(string what)
    {
        if (Godot.OS.GetThreadCallerId() != Godot.OS.GetMainThreadId())
            throw new InvalidOperationException($"{what}: resources are taken on the main thread only (see game/README.md, Rules)");
    }
}
