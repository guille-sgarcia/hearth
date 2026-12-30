using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Hearth.Core.Sim;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// <c>--bench[=out.json]</c>: the same lane, hour and people every time, looked at from a few fixed stops,
/// with what each costs. It measures the running game rather than a test scene, so a change to the lane, the
/// figures or the picture shows up here. The sim is held while the picture is measured (the people are placed
/// by the bench, walking on fixed rings and talking in fixed pairs) and timed by itself at the end.
/// <para>Per stop: the frame's wall time (p50, p99), the scripts' share of it, the physics step, the
/// renderer's own CPU time, the GPU's where the driver reports it, draw calls, triangles and objects in the
/// main picture and in the shadow maps, video memory and what the scripts allocate. For the run: the time to
/// the first frame and to the last figure, each figure's build, the longest main-thread stall on the way in,
/// pipelines compiled, and the sim's milliseconds per substep.</para>
/// <c>--bench-shots=DIR</c> keeps a still of each stop; <c>--bench-frames=SETTLE,SAMPLE</c> sets how many
/// frames each stop settles and is measured for (for slow renderers); <c>--bench-stops=a,b</c> only those.
/// </summary>
public partial class Bench : Node
{
    public sealed record Stop(string Name, Vector3 At, float Yaw, float Pitch, float Distance, float Hour, WeatherKind Weather, Cast People, string Note);

    /// <summary>Who the bench stands where: as the sim has them, three close together, or everyone out on the lane.</summary>
    public enum Cast { Sim, Three, All, Wardrobe, Kitchen }

