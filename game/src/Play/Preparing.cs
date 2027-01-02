using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Hearth.Menu;

namespace Hearth.Play;

/// <summary>
/// The first start after an update, seen by the player: a card's driver makes its own form of every shader, which takes from seconds to minutes
/// once and is then kept by the system. It is done here, before the street is built, by the engine's threads beside the picture, so that the bar moves and
/// says how far it is: each of the meshes <see cref="ShaderGather"/> left in <c>res://warm</c> is loaded, and one that is loaded on a thread is there
/// only when all that draws it is made (Godot, <c>mesh_create_from_surfaces</c>). Later starts find it all kept and skip it.
/// <para>That is a Mac's way (<see cref="Ahead"/>). On Windows and Linux it was the longer one: 80 s and more until play ran smoothly on a GTX 1050 Ti, where 59 had done.
/// There the street is built at once behind the same page, the shaders are made for its own surfaces beside that, and the page goes when the picture runs smoothly.</para>
/// </summary>
public sealed partial class Preparing : Node
{
    const string FOLDER = "res://warm", MARK = "user://prepared.txt";
    readonly LoadingPage _page = null!;
    double _base, _span;
    /// <summary>How much of the bar is the shaders; the rest is the street and its first pictures.</summary>
    const double Shaders = 0.7;
    /// <summary>What the street is drawn with is still in the making: whatever is drawn now is waited for behind all of that.</summary>
    public static bool Making { get; private set; }
    static Preparing? _now;
    /// <summary>The street is being put together, between two pictures.</summary>
    bool _building;
    /// <summary><see cref="Step"/> moves the bar.</summary>
    bool _steps;
    SubViewport? _aside;
    /// <summary>Held until the street stands: the engine lets go of what it made when nothing uses the shader any more.</summary>
    readonly List<Resource> _kept = new();
    int _done, _all = 1;

    /// <summary>All shaders first, then the street.</summary>
    static readonly bool Ahead = OS.GetName() == "macOS";

    /// <summary>For what the shaders were last made: this build on this card and system.</summary>
    static string Here => $"{(FileAccess.FileExists("res://build.txt") ? FileAccess.GetFileAsString("res://build.txt").Trim() : "local")} {RenderingServer.GetVideoAdapterName()} {RenderingServer.GetVideoAdapterApiVersion()} {OS.GetVersion()}";

    /// <summary>
    /// Whether there is anything to make first: there is a screen, and this build has not been here before. (Not on a processor playing the card:
    /// there each picture costs more than the shaders do, and those that are seen are fewer than all.)
    /// </summary>
    public static bool Needed { get; } = Screen && RenderingServer.GetVideoAdapterType() != RenderingDevice.DeviceType.Cpu && (!Ahead || DirAccess.DirExistsAbsolute(FOLDER))
        && !(FileAccess.FileExists(MARK) && FileAccess.GetFileAsString(MARK) == Here);

    /// <summary>Somebody can see the page.</summary>
    public static bool Screen => DisplayServer.GetName() != "headless";

    public Preparing() { }

    /// <summary>The page goes up, and says at a first start that this one is long. (A build that follows another has to make them again.)</summary>
    public Preparing(Node under)
    {
        _now = this;
        Making = Needed;
        ProcessMode = ProcessModeEnum.Always;
        _page = LoadingPage.Up(under, "Opening the game", !Needed ? "" : FileAccess.FileExists(MARK) ? "This start can take a minute. The next ones are quick." : "The first start can take a minute. The next ones are quick.");
        _page.Far = () => 0.9 * Far();
        under.AddChild(this);
    }

    public override void _Process(double delta)
    {
        // (The street is put together between two pictures. One in the middle of that: it broke off, and the log says where.)
        if (_building && !Stopping) Broken();
        // (Nobody has played yet: there is no day to save.)
        if (WayOut.Told) StillOpening.Leave();
        StillOpening.Heard();
    }

    /// <summary>Never a page that promises a street which is not coming.</summary>
    void Broken()
    {
        Built();
        Through();
        _page.Say("Something went wrong, and Hearth has to close. Please start it again.");
        GD.PushError("Preparing: the street was not finished");
        GetTree().CreateTimer(8).Timeout += () => WayOut.Quit(GetTree(), 1);
    }

    double Far()
    {
        // (Half of it is what is built, half the shaders the engine says it has finished.)
        if (_wanted > 0) return _base + _span * (Math.Min(1.0, (double)_done / _all) + Math.Min(1.0, (double)(Finished - _before) / _wanted)) / 2;
        // (It runs a little ahead inside the piece being made, never past it.)
        return _base + _span * Math.Min(1, (_done + 0.6) / _all);
    }

