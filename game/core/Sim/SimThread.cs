using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>One person as the view draws them, copied out of the sim at the end of a step.</summary>
public readonly record struct AgentSnapshot(
    string Id,
    string Name,
    string Role,
    double X,
    double Z,
    double Yaw,
    double Story,
    string? Action,
    string? Clip,
    string? ObjectId,
    string? PartnerId,
    double Hunger,
    double Energy,
    double Social,
    double Purpose,
    double Fun,
    double Hygiene,
    double Comfort,
    double Money,
    string Emotion,
    string? HandsObjectId,
    string? HandsClip,
    /// <summary>The derived render look. The sim replaces it whole (setLook / setWearing) and never edits it, so sharing it is safe.</summary>
    Appearance Appearance)
{
    /// <summary>The running action's verb, stage ("enter", "hold", "exit") and seconds in that stage (a use).</summary>
    public string? Verb { get; init; }
    /// <summary>They have a dish to wash yet.</summary>
    public bool Dish { get; init; }
    public string? Stage { get; init; }
    public double StageTime { get; init; }
    /// <summary>The sim minutes a use still has to go (its hold; -1 without one): the view ends what the body is at in time, it decides nothing.</summary>
    public double HoldLeft { get; init; } = -1;
    /// <summary>What they are dressed for ("everyday", "active"...), and their fitness, 0..5: read by the view, which decides nothing by them.</summary>
    public string Wearing { get; init; } = "everyday";
    public int Fitness { get; init; }
    /// <summary>The channels' running activities by type (posture, hands, attention), as readChannels gives them.</summary>
    public string? Posture { get; init; }
    public string? Attention { get; init; }
    /// <summary>On their way somewhere on foot, whatever it is part of: along a route, or steered by the player.</summary>
    public bool Walking { get; init; }
    /// <summary>The next point of their way is on another floor.</summary>
    public bool Climbing { get; init; }
    /// <summary>Where their way ends (not a number without one): the view has them dressed before it leads out of the house.</summary>
    public double GoalX { get; init; } = double.NaN;
    public double GoalZ { get; init; } = double.NaN;
    /// <summary>In a conversation group (isSpeaking).</summary>
    public bool Speaking { get; init; }
    /// <summary>moodLabel: "Content", "Steady", "Hungry"...</summary>
    public string Mood { get; init; } = "Steady";
    public string HouseholdId { get; init; } = "";
    /// <summary>How strongly <see cref="Emotion"/> is felt, 0..1.</summary>
    public double EmotionStrength { get; init; }
    /// <summary>When the newest memory was made (day * 1440 + minute; -1 with none) and its slant (-1..1): the view reacts to a fresh one.</summary>
    public double MemoryStamp { get; init; } = -1;
    public double MemorySlant { get; init; }
    /// <summary>The labels of the queued uses.</summary>
    public string[] Queue { get; init; } = System.Array.Empty<string>();
    // The life layer (added after Emotion; Emotion keeps its names, see Moods.EMOTIONS).
    /// <summary>The sum of the moodlets, about -100..100; 0 without a life.</summary>
    public double MoodScore { get; init; }
    /// <summary>The strongest moodlet's label ("Good talk with Jonah"), or empty.</summary>
    public string MoodCause { get; init; } = "";
    /// <summary>"child", "teen", "young", "adult" or "elder".</summary>
    public string LifeStage { get; init; } = "adult";
    /// <summary>The same with a grown-up's years (<see cref="LifeStages.Drawn"/>): what their figure is cut for.</summary>
    public string DrawnStage { get; init; } = "adult";
    /// <summary>Grown up (<see cref="Hearth.Core.Sim.Grown"/>). Nobody is unless it is said: what is for adults only asks this.</summary>
    public bool Grown { get; init; }
    /// <summary>Who they are dating or live with, if anyone.</summary>
    public string? PartnerOf { get; init; }
    // Live mode (core/Sim/Live), added after the life layer's fields.
    /// <summary>The topic of the conversation beat they are in ("gossip", "joke"...), its label, or null outside one.</summary>
    public string? TalkTopic { get; init; }
    public string TalkLabel { get; init; } = "";
    /// <summary>The line they just said (the speaker of the beat), or empty.</summary>
    public string TalkLine { get; init; } = "";
    /// <summary>How they took the line (a listener): "lands", "flat", "awkward" or "offends"; empty for the speaker.</summary>
    public string TalkReaction { get; init; } = "";
    /// <summary>What a listener says back ("Ha! Stop it!"), or empty.</summary>
    public string TalkSay { get; init; } = "";
    public bool TalkSpeaker { get; init; }
    /// <summary>The absolute sim minute of the beat; a new value means a new line.</summary>
    public double TalkStamp { get; init; } = -1;
    /// <summary>The last reaction to someone in sight (<see cref="Reactions"/>): "wave", "away", "comfort"..., to whom, and when.</summary>
    public string? ReactKind { get; init; }
    public string? ReactTarget { get; init; }
    public double ReactStamp { get; init; } = -1;
    // What the body is at (core/Sim/Live/Acts).
    /// <summary>The running use's label ("Cook, slamming things"), the tone of the conversation they are in, and the kind of happening they stand about at; null outside one.</summary>
    public string? UseLabel { get; init; }
    public string? TalkTone { get; init; }
    public string? LingerAt { get; init; }
    /// <summary>The touch they are in with whoever they talk with (<see cref="Touches"/>), or null.</summary>
    public Touching? Touch { get; init; }
    /// <summary>Their nature (never edited once a person is made).</summary>
    public Traits? Nature { get; init; }
    public IReadOnlyList<string> NamedTraits { get; init; } = Array.Empty<string>();
    public bool SelfDirected { get; init; }
    /// <summary>What is in hand: "groceries", "plate", "book", "umbrella", or null.</summary>
    public string? Held { get; init; }
    /// <summary>"full", "low" or "off".</summary>
    public string Autonomy { get; init; } = "full";
    /// <summary>What they last chose on their own and why ("Eat · Fridge", "Hungry · Close by").</summary>
    public string WhyWhat { get; init; } = "";
    public string Why { get; init; } = "";
}

