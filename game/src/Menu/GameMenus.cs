using System;
using System.Collections.Generic;
using System.Linq;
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
        /// <summary>Done when the played person of a day just put in stands there and has their picture: the menu stays over it until then.</summary>
        public Func<Task>? Shown { get; init; }
        /// <summary>How far that is, 0 to 1; null while no day is being opened.</summary>
        public Func<float?>? Share { get; init; }
        /// <summary>The lane a new game begins on.</summary>
        public double Seed { get; init; } = 7;
        /// <summary>Real seconds between autosaves instead of the player's setting (a check's); 0: never. Null: the setting.</summary>
        public double? AutosaveSeconds { get; init; }
        /// <summary>The street behind the title is a saved day's, not a new one's.</summary>
        public bool OfSave { get; init; }
        /// <summary>Called when leaving the title screen so play restores its wall cutaway mode.</summary>
        public System.Action? LeftTitle { get; init; }
    }

    const float TitleHour = 17.55f;
    const float TitlePitch = 0.085f, TitleDistance = 7.8f;
    const int ThumbWide = 320, ThumbHigh = 180;

    readonly Hooks on = null!;
    readonly MenuLayer menu = null!;
    readonly AutosaveClock clock = new();
    /// <summary>What puts the parts at rest as they were.</summary>
    readonly List<System.Action> resting = new();
    (float Yaw, float Pitch, float Distance) view;
    Vector3 _titleBaseFocus = new(7.9f, 1.42f, 0.65f);
    float _titleBaseYaw = -2.18f, _titleBasePitch = TitlePitch, _titleBaseDist = TitleDistance;
    float _titleTime;
    WeatherKind _titleWeather = WeatherKind.Clear;
    string _initialHomeId = "ash";
    string? _stagedHomeId, _stagedLeadId;
    double pace = 1;
    ulong chosen;
    /// <summary>The picture for a save, on its way or there.</summary>
    Task<byte[]?> picture = Task.FromResult<byte[]?>(null);
    bool opening, onTitle, leaving, closing, played;
    /// <summary>A day was put in and nobody has seen it yet: there is nothing of it to save.</summary>
    bool unseen;

    public bool OnTitle => onTitle;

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
    public StoryOptions? Stories => onTitle ? null : Session.State?.Justice?.Options;
    public void ChangeStories(JusticeAction change)
    {
        if (!onTitle && Session.State is { } state)
        {
            Session.Post(new JusticeRequest(state.AgentId, null, change));
            Session.CaptureHud();
        }
    }
    public SaveCard? Day { get; private set; }
    bool Elsewhere => on.Build.Active || CreatorMode.IsOpen;
    /// <summary>A menu is up in the middle of a day, which stands still behind it.</summary>
    public bool Paused => menu.Active && !onTitle;

    public override void _Ready()
    {
        Session.ViewCommand += Asked;
        Session.Picture = Thumb;
        Session.OtherGame = OtherGame;
        Session.OpenCovered = OpenCovered;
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
        _titleTime = 0;
        _stagedHomeId = null;
        _stagedLeadId = null;
        // Preserve a saved rainy or stormy day (with lit windows); otherwise show warm clear late light.
        var hasSave = on.OfSave || played;
        var sky = Session.Snapshot.Sky;
        _titleWeather = hasSave && WeatherLook.TryParse(sky, out var savedSky) && savedSky is WeatherKind.Rain or WeatherKind.Storm
            ? savedSky
            : WeatherKind.Clear;
        _initialHomeId = hasSave && Session.Controlled is { HouseholdId: { Length: > 0 } hh } ? hh : "ash";
        var leadId = hasSave ? Session.ControlledId : null;
        StageHome(_initialHomeId, leadId, snap: true);
        // (The street goes on behind it; nothing of that day is kept.)
        Session.Sim.Pace = 1;
        menu.OpenTitle();
    }

    /// <summary>Drives the staged title street each frame: whole houses, warm late light, gentle camera drift (still under Reduced Motion).</summary>
    public void TickTitle(float dt, LaneState state)
    {
        if (!onTitle) return;
        state.Walls = WallMode.Up;
        state.Player = null;
        state.Hour = TitleHour;
        state.Weather = _titleWeather;
        if (!Prefs.Now.ReducedMotion) _titleTime += dt;
        var drift = Prefs.Now.ReducedMotion ? 0f : Mathf.Sin(_titleTime * 0.08f) * 0.55f;
        var yawDrift = Prefs.Now.ReducedMotion ? 0f : Mathf.Sin(_titleTime * 0.06f) * 0.022f;
        on.Camera.Cinematic = false;
        on.Camera.Focus = _titleBaseFocus + new Vector3(drift, 0, 0);
        on.Camera.Yaw = _titleBaseYaw + yawDrift;
        on.Camera.Pitch = _titleBasePitch;
        on.Camera.TargetDistance = _titleBaseDist;
    }

    public void FocusHome(string householdId, string? agentId = null)
    {
        if (!onTitle) return;
        var target = string.IsNullOrEmpty(householdId) ? _initialHomeId : householdId;
        if (target == _stagedHomeId && (string.IsNullOrEmpty(agentId) || agentId == _stagedLeadId)) return;
        StageHome(target, agentId, snap: true);
    }

    async void StageHome(string householdId, string? leadAgentId, bool snap)
    {
        _stagedHomeId = householdId;
        _stagedLeadId = leadAgentId;
        _titleTime = 0;
        var framed = FrameForChunk(ChunkOfHome(householdId));
        (_titleBaseFocus, _titleBaseYaw, _titleBasePitch, _titleBaseDist) = framed;
        on.Camera.Cinematic = false;
        on.Camera.Focus = _titleBaseFocus;
        on.Camera.Yaw = _titleBaseYaw;
        on.Camera.Pitch = _titleBasePitch;
        on.Camera.TargetDistance = _titleBaseDist;
        if (snap) Callable.From(on.Camera.Snap).CallDeferred();

        try
        {
            var clearStage = _titleWeather == WeatherKind.Clear;
            var chunkId = await Session.Sim.Ask((world) =>
            {
                if (clearStage)
                {
                    world.Clock.Minute = TitleHour * 60.0;
                    for (var d = 0; d < 14 && Weathers.WeatherOf(world).Kind is "rain" or "storm"; d++)
                        world.Clock.Day += 1;
                }
                var home = world.Households.Find((h) => h.Id == householdId) ?? world.Households.FirstOrDefault();
                if (home == null) return "ash-house";
                var structure = Layout.StructureById(home.HomeChunkId) ?? Layout.StructureById("ash-house");
                if (structure == null || structure.DoorX is not { } doorX) return home.HomeChunkId;

                var northOfLane = structure.MinZ > 0;
                var doorZ = northOfLane ? structure.MinZ : structure.MaxZ;
                var outZ = northOfLane ? -1.0 : 1.0;
                var sideX = northOfLane ? -1.0 : 1.0;

                // Gather residents of this household first, then friendly neighbours on the lane so at least 3 appear.
                var grown = new List<Agent>();
                foreach (var mid in home.MemberIds)
                {
                    var a = world.Agents.Find((one) => one.Id == mid);
                    if (a != null && Grown.Is(a) && !grown.Contains(a)) grown.Add(a);
                }
                if (!string.IsNullOrEmpty(leadAgentId))
                {
                    var leadIdx = grown.FindIndex((a) => a.Id == leadAgentId);
                    if (leadIdx > 0) { var picked = grown[leadIdx]; grown.RemoveAt(leadIdx); grown.Insert(0, picked); }
                }
                foreach (var a in world.Agents)
                {
                    if (grown.Count >= 3) break;
                    if (Grown.Is(a) && !grown.Contains(a)) grown.Add(a);
                }
                if (grown.Count == 0) return structure.Id;

                void ReadyPerson(World w, Agent a)
                {
                    Actions.CancelAction(w, a);
                    if (a.Needs.Energy < 45) a.Needs.Energy = 70;
                    if (a.Needs.Hunger < 45) a.Needs.Hunger = 70;
                    if (a.Needs.Social < 45) a.Needs.Social = 65;
                    Dress.ChangeInto(w, a, "everyday", "wake");
                }

                // 1. Stepping out through the front door (the door leaf swings open behind them).
                var lead = grown[0];
                ReadyPerson(world, lead);
                lead.X = doorX;
                lead.Z = doorZ + outZ * 0.35;
                lead.Story = 0;
                lead.Yaw = Math.Atan2(sideX * 0.25, outZ);
                Actions.QueueWalk(world, lead, doorX + sideX * 0.35, doorZ + outZ * 1.95, 0);

                // 2 & 3. Two neighbours/housemates talking together right beside the front hedge.
                if (grown.Count >= 3)
                {
                    var talkA = grown[1];
                    var talkB = grown[2];
                    ReadyPerson(world, talkA);
                    ReadyPerson(world, talkB);
                    talkA.X = doorX + sideX * 2.15;
                    talkA.Z = doorZ + outZ * 1.65;
                    talkA.Story = 0;
                    talkB.X = doorX + sideX * 1.15;
                    talkB.Z = doorZ + outZ * 1.95;
                    talkB.Story = 0;
                    talkA.Yaw = Math.Atan2(talkB.X - talkA.X, talkB.Z - talkA.Z);
                    talkB.Yaw = Math.Atan2(talkA.X - talkB.X, talkA.Z - talkB.Z);
                    Actions.OfferSocial(world, talkA, talkB.Id, "chat");
                }
                return structure.Id;
            });

            if (!onTitle || _stagedHomeId != householdId) return;
            var exact = FrameForChunk(chunkId);
            (_titleBaseFocus, _titleBaseYaw, _titleBasePitch, _titleBaseDist) = exact;
            on.Camera.Focus = _titleBaseFocus;
            on.Camera.Yaw = _titleBaseYaw;
            on.Camera.Pitch = _titleBasePitch;
            on.Camera.TargetDistance = _titleBaseDist;
            if (snap) Callable.From(on.Camera.Snap).CallDeferred();
        }
        catch (Exception) { }
    }

    static string ChunkOfHome(string householdId) => householdId switch
    {
        "ash" => "ash-house",
        "birch" => "birch-house",
        "cedar" => "cedar-house",
        "maple" => "maple-house",
        "willow" => "willow-house",
        "moss" => "moss-house",
        "orchard" => "orchard-house",
        _ => "ash-house",
    };

    static (Vector3 Focus, float Yaw, float Pitch, float Dist) FrameForChunk(string chunkId)
    {
        var structure = Layout.StructureById(chunkId) ?? Layout.StructureById("ash-house")!;
        var doorX = structure.DoorX ?? (structure.MinX + structure.MaxX) / 2.0;
        var northOfLane = structure.MinZ > 0;
        var doorZ = northOfLane ? structure.MinZ : structure.MaxZ;
        var outZ = northOfLane ? -1.0 : 1.0;
        var sideX = northOfLane ? -1.0 : 1.0;
        var focus = new Vector3((float)(doorX + sideX * 1.4), 1.42f, (float)(doorZ + outZ * 2.25));
        var yaw = northOfLane ? -2.35f : 0.79f;
        return (focus, yaw, TitlePitch, TitleDistance);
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
        menu.Ahead();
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

    /// <summary>The new day stands still behind the menu until there is somebody to play in it.</summary>
    async Task Settle()
    {
        if (on.Shown == null) return;
        Session.Sim.Pace = 0;
        // (Seen as it will be played: what the graphics card meets first in that view it meets before the menu goes.)
        unseen = true;
        LeaveTitle();
        try { await on.Shown(); }
        // (The day is in and the title is left: it is played, as far as it is there.)
        catch (Exception error) { GD.PushError($"The day could not be waited for: {error}"); }
    }

    /// <summary>The view is the played person's again, not the title's.</summary>
    void LeaveTitle()
    {
        if (onTitle)
        {
            (on.Camera.Yaw, on.Camera.Pitch, on.Camera.TargetDistance) = view;
            on.LeftTitle?.Invoke();
        }
        onTitle = false;
        on.Camera.Cinematic = false;
        on.Look(null);
        HudParts.Later(on.Camera, on.Camera.Snap);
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
        LeaveTitle();
        played = true;
        unseen = false;
        Session.Sim.Pace = 1;
        Session.CaptureHud();
        clock.Restart();
        GD.Print($"Start: {(Godot.Time.GetTicksMsec() - chosen) / 1000.0:0.0} s from the choice to the day, at {Godot.Time.GetTicksMsec() / 1000.0:0.0} s");
        SayRest();
    }

    /// <summary>Play's input, HUD stop and hide while a menu is up.</summary>
    void Rest(bool rest)
    {
        if (rest == resting.Count > 0) return;
        on.Hud.Muted = rest;
        if (rest)
        {
            foreach (var node in new Node?[] { on.Input, on.Hud, on.Build }) if (node != null) resting.Add(Hearth.Hud.AtRest.Put(node));
            return;
        }
        foreach (var back in resting) back();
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
        chosen = Godot.Time.GetTicksMsec();
        if (await Session.OpenSlot(slot, said.Add) is { } wrong) return wrong;
        await Settle();
        Enter();
        foreach (var line in said) Session.Say(line);
        return null;
    }

    public async Task<string?> Save(string id, string title, SaveSlot? over = null)
    {
        var wrong = await Session.SaveTo(id, title, await picture, over);
        if (wrong == null) clock.Restart();
        return wrong;
    }

    // (The classic lane is the one this run was started on, unless it was asked for another.)
    double SeedOf(string lane, double seed) => lane == NewGames.CLASSIC ? on.Seed : seed;

    public Task<List<StartHome>> Homes(string lane, double seed) => Task.Run(() => NewGames.Homes(NewGames.Lane(lane, SeedOf(lane, seed))));

    public Task<List<StartHouse>> Houses(string lane, double seed) => Task.Run(() => NewGames.Houses(NewGames.Lane(lane, SeedOf(lane, seed))));

    public async Task<string?> Begin(NewGame game, bool makeOver)
    {
        chosen = Godot.Time.GetTicksMsec();
        var chance = Random.Shared.NextDouble();
        if (game.Own?.Problem() is { } wrong) return wrong;
        var world = await Task.Run(() => NewGames.Begin(game with { Seed = SeedOf(game.Lane, game.Seed) }, chance));
        GD.Print("Opened: a new game");
        var agentId = world.Agents.Find((agent) => agent.Role == "player")!.Id;
        await Session.Replace(world);
        await Settle();
        Enter();
        if (!makeOver) return null;
        // (The creator opens on whoever is played: the new day's snapshot must be here first.)
        for (var i = 0; i < 600 && Session.ControlledId != agentId; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CreatorMode.Open(GetTree().CurrentScene ?? GetParent(), Session, on.Hud);
        return null;
    }

    /// <summary>The cover of a start lies over everything, a question too.</summary>
    public Func<bool>? Covered { get; set; }
    public float? Opening => on.Share?.Invoke();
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
        Session.Saves.Leave(save && !onTitle && !unseen ? async () => await Session.Autosave(await picture) : Written, saving, ask);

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
            closing = opening || Covered?.Invoke() == true || menu.Busy && !Session.Saves.Busy;
            if (closing) { menu.WillClose(); return; }
            // (Only from the title: a day opened by --load, --new or --saved is played from its first picture on, whoever is still on the way.)
            if (onTitle && !menu.Busy && !Session.Saves.Busy && StillOpening.Now) { StillOpening.Leave(); return; }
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
            if (!onTitle && !unseen)
            {
                Session.Sim.Pace = 0;
                var saving = WayOut.LastSave = Session.Autosave(menu.Active ? Here : ThumbNow());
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
        if (onTitle || unseen) return Session.Saves.Idle.Wait(limit) ? null : "it took too long";
        Session.Sim.Pace = 0;
        var saving = WayOut.LastSave = Session.Autosave(menu.Active ? Here : ThumbNow());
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

    /// <summary>The quick save, opened in play: the day stands still behind the menus' cover until the other one can be seen.</summary>
    async Task<string?> OpenCovered(SaveSlot slot)
    {
        // Looking up the slot yields to input. A menu or another load may have won the race.
        if (menu.Active || opening || Elsewhere || leaving) return "Finish what is open first";
        pace = Session.Sim.Pace;
        Session.Sim.Pace = 0;
        on.Hud.ClosePopups();
        Rest(true);
        var wrong = await menu.Cover("Opening the day…", () => Load(slot));
        if (wrong != null) Resume();
        return wrong;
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
        if (closing && !opening && !menu.Busy && Covered?.Invoke() != true) CloseAsked();
        if (!clock.Tick(delta, !menu.Active && !opening && !Elsewhere && Session.Sim.Pace > 0 && Session.Snapshot.TimeScale > 0 && Session.Sim.Failure == null, Every)) return;
        Autosave();
    }

    async void Autosave()
    {
        var wrong = await Session.Autosave(await Thumb());
        Session.Say(wrong == null ? "Autosaved" : $"The autosave failed: {wrong}");
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && on != null) CloseAsked();
    }

    /// <summary>The picture if it is there already, for a way out that cannot wait for it.</summary>
    byte[]? Here => picture.IsCompletedSuccessfully ? picture.Result : null;

    /// <summary>The middle of the picture on screen, clear of what stands in its corners, small, as a PNG; null without a screen. It is read, shrunk and packed beside the game.</summary>
    async Task<byte[]?> Thumb()
    {
        // (Nothing comes back while the window is minimised: then at once.)
        if (!DisplayServer.WindowCanDraw()) return ThumbNow();
        var read = Hearth.Hud.Glass.Snap.Of(GetViewport());
        // (Minimised meanwhile: rather none than one with the menu on it.)
        if (await Task.WhenAny(read, Task.Delay(4000)) != read) return null;
        if (await read is not { } raw) return null;
        return await Beside.Run(Task.Run(() => Small(raw.ToImage())));
    }

    /// <summary>The same, stood and waited for.</summary>
    byte[]? ThumbNow() => Preparing.Screen && GetViewport().GetTexture()?.GetImage() is { } image ? Small(image) : null;

    static byte[]? Small(Image whole)
    {
        using var image = whole;
        if (image.IsEmpty()) return null;
        var (w, h) = (image.GetWidth(), image.GetHeight());
        var wide = Math.Min((int)(w * 0.5f), (int)(h * 0.5f * ThumbWide / ThumbHigh));
        var high = wide * ThumbHigh / ThumbWide;
        if (wide < 16 || high < 9) return null;
        using var middle = image.GetRegion(new Rect2I((w - wide) / 2, (int)((h - high) * 0.4f), wide, high));
        middle.Resize(ThumbWide, ThumbHigh, Image.Interpolation.Lanczos);
        middle.Convert(Image.Format.Rgb8);
        return middle.SavePngToBuffer();
    }
}
