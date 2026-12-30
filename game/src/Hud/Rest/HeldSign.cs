using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>Time stands still: a line of butter stitches along the edge of the window. (The clock says it in words.)</summary>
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
        var at = new Rect2(Vector2.Zero, Size).Grow(-6);
        Kit.Draw(this, "cloth/focus", new Rect2(at.Position + new Vector2(0, 1.5f), at.Size), new Color(Kit.Ink, 0.55f));
        Kit.Draw(this, "cloth/focus", at, Kit.Butter);
    }
}
