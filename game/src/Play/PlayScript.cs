using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Hud;
using Hearth.View;
using Control = Godot.Control;

namespace Hearth.Play;

/// <summary>
/// A scripted player for the running game (<c>--script=FILE</c>, or the steps themselves between semicolons): it
/// moves the mouse, clicks and presses keys through Godot's own input queue (<see cref="Input.ParseInputEvent"/>),
/// so a step passes only if the real thing would: the pointer must be able to reach the control, the world click must
/// go through the HUD and the picker. Each step prints PASS or FAIL (SKIP for a picture when there is no screen) and the run ends with a count; the exit code is 1
/// when a step failed. One step a line, <c>#</c> for a note:
/// <code>
/// press hud NAME        the same with the button held down a moment; type TEXT, into whatever has the keyboard
/// click hud NAME        a button by its text, tooltip or node name; "Guide/Skip" looks inside the node named Guide
/// click person ID       someone drawn on screen; click object ID, a piece of furniture; click ground x,z
/// click ground x,z      in build mode too: a spot of the floor being edited, seen by build mode's own camera
/// click empty           the pointer let go over nothing in particular
/// hover hud NAME        only move there
/// twice hud NAME        a double click on it
/// close                 the window's own button (or the system's Quit)
/// key B                 any Godot key name, "Shift+Tab" too
/// hold hud NAME         pressed and kept down, or hold key Enter, hold pad A: what the keyboard is on; let go; leave, the window loses the focus
/// drag right DX,DY      the mouse dragged with a button down; wheel up|down [N]
/// strict                from here on the script stops at the first step that fails
/// wait N                N frames; wait N minutes, of the sim; wait N seconds, of the clock on the wall; wait N seconds after the start
/// stall N              the game stands still for N seconds: a test's, to see that whoever watches notices (game/tools/loads.sh)
/// see x,z[,yaw[,pitch[,distance]]]   set the camera (not input: to bring something on screen); see person ID; see follow
/// picture PRESET        the picture's preset, not kept; recipe CHANGES, some of it changed (PictureRecipe.With)
/// elsewhere write|remove ID   another copy of the game does that to the saves
/// given ...             set the world up (not input): see <see cref="Given"/>
/// set window W,H        its size; set text 1.3, the words'; set glass full|less|off
/// expect ...            wait for something to be so, up to 40 seconds: see <see cref="Holds"/>; "expect not ..." too
/// portraits ID N        make their picture N times while the camera moves about; every one must be a face ("expect portrait ID": the one shown)
/// first STEP            do a step and say how long the slowest frame of the next 40 took (what opens for the first time)
/// pad BUTTON            a button of the pad: Up, Down, Left, Right, A, B, X, Y, Start
/// inspect ID            open this person's ring where something is refused, with its reason; inspect close to dismiss
/// play N                N real minutes of the day at its highest speed, going from person to person and saving now and then; a line on the memory each minute (game/tools/memory.sh)
/// turn N NAME           the camera turns slowly, and each of N frames is saved: what shimmers shows only in motion (with --fixed-fps 60)
/// gather FOLDER         write down the shaders of all that stands in the scene (<see cref="ShaderGather"/>), for the export to compile ahead
/// gathered              name those of them that are not in game/warm
/// shot NAME.png         save the picture (in the folder HEARTH_SHOTS names, else with the saves)
/// </code>
/// </summary>
public partial class PlayScript : Node
{
    const double PATIENCE = 40;
    /// <summary>Longer for what somebody has to walk to or do first.</summary>
    const double DOING = 180;
    /// <summary>And for two who have to come face to face in a day of their own, which is another each time.</summary>
    const double MEETING = 300;
    readonly PlaySession _session;
    readonly PlayInput _input;
    readonly PlayBuild _build;
    readonly GameHud _hud;
    readonly PeopleView _people;
    readonly OrbitCamera _camera;
    readonly Action<Vector3?> _look;
    readonly Action<string> _snap;
    readonly List<string> _steps;
    int _passed, _failed, _skipped;
    /// <summary>What a step says that could not be done here and is neither right nor wrong.</summary>
    const string SKIP = "skipped: no picture without a screen";
    static bool Blind => DisplayServer.GetName() == "headless";
    Vector2 _mouse;

    /// <param name="look">Point the camera at a place (null: follow the played person again).</param>
    public PlayScript(string script, PlaySession session, PlayInput input, PlayBuild build, GameHud hud, PeopleView people, OrbitCamera camera, Action<Vector3?> look, Action<string> snap)
    {
        (_session, _input, _build, _hud, _people, _camera, _look, _snap) = (session, input, build, hud, people, camera, look, snap);
        var text = System.IO.File.Exists(script) ? System.IO.File.ReadAllText(script) : script.Replace(';', '\n');
        _steps = text.Split('\n').Select((line) => line.Split('#')[0].Trim()).Where((line) => line.Length > 0).ToList();
        Name = "PlayScript";
        // The menus it opens stop some nodes; the script goes on.
        ProcessMode = ProcessModeEnum.Always;
    }

    bool _waiting, _playing;
    ulong _frameAt, _saidAt;
    string _step = "";
    /// <summary>So many milliseconds into a step it says that it is still there, and again each time as many have passed: only a game that stands still says nothing.</summary>
    const int STILL = 20000;
    /// <summary>A strip is being taken: bodies and sim at one speed.</summary>
    bool _filming;

    /// <summary>
    /// On a slow machine a frame can take a second: the day must not run past while the pointer is on its way or a still is
    /// cut. So the sim gets a set sliver of time a frame, and a real share of it only while a step waits for something.
    /// </summary>
    public override void _Process(double delta)
    {
        // (By the clock on the wall: Godot's own delta stops at an eighth of a second or so.)
        var now = Godot.Time.GetTicksMsec();
        var took = Math.Max(1, now - _frameAt) / 1000.0;
        _frameAt = now;
        if (_step.Length > 0 && now - _saidAt > STILL) { _saidAt = now; GD.Print(FormattableString.Invariant($"Script: still at step {_step}: {Engine.GetProcessFrames()} frames so far, the clock at {Minutes():0.00} minutes")); }
        if (_playing) _session.Sim.Pace = 1;
        else if (_session.Sim.Pace > 0) _session.Sim.Pace = Math.Clamp((_waiting ? 0.3 : _filming ? 0.12 : 0.02) / took, 0.002, 1);
    }

    public async void Run()
    {
        AddChild(new Last { Of = this, Name = "Last", ProcessPriority = int.MaxValue, ProcessMode = ProcessModeEnum.Always });
        // Without a screen the window is a stamp, and the panels have nowhere to be: a script can be run --headless all the same.
        if (DisplayServer.GetName() == "headless")
        {
            GetTree().Root.Size = new Vector2I(1280, 720);
            await Frames(10);
            GD.Print($"Script: no screen, the window is taken as {GetViewport().GetVisibleRect().Size}");
        }
        GD.Print($"Script: {_steps.Count} steps");
        var strict = false;
        for (var i = 0; i < _steps.Count; i++)
        {
            (_step, _saidAt) = ($"{i + 1} {_steps[i]}", Godot.Time.GetTicksMsec());
            string? wrong;
            var (began, drawn) = (Godot.Time.GetTicksMsec(), Engine.GetProcessFrames());
            if (_steps[i] == "strict") { strict = true; _passed++; GD.Print($"PASS {i + 1} strict"); continue; }
            try { wrong = await Do(_steps[i]); }
            catch (Exception error) { wrong = $"{error.GetType().Name}: {error.Message}"; }
            if (!IsInsideTree()) return;
            if (wrong == SKIP) { _skipped++; GD.Print($"SKIP {i + 1} {_steps[i]}  ({wrong})"); continue; }
            if (wrong == null) _passed++;
            else _failed++;
            GD.Print($"{(wrong == null ? "PASS" : "FAIL")} {i + 1} {_steps[i]}{(wrong == null ? "" : $"  ({wrong})")}{FormattableString.Invariant($"  [{(Godot.Time.GetTicksMsec() - began) / 1000.0:0.0} s, {Engine.GetProcessFrames() - drawn} frames]")}");
            if (strict && wrong != null) { GD.Print("Script: stopped at the first step that failed"); break; }
        }
        GD.Print($"Script: {_passed} passed, {_failed} failed{(_skipped > 0 ? $", {_skipped} skipped (pictures, without a screen)" : "")}");
        var code = _failed > 0 ? 1 : 0;
        WayOut.Quit(GetTree(), code);
        // (Software Vulkan sometimes hangs on the way out. Later than Main's own limits, which start once the day is written.)
        WayOut.EndIn(45);
    }

    Godot.Environment Air => GetViewport().FindWorld3D().Environment;

    string? Repaint(Hearth.View.PictureRecipe recipe)
    {
        Hearth.View.PictureSettings.Put(recipe, GetViewport(), Air, null);
        return null;
    }

    /// <summary>Frames that take longer than this many milliseconds are printed (0: none): <c>slow MS</c>.</summary>
    double _slow, _drawn;
    ulong _slowAt;