/// <summary>A piece of furniture's live state.</summary>
public readonly record struct ObjectSnapshot(string Id, double X, double Z, double Yaw, double Story, string? OccupantId, double? Servings, bool? Lit)
{
    public string Kind { get; init; } = "";
    /// <summary>fixtureOf: what the piece is used as ("seat", "bed", "table"...).</summary>
    public string Fixture { get; init; } = "";
    public string Label { get; init; } = "";
    public double UseX { get; init; }
    public double UseZ { get; init; }
    /// <summary>The footprint (block sx, sz), 0 when it has none.</summary>
    public double SizeX { get; init; }
    public double SizeZ { get; init; }
    /// <summary>The way whoever sits on it faces, where that is not toward its use point.</summary>
    public double? Front { get; init; }
}

/// <summary>
/// What the view reads: the sim as it stood after a whole substep. A snapshot is only written by the
/// sim thread while it is not published; once published it is read-only until the reader hands it back.
/// </summary>
public sealed class SimSnapshot
{
    /// <summary>Counts published snapshots; 0 before the first.</summary>
    public long Frame { get; internal set; }
    /// <summary>Whole substeps run since the thread started.</summary>
    public long Substeps { get; internal set; }
    public double Day { get; internal set; }
    public double Minute { get; internal set; }
    public double TimeScale { get; internal set; }
    public double Pace { get; internal set; }
    /// <summary>Changes whenever a world is put in with <see cref="SimThread.ReplaceWorld"/>.</summary>
    public long WorldVersion { get; internal set; }
    public double BuildRevision { get; internal set; }
    /// <summary>The world's seed (for weatherAt).</summary>
    public double Seed { get; internal set; }
    public List<AgentSnapshot> Agents { get; } = new();
    public List<ObjectSnapshot> Objects { get; } = new();
    /// <summary>The children too small to be about on their own (Family).</summary>
    public List<InfantSnapshot> Infants { get; } = new();
    /// <summary>Public scene locations and phases, without actor identities.</summary>
    public IReadOnlyList<CrimeScene> Scenes { get; internal set; } = Array.Empty<CrimeScene>();
    /// <summary>Recent knocks from visitors calling at house doors (transient audio cue).</summary>
    public List<DoorKnock> DoorKnocks { get; } = new();
    public List<string> ActiveChunks { get; } = new();
    /// <summary>The street's calendar, happenings and notices (Town). Shared between snapshots; never edited.</summary>
    public TownView Town { get; internal set; } = TownView.Empty;
    /// <summary>The sky now ("clear", "rain", "snow"...), with the season, and the air in °C.</summary>
    public string Sky { get; internal set; } = "clear";
    public double Celsius { get; internal set; } = 12;
    /// <summary>A duty asked for a piece laid out (Duties "lay"): the view opens build mode.</summary>
    public bool WantsBuild { get; internal set; }

