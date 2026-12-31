using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Hearth.Hud.Cloth;

namespace Hearth.Play;

/// <summary>
/// The first start after an update, seen by the player: a card's driver makes its own form of every shader, which takes from seconds to minutes
/// once and is then kept by the system. It is done here, before the street is built, by the engine's threads beside the picture, so that the bar moves and
/// says how far it is: each of the meshes <see cref="ShaderGather"/> left in <c>res://warm</c> is loaded, and one that is loaded on a thread is there
/// only when all that draws it is made (Godot, <c>mesh_create_from_surfaces</c>). Later starts find it all kept and skip it.
/// <para>That is a Mac's way (<see cref="Ahead"/>). On Windows and Linux it was the longer one: 80 s and more until play ran smoothly on a GTX 1050 Ti, where 59 had done.
/// There the street is built at once behind the same page, the shaders are made for its own surfaces beside that, and the page goes when the picture runs smoothly.</para>
/// </summary>
public sealed partial class Preparing : CanvasLayer
{
    const string FOLDER = "res://warm", MARK = "user://prepared.txt";
    ColorRect _bar = null!, _track = null!, _glint = null!;
    Words _words = null!;
    double _shown, _clock, _base, _span;
    /// <summary>How much of the bar is the shaders; the rest is the street and its first pictures.</summary>
    const double Shaders = 0.7;
    /// <summary>The page is up, and what the street is drawn with is still in the making: whatever is drawn now is waited for behind all of that.</summary>
    public static bool Making { get; private set; }
    static Preparing? _now;
    ulong _beaten, _drawn, _still;
    /// <summary>The street is being put together, between two pictures.</summary>
    bool _building;
    /// <summary><see cref="Step"/> moves the bar.</summary>
    bool _steps;
    /// <summary>The window was asked to close: whatever the game answers must be seen.</summary>
    public bool Hurry { get; private set; }
    SubViewport? _aside;
    string _stillAt = "", _where = "";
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
    public static bool Needed => DisplayServer.GetName() != "headless" && RenderingServer.GetVideoAdapterType() != RenderingDevice.DeviceType.Cpu && (!Ahead || DirAccess.DirExistsAbsolute(FOLDER))
        && !(FileAccess.FileExists(MARK) && FileAccess.GetFileAsString(MARK) == Here);

