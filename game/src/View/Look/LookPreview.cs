using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Hearth.View;

/// <summary>
/// <c>scenes/LookPreview.tscn</c>: the lane with nobody on it, for judging its light, sky, ground and materials
/// without the full game's memory. After <c>--</c>:
/// <list type="bullet">
/// <item><c>--out=PATH</c>: stills go to <c>PATH-NAME.png</c>, then it quits. Without it, the window stays open.</item>
/// <item><c>--views="NAME@HOUR,SKY,X,Z,Y,YAW,PITCH,DISTANCE;..."</c>: what to look at and from where. SKY is
/// clear, cloudy, fog, rain, storm or snow. Left out, the four standard ones.</item>
/// <item><c>--frames=N</c>: frames each still settles for (40; under 12 it keeps some of the last still's light); <c>--picture=low|medium|high</c>; <c>--scale=0.5</c> draws at a share of the resolution (a quick look on a slow renderer); <c>--snow=0..1</c>;
/// <c>--year=0..1</c> the time of year; <c>--in=X,Z</c> someone stands there, so the cutaway opens the house round them;
/// <c>--people="X,Y,Z,HEADING@KEY:VALUE,KEY:VALUE;..."</c> people standing there, each the studio's first look with those changes;
/// <c>--batches=off</c>; <c>--without=shadow,sun,sdfgi,ssao</c> (or, kept for the stills after it too, <c>whole</c>: at full resolution, <c>msaa</c>, <c>fine</c>: a larger shadow map, <c>split</c>: it halved between near and far, <c>bias</c>: the engine's own bias), or for one view <c>rain-sun</c> as its SKY, to find which of them a fault comes from.</item>
/// <item><c>--cost=all|full,plain,land,...</c>, <c>--rounds=N</c>, <c>--timed=FRAMES</c>, <c>--lean</c> (bounced light and the screen effects off, so the surfaces stand out): what each piece costs to draw (<see cref="LookCost"/>), printed for each view.</item>
/// </list>
/// It prints each still's draw calls and objects, and the lane's materials.
/// </summary>
public partial class LookPreview : Node3D
{
    sealed record View(string Name, float Hour, WeatherKind Sky, Vector3 At, float Yaw, float Pitch, float Distance, string Without);

    const string Standard = "noon@12,clear,8,-6,1.2,-1.15,0.34,34;golden@17.25,clear,8,-6,1.2,-1.15,0.34,34;night@21.5,clear,8,-6,1.2,-1.15,0.34,34;rain@15,rain,22,-6,1.1,0.35,0.32,8.5";