    internal void Fill(World world, long frame, long substeps, double pace, long worldVersion)
    {
        Frame = frame;
        Substeps = substeps;
        Day = world.Clock.Day;
        Minute = world.Clock.Minute;
        TimeScale = world.Clock.TimeScale;
        Pace = pace;
        WorldVersion = worldVersion;
        BuildRevision = world.BuildRevision;
        Seed = world.Seed;
        WantsBuild = world.Duties?.Posts.Exists((post) => post.WantsBuild) == true;
        Agents.Clear();
        foreach (var agent in world.Agents)
        {
            var levels = Needs.MotiveLevelsOf(agent);
            var action = agent.Action;
            var body = Channels.ReadChannels(agent);
            Agents.Add(new AgentSnapshot(
                agent.Id,
                agent.Name,
                agent.Role,
                agent.X,
                agent.Z,
                agent.Yaw,
                agent.Story ?? 0,
                action?.Type,
                action?.Clip,
                action?.ObjectId ?? action?.Next?.ObjectId,
                action?.PartnerId ?? action?.Next?.PartnerId,
                agent.Needs.Hunger,
                agent.Needs.Energy,
                agent.Needs.Social,
                agent.Needs.Purpose,
                levels.Fun,
                levels.Hygiene,
                levels.Comfort,
                agent.Money,
                agent.Emotion?.Name ?? "content",
                agent.Hands?.ObjectId,
                agent.Hands?.Clip,
                agent.Appearance)
            {
                Verb = action?.Verb,
                Dish = agent.Carried?.Kind == "dish",
                // (Who talks in a car is getting in or out of it all the same.)
                Stage = (body.Posture is { Type: "ride" } ? body.Posture : action)?.Stage,
                StageTime = (body.Posture is { Type: "ride" } ? body.Posture : action)?.StageTime ?? 0,
                HoldLeft = action?.Type == "use" ? action.Remaining ?? -1 : -1,
                Wearing = agent.Wearing.Occasion,
                Fitness = Skills.Level(agent, "fitness"),
                Posture = body.Posture?.Type,
                Attention = action is { PoliceOrder.Task: "search", Waypoints: null } ? "search-ground" : body.Attention?.Type,
                Climbing = action?.Waypoints is { Count: > 0 } way && (way[0].Story ?? agent.Story ?? 0) != (agent.Story ?? 0),
                GoalX = action?.Waypoints is { Count: > 0 } there ? there[^1].X : double.NaN,
                GoalZ = action?.Waypoints is { Count: > 0 } last ? last[^1].Z : double.NaN,
                Walking = action?.Waypoints is { Count: > 0 } || agent.Role == "player" && world.Control is { } steer && (steer.WishX != 0 || steer.WishZ != 0),
                Speaking = SocialModel.IsSpeaking(agent),
                Mood = Needs.MoodLabel(agent),
                HouseholdId = agent.HouseholdId,
                EmotionStrength = agent.Emotion?.Strength ?? 0,
                MemoryStamp = Newest(agent) is { } memory ? memory.Day * 1440 + memory.Minute : -1,
                MemorySlant = Newest(agent)?.Slant ?? 0,
                Queue = agent.Queue is { Count: > 0 } queue ? queue.ConvertAll((item) => item.Label).ToArray() : System.Array.Empty<string>(),
                MoodScore = agent.Life?.Mood ?? 0,
                MoodCause = Secrets.Open(agent)?.Label ?? "",
                LifeStage = LifeStages.StageOf(agent), DrawnStage = LifeStages.Drawn(agent), Grown = Hearth.Core.Sim.Grown.Is(agent),
                PartnerOf = Life.PartnerOf(world, agent.Id),
            }.WithLive(world, agent));
        }
        Objects.Clear();
        foreach (var obj in world.Objects)
        {
            Objects.Add(new ObjectSnapshot(obj.Id, obj.X, obj.Z, obj.Yaw, obj.Story ?? 0, obj.OccupantId, obj.Servings, obj.Lit)
            {
                Kind = obj.Kind,
                Fixture = ObjectActions.FixtureOf(obj) ?? "",
                Label = obj.Label,
                UseX = obj.UseX,
                UseZ = obj.UseZ,
                SizeX = obj.Block?.Sx ?? 0,
                SizeZ = obj.Block?.Sz ?? 0,
                Front = obj.Front,
            });
        }
        LittleView.Fill(world, Infants);
        Scenes = world.Life?.Crime is { } crime && (crime.Plans.Count != 0 || crime.Cases.Count != 0)
            ? Crime.Scenes(world) : Array.Empty<CrimeScene>();
        DoorKnocks.Clear();
        double nowMin = world.Clock.Day * 1440 + world.Clock.Minute;
        foreach (var knock in world.DoorKnocks)
            if (nowMin - knock.Stamp <= 2.0) DoorKnocks.Add(knock);
        ActiveChunks.Clear();
        ActiveChunks.AddRange(world.ActiveChunks);
        Town = TownView.Of(world);
        Sky = Weathers.WeatherOf(world).Kind;
        Celsius = world.Town != null ? Seasons.TemperatureOf(world) : 12;
    }

