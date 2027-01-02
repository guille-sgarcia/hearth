using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Hud;
using Action = System.Action;

namespace Hearth.Play;

/// <summary>What a left click in play landed on (see <see cref="PlaySession.Click"/>).</summary>
public sealed class PlayClick
{
    /// <summary>A sim object id (furniture with offers), or null.</summary>
    public string? ObjectId { get; init; }
    /// <summary>An agent id, or null.</summary>
    public string? PersonId { get; init; }
    /// <summary>A walkable floor point (x, z, story), or null.</summary>
    public (double X, double Z, double Story)? Ground { get; init; }
    /// <summary>Where the floor was hit (world metres), with <see cref="Ground"/>.</summary>
    public Godot.Vector3 GroundPoint { get; init; }
    /// <summary>Screen position of the click, for a menu.</summary>
    public Godot.Vector2 Screen { get; init; }
    /// <summary>Set by a listener that took the click (a menu opened); otherwise play does the default.</summary>
    public bool Handled { get; set; }
}

/// <summary>
/// The game's live session: the sim on its thread, the newest snapshot, who the player controls, and
/// the commands the web build's worker took (use, walk, stop, drop, stairs, social, dress, duty, pace).
/// Everything here is called on Godot's main thread; events fire there too, from <see cref="Refresh"/>.
/// The HUD reads <see cref="Snapshot"/> and <see cref="Controlled"/>, and sends through the methods.
/// </summary>
public sealed class PlaySession : IHudSession, IDisposable
{
    public SimThread Sim { get; private set; }
    /// <summary>The snapshot this frame reads (refreshed once a frame).</summary>
    public SimSnapshot Snapshot { get; private set; }
    /// <summary>The person the player controls (role "player"), or null.</summary>
    public string? ControlledId { get; private set; }
    public AgentSnapshot? Controlled { get; private set; }
    /// <summary>Where the one save slot lives (Godot's user data directory).</summary>
    public string SaveDirectory { get; }
    /// <summary>The saved games (the old shared <c>save.json</c> among them).</summary>
    public SaveSlots Slots { get; }
    /// <summary>Clock speed restored when unpausing.</summary>
    public double PaceMemory { get; private set; } = Time.DEFAULT_TIMESCALE;

    /// <summary>A line for the player: the sim's notices, refused commands, saves and loads.</summary>
    public event Action<string>? Notice;
    volatile MoveProgress? _moving;
    public MoveProgress? Moving => _moving;
    public event Action? MoveStarted;
    public event Action<Pop>? Popped;
    readonly System.Collections.Concurrent.ConcurrentQueue<Pop> _pops = new();
    /// <summary>A left click in the world. Set <see cref="PlayClick.Handled"/> to stop the default (use the first offer, walk there).</summary>
    public event Action<PlayClick>? Click;
    /// <summary>The controlled person changed (Tab, a load, a switched household).</summary>
    public event Action<string?>? ControlledChanged;
    /// <summary>A new world was put in (a load).</summary>
    public event Action? WorldReplaced;

    /// <summary>A view or app command from the HUD (follow, floor, walls, makeOver); save and load are run here.</summary>
    public event Action<HudCommand>? ViewCommand;

    /// <summary>The HUD's state, captured on the sim thread a few times a second (<see cref="HudCapture.Capture"/>).</summary>
    public HudState? State => System.Threading.Volatile.Read(ref _hudState);
    HudState? _hudState;
    /// <summary>The HUD's open card ("objectId", "person:ID", "stair:ID", "ground:..."), set by the HUD.</summary>
    public string? CardTarget { get; set; }
    /// <summary>Seconds between HUD captures.</summary>
    public double CaptureEvery { get; set; } = 0.15;
    double _captureClock;
    bool _capturing;

    readonly ConcurrentQueue<string> _notices = new();
    double _noticeClock;
    long _worldVersion;

    public PlaySession(World world, string saveDirectory)
    {
        SaveDirectory = saveDirectory;
        Slots = new SaveSlots(saveDirectory);
        Saves = new SaveDesk(Slots);
        Sim = new SimThread(world);
        Snapshot = Sim.Latest();
        if (world.Clock.TimeScale > 0) PaceMemory = world.Clock.TimeScale;
        ReadControlled();
    }

