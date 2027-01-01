using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Creator;
using Hearth.Hud;
using Hearth.Play;
using Hearth.View;

namespace Hearth.Menu;

/// <summary>
/// The menus on the running game: the title screen over the living lane, the pause menu (Escape, the HUD's Menu button
/// or a gamepad's Start), and the autosave. It opens and writes days through <see cref="PlaySession"/>, and rests play's
/// input and HUD while a menu is up.
/// </summary>
public sealed partial class GameMenus : Node, IMenuHost
{
    /// <summary>What it needs of <c>Main</c>.</summary>
    public sealed class Hooks
    {
        public required PlaySession Session { get; init; }
        public required GameHud Hud { get; init; }
        public required PlayBuild Build { get; init; }
        public required PlayInput Input { get; init; }
        public required OrbitCamera Camera { get; init; }
        /// <summary>Look at a place; null follows the played person.</summary>
        public required Action<Vector3?> Look { get; init; }
        public required Action<PictureSettings> Picture { get; init; }
        /// <summary>The lane a new game begins on.</summary>
        public double Seed { get; init; } = 7;
        /// <summary>Real seconds between autosaves instead of the player's setting (a check's); 0: never. Null: the setting.</summary>
        public double? AutosaveSeconds { get; init; }
    }

    // Down the lane from its open end, over the roofs.
    static readonly Vector3 TITLE_AT = new(4, 1.5f, 3);
    const float TitleYaw = -0.75f, TitlePitch = 0.3f, TitleDistance = 27;
    const int ThumbWide = 320, ThumbHigh = 180;

    readonly Hooks on = null!;
    readonly MenuLayer menu = null!;
    readonly AutosaveClock clock = new();
    readonly List<(Node Node, ProcessModeEnum Mode, bool Visible)> resting = new();
    (float Yaw, float Pitch, float Distance) view;
    double pace = 1;
    byte[]? picture;
    bool opening, onTitle, leaving, closing;

    public GameMenus() { }
    public GameMenus(Hooks hooks)
    {
        on = hooks;
        Name = "Menus";
        ProcessMode = ProcessModeEnum.Always;
        menu = new MenuLayer(this);
        AddChild(new Hints());
        AddChild(menu);
    }

    PlaySession Session => on.Session;
    public SaveSlots Slots => Session.Slots;
    public SaveCard? Day { get; private set; }
    bool Elsewhere => on.Build.Active || CreatorMode.IsOpen;
    /// <summary>A menu is up in the middle of a day, which stands still behind it.</summary>
    public bool Paused => menu.Active && !onTitle;

    public override void _Ready()
    {
        Session.ViewCommand += Asked;
        Session.Picture = Thumb;
        Session.OtherGame = OtherGame;
        // (The window's own button takes the menu's way out: CloseAsked.)
        GetTree().AutoAcceptQuit = false;
        LogOff.Save = SaveNow;
    }

    public override void _ExitTree() => Session.ViewCommand -= Asked;

    void Asked(HudCommand command)
    {
        if (command is HudCommand.Menu) Pause();
    }

    // ---- The title and the pause

    public void Title()
    {
        if (!onTitle) view = (on.Camera.Yaw, on.Camera.Pitch, on.Camera.TargetDistance);
        onTitle = true;
        Day = null;
        Rest(true);
        on.Look(TITLE_AT);
        (on.Camera.Yaw, on.Camera.Pitch, on.Camera.TargetDistance) = (TitleYaw, TitlePitch, TitleDistance);
        on.Camera.Cinematic = !Prefs.Now.ReducedMotion;
        HudParts.Later(on.Camera, on.Camera.Snap);
        // (The street goes on behind it; nothing of that day is kept.)
        Session.Sim.Pace = 1;
        menu.OpenTitle();
    }