    /// <summary>The same moment as another snapshot, for people a view adds of its own.</summary>
    public void CopyClock(SimSnapshot other) => (Frame, Day, Minute, TimeScale) = (other.Frame, other.Day, other.Minute, other.TimeScale);

    static Memory? Newest(Agent agent)
    {
        Memory? best = null;
        foreach (var m in agent.Memory)
            if (best is null || m.Day * 1440 + m.Minute >= best.Day * 1440 + best.Minute) best = m;
        return best;
    }
}

/// <summary>
/// The sim on its own .NET thread (in place of the browser's tick worker): fixed 50 ms substeps of
/// <see cref="SimLoop.Simulate"/>, a pace multiplier on real time, player input and world
/// replacement through a command queue, and a lock-free published snapshot for the view.
///
/// Publishing is a triple buffer, a double buffer with a hand-off slot: the sim fills its back
/// buffer, then swaps it into the hand-off slot with one atomic exchange; the view takes the newest
/// buffer from that slot with another. Neither side waits for the other, and a snapshot the view
/// holds is never written while it holds it.
///
/// The <see cref="World"/> belongs to the sim thread while it runs. Touch it from elsewhere only
/// through <see cref="Post"/> (or the helpers built on it), which run on the sim thread between substeps.
/// </summary>
public sealed class SimThread : IDisposable
{
    /// <summary>Real seconds per substep, as the TypeScript (time.ts SUBSTEP).</summary>
    public const double SUBSTEP = Time.SUBSTEP;
    /// <summary>Most substeps run for one wake-up; past that, time is dropped instead of spiralling.</summary>
    public const int MAX_CATCH_UP = 40;

    const int FRESH = 4;
    const int INDEX = 3;

    readonly SimSnapshot[] buffers = { new(), new(), new() };
    int back = 0;
    int ready = 1;
    int front = 2;

    readonly ConcurrentQueue<Func<World, World>> commands = new();
    readonly AutoResetEvent wake = new(false);
    World world;
    Thread? thread;
    volatile bool running;
    long frame;
    long substeps;
    long worldVersion;
    /// <summary>Which world a command is looking at (<see cref="SimSnapshot.WorldVersion"/> once it is published). Only for use inside one.</summary>
    public long CommandWorldVersion => worldVersion;
    double owed;
    double pace = 1;
    double publishedPace = 1;
    Exception? failure;

    public SimThread(World world)
    {
        this.world = world ?? throw new ArgumentNullException(nameof(world));
        Publish();
    }

    /// <summary>Real time runs this many times faster in the sim (0 holds it; the clock's timeScale still sets sim minutes per second).</summary>
    public double Pace
    {
        get => Volatile.Read(ref pace);
        set => Volatile.Write(ref pace, double.IsFinite(value) && value > 0 ? value : 0);
    }

    public bool IsRunning => running;

    /// <summary>How long one substep of the sim takes on its thread, in milliseconds (an eased average).</summary>
    public double SubstepMs => Volatile.Read(ref substepMs);
    double substepMs;

