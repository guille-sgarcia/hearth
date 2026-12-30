using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// The first start with no picture settings kept: the lane is shown at Medium, the card is timed on it for a second once it
/// stands and its shaders are made, and the preset that suits it is put on and kept (<see cref="PictureChoice"/>). Whatever
/// the player picks meanwhile, or later, stands. A software renderer goes to Low untimed.
/// </summary>
public partial class FirstPicture : Node
{
    /// <summary>The longest it waits for the lane to stand and the shaders to be made, in seconds: then it times what there is.</summary>
    const double Patience = 40;

    readonly PictureSettings _settings;
    readonly Func<bool> _standing;
    readonly Action<PictureSettings> _apply;
    readonly List<double> _costs = new();
    double _waited;
    int _calm, _times;
    double _pipelines = -1;
    Rid _viewport;

    /// <param name="standing">The lane is all there.</param>
    /// <param name="apply">Puts settings on the picture.</param>
    public FirstPicture(PictureSettings settings, Func<bool> standing, Action<PictureSettings> apply)
    {
        Name = "FirstPicture";
        (_settings, _standing, _apply) = (settings, standing, apply);
    }

    public override void _Ready()
    {
        if (RenderingServer.GetVideoAdapterType() == RenderingDevice.DeviceType.Cpu) { Choose(PictureChoice.Low, "it draws on the processor"); return; }
        _viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, true);
        // (The scale stays put meanwhile, or it is timed at a moving one.)
        _settings.Auto = false;
        _apply(_settings);
        _settings.Auto = true;
        _times = PictureSettings.Times;
    }

    public override void _Process(double delta)
    {
        // The player has chosen: that is that.
        if (PictureSettings.Times != _times) { QueueFree(); return; }
        _waited += delta;
        var made = Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSurface) + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw) + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSpecialization);
        if (_waited < Patience && (!_standing() || made != _pipelines)) { (_calm, _pipelines) = (0, made); _costs.Clear(); return; }
        if (++_calm <= PictureChoice.Skip) return;
        _costs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport));
        if (_costs.Count < PictureChoice.Frames) return;
        var name = RenderingServer.GetVideoAdapterName();
        var strong = RenderingServer.GetVideoAdapterType() == RenderingDevice.DeviceType.DiscreteGpu || name.Contains("Apple", StringComparison.OrdinalIgnoreCase);
        var screen = DisplayServer.ScreenGetRefreshRate();
        var middle = new List<double>(_costs);
        middle.Sort();
        Choose(PictureChoice.Of(_costs, screen > 1 ? Math.Min(60, screen) : 60, strong), $"Medium costs {name} {middle[middle.Count / 2]:0.0} ms a frame");
    }

    void Choose(int preset, string why)
    {
        _settings.Quality = (PictureQuality)preset;
        _settings.Save();
        _apply(_settings);
        GD.Print($"Picture: {_settings.Quality} to start with: {why}");
        QueueFree();
    }
}
