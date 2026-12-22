using System;
using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// Keeps the game at its frame rate by the render scale (<see cref="ResolutionGovernor"/>) while the Picture panel's
/// Resolution is on Auto: the screen's refresh rate, up to 60 a second. It goes by the graphics card's own time for the
/// frame (fewer pixels help nothing else); a machine that cannot time its card is left at
/// the preset's scale.
/// </summary>
public partial class FrameKeeper : Node
{
    ResolutionGovernor? _governor;
    Rid _viewport;

    public FrameKeeper() => Name = "FrameKeeper";

    public override void _Ready()
    {
        _viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, true);
    }

    static double Rate()
    {
        var screen = DisplayServer.ScreenGetRefreshRate();
        return screen > 1 ? Math.Min(60, screen) : 60;
    }

    public override void _Process(double delta)
    {
        if (!PictureSettings.Following) { _governor = null; return; }
        _governor ??= new ResolutionGovernor(Rate(), PictureSettings.PresetScale);
        var gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        if (_governor.Frame(gpu, delta)) PictureSettings.SetScale(GetViewport(), (float)_governor.Scale);
    }
}