    async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_slow <= 0) continue;
            var now = Godot.Time.GetTicksUsec();
            if (now - _slowAt > _slow * 1000 && _slowAt > 0) GD.Print($"Script: frame of {(now - _slowAt) / 1000.0:0} ms at {now / 1e6:0.00} s, {Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw) - _drawn:0} pipelines at the draw");
            (_slowAt, _drawn) = (now, Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw));
        }
    }

    static double Num(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>Say which shaders of the scene nobody gathered; false when there is nothing to look them up in.</summary>
    bool Gathered()
    {
        if (ShaderGather.Missing(GetTree().Root) is not { } ungathered) return false;
        foreach (var one in ungathered.Distinct()) GD.Print($"Shaders: not in game/warm: {one}");
        if (ungathered.Count == 0) GD.Print("Shaders: all of these are in game/warm");
        return true;
    }

    /// <summary>Do one step: null when it went through, else what was wrong.</summary>
    async Task<string?> Do(string step)
    {
        var words = step.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        var (verb, kind, rest) = (words[0], words.Length > 1 ? words[1] : "", words.Length > 2 ? words[2] : "");
        switch (verb)
        {
            case "click" or "hover": return await Click(kind, rest, verb == "click");
            // hold hud NAME: pressed and not let go of; let go, where it was pressed (what comes in between must not take the press away)
            case "hold" when kind is "key" or "pad":
            {
                InputEvent Of(bool down) => kind == "key"
                    ? new InputEventKey { Keycode = OS.FindKeycodeFromString(rest), PhysicalKeycode = OS.FindKeycodeFromString(rest), Pressed = down }
                    : new InputEventJoypadButton { ButtonIndex = Enum.Parse<JoyButton>(rest), Pressed = down, Pressure = down ? 1 : 0 };
                Input.ParseInputEvent(Of(true));
                _heldKey = Of(false);
                await Frames(2);
                return Hearth.Hud.Glass.KitButton.Held ? null : "no button takes it";
            }
            case "hold": return await Click(kind, rest, true, hold: true);
            case "let":
            {
                if (_heldKey is { } held) { _heldKey = null; Input.ParseInputEvent(held); }
                else Lift();
                var newest = _hud.Session?.State?.Stamp ?? 0;
                await Frames(2);
                return _hud.State is { } seen && seen.Stamp < newest ? "what was put off meanwhile is not painted yet" : null;
            }
            // (The window is left with the button down; its letting go is told to nobody.)
            case "leave": GetTree().Root.PropagateNotification((int)NotificationWMWindowFocusOut); await Frames(2); return null;
            case "twice": return await Click(kind, rest, true, twice: true);
            case "first": return await Slowest($"{kind} {rest}".Trim());
            case "inspect":
                if (kind == "close") { _hud.CloseCard(); return null; }
                _hud.OpenCard(SocialOffers.PERSON_TARGET + kind);
                return await Until(() => _hud.card.Root.Visible && _hud.card.ShowRefusals() ? null : "no refusals", 4);
            case "press": return await Hold(kind, rest);
            case "type":
                foreach (var letter in $"{kind} {rest}".Trim())
                {
                    foreach (var down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Unicode = down ? letter : 0, Pressed = down });
                    await Frames(1);
                }
                return null;
            case "key": return await Press(kind);
            case "pad": return await Pad(kind);
            // (As the window's own button does it.)
            case "close": GetTree().Root.PropagateNotification((int)NotificationWMCloseRequest); return null;
            // (The two ways the picture changes: the player's settings, and a recipe as --bench-tries has them. Nothing is kept.)
            case "picture": return Hearth.View.PictureSettings.TryParse(kind, out var quality) ? Repaint(Hearth.View.PictureRecipe.Of(quality)) : "no such preset";
            case "recipe": return Repaint(Hearth.View.PictureRecipe.Of(Hearth.View.PictureSettings.Applied ?? Hearth.View.PictureQuality.High).With(kind));
            case "drag": return await Drag(kind == "right" ? MouseButton.Right : kind == "middle" ? MouseButton.Middle : MouseButton.Left, rest.Split(',').Select((n) => (float)Num(n)).ToArray());
            case "wheel":
                await Move(GetViewport().GetVisibleRect().Size / 2);
                for (var i = 0; i < (rest.Length > 0 ? (int)Num(rest) : 1); i++) Push(kind == "up" ? MouseButton.WheelUp : MouseButton.WheelDown);
                await Frames(2);
                return null;
            case "wait" when rest is "seconds" or "seconds after the start":
            {
                var till = Num(kind) * 1000 + (rest == "seconds" ? Godot.Time.GetTicksMsec() : 0);
                while (Godot.Time.GetTicksMsec() < till) await Frames(1);
                return null;
            }
            case "wait" when rest == "minutes":
            {
                var until = Minutes() + Num(kind);
                return await Until(() => Minutes() >= until ? null : "the clock has not got there", 240);
            }
            case "wait": await Frames((int)Num(kind)); return null;
            case "stall": System.Threading.Thread.Sleep((int)(Num(kind) * 1000)); return null;
            case "gather":
                GD.Print($"Shaders: {ShaderGather.Into(kind, GetTree().Root)} new in {kind}");
                return null;
            case "gathered":
                return Gathered() ? null : "game/warm is not in this build";
            case "see": return await See(kind, rest);
            case "set": return await Set(kind, rest);
            case "elsewhere":
            {
                var other = new Hearth.Core.Menu.SaveSlots(_session.SaveDirectory);
                if (kind == "remove") { if (other.Find(rest) is not { } gone) return "it is not there"; other.Delete(gone); return null; }
                var (text, card) = await _session.Sim.Ask((world) => (SaveFormat.SaveWorld(world, DateTime.UtcNow.ToString("o")), Hearth.Core.Menu.SaveSlots.Describe(world)));
                other.Write(rest, text, card);
                return null;
            }
            case "given": return await Given($"{kind} {rest}".Trim());
            case "expect":
            {
                var not = kind == "not";
                var what = not ? rest : $"{kind} {rest}".Trim();
                return await Until(() =>
                {
                    var wrong = Holds(what);
                    return not ? wrong == null ? "it is so" : null : wrong;
                }, !not && kind == "reaction" ? MEETING : !not && kind is "doing" or "upstairs" || what == "open Recap" ? DOING : PATIENCE);
            }
            case "play": return await Play(Num(kind));
            case "cost": return await HudCost((int)Num(kind));
            case "build" or "lay" or "perform" or "strip" or "attend" or "alone" or "shift" or "slow" or "next" or "during" or "every": return await Film(step);
            case "watch": return Watch(kind == "on");
            case "steady": return await Steady(Num(kind), rest.Split(' ')[0], rest.Split(' ')[1].Split(','));
            // smooth SECONDS MS: that long, and no frame longer than that (the worst is printed)
            case "smooth":
            {
                ulong end = Godot.Time.GetTicksMsec() + (ulong)(Num(kind) * 1000), was = Godot.Time.GetTicksUsec(); double worst = 0;
                var over = 0;
                var stopped = GC.GetTotalPauseDuration();
                while (Godot.Time.GetTicksMsec() < end) { await Frames(1); var now = Godot.Time.GetTicksUsec(); var ms = (now - was) / 1000.0; worst = Math.Max(worst, ms); if (ms > Num(rest)) { over++; GD.Print($"Smooth: {ms:0} ms, the collector's {(GC.GetTotalPauseDuration() - stopped).TotalMilliseconds:0}"); } stopped = GC.GetTotalPauseDuration(); was = now; }
                GD.Print($"Smooth: the longest frame of {kind} s took {worst:0} ms; {over} over {rest} ms");
                return worst <= Num(rest) ? null : $"a frame took {worst:0} ms";
            }
            // film NAME COUNT MS: that many pictures, so far apart, into NAME-00.png and on (a strip of a movement)
            case "film":
            {
                var ask = rest.Split(' ');
                int count = (int)Num(ask[0]), every = (int)Num(ask[1]);
                var folder = System.Environment.GetEnvironmentVariable("HEARTH_SHOTS") ?? ProjectSettings.GlobalizePath("user://");
                var taken = new List<Image>();
                var next = Godot.Time.GetTicksMsec();
                while (taken.Count < count)
                {
                    await Frames(1);
                    if (Godot.Time.GetTicksMsec() < next) continue;
                    next += (ulong)every;
                    taken.Add(GetViewport().GetTexture().GetImage());
                }
                for (var i = 0; i < taken.Count; i++) taken[i].SavePng(System.IO.Path.Combine(folder, $"{kind}-{i:00}.png"));
                return null;
            }
            // (By hand, after the art has changed: tools/portraits.sh.)
            case "portraits" when rest == "ship": return Hearth.Hud.Glass.Faces.Source is FaceStudio all ? await Until(() => all.Ship(_hud.State?.People.Keys.ToList() ?? []), 900) : "no pictures here";
            case "portraits": return await Portraits(kind, (int)Num(rest));
            case "shot":
            {
                await Frames(2);
                if (Blind) return SKIP;
                // (A bare name goes to HEARTH_SHOTS, or beside the saves.)
                var folder = System.Environment.GetEnvironmentVariable("HEARTH_SHOTS") ?? ProjectSettings.GlobalizePath("user://");
                var file = System.IO.Path.Combine(folder, kind);
                System.IO.File.Delete(file);
                _snap(file);
                // (Said, no failure: the game draws it all the same, only a first start is longer. The workflow makes a warning of it.)
                Gathered();
                return System.IO.File.Exists(file) ? null : "no picture was made";
            }
            case "turn":
                if (Blind) return SKIP;
                var name = rest.Length > 0 ? rest : "turn";
                for (var i = 1; i <= (int)Num(kind); i++)
                {
                    _camera.Yaw += Mathf.DegToRad(0.1f);
                    _camera.Snap();
                    await Frames(1);
                    var to = System.Environment.GetEnvironmentVariable("HEARTH_SHOTS") ?? ProjectSettings.GlobalizePath("user://");
                    GetViewport().GetTexture()?.GetImage()?.SavePng(System.IO.Path.Combine(to, $"{name}-{i:000}.png"));
                }
                return null;
        }
        return "no such step";
    }

    /// <summary>
    /// <c>portraits ID N</c>: their picture is made N times over while the camera turns, comes close and goes away, and every one
    /// must be a face. (It once was an eye or a wall now and then: the studio's camera was drawn on its way.)
    /// </summary>
    async Task<string?> Portraits(string id, int rounds)
    {
        if (Hearth.Hud.Glass.Faces.Source is not FaceStudio studio) return "no pictures here";
        var (yaw, far, refused) = (_camera.Yaw, _camera.TargetDistance, studio.Refused);
        var bad = new List<string>();
        for (var i = 0; i < rounds; i++)
        {
            studio.Again(id);
            for (var f = 0; !studio.Settled(id); f++)
            {
                if (f > 3000) return $"picture {i + 1} never came";
                _camera.Yaw += 0.06f;
                _camera.TargetDistance = 6 + 5 * MathF.Sin(f * 0.21f + i);
                // (And a machine that is short of breath now and then.)
                if ((f + i) % 3 == 0) OS.DelayMsec(i % 4 * 30);
                await Frames(1);
            }
            if (studio.FaultOf(id) is { } wrong) bad.Add($"{i + 1}: {wrong}");
            if (System.Environment.GetEnvironmentVariable("HEARTH_SHOTS") is { } folder) (studio.Of(id) as ImageTexture)?.GetImage().SavePng(System.IO.Path.Combine(folder, $"portrait-{id}-{i + 1}.png"));
        }
        (_camera.Yaw, _camera.TargetDistance) = (yaw, far);
        GD.Print($"Cost: portraits of {id}: {rounds} made, {bad.Count} no face, {studio.Refused - refused} taken and refused before they were shown");
        return bad.Count == 0 ? null : string.Join("; ", bad);
    }

    async Task<string?> Play(double minutes)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (said, seen, saves, frames, day) = (-1, -1, 0, 0L, _session.Snapshot.Day + _session.Snapshot.Minute / 1440);
        string? wrong = null;
        // (What is left once everything that can go has gone: only that says whether something is kept.)
        void Say()
        {
            for (var i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            GD.Print($"Soak: minute {clock.Elapsed.TotalMinutes:0}, day {_session.Snapshot.Day:0} {_session.Snapshot.Minute / 60:0.0} h, {saves} saves, {frames} frames  {new MemoryProbe().Line()}");
        }
        _playing = true;
        try
        {
            while (clock.Elapsed.TotalMinutes < minutes)
            {
                if ((int)clock.Elapsed.TotalMinutes > said) { said = (int)clock.Elapsed.TotalMinutes; Say(); }
                if ((int)(clock.Elapsed.TotalSeconds / 20) > seen)
                {
                    seen = (int)(clock.Elapsed.TotalSeconds / 20);
                    // (A day that stops itself, for a question or a night's end, is set going again.)
                    _session.SetPace(Hearth.Core.Sim.Time.PACE_SCALE[^1]);
                    var all = _session.Snapshot.Agents;
                    _look(all.Count > 0 && all[seen % all.Count] is var one ? new Vector3((float)one.X, 0, (float)one.Z) : null);
                    if (seen % 9 == 8)
                    {
                        wrong = await _session.SaveTo(Hearth.Core.Menu.SaveSlots.QUICK, "", null);
                        if (wrong != null) return wrong;
                        saves++;
                    }
                }
                if (_session.Sim.Failure != null) return "the day stopped";
                await Frames(1);
                frames++;
            }
            Say();
        }
        finally { _playing = false; _look(null); }
        var gone = _session.Snapshot.Day + _session.Snapshot.Minute / 1440 - day;
        // (Nine minutes a second at best; much less and it did not really play.)
        return gone < minutes * 60 * 9 / 1440 / 4 ? $"only {gone:0.0} days went by" : null;
    }

    /// <summary><c>cost N</c>: what the HUD costs a frame. N frames with it and N without, four times over in turn, on the same view.</summary>
    async Task<string?> HudCost(int frames)
    {
        var view = GetTree().Root.GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        var sums = new double[2, 4];
        // (The card's time from the middle of each turn, against that of the turns beside it: the picture itself changes meanwhile.)
        var turns = new List<double>();
        // What draws itself again while it is only looked at.
        var drawn = new Dictionary<string, int>();
        foreach (var part in Controls(_hud))
        {
            var name = Path(part);
            part.Draw += () => drawn[name] = drawn.GetValueOrDefault(name) + 1;
        }
        var script = (Total: 0.0, Frames: 0, Longest: 0.0);
        var (painted, laid) = (_hud.Painted, _hud.Laid);
        _hud.Slowest = default;
        // (From the start of a frame's scripts to its drawing: everything they, the layout and the redrawing take.)
        ulong began = 0;
        var side = 0;
        void Drawn()
        {
            if (began > 0) sums[side, 3] += (Godot.Time.GetTicksUsec() - began) / 1000.0;
            began = 0;
        }
        RenderingServer.FramePreDraw += Drawn;
        for (var round = 0; round < 17; round++)
        {
            var with = round % 2 == 0 ? 0 : 1;
            var card = new List<double>();
            _hud.Visible = with == 0;
            Hearth.Hud.Glass.Haze.Shows(with == 0);
            await Frames(12);
            if (round == 0) drawn.Clear();
            _hud.Cost = (0, 0, 0);
            for (var i = 0; i < frames; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                began = Godot.Time.GetTicksUsec();
                side = with;
                sums[with, 0] += RenderingServer.ViewportGetMeasuredRenderTimeCpu(view);
                card.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
                sums[with, 1] += card[^1];
                sums[with, 2] += RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
            }
            if (with == 0 && _hud.Cost is { } cost) script = (script.Total + cost.Total, script.Frames + cost.Frames, Math.Max(script.Longest, cost.Longest));
            _hud.Cost = null;
            turns.Add(card.Order().ElementAt(card.Count / 2));
            if (round == 0) GD.Print($"Cost: drawn again in {frames} frames: {string.Join(", ", drawn.OrderByDescending((d) => d.Value).Take(8).Select((d) => $"{d.Key} {d.Value}"))}");
        }
        RenderingServer.FramePreDraw -= Drawn;
        _hud.Visible = true;
        Hearth.Hud.Glass.Haze.Shows(true);
        RenderingServer.ViewportSetMeasureRenderTime(view, false);
        double Each(int with, int what) => sums[with, what] / ((with == 0 ? 9.0 : 8.0) * frames);
        string[] names = ["render CPU ms", "render GPU ms", "draw calls", "whole process ms"];
        for (var i = 0; i < 4; i++) GD.Print($"Cost: {names[i]}: {Each(0, i):0.000} with the HUD, {Each(1, i):0.000} without, {Each(0, i) - Each(1, i):0.000} its own");
        var own = Enumerable.Range(1, 15).Select((i) => (i % 2 == 0 ? 1 : -1) * (turns[i] - (turns[i - 1] + turns[i + 1]) / 2)).Order().ToList();
        GD.Print($"Cost: the card's own time for the HUD, turn against turn: {own[7]:0.00} ms (half of them {own[3]:0.00} to {own[11]:0.00}) of {turns.Order().ElementAt(8):0.0}");
        GD.Print($"Cost: in that time the HUD was painted {_hud.Painted - painted} times and laid out {_hud.Laid - laid} times");
        if (Hearth.Hud.Glass.Faces.Source is FaceStudio faces) GD.Print($"Cost: portraits made {faces.Made}, the slowest step {faces.Slowest:0.0} ms of one frame");
        GD.Print($"Cost: HUD script {script.Total / Math.Max(1, script.Frames):0.0000} ms a frame, the longest {script.Longest:0.00} ms, over {script.Frames} frames; slowest part {_hud.Slowest.Part} {_hud.Slowest.Took:0.00} ms{(_hud.Slowest.Cleared ? ", while memory was cleared up" : "")}");
        return null;
    }

    /// <summary><c>first STEP</c>: the longest a frame's own work (scripts, layout, the HUD's drawing) takes while something opens, against the usual.</summary>
    async Task<string?> Slowest(string step)
    {
        // (Without a screen nothing is drawn and no frame can be timed: the step is taken all the same, for those after it.)
        if (Blind) return await Do(step) ?? SKIP;
        ulong began = 0;
        var took = new List<double>(128);
        long local = 0, peakAllocation = 0;
        double peak = 0, peakPause = 0;
        System.TimeSpan pause = default;
        void Begin()
        {
            pause = GC.GetTotalPauseDuration();
            local = GC.GetAllocatedBytesForCurrentThread();
            began = Godot.Time.GetTicksUsec();
        }
        void Drawn()
        {
            if (began > 0)
            {
                double ms = (Godot.Time.GetTicksUsec() - began) / 1000.0;
                if (_hud.Cost != null && ms > peak)
                {
                    peak = ms;
                    peakPause = (GC.GetTotalPauseDuration() - pause).TotalMilliseconds;
                    peakAllocation = GC.GetAllocatedBytesForCurrentThread() - local;
                }
                took.Add(ms);
            }
            began = 0;
        }
        GetTree().ProcessFrame += Begin;
        RenderingServer.FramePreDraw += Drawn;
        await Frames(40);
        var usual = took.OrderBy((t) => t).ElementAt(took.Count / 2);
        // (The pointer goes there first: finding the way is this script's own work.)
        var press = step.StartsWith("click ", StringComparison.Ordinal);
        var wrong = press ? await Do("hover" + step[5..]) : null;
        await Frames(4);
        took.Clear();
        _hud.Cost = (0, 0, 0);
        if (press && wrong == null) Push(MouseButton.Left);
        else if (!press) wrong = await Do(step);
        await Frames(40);
        GetTree().ProcessFrame -= Begin;
        RenderingServer.FramePreDraw -= Drawn;
        GD.Print($"Peak frame: {peakPause:F2} ms GC pause, {peakAllocation} bytes allocated on main thread");
        GD.Print($"Cost: first {step}: the slowest frame {took.Max():0.0} ms ({took.IndexOf(took.Max())} in, then {string.Join(", ", took.OrderByDescending((t) => t).Skip(1).Take(3).Select((t) => $"{t:0.0}"))}) where {usual:0.0} is usual; the HUD's own script {_hud.Cost?.Longest ?? 0:0.0} ms of one");
        _hud.Cost = null;
        return wrong;
    }

    double Minutes() => _session.Snapshot.Day * 1440 + _session.Snapshot.Minute;

    /// <summary>Wait for a check to come true; what it last said was wrong if it does not.</summary>
    async Task<string?> Until(Func<string?> check, double seconds)
    {
        var end = Godot.Time.GetTicksMsec() + seconds * 1000;
        string? wrong;
        var tries = 0;
        // (At a frame a second a few looks matter more than the clock.)
        while ((wrong = check()) != null && (Godot.Time.GetTicksMsec() < end || tries < 6))
        {
            // (Things that are there already are given a moment first: a panel opens in a few frames.)
            _waiting = ++tries > 3;
            await Frames(1);
        }
        _waiting = false;
        return wrong;
    }

    // ---- The mouse and the keys --------------------------------------------------------------------

    /// <summary>A viewport point as the window has it, where input events begin.</summary>
    Vector2 InWindow(Vector2 at) => GetViewport().GetFinalTransform() * at;

    InputEvent? _heldKey;
    void Lift() => Press(false);
    void Press(bool down) => Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = InWindow(_mouse), GlobalPosition = InWindow(_mouse), ButtonMask = down ? MouseButtonMask.Left : 0 });

    void Push(MouseButton button, bool twice = false)
    {
        foreach (var down in new[] { true, false })
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = down, DoubleClick = twice && down, Position = InWindow(_mouse), GlobalPosition = InWindow(_mouse), ButtonMask = down && button <= MouseButton.Middle ? (MouseButtonMask)(1 << ((int)button - 1)) : 0 });
    }

    async Task Move(Vector2 to, MouseButtonMask held = 0)
    {
        Point(to, held);
        await Frames(2);
    }

    void Point(Vector2 to, MouseButtonMask held = 0)
    {
        var was = InWindow(_mouse);
        _mouse = to;
        Input.ParseInputEvent(new InputEventMouseMotion { Position = InWindow(to), GlobalPosition = InWindow(to), Relative = InWindow(to) - was, ButtonMask = held });
    }

    /// <summary>Done once when everybody else has done this frame's work.</summary>
    System.Action? _last;
    sealed partial class Last : Node
    {
        public PlayScript Of = null!;
        public override void _Process(double delta) { var act = Of._last; Of._last = null; act?.Invoke(); }
    }

    async Task<string?> Press(string name)
    {
        var parts = name.Split('+');
        var key = OS.FindKeycodeFromString(parts[^1]);
        if (key == Key.None) return "no such key";
        foreach (var down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = down && key is >= Key.A and <= Key.Z or >= Key.Key0 and <= Key.Key9 ? char.ToLowerInvariant((char)key) : 0, Pressed = down, ShiftPressed = parts.Contains("Shift"), CtrlPressed = parts.Contains("Ctrl") });
            await Frames(1);
        }
        return null;
    }

    /// <summary>A button of the pad: Up, Down, Left, Right, A, B, X, Y, Start.</summary>
    async Task<string?> Pad(string name)
    {
        if (!Enum.TryParse<JoyButton>(name is "Up" or "Down" or "Left" or "Right" ? "Dpad" + name : name, out var button)) return "no such button";
        foreach (var down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Pressure = down ? 1 : 0 });
            await Frames(1);
        }
        return null;
    }

    /// <summary>From where the focus is, by the four directions alone: null when every button showing can be got to, else those that cannot.</summary>
    string? Unreached()
    {
        if (GetViewport().GuiGetFocusOwner() is not { } start) return "nothing has the focus";
        var seen = new HashSet<Control> { start };
        var open = new Queue<Control>(seen);
        while (open.TryDequeue(out var at))
            foreach (var side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom })
                if (at.FindValidFocusNeighbor(side) is { } next && seen.Add(next)) open.Enqueue(next);
        var left = Controls(_hud).Where((c) => c.FocusMode == Control.FocusModeEnum.All && c is not BaseButton { Disabled: true } && Clear(c) && !seen.Contains(c)).Select((c) => $"{Path(c)} ({TextOf(c)}{c.TooltipText})").ToList();
        return left.Count == 0 ? Said($"{seen.Count} parts within reach") : $"{left.Count} of {left.Count + seen.Count} out of reach: {string.Join(", ", left)}";
    }

    async Task<string?> Drag(MouseButton button, float[] by)
    {
        var mask = (MouseButtonMask)(1 << ((int)button - 1));
        var from = GetViewport().GetVisibleRect().Size / 2;
        await Move(from);
        if (GetViewport().GuiGetHoveredControl() is { } over && over.MouseFilter == Control.MouseFilterEnum.Stop) return $"the middle of the screen is under {Path(over)}";
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = true, Position = InWindow(from), GlobalPosition = InWindow(from), ButtonMask = mask });
        for (var i = 1; i <= 4; i++) await Move(from + new Vector2(by[0], by[1]) * i / 4, mask);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = InWindow(_mouse), GlobalPosition = InWindow(_mouse) });
        await Frames(2);
        return null;
    }

    /// <summary>A click as a hand gives it: the button is down for a few frames. (What is drawn anew in between takes the click with it.)</summary>
    async Task<string?> Hold(string kind, string rest)
    {
        if (await Click(kind, rest, false) is { } wrong) return wrong;
        foreach (var down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = InWindow(_mouse), GlobalPosition = InWindow(_mouse), ButtonMask = down ? MouseButtonMask.Left : 0 });
            await Frames(down ? 6 : 3);
        }
        return null;
    }

    async Task<string?> Click(string kind, string rest, bool press, bool twice = false, bool hold = false)
    {
        Func<(Vector2? At, string Wrong)> where = kind switch
        {
            "hud" => () => OnControl(rest),
            "person" => () => OnPerson(rest),
            "object" => () => OnObject(rest),
            "ground" => () => OnGround(rest),
            // At 720p a long need pill can cross the old parking spot. Hover above
            // the HUD; leave clicks on the same piece of ground as before.
            "empty" => () => (GetViewport().GetVisibleRect().Size * new Vector2(0.5f, press ? 0.06f : 0.01f), ""),
            _ => () => (null, "click what?"),
        };
        // It may still be on its way (a card opening), or off screen until the camera comes.
        Vector2? at = null;
        var wrong = await Until(() => { var (spot, why) = where(); at = spot; return spot == null ? why : null; }, PATIENCE);
        if (wrong != null) return wrong;
        await Move(at!.Value);
        // Aimed again: people walk and the camera follows.
        for (var tries = 0; tries < 6 && where().At is { } now && now.DistanceTo(_mouse) > 3; tries++) await Move(now);
        // A hover lasts through the label's dwell. Six frames can be just a few
        // milliseconds headless, while the camera is still settling on the person.
        if (!press && kind == "person")
        {
            var until = Godot.Time.GetTicksMsec() + 500;
            while (Godot.Time.GetTicksMsec() < until)
            {
                await Frames(2);
                if (where().At is { } next && next.DistanceTo(_mouse) > 3) await Move(next);
            }
        }
        var over = GetViewport().GuiGetHoveredControl();
        // (A panel painted this very frame has not been hovered yet, or its buttons are not in their places: look again, as a hand would.)
        bool On() => Find(rest) is { } button && over != null && (over == button || button.IsAncestorOf(over));
        for (var tries = 0; tries < 10 && kind == "hud" && !On() && where().At is { } again; tries++)
        {
            await Move(again + new Vector2(1 - 2 * (tries % 2), 0));
            over = GetViewport().GuiGetHoveredControl();
        }
        // (A ring whose next parts are on their way changes places with them in a moment.)
        for (var tries = 0; tries < 30 && kind == "hud" && _hud.card.Changing; tries++) await Frames(1);
        // (Nor is anything pressed that is still sliding into its place.)
        if (kind == "hud")
            for (var (tries, was) = (0, where().At); tries < 30; tries++)
            {
                await Frames(1);
                var now = where().At;
                if (now == was) break;
                was = now;
                if (now is { } to) await Move(to);
            }
        if (kind == "hud")
        {
            var target = Find(rest);
            if (target == null) return "it went away";
            if (target is BaseButton { Disabled: true }) return "it is greyed out";
            if (!On()) return $"the pointer is over {(over == null ? "nothing" : Path(over))} there";
        }
        else if (over is { MouseFilter: Control.MouseFilterEnum.Stop }) return $"{Path(over)} is in the way";
        if (!press) return null;
        if (kind != "hud")
        {
            // (Where they stand in the picture the player has before them: after this frame's own work, a long one too.)
            // (Somebody may step in front just then, or the camera turn away: then there is nothing to press, and it is looked for again.)
            var pressed = false;
            var missed = "";
            for (var tries = 0; tries < 60 && !pressed; tries++)
            {
                _last = () =>
                {
                    var (seen, why) = where();
                    if (seen is not { } spot || !OnScreen(spot)) { missed = why; return; }
                    Point(spot);
                    Push(MouseButton.Left);
                    pressed = true;
                };
                await Frames(2);
            }
            if (missed.Length > 0) GD.Print($"Script: {rest} was out of reach for a moment: {missed}");
            if (!pressed) return missed;
            await Frames(2);
            if (!twice) return null;
            Push(MouseButton.Left, twice: true);
            await Frames(2);
            return null;
        }
        // (Down and up a frame apart, as with a hand: what is painted in between must not take the press away.)
        Press(true);
        await Frames(2);
        if (hold) return Find(rest) is BaseButton { ButtonPressed: true } ? null : "it does not take the press";
        var button = Find(rest) as BaseButton;
        // (One that acts when it is pressed, not when it is let go of, has done so and may be gone.)
        var took = button is not { ActionMode: BaseButton.ActionModeEnum.Release };
        if (button != null) button.Pressed += () => took = true;
        Lift();
        await Frames(2);
        // (Not clicked again: whoever plays would have lost that click as well.)
        if (!took)
            return $"the click was lost: {(IsInstanceValid(button) && button!.IsInsideTree() ? $"the button is at {button.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, button.Size)} now, the pointer at {_mouse}, over {(GetViewport().GuiGetHoveredControl() is { } there ? Path(there) : "nothing")}" : "the button was painted again under the pointer")}";
        if (!twice) return null;
        Push(MouseButton.Left, twice: true);
        await Frames(2);
        return null;
    }

    static string Path(Node node)
    {
        var names = new List<string>();
        for (Node? at = node; at != null && names.Count < 5 && at is not CanvasLayer; at = at.GetParent()) if (!at.Name.ToString().StartsWith('@')) names.Insert(0, at.Name);
        return $"{string.Join("/", names)}{(node is Button { Text.Length: > 0 } b ? $" \"{b.Text}\"" : "")}";
    }

    // ---- Finding things ----------------------------------------------------------------------------

    static IEnumerable<Control> Controls(Node root)
    {
        foreach (var child in root.GetChildren(true))
        {
            if (child is Control { Visible: false } or CanvasLayer { Visible: false } or SubViewport) continue;
            if (child is Control control) yield return control;
            foreach (var inner in Controls(child)) yield return inner;
        }
    }

    static bool Clear(Control control)
    {
        for (Node? at = control; at is Control c; at = at.GetParent()) if (c.Modulate.A < 0.3f) return false;
        return control.IsVisibleInTree();
    }

    static string TextOf(Control control) => control switch
    {
        Button { Text.Length: > 0 } b => b.Text,
        LinkButton l => l.Text,
        Label l => l.Text,
        BaseButton => string.Join(" ", Controls(control).OfType<Label>().Select((l) => l.Text)),
        _ => "",
    };

    /// <summary>The visible button of this text, tooltip or name: the whole of it first, then its beginning, then anywhere in it.</summary>
    Control? Find(string name)
    {
        Node root = GetTree().Root;
        if (name.IndexOf('/') is > 0 and var cut)
        {
            var holder = Controls(root).FirstOrDefault((c) => c.Name == name[..cut] && Clear(c));
            if (holder == null) return null;
            (root, name) = (holder, name[(cut + 1)..]);
        }
        var buttons = Controls(root).Where((c) => (c is BaseButton || (c.MouseFilter == Control.MouseFilterEnum.Stop && c.Name == name)) && Clear(c)).ToList();
        foreach (var how in new Func<string, bool>[] { (t) => t.Equals(name, StringComparison.OrdinalIgnoreCase), (t) => t.StartsWith(name, StringComparison.OrdinalIgnoreCase), (t) => t.Contains(name, StringComparison.OrdinalIgnoreCase) })
        {
            var found = buttons.FirstOrDefault((b) => how(b.Name)) ?? buttons.FirstOrDefault((b) => how(TextOf(b))) ?? buttons.FirstOrDefault((b) => how(b.TooltipText));
            if (found != null) return found;
        }
        return null;
    }

    (Vector2?, string) OnControl(string name)
    {
        if (Find(name) is not { } control)
            return (null, "no such control on screen; there are: " + string.Join(", ", Controls(GetTree().Root).Where((c) => c is BaseButton && Clear(c)).Select((c) => TextOf(c) is { Length: > 0 } t ? t : c.Name.ToString()).Distinct().Take(60)));
        // (Scrolled to, as a hand would.)
        for (var up = control.GetParent(); up != null; up = up.GetParent())
            if (up is ScrollContainer list && !list.GetGlobalRect().Encloses(control.GetGlobalRect())) list.EnsureControlVisible(control);
        var at = control.GetGlobalTransformWithCanvas() * (control.Size / 2);
        return OnScreen(at) ? (at, "") : (null, $"it is off screen at {at.X:0},{at.Y:0}");
    }

    bool OnScreen(Vector2 at) => new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size).HasPoint(at);

    (Vector2?, string) OnPerson(string id)
    {
        if (_people.DrawnAt(id) is not { } feet) return (null, _session.Agent(id) is { } away ? FormattableString.Invariant($"they are not to be seen: {string.Join("/", new[] { away.Action, away.Verb, away.ObjectId }.Where((part) => !string.IsNullOrEmpty(part)))} at {away.X:0.0},{away.Z:0.0}") : "nobody of that name is drawn");
        string why = "off screen";
        foreach (var up in new[] { 1.0f, 1.45f, 0.5f })
        {
            var at = feet + new Vector3(0, up, 0);
            if (_camera.IsPositionBehind(at)) continue;
            var screen = _camera.UnprojectPosition(at);
            if (!OnScreen(screen)) continue;
            // What a click there would really take: someone else may stand in front.
            var hit = _input.Aim(screen);
            if (hit.PersonId == id && !Covered(screen)) return (screen, "");
            if (hit.PersonId == id) { why = $"a panel is over them: {Path(Cover(screen)!)}"; continue; }
            why = $"a click there takes {hit.PersonId ?? hit.ObjectId ?? "the floor"}";
        }
        return (null, why);
    }

    (Vector2?, string) OnObject(string id)
    {
        var objects = _session.Snapshot.Objects;
        // (A piece the script had built is numbered: the start of its id will do.)
        if (!objects.Exists((o) => o.Id == id) && objects.Exists((o) => o.Id.StartsWith(id, StringComparison.Ordinal))) id = objects.Find((o) => o.Id.StartsWith(id, StringComparison.Ordinal)).Id;
        if (!objects.Exists((o) => o.Id == id)) return (null, "no such piece");
        var obj = objects.Find((o) => o.Id == id);
        var floor = (float)(Steps.HOUSE_FLOOR + obj.Story * 2.7);
        string why = "off screen";
        // Over the piece from its middle outward, until the picker says it is what a click there takes.
        foreach (var up in new[] { 0.45f, 0.7f, 0.25f, 1.0f, 0.1f, 1.4f })
            foreach (var (sx, sz) in new[] { (0f, 0f), (0.3f, 0f), (-0.3f, 0f), (0f, 0.3f), (0f, -0.3f), (0.4f, 0.4f), (-0.4f, -0.4f) })
            {
                var at = new Vector3((float)(obj.X + sx * obj.SizeX), floor + up, (float)(obj.Z + sz * obj.SizeZ));
                if (_camera.IsPositionBehind(at)) continue;
                var screen = _camera.UnprojectPosition(at);
                if (!OnScreen(screen)) continue;
                var hit = _input.Aim(screen);
                if (hit.ObjectId == id && !Covered(screen)) return (screen, "");
                why = $"a click there takes {hit.PersonId ?? hit.ObjectId ?? "the floor"}";
            }
        return (null, why);
    }

    /// <summary>Whether a panel of the HUD lies over this point.</summary>
    bool Covered(Vector2 at) => Cover(at) != null;
    Control? Cover(Vector2 at) => Controls(GetTree().Root).FirstOrDefault((c) => c.MouseFilter == Control.MouseFilterEnum.Stop && Clear(c) && new Rect2(Vector2.Zero, c.Size).HasPoint(c.GetGlobalTransformWithCanvas().AffineInverse() * at));

    (Vector2?, string) OnGround(string spot)
    {
        var parts = spot.Split(',');
        // (Build mode draws with its own camera: aimed through play's, which rests, a click there landed somewhere else.)
        if (_build.Build is { Active: true } build)
        {
            var floor = build.ScreenOf(Geom.CityToLocal(build.Session.Model.CityAnchor, new Vec2(Num(parts[0]), Num(parts[1]))));
            return !OnScreen(floor) ? (null, $"off screen at {floor.X:0},{floor.Y:0}") : Covered(floor) ? (null, "a panel is over it") : (floor, "");
        }
        var at = new Vector3((float)Num(parts[0]), (float)Steps.HOUSE_FLOOR, (float)Num(parts[1]));
        if (_camera.IsPositionBehind(at) || !OnScreen(_camera.UnprojectPosition(at))) return (null, "off screen");
        var screen = _camera.UnprojectPosition(at);
        var hit = _input.Aim(screen);
        return hit.Ground != null ? (screen, "") : (null, $"a click there takes {hit.PersonId ?? hit.ObjectId ?? "nothing"}");
    }

    async Task<string?> Set(string kind, string rest)
    {
        switch (kind)
        {
            case "window" when rest.Split(',') is [var w, var h]: GetWindow().Size = new Vector2I((int)Num(w), (int)Num(h)); break;
            case "scale": Hearth.View.PictureSettings.SetScale(GetViewport(), (float)Num(rest)); break;
            case "text": Hearth.Menu.Prefs.Now.TextSize = Num(rest); Hearth.Menu.Prefs.Save(); break;
            case "glass": Hearth.Menu.Prefs.Now.Glass = rest; Hearth.Menu.Prefs.Save(); break;
            default: return "cannot set that";
        }
        await Frames(20);
        return null;
    }

    async Task<string?> See(string kind, string rest)
    {
        if (kind == "follow") { _look(null); await Frames(4); return null; }
        if (_build.Build is { Active: true, Camera: var eye } && kind != "person")
        {
            var to = kind.Split(',').Select((v) => (float)Num(v)).ToArray();
            eye.Focus = new Vector3(to[0], eye.Focus.Y, to[1]);
            if (to.Length > 2) eye.Yaw = to[2];
            if (to.Length > 3) eye.Pitch = to[3];
            if (to.Length > 4) eye.Distance = to[4];
            eye.Snap();
            await Frames(6);
            return null;
        }
        if (kind == "person")
        {
            if (_people.DrawnAt(rest) is not { } at) return "nobody of that name is drawn";
            _look(at);
        }
        else
        {
            var n = kind.Split(',').Select((v) => (float)Num(v)).ToArray();
            _look(new Vector3(n[0], 0, n[1]));
            if (n.Length > 2) _camera.Yaw = n[2];
            if (n.Length > 3) _camera.Pitch = n[3];
            if (n.Length > 4) _camera.TargetDistance = n[4];
        }
        await Frames(6);
        // (It glides there: what is clicked next is aimed at where it stands then.)
        for (var (was, tries) = (Transform3D.Identity, 0); tries < 90 && !was.IsEqualApprox(_camera.GlobalTransform); tries++)
        {
            was = _camera.GlobalTransform;
            await Frames(2);
        }
        return null;
    }

    // ---- Setting the world up -----------------------------------------------------------------------

    /// <summary>
    /// <c>given need ID NAME VALUE</c> (hunger, energy, social, purpose, fun, hygiene) · <c>given purse MARKS</c> of the
    /// played household · <c>given arrears MARKS</c> · <c>given at ID x,z</c> · <c>given use ID OBJECT OFFER</c> · <c>given
    /// floor ID</c>, to lie down on it at home, as without a bed · <c>given gone OBJECT</c>, a piece taken out of the world · <c>given
    /// guest ID</c>, come to the played person's door · <c>given bond ID AMOUNT</c>, friendship with the played person ·
    /// <c>given touch ID ID KIND</c>, two bodies put to a touch · <c>given post ID x,z[,yaw] [x,z]</c>, stood there (and walking to there), whatever the
    /// sim has them at · <c>given face ID EMOTION</c> · <c>given fond ID ID KIND</c>, a fond talk that goes with that touch ·
    /// <c>given hour H</c> · <c>given still ID</c>, nothing to do and nothing decided for the next while.
    /// </summary>
    async Task<string?> Given(string what)
    {
        var w = what.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // given touch jonah mira high five: the two bodies at it now, whatever the sim has them at
        if (w[0] == "touch") return _people.Stage(w[1], w[2], string.Join(' ', w[3..])) ? null : "one of them is not there, there is no such touch, or it is not for their ages";
        // given focus PutBack: the keyboard is there, as after many a Tab
        if (w[0] == "focus")
        {
            if (Find(string.Join(' ', w[1..])) is not { } part) return "no such control on screen";
            Hearth.Hud.Glass.Nav.On = true;
            part.GrabFocus();
            return part.HasFocus() ? null : "it does not take the keyboard";
        }
        // given face mira sad: how they feel, held for the look of it
        if (w[0] == "face") { _people.Felt[w[1]] = w[2]; return null; }
        // given style 2: how people are drawn, as the picture settings change it
        if (w[0] == "style") { Hearth.People.Style.Step = (int)Num(w[1]); return null; }
        // given post mira 22,-6,1.57 (stood there, turned that way); given post mira 22,-6,0 21,-14 (and walking to there); given post mira (free again)
        if (w[0] == "post")
        {
            if (w.Length < 3) { _people.Posted.Remove(w[1]); return null; }
            Vector2 Spot(string s) { var n = s.Split(','); return new Vector2((float)Num(n[0]), (float)Num(n[1])); }
            var turned = w[2].Split(',');
            _people.Posted[w[1]] = (Spot(w[2]), turned.Length > 2 ? (float)Num(turned[2]) : 0, Spot(w[^1]));
            return null;
        }
        var wrong = await _session.Sim.Ask<string?>((world) =>
        {
            Agent? Who(string id) => world.Agents.FirstOrDefault((a) => a.Id == id);
            var me = world.Agents.First((a) => a.Role == "player");
            switch (w[0])
            {
                // given question none: nobody is asking the played person anything (a housemate may, whenever they like).
                case "question" when w[1] == "none":
                    Life.Ensure(world).Question = null;
                    return null;
                // (Something comes up for the played person now, if it holds: core/Sim/Story/Situations.)
                // (given story none: nothing waits for an answer now. Something may again at the next half hour.)
                case "story" when w[1] == "none":
                {
                    Director.StateOf(world).Open.Clear();
                    return null;
                }
                case "story": return Director.Start(world, w[1], me.Id) ? null : $"{w[1]} does not hold for {me.Id}";
                // Run a conversation beat through live memory, bond and feedback rules.
                case "beat" when Who(w[1]) is { } listener && listener != me &&
                    w[2] is "deep" or "memory" or "joke" or "tease" or "complain" && w[3] is "lands" or "offends":
                    Chatter.Apply(world, me, listener, new TopicOption(w[2], w[2], 1), w[3], true);
                    return null;
                case "question" when Who(w[1]) is { } caller:
                    Life.Ensure(world).Question = new PlayerQuestion
                    {
                        From = caller.Id, To = me.Id, Kind = "favour", Until = Life.Now(world) + 45,
                        Line = $"{Life.First(caller)}: “Can you give me a hand with the washing?”",
                    };
                    return null;
                case "need" when Who(w[1]) is { } who:
                    if (w[2] is "fun" or "hygiene" or "comfort")
                    {
                        var side = (who.Motives ??= new Motives());
                        if (w[2] == "fun") side.Fun = Num(w[3]);
                        else if (w[2] == "hygiene") side.Hygiene = Num(w[3]);
                        else side.Comfort = Num(w[3]);
                    }
                    else who.Needs[w[2]] = Num(w[3]);
                    return null;
                case "purse" or "arrears":
                {
                    var homes = world.Economy!.Households.Select((h) => h.Id != me.HouseholdId ? h : w[0] == "purse" ? h with { Marks = Num(w[1]), Envelopes = Hearth.Core.Economy.Money.Allocate(Num(w[1]), h.BudgetShares) } : h with { Arrears = Num(w[1]) }).ToList();
                    world.Economy = world.Economy with { Households = homes };
                    return null;
                }
                case "at" when Who(w[1]) is { } who:
                {
                    var spot = w[2].Split(',');
                    Actions.StopAction(world, who);
                    (who.X, who.Z, who.Story) = (Num(spot[0]), Num(spot[1]), 0);
                    return null;
                }
                case "walk" when Who(w[1]) is { } who:
                {
                    var to = w[2].Split(',');
                    Actions.StopAction(world, who);
                    var went = Actions.QueueWalk(world, who, Num(to[0]), Num(to[1]));
                    return went.Ok ? null : went.Reason;
                }
                // given look mira adele: made and dressed like another, to see one figure put in the place of another
                case "look" when w.Length > 2 && Who(w[1]) is { } who && Who(w[2]) is { } like:
                    who.Appearance = like.Appearance.Copy();
                    return null;
                case "still" when Who(w[1]) is { } who:
                    Actions.StopAction(world, who);
                    who.Queue = new List<QueuedUse>();
                    who.ThinkAt = Life.Now(world) + 240;
                    return null;
                // given shift ID WORKPLACE: at work there, gone of their own accord.
                case "shift" when Who(w[1]) is { } who && Workplaces.WorkSiteById(w[2]) is { } site:
                    (who.X, who.Z, who.Story) = (site.UseX, site.UseZ, 0);
                    if (who.Life is { } own) own.SelfDirected = true;
                    Shift.BeginShift(who, site.Id, world);
                    return null;
                // given household N: so many live in the played house, the nearest neighbours moved in.
                case "household":
                    foreach (var one in world.Agents.Where((a) => a.HouseholdId != me.HouseholdId).Take(Math.Max(0, (int)Num(w[1]) - world.Agents.Count((a) => a.HouseholdId == me.HouseholdId))).ToList())
                    {
                        foreach (var home in world.Households) home.MemberIds.Remove(one.Id);
                        world.Households.First((home) => home.Id == me.HouseholdId).MemberIds.Add(one.Id);
                        one.HouseholdId = me.HouseholdId;
                    }
                    HudCapture.Invalidate(world);
                    return null;
                case "use" when Who(w[1]) is { } who:
                {
                    var result = Actions.QueueUse(world, who, w[2], w[3]);
                    return result.Ok ? null : result.Reason;
                }
                case "floor" when Who(w[1]) is { } who: Actions.BeginIntent(world, who, new Intent { Type = "sleep", OfferId = Makeshift.FLOOR_ID }); return null;
                case "gone": return world.Objects.RemoveAll((o) => o.Id == w[1]) > 0 ? null : "no such piece";
                case "guest" when Who(w[1]) is { } who:
                {
                    if (Hearth.Core.Sim.Layout.StructureById(me.HomeChunkId) is not { } house) return "no house";
                    Actions.StopAction(world, who);
                    var north = Steps.DoorFacesNorth(house);
                    (who.X, who.Z, who.Story) = (house.DoorX!.Value, north ? house.MaxZ + 1.2 : house.MinZ - 1.2, 0);
                    world.Visits.Add(new Visit { GuestId = who.Id, HostHouseholdId = me.HouseholdId, Since = Life.Now(world) });
                    return null;
                }
                // given fond mira soren hold hands: asked to a fond talk till it is one that goes with that touch (which one is a throw of the dice)
                case "fond" when Who(w[1]) is { } who:
                    for (var i = 0; i < 24; i++)
                    {
                        world.Society.Groups.RemoveAll((g) => g.MemberIds.Contains(w[1]) || g.MemberIds.Contains(w[2]));
                        var said = Actions.OfferSocial(world, who, w[2], "fond");
                        if (SocialModel.SharedGroup(world, w[1], w[2]) == null) return said;
                        if (Touches.Of(world, who)?.Kind == string.Join(' ', w[3..])) return null;
                    }
                    return "it never came to that";
                // given offer jonah mira kind: the one makes the other that offer, free of anyone else
                case "offer" when Who(w[1]) is { } who:
                    // (In the one breath: left a frame between, one of them has sometimes set off somewhere.)
                    foreach (var id in new[] { w[1], w[2] }) if (Who(id) is { } one) { Actions.StopAction(world, one); one.Queue = new List<QueuedUse>(); one.ThinkAt = Life.Now(world) + 60; }
                    foreach (var id in new[] { w[1], w[2] })
                        foreach (var group in world.Society.Groups.Where((g) => g.MemberIds.Contains(id)).ToList()) world.Society.Groups.Remove(group);
                    return Actions.OfferSocial(world, who, w[2], w[3]) is var line && SocialModel.SharedGroup(world, w[1], w[2]) != null ? null : line;
                case "mood" when Who(w[1]) is { } who: who.Emotion = new Emotion { Name = w[2], Strength = 0.9 }; return null;
                // given begun ID: what waited first on their list has begun, and is off it
                case "begun" when Who(w[1]) is { Queue.Count: > 0 } who: who.Queue = who.Queue.Skip(1).ToList(); return null;
                // given affinity ID AMOUNT: where they stand in the list of people
                case "affinity":
                    Relationships.ShiftAffinity(world, me.Id, w[1], Num(w[2]) - Relationships.AffinityBetween(world, me.Id, w[1]));
                    return null;
                case "bond": SocialModel.Nudge(world, me.Id, w[1], ("friendship", Num(w[2]))); return null;
                case "insult" when Who(w[1]) is { } speaker:
                    Life.OnAccepted(world, speaker, me, "insult");
                    return null;
                // given wedding adele jonah: the played person, their intended, and a guest.
                case "wedding" when Who(w[1]) is { } partner && Who(w[2]) is { } guest:
                {
                    if (!LifeStages.RomanceFits(world, me, partner) || guest == me || guest == partner) return "invalid wedding party";
                    Life.Ensure(world);
                    Life.Couple(world, me, partner, "partners");
                    foreach (var (from, to) in new[] { (me, partner), (partner, me) })
                        SocialModel.Nudge(world, from.Id, to.Id, ("friendship", 80), ("familiarity", 80), ("attraction", 60), ("trust", 60));
                    var pair = Life.BondOf(world, me.Id, partner.Id)!;
                    pair.Union = "engaged";
                    world.Clock.Minute = 1080;
                    var item = Happenings.HostGathering(world, me.Id, "wedding", "Wedding", world.Clock.Day, 1080, 1260,
                        "cinder-green", new[] { partner.Id, guest.Id });
                    if (item == null) return "already hosting";
                    pair.MeetingId = item.Id;
                    Happenings.Advance(world);
                    foreach (var (person, dx, dz) in new[] { (me, -0.6, 0.0), (partner, 0.6, 0.0), (guest, 0.0, 1.8) })
                    {
                        Actions.CancelAction(world, person);
                        (person.X, person.Z, person.Story) = (item.X + dx, item.Z + dz, 0);
                        Channels.Place(Channels.EnsureChannels(person), new Hearth.Core.Sim.Action { Type = "linger", EventId = item.Id, Remaining = 30, Label = item.Title });
                        Channels.Mirror(person);
                    }
                    return null;
                }
                // given couple mira soren; given child mira soren 8 pia (their age and name: under five they are in the cot)
                case "couple":
                {
                    var (one, two) = (world.Agents.First((a) => a.Id == w[1]), world.Agents.First((a) => a.Id == w[2]));
                    if (!LifeStages.RomanceFits(world, one, two)) return "those two are no couple";
                    if (one.HouseholdId != two.HouseholdId) Life.Relocate(world, two, one.HouseholdId);
                    Life.Couple(world, one, two, "living");
                    // (With the feelings of a pair, or they part within the hour.)
                    foreach (var (from, to) in new[] { (w[1], w[2]), (w[2], w[1]) }) SocialModel.Nudge(world, from, to, ("friendship", 70), ("familiarity", 70), ("trust", 60), ("attraction", 60), ("resentment", -100));
                    Family.Pair(world, w[1], w[2]);
                    return null;
                }
                // given autonomy ID full|low|off; given meeting ID: the played person and they are seeing each other, and meet on the Green tonight at six
                case "autonomy" when Who(w[1]) is { } who: return Autonomy.Set(world, who, w[2]) || Autonomy.LevelOf(who) == w[2] ? null : "no such level";
                case "meeting" when Who(w[1]) is { } other && LifeStages.RomanceFits(world, other, me):
                    Life.Couple(world, me, other, "dating");
                    Life.BondOf(world, me.Id, other.Id)!.MeetingId = Happenings.HostGathering(world, other.Id, "plan_date",
                        $"Date with {Life.First(other)}", world.Clock.Day, 1080, 1260, "cinder-green", [me.Id])?.Id;
                    return null;
                // given vows mira soren ellis,wren,...: those two at their wedding here and now, the others stood round them; then: given wed mira soren
                case "vows" when Who(w[1]) is { } one && Who(w[2]) is { } two:
                {
                    if (!LifeStages.RomanceFits(world, one, two)) return "those two are no couple";
                    var guests = w[3].Split(',').Select(Who).OfType<Agent>().ToList();
                    if (Happenings.HostGathering(world, one.Id, "wedding", "Wedding", world.Clock.Day, Math.Floor(world.Clock.Minute), world.Clock.Minute + 120, "cinder-green", guests.Select((g) => g.Id).Append(two.Id)) is not { } party) return "already hosting";
                    Life.Couple(world, one, two, "partners");
                    var bond = Life.BondOf(world, one.Id, two.Id)!;
                    (bond.Union, bond.MeetingId) = ("engaged", party.Id);
                    Happenings.Advance(world);
                    var all = new[] { one, two }.Concat(guests).ToList();
                    for (var i = 0; i < all.Count; i++)
                    {
                        var (who, turn) = (all[i], (i - 2) * Math.PI / Math.Max(1, guests.Count - 1) + Math.PI);
                        Actions.CancelAction(world, who);
                        who.Queue = new List<QueuedUse>();
                        world.Society.Groups.RemoveAll((g) => g.MemberIds.Contains(who.Id));
                        (who.X, who.Z, who.Story) = i < 2 ? (party.X + (i == 0 ? -0.55 : 0.55), party.Z, 0) : (party.X + 1.7 * Math.Cos(turn), party.Z + 1.7 * Math.Sin(turn), 0);
                        Channels.Place(Channels.EnsureChannels(who), new Hearth.Core.Sim.Action { Type = "linger", EventId = party.Id, Remaining = 90, Label = party.Title });
                        Channels.Mirror(who);
                        (who.ThinkAt, who.SocialCooldown) = (Life.Now(world) + 240, 240);
                    }
                    return null;
                }
                case "wed":
                    Life.BondOf(world, w[1], w[2])!.Union = "married";
                    Reactions.Stage(world, "married", world.Agents.First((a) => a.Id == w[1]), world.Agents.First((a) => a.Id == w[2]));
                    return null;
                case "child": return Expect.Give(world, w[1], w[2], Num(w[3]), w.Length > 4 ? char.ToUpperInvariant(w[4][0]) + w[4][1..] : null, w.Length > 5 ? w[5] == "girl" ? "feminine" : "masculine" : null) != null ? null : "no child came";
                // given repaint shower oak: a piece of the house drawn anew; given beside shower home/plant-floor 0,1.1: something new next to it (its own way round)
                case "repaint" or "beside":
                {
                    foreach (var (key, house) in world.Buildings)
                    {
                        if (house.Furniture.LastOrDefault((p) => p.Builtin == w[1] || p.Id.StartsWith(w[1], StringComparison.Ordinal)) is not { } piece) continue;
                        if (w[0] == "repaint") world.Buildings[key] = house with { Furniture = house.Furniture.Select((p) => p == piece ? p with { Finish = w[2] } : p).ToList() };
                        else
                        {
                            var off = w[3].Split(',').Select(Num).ToArray(); double sin = Math.Sin(piece.Rotation), cos = Math.Cos(piece.Rotation);
                            world.Buildings[key] = house with { Furniture = [.. house.Furniture, new Hearth.Core.Building.FurniturePiece { Id = $"given-{house.Furniture.Count}", Kind = "prop", Catalog = w[2], Story = piece.Story, Footprint = new(0.4, 0.4),
                                Position = new(piece.Position.X + cos * off[0] + sin * off[1], piece.Position.Z - sin * off[0] + cos * off[1]) }] };
                        }
                        world.BuildRevision += 1;
                        BuildLife.PublishHousehold(world);
                        return null;
                    }
                    return $"no such piece; there are {string.Join(" ", world.Buildings.Values.SelectMany((h) => h.Furniture).Select((p) => p.Id))}";
                }
                // given hungry otto: awake and ready for a feed, the other little ones content
                case "hungry":
                    foreach (var infant in Family.StateOf(world).Infants)
                        (infant.Asleep, infant.Fed, infant.Comfort, infant.Clean, infant.Rest) = (false, infant.Id == w[1] ? 22 : 90, 85, 90, 90);
                    return null;
                // Start a real cot use before another adult can take the job.
                case "feeding" when Who(w[1]) is { } carer && Care.CotOf(world, carer.HouseholdId) is { } cot:
                {
                    if (ObjectActions.UsedBy(world, cot.Id, carer.Id) is { } other) Actions.CancelAction(world, other);
                    Actions.CancelAction(world, carer);
                    (carer.X, carer.Z, carer.Story) = (cot.UseX, cot.UseZ, cot.Story ?? 0);
                    var order = Actions.QueueUse(world, carer, cot.Id, "baby-feed");
                    if (!order.Ok) return order.Reason;
                    for (int i = 0; i < 60; i++)
                    {
                        Actions.ProgressAction(world, carer, 0.1, 0.1);
                        if (carer.Action is { Label: Care.FEED, Stage: "hold" }) return null;
                    }
                    return "The feed did not start";
                }
                // given rung 1 (they rise that far where they work); given skill painting 3; given broken ash-sink; given asked late; given good painting 0.7
                case "rung":
                    while (Life.JobStep(world, me.Id) < Num(w[1])) if (!Life.Promote(world, me)) return "no higher post";
                    return null;
                case "skill":
                    me.Skills = (me.Skills ?? new()).Where((s) => s.Id != w[1]).Append(new Skill { Id = w[1], Part = Skills.PART, Tick = Num(w[2]) * 20 }).ToList();
                    return null;
                case "broken":
                    ((world.Life ??= Life.Ensure(world)).Works ??= new WorksState()).Broken[w[1]] = Math.Floor(world.Clock.Day);
                    return null;
                case "asked":
                {
                    // (given asked late mira: somebody else of the household.)
                    var whose = w.Length > 2 ? Who(w[2]) : me;
                    if (whose == null || Careers.JobOf(world, whose.Id) is not { } job) return "no job";
                    var book = whose.Life!.Work ??= new WorkBook();
                    (book.At, book.Day, book.Ask, book.AskUntil) = (job.CareerId, Math.Floor(world.Clock.Day), w[1], Life.Now(world) + 120);
                    return null;
                }
                case "good":
                    ((world.Life ??= Life.Ensure(world)).Works ??= new WorksState()).Made.Add(new Made { Id = "given-" + w[1], Kind = w[1], Label = $"A {w[1]}", By = me.Id, Quality = Num(w[2]), Day = Math.Floor(world.Clock.Day) });
                    return null;
                case "unseen": if (world.Life is { } life) life.Glances = null; return null;
                case "sore": SocialModel.Nudge(world, w[1], w[2], ("resentment", Num(w[3]))); return null;
                case "hour":
                    // (Never back: the lane remembers when people met.)
                    if (Num(w[1]) * 60 < world.Clock.Minute) world.Clock.Day += 1;
                    world.Clock.Minute = Num(w[1]) * 60;
                    return null;
            }
            return "cannot set that up";
        });
        await Frames(2);
        return wrong;
    }

    // ---- What should be so --------------------------------------------------------------------------

    /// <summary>
    /// <c>guide STEP</c> done · <c>guide gone</c> · <c>goal KEY</c> (or none, any) of the played person · <c>ready NAME</c> or <c>grey NAME</c>, a button that can be pressed or not just now · <c>open NAME</c>, a
    /// node of that name showing · <c>text TEXT</c> readable somewhere · <c>alert PREFIX</c> · <c>pop ID</c>, a line over that
    /// person's head · <c>card NAME</c>, the card's title · <c>near ID</c>, the camera on that person · <c>doing ID WHAT</c>
    /// (a verb, clip or piece; nothing) · <c>listed WHAT</c> in the action list · <c>pace N</c> · <c>build on|off</c> ·
    /// <c>built KIND [N]</c>, pieces of this kind the house holds that were put there (in build mode, and back in play) · <c>piece ID</c>, a piece of the
    /// sim by the start of its id · <c>begun</c>, the last day opened had all it needs when it was shown (<see cref="Hearth.Menu.Readiness"/>) · <c>saved</c>, the latest quick save finished · <c>upstairs ID</c> · <c>hour H</c>, the clock past it today · <c>playing ID</c> · <c>picture ID</c>, their portrait is made · <c>reaction A B</c>, A just did something on seeing B · <c>clear A B</c>, two showing nodes that do not overlap · <c>reach</c>, every button showing can be got to from the focus by the four directions · <c>focus NAME</c>, the focus is on that part.
    /// </summary>
    string? Holds(string what)
    {
        var w = what.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var arg = w.Length > 1 ? w[1] : "";
        var state = _hud.State;
        // (On the title screen there is no HUD, only things to see.)
        if (w[0] == "open") return Named(arg) != null ? null : "it is not showing";
        if (w[0] is "ready" or "grey") return Named(arg) is not BaseButton one ? "it is not showing" : one.Disabled == (w[0] == "grey") ? null : one.Disabled ? "it is greyed out" : "it is not greyed out";
        if (w[0] == "focus") return GetViewport().GuiGetFocusOwner() is { } on ? Path(on).Contains(arg, StringComparison.OrdinalIgnoreCase) || TextOf(on).Contains(arg, StringComparison.OrdinalIgnoreCase) ? null : $"it is on {Path(on)}" : "nothing has the focus";
        if (w[0] == "text") return Controls(GetTree().Root).Any((c) => Clear(c) && TextOf(c).Contains(arg, StringComparison.OrdinalIgnoreCase)) ? null : "it is not there";
        if (state == null) return "the HUD has nothing yet";
        switch (w[0])
        {
            case "question": return state.Question?.From == arg ? null : "no pending question from them";
            case "guide" when arg == "gone": return state.Guide == null ? null : "it is there";
            case "guide":
                if (state.Guide == null) return "there is no guide";
                return state.Guide.Steps.Exists((s) => s.Step.Id == arg && s.Done) ? null : $"done: {string.Join(", ", state.Guide.Steps.Where((s) => s.Done).Select((s) => s.Step.Id))}";
            case "goal":
            {
                var key = state.Aims.FirstOrDefault((a) => a.AgentId == state.AgentId)?.Key ?? "";
                return (arg == "any" ? key.Length > 0 : arg == "none" ? key.Length == 0 : key == arg) ? null : $"it is \"{key}\"";
            }
            case "purse": return state.Marks == Num(arg) ? null : $"it is {state.Marks}";
            case "alert": return state.Alerts.Exists((a) => a.Id.StartsWith(arg, StringComparison.Ordinal)) ? null : $"alerts: {string.Join(", ", state.Alerts.Select((a) => a.Id))}";
            case "pop": return _hud.pops.Over(arg) is { } said ? Said($"over {arg}: {said}") : _hud.pops.Missing(arg);
            case "reach": return Unreached();
            case "ring": return _hud.card.Misplaced(arg);
            // above jonah adele: in the list of people
            case "above" when arg.Split(' ') is [var upper, var lower]:
            {
                var order = Controls(GetTree().Root).Where((c) => c.Name.ToString().StartsWith("Person_", StringComparison.Ordinal) && c.IsVisibleInTree()).OrderBy((c) => c.GlobalPosition.Y).Select((c) => c.Name.ToString()["Person_".Length..]).ToList();
                return order.IndexOf(upper) is >= 0 and var one && one < order.IndexOf(lower) ? null : $"the order is {string.Join(", ", order)}";
            }
            // under purse 380; waiting: a button is held and the HUD has not painted what came since; painted: it has
            case "under": return state.Marks < Num(arg["purse ".Length..]) ? null : $"it is {state.Marks}";
            case "waiting": return !Hearth.Hud.Glass.KitButton.Held ? "no button is held" : state.Stamp < (_hud.Session?.State?.Stamp ?? 0) ? null : "nothing has come since";
            case "painted": return Hearth.Hud.Glass.KitButton.Held ? "a button is held" : state.Stamp >= (_hud.Session?.State?.Stamp ?? 0) ? null : "it stands still";
            case "card": return state.Card != null && _hud.card.Root.Visible && state.Card.Title.Contains(arg, StringComparison.OrdinalIgnoreCase) ? null : $"the card is {(state.Card is { } up ? $"\"{up.Title}\", of {up.Target}" : "shut")}";
            case "picture": return Hearth.Hud.Glass.Faces.Source?.Of(arg) != null ? null : "no picture of them yet";
            case "portrait": return Hearth.Hud.Glass.Faces.Source is not FaceStudio studio ? "no pictures here" : studio.FaultOf(arg);
            case "near":
            {
                if (_session.Agent(arg) is not { } who) return "nobody of that name";
                var gap = new Vector2(_camera.Focus.X - (float)who.X, _camera.Focus.Z - (float)who.Z).Length();
                return gap < 3 ? null : $"{gap:0.0} m away";
            }
            case "reaction":
            {
                var pair = arg.Split(' ');
                return _session.Agent(pair[0]) is { ReactKind: { } kind } who && who.ReactTarget == pair[1] ? Said($"{pair[0]} to {pair[1]}: {kind}") : "none yet";
            }
            case "doing":
            {
                var part = arg.Split(' ', 2);
                if (_session.Agent(part[0]) is not { } who) return "nobody of that name";
                var doing = new[] { who.Action, who.Verb, who.Clip, who.ObjectId }.Where((d) => !string.IsNullOrEmpty(d)).ToList();
                return (part[1] == "nothing" ? who.Action is null or "" or "idle" : doing.Any((d) => d == part[1] || (part[1].StartsWith("raised-") && d!.StartsWith(part[1], StringComparison.Ordinal)))) ? null : $"{string.Join("/", doing)}";
            }
            // expect drawn mira 2 [read]: the figure in the world was cut at that step of the style (and read back from the disk, not cut again)
            case "drawn":
            {
                var ask = arg.Split(' ');
                if (_people.Of(ask[0]) is not { } body) return "nobody of that name is drawn";
                if (body.DrawnAs != (int)Num(ask[1])) return $"they are drawn as {body.DrawnAs}";
                return ask.Length < 3 || body.Figure.Origin != Hearth.People.Origin.Cut ? null : "it was cut again";
            }
            // expect touch mira kiss: the two bodies are at it now (drawn, not only so in the sim)
            case "touch":
            {
                var pair = arg.Split(' ', 2);
                var now = _people.Of(pair[0])?.Puppet.Touch?.Act.Id;
                return now == (pair.Length > 1 ? pair[1] : null) ? null : $"it is {now ?? "none"} (the sim: {_session.Agent(pair[0])?.Touch?.ToString() ?? "no touch"}, {_session.Agent(pair[0])?.TalkTone ?? "no talk"}, {_session.Agent(pair[0])?.Action})";
            }
            case "holding":
            {
                var part = arg.Split(' ', 2);
                return _session.Agent(part[0]) is { } who && who.Held == part[1] ? null : "nothing of the kind in hand";
            }
            case "listed": return state.Queue.Exists((q) => q.Label.Contains(arg, StringComparison.OrdinalIgnoreCase) || q.Place.Contains(arg, StringComparison.OrdinalIgnoreCase)) ? null : $"list: {string.Join(", ", state.Queue.Select((q) => q.Label))}";
            case "named": return _hud.Named == arg ? null : $"the pointer names {(_hud.Named.Length > 0 ? _hud.Named : "nobody")}";
            case "bound": return state.Bound == arg ? null : $"they are bound by \"{state.Bound}\"";
            case "begun": return GetParent<Main>().Ready is var ready && ready.Took == 0 ? "no day was waited for" : ready.Lacked == "" ? null : $"it was shown without {ready.Lacked}";
            case "held": return _hud.Held ? null : "time runs";
            case "warm": return _hud.Warmed ? null : "the letters are still being cut";
            case "camera": return _camera.TargetDistance <= Num(arg) ? null : $"it is {_camera.TargetDistance:0.0} off";
            case "pace": return state.Pace == (int)Num(arg) ? null : $"it is {state.Pace}";
            case "build": return _build.Build.Active == (arg == "on") ? null : _build.Active
                ? $"it is open; it says: {_build.Build.Said}" : "it is shut";
            case "angle": return Math.Abs(_build.Build.AngleNow - Num(arg)) < 0.2 ? null : $"it stands at {_build.Build.AngleNow}";
            case "built":
            {
                var ask = arg.Split(' ');
                var here = _build.Build.Active
                    ? _build.Build.Session.Model.Furniture.Count((piece) => piece.Builtin == null && (piece.Kind == ask[0] || Hearth.Core.Building.Catalog.EntryOf(piece)?.Use == ask[0]))
                    : _session.Snapshot.Objects.Count((o) => o.Id.StartsWith("raised-", StringComparison.Ordinal) && (o.Kind == ask[0] || o.Fixture == ask[0]));
                if (here == (ask.Length > 1 ? (int)Num(ask[1]) : 1)) return null;
                var shown = string.Join("; ", Controls(GetTree().Root).Where((c) => c.Name == "Toasts").SelectMany(Controls).OfType<Label>().Select((l) => l.Text));
                var put = _build.Build.Active ? _build.Build.Session.Model.Furniture.Where((piece) => piece.Builtin == null).Select((piece) => $"{piece.Kind} {piece.Id}")
                    : _session.Snapshot.Objects.Where((o) => o.Id.StartsWith("raised-", StringComparison.Ordinal)).Select((o) => $"{o.Kind} {o.Id}");
                return $"there are {here}; put down: {string.Join(", ", put)}{(shown == "" ? "" : $"; it says: {shown}")}";
            }
            case "piece": return _session.Snapshot.Objects.Exists((o) => o.Id.StartsWith(arg, StringComparison.Ordinal)) ? null : "no such piece";
            case "saved": return _session.QuickSaveFinished ? null : "the quick save has not finished successfully";
            case "mist": return Air.VolumetricFogEnabled ? null : "there is no lit mist";
            case "upstairs": return _session.Agent(arg) is { Story: > 0 } ? null : "they are on the ground floor";
            case "hour": return _session.Snapshot.Minute >= Num(arg) * 60 ? null : $"it is {_session.Snapshot.Minute / 60:0.0}";
            case "playing": return _session.ControlledId == arg ? null : $"playing {_session.ControlledId}";
            case "clear":
            {
                var pair = arg.Split(' ');
                if (Named(pair[0]) is not { } a || Named(pair[1]) is not { } b) return "one is not showing";
                Rect2 Box(Control c) => c.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, c.Size);
                return Box(a).Intersects(Box(b)) ? $"{Box(a)} meets {Box(b)}" : null;
            }
        }
        return "no such check";
    }

    static string? Said(string line)
    {
        GD.Print($"  {line}");
        return null;
    }

    Control? Named(string name) => Controls(GetTree().Root).FirstOrDefault((c) => c.Name == name && Clear(c));
}
