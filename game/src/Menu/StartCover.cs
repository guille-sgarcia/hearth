using Godot;
using Hearth.Hud.Glass;

namespace Hearth.Menu;

/// <summary>The glass kit gallery's static preview. The game uses LoadingPage for startup.</summary>
public sealed partial class StartCover : CanvasLayer
{
    Control cover = null!;

    public override void _Ready()
    {
        cover = LoadingLook.Ground(out var column);
        column.AddChild(LoadingLook.Name());
        column.AddChild(LoadingLook.Line("A life on Cinder Lane", 22, 600, Kit.Soft));
        AddChild(cover);
        GetWindow().SizeChanged += Lay;
        Lay();
    }

    public override void _ExitTree() => GetWindow().SizeChanged -= Lay;

    /// <summary>As large in the window as the HUD is.</summary>
    void Lay()
    {
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Kit.ScaleFor(window);
        Kit.Sharpen(scale);
        Scale = new Vector2(scale, scale);
        cover.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        cover.Size = window / scale;
    }
}