    /// <summary>A fresh world for this seed, or the newest quick save when there is one and <paramref name="fresh"/> is false.</summary>
    public static World OpenWorld(string saveDirectory, double seed, bool fresh, Action<string>? say = null)
    {
        if (!fresh)
        {
            var slots = new SaveSlots(saveDirectory);
            var all = slots.List(out var trouble);
            if (trouble != null) say?.Invoke($"{trouble}. This is a new game.");
            foreach (var slot in all)
            {
                if (slot.Kind != SaveKind.Quick) continue;
                try { if (slots.Open(slot, say) is { } saved) { SayOpened(slot, saved); return saved; } }
                catch (Exception error) { say?.Invoke($"Your quick save could not be opened, so this is a new game. It is left where it is. ({error.Message})"); }
            }
        }
        Godot.GD.Print("Opened: a new game");
        // A new game, and only that, begins with the guide.
        var world = Worlds.CreateFurnishedLane(seed);
        Guide.Begin(world);
        return world;
    }

    /// <summary>For the logs: which saved game this is, and where its clock stands.</summary>
    public static void SayOpened(SaveSlot slot, World world) =>
        Godot.GD.Print(FormattableString.Invariant($"Opened: {slot.Id}{(slot.Earlier ? " (the save before the last)" : "")}, day {world.Clock.Day:0}, minute {world.Clock.Minute:0.000}"));

    public void Start() => Sim.Start();

    /// <summary>Run the sim ahead by this many sim minutes on the calling thread, before <see cref="Start"/>.</summary>
    public void FastForward(double simMinutes)
    {
        var scale = Snapshot.TimeScale > 0 ? Snapshot.TimeScale : Time.DEFAULT_TIMESCALE;
        var real = simMinutes / scale;
        var step = SimThread.SUBSTEP * (SimThread.MAX_CATCH_UP - 1);
        for (var done = 0.0; done < real; done += step) Sim.Advance(Math.Min(step, real - done));
        Snapshot = Sim.Latest();
        ReadControlled();
    }

    /// <summary>Once a frame: take the newest snapshot, collect the sim's notices, fire events.</summary>
    public void Refresh(double dt, float cameraX, float cameraZ)
    {
        if (Sim.Failure is { } failure && !_failed)
        {
            _failed = true;
            Godot.GD.PushError($"The sim stopped: {failure}");
            Say($"Something went wrong and the day has stopped. Load your last save ({Menu.Prefs.Keys.KeyOf("load")}) to go on");
        }
        else if (_failed && Sim.Failure == null) _failed = false;
        while (Sim.TakeFault() is { } fault) Godot.GD.PushError($"A command failed: {fault}");
        Snapshot = Sim.Latest();
        if (Snapshot.WorldVersion != _worldVersion)
        {
            _worldVersion = Snapshot.WorldVersion;
            SayPace();
            WorldReplaced?.Invoke();
        }
        ReadControlled();
        _noticeClock -= dt;
        if (_noticeClock <= 0)
        {
            _noticeClock = 0.25;
            Sim.Post((world) =>
            {
                foreach (var line in Actions.TakeNotices(world)) _notices.Enqueue(line);
                // (Something to answer that will not wait long: the clock goes at its ordinary pace until it is answered.)
                if (Director.Pace(Director.Pressing(world), world.Clock.TimeScale, ref _hurry, ref _pressing) is { } pace) world.Clock.TimeScale = pace;
                foreach (var pop in Feedback.Take(world, Godot.Time.GetTicksMsec() / 1000.0)) _pops.Enqueue(pop);
                world.Watch = new Watch { X = cameraX, Z = cameraZ };
                return world;
            });
        }
        _captureClock -= dt;
        if (_captureClock <= 0 && !_capturing)
        {
            _captureClock = CaptureEvery;
            CaptureHud();
        }
        while (_notices.TryDequeue(out var line)) Notice?.Invoke(line);
        while (_pops.TryDequeue(out var pop)) Popped?.Invoke(pop);
    }
    bool _failed;

    ulong _paceAt, _paceFrames;
    bool _paced;
    (double Minutes, long Steps, double Ms) _worked;
    (long Count, double Ms) _searched;

    /// <summary>For the logs, as a world is left: how fast it went since the last time (tools/loads.sh adds these up).</summary>
    void SayPace()
    {
        var (at, frames, worked, searched) = (Godot.Time.GetTicksMsec(), Godot.Engine.GetProcessFrames(), Sim.Worked, Grid.Searched);
        Godot.GD.Print(FormattableString.Invariant($"Pace: {(at - _paceAt) / 1000.0:0.0} s, {frames - _paceFrames} frames, {worked.Minutes - _worked.Minutes:0.00} game minutes, {worked.Steps - _worked.Steps} steps in {worked.Ms - _worked.Ms:0.0} ms, {searched.Count - _searched.Count} path searches in {searched.Ms - _searched.Ms:0.0} ms"));
        (_paceAt, _paceFrames, _worked, _searched) = (at, frames, worked, searched);
    }

