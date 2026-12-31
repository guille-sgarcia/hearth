using Godot;

namespace Hearth;

/// <summary>
/// Room in the lists of the renderer that stands in when there is no screen (<c>--headless</c>: tests, baking figures). The real renderers lock
/// theirs; this one does not (<c>RID_Owner</c> without <c>THREAD_SAFE</c> in Godot's servers/rendering/dummy), and figures are made on several
/// threads. Two added at once were counted as one, the count fell under nothing as the last ones were freed, and the process ended with a
/// segmentation fault: a few closings in a hundred. So the lists are made long before any thread starts, for they grow without a lock too, and
/// a few entries are never given back. Nothing of this happens in a game with a window.
/// </summary>
public static class NoScreen
{
    const int Room = 6000, Spare = 64;
    static bool _made;

    public static void MakeRoom()
    {
        if (_made || DisplayServer.GetName() != "headless") return;
        People.Surfaces.Pictures.HeldLonger = true;
        _made = true;
        var rids = new Rid[Room];
        for (int kind = 0; kind < 3; kind++)
        {
            for (int i = 0; i < Room; i++)
                rids[i] = kind == 0 ? RenderingServer.MeshCreate() : kind == 1 ? RenderingServer.MaterialCreate() : RenderingServer.Texture2DPlaceholderCreate();
            for (int i = Spare; i < Room; i++) RenderingServer.FreeRid(rids[i]);
        }
    }
}
