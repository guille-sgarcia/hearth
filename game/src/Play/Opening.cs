using System;
using Godot;

namespace Hearth.Play;

/// <summary>
/// From the start until the game is in front of the player. The street is put together in one go on the main thread, with the engine's own loop standing still: nobody would hear the
/// window's button, for a minute or two on a slow computer, and Windows says of such a window that it does not respond. So the window is listened to between two pieces
/// (<see cref="Hear"/>), and a game that is told to go meanwhile goes at once: nobody has played yet, so there is no day to save.
/// </summary>
public static class Opening
{
    static SceneTree? _tree;
    static Action? _go;
    static ulong _heard;
    static bool _hearing;

    /// <summary>The game is not in front of the player yet.</summary>
    public static bool Now => _tree != null;

    /// <param name="go">What ends the game. It need not come back.</param>
    public static void Begin(SceneTree tree, Action go)
    {
        (_tree, _go, _heard) = (tree, go, Time.GetTicksMsec());
        tree.NodeAdded += Between;
        // (A key or a click now is for nothing that is there already.)
        tree.Root.GuiDisableInput = true;
    }

    public static void End()
    {
        if (_tree is not { } tree) return;
        (_tree, _go) = (null, null);
        tree.NodeAdded -= Between;
        tree.Root.GuiDisableInput = false;
    }

    /// <summary>The window's button was pressed, or the system wants the game gone.</summary>
    public static void Leave() => _go?.Invoke();

    /// <summary>Nearly all of what is built comes into the tree piece by piece.</summary>
    static void Between(Node _) => Hear();

    /// <summary>On the main thread, between two pieces of the street: has anybody asked the game to go?</summary>
    public static void Hear()
    {
        var now = Time.GetTicksMsec();
        if (_tree == null || _hearing || now - _heard < 200) return;
        _hearing = true;
        try
        {
            DisplayServer.ProcessEvents();
            if (WayOut.Told) Leave();
        }
        finally { (_hearing, _heard) = (false, Time.GetTicksMsec()); }
    }
}