    /// <summary>Build the HUD's state on the sim thread (now, before the next substep).</summary>
    double? _hurry;
    bool _pressing;

    public void CaptureHud()
    {
        _capturing = true;
        var controlled = ControlledId;
        var card = CardTarget;
        Sim.Post((world) =>
        {
            try
            {
                System.Threading.Volatile.Write(ref _hudState, HudCapture.Capture(world, controlled, card));
            }
            catch (Exception error)
            {
                Godot.GD.PushError($"HUD capture: {error.Message}");
            }
            _capturing = false;
            return world;
        });
    }

    /// <summary>
    /// The HUD's state of the world that is in now, for whoever is played in it, made new. Every state after it is of this world
    /// too. (While the clock stands the same one is given again and again, so the next one to come says nothing.)
    /// </summary>
    public async Task CaptureDay()
    {
        try
        {
            await Sim.Ask((world) =>
            {
                HudCapture.Invalidate(world);
                System.Threading.Volatile.Write(ref _hudState, HudCapture.Capture(world, null, null));
                return true;
            });
        }
        catch (Exception error)
        {
            Godot.GD.PushError($"HUD capture: {error.Message}");
        }
    }

    /// <summary>A HUD command: sim ones run on the sim thread (<see cref="HudSimCommands.Apply"/>), the rest here.</summary>
    public void Post(HudCommand command)
    {
        if (command is HudCommand.MoveHome)
        {
            if (_moving != null) return;
            _moving = new("Packing", 0, 0);
            MoveStarted?.Invoke();
            Sim.PostPaused(world =>
            {
                try { HudSimCommands.Apply(world, command, Say, progress => _moving = progress); }
                finally { _moving = null; }
                return world;
            });
            _captureClock = 0;
            return;
        }
        if (command.IsSim)
        {
            if (command is HudCommand.Pace pace && pace.Scale > 0) PaceMemory = pace.Scale;
            Sim.Post((world) =>
            {
                HudSimCommands.Apply(world, command, Say);
                return world;
            });
            _captureClock = 0;
            return;
        }
        switch (command)
        {
            case HudCommand.Save: QuickSave(); break;
            case HudCommand.Load: QuickLoad(); break;
            default: ViewCommand?.Invoke(command); break;
        }
    }

    void ReadControlled()
    {
        AgentSnapshot? found = null;
        foreach (var agent in Snapshot.Agents)
        {
            if (agent.Role == "player")
            {
                found = agent;
                break;
            }
        }
        var id = found?.Id;
        // (The lane has not heard yet of the one just chosen by Tab: until it has, it is still them, or the next Tab set out from the one before.)
        if (_wanted != null && id != _wanted && Agent(_wanted) is { } coming && Godot.Time.GetTicksMsec() - _wantedAt < 2000) (Controlled, id) = (coming, _wanted);
        else (Controlled, _wanted) = (found, null);
        if (id != ControlledId)
        {
            ControlledId = id;
            ControlledChanged?.Invoke(id);
        }
    }

    public AgentSnapshot? Agent(string id)
    {
        foreach (var agent in Snapshot.Agents) if (agent.Id == id) return agent;
        return null;
    }

    /// <summary>Say a line as a notice (from any thread).</summary>
    public void Say(string line) => _notices.Enqueue(line);

    /// <summary>Run `command` on the sim thread before its next substep.</summary>
    public void Post(Func<World, World> command) => Sim.Post(command);

    /// <summary>Run an action on the controlled person on the sim thread (nothing when nobody is controlled).</summary>
    void OnPlayer(System.Action<World, Agent> act, string? agentId = null)
    {
        var id = agentId ?? ControlledId;
        if (id == null) return;
        Sim.Post((world) =>
        {
            var agent = world.Agents.FirstOrDefault((item) => item.Id == id);
            if (agent != null) act(world, agent);
            return world;
        });
    }

    void Report(Outcome result)
    {
        if (!result.Ok && result.Reason != null) Say(result.Reason);
    }

    // The worker's commands (tick-worker.ts), aimed at the controlled person unless an agent is named.

    public void Use(string objectId, string actionId) => OnPlayer((world, agent) => Report(Actions.QueueUse(world, agent, objectId, actionId)));