    public static readonly Stop[] Stops =
    [
        new("street", new Vector3(8, 1.2f, -6), -1.15f, 0.34f, 34f, 12f, WeatherKind.Clear, Cast.All, "the lane end to end, noon"),
        new("ash", new Vector3(10f, 1.89f, 8f), 3.38f, 1.02f, 16f, 12f, WeatherKind.Clear, Cast.Sim, "ash"),
        new("birch", new Vector3(-12.5f, 1.89f, 7.5f), 3.37f, 1.05f, 15f, 12f, WeatherKind.Clear, Cast.Sim, "birch"),
        new("cedar", new Vector3(-29f, 1.89f, 8f), 2.93f, 1.06f, 14f, 12f, WeatherKind.Clear, Cast.Sim, "cedar"),
        new("maple", new Vector3(10f, 1.89f, -18f), -0.25f, 1.07f, 18f, 12f, WeatherKind.Clear, Cast.Sim, "maple"),
        new("willow", new Vector3(-12.5f, 1.89f, -18f), 0.21f, 1.07f, 18f, 12f, WeatherKind.Clear, Cast.Sim, "willow"),
        new("moss", new Vector3(-29f, 1.89f, -17.5f), -0.24f, 1.07f, 17f, 12f, WeatherKind.Clear, Cast.Sim, "moss"),
        new("orchard", new Vector3(26f, 1.89f, -17.5f), 0.26f, 1.06f, 17f, 12f, WeatherKind.Clear, Cast.Sim, "orchard"),
        new("loft", new Vector3(10f, 4.81f, 8f), 3.38f, 1.06f, 16f, 12f, WeatherKind.Clear, Cast.Sim, "loft"),
        new("evening", new Vector3(10f, 1.89f, 8f), 3.38f, 1.02f, 16f, 20.5f, WeatherKind.Clear, Cast.Sim, "evening"),
        new("pave-ash-left", new Vector3(6.11f, 1.68f, 0.2200000000000002f), 3.2716f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-ash-left"),
        new("pave-ash-left-night", new Vector3(6.11f, 1.68f, 0.2200000000000002f), 3.2716f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-ash-left-night"),
        new("pave-ash-right", new Vector3(13.89f, 1.68f, 0.2200000000000002f), 3.0116f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-ash-right"),
        new("pave-ash-right-night", new Vector3(13.89f, 1.68f, 0.2200000000000002f), 3.0116f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-ash-right-night"),
        new("pave-birch-left", new Vector3(-16.14f, 1.68f, 0.2200000000000002f), 3.2716f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-birch-left"),
        new("pave-birch-left-night", new Vector3(-16.14f, 1.68f, 0.2200000000000002f), 3.2716f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-birch-left-night"),
        new("pave-birch-right", new Vector3(-8.86f, 1.68f, 0.2200000000000002f), 3.0116f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-birch-right"),
        new("pave-birch-right-night", new Vector3(-8.86f, 1.68f, 0.2200000000000002f), 3.0116f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-birch-right-night"),
        new("pave-cedar-left", new Vector3(-32.39f, 1.68f, 1.2200000000000002f), 3.2716f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-cedar-left"),
        new("pave-cedar-left-night", new Vector3(-32.39f, 1.68f, 1.2200000000000002f), 3.2716f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-cedar-left-night"),
        new("pave-cedar-right", new Vector3(-25.61f, 1.68f, 1.2200000000000002f), 3.0116f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-cedar-right"),
        new("pave-cedar-right-night", new Vector3(-25.61f, 1.68f, 1.2200000000000002f), 3.0116f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-cedar-right-night"),
        new("pave-maple-left", new Vector3(6.11f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-maple-left"),
        new("pave-maple-left-night", new Vector3(6.11f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-maple-left-night"),
        new("pave-maple-right", new Vector3(13.89f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-maple-right"),
        new("pave-maple-right-night", new Vector3(13.89f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-maple-right-night"),
        new("pave-willow-left", new Vector3(-16.14f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-willow-left"),
        new("pave-willow-left-night", new Vector3(-16.14f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-willow-left-night"),
        new("pave-willow-right", new Vector3(-8.86f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-willow-right"),
        new("pave-willow-right-night", new Vector3(-8.86f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-willow-right-night"),
        new("pave-moss-left", new Vector3(-32.39f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-moss-left"),
        new("pave-moss-left-night", new Vector3(-32.39f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-moss-left-night"),
        new("pave-moss-right", new Vector3(-25.61f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-moss-right"),
        new("pave-moss-right-night", new Vector3(-25.61f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-moss-right-night"),
        new("pave-orchard-left", new Vector3(22.11f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-orchard-left"),
        new("pave-orchard-left-night", new Vector3(22.11f, 1.68f, -9.22f), -0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-orchard-left-night"),
        new("pave-orchard-right", new Vector3(29.89f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 12f, WeatherKind.Clear, Cast.Sim, "pave-orchard-right"),
        new("pave-orchard-right-night", new Vector3(29.89f, 1.68f, -9.22f), 0.13f, 0.1f, 1.45f, 20.5f, WeatherKind.Clear, Cast.Sim, "pave-orchard-right-night"),
    ];

    /// <summary>What the bench needs of the running game.</summary>
    public sealed class Hooks
    {
        public required PlaySession Session { get; init; }
        public required PeopleView People { get; init; }
        public required OrbitCamera Camera { get; init; }
        public required LaneView View { get; init; }
        public required Atmosphere Air { get; init; }
        /// <summary>Point the game at this spot (Main's look-at).</summary>
        public required Action<Vector3> Look { get; init; }
    }

    readonly Hooks _game;
    readonly string _out;
    readonly string? _shots;
    readonly Stop[] _stops;
    readonly int _settle, _sample;
    readonly SimSnapshot _cast = new();
    readonly JsonObject _report = new();
    readonly JsonArray _rows = new();
    readonly List<(string Id, double Ms)> _builds = new();

    int _at = -1, _frame;
    double _clock;
    ulong _firstFrameMs;
    double _worstIn;
    // The slow frames while the figures come in: how many over 8 ms, and what the worst were doing.
    int _slow8, _arriving, _beginBuilds;
    TimeSpan _beginPause;
    readonly List<string> _slow = new();
    long _lastFrameAt;
    bool _done;

    // This stop's samples.
    readonly List<double> _wall = new(), _script = new(), _physics = new(), _setup = new(), _render = new(), _gpu = new();
    long _allocated;
    long _begin, _beginBytes;

    /// <summary>The stop being looked at, or null while the figures are cut.</summary>
    public Stop? Now => _at >= 0 && _at < _stops.Length ? _stops[_at] : null;

    public Bench(Hooks game, string output, string? shots, string? stops, (int Settle, int Sample) frames)
    {
        _game = game;
        _out = output;
        _shots = shots;
        var wanted = stops?.Split(',');
        _stops = wanted == null ? Stops : Stops.Concat(LooksStops).Where(s => wanted.Contains(s.Name)).ToArray();
        (_settle, _sample) = frames;
        _pass = _stops.Length;
        var run = System.Environment.GetEnvironmentVariable("MATCHED");
        if (!string.IsNullOrEmpty(run))
        {
            _modes = run.Split(',');
            _stops = _modes.SelectMany((mode, i) => _stops.Select(stop => stop with { Name = $"{i}-{mode}-{stop.Name}" })).ToArray();
        }
        Name = "Bench";
        // First of all the scripts each frame; the closer is last (see Closer).
        ProcessPriority = int.MinValue;
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>The last script of a frame: closes the bracket the bench opens.</summary>
    sealed partial class Closer : Node
    {
        public required Bench Of;
        public override void _Process(double delta) => Of.Close();
    }

    public override void _Ready()
    {
        AddChild(new Closer { Of = this, Name = "Closer", ProcessPriority = int.MaxValue, ProcessMode = ProcessModeEnum.Always });
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        _game.Session.Sim.Pace = 0;
        PeopleView.Landed += OnLanded;
    }

    public override void _ExitTree() => PeopleView.Landed -= OnLanded;

    void OnLanded(string id, double ms) => _builds.Add((id, ms));

    /// <summary>The people to draw this frame: the sim's snapshot, or the stop's cast placed from it.</summary>
    public SimSnapshot People(SimSnapshot sim)
    {
        // (While they are cut everyone is out, so a hidden or sleeping figure is not left unbuilt.)
        var cast = Now?.People ?? (_stops[0].People is Cast.Wardrobe or Cast.Kitchen ? Cast.Wardrobe : Cast.All);
        if (cast == Cast.Sim) return sim;
        _cast.Agents.Clear();
        _cast.Objects.Clear();
        _cast.Objects.AddRange(sim.Objects);
        if (cast is Cast.Wardrobe or Cast.Kitchen) return DressRehearsal(sim, cast);
        var rain = Now?.Weather == WeatherKind.Rain;
        for (var i = 0; i < sim.Agents.Count; i++)
        {
            var agent = sim.Agents[i];
            var (x, z, yaw) = (22.0, -6.0, 0.35);
            string? partner = null, action = null;
            if (cast == Cast.Three && i >= 3)
            {
                // The rest go about well behind the three.
                (x, z) = (4 - i * 3, -6);
            }
            else if (i < 3)
            {
                (x, z, yaw) = i switch { 0 => (21.45, -6.0, 0.75), 1 => (22.5, -6.1, -0.05), _ => (22.05, -6.75, 0.35) };
                if (i < 2) { partner = sim.Agents[1 - i].Id; action = "talk"; }
            }
            else
            {
                // Walkers on rings about the group, a quarter of a turn a second at most.
                var ring = 2.0 + i % 3 * 0.9;
                var turn = _clock * 1.3 / ring + i * 1.047;
                (x, z) = (22 + Math.Cos(turn) * ring, -6 + Math.Sin(turn) * ring * 0.8);
                yaw = Math.Atan2(-Math.Sin(turn), Math.Cos(turn) * 0.8);
                action = "go";
            }
            _cast.Agents.Add(agent with
            {
                X = x, Z = z, Yaw = yaw, Story = 0, Action = action, Clip = null, ObjectId = null, PartnerId = partner, HandsObjectId = null, HandsClip = null,
                Verb = null, Stage = null, StageTime = 0, Posture = action == "go" ? "go" : null, Attention = action == "talk" ? "talk" : null, Speaking = action == "talk",
                TalkTopic = null, TalkLine = "", ReactKind = null, Held = rain ? "umbrella" : null,
            });
        }
        return _cast;
    }

    /// <summary>The stop's hour and sky, over the sim's.</summary>
    public void Direct(LaneState state)
    {
        if (Now is not { } stop) return;
        state.Hour = stop.Hour;
        state.Weather = stop.Weather;
    }

    public override void _Process(double delta)
    {
        var now = Stopwatch.GetTimestamp();
        var wall = _lastFrameAt == 0 ? 0 : Stopwatch.GetElapsedTime(_lastFrameAt, now).TotalMilliseconds;
        _lastFrameAt = now;
        _clock += delta;
        if (_firstFrameMs == 0 && LaneBatches.Frames() > 0)
        {
            _firstFrameMs = Godot.Time.GetTicksMsec();
            Print($"first frame at {_firstFrameMs} ms");
        }
        if (_edit != null) EditFrame(wall); else if (!_done) Tick(wall);
        _beginPause = GC.GetTotalPauseDuration();
        _beginBuilds = _builds.Count;
        _beginBytes = GC.GetAllocatedBytesForCurrentThread();
        _begin = Stopwatch.GetTimestamp();
    }

    /// <summary>Every script has run: what they took and allocated.</summary>
    void Close()
    {
        var ms = Stopwatch.GetElapsedTime(_begin).TotalMilliseconds;
        if (_at < 0)
        {
            if (LaneBatches.Frames() <= 2) return;
            _worstIn = Math.Max(_worstIn, ms);
            _slow8 += ms > 8 ? 1 : 0;
            _arriving++;
            if (ms > 30) _slow.Add($"{Godot.Time.GetTicksMsec()}: {ms:0} ms ({(GC.GetTotalPauseDuration() - _beginPause).TotalMilliseconds:0} collecting, {_builds.Count - _beginBuilds} in)");
            return;
        }
        if (_frame <= _settle || _done) return;
        _script.Add(ms);
        _allocated += GC.GetAllocatedBytesForCurrentThread() - _beginBytes;
    }

    [System.Runtime.InteropServices.DllImport("libc")]
    static extern int clock_gettime(int id, out TimeValue t);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct TimeValue { public long Sec, Nano; }
    static long CpuTick()
    {
        clock_gettime(3, out var t);
        return t.Sec * 1000000000L + t.Nano;
    }
    long _lastMain, _lastRender;
    int _mainId, _renderId;
    long _deltaRender;
    double _deltaMain;
    readonly List<double> _mainSamples = new(), _renderSamples = new();

    void RecordRender()
    {
        _renderId = System.Environment.CurrentManagedThreadId;
        var tick = CpuTick();
        System.Threading.Interlocked.Exchange(ref _deltaRender, tick - _lastRender);
        _lastRender = tick;
    }
    void ReadThreads()
    {
        _mainId = System.Environment.CurrentManagedThreadId;
        var tick = CpuTick();
        _deltaMain = (tick - _lastMain) / 1000000d;
        _lastMain = tick;
        RenderingServer.CallOnRenderThread(Callable.From(RecordRender));
    }
    void Tick(double wall)
    {
        if (_at < 0)
        {
            if (_game.People.BuildQueue > 0 || _game.People.Built < _game.People.Agents || PeopleView.Pending > 0 || !_game.View.Batches.Done || _game.View.Materials.Flora is { Done: false } || LaneBatches.Frames() < 2) return;
            _report["all_figures_ms"] = Godot.Time.GetTicksMsec();
            Print($"figures in at {Godot.Time.GetTicksMsec()} ms");
            Go(0);
            return;
        }
        ReadThreads();
        _frame++;
        if (_frame <= _settle || _effect >= 0) { if (_effect >= 0) Effect(wall); return; }
        var view = GetViewport().GetViewportRid();
        if (_frame > _settle + 1 && _frame <= _settle + _sample + 1)
        {
            // (This frame's delta is the last one's cost.)
            _mainSamples.Add(_deltaMain);
            _renderSamples.Add(System.Threading.Interlocked.Read(ref _deltaRender) / 1000000d);
            _wall.Add(wall);
            _physics.Add(Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000);
            _setup.Add(RenderingServer.GetFrameSetupTimeCpu());
            _render.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(view));
            _gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
        }
        if (_frame <= _settle + _sample) return;
        // The counts and the still are at the picture's own scale (what is drawn follows the size on screen), after a few frames at it.
        if (_frame == _settle + _sample + 1) GetViewport().Scaling3DScale = _scale;
        if (_frame <= _settle + _sample + 4) return;
        Row(view);
        if (_shots != null && (_modes.Length == 0 || _at / _pass == 1 || _at / _pass == 0))
        {
            Directory.CreateDirectory(_shots);
            GetViewport().GetTexture()?.GetImage()?.SavePng(Path.Combine(_shots, $"{_stops[_at].Name}.png"));
        }
        Next();
    }

    void Next()
    {
        if (EffectCosts && _stops[_at].Name == "people" && _effect < 0 && _costs.Count == 0) { _effect = 0; _effectFrame = 0; return; }
        _effect = -1;
        if ((_at+1) % _pass == 0 && System.Environment.GetEnvironmentVariable("EDIT") == "1") { StartEdit(); return; }
        if (_at + 1 < _stops.Length) Go(_at + 1);
        else Finish();
    }

    // ---- What each effect costs (--bench-effects) ----------------------------------------------

    /// <summary>Set by <c>--bench-effects</c>: at the close stop, turn each effect off in turn and time the card.</summary>
    public bool EffectCosts;
    int _effect = -1, _effectFrame;
    readonly JsonObject _costs = new();
    double _whole;
    System.Action? _back;

    (string Name, System.Func<System.Action> Off)[] Effects()
    {
        var env = _game.Air.Env;
        var view = GetViewport();
        System.Func<System.Action> Flag(System.Func<bool> get, System.Action<bool> set) => () => { var was = get(); set(false); return () => set(was); };
        return
        [
            ("everything on", () => () => { }),
            ("bounced light (SDFGI)", Flag(() => env.SdfgiEnabled, (v) => env.SdfgiEnabled = v)),
            ("indirect light (SSIL)", Flag(() => env.SsilEnabled, (v) => env.SsilEnabled = v)),
            ("reflections (SSR)", Flag(() => env.SsrEnabled, (v) => env.SsrEnabled = v)),
            ("corner shade (SSAO)", Flag(() => env.SsaoEnabled, (v) => env.SsaoEnabled = v)),
            ("volumetric fog", Flag(() => env.VolumetricFogEnabled, (v) => env.VolumetricFogEnabled = v)),
            ("glow", Flag(() => env.GlowEnabled, (v) => env.GlowEnabled = v)),
            ("sun shadows", Flag(() => _game.Air.Sun.ShadowEnabled, (v) => _game.Air.Sun.ShadowEnabled = v)),
            ("4x MSAA", () => { var was = view.Msaa3D; view.Msaa3D = Viewport.Msaa.Disabled; return () => view.Msaa3D = was; }),
            ("a 70% render scale", () => { PictureSettings.SetScale(view, 0.7f); return () => PictureSettings.SetScale(view, _scale); }),
        ];
    }

    void Effect(double wall)
    {
        var all = Effects();
        var (settle, sample) = Software ? (3, 2) : (40, 60);
        if (_effectFrame == 0) { foreach (var list in new[] { _gpu, _wall }) list.Clear(); _back = all[_effect].Off(); }
        _effectFrame++;
        if (_effectFrame > settle) _gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()));
        if (_effectFrame < settle + sample) return;
        var ms = At(_gpu, 0.5);
        if (_effect == 0) _whole = ms;
        _costs[all[_effect].Name] = R(_effect == 0 ? ms : _whole - ms);
        Print(_effect == 0 ? $"effects: a frame costs the card {ms:0.00} ms with everything on" : $"effects: {all[_effect].Name} {_whole - ms:0.00} ms ({(_whole - ms) / Math.Max(0.001, _whole):P0})");
        _back!();
        _effectFrame = 0;
        if (++_effect >= all.Length) Next();
    }

    float _scale = 1;
    /// <summary>No GPU: frame times there say nothing about the game, so each stop is settled and timed at half scale (and counted at full).</summary>
    static bool Software => RenderingServer.GetVideoAdapterType() == RenderingDevice.DeviceType.Cpu;

    readonly string[] _modes = [];
    readonly int _pass;
    void Go(int stop)
    {
        _mainSamples.Clear(); _renderSamples.Clear();
        _at = stop;
        _frame = 0;
        _clock = 0;
        _allocated = 0;
        foreach (var list in new[] { _wall, _script, _physics, _setup, _render, _gpu }) list.Clear();
        var s = _stops[stop];
        if (_modes.Length > 0 && stop > 0 && stop % _pass == 0)
        {
            var mode = _modes[stop / _pass];
            if (_modes[stop / _pass - 1] != mode || System.Environment.GetEnvironmentVariable("EDIT") == "1")
            {
                System.Environment.SetEnvironmentVariable("EARLIER", mode);
                var world = PlaySession.OpenWorld(_game.Session.SaveDirectory, 7, true);
                world.Clock.Minute = 720;
                _game.Session.Sim.ReplaceWorld(world);
            }
        }
        _game.Look(s.At - new Vector3(0, LaneView.LifeHeight, 0));
        _game.Camera.Yaw = s.Yaw;
        _game.Camera.Pitch = s.Pitch;
        _game.Camera.TargetDistance = s.Distance;
        _game.Camera.Snap();
        if (stop == 0) _scale = GetViewport().Scaling3DScale;
        GetViewport().Scaling3DScale = Software ? 0.5f * _scale : _scale;
        _game.View.Settle();
        _game.Air.Settle();
    }

    static double At(List<double> samples, double share)
    {
        if (samples.Count == 0) return 0;
        var sorted = samples.OrderBy((v) => v).ToList();
        return sorted[Math.Clamp((int)Math.Ceiling(share * sorted.Count) - 1, 0, sorted.Count - 1)];
    }

    static double R(double v, int digits = 2) => Math.Round(v, digits);

    void Row(Rid view)
    {
        long Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo info) => RenderingServer.ViewportGetRenderInfo(view, type, info);
        double mb(Performance.Monitor m) => R(Performance.GetMonitor(m) / (1024 * 1024), 1);
        var visible = RenderingServer.ViewportRenderInfoType.Visible;
        var shadow = RenderingServer.ViewportRenderInfoType.Shadow;
        var row = new JsonObject
        {
            ["stop"] = _stops[_at].Name,
            ["note"] = _stops[_at].Note,
            ["threads"] = $"{_mainId}/{_renderId}",
            ["cpuMain"] = string.Join(",", _mainSamples.Select(n => R(n,3))),
            ["cpuRender"] = string.Join(",", _renderSamples.Select(n => R(n,3))),
            ["samples"] = string.Join(",", _wall.Select(n => R(n))),
            ["gpu"] = string.Join(",", _gpu.Select(n => R(n,3))),
            ["aside"] = _game.View.Batches.Aside(),
            ["frames"] = _wall.Count,
            ["frame_ms_p50"] = R(At(_wall, 0.5)),
            ["frame_ms_p99"] = R(At(_wall, 0.99)),
            ["fps_p50"] = R(1000 / Math.Max(0.001, At(_wall, 0.5)), 1),
            ["fps_p99"] = R(1000 / Math.Max(0.001, At(_wall, 0.99)), 1),
            ["script_ms_p50"] = R(At(_script, 0.5), 3),
            ["script_ms_p99"] = R(At(_script, 0.99), 3),
            ["physics_ms"] = R(At(_physics, 0.5), 3),
            ["render_setup_cpu_ms"] = R(At(_setup, 0.5), 3),
            ["render_cpu_ms"] = R(At(_render, 0.5), 3),
            ["gpu_ms"] = R(At(_gpu, 0.5), 3),
            ["draws"] = Info(visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame),
            ["triangles"] = Info(visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame),
            ["objects"] = Info(visible, RenderingServer.ViewportRenderInfo.ObjectsInFrame),
            ["shadow_draws"] = Info(shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame),
            ["shadow_triangles"] = Info(shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame),
            ["shadow_objects"] = Info(shadow, RenderingServer.ViewportRenderInfo.ObjectsInFrame),
            ["video_mb"] = mb(Performance.Monitor.RenderVideoMemUsed),
            ["texture_mb"] = mb(Performance.Monitor.RenderTextureMemUsed),
            ["buffer_mb"] = mb(Performance.Monitor.RenderBufferMemUsed),
            ["script_kb_per_frame"] = R(_allocated / 1024.0 / Math.Max(1, _script.Count), 1),
        };
        _rows.Add(row);
        if (_out != "") File.WriteAllText(_out + ".part", _rows.ToJsonString());
        Print(string.Join("  ", row.Where((p) => p.Key != "note").Select((p) => $"{p.Key} {p.Value}")));
    }

    Hearth.Build.BuildScript? _edit;
    PlayBuild? _editor;
    int _samples;
    void NextEdit()
    {
        _edit = null;
        if (_at + 1 < _stops.Length) Go(_at + 1); else Finish();
    }

    void EditFrame(double ms)
    {
        GD.Print($"EDIT frame {_samples} {ms:F2} ms");
        if (++_samples >= 250 || _editor == null || _edit == null) { NextEdit(); return; }
        if (_editor.Active && !_editor.Build.Active) return;
        var before = CpuTick();
        var elapsed = Stopwatch.StartNew();
        bool remains = _edit.Step();
        GD.Print($"STEP {_samples} wall={elapsed.Elapsed.TotalMilliseconds:F3} cpu={(CpuTick()-before)/1e6:F3}");
        if (!remains && _samples > 100) { NextEdit(); }
    }

    void StartEdit()
    {
        _samples = 0;
        GD.Print($"EDIT mode {System.Environment.GetEnvironmentVariable("EARLIER")}");
        if (true)
        {
            _editor = GetParent().GetNode<PlayBuild>("PlayBuild");
            _edit = new Hearth.Build.BuildScript(_editor.Build, GetViewport, "wait:15;cam:top;wait:8;tool:move;click:12.02,4.07;drawn;wait:5;finish:rust;drawn;wait:5;finish:linen;drawn;wait:5;done;wait:35".Replace("12.02,4.07", System.Environment.GetEnvironmentVariable("EARLIER") == "1" ? "13.55,4.55" : "12.02,4.07"));
            _editor.Open();
            GD.Print("EDIT opened");
            return;
        }
    }

    void Finish()
    {
        _done = true;
        if (_game.View.Batches.Aside() is { Length: > 0 } aside) Print($"batches aside at the last stop: {aside}");
        Print(Hearth.People.FigureMesh.Held);
        _report["version"] = 1;
        _report["adapter"] = RenderingServer.GetVideoAdapterName();
        _report["api"] = RenderingServer.GetVideoAdapterApiVersion();
        _report["cpu"] = OS.GetProcessorName();
        _report["cores"] = OS.GetProcessorCount();
        _report["build"] = OS.IsDebugBuild() ? "debug" : "release";
        var size = GetViewport().GetVisibleRect().Size;
        _report["window"] = $"{DisplayServer.WindowGetSize().X}x{DisplayServer.WindowGetSize().Y}";
        _report["scale"] = GetViewport().Scaling3DScale;
        _report["software"] = Software;
        _report["picture"] = PictureSettings.Applied?.ToString().ToLowerInvariant() ?? "";
        _report["first_frame_ms"] = _firstFrameMs;
        _report["worst_script_ms_arriving"] = R(_worstIn);
        _report["frames_arriving"] = _arriving;
        _report["frames_over_8ms_arriving"] = _slow8;
        if (_slow.Count > 0) Print("slow frames while arriving: " + string.Join("; ", _slow.TakeLast(40)));
        _report["gc_pause_ms"] = R(GC.GetTotalPauseDuration().TotalMilliseconds);
        _report["gc_full"] = GC.CollectionCount(2);
        var builds = new JsonObject();
        foreach (var (id, ms) in _builds) builds[id] = R(ms, 0);
        _report["figure_builds_ms"] = builds;
        _report["figure_build_mean_ms"] = R(_builds.Count == 0 ? 0 : _builds.Average((b) => b.Ms), 0);
        double P(Performance.Monitor m) => Performance.GetMonitor(m);
        _report["pipelines"] = P(Performance.Monitor.PipelineCompilationsMesh) + P(Performance.Monitor.PipelineCompilationsSurface) + P(Performance.Monitor.PipelineCompilationsDraw) + P(Performance.Monitor.PipelineCompilationsSpecialization);
        _report["pipelines_at_draw"] = P(Performance.Monitor.PipelineCompilationsDraw);
        _report["rss_mb"] = R(MemoryProbe.ResidentKb(out var peak) / 1024.0, 0);
        _report["rss_peak_mb"] = R(peak / 1024.0, 0);
        _report["scene"] = MemoryProbe.Counts(GetTree().Root);
        _report["sim_ms_per_substep"] = 0;
        if (_costs.Count > 0) _report["effects_gpu_ms"] = _costs;
        _report["stops"] = _rows;
        var text = _report.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (_out != "") { File.WriteAllText(_out, text); File.Delete(_out + ".part"); }
        Print(Table());
        GetTree().Quit();
        // (Software Vulkan sometimes hangs on the way out: the numbers are written, so end it.)
        var pid = OS.GetProcessId();
        _ = System.Threading.Tasks.Task.Delay(20000).ContinueWith(_ => OS.Kill(pid));
    }

    /// <summary>The same world's sim by itself on this thread: a minute of play at the default pace, after a warm-up.</summary>
    static double SimCost()
    {
        var world = Worlds.CreateFurnishedLane(7);
        for (var i = 0; i < 1200; i++) SimLoop.Simulate(world, SimThread.SUBSTEP);
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 6000; i++) SimLoop.Simulate(world, SimThread.SUBSTEP);
        return R(clock.Elapsed.TotalMilliseconds / 6000, 4);
    }

    /// <summary>The run as a table, for reading in a terminal.</summary>
    string Table()
    {
        var t = new StringBuilder();
        t.AppendLine($"{_report["adapter"]}, {_report["window"]}, picture {_report["picture"]}, {_report["build"]} build");
        t.AppendLine($"first frame {_report["first_frame_ms"]} ms, all figures {_report["all_figures_ms"]} ms, mean build {_report["figure_build_mean_ms"]} ms, sim {_report["sim_ms_per_substep"]} ms/substep, pipelines {_report["pipelines"]} ({_report["pipelines_at_draw"]} while drawing)");
        string[] keys = ["frame_ms_p50", "frame_ms_p99", "gpu_ms", "script_ms_p50", "physics_ms", "render_setup_cpu_ms", "render_cpu_ms", "draws", "triangles", "shadow_draws", "shadow_triangles", "video_mb", "script_kb_per_frame"];
        t.Append("".PadRight(22));
        foreach (var row in _rows) t.Append(row!["stop"]!.ToString().PadLeft(12));
        foreach (var key in keys)
        {
            t.AppendLine();
            t.Append(key.PadRight(22));
            foreach (var row in _rows) t.Append(double.Parse(row![key]!.ToJsonString(), CultureInfo.InvariantCulture).ToString("#,0.##", CultureInfo.InvariantCulture).PadLeft(12));
        }
        return t.ToString();
    }

    static void Print(string line) => GD.Print($"Bench: {line}");
}
