using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>Time stands still: a pale line along the edge of the window. (The clock says it in words.)</summary>
public sealed partial class HeldSign : Control
{
    public HeldSign()
    {
        Name = "Held";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        TextureFilter = TextureFilterEnum.Linear;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size).Grow(-3), new Color(1, 1, 1, 0.55f), false, 6);
    }
}