    /// <summary>A click on a piece: its first offer, as the menu's top line.</summary>
    public void UseDefault(string objectId) => OnPlayer((world, agent) =>
    {
        var obj = world.Objects.FirstOrDefault((item) => item.Id == objectId);
        var offer = obj == null ? null : ObjectActions.OffersFor(obj).FirstOrDefault();
        if (obj == null || offer == null)
        {
            Say("Nothing to do there");
            return;
        }
        Report(Actions.QueueUse(world, agent, objectId, offer.Id));
    });

    public Task<IReadOnlyList<ObjectOffer>> OffersFor(string objectId) => Sim.Ask<IReadOnlyList<ObjectOffer>>((world) =>
    {
        var obj = world.Objects.FirstOrDefault((item) => item.Id == objectId);
        return obj == null ? Array.Empty<ObjectOffer>() : ObjectActions.OffersFor(obj).ToArray();
    });

    public void Walk(double x, double z, double story) => OnPlayer((world, agent) => Report(Actions.QueueWalk(world, agent, x, z, story)));

    public void Stop(string? agentId = null) => OnPlayer((world, agent) => Consent.Stop(world, agent), agentId);

    public void Drop(int index) => OnPlayer((_, agent) => Actions.DropQueued(agent, index));

    public void Stairs(string stairId) => OnPlayer((world, agent) => Actions.TakeStairs(world, agent, stairId));

    /// <summary>The played person offers a social; <paramref name="said"/> gets the sim's answer (on the sim thread).</summary>
    public void Social(string targetId, string offerId, System.Action<string>? said = null) =>
        OnPlayer((world, agent) => said?.Invoke(Actions.OfferSocial(world, agent, targetId, offerId)));

    public void ChangeInto(string agentId, string occasion) => OnPlayer((world, agent) => Dress.ChangeInto(world, agent, occasion, "player"), agentId);

    public void Duty(DutyOrder order) => OnPlayer((world, agent) => Actions.PerformDuty(world, agent, order));

    /// <summary>Control this person instead (their household's member, or anyone's): roles move as switchHousehold moves them.</summary>
    public void Control(string agentId)
    {
        _wanted = null;
        Sim.Post((world) =>
        {
            var next = world.Agents.FirstOrDefault((item) => item.Id == agentId);
            if (next != null) Consent.Control(world, next);
            return world;
        });
    }

    /// <summary>The next person in a household (Tab): the controlled household's members first, then the other households'.</summary>
    string? _round, _tabbed, _wanted;
    ulong _wantedAt;

    public void ControlNext(int step = 1)
    {
        // (Come to by Tab, they are still on the round that began at the last household chosen some other way.)
        if (_tabbed == null || _tabbed != ControlledId) _round = Controlled?.HouseholdId;
        if (Consent.Next(Snapshot.Agents.Select((agent) => (agent.Id, agent.HouseholdId)), ControlledId, _round, step) is not { } next) return;
        Control(next);
        _tabbed = ControlledId = _wanted = next;
        _wantedAt = Godot.Time.GetTicksMsec();
        ControlledChanged?.Invoke(next);
    }

    /// <summary>The click's default: the first offer of a piece, or a walk to the floor point.</summary>
    public void Clicked(PlayClick click)
    {
        Click?.Invoke(click);
        if (click.Handled) return;
        if (click.ObjectId != null) UseDefault(click.ObjectId);
        else if (click.Ground is { } at) Walk(at.X, at.Z, at.Story);
    }

    // Pace (main.ts setPace): Space or P holds the clock, 1-3 the three speeds.

    public void SetPace(double scale)
    {
        if (scale > 0) PaceMemory = scale;
        Sim.SetTimeScale(scale);
    }

    public void SetPaceIndex(int index)
    {
        if (index >= 0 && index < Time.PACE_SCALE.Length) SetPace(Time.PACE_SCALE[index]);
    }

    public void TogglePause() => SetPace(Snapshot.TimeScale <= 0 ? PaceMemory : 0);

    // Saving. One save after another (SaveDesk), each game in slots of its own.

    public async void QuickSave() => Say(await (_quick = QuickSaved()) is { } wrong ? $"Could not save: {wrong}" : "Saved");

    /// <summary>The quick save asked for last: it is not with the desk until its picture is there.</summary>
    Task<string?>? _quick;
    // A previous run may already have a save on disk while F5 is still taking its picture.
    internal bool QuickSaveFinished => _quick is { IsCompletedSuccessfully: true, Result: null };
    async Task<string?> QuickSaved() => await SaveTo(SaveSlots.QUICK, "", Picture is { } take ? await take() : null);