    public override void _Ready()
    {
        _now = this;
        Making = true;
        Layer = 120;
        ProcessMode = ProcessModeEnum.Always;
        var ground = new ColorRect { Color = Kit.Plum };
        ground.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(ground);
        var middle = new CenterContainer();
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(middle);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(560, 0) };
        column.AddThemeConstantOverride("separation", 18);
        middle.AddChild(column);
        Label Line(string text, int size, int weight, Color colour)
        {
            var line = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            line.AddThemeFontOverride("font", Kit.Letters(weight));
            line.AddThemeFontSizeOverride("font_size", size);
            line.AddThemeColorOverride("font_color", colour);
            column.AddChild(line);
            return line;
        }
        Line("Hearth", 58, 750, Kit.Cream);
        column.AddChild(_words = new Words());
        _words.Say($"Preparing the graphics for this {(OS.GetName() == "macOS" ? "Mac" : "computer")}.\nThis happens once after an update.");
        _track = new ColorRect { Color = new Color(Kit.Ink, 0.9f), CustomMinimumSize = new Vector2(560, 14), ClipContents = true };
        column.AddChild(_track);
        _track.AddChild(_bar = new ColorRect { Color = Kit.Butter, Size = new Vector2(560, 14), Position = new Vector2(-560, 0) });
        _track.AddChild(_glint = new ColorRect { Color = new Color(1, 1, 1, 0.35f), Size = new Vector2(46, 14), Position = new Vector2(-60, 0) });
        foreach (var part in FindChildren("*", "CanvasItem", true, false)) ((CanvasItem)part).VisibilityLayer = PAGE;
    }

    /// <summary>The page's own layer: while it is up nothing behind it is drawn. (The menus behind it have shaders of their own, which would be waited for behind all of the street's.)</summary>
    const uint PAGE = 1u << 19;
    void Alone(bool alone) => GetViewport().CanvasCullMask = alone ? PAGE : uint.MaxValue;

    public override void _Process(double delta)
    {
        // (The street is put together between two pictures. One in the middle of that: it broke off, and the log says where.)
        if (_building) Broken();
        // (Told to end before there are menus to see to it: there is no day yet to save.)
        if (WayOut.Told && LogOff.Save == null) GetTree().Quit();
        Move(delta);
    }

    /// <summary>Nothing pressed here is for the game behind the page.</summary>
    public override void _Input(InputEvent happened)
    {
        if (Visible) GetViewport().SetInputAsHandled();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest) return;
        Hurry = true;
        // (With autosaving off it asks. Before there are menus the game just closes.)
        if (LogOff.Save == null) return;
        Visible = false;
        Alone(false);
    }

    /// <summary>Never a page that promises a street which is not coming.</summary>
    void Broken()
    {
        Built();
        _track.Visible = false;
        _words.Say("Something went wrong while Cinder Lane was being built, and Hearth has to close.\nPlease start it again.");
        GD.PushError("Preparing: the street was not finished");
        GetTree().CreateTimer(8).Timeout += () => GetTree().Quit(1);
    }

    void Move(double delta)
    {
        _clock += delta;
        var now = Time.GetTicksMsec();
        if (_drawn != 0 && now - _drawn > _still) (_still, _stillAt) = (now - _drawn, $"at {_shown:P0}{_where}");
        _drawn = now;
        // (It runs a little ahead inside the piece being made, never past it.)
        var to = _base + _span * Math.Min(1, (_done + 0.6) / _all);
        // (Half of it is what is built, half the shaders the engine says it has finished.)
        if (_wanted > 0) to = _base + _span * (Math.Min(1.0, (double)_done / _all) + Math.Min(1.0, (double)(Finished - _before) / _wanted)) / 2;
        _shown = Math.Max(_shown, Mathf.Lerp(_shown, to, 1 - Math.Exp(-delta * 1.8)));
        // (Only pushed along: the card is told of that at once. A new size or scale is drawn when the engine gets to the end of its picture, and while the street
        // is put together it does not: the bar stood still then, and the log had it moving.)
        var end = (float)(_track.Size.X * _shown);
        _bar.Position = new Vector2(end - _bar.Size.X, 0);
        _glint.Position = new Vector2(end < 100 ? -60 : (float)(_clock % 1.6 / 1.6) * (end - _glint.Size.X), 0);
    }

    /// <summary>What the page says. New words are given to the card at once, for the same reason.</summary>
    sealed partial class Words : Control
    {
        const int SIZE = 21;
        string _text = "";
        public Words() => CustomMinimumSize = new Vector2(560, 62);
        public void Say(string text)
        {
            if (_text == text) return;
            _text = text;
            QueueRedraw();
            if (!IsInsideTree()) return;
            RenderingServer.CanvasItemClear(GetCanvasItem());
            _Draw();
        }
        public override void _Draw()
        {
            var font = Kit.Letters(560);
            font.DrawMultilineString(GetCanvasItem(), new Vector2(0, font.GetAscent(SIZE)), _text, HorizontalAlignment.Center, 560, SIZE, modulate: Kit.Kicker);
        }
    }

    /// <summary>
    /// Make them all. What the picture will use must be in the scene and drawn once before (the environment, a lamp's shadow, a probe): the
    /// engine makes a shader ready for what it has seen so far, and would begin again.
    /// </summary>
    public async Task Make(Node3D scene)
    {
        var began = Time.GetTicksMsec();
        var lamp = new OmniLight3D { ShadowEnabled = true, OmniRange = 3 };
        var probe = new ReflectionProbe { Size = Vector3.One * 4, UpdateMode = ReflectionProbe.UpdateModeEnum.Once };
        var eye = new Camera3D { Position = new Vector3(0, 1, 3), Current = true };
        var some = new MeshInstance3D { Mesh = new BoxMesh() };
        foreach (var node in new Node3D[] { lamp, probe, eye, some }) scene.AddChild(node);
        for (var i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GD.Print($"Preparing: the first picture after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        // (From here to the street only the bar is drawn. What the engine has seen it remembers; drawn on, it would wait for a shader of its own in the
        // same line as all of these, and the bar with it.)
        GetViewport().Disable3D = true;
        Alone(true);
        foreach (var node in new Node3D[] { lamp, probe, eye, some }) node.QueueFree();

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
        _words.Say("Building Cinder Lane.");
        (_base, _span, _done, _all) = (from, span, 0, steps);
        _building = _steps = true;
        GetTree().NodeAdded += Beat;
    }

    void Built()
    {
        _building = false;
        GetTree().NodeAdded -= Beat;
    }

    /// <summary>Between two steps: some of them take seconds, and nearly all of what is built comes into the tree piece by piece.</summary>
    void Beat(Node _)
    {
        if (Time.GetTicksMsec() - _beaten >= 250) Draw();
    }

    void Draw()
    {
        var now = Time.GetTicksMsec();
        // (After a long piece it catches up at once.)
        Move(Math.Clamp((now - _beaten) / 1000.0, 0.05, 1.5));
        _beaten = now;
        RenderingServer.ForceDraw();
    }

    /// <summary>How often <see cref="Step"/> is called while the street is put together; and after that, in its first pictures: the seven houses, and two rounds of shaders.</summary>
    const int STEPS = 27, HOUSES = 7, LATER = HOUSES + 2;

    /// <summary>About how many shaders the engine makes for the surfaces of the street, by its own count, before it is first seen.</summary>
    const int SHADERS = 850;
    int _wanted;
    ulong _before;
    static ulong Finished => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsMesh) + RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsSurface);

    /// <summary>
    /// A small camera that looks past everything. As soon as any camera looks into a world the engine has its workers make all that is in it, seen or not, all of
    /// them at once and with nobody waiting; what is first drawn unmade holds up the picture instead.
    /// </summary>
    void LookAside()
    {
        _aside = new SubViewport { Size = new Vector2I(64, 64), World3D = GetViewport().FindWorld3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        _aside.AddChild(new Camera3D { Position = new Vector3(0, 9000, 0), RotationDegrees = new Vector3(90, 0, 0), Far = 10, CullMask = 0, Current = true });
        AddChild(_aside);
    }

    /// <summary>
    /// A part of the street stands. All of it is put together in one go, with no picture in between; so the bar is moved and drawn from here.
    /// Nothing at all when no bar is up.
    /// </summary>
    /// <param name="words">What the page says from here on.</param>
    public static void Step(string? words = null, [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (_now is not { _steps: true } bar) return;
        if (words != null) bar._words.Say(words);
        bar._done++;
        bar._where = $", after {file[(file.LastIndexOfAny(['/', '\\']) + 1)..]}:{line}";
        if (Time.GetTicksMsec() - bar._beaten >= 30) bar.Draw();
    }

    /// <summary>
    /// All of it stands. The first picture of it would wait for whatever is not made yet, so nothing of it is drawn before that is (<see cref="LookAside"/>):
    /// the bar goes on until the workers are through. Then, on Windows and Linux, until the picture runs smoothly.
    /// </summary>
    /// <param name="settled">Everybody is there, and nothing is left to put in place.</param>
    public async Task Look(Func<bool> settled)
    {
        Built();
        if (Ahead)
        {
            (_base, _span, _done, _all) = (Shaders + 0.2, 0.1, 0, HOUSES + 6);
            LookAside();
        }
        _words.Say("Opening the shutters.");
        var began = Time.GetTicksMsec();
        // (Twice: what the first round finds the world to need is asked for in the second.)
        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await Workers();
            _done++;
        }
        Making = false;
        Alone(false);
        _aside?.QueueFree();
        GD.Print($"Preparing: the street's own made after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        GetViewport().Disable3D = false;
        for (var i = 0; i < 4; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            _done++;
        }
        GD.Print($"Preparing: the street is seen after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        if (!Ahead) await Smooth(settled);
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
        while (!Hurry)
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
        var hands = Math.Max(1, OS.GetProcessorCount());
        int come = 0, gone = 0;
        var tasks = new List<long>();
        for (var i = 0; i < hands; i++) tasks.Add(WorkerThreadPool.AddTask(Callable.From(() =>
        {
            Interlocked.Increment(ref come);
            for (var waited = 0; Volatile.Read(ref come) < hands && Volatile.Read(ref gone) == 0 && !WayOut.Closing && waited < 2000; waited++) Thread.Sleep(5);
            Interlocked.Increment(ref gone);
        }), true, "Hearth waits for the shaders"));
        while (Volatile.Read(ref gone) == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        foreach (var task in tasks) WorkerThreadPool.WaitForTaskCompletion(task);
    }

    /// <summary>Asked of the engine's loader and not taken yet.</summary>
    readonly List<string> _asked = new();

    static bool Loading(string file) => ResourceLoader.LoadThreadedGetStatus(file) == ResourceLoader.ThreadLoadStatus.InProgress;

    /// <summary>
    /// Nothing of the bar's is being loaded. (The engine's own threads do the loading, never one of ours: C# makes its half of an engine object when it first
    /// meets it, and two threads doing that at once brought the engine down, about one start in forty.)
    /// </summary>
    public static bool Idle => _now is not { } bar || !bar._asked.Exists(Loading);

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
        GD.Print($"Preparing: the bar stood still for {_still / 1000.0:0.0} s at the most, {_stillAt}");
        using (var mark = FileAccess.Open(MARK, FileAccess.ModeFlags.Write)) mark?.StoreString(Here);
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
