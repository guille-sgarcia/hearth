using System;
using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// Keeps the game at its frame rate by the render scale (<see cref="ResolutionGovernor"/>) while the Picture panel's
/// Resolution is on Auto: the screen's refresh rate, up to 60 a second. It checks sustained misses against GPU cost and rolls back a scale cut
/// that fails to help. A machine that cannot time its card is left at
/// the preset's scale.
/// </summary>
public partial class FrameKeeper : Node
{
    /// <summary>Print each change (<c>--timings</c>).</summary>
    public static bool Say;

    public Func<bool>? Loading { get; init; }

    ResolutionGovernor? _governor;
    int _times;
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
        if (!PictureSettings.Following || _times != PictureSettings.Times) _governor = null;
        _times = PictureSettings.Times;
        if (!PictureSettings.Following) return;
        _governor ??= new ResolutionGovernor(Rate(), PictureSettings.PresetScale);
        var gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        if (!_governor.Frame(gpu, delta, Loading?.Invoke() == true)) return;
        PictureSettings.SetScale(GetViewport(), (float)_governor.Scale);
        if (Say) GD.Print($"Resolution: {_governor.Scale:P0}, a frame costs the card {gpu:0.0} ms");
    }
}
