using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.View;
using World = Hearth.Core.Sim.World;

namespace Hearth.Build;

/// <summary>
/// <c>scenes/BuildPreview.tscn</c>: Cinder Lane with the sim's <c>createWorld(7)</c>, build mode
/// opened on Ash House (Mira stands in it, so it is adopted). Command line (after <c>--</c>):
/// <list type="bullet">
/// <item><c>--shot=PATH</c> run the script, settle, save a PNG and quit; <c>--frames=N</c> settle frames (default 40).</item>
/// <item><c>--tool=ID</c> arm a hand (move, wall, room, sample, finish, clear, turn) or a shelf card (bed, door, roof-hip, ...).</item>
/// <item><c>--script=OPS</c> operations separated by <c>;</c>, one a frame: <c>tool:ID</c>, <c>cat:ID</c>,
/// <c>hover:X,Z</c>, <c>down:X,Z</c>, <c>up:X,Z</c>, <c>click:X,Z</c>, <c>drag:X,Z&gt;X,Z</c> (pressed, not released),
/// <c>key:R</c> (a Godot key name), <c>story:N</c>, <c>walls:cut|down|up</c>, <c>cam:top|orbit</c>,
/// <c>view:YAW,PITCH,DISTANCE</c>, <c>focus:X,Z</c>, <c>wait:N</c>, <c>shot:PATH</c> (a still now), <c>print</c>, <c>done</c>, <c>cancel</c>.
/// X and Z are household metres (Ash House is adopted at the city origin, so city metres).</item>
/// <item><c>--house=ID</c> stand the player in another lane house, so that one is adopted.</item>
/// <item><c>--furnish=early|late</c> put the newcomers' beds and sinks (<see cref="FurnishProps"/>) in before build mode
/// opens, or after the script has run (as play does for a loaded house), and print where they stand.</item>
/// <item><c>--hour=H</c>, <c>--picture=low|medium|high</c>.</item>
/// </list>
/// </summary>
public partial class BuildPreview : Node3D
{
    readonly Dictionary<string, string> _args = new();
    BuildScript _script = null!;
    BuildMode _build = null!;
    World _world = null!;
    string? _shot;
    int _settle = 40;
    int _frame;
    int _settled = -1;
    bool _entered;
    int _perfStage;
    int _perfTick;
    long _perfLastTicks;
    long _perfAllocStart;
    readonly List<double> _perfMs = new();

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var s = arg.TrimStart('-');
            var eq = s.IndexOf('=');
            if (eq < 0) _args[s] = "1"; else _args[s[..eq]] = s[(eq + 1)..];
        }
        _args.TryGetValue("shot", out _shot);
        if (_args.TryGetValue("frames", out var f)) _settle = int.Parse(f);
        var state = new LaneState { Hour = 11f };
        if (_args.TryGetValue("hour", out var h)) state.Hour = float.Parse(h, CultureInfo.InvariantCulture);
        var picture = PictureSettings.Load();
        if (_args.TryGetValue("picture", out var q) && PictureSettings.TryParse(q, out var quality)) picture.Quality = quality;

        var air = new Atmosphere { Name = "Atmosphere", Hour = state.Hour };
        AddChild(air);
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        city.Name = "CinderLane";
        AddChild(city);

        _world = Worlds.CreateWorld(7);
        var player = _world.Agents.First((agent) => agent.Role == "player");
        if (_args.TryGetValue("house", out var houseId) && Hearth.Core.Sim.Layout.StructureById(houseId) != null)
        {
            var use = Hearth.Core.Sim.Layout.PROP_TEMPLATES.First((prop) => prop.ChunkId == houseId);
            (player.X, player.Z) = (use.UseX, use.UseZ);
        }
        var feet = new Vector3((float)player.X, 0.34f, (float)player.Z);
        state.Player = feet;
        state.Bodies.Add(feet);

        var camera = new OrbitCamera { Name = "PlayCamera" };
        var view = new LaneView(state, city, air, camera) { ProcessPriority = -10 };
        AddChild(view);
        AddChild(camera);
        camera.Focus = feet + new Vector3(0, LaneView.LifeHeight, 0);
        camera.Current = true;
        picture.Apply(GetViewport(), air.Env, air.Sun);

        _build = new BuildMode();
        AddChild(_build);
        _build.Closed += (keep) => GD.Print($"[build] closed, keep: {keep}, changed: {_build.Exit(keep)}");
        _script = new BuildScript(_build, GetViewport, _args.GetValueOrDefault("script"));
        if (_args.TryGetValue("tool", out var tool)) _script.Add("tool:" + tool);
    }

    public override void _Process(double delta)
    {
        _frame++;
        if (!_entered)
        {
            // One frame for the lane to index itself and stand its walls.
            if (_frame < 2) return;
            var view = GetNode<LaneView>("LaneView");
            if (_args.GetValueOrDefault("furnish") == "early") Furnish();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            _build.Enter(_world, GetNode<Camera3D>("PlayCamera"), view);
            sw.Stop();
            _entered = true;
            GD.Print($"[build] entered in {sw.Elapsed.TotalMilliseconds:0.0} ms: {_world.Building.Walls.Count} walls, {_world.Building.Roofs.Count} roofs, {_world.Building.Stairs.Count} stairs, money {_build.Money}");
            return;
        }
        if (_args.ContainsKey("verify-gate"))
        {
            RunGateVerification();
            return;
        }
        if (_args.ContainsKey("check-thumbs"))
        {
            RunThumbAudit();
            return;
        }
        if (_args.ContainsKey("perf"))
        {
            StepPerf();
            return;
        }
        if (_args.ContainsKey("cost"))
            RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        if (_script.Step()) return;
        if (_args.GetValueOrDefault("furnish") == "late") Furnish();
        if (_shot == null) return;
        if (_build.Hud.Pictures.Busy) return;
        if (_settled < 0) _settled = _frame;
        if (_frame - _settled < _settle) return;
        if (_args.ContainsKey("cost"))
        {
            var rid = GetViewport().GetViewportRid();
            var gpuMs = RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
            var cpuMs = RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
            GD.Print($"[build-cost] shelf_glass_draws={_build.Hud.CountShelfGlassDraws()} total_draws={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} gpu_ms={gpuMs:0.00} cpu_ms={cpuMs:0.00}");
        }
        if (_args.ContainsKey("fit"))
            foreach (var fault in _build.Hud.Fit()) GD.Print($"OVERFLOW build: {fault}");
        Save(_shot);
        GetTree().Quit();
        var pid = OS.GetProcessId();
        _ = System.Threading.Tasks.Task.Delay(20000).ContinueWith(_ => OS.Kill(pid));
        _shot = null;
    }

    bool _thumbAuditRunning;
    async void RunThumbAudit()
    {
        if (_thumbAuditRunning) return;
        _thumbAuditRunning = true;
        var all = Cards.AllSearchable().ToList();
        int ok = 0, fail = 0;
        var failures = new List<string>();
        foreach (var c in all)
        {
            Texture2D? got = null;
            bool done = false;
            _build.Hud.Pictures.Request(c, (tex) => { got = tex; done = true; });
            while (!done) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (got == null) continue; // Non-3D card without mesh/chip
            var img = got.GetImage();
            var fault = img != null ? Thumbs.AuditImage(img, c.Id) : "null image";
            if (fault == null) ok++;
            else
            {
                fail++;
                failures.Add($"{c.Id}: {fault}");
                GD.Print($"[thumbs] FAIL {c.Id}: {fault}");
            }
        }
        GD.Print($"[thumbs] SUMMARY: {ok} passed, {fail} failed (of {all.Count} cards)");
        GetTree().Quit(fail == 0 ? 0 : 1);
    }

    void Furnish()
    {
        _args.Remove("furnish");
        var lane = GetNode<LaneView>("LaneView").Lane;
        FurnishProps.Place(lane, this, Hearth.Core.Sim.Furnish.PIECES.Select((piece) => piece.Id).ToHashSet());
        foreach (var piece in Hearth.Core.Sim.Furnish.PIECES)
            if (lane.Pieces.TryGetValue(piece.Id, out var node))
                GD.Print($"[build] {piece.Id} baked at {piece.X:0.00},{piece.Z:0.00}, drawn at {node.GlobalPosition}, {(node.Visible ? "shown" : "hidden")}");
    }

    void Save(string path)
    {
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"[build] saved {path}");
    }

    void StepPerf()
    {
        if (_perfStage == 0)
        {
            if (_build.Hud.Pictures.Busy || _frame < 25) return;
            BeginPerfStage(1);
            return;
        }
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_perfTick > 0)
            _perfMs.Add((now - _perfLastTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        _perfLastTicks = now;
        _perfTick++;

        switch (_perfStage)
        {
            case 1: // Build still (100 frames)
                if (_perfTick > 100)
                {
                    ReportPerf("build_still");
                    _build.Choose("loveseat");
                    var pt = _build.ScreenOf(new Vec2(7.8, 5.6));
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = pt, GlobalPosition = pt });
                    BeginPerfStage(15); // 10 settle frames so initial check lands before measuring stationary slip
                }
                break;
            case 15:
                if (_perfTick > 10) BeginPerfStage(2);
                break;
            case 2: // Stationary sofa slip (100 frames)
                if (_perfTick > 100)
                {
                    ReportPerf("stationary_sofa_slip");
                    BeginPerfStage(3);
                }
                break;
            case 3: // Moving sofa ghost across floor (95 frames)
                var t = _perfTick / 95.0;
                var mx = 5.5 + 4.5 * Math.Sin(t * Math.PI * 2);
                var mz = 4.5 + 1.8 * Math.Cos(t * Math.PI * 2);
                var mpt = _build.ScreenOf(new Vec2(mx, mz));
                Input.ParseInputEvent(new InputEventMouseMotion { Position = mpt, GlobalPosition = mpt });
                if (_perfTick > 95)
                {
                    ReportPerf("moving_sofa_ghost");
                    _build.ClearHand();
                    BeginPerfStage(4);
                }
                break;
            case 4: // Shelf paging across categories & pages (120 frames)
                if (_perfTick % 15 == 1)
                {
                    var cats = Cards.Categories;
                    _build.ShowCategory(cats[(_perfTick / 15) % cats.Length].Id);
                }
                if (_perfTick > 120)
                {
                    ReportPerf("shelf_paging");
                    foreach (var fault in _build.Hud.Fit()) GD.Print($"OVERFLOW perf_end: {fault}");
                    GetTree().Quit();
                }
                break;
        }
    }

    void BeginPerfStage(int stage)
    {
        _perfStage = stage;
        _perfTick = 0;
        _perfMs.Clear();
        _perfLastTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        _perfAllocStart = GC.GetAllocatedBytesForCurrentThread();
    }

    void ReportPerf(string name)
    {
        var allocKb = (GC.GetAllocatedBytesForCurrentThread() - _perfAllocStart) / 1024.0 / Math.Max(1, _perfMs.Count);
        _perfMs.Sort();
        double Pct(double p) => _perfMs.Count == 0 ? 0 : _perfMs[Math.Clamp((int)Math.Floor((_perfMs.Count - 1) * p), 0, _perfMs.Count - 1)];
        var over8 = _perfMs.Count((ms) => ms > 8.0);
        var over25 = _perfMs.Count((ms) => ms > 25.0);
        GD.Print($"[perf] {name}: frames={_perfMs.Count} median={Pct(0.5):0.00}ms p95={Pct(0.95):0.00}ms worst={Pct(1.0):0.00}ms >8ms={over8} >25ms={over25} alloc={allocKb:0.0}KB/frame");
    }

}
