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
/// frames each stop settles and is measured for (for slow renderers); <c>--bench-stops=a,b</c> only those;
/// <c>--bench-tries=NAME:splits=2,ssao=0;...</c> the stops again with that changed in the picture's recipe.
/// </summary>
public partial class Bench : Node
{
    public sealed record Stop(string Name, Vector3 At, float Yaw, float Pitch, float Distance, float Hour, WeatherKind Weather, Cast People, string Note);

    /// <summary>Who the bench stands where: as the sim has them, three close together, or everyone out on the lane.</summary>
    public enum Cast { Sim, Three, All, Wardrobe, Kitchen, Faces }

    public static readonly Stop[] Stops =
    [
        new("street", new Vector3(8, 1.2f, -6), -1.15f, 0.34f, 34f, 12f, WeatherKind.Clear, Cast.All, "the lane end to end, noon"),
        new("ash", new Vector3(10, 1.4f, 8), -2.75f, 0.85f, 13f, 12f, WeatherKind.Clear, Cast.Sim, "Ash House cut away, noon"),
        new("people", new Vector3(22, 1.25f, -6), 0.35f, 0.16f, 2.9f, 12f, WeatherKind.Clear, Cast.Three, "three people close up, noon"),
        new("rain", new Vector3(22, 1.1f, -6), 0.35f, 0.32f, 8.5f, 15f, WeatherKind.Rain, Cast.All, "everyone out under umbrellas, rain"),
        new("night", new Vector3(8, 1.2f, -6), -1.15f, 0.34f, 34f, 21.5f, WeatherKind.Clear, Cast.All, "the lane end to end, half past nine at night"),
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

    bool _pictureFailed;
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
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct NativeTime { public long Sec, Ns; }
    [System.Runtime.InteropServices.DllImport("libc")]
    static extern int clock_gettime(int clock, out NativeTime stamp);
    [System.Runtime.InteropServices.DllImport("libc")]
    static extern int gettid();
    static long Stamp()
    {
        if (clock_gettime(3, out var stamp) != 0) throw new InvalidOperationException();
        return stamp.Sec * 1000000000 + stamp.Ns;
    }
    long mainStart, renderStart, mainElapsed, renderElapsed;
    int mainThread, renderThread;
    long _allocated;
    long _begin, _beginBytes;
    readonly bool _trace = OS.GetCmdlineUserArgs().Contains("--bench-trace");
    readonly List<(double Pause, float Pipelines, float Texture, float Buffer, long Draws, long Triangles, int Builds)> _frames = new();

    /// <summary>The stop being looked at, or null while the figures are cut.</summary>
    public Stop? Now => _at >= 0 && _at < _stops.Length ? _stops[_at] : null;

    public Bench(Hooks game, string output, string? shots, string? stops, (int Settle, int Sample) frames)
    {
        _game = game;
        _out = output;
        _shots = shots;
        var wanted = stops?.Split(',');
        _stops = wanted == null ? Stops : Stops.Concat(LooksStops).Concat(FaceStops).Concat(AskedFaces).Where(s => wanted.Contains(s.Name) || s.People == Cast.Faces && wanted.Contains("faces") && FaceStops.Contains(s)).ToArray();
        if (wanted?.Contains("morning") == true) _stops = [.. _stops, .. FirstMorning(game.Session.Snapshot)];
        (_settle, _sample) = frames;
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

    public override void _ExitTree()
    {
        PeopleView.Landed -= OnLanded;
        _memory.Dispose();
    }

    /// <summary>(macOS does not say what the most was: it is looked at twice a second.)</summary>
    readonly System.Threading.Timer _memory = new((_) => MemoryProbe.ResidentKb(out long _), null, 500, 500);

    void OnLanded(string id, double ms) => _builds.Add((id, ms));

    /// <summary>The people to draw this frame: the sim's snapshot, or the stop's cast placed from it.</summary>
    public SimSnapshot People(SimSnapshot sim)
    {
        // (While they are cut everyone is out, so a hidden or sleeping figure is not left unbuilt.)
        var cast = Now?.People ?? (_stops[0].Name == "morning" ? Cast.Sim : _stops[0].People is Cast.Wardrobe or Cast.Kitchen ? Cast.Wardrobe : _stops[0].People == Cast.Faces ? Cast.Faces : Cast.All);
        if (Now?.Name=="scale") cast=Cast.Three;
        if (cast == Cast.Sim) return sim;
        _cast.Agents.Clear();
        _cast.Objects.Clear();
        _cast.Objects.AddRange(sim.Objects);
        if (cast == Cast.Faces) return Sitting(sim);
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
            if (Now?.Name=="scale") { if (i>0) continue; (x,z,yaw)=(9.61,-4.12,1.2); partner=null; action=null; }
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
        if (Now is not { } stop || stop.Name == "morning" || stop.Name.StartsWith("home-")) return;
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
        if (!_done) Tick(wall);
        Pose();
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
        _frame++;
        if (_frame <= _settle || _effect >= 0) { if (_effect >= 0) Effect(wall); return; }
        var view = GetViewport().GetViewportRid();
        if (_frame == _settle + 1)
        {
            mainThread = gettid();
            mainStart = Stamp();
            renderElapsed = mainElapsed = 0;
            RenderingServer.CallOnRenderThread(Callable.From(() => { renderThread = gettid(); renderStart = Stamp(); }));
        }
        if (_frame == _settle + _sample + 1)
        {
            mainElapsed = Stamp() - mainStart;
            RenderingServer.CallOnRenderThread(Callable.From(() => { renderElapsed = Stamp() - renderStart; }));
        }
        if (_frame > _settle + 1 && _frame <= _settle + _sample + 1)
        {
            // (This frame's delta is the last one's cost.)
            _wall.Add(wall);
            _physics.Add(Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000);
            _setup.Add(RenderingServer.GetFrameSetupTimeCpu());
            _render.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(view));
            _gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
            if (_trace)
            {
                static float P(Performance.Monitor m) => (float)Performance.GetMonitor(m);
                long Count(RenderingServer.ViewportRenderInfo what) => RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Visible, what);
                _frames.Add(((GC.GetTotalPauseDuration() - _beginPause).TotalMilliseconds,
                    P(Performance.Monitor.PipelineCompilationsDraw) + P(Performance.Monitor.PipelineCompilationsSurface) +
                    P(Performance.Monitor.PipelineCompilationsMesh) + P(Performance.Monitor.PipelineCompilationsSpecialization),
                    P(Performance.Monitor.RenderTextureMemUsed), P(Performance.Monitor.RenderBufferMemUsed),
                    Count(RenderingServer.ViewportRenderInfo.DrawCallsInFrame), Count(RenderingServer.ViewportRenderInfo.PrimitivesInFrame), _builds.Count));
            }
        }
        if (_frame <= _settle + _sample) return;
        // The counts and the still are at the picture's own scale (what is drawn follows the size on screen), after a few frames at it.
        if (_frame == _settle + _sample + 1) GetViewport().Scaling3DScale = _scale;
        if (_frame <= _settle + _sample + 4) return;
        if (_moved > 0) { Move(); return; }
        Row(view);
        var name = _stops[_at].Name;
        if (_shots != null || name.EndsWith("-play", StringComparison.Ordinal))
        {
            using var image = GetViewport().GetTexture()?.GetImage();
            if (_shots != null)
            {
                var folder = Path.Combine(_shots, _try);
                Directory.CreateDirectory(folder);
                image?.SavePng(Path.Combine(folder, $"{name}.png"));
            }
            CheckWallShade(name, image);
            if (_shots != null && Moves > 0) { Move(); return; }
        }
        Next();
    }

