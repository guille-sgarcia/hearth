using Godot;

namespace Hearth.View;

internal static class LaneLayers
{
    // Godot 4.7.2 checks the current layer mask when unpairing a light.
    // Unpair under the old mask before switching to a batch or back. Keep
    // Node3D.Visible untouched: the cutaway watches its visibility signals.
    public static void Set(VisualInstance3D mesh, uint layers)
    {
        if (mesh.Layers == layers) return;
        var visible = mesh.IsVisibleInTree();
        if (visible) RenderingServer.InstanceSetVisible(mesh.GetInstance(), false);
        mesh.Layers = layers;
        if (visible) RenderingServer.InstanceSetVisible(mesh.GetInstance(), true);
    }
}
