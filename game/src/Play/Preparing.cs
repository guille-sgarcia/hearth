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
/// </summary>
public sealed partial class Preparing : CanvasLayer
{
    const string FOLDER = "res://warm", MARK = "user://prepared.txt";
    ColorRect _bar = null!, _track = null!, _glint = null!;
    Label _words = null!;
    double _shown, _clock, _base, _span = Making;
    /// <summary>How much of the bar is the shaders; the rest is the street and its first pictures.</summary>
    const double Making = 0.7;
    static Preparing? _now;
    ulong _beaten, _drawn, _still;
    bool _building;
    string _stillAt = "", _where = "";
    /// <summary>Held until the street stands: the engine lets go of what it made when nothing uses the shader any more.</summary>
    readonly List<Resource> _kept = new();
    int _done, _all = 1;

    /// <summary>For what the shaders were last made: this build on this card and system.</summary>
    static string Here => $"{(FileAccess.FileExists("res://build.txt") ? FileAccess.GetFileAsString("res://build.txt").Trim() : "local")} {RenderingServer.GetVideoAdapterName()} {RenderingServer.GetVideoAdapterApiVersion()} {OS.GetVersion()}";

    /// <summary>
    /// Whether there is anything to make first: there is a screen, and this build has not been here before. (Not on a processor playing the card:
    /// there each picture costs more than the shaders do, and those that are seen are fewer than all.)
    /// </summary>
    public static bool Needed => DisplayServer.GetName() != "headless" && RenderingServer.GetVideoAdapterType() != RenderingDevice.DeviceType.Cpu && DirAccess.DirExistsAbsolute(FOLDER)
        && !(FileAccess.FileExists(MARK) && FileAccess.GetFileAsString(MARK) == Here);

    public override void _Ready()
    {
        _now = this;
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
        _words = Line($"Preparing the graphics for this {(OS.GetName() == "macOS" ? "Mac" : "computer")}.\nThis happens once after an update.", 21, 560, Kit.Kicker);
        _track = new ColorRect { Color = new Color(Kit.Ink, 0.9f), CustomMinimumSize = new Vector2(560, 14), ClipContents = true };
        column.AddChild(_track);
        _track.AddChild(_bar = new ColorRect { Color = Kit.Butter, Size = new Vector2(0, 14), ClipContents = true });
        _bar.AddChild(_glint = new ColorRect { Color = new Color(1, 1, 1, 0.35f), Size = new Vector2(46, 14) });
    }

    public override void _Process(double delta)
    {
        // (The street is put together between two pictures. One in the middle of that: it broke off, and the log says where.)
        if (_building) Broken();
        Move(delta);
    }

    /// <summary>Never a page that promises a street which is not coming.</summary>
    void Broken()
    {
        _building = false;
        _track.Visible = false;
        _words.Text = "Something went wrong while Cinder Lane was being built, and Hearth has to close.\nPlease start it again.";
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
        _shown = Math.Max(_shown, Mathf.Lerp(_shown, to, 1 - Math.Exp(-delta * 1.8)));
        _bar.Size = new Vector2((float)(_track.Size.X * _shown), _track.Size.Y);
        _glint.Position = new Vector2((float)(_clock % 1.6 / 1.6 * (_track.Size.X + 60)) - 50, 0);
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
        foreach (var node in new Node3D[] { lamp, probe, eye, some }) node.QueueFree();

        var files = new Queue<string>(ResourceLoader.ListDirectory(FOLDER).Where((name) => name.EndsWith(".res")).Select((name) => $"{FOLDER}/{name}"));
        _all = Math.Max(1, files.Count);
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
        _words.Text = "Building Cinder Lane.";
        (_base, _span, _done, _all) = (Making, 0.2, 0, STEPS);
        for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _building = true;
    }

    /// <summary>How often <see cref="Step"/> is called while the street is put together.</summary>
    const int STEPS = 27;

    /// <summary>
    /// A part of the street stands. All of it is put together in one go, with no picture in between; so the bar is moved and drawn from here.
    /// Nothing at all when no bar is up.
    /// </summary>
    public static void Step([System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (_now is not { _span: < Making } bar) return;
        bar._done++;
        bar._where = $", before {file[(file.LastIndexOfAny(['/', '\\']) + 1)..]}:{line}";
        var now = Time.GetTicksMsec();
        if (now - bar._beaten < 30) return;
        // (In long steps it catches up at once.)
        bar.Move(Math.Clamp((now - bar._beaten) / 1000.0, 0.05, 1.5));
        bar._beaten = now;
        RenderingServer.ForceDraw();
    }

    /// <summary>
    /// All of it stands. The first picture of it would wait for whatever is not made yet, so nothing of it is drawn before that is: as soon as any
    /// camera looks into a world the engine has its workers make all that is in it, seen or not. A small one looks past everything, and
    /// the bar goes on until the workers are through.
    /// </summary>
    public async Task Look()
    {
        _building = false;
        (_base, _span, _done, _all) = (Making + 0.2, 0.1, 0, 6);
        _words.Text = "Opening the shutters.";
        var began = Time.GetTicksMsec();
        var aside = new SubViewport { Size = new Vector2I(64, 64), World3D = GetViewport().FindWorld3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        aside.AddChild(new Camera3D { Position = new Vector3(0, 9000, 0), RotationDegrees = new Vector3(90, 0, 0), Far = 10, Current = true });
        AddChild(aside);
        // (Twice: what the first round finds the world to need is asked for in the second.)
        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await Workers();
            _done++;
        }
        aside.QueueFree();
        GD.Print($"Preparing: the street's own made after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        GetViewport().Disable3D = false;
        for (var i = 0; i < 4; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            _done++;
        }
        GD.Print($"Preparing: the street is seen after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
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
        foreach (var one in bar._kept) one.Dispose();
        bar._kept.Clear();
    }
}
