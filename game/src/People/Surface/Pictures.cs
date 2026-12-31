using Godot;

namespace Hearth.People.Surfaces;

/// <summary>
/// Letting go of a picture on a worker, once a texture has been made of it. The real renderer has read it by then, so it goes at once. The one that stands in
/// when there is no screen only notes it down, and the main thread lets go of it later: with ours let go of at the same moment, two threads free one handle of
/// the engine's (Godot 4.7.2, csharp_script.cpp: <c>_instance_binding_free_callback</c> and <c>release_binding_gchandle_thread_safe</c> take different locks).
/// That printed "Handle is not initialized", or gave the freed handle's place to another object, which then ended with this one. So there it is left to the
/// collector, which does not touch what the engine still holds.
/// </summary>
public static class Pictures
{
    /// <summary>There is no screen (<c>NoScreen</c> says so, before any worker starts).</summary>
    public static volatile bool HeldLonger;

    public static void LetGo(Image picture)
    {
        if (!HeldLonger) picture.Dispose();
    }
}
