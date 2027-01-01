using System;
using Godot;

namespace Hearth.Play;

/// <summary>
/// From the start until the game is in front of the player. The street is put together in one go on the main thread, with the engine's own loop standing still: nobody would hear the
/// window's button, for a minute or two on a slow computer, and Windows says of such a window that it does not respond. So the window is listened to between two pieces
/// (<see cref="Hear"/>), and a game that is told to go meanwhile goes at once: nobody has played yet, so there is no day to save.
/// </summary>
public static class StillOpening
{
    static SceneTree? _tree;
    static Action? _go;
    static Func<bool>? _done;
    static ulong _heard, _stood;
    /// <summary>Milliseconds after which a day counts as played, whoever is still missing.</summary>
    const ulong LONG = 30000;
    static bool _hearing;

    /// <summary>
    /// The street is not all there yet. Once it stands the title is up, but its first pictures wait for shaders, and the menus' way out would need several of them. As long as no
    /// day was put in from there (<see cref="Entered"/>) there is nothing to save, and a game closed then goes the short way (<see cref="Leave"/>).
    /// (A day opened from the command line has no title before it: it is the player's as soon as the street stands, and the menus ask and save.)
    /// </summary>
    public static bool Now => _tree != null || _done != null;

    /// <summary>The main thread is still putting it together.</summary>
    public static bool Building => _tree != null;

    /// <param name="go">What ends the game at once. It need not come back.</param>
    public static void Begin(SceneTree tree, Action go)
    {
        (_tree, _go, _heard) = (tree, go, Time.GetTicksMsec());
        tree.NodeAdded += Between;
        // (A key or a click now is for nothing that is there already.)
        tree.Root.GuiDisableInput = true;
    }

    /// <summary>The street stands, and the player can do something: from here on the menus answer.</summary>
    /// <param name="done">Whether everybody is there as well.</param>
    public static void Stands(Func<bool> done)
    {
        if (_tree is not { } tree) return;
        (_tree, _done, _stood) = (null, done, Time.GetTicksMsec());
        tree.NodeAdded -= Between;
        tree.Root.GuiDisableInput = false;
    }

    /// <summary>Every picture: once everybody has come it is over for good. (People also come later, in the middle of a day, and that day is saved.)</summary>
    public static void Look()
    {
        if (_done != null && (_done() || Time.GetTicksMsec() - _stood > LONG)) _done = null;
    }

    /// <summary>A day was put in from the title: that one is the player's, and is saved.</summary>
    public static void Entered() => _done = null;

    /// <summary>The window's button was pressed, or the system wants the game gone.</summary>
    public static void Leave() => _go?.Invoke();

    /// <summary>Nearly all of what is built comes into the tree piece by piece.</summary>
    static void Between(Node node) => Hear(node);

    /// <summary>A large file, read on a worker while the window is listened to: the street's own takes seconds.</summary>
    public static T Load<T>(string path) where T : Resource
    {
        if (ResourceLoader.LoadThreadedRequest(path) != Error.Ok) return GD.Load<T>(path);
        while (ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            // (Its pictures and meshes are handed to the graphics card on this thread.)
            RenderingServer.ForceSync();
            Hear();
            Preparing.Between();
            System.Threading.Thread.Sleep(1);
        }
        return ResourceLoader.LoadThreadedGet(path) as T ?? GD.Load<T>(path);
    }

    /// <summary>The engine's own loop runs, and listens by itself.</summary>
    public static void Heard() => _heard = Time.GetTicksMsec();

    /// <summary>On the main thread, between two pieces of the street: has anybody asked the game to go?</summary>
    /// <param name="at">What was just put in, for the log.</param>
    public static void Hear(Node? at = null)
    {
        var now = Time.GetTicksMsec();
        if (_tree == null || _hearing || now - _heard < 200) return;
        if (now - _heard > 1000 && OS.IsStdOutVerbose()) GD.Print(FormattableString.Invariant($"Opening: nobody listened for {(now - _heard) / 1000.0:0.0} s, until {(at == null ? "asked" : at.Name + " in " + at.GetParent()?.Name)}"));
        _hearing = true;
        try
        {
            DisplayServer.ProcessEvents();
            if (WayOut.Told) Leave();
        }
        finally { (_hearing, _heard) = (false, Time.GetTicksMsec()); }
    }
}
