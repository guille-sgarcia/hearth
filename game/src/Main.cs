using System.Globalization;
using Godot;
using Hearth.View;

namespace Hearth;

/// <summary>
/// Hearth's root: lights the lane, loads Cinder Lane and hands it to the world
/// view (<see cref="LaneView"/>), applies the picture settings, and runs the clock.
/// Command line: <c>--shot=PATH</c> renders a few frames, saves a PNG and quits;
/// <c>--hour=H</c> sets the time of day; <c>--weather=clear|cloudy|fog|rain|storm</c>
/// the sky; <c>--overcast=0..1</c> extra grey; <c>--picture=low|medium|high</c> the
/// picture preset (kept in <c>user://picture.json</c>); <c>--walls=cut|down|up</c>
/// play mode's walls; <c>--at=x,z</c> where the person stands; <c>--frames=N</c> how many
/// frames a shot settles for (90); <c>--yaw</c>, <c>--pitch</c>, <c>--distance</c> the camera.
/// </summary>
public partial class Main : Node3D
{
    /// <summary>Where Mira starts in the sim (<c>createWorld</c>): inside Ash House, in the front room.</summary>
    static readonly Vector3 PlayerStart = new(12.9f, 0.34f, 6.45f);

    Atmosphere _air = null!;
    OrbitCamera _camera = null!;
    LaneView _view = null!;
    readonly LaneState _state = new();
    string? _shot;
    int _frames;
    int _settle = 90;
    float? _yaw, _pitch, _distance;

    public override void _Ready()
    {
        var picture = PictureSettings.Load();
        var pictureChanged = false;
        var player = PlayerStart;
        _air = new Atmosphere { Name = "Atmosphere" };
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var (key, value) = arg.Contains('=') ? (arg[..arg.IndexOf('=')], arg[(arg.IndexOf('=') + 1)..]) : (arg, "");
            switch (key)
            {
                case "--shot": _shot = value; break;
                case "--frames" when int.TryParse(value, out var f): _settle = f; break;
                case "--hour" when float.TryParse(value, CultureInfo.InvariantCulture, out var h): _state.Hour = h; break;
                case "--overcast" when float.TryParse(value, CultureInfo.InvariantCulture, out var o): _air.Overcast = o; break;
                case "--weather" when WeatherLook.TryParse(value, out var w): _state.Weather = w; break;
                case "--picture" when PictureSettings.TryParse(value, out var q):
                    picture.Quality = q;
                    pictureChanged = true;
                    break;
                case "--yaw" when float.TryParse(value, CultureInfo.InvariantCulture, out var yaw): _yaw = yaw; break;
                case "--pitch" when float.TryParse(value, CultureInfo.InvariantCulture, out var pitch): _pitch = pitch; break;
                case "--distance" when float.TryParse(value, CultureInfo.InvariantCulture, out var d): _distance = d; break;
                case "--walls":
                    _state.Walls = value switch { "down" => WallMode.Down, "up" => WallMode.Up, _ => WallMode.Cut };
                    break;
                case "--at":
                    var parts = value.Split(',');
                    if (parts.Length == 2 && float.TryParse(parts[0], CultureInfo.InvariantCulture, out var x) && float.TryParse(parts[1], CultureInfo.InvariantCulture, out var z))
                        player = new Vector3(x, 0, z);
                    break;
            }
        }
        _air.Hour = _state.Hour;
        _air.Weather = _state.Weather;
        AddChild(_air);

        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        city.Name = "CinderLane";
        AddChild(city);

        // Until the sim drives it, the person stands where Mira starts, and the doors open for her.
        _state.Player = player;
        _state.Bodies.Add(player);

        _camera = new OrbitCamera { Name = "Camera" };
        _view = new LaneView(_state, city, _air, _camera) { ProcessPriority = -10 };
        AddChild(_view);
        AddChild(_camera);
        _camera.Focus = player + new Vector3(0, LaneView.LifeHeight, 0);
        _camera.Current = true;
        if (_yaw is { } y) _camera.Yaw = y;
        if (_pitch is { } p) _camera.Pitch = p;
        if (_distance is { } dist) _camera.TargetDistance = dist;

        picture.Apply(GetViewport(), _air.Env, _air.Sun);
        if (pictureChanged) picture.Save();
    }

    public override void _Process(double delta)
    {
        if (_shot is null) return;
        _frames++;
        // SDFGI, the probes and the sky's radiance converge over a few frames.
        if (_frames < _settle) return;
        if (_frames == _settle)
        {
            GetViewport().GetTexture().GetImage().SavePng(_shot);
            GetTree().Quit();
            // (Software Vulkan sometimes hangs on the way out after a still: the picture is saved, so end it.)
            var pid = OS.GetProcessId();
            _ = System.Threading.Tasks.Task.Delay(20000).ContinueWith(_ => OS.Kill(pid));
        }
    }
}