    /// <summary>What it has run since the start, in every world it had: sim minutes, substeps, and the time those took.</summary>
    public (double Minutes, long Steps, double Ms) Worked => (Volatile.Read(ref minutesRun), Volatile.Read(ref stepsRun), Volatile.Read(ref spentMs));
    double minutesRun, spentMs;
    long stepsRun;
    readonly Stopwatch stepClock = new();

    /// <summary>
    /// The exception a substep threw, if one did. The day stands still from then on, but commands still run, so the player
    /// can load a save: <see cref="ReplaceWorld"/> clears it.
    /// </summary>
    public Exception? Failure => Volatile.Read(ref failure);

    /// <summary>The next command that threw, oldest first, or null. It is dropped and the day goes on.</summary>
    public Exception? TakeFault() => faults.TryDequeue(out var fault) ? fault : null;
    readonly ConcurrentQueue<Exception> faults = new();
    volatile bool closed;

    /// <summary>The newest published snapshot. Keep it until the next call: it is not written while you hold it.</summary>
    public SimSnapshot Latest()
    {
        if ((Volatile.Read(ref ready) & FRESH) != 0)
        {
            front = Interlocked.Exchange(ref ready, front) & INDEX;
        }
        return buffers[front];
    }

    /// <summary>Run `command` on the sim thread before the next substep. It returns the world to keep.</summary>
    public void Post(Func<World, World> command)
    {
        // (The last frames of a game being shut may still ask for things.)
        if (closed) return;
        commands.Enqueue(command);
        try { wake.Set(); }
        catch (ObjectDisposedException) { }
    }

    bool held;

    /// <summary>One indivisible command between steps. Saves queue behind it, even
    /// during shutdown. Don't catch up time spent packing on the next wake.</summary>
    public void PostPaused(Func<World, World> command) => Post(current =>
    {
        held = true;
        return command(current);
    });

    /// <summary>Run `command` on the sim thread and hand its result back.</summary>
    public Task<T> Ask<T>(Func<World, T> command)
    {
        if (closed) return Task.FromCanceled<T>(new CancellationToken(true));
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post((current) =>
        {
            try
            {
                done.SetResult(command(current));
            }
            catch (Exception error)
            {
                done.SetException(error);
            }
            return current;
        });
        return done.Task;
    }

    /// <summary>The player's walk wish and the interact button (world.control).</summary>
    public void SetControl(double wishX, double wishZ, bool interact = false) => Post((current) =>
    {
        current.Control ??= new Control();
        current.Control.WishX = wishX;
        current.Control.WishZ = wishZ;
        if (interact) current.Control.Interact = true;
        return current;
    });

    /// <summary>Sim minutes per real second (the clock's pace; 0 holds the clock).</summary>
    public void SetTimeScale(double timeScale) => Post((current) =>
    {
        current.Clock.TimeScale = double.IsFinite(timeScale) && timeScale > 0 ? timeScale : 0;
        return current;
    });

    /// <summary>Swap in another world (a load, a new game). Time owed to the old one is dropped.</summary>
    public void ReplaceWorld(World next) => Post((_) =>
    {
        owed = 0;
        Volatile.Write(ref failure, null);
        // (Its walls and pieces at once: with the clock held no substep would publish them, and a walk asked for meanwhile
        // would go by the old world's.)
        BuildLife.PublishHousehold(next);
        return next;
    });

    /// <summary>The save text of the world as it stands between substeps.</summary>
    public Task<string> Save(string? savedAt = null) => Ask((current) => SaveFormat.SaveWorld(current, savedAt));

    public void Start()
    {
        if (thread != null) throw new InvalidOperationException("The sim thread is already started");
        running = true;
        thread = new Thread(Run) { IsBackground = true, Name = "Hearth sim" };
        thread.Start();
    }

    public void Stop()
    {
        running = false;
        wake.Set();
        thread?.Join();
        thread = null;
        // What was asked for just before (a save, then the window shut) is still answered.
        DrainCommands();
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        Stop();
        wake.Dispose();
    }

    void Run()
    {
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed.TotalSeconds;
        while (running)
        {
            var now = clock.Elapsed.TotalSeconds;
            try
            {
                Advance(now - last);
            }
            catch (Exception error)
            {
                Volatile.Write(ref failure, error);
            }
            last = held ? clock.Elapsed.TotalSeconds : now;
            // Sleep to the next substep, or until a command arrives.
            var pace = Pace;
            var wait = pace > 0 && Failure == null ? Math.Max(0, (SUBSTEP - owed) / pace) : 0.1;
            wake.WaitOne(TimeSpan.FromSeconds(Math.Min(wait, 0.1)));
        }
    }

