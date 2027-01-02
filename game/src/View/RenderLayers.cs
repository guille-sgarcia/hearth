using Godot;

namespace Hearth.View;

/// <summary>
/// Taking a mesh off the render layers and putting it back, for the engine's sake. Godot 4.7's Forward+ renderer remembers which
/// meshes each lamp reaches; it looks at the mesh's layers both when it notes one down and when it strikes it off. A mesh
/// whose layers went to none in between was never struck off: the lamp kept hold of it after it was gone ("indexing did
/// not unpair geometries from light", said for every lamp as the game closed). So the mesh is hidden from the renderer while its
/// layers change, which has it struck off under the old ones and noted down again under the new.
/// The same goes the other way about: the mesh kept hold of the lamp, and once the lamp was gone the next change of that
/// mesh's layers crashed the game (RendererSceneCull::instance_set_layer_mask, after one world was put in another's place).
/// </summary>
public static class RenderLayers
{
    public static void Set(VisualInstance3D node, uint layers)
    {
        if (node.Layers == layers) return;
        // (For any change, not only between some and none: no lamp here has a cull mask of its own yet, but one could.)
        if (!node.IsInsideTree() || !node.IsVisibleInTree())
        {
            node.Layers = layers;
            return;
        }
        var mesh = node.GetInstance();
        RenderingServer.InstanceSetVisible(mesh, false);
        node.Layers = layers;
        RenderingServer.InstanceSetVisible(mesh, true);
    }
}
