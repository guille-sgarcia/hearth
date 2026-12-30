using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// The first start with no picture settings kept: the lane is shown at Medium, the card is timed on it for a second once it
/// stands and its shaders are made, and the preset that suits it is put on and kept (<see cref="PictureChoice"/>). Whatever
/// the player picks meanwhile, or later, stands. A software renderer goes to Low untimed. It is done again when the card, the
/// window's size or the power is another than it was made on, and when the player asks (the settings' picture page). A window
/// nobody sees is not timed: it is waited for.
/// </summary>
public partial class FirstPicture : Node
{
    /// <summary>The longest it waits for the lane to stand and the shaders to be made, in seconds: then it times what there is.</summary>
    const double Patience = 40;

    readonly PictureSettings _settings;
    readonly Func<bool> _standing;
    readonly Action<PictureSettings> _apply;
    readonly Action<string>? _said;
    /// <summary>A test is going on.</summary>
    public static bool Running { get; private set; }
    readonly List<double> _costs = new();
    double _waited;
    int _calm, _times;
    double _pipelines = -1;
    Rid _viewport;

    /// <param name="standing">The lane is all there.</param>
    /// <param name="apply">Puts settings on the picture.</param>
    /// <param name="said">Hears what was chosen.</param>
    public FirstPicture(PictureSettings settings, Func<bool> standing, Action<PictureSettings> apply, Action<string>? said = null)
    {
        Name = "FirstPicture";
        ProcessMode = ProcessModeEnum.Always;
        (_settings, _standing, _apply, _said) = (settings, standing, apply, said);
    }

    public override void _ExitTree() => Running = false;

    bool Fair()
    {
        var window = GetWindow();
        return PictureChoice.Fair(window.Visible && window.Mode != Window.ModeEnum.Minimized && DisplayServer.WindowCanDraw(), window.Size.X, window.Size.Y);
    }

    public override void _Ready()
    {
        Running = true;
        if (RenderingServer.GetVideoAdapterType() == RenderingDevice.DeviceType.Cpu) { Choose(PictureChoice.Low, "it draws on the processor"); return; }
        _viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, true);
        // (The scale stays put meanwhile, or it is timed at a moving one.)
        (_settings.Quality, _settings.Scale, _settings.Auto) = (PictureQuality.Medium, null, false);
        _apply(_settings);
        _settings.Auto = true;
        _times = PictureSettings.Times;
    }

    public override void _Process(double delta)
    {
        // The player has chosen: that is that.
        if (PictureSettings.Times != _times) { _said?.Invoke(""); QueueFree(); return; }
        if (!Fair()) { _calm = 0; _costs.Clear(); return; }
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
        var here = PictureSettings.Here(GetViewport());
        _settings.Save(here);
        _apply(_settings);
        GD.Print($"Picture: {_settings.Quality} to start with: {why}");
        _said?.Invoke($"{_settings.Quality} suits this machine: {why}.{(here.Battery ? " On battery, that is: it is tried again once it is plugged in." : "")}");
        QueueFree();
    }
}