    /// <summary>Hold the day and open the pause menu.</summary>
    public async void Pause()
    {
        if (opening || menu.Active || Elsewhere) return;
        opening = true;
        pace = Session.Sim.Pace;
        Session.Sim.Pace = 0;
        on.Hud.ClosePopups();
        Rest(true);
        // (The picture for a save: the street without the HUD, once it has been drawn so.)
        for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree()) return;
        picture = Thumb();
        try { Day = await Session.Sim.Ask((world) => SaveSlots.Describe(world)); }
        catch (Exception) { Day = null; }
        opening = false;
        menu.OpenPause();
    }

    public void Resume()
    {
        if (!menu.Active || onTitle) return;
        menu.Shut();
        Rest(false);
        Session.Sim.Pace = pace > 0 ? pace : 1;
        SayRest();
    }

    /// <summary>A day was put in: leave the menu and play it.</summary>
    void Enter()
    {
        StillOpening.Entered();
        Hearth.View.ShaderKeep.Moment();
        menu.Shut();
        News = null;
        // (What was said over people belongs to the day that was left.)
        on.Hud.pops.Wipe();
        Rest(false);
        if (onTitle) (on.Camera.Yaw, on.Camera.Pitch, on.Camera.TargetDistance) = view;
        onTitle = false;
        on.Camera.Cinematic = false;
        on.Look(null);
        HudParts.Later(on.Camera, on.Camera.Snap);
        Session.Sim.Pace = 1;
        Session.CaptureHud();
        clock.Restart();
        SayRest();
    }

    /// <summary>Play's input, HUD stop and hide while a menu is up.</summary>
    void Rest(bool rest)
    {
        if (rest == resting.Count > 0) return;
        on.Hud.Muted = rest;
        if (rest)
        {
            foreach (var node in new Node?[] { on.Input, on.Hud, on.Build })
            {
                if (node == null) continue;
                resting.Add((node, node.ProcessMode, node is not CanvasLayer layer || layer.Visible));
                node.ProcessMode = ProcessModeEnum.Disabled;
                if (node is CanvasLayer canvas) canvas.Visible = false;
            }
            return;
        }
        foreach (var (node, mode, visible) in resting)
        {
            if (!IsInstanceValid(node)) continue;
            node.ProcessMode = mode;
            if (node is CanvasLayer canvas) canvas.Visible = visible;
        }
        resting.Clear();
    }

    /// <summary>Escape: first the HUD lets go of the keyboard, then the pause menu opens. (An open pop-up took it before this.)</summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (menu.Active || opening || Elsewhere) return;
        var escape = e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape };
        if (!escape && e is not InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }) return;
        if (escape && GetViewport().GuiGetFocusOwner() is { } held) held.ReleaseFocus();
        else Pause();
        GetViewport().SetInputAsHandled();
    }

    // ---- The menu's asks (IMenuHost)

    public async Task<string?> Load(SaveSlot slot)
    {
        // (What it has to say, an older save opened for a damaged one, waits for the HUD to be there.)
        var said = new List<string>();
        if (await Session.OpenSlot(slot, said.Add) is { } wrong) return wrong;
        Enter();
        foreach (var line in said) Session.Say(line);
        return null;
    }

    public async Task<string?> Save(string id, string title, SaveSlot? over = null)
    {
        var wrong = await Session.SaveTo(id, title, picture, over);
        if (wrong == null) clock.Restart();
        return wrong;
    }

    public Task<List<StartHome>> Homes() => Task.Run(() => NewGames.Homes(Worlds.CreateLane(on.Seed)));

    public async Task<string?> Begin(string householdId, string agentId, bool makeOver)
    {
        var chance = Random.Shared.NextDouble();
        var world = await Task.Run(() => NewGames.Begin(on.Seed, householdId, agentId, chance));
        GD.Print("Opened: a new game");
        await Session.Replace(world);
        Enter();
        if (!makeOver) return null;
        // (The creator opens on whoever is played: the new day's snapshot must be here first.)
        for (var i = 0; i < 600 && Session.ControlledId != agentId; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CreatorMode.Open(GetTree().CurrentScene ?? GetParent(), Session, on.Hud);
        return null;
    }

    public string? News { get; private set; }
    /// <summary>Waits for the HUD to be back.</summary>
    readonly List<string> unsaid = new();

    void SayRest()
    {
        foreach (var line in unsaid) Session.Say(line);
        unsaid.Clear();
    }

    /// <summary>Tell the player something that matters: on the title screen while that is up (the HUD, where notices go, is hidden behind it), and as a notice in play.</summary>
    public void Tell(string line)
    {
        if (onTitle)
        {
            News = News == null ? line : $"{News}\n{line}";
            menu.Fresh();
        }
        else if (opening || menu.Active) unsaid.Add(line);
        else Session.Say(line);
    }

    /// <summary>Try the graphics card again, behind the menu.</summary>
    public void TestPicture(System.Action<string> said)
    {
        if (FirstPicture.Running) { said("Your graphics are being tested already."); return; }
        AddChild(new FirstPicture(PictureSettings.Load(), () => true, on.Picture, said));
    }

    public Task<bool> Farewell(bool save, System.Action saving, Func<string?, Task<Parting>> ask) =>
        Session.Saves.Leave(save && !onTitle ? () => Session.Autosave(picture) : Written, saving, ask);

    async Task<string?> Written()
    {
        await Session.Saves.Idle;
        return null;
    }

    public void Leave(bool quit)
    {
        if (!quit) { Title(); return; }
        leaving = true;
        GetTree().Quit();
    }

    /// <summary>The window's button (or the system's own Quit): the menu's way out, wherever the player is.</summary>
    void CloseAsked()
    {
        if (leaving) return;
        try
        {
            // (In the middle of opening a day: as soon as that is done. A save that takes long is no reason to wait to ask.)
            closing = opening || menu.Busy && !Session.Saves.Busy;
            if (closing) return;
<<<<<<< HEAD
            if (!menu.Busy && !Session.Saves.Busy && StillOpening.Now) { StillOpening.Leave(); return; }
=======
            // (Only from the title: a day opened by --load, --new or --saved is played from its first picture on, whoever is still on the way.)
            if (onTitle && !menu.Busy && !Session.Saves.Busy && StillOpening.Now) { StillOpening.Leave(); return; }
>>>>>>> ship-4c
            if (!menu.Active) Hold();
            menu.Leave(true, always: true);
        }
        catch (Exception error)
        {
            // (A game that cannot ask must still be shut. What is being written is waited for: PlaySession.FinishSaving.)
            GD.PushError($"The way out broke: {error}");
            Leave(true);
        }
    }

    /// <summary>The system wants the game gone and waits only seconds: the day goes into the autosave, nobody is asked, and the game ends.</summary>
    async void LeaveTold()
    {
        leaving = true;
        try
        {
            if (!onTitle)
            {
                Session.Sim.Pace = 0;
                var saving = WayOut.LastSave = Session.Autosave(menu.Active ? picture : Thumb());
                // (One that takes longer is waited for as the scene goes, and what became of it is said there: Main._ExitTree.)
                await Task.WhenAny(saving, Task.Delay(5000));
            }
            GD.Print("Told to end");
        }
        catch (Exception error) { WayOut.LastSave = Task.FromResult<string?>(error.ToString()); }
        GetTree().Quit();
    }

    /// <summary>
    /// The system ends the game as soon as this returns: the same, but stood and waited for. (The save is written by other threads: <see cref="SaveDesk.Finish"/>
    /// waits for it in the same way.) What went wrong, or null.
    /// </summary>
    string? SaveNow(TimeSpan limit)
    {
        // (On its way out already, in the middle of opening a day, or with the street still being put together, where nothing was played and no day runs yet
        // that could answer: then only what is being written matters.)
        if (leaving || opening || StillOpening.Building) return Session.Saves.Idle.Wait(limit) ? null : "it took too long";
        leaving = true;
        GetTree().Quit();
        if (onTitle) return Session.Saves.Idle.Wait(limit) ? null : "it took too long";
        Session.Sim.Pace = 0;
        var saving = WayOut.LastSave = Session.Autosave(menu.Active ? picture : Thumb());
        return saving.Wait(limit) ? saving.Result : "it took too long";
    }

    /// <summary>The day stands still behind a question, over whatever is open (the building tools, the creator).</summary>
    void Hold()
    {
        pace = Session.Sim.Pace;
        Session.Sim.Pace = 0;
        picture = Thumb();
        menu.OpenQuestion();
    }

    Task<bool> OtherGame(SaveSlot slot)
    {
        if (menu.Active || opening) return Task.FromResult(false);
        Hold();
        return menu.AskOtherGame(slot);
    }

    public void PictureChanged(PictureSettings settings) => on.Picture(settings);

    // ---- The autosave

    double Every => on.AutosaveSeconds is { } seconds ? seconds / 60 : Prefs.Now.AutosaveMinutes;

    public override void _Process(double delta)
    {
        if (WayOut.Told)
        {
            if (!leaving && !opening) LeaveTold();
            return;
        }
        if (closing && !opening && !menu.Busy) CloseAsked();
        if (!clock.Tick(delta, !menu.Active && !opening && !Elsewhere && Session.Sim.Pace > 0 && Session.Snapshot.TimeScale > 0 && Session.Sim.Failure == null, Every)) return;
        Autosave();
    }

    async void Autosave()
    {
        var wrong = await Session.Autosave(Thumb());
        Session.Say(wrong == null ? "Autosaved" : $"The autosave failed: {wrong}");
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && on != null) CloseAsked();
    }

    /// <summary>The middle of the picture on screen, small, as a PNG; null without a screen.</summary>
    byte[]? Thumb()
    {
        using var image = GetViewport().GetTexture()?.GetImage();
        if (image == null || image.IsEmpty()) return null;
        var (w, h) = (image.GetWidth(), image.GetHeight());
        var wide = Math.Min((int)(w * 0.62f), (int)(h * 0.62f * ThumbWide / ThumbHigh));
        var high = wide * ThumbHigh / ThumbWide;
        if (wide < 16 || high < 9) return null;
        using var middle = image.GetRegion(new Rect2I((w - wide) / 2, (int)((h - high) * 0.4f), wide, high));
        middle.Resize(ThumbWide, ThumbHigh, Image.Interpolation.Lanczos);
        middle.Convert(Image.Format.Rgb8);
        return middle.SavePngToBuffer();
    }
}