    /// <summary>
    /// Make them all. What the picture will use must be in the scene and drawn once before (the environment, a lamp's shadow, a probe): the
    /// engine makes a shader ready for what it has seen so far, and would begin again. (A later start too: it read every shader of the street a second time
    /// in its first picture, which took seven seconds.)
    /// </summary>
    public async Task Make(Node3D scene)
    {
        if (Needed) _page.Say("Preparing the graphics");
        var began = Time.GetTicksMsec();
        var lamp = new OmniLight3D { ShadowEnabled = true, OmniRange = 3 };
        var probe = new ReflectionProbe { Size = Vector3.One * 4, UpdateMode = ReflectionProbe.UpdateModeEnum.Once };
        var eye = new Camera3D { Position = new Vector3(0, 1, 3), Current = true };
        var some = new MeshInstance3D { Mesh = new BoxMesh() };
        foreach (var node in new Node3D[] { lamp, probe, eye, some }) scene.AddChild(node);
        _page.Alone(false);
        for (var i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GD.Print($"Preparing: the first picture after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        // (From here to the street only the bar is drawn. What the engine has seen it remembers; drawn on, it would wait for a shader of its own in the
        // same line as all of these, and the bar with it.)
        _page.Alone(true);
        foreach (var node in new Node3D[] { lamp, probe, eye, some }) node.QueueFree();

        if (!Needed)
        {
            // (Also what is kept has to be read and handed to the card: beside the building, as at a first start.)
            if (!Ahead) LookAside();
            Build(0, 0.95, STEPS + LATER + 4);
            return;
        }
        if (!Ahead)
        {
            LookAside();
            (_wanted, _before) = (SHADERS, Finished);
            Build(0, 0.8, STEPS + LATER);
            return;
        }

        // (Counted before the bar moves: while it took them for one, it ran ahead to a fifth and stood there until the work had caught up.)
        var files = new Queue<string>(ResourceLoader.ListDirectory(FOLDER).Where((name) => name.EndsWith(".res")).Select((name) => $"{FOLDER}/{name}"));
        (_span, _all) = (Shaders, Math.Max(1, files.Count));
        var hands = Math.Clamp(System.Environment.ProcessorCount / 2, 2, 6);
        var (pictures, last, longest) = (0, Time.GetTicksMsec(), 0ul);
        while (files.Count > 0 || _asked.Count > 0)
        {
            // (The game may be closed meanwhile: nothing new is asked for, and the way out sees to what is on its way.)
            if (WayOut.Closing) return;
            while (_asked.Count < hands && files.TryDequeue(out var file))
            {
                if (ResourceLoader.LoadThreadedRequest(file) == Error.Ok) _asked.Add(file);
                else { GD.PushWarning($"Preparing: {file} cannot be asked for"); _done++; }
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var now = Time.GetTicksMsec();
            (pictures, last, longest) = (pictures + 1, now, Math.Max(longest, now - last));
            // (Two a picture, so that taking them does not hold up the bar.)
            foreach (var file in _asked.Where((one) => !Loading(one)).Take(2).ToArray()) Take(file);
        }
        GD.Print($"Preparing: {_done} of {_all} made after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s, the bar drawn {pictures} times and {longest} ms apart at the most");
        for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Build(Shaders, 0.2, STEPS);
    }

    void Build(double from, double span, int steps)
    {
        _page.Say("Building Cinder Lane");
        (_base, _span, _done, _all) = (from, span, 0, steps);
        _building = _steps = true;
        GetTree().NodeAdded += Beat;
    }

    void Built()
    {
        _building = false;
    }

    /// <summary>
    /// From here on the engine's own pictures come one after another. Until then the page is also drawn from inside them: the first one after the street was put together
    /// takes seconds, as every part of it does its first work there, and the bar stood still for all of that.
    /// </summary>
    void Through()
    {
        _steps = false;
        GetTree().NodeAdded -= Beat;
    }

    /// <summary>Between two steps: some of them take seconds, and nearly all of what is built comes into the tree piece by piece.</summary>
    void Beat(Node _) => _page.Between(250);

    /// <summary>In the middle of a long piece, whatever it is. Nothing at all when no page is up.</summary>
    public static void Between()
    {
        if (_now is { _steps: true } bar) bar._page.Between(250);
    }

    /// <summary>How often <see cref="Step"/> is called while the street is put together; and after that, in its first pictures: the seven houses, and two rounds of shaders.</summary>
    const int STEPS = 27, HOUSES = 7, LATER = HOUSES + 2;

    /// <summary>About how many shaders the engine makes for the surfaces of the street, by its own count, before it is first seen.</summary>
    const int SHADERS = 850;
    int _wanted;
    ulong _before;
    static ulong Finished => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsMesh) + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSurface);

    /// <summary>
    /// A small camera in an empty world of its own. As soon as any camera looks into any world the engine has its workers make what is new in all of them, seen or not,
    /// all of it at once and with nobody waiting; what is first drawn unmade holds up the picture instead. (In the street's own world the engine asked the same workers
    /// to sort out what the camera sees, and waited for them behind all the shaders: the bar stood still for ten seconds.)
    /// </summary>
    void LookAside()
    {
        _aside = new SubViewport { Size = new Vector2I(64, 64), OwnWorld3D = true, World3D = new World3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        _aside.AddChild(new Camera3D { Far = 10, Current = true });
        AddChild(_aside);
    }

    /// <summary>
    /// A part of the street stands. All of it is put together in one go, with no picture in between; so the bar is moved and drawn from here.
    /// Nothing at all when no bar is up.
    /// </summary>
    /// <param name="words">What the page says from here on.</param>
    public static void Step(string? words = null)
    {
        if (_now is not { _steps: true } bar) return;
        if (words != null) bar._page.Say(words);
        bar._done++;
        bar._page.Between(Needed ? 30ul : 100);
    }

    /// <summary>On the first start, the street and its pipelines are being built together.</summary>
    static bool BuildingTogether => Making && !Ahead;

    /// <summary>The first batch of pipelines is ready and the street is still off screen.</summary>
    internal static bool Joining => BuildingTogether && _now is { _joining: true };
    bool _joining;

    /// <summary>
    /// When a frame releases temporary shaders the engine waits for their pipelines.
    /// Let the work already in that queue run while we can still redraw the page and
    /// hear the window. The usual checks in Look still decide readiness.
    /// </summary>
    public static void CatchUp(View.LaneBatches? batches = null)
    {
        if (!BuildingTogether || _now is not { _steps: true } bar || Stopping) return;
        var began = Time.GetTicksMsec();
        var until = began + 8000;
        var draws = bar._page.ForcedDraws;
        var task = WorkerThreadPool.AddTask(Callable.From(() => { }), true, "Hearth waits for queued pipelines");
        if (task < 0) return;
        Pending.Add(task);
        while (!Stopping && Time.GetTicksMsec() < until)
        {
            CollectTasks();
            if (!Pending.Contains(task)) break;
            // A worker ahead of us may itself be waiting for the main thread.
            RenderingServer.ForceSync();
            batches?.PrepareNext();
            bar._page.Between(200);
            Thread.Sleep(5);
        }
        if (OS.IsStdOutVerbose()) GD.Print($"Preparing: queue wait {Time.GetTicksMsec() - began} ms, {bar._page.ForcedDraws - draws} forced draws, batches ready {batches?.Done}");
        if (Pending.Contains(task) && OS.IsStdOutVerbose()) GD.Print("Preparing: left the pipeline queue to finish beside the game");
    }

    static bool Stopping => WayOut.Told || WayOut.Closing;

    // Main thread only. A deadline ends the pause, not ownership of the task.
    // This outlives the page so a late completion can be taken in play or at shutdown.
    static readonly List<long> Pending = new();
    internal static bool CollectTasks()
    {
        for (var i = Pending.Count - 1; i >= 0; i--)
        {
            if (!WorkerThreadPool.IsTaskCompleted(Pending[i])) continue;
            WorkerThreadPool.WaitForTaskCompletion(Pending[i]);
            Pending.RemoveAt(i);
        }
        return Pending.Count == 0;
    }

    /// <summary>
    /// All of it stands. The first picture of it would wait for whatever is not made yet, so nothing of it is drawn before that is (<see cref="LookAside"/>):
    /// the bar goes on until the workers are through. Then, at a first start on Windows and Linux, until the picture runs smoothly.
    /// </summary>
    /// <param name="air">Lighting for the first visible street.</param>
    /// <param name="settled">Everybody is there, and nothing is left to put in place.</param>
    /// <param name="ready">What the player looks at first is there.</param>
    public async Task Look(Atmosphere air, Func<bool> settled, Readiness? ready)
    {
        Built();
        if (Ahead)
        {
            if (Needed) (_base, _span, _done, _all) = (Shaders + 0.2, 0.1, 0, HOUSES + 6);
            LookAside();
        }
        _page.Say("Opening the shutters");
        var began = Time.GetTicksMsec();
        var frames = Engine.GetProcessFrames();
        var draws = _page.ForcedDraws;
        // (Twice: what the first round finds the world to need is asked for in the second.)
        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await Workers();
            if (Stopping) return;
            // Give the HUD its first draw in the second round, while 3D is still off.
            if (round == 0 && BuildingTogether)
            {
                _joining = true;
                GetViewport().CanvasCullMask = uint.MaxValue;
            }
            _done++;
        }
        if (OS.IsStdOutVerbose()) GD.Print($"Preparing: before the street, {Engine.GetProcessFrames() - frames} process frames and {_page.ForcedDraws - draws} forced page draws");
        Making = false;
        _aside?.QueueFree();
        Through();
        GD.Print($"Preparing: the street's own made after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        _page.Alone(false);
        // Earlier frames drew only the page. Start the history with the street in view.
        air.Settle();
        for (var i = 0; i < 4; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            _done++;
        }
        GD.Print($"Preparing: the street is seen after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        if (Needed && !Ahead) await Smooth(settled);
        if (ready != null)
        {
            _page.Say("Getting the day ready");
            _page.Far = () => 0.9 + 0.1 * ready.Share;
        }
        await _page.Lift(ready, air);
    }

    /// <summary>
    /// The street is drawn behind the page, until it runs: two seconds with thirty pictures each and none that took over a fifth of a second. A card that never gets there
    /// is not waited for: six seconds without such a gap will do, and after twenty-five the page goes in any case.
    /// </summary>
    async Task Smooth(Func<bool> settled)
    {
        const ulong OVER = 2000;
        (_base, _span, _done, _all, _wanted) = (0.8, 0.2, 0, (int)OVER, 0);
        var shown = new Queue<ulong>();
        var (began, last) = (Time.GetTicksMsec(), Time.GetTicksMsec());
        var even = began;
        while (true)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var now = Time.GetTicksMsec();
            if (now - last > 200 || !settled()) { even = now; shown.Clear(); }
            last = now;
            shown.Enqueue(now);
            while (shown.Peek() + OVER < now) shown.Dequeue();
            _done = Math.Max(_done, (int)Math.Min(OVER, now - even));
            if (now - even >= OVER && shown.Count >= 60 || now - even >= 6000 || now - began >= 25000) break;
        }
        GD.Print($"Preparing: smooth after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s, {shown.Count / 2} pictures a second, {Finished} shaders made");
    }

    /// <summary>
    /// Until the engine's workers have done what they were given up to now. They take it in turn, so when each of them has come to one of these at
    /// the same time, nothing from before is in anybody's hands. (Ten seconds without that, and it goes on: it is only the bar that is better for it.)
    /// </summary>
    async Task Workers()
    {
        if (Stopping) return;
        var limit = ProjectSettings.GetSetting("threading/worker_pool/max_threads").AsInt32();
        var hands = limit < 0 ? OS.GetProcessorCount() : Math.Min(limit, OS.GetProcessorCount());
        var until = Time.GetTicksMsec() + 10000;
        int come = 0;
        for (var i = 0; i < hands; i++)
        {
            var task = WorkerThreadPool.AddTask(Callable.From(() =>
            {
                Interlocked.Increment(ref come);
                while (Volatile.Read(ref come) < hands && !Stopping && Time.GetTicksMsec() < until) Thread.Sleep(5);
            }), true, "Hearth waits for the shaders");
            if (task >= 0) Pending.Add(task);
        }
        while (!Stopping && Time.GetTicksMsec() < until && !CollectTasks())
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Asked of the engine's loader and not taken yet.</summary>
    readonly List<string> _asked = new();

    static bool Loading(string file) => ResourceLoader.LoadThreadedGetStatus(file) == ResourceLoader.ThreadLoadStatus.InProgress;

    /// <summary>
    /// Nothing of the bar's is being loaded. (The engine's own threads do the loading, never one of ours: C# makes its half of an engine object when it first
    /// meets it, and two threads doing that at once brought the engine down, about one start in forty.)
    /// </summary>
    public static bool Idle => CollectTasks() && (_now is not { } bar || !bar._asked.Exists(Loading));

    /// <summary>Take what has been loaded, on the main thread; all that is C#'s about it happens here.</summary>
    void Take(string file)
    {
        _asked.Remove(file);
        _done++;
        if (ResourceLoader.LoadThreadedGet(file) is not { } one) { GD.PushWarning($"Preparing: {file} did not load"); return; }
        _kept.Add(one);
        if (one is ArrayMesh mesh && mesh.SurfaceGetMaterial(0) is ShaderMaterial { Shader: { } shader }) View.OneShader.Keep(shader);
    }

    /// <summary>The house is there: go, and remember that this build has been here.</summary>
    public void Leave()
    {
        if (Needed) using (var mark = FileAccess.Open(MARK, FileAccess.ModeFlags.Write)) mark?.StoreString(Here);
        Drop();
        QueueFree();
    }

    /// <summary>Let go of what was held for the street: it stands, or the game closes (<see cref="WayOut.HandBack"/>).</summary>
    public static void Drop()
    {
        if (_now is not { } bar) return;
        // (What was asked for has to be taken, or the engine is left with it. One still on its way is waited for here.)
        foreach (var file in bar._asked.ToArray()) bar.Take(file);
        _now = null;
        Making = false;
        foreach (var one in bar._kept) one.Dispose();
        bar._kept.Clear();
    }
}