    /// <summary>After each stop's still, so many more a frame apart with the camera turning slowly (<c>--bench-moves=N</c>): what shimmers shows only in motion. With the engine's <c>--fixed-fps 60</c> a frame is a sixtieth of a second however long the stills take to write.</summary>
    public int Moves { get; init; }
    int _moved;

    void Move()
    {
        if (_moved > 0) GetViewport().GetTexture()?.GetImage()?.SavePng(Path.Combine(_shots!, _try, $"{_stops[_at].Name}-{_moved:000}.png"));
        if (_moved++ == Moves) { _moved = 0; Next(); return; }
        // (Six degrees a second: a pixel or two a frame, where edges crawl most.)
        _game.Camera.Yaw += Mathf.DegToRad(0.1f);
        _game.Camera.Snap();
    }

    void Next()
    {
        if (EffectCosts && _stops[_at].Name == "people" && _effect < 0 && _costs.Count == 0) { _effect = 0; _effectFrame = 0; return; }
        _effect = -1;
        if (_at + 1 < _stops.Length) Go(_at + 1);
        else if (NextTry()) Go(0);
        else Finish();
    }

    // ---- The picture with this and that changed (--bench-tries) ---------------------------------

    /// <summary>"NAME:CHANGES;NAME:CHANGES": after the preset, the same stops again with each of these (<see cref="PictureRecipe.With"/>) in turn.</summary>
    public string Tries { get; init; } = "";
    int _tried;
    string _try = "";