    /// <summary>The picture a quick save is shown with, taken now (a small PNG).</summary>
    public Func<Task<byte[]?>>? Picture { get; set; }

    /// <summary>The saves on their way to the disk.</summary>
    public SaveDesk Saves { get; }

    /// <summary>Write the day into a slot, with its name and picture: <see cref="SaveDesk.NEW"/> is a new one, <see cref="SaveSlots.QUICK"/> this game's quick save. Null once it is on the disk, else what went wrong.</summary>
    /// <param name="over">The save the player was shown in that slot and chose to write over.</param>
    public Task<string?> SaveTo(string id, string title, byte[]? picture, SaveSlot? over = null) => Keep(id, title, picture, over);

    /// <summary>Write the day into this game's own next autosave.</summary>
    public Task<string?> Autosave(byte[]? picture) => Keep(null, "", picture);

    Task<string?> Keep(string? id, string title, byte[]? picture, SaveSlot? over = null)
    {
        // (A day that broke half way through a step must not take the good save's place.)
        if (Sim.Failure != null) return Task.FromResult<string?>("the day has stopped. Load your last save to go on");
        var day = Sim.Ask((world) => new SaveDesk.Day(SaveSlots.GameOf(world), SaveFormat.SaveWorld(world, DateTime.UtcNow.ToString("o")), SaveSlots.Describe(world)));
        return Saves.Keep(day, id, title, picture, over);
    }

    /// <summary>What is being written is on the disk; false when that takes too long to stand and wait for.</summary>
    async Task<bool> Written()
    {
        async Task All() { if (_quick != null) await _quick; await Saves.Idle; }
        var writing = All();
        return await Task.WhenAny(writing, Task.Delay(15000)) == writing;
    }

    /// <summary>Open the saved game the player was shown and put it in. Null when it is in, else what went wrong.</summary>
    public async Task<string?> OpenSlot(SaveSlot slot, Action<string>? say = null)
    {
        try
        {
            if (!await Written()) return "a save is still being written. Try again in a moment";
            var world = await Task.Run(() => Slots.Open(slot, say ?? Say));
            if (world == null) return "That saved day is not there any more.";
            SayOpened(slot, world);
            await Replace(world);
            return null;
        }
        catch (Exception error)
        {
            return error.Message;
        }
    }

    /// <summary>Put a world in instead of this one, and wait until the sim has it.</summary>
    public async Task Replace(World world)
    {
        if (world.Clock.TimeScale > 0) PaceMemory = world.Clock.TimeScale;
        Sim.ReplaceWorld(world);
        await Sim.Ask((_) => true);
    }

    /// <summary>Asks whether to open a quick save that is another game's (from when all games shared one). Nobody to ask: it stays shut.</summary>
    public Func<SaveSlot, Task<bool>>? OtherGame { get; set; }

    /// <summary>Opens the quick save as the menus open a day, behind a cover until there is something to see. Nobody to do it: it is put in as it is.</summary>
    public Func<SaveSlot, Task<string?>>? OpenCovered { get; set; }

    public async void QuickLoad()
    {
        try
        {
            if (!await Written()) { Say("Could not load: a save is still being written. Try again in a moment"); return; }
            var game = await Sim.Ask(SaveSlots.GameOf);
            var (slot, other) = await Task.Run(() => (Slots.QuickFor(game, out var strange), strange));
            if (slot == null) { Say("This game has no quick save yet"); return; }
            if (other && !(OtherGame != null && await OtherGame(slot))) { Say("This game has no quick save yet. Other games are in the menu, under Load game"); return; }
            Say(await (OpenCovered?.Invoke(slot) ?? OpenSlot(slot)) is { } wrong ? $"Could not load: {wrong}" : "Loaded");
        }
        catch (Exception error)
        {
            Say($"Could not load: {error.Message}");
        }
    }

    /// <summary>Stand still until every save is on the disk, or the player has given it up. Before anything that could end the process.</summary>
    public void FinishSaving()
    {
        // (A sim nobody runs answers what it was asked as it shuts.)
        if (!Sim.IsRunning) Sim.Dispose();
        if (!_paced) SayPace();
        _paced = true;
        Saves.Finish((seconds) => Godot.GD.Print($"Still saving the day ({seconds:0} s)"));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        FinishSaving();
        Sim.Dispose();
    }
    bool _disposed;
}