    /// <summary>
    /// One wake-up: run the queued commands, then the whole substeps owed for `realSeconds` of wall
    /// time at the current pace, then publish. The thread calls this; tests and headless tools may
    /// call it directly instead of starting the thread.
    /// </summary>
    public void Advance(double realSeconds)
    {
        held = false;
        var changed = DrainCommands();
        if (Failure != null || held) owed = 0;
        else if (realSeconds > 0) owed += realSeconds * Pace;
        var ran = 0;
        while (owed >= SUBSTEP - 1e-9 && ran < MAX_CATCH_UP)
        {
            stepClock.Restart();
            SimLoop.Simulate(world, SUBSTEP);
            var ms = stepClock.Elapsed.TotalMilliseconds;
            Volatile.Write(ref spentMs, spentMs + ms);
            Volatile.Write(ref minutesRun, minutesRun + SUBSTEP * world.Clock.TimeScale);
            Volatile.Write(ref stepsRun, stepsRun + 1);
            Volatile.Write(ref substepMs, substepMs <= 0 ? ms : substepMs + (ms - substepMs) * 0.1);
            owed -= SUBSTEP;
            substeps += 1;
            ran += 1;
        }
        if (ran == MAX_CATCH_UP && owed >= SUBSTEP) owed = 0;
        var currentPace = Pace;
        var paceChanged = Math.Abs(currentPace - publishedPace) > 1e-9;
        if (ran > 0 || changed || paceChanged)
        {
            publishedPace = currentPace;
            Publish();
        }
    }

    bool DrainCommands()
    {
        var changed = false;
        while (commands.TryDequeue(out var command))
        {
            World next;
            try
            {
                next = command(world) ?? world;
            }
            catch (Exception error)
            {
                faults.Enqueue(error);
                continue;
            }
            if (!ReferenceEquals(next, world))
            {
                world = next;
                worldVersion += 1;
            }
            changed = true;
        }
        return changed;
    }

    void Publish()
    {
        frame += 1;
        var snapshot = buffers[back];
        snapshot.Fill(world, frame, substeps, Pace, worldVersion);
        back = Interlocked.Exchange(ref ready, back | FRESH) & INDEX;
    }
}

static class AgentSnapshotLive
{
    /// <summary>The tone of the conversation they are in (looked for each snapshot, so without a list or a closure made).</summary>
    static string? ToneAround(World world, string id)
    {
        if (world.Society is { } society)
            foreach (var group in society.Groups) if (group.MemberIds.Contains(id)) return group.Tone;
        return null;
    }

    /// <summary>Live mode's part of a snapshot: the conversation beat, what is in hand, autonomy and why.</summary>
    public static AgentSnapshot WithLive(this AgentSnapshot snap, World world, Agent agent)
    {
        if (world.LifeOff || agent.Life == null) return snap;
        var talk = Chatter.ViewOf(world, agent);
        return snap with
        {
            TalkTopic = talk?.Topic,
            TalkLabel = talk?.Label ?? "",
            TalkLine = talk?.Line ?? "",
            TalkReaction = talk?.Reaction ?? "",
            TalkSay = talk?.Say ?? "",
            TalkSpeaker = talk?.Speaker ?? false,
            TalkStamp = talk?.Stamp ?? -1,
            ReactKind = agent.Life.React?.Kind,
            ReactTarget = agent.Life.React?.TargetId,
            ReactStamp = agent.Life.React?.At ?? -1,
            Held = Live.Held(world, agent),
            UseLabel = agent.Action is { Type: "use" } use ? use.Label : null,
            TalkTone = ToneAround(world, agent.Id),
            Touch = Touches.Of(world, agent),
            LingerAt = agent.Channels?.Posture is { Type: "linger" } linger ? Happenings.EventById(world, linger.EventId)?.Kind : null,
            Nature = agent.Traits,
            NamedTraits = agent.Life.Traits?.ToArray() ?? Array.Empty<string>(),
            SelfDirected = Autonomy.PlayingSelf(agent),
            Autonomy = Autonomy.LevelOf(agent),
            WhyWhat = agent.Life.WhyWhat,
            Why = agent.Life.Why,
        };
    }
}