    bool NextTry()
    {
        var all = Tries.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (_tried >= all.Length) return false;
        var (name, changes) = all[_tried++].Split(':', 2) is [var n, var c] ? (n, c) : (all[_tried - 1], all[_tried - 1]);
        _try = name;
        // "hide=NAME": what is of that kind, or under a node of that name, is not drawn, from here on.
        foreach (var hidden in changes.Split(',').Where((c) => c.StartsWith("hide=")))
            foreach (var node in GetTree().Root.FindChildren("*", "VisualInstance3D", true, false))
                if (node.IsClass(hidden[5..]) || node.GetPath().ToString().Contains($"/{hidden[5..]}/")) RenderLayers.Set((VisualInstance3D)node, 0);
        changes = string.Join(',', changes.Split(',').Where((c) => !c.StartsWith("hide=")));
        PictureSettings.Put(PictureRecipe.Of(PictureSettings.Applied ?? PictureQuality.High).With(changes), GetViewport(), _game.Air.Env, _game.Air.Sun);
        _scale = GetViewport().Scaling3DScale;
        return true;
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

    StreetRides? cars;
    HappeningProps? stalls;
    OldHappeningProps? old;
    void Go(int stop)
    {
        _at = stop;
        _frame = 0;
        _clock = 0;
        _allocated = 0;
        _frames.Clear();
        if (_trace) _frames.EnsureCapacity(_sample);
        foreach (var list in new[] { _wall, _script, _physics, _setup, _render, _gpu }) list.Clear();
        var s = _stops[stop];
        if(cars==null){cars=new StreetRides();AddChild(cars);stalls=new HappeningProps();AddChild(stalls);}
        bool market=s.Name.StartsWith("market")||s.Name.StartsWith("mswap");bool festival=market||s.Name is "bonfire" or "picnic" or "planting" or "lanterns";
        stalls!.Sync(festival?new HappeningSpot[]{new(market?"testmarket":"test"+s.Name,market?"market":s.Name,s.At.X,s.At.Z,3,false)}:Array.Empty<HappeningSpot>());
        cars.SetPolice("b",s.Name is "police" or "patrol",s.Name=="police");
        for(int k=0;k<12;k++)cars.Sync(new Rider[]{new("a",10,-5.2f,1.57f),new("b",16,-5.2f,1.57f),new("c",5,-8.3f,-1.57f)},.125f,LampClock.Darkness(s.Hour)>.4f);
        // Swap stops: one unmoved camera, the three cabs shown in turn and hidden in turn.
        // Market swap: the new stalls and the old boxes in turn, same place, one process.
        if(old==null){old=new OldHappeningProps();AddChild(old);}
        bool turn=s.Name.StartsWith("mswap");
        old.Sync(market?new HappeningSpot[]{new("old","market",35.4f,8.2f,3,false)}:Array.Empty<HappeningSpot>());
        old.Visible=turn&&int.Parse(s.Name[5..])%2==1;
        stalls.Visible=!old.Visible;
        if(turn&&stop>0&&_stops[stop-1].Name.StartsWith("mswap"))return;
        bool swap=s.Name.StartsWith("swap");
        cars.Visible=!swap||int.Parse(s.Name[4..])%2==0;
        if(swap&&stop>0&&_stops[stop-1].Name.StartsWith("swap"))return;
        _game.Look(s.At - new Vector3(0, LaneView.LifeHeight, 0));
        _game.Camera.Yaw = s.Yaw;
        _game.Camera.Pitch = s.Pitch;
        _game.Camera.TargetDistance = s.Distance;
        _game.Camera.Snap();
        if (stop == 0 && _try == "") _scale = GetViewport().Scaling3DScale;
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
            ["try"] = _try,
            ["note"] = _stops[_at].Note,
            ["frames"] = _wall.Count,
            ["main_tid"] = mainThread, ["render_tid"] = renderThread,
            ["main_thread_cpu_ms"] = R(mainElapsed / (1000000.0 * _sample), 4),
            ["render_thread_cpu_ms"] = R(renderElapsed / (1000000.0 * _sample), 4),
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
        if (_trace && _out != "")
        {
            using var trace = File.CreateText(_out + "." + _stops[_at].Name + ".csv");
            trace.WriteLine("frame,wall,script,setup,render,gc,compiles,texture,buffer,draws,triangles,builds");
            for (int i = 0; i < _frames.Count; i++)
            {
                var f = _frames[i];
                trace.WriteLine(FormattableString.Invariant($"{i},{_wall[i]:F3},{_script[i]:F3},{_setup[i]:F3},{_render[i]:F3},{f.Pause:F3},{f.Pipelines},{f.Texture},{f.Buffer},{f.Draws},{f.Triangles},{f.Builds}"));
            }
        }
        if (_out != "") File.WriteAllText(_out + ".part", _rows.ToJsonString());
        Print(string.Join("  ", row.Where((p) => p.Key != "note").Select((p) => $"{p.Key} {p.Value}")));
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
        _report["sim_ms_per_substep"] = SimCost();
        if (_costs.Count > 0) _report["effects_gpu_ms"] = _costs;
        _report["stops"] = _rows;
        var text = _report.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (_out != "") { File.WriteAllText(_out, text); File.Delete(_out + ".part"); }
        Print(Table());
        GetTree().Quit(_pictureFailed ? 1 : 0);
        // (Software Vulkan sometimes hangs on the way out: the numbers are written, so it is ended, and says that it was.)
        WayOut.EndIn(45);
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
        if (Tries != "")
        {
            // (Many columns do not fit: with tries, a line each and what the card took.)
            foreach (var stop in _stops) t.Append(stop.Name.PadLeft(9));
            foreach (var one in _rows.GroupBy((row) => row!["try"]!.ToString()))
            {
                t.AppendLine();
                t.Append((one.Key == "" ? "the preset" : one.Key).PadRight(22));
                foreach (var row in one) t.Append(double.Parse(row!["gpu_ms"]!.ToJsonString(), CultureInfo.InvariantCulture).ToString("0.0", CultureInfo.InvariantCulture).PadLeft(9));
            }
            return t.ToString();
        }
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
