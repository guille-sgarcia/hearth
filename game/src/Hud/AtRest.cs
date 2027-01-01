using System;
using Godot;

namespace Hearth.Hud;

/// <summary>Parts of play put to rest while a menu or the building tools are open.</summary>
public static class AtRest
{
    /// <summary>Stops a node and hides it if it can be; what comes back puts it as it was.</summary>
    public static Action Put(Node node)
    {
        var (mode, visible, asleep) = (node.ProcessMode, node is not CanvasLayer { Visible: false }, node is GameHud { Asleep: true });
        if (node is GameHud hud) hud.Asleep = true;
        else node.ProcessMode = Node.ProcessModeEnum.Disabled;
        if (node is CanvasLayer canvas) canvas.Visible = false;
        return () =>
        {
            if (!GodotObject.IsInstanceValid(node)) return;
            if (node is GameHud back) back.Asleep = asleep;
            else node.ProcessMode = mode;
            if (node is CanvasLayer layer) layer.Visible = visible;
        };
    }
}