    readonly List<View> _views = new();
    readonly LaneState _state = new() { Walls = WallMode.Up };
    Atmosphere _air = null!;
    LaneView _lane = null!;
    OrbitCamera _camera = null!;
    SeasonLook _season = null!;
    string? _out;
    int _settle = 40, _at = -1, _tried = -1, _frame;
    float _snow, _year = 0.1f;
    string _without = "";
    bool _gi, _ao, _lean;
    string? _cost;
    int _rounds = 3, _timed = 4;
    LookCost? _costs;

    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    public override void _Ready()
    {
        var picture = new PictureSettings { Auto = false };
        var views = Standard;
        var people = "";
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var (key, value) = arg.Contains('=') ? (arg[..arg.IndexOf('=')], arg[(arg.IndexOf('=') + 1)..]) : (arg, "");
            switch (key)
            {
                case "--out": _out = value; break;
                case "--views": views = value; break;
                case "--frames": _settle = int.Parse(value); break;
                case "--picture" when PictureSettings.TryParse(value, out var q): picture.Quality = q; break;
                case "--scale": picture.Scale = F(value); break;
                case "--snow": _snow = F(value); break;
                case "--year": _year = F(value); break;
                case "--cost": _cost = value; break;
                case "--rounds": _rounds = int.Parse(value); break;
                case "--timed": _timed = int.Parse(value); break;
                case "--lean": _lean = true; break;
                case "--without": _without = value; break;
                case "--people": people = value; break;
                case "--batches" when value == "off": LaneBatches.Off = true; break;
                case "--in" when value.Split(',') is [var x, var z]:
                    _state.Player = new Vector3(F(x), 0.34f, F(z));
                    _state.Walls = WallMode.Cut;
                    break;
            }
        }
        foreach (var one in views.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
        {
            if (one.Split('@') is not [var name, var rest] || rest.Split(',') is not [var hour, var sky, var x, var z, var y, var yaw, var pitch, var far]) continue;
            WeatherLook.TryParse(sky.Split('-')[0], out var kind);
            _views.Add(new View(name, F(hour), kind, new Vector3(F(x), F(y), F(z)), F(yaw), F(pitch), F(far), sky.Contains('-') ? sky[sky.IndexOf('-')..] : ""));
        }
        _state.Hour = _views[0].Hour;
        _state.Weather = _views[0].Sky;
        _air = new Atmosphere { Name = "Atmosphere", Hour = _state.Hour, Weather = _state.Weather };
        AddChild(_air);
        MaterialVariants.Watch(GetTree());
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        city.Name = "CinderLane";
        ClubShell.Place(city);
        AddChild(city);
        var shells = new Node3D { Name = "WorkplaceShells" };
        AddChild(shells);
        WorkplaceShells.Place(shells);
        _camera = new OrbitCamera { Name = "Camera" };
        _lane = new LaneView(_state, city, _air, _camera) { ProcessPriority = -10 };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        AddChild(_lane);
        GD.Print($"[look] lane ready in {clock.ElapsedMilliseconds} ms");
        _lane.Batches.Also(shells);
        AddChild(_camera);
        _camera.Current = true;
        _season = new SeasonLook(_lane.Materials);
        _lane.Batches.Also(FrontSteps.Mount(city, this));
        picture.Apply(GetViewport(), _air.Env, _air.Sun);
        if (_lean)
        {
            var e = _air.Env;
            (e.SdfgiEnabled, e.SsaoEnabled, e.SsilEnabled, e.SsrEnabled, e.VolumetricFogEnabled, e.GlowEnabled) = (false, false, false, false, false, false);
        }
        (_gi, _ao) = (_air.Env.SdfgiEnabled, _air.Env.SsaoEnabled);
        if (people.Length > 0) People.HumanAsset.Load();
        foreach (var one in people.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
        {
            if (one.Split('@') is not [var at, var set] || at.Split(',') is not [var x, var y, var z, var heading]) continue;
            var look = People.Studio.Row()[0].Clone();
            People.Studio.Apply(look, set);
            var who = People.Person.Build(look);
            who.Frozen = true;
            who.SetPose(People.PoseKind.Idle, 0);
            who.Position = new Vector3(F(x), F(y), F(z));
            who.RotationDegrees = new Vector3(0, F(heading), 0);
            AddChild(who);
        }
        Go(0);
    }

    void Go(int view)
    {
        _at = view;
        _frame = 0;
        var v = _views[view];
        (_state.Hour, _state.Weather) = (v.Hour, v.Sky);
        (_air.Hour, _air.Weather) = (v.Hour, v.Sky);
        (_camera.Yaw, _camera.Pitch, _camera.TargetDistance) = (v.Yaw, v.Pitch, v.Distance);
        _camera.SightMask = 0;
        _camera.Focus = v.At;
        _camera.Snap();
        _air.Settle();
        _lane.Settle();
        _air.SnowLying = _snow;
        GD.Print($"[look] {v.Name} from {Time.GetTicksMsec() / 1000} s");
    }

    /// <summary>Other shadow and edge settings than the preset's, to find which one a torn edge comes from.</summary>
    void Try(string words)
    {
        var sun = _air.Sun;
        if (words.Contains("bias")) (sun.ShadowBias, sun.ShadowNormalBias) = (0.1f, 2f);
        if (words.Contains("split")) sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
        if (words.Contains("fine")) RenderingServer.DirectionalShadowAtlasSetSize(4096, true);
        if (words.Contains("msaa")) GetViewport().Msaa3D = Viewport.Msaa.Msaa2X;
        if (words.Contains("whole")) GetViewport().Scaling3DScale = 1;
        GD.Print($"[look] {words}: {sun.DirectionalShadowMode} to {sun.DirectionalShadowMaxDistance} m, bias {sun.ShadowBias} and {sun.ShadowNormalBias}, scale {GetViewport().Scaling3DScale}");
    }

    public override void _Process(double delta)
    {
        _season.Apply(_year, _snow);
        var without = _without + _views[_at].Without;
        _air.Sun.ShadowEnabled = !without.Contains("shadow");
        if (without.Contains("sun")) _air.Sun.Visible = false;
        if (without != "" && _tried != _at) { _tried = _at; Try(without); }
        _air.Env.SdfgiEnabled = _gi && !without.Contains("sdfgi");
        _air.Env.SsaoEnabled = _ao && !without.Contains("ssao");
        if (_state.Player != null) _camera.Focus = _views[_at].At;
        if (_out == null) return;
        // Nothing need be drawn while the lane is being merged: on a slow renderer that is most of the wait.
        RenderingServer.RenderLoopEnabled = _lane.Batches.Done || LaneBatches.Frames() <= 2;
        if (!_lane.Batches.Done || _lane.Materials.Flora is { Done: false } || ++_frame < _settle) return;
        var v = _views[_at];
        if (_cost != null)
        {
            _costs ??= new LookCost(_cost, _rounds, _timed, _air.Env, _lane.Materials, GetViewport().GetViewportRid());
            if (!_costs.Tick(v.Name)) return;
            _costs = null;
        }
        GetViewport().GetTexture().GetImage()?.SavePng($"{_out}-{v.Name}.png");
        var rid = GetViewport().GetViewportRid();
        int Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo info) => RenderingServer.ViewportGetRenderInfo(rid, type, info);
        GD.Print($"[look] {v.Name} at {Time.GetTicksMsec() / 1000} s: {Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} draws, "
            + $"{Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} triangles; shadows "
            + $"{Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} draws, {Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} triangles");
        if (_at + 1 < _views.Count) { Go(_at + 1); return; }
        GetTree().Quit();
        _out = null;
    }
}
