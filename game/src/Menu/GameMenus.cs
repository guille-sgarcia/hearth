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
        /// <summary>The neighbourhood board, once there is one.</summary>
        public required Func<CanvasLayer?> Board { get; init; }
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
    bool opening, onTitle, leaving;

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

    public override void _Ready()
    {
        Session.ViewCommand += Asked;
        Session.Picture = Thumb;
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
        Callable.From(on.Camera.Snap).CallDeferred();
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
    }

    /// <summary>A day was put in: leave the menu and play it.</summary>
    void Enter()
    {
        menu.Shut();
        // (What was said over people belongs to the day that was left.)
        on.Hud.pops.Wipe();
        Rest(false);
        if (onTitle) (on.Camera.Yaw, on.Camera.Pitch, on.Camera.TargetDistance) = view;
        onTitle = false;
        on.Camera.Cinematic = false;
        on.Look(null);
        Callable.From(on.Camera.Snap).CallDeferred();
        Session.Sim.Pace = 1;
        Session.CaptureHud();
        clock.Restart();
    }

    /// <summary>Play's input, HUD and board stop and hide while a menu is up.</summary>
    void Rest(bool rest)
    {
        if (rest == resting.Count > 0) return;
        on.Hud.Muted = rest;
        if (rest)
        {
            foreach (var node in new Node?[] { on.Input, on.Hud, on.Board(), on.Build })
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

    public async Task<string?> Load(string id)
    {
        // (What it has to say, an older save opened for a damaged one, waits for the HUD to be there.)
        var said = new List<string>();
        if (await Session.OpenSlot(id, said.Add) is { } wrong) return wrong;
        Enter();
        foreach (var line in said) Session.Say(line);
        return null;
    }

    public async Task<string?> Save(string id, string title)
    {
        var wrong = await Session.SaveTo(id, title, picture);
        if (wrong == null) clock.Restart();
        return wrong;
    }

    // (The classic lane is the one this run was started on, unless it was asked for another.)
    double SeedOf(string lane, double seed) => lane == NewGames.CLASSIC ? on.Seed : seed;

    public Task<List<StartHome>> Homes(string lane, double seed) => Task.Run(() => NewGames.Homes(NewGames.Lane(lane, SeedOf(lane, seed))));

    public Task<List<StartHouse>> Houses(string lane, double seed) => Task.Run(() => NewGames.Houses(NewGames.Lane(lane, SeedOf(lane, seed))));

    public async Task<string?> Begin(NewGame game, bool makeOver)
    {
        var chance = Random.Shared.NextDouble();
        if (game.Own?.Problem() is { } wrong) return wrong;
        var world = await Task.Run(() => NewGames.Begin(game with { Seed = SeedOf(game.Lane, game.Seed) }, chance));
        var agentId = world.Agents.Find((agent) => agent.Role == "player")!.Id;
        await Session.Replace(world);
        Enter();
        if (!makeOver) return null;
        // (The creator opens on whoever is played: the new day's snapshot must be here first.)
        for (var i = 0; i < 600 && Session.ControlledId != agentId; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CreatorMode.Open(GetTree().CurrentScene ?? GetParent(), Session, on.Hud);
        return null;
    }

    public async Task<string?> Leave(bool quit, bool save)
    {
        if (save && !onTitle && await Session.SaveTo(Slots.NextAuto(), "", picture) is { } wrong) return wrong;
        if (quit)
        {
            leaving = true;
            GetTree().Quit();
        }
        else Title();
        return null;
    }

    public void PictureChanged(PictureSettings settings) => on.Picture(settings);

    // ---- The autosave

    double Every => on.AutosaveSeconds is { } seconds ? seconds / 60 : Prefs.Now.AutosaveMinutes;

    public override void _Process(double delta)
    {
        if (!clock.Tick(delta, !menu.Active && !opening && !Elsewhere && Session.Sim.Pace > 0 && Session.Snapshot.TimeScale > 0 && Session.Sim.Failure == null, Every)) return;
        Autosave();
    }

    async void Autosave()
    {
        var wrong = await Session.SaveTo(Slots.NextAuto(), "", Thumb());
        Session.Say(wrong == null ? "Autosaved" : $"The autosave failed: {wrong}");
    }

    /// <summary>The window is shut in the middle of a day: that day is kept too. (The session's end waits for it.)</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest || on == null || leaving || onTitle || Every <= 0) return;
        leaving = true;
        _ = Session.SaveTo(Slots.NextAuto(), "", Thumb());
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
