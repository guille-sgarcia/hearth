using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Godot;
using Hearth.Anim;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.View;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.Play;

/// <summary>
/// One <see cref="Person"/> per agent in the snapshot (syncCharacters and updateCharacter in the web
/// build). Figures take a second or two each to cut, so they are built on a builder thread, one at a
/// time, nearest the player first; a figure whose look changes is rebuilt there and swapped in.
/// </summary>
public partial class PeopleView : Node3D
{
    sealed partial class Rig
    {
        public required string Id;
        public Person? Person;
        public CoreLook? LookRef;
        public string WantKey = "";
        /// <summary>The life stage the figure is drawn at.</summary>
        public string Stage = "";
        public string BuiltKey = "";
        /// <summary>The render map of the look the figure shows (for <see cref="LookRoute"/>).</summary>
        public Dictionary<string, string>? ShownFlat;
        /// <summary>A one-key morph whose ends are still being shaped: asked again each frame.</summary>
        public People.LookData.Appearance? Morphing;
        public string MorphKey = "";
        public bool Queued;
        /// <summary>One of those who are drawn at all (<see cref="MaxFigures"/>).</summary>
        public bool Counted;
        /// <summary>The last figure asked for could not be cut.</summary>
        public bool Failed;
        /// <summary>This figure has just come and has not been stood in its place yet.</summary>
        public bool Fresh;
        /// <summary>They were out of sight (in a cab): shown again, wherever that is, they come as anyone who was not here.</summary>
        public bool WasHidden;
        /// <summary>It has gone on from the figure they had, just as that stood: it is not to be stood anywhere first.</summary>
        public bool Took;
        /// <summary>Sat out on a shaped lawn (<see cref="SoleHeight"/>).</summary>
        public bool OnGrass;
        /// <summary>Up on a machine that stands out on a shaped lawn, or on the way onto it.</summary>
        public bool OnDeck;
        /// <summary>The figure there is of someone in the world before this one, who looked otherwise: nobody is shown until theirs is there.</summary>
        public bool Stale;
        public float Floor;
        /// <summary>Where and when the floor was last felt for: it is asked again when they have moved, or a moment later.</summary>
        public (float X, float Z, float Story, bool Standing) FloorAt = (float.NaN, 0, 0, false);
        public double FloorTime;
        /// <summary>At work, or on the step to or from it: where they are drawn.</summary>
        public Vector2? ToWork;
        public bool Seen;
        public double MemoryStamp = -1;
        public double TalkStamp = -1;
        public (string? Kind, double At) React = (null, -1);
        /// <summary>Eyes on whoever they reacted to, for a moment (null: looking anywhere but).</summary>
        public string? ReactLook;
        public float ReactLeft;
        /// <summary>The use under way (piece and clip), its own throw of the dice, and the top it is done at.</summary>
        public string? Using;
        public double Roll;
        public float? Top;
        public string? Glance;
        public float GlanceLeft;
        /// <summary>The cover over them, asleep.</summary>
        public DuvetView? Duvet;
        /// <summary>Where they would stand of themselves, and the touch they were last at (a new stamp is a new one).</summary>
        public (Vector2 At, float Yaw, PoseKind Kind) Home;
        public double TouchStamp = double.NaN;
        /// <summary>How far they have made way for two at a touch.</summary>
        public Vector2 Give;
        /// <summary>The piece and what is done there, and the bench's act, that the things in hand were last asked for.</summary>
        public (string? Id, string? Clip) Brought;
        public string? BroughtFor;
        public Person? SeenAs;
        /// <summary>The car they get into: whether they are at it already, where they came from and how they stood (the world's), and where the car was.</summary>
        public CabStage? Boards;
        public Vector2 CameFrom;
        public float CameTurned, Pavement;
        public Vector3? CabWas;
    }

    /// <summary>The cars, for whoever rides in one (null: riders are not drawn).</summary>
    public ICabs? Cabs { get; set; }
    readonly Random _random = Person.Seed is { } seed ? new Random(seed) : new Random();
    double _clock, _dt;
    ulong _lastTicks;

    readonly Dictionary<string, Rig> _rigs = new();
    readonly Dictionary<string, ObjectSnapshot> _objects = new();
    readonly BlockingCollection<(string Id, People.LookData.Appearance Look, string Key, int Style, bool Gently)> _jobs = new();
    readonly ConcurrentQueue<(string Id, Person? Person, string Key)> _done = new();
    /// <summary>The render map of each look queued, by its key (what a figure built from it shows).</summary>
    readonly Dictionary<string, Dictionary<string, string>> _flats = new();
    readonly bool _threaded;
    Thread? _builder;
    int _pending;
    /// <summary>A figure was cut (its id, and the milliseconds it took on its thread): for the bench.</summary>
    public static event Action<string, double>? Landed;
    readonly ConcurrentDictionary<string, double> _took = new();
    /// <summary>Print where each figure's time went (<c>--timings</c>).</summary>
    public static bool Timings;
    static int _allPending;
    /// <summary>Residents (they keep their shapes) waited for: passers-by are cut once these are in, or everybody comes late.</summary>
    static int _residentsPending;
    /// <summary>Figures waiting or being built in every people view (residents and passers-by).</summary>
    public static int Pending => Volatile.Read(ref _allPending);
    // Per-build note (time and garbage) written on the build thread, printed when the figure lands.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _notes = new();
    long _objectsFrame = -1;

    /// <summary>Someone's foot strikes the ground: who, and where (world).</summary>
    public event Action<string, Vector3>? Footfall;

    /// <summary>Figures waiting to be built or being built.</summary>
    public int BuildQueue
    {
        get
        {
            int n = Volatile.Read(ref _pending);
            // (A morph still being shaped has its exact cut to come.)
            // (And one whose full meshes are being read is not yet what it will be.)
            foreach (var rig in _rigs.Values) if ((rig.Morphing != null || rig.Person?.Figure?.NearPending == true) && !rig.Queued) n++;
            return n;
        }
    }

    /// <summary>
    /// Figures keep their meshes' arrays packed, a few megabytes each, so a shape change starts to show in
    /// a fraction of a second. Off for people whose looks never change (the passers-by).
    /// </summary>
    public bool KeepsShapes { get; init; } = true;

    /// <summary>Where the beds are drawn (null: they are taken to be of the usual height).</summary>
    public BedFinder? Beds { get; set; }

    Person Build(People.LookData.Appearance look, int style) => Cut(look, KeepsShapes, style);

    ulong _began, _framesBefore;
    bool _saidDrawn, _saidAll;
    readonly int[] _origins = new int[3];

    /// <summary>One line when the place is first drawn and one when everybody who lives here is in it: nobody waits for them, so the two are apart.</summary>
    void SayHowLong()
    {
        if (_saidAll || !KeepsShapes) return;
        var now = Godot.Time.GetTicksMsec();
        if (!_saidDrawn && LaneBatches.Frames() > _framesBefore + 1)
        {
            _saidDrawn = true;
            GD.Print($"People: the house is drawn {(now - _began) / 1000.0:0.0} s after it was opened ({now / 1000.0:0.0} s after the game was started), {Built} of {Agents} people in it");
        }
        if (!_saidDrawn || Agents == 0 || Built < Agents) return;
        _saidAll = true;
        GD.Print($"People: all {Agents} are there {(now - _began) / 1000.0:0.0} s after it was opened ({now / 1000.0:0.0} s after the game was started): {_origins[(int)Origin.Shipped]} came with the game, {_origins[(int)Origin.Kept]} kept from before, {_origins[(int)Origin.Cut]} cut here");
    }

    /// <summary>A person of this look, from the figure cache or cut and put there (any thread), drawn at a step of the style (null: the setting's).</summary>
    public static Person Cut(People.LookData.Appearance look, bool keepsShapes, int? style = null)
    {
        using var drawn = Style.For(style ?? Style.Step);
        using var cached = FigureCache.Open();
        if (!keepsShapes) return Person.Build(look);
        using (MeshSource.Packing()) return Person.Build(look);
    }
    /// <summary>Agents with a figure in the world.</summary>
    public int Built { get; private set; }
    public int Agents => Math.Min(_rigs.Count, MaxFigures);
    /// <summary>At most this many figures are built (a debugging and memory cap).</summary>
    public int MaxFigures { get; set; } = int.MaxValue;
    /// <summary>These are drawn before the rest when only some can be (<c>--faces=ID,ID</c>).</summary>
    public HashSet<string> Faces { get; } = new();
    int _cut;
    /// <summary>The step of the style everyone is wanted at.</summary>
    int _style = Style.Step;

    public PeopleView(bool threaded = true)
    {
        Name = "People";
        _threaded = threaded;
        (_began, _framesBefore) = (Godot.Time.GetTicksMsec(), LaneBatches.Frames());
    }

    public override void _Ready()
    {
        // The asset is loaded here, once, so the builder never races to load it.
        HumanAsset.Load();
        FigureShaders.Ready();
        FittingShaders.Ready(this);
        Person.Copied = Hearth.Build.HomeCopies.AddHeld;
        // While figures are cut beside the game, full collections run beside it too rather than stop it.
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
        Figure.Lines = Math.Max(720, GetTree().Root.Size.Y);
        if (!_threaded) return;
        _builder = new Thread(BuildLoop) { IsBackground = true, Name = "Hearth figures", Priority = ThreadPriority.BelowNormal };
        Builders.Add(_builder);
        Views.Add(this);
        _builder.Start();
        Hearth.Hud.PicturePanel.PeopleLookChanged += OnPeopleLookChanged;
    }

    void OnPeopleLookChanged(int _)
    {
        foreach (var rig in _rigs.Values)
        {
            rig.BuiltKey = "";
            rig.WantKey = "";
            rig.ShownFlat = null;
        }
    }

    public override void _ExitTree()
    {
        Hearth.Hud.PicturePanel.PeopleLookChanged -= OnPeopleLookChanged;
        _closing = true;
        _jobs.CompleteAdding();
    }
    /// <summary>The figure builders of every view there has been (two or three in a run), and the views.</summary>
    static readonly List<Thread> Builders = new();
    static readonly List<PeopleView> Views = new();

    /// <summary>The game closes and the builders are done: whoever was cut but never joined the street belongs to no scene that would free them.</summary>
    public static void DropWaiting()
    {
        foreach (var view in Views)
            while (view._done.TryDequeue(out var done)) done.Person?.Free();
        Views.Clear();
    }
    /// <summary>No figure is being cut or read back.</summary>
    public static bool Idle => Builders.TrueForAll((one) => !one.IsAlive) && Figure.NoneReading;
    volatile bool _closing;

    long _loose;

    void BuildLoop()
    {
        foreach (var job in _jobs.GetConsumingEnumerable())
        {
            while (!KeepsShapes && !_closing && Volatile.Read(ref _residentsPending) > 0) Thread.Sleep(30);
            // The view is gone: what still waits is nobody's.
            if (_closing)
            {
                Interlocked.Decrement(ref _pending);
                Interlocked.Decrement(ref _allPending);
                if (KeepsShapes) Interlocked.Decrement(ref _residentsPending);
                continue;
            }
            try
            {
                Quiet.Gentle = job.Gently;
                Quiet.Pool();
                var allocated = GC.GetTotalAllocatedBytes();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var person = Build(job.Look, job.Style);
                person.DrawnAs = job.Style;
                _took[job.Id] = clock.Elapsed.TotalMilliseconds;
                _notes[job.Id] = $"{person.Figure.Origin switch { Origin.Shipped => "came with the game", Origin.Kept => "kept from before", _ => "cut here" }}: {clock.Elapsed.TotalMilliseconds:0} ms, {(GC.GetTotalAllocatedBytes() - allocated) / (1024.0 * 1024.0):0} MB allocated";
                if (Timings) GD.Print($"Cut {job.Id}: {string.Join(", ", System.Linq.Enumerable.Select(Figure.LastBuild, (l) => $"{l.Key} {l.Value:0}"))} | {Prof.Report()}");
                _done.Enqueue((job.Id, person, job.Key));
                // (One read back from disk leaves little behind: not worth stopping for each time.)
                _loose += GC.GetTotalAllocatedBytes() - allocated;
                if (_jobs.Count == 0 || _loose > 400L << 20) { _loose = 0; Tidy(_jobs.Count == 0 && !job.Gently); }
            }
            catch (Exception error)
            {
                GD.PushError($"Could not build {job.Id}: {error.Message}");
                // (Handed over all the same: left waiting, they were never drawn again, whatever they wore next.)
                _done.Enqueue((job.Id, null, job.Key));
            }
        }
    }

    /// <summary>
    /// A build makes a few hundred megabytes of short-lived arrays, many of them on the large object
    /// heap, which the collector only sweeps in a full collection; left alone, the heap grew past 2 GB
    /// while the lane's figures were cut, and the Godot objects those arrays fed (meshes' arrays, images)
    /// waited for their finalizers. So after each build a background full collection (short pauses), and
    /// once the queue is empty a compacting one, which hands the space back.
    /// </summary>
    static void Tidy(bool last)
    {
        if (last)
        {
            // (Compacting stops every thread, the picture's too: only when there is a lot to hand back.)
            GC.Collect(2, GCCollectionMode.Forced, blocking: false);
            var info = GC.GetGCMemoryInfo();
            if (info.FragmentedBytes > 256L << 20)
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                info = GC.GetGCMemoryInfo();
            }
            GD.Print($"People: figures cut; managed live {info.PromotedBytes / (1024 * 1024)} MB of a {info.HeapSizeBytes / (1024 * 1024)} MB heap ({info.FragmentedBytes / (1024 * 1024)} MB fragmented)");
        }
        else GC.Collect(2, GCCollectionMode.Forced, blocking: false);
    }

    /// <summary>Where a person is drawn (their smoothed feet), or null before they are built.</summary>
    public Vector3? DrawnAt(string id) => _rigs.TryGetValue(id, out var rig) && rig.Person is { } p && p.Visible ? p.Position : null;
    /// <summary>They are built as they look now, seen or not (at work, say).</summary>
    public bool Has(string id) => _rigs.TryGetValue(id, out var rig) && rig.Person != null && !rig.Stale;
    public Vector3? FaceAt(string id) => _rigs.TryGetValue(id, out var rig) && rig.Person is { Visible: true } p ? p.HeadWorld : null;

    public IEnumerable<(string Id, Person Person)> People()
    {
        foreach (var rig in _rigs.Values) if (rig.Person is { } p && p.Visible) yield return (rig.Id, p);
    }

    /// <summary>Draw this snapshot: add, rebuild, place and pose everyone; fill the bodies for the doors.</summary>
    public void Sync(SimSnapshot snap, string? controlledId, Vector3 near, LaneState state)
    {
        if (snap.Frame != _objectsFrame)
        {
            _objectsFrame = snap.Frame;
            _objects.Clear();
            foreach (var obj in snap.Objects) _objects[obj.Id] = obj;
            KeepSides(snap);
        }
        foreach (var rig in _rigs.Values) rig.Seen = false;
        var ticks = Godot.Time.GetTicksMsec();
        _dt = _lastTicks == 0 ? 0 : Math.Min(0.25, (ticks - _lastTicks) / 1000.0);
        _lastTicks = ticks;
        _clock += _dt;

        // Another world has been put in: nobody goes from where they were in the last to where they are in this. Each is stood, sat or laid
        // there at once, as someone who has just come, and one who looked otherwise there is not shown as they were.
        bool another = _elsewhere || _world != long.MinValue && snap.WorldVersion != _world;
        _world = snap.WorldVersion; _elsewhere = false;
        if (another) Begin();

        // The setting for how people are drawn has moved: everyone is looked at again, as if their look were new. They keep the figure
        // they have until the other one is there, cut or read back on the builder's thread, and one a frame is put in its place.
        if (_style != Style.Step)
        {
            _style = Style.Step;
            foreach (var rig in _rigs.Values) rig.LookRef = null;
        }
        // New faces and new looks go on the build queue, the controlled one and the nearest first.
        List<(float, Rig, CoreLook)>? wanted = null;
        foreach (var agent in snap.Agents)
        {
            if (!_rigs.TryGetValue(agent.Id, out var rig)) _rigs[agent.Id] = rig = new Rig { Id = agent.Id };
            rig.Seen = true;
            if (!ReferenceEquals(rig.LookRef, agent.Appearance) || rig.Stage != agent.DrawnStage || !rig.Counted && agent.Id == controlledId)
            {
                rig.LookRef = agent.Appearance;
                bool older = rig.Stage != "" && rig.Stage != agent.DrawnStage;
                rig.Stage = agent.DrawnStage;
                var key = $"{LookBridge.KeyOf(agent.Appearance)}|{rig.Stage}|{_style}";
                if (key != rig.WantKey || !rig.Counted && agent.Id == controlledId)
                {
                    rig.WantKey = key;
                    // On a figure in the world, paint and height are set in place and one shape key
                    // morphs at once (the creator's fast path); only the rest waits for a new figure.
                    if (!older && !rig.Queued && rig.Person is { } now && rig.Wears == Costume.Own && now.DrawnAs == _style && TakeInPlace(rig, agent.Appearance, key))
                    {
                        if (another) rig.Stale = rig.BuiltKey != key;
                        continue;
                    }
                    if (another) rig.Stale = rig.Person != null;
                    if (!rig.Queued)
                    {
                        var d = agent.Id == controlledId ? -2 : Faces.Contains(agent.Id) ? -1 : new Vector2((float)agent.X - near.X, (float)agent.Z - near.Z).Length();
                        (wanted ??= new()).Add((d, rig, agent.Appearance));
                    }
                }
            }
        }
        // Gone from the world: gone from the street. (Before the new are counted: with a limit to how many are drawn, a lane of other people found it full of those who had just gone.)
        List<string>? gone = null;
        foreach (var rig in _rigs.Values) if (!rig.Seen) (gone ??= new()).Add(rig.Id);
        if (gone != null)
        {
            foreach (var id in gone)
            {
                if (_rigs[id].Counted) _cut--;
                _rigs[id].Duvet?.Release();
                Away(_rigs[id]);
                _rigs[id].Person?.QueueFree();
                _rigs[id].Dressed?.QueueFree();
                foreach (var costume in _rigs[id].Costumes) if (costume != _rigs[id].Person) costume?.QueueFree();
                _rigs.Remove(id);
            }
        }
        if (wanted != null)
        {
            wanted.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            foreach (var (_, rig, look) in wanted)
            {
                // (Whoever is played is always drawn.)
                if (!rig.Counted && _cut >= MaxFigures && rig.Id != controlledId) continue;
                if (!rig.Counted) _cut++;
                rig.Counted = true;
                Queue(rig, look);
            }
        }
        TakeBuilt(snap);
        Person.FetchNext();
        foreach (var rig in _rigs.Values) if (rig.Morphing != null) StepMorph(rig);

        if (snap.TimeScale > 0) _minutesASecond = snap.TimeScale;
        _stopped = snap.TimeScale <= 0;
        state.Bodies.Clear();
        Look();
        Meet(snap);
        var built = 0;
        foreach (var agent in snap.Agents)
        {
            var rig = _rigs[agent.Id];
            Bring(rig, agent);
            Train(rig, agent);
            Washroom(rig, agent);
            Settle(rig, agent, snap);
            Reach(rig, agent);
            Runs(rig, agent);
            Mount(rig);
            Bathe(rig, agent);
            if (rig.Person is not { } person)
            {
                // (Nothing more is coming for them: whoever waits for everybody need not wait on.)
                if (rig.Failed) built++;
                continue;
            }
            if (!rig.Stale) built++;
            Place(rig, person, agent, snap);
            AtHome(rig, person, agent);
            // (A node added now is not processed before the next frame, and one still at the world's middle counts as out of
            // sight: whoever changed clothes was gone for a tenth of a second.)
            if (rig.Fresh && person.Visible)
            {
                rig.Fresh = rig.Took = false;
                person.Appear();
            }
            if (person.Visible) state.Bodies.Add(person.Position);
        }
        Built = built;
        Answer((float)_dt);
        SayHowLong();
    }

    long _world = long.MinValue;

    /// <summary>The next people it is told of are another world's, whatever their names (a view whose people are not the snapshot's own is told so).</summary>
    public void Arrive() => _elsewhere = true;
    bool _elsewhere;

    /// <summary>Everyone is as if they had just come: what was going on between them is over, and none of them is on the way from where they were.</summary>
    void Begin()
    {
        foreach (var touch in _touches) touch.Release();
        _touches.Clear();
        foreach (var rig in _rigs.Values)
        {
            rig.Fresh = true; rig.Took = false;
            rig.MemoryStamp = rig.TalkStamp = -1; rig.React = (null, -1); rig.ReactLook = rig.Glance = rig.Using = null; rig.TouchStamp = double.NaN;
            rig.Boards = null; rig.CabWas = null;
            rig.Give = Vector2.Zero; rig.FloorAt = (float.NaN, 0, 0, false);
            rig.Duvet?.Release(); rig.Duvet = null; rig.SeenAs = null;
            Leave(rig);
        }
    }

    /// <summary>Figures cut and put in the world so far (new people and new looks).</summary>
    public int Cuts { get; private set; }

    /// <summary>Looks shown in place (a repaint, a height or a live morph) rather than cut again.</summary>
    public int Edits { get; private set; }

    /// <summary>
    /// Show a new look on the figure in the world where it can (<see cref="LookRoute"/>): true when it
    /// was set in place, or a morph was started that cuts the figure exactly once it is on.
    /// </summary>
    bool TakeInPlace(Rig rig, CoreLook look, string key)
    {
        if (rig.Person is not { Figure: not null } person || rig.ShownFlat is not { } shown) return false;
        var flat = LookPalette.Flat(look.ToRender());
        var route = LookRoute.Of(shown, flat);
        if (route == LookRouteKind.Cut) return false;
        if (route == LookRouteKind.Same) { rig.BuiltKey = key; return true; }
        // (A morph already running for another key cannot take this one.)
        if (rig.Morphing != null || person.Figure.Live != null) return false;
        var drawn = LookBridge.ToDrawn(look, rig.Id, rig.Stage);
        var done = person.Edit(drawn);
        if (done == Figure.Edited.Rebuild) return false;
        Edits++;
        if (route == LookRouteKind.InPlace && done == Figure.Edited.Done)
        {
            rig.BuiltKey = key;
            rig.ShownFlat = flat;
            return true;
        }
        // One shape key: the exact figure is cut behind the morph, once it is on (cut beside it, the two
        // fought over the cores and the morph came late).
        rig.MorphKey = key;
        if (done == Figure.Edited.Waiting) rig.Morphing = drawn;
        else Queue(rig, look);
        return true;
    }

    /// <summary>A morph waiting for its ends: put it on once they are shaped (a cut that lands first wins).</summary>
    void StepMorph(Rig rig)
    {
        if (rig.Wears != Costume.Own || rig.Person is not { } person || rig.Morphing is not { } drawn || rig.WantKey != rig.MorphKey)
        {
            rig.Morphing = null;
            return;
        }
        var done = person.Edit(drawn);
        if (done == Figure.Edited.Waiting) return;
        rig.Morphing = null;
        if (!rig.Queued && rig.LookRef != null) Queue(rig, rig.LookRef);
    }

    void Queue(Rig rig, CoreLook look)
    {
        rig.Queued = true;
        _flats[rig.WantKey] = LookPalette.Flat(look.ToRender());
        Send(rig.Id, LookBridge.ToDrawn(look, rig.Id, rig.Stage), rig.WantKey);
    }

    void Send(string id, People.LookData.Appearance drawn, string key)
    {
        Interlocked.Increment(ref _pending);
        if (KeepsShapes) Interlocked.Increment(ref _residentsPending);
        Interlocked.Increment(ref _allPending);
        bool gently = _rigs.GetValueOrDefault(id)?.Person != null;
        if (_threaded) _jobs.Add((id, drawn, key, _style, gently));
        else _sync.Enqueue((id, drawn, key, _style));
    }
    readonly Queue<(string Id, People.LookData.Appearance Look, string Key, int Style)> _sync = new();

    void TakeBuilt(SimSnapshot snap)
    {
        // Without the builder thread, one figure a frame.
        if (!_threaded && _sync.Count > 0)
        {
            var job = _sync.Dequeue();
            var person = Build(job.Look, job.Style);
            person.DrawnAs = job.Style;
            _done.Enqueue((job.Id, person, job.Key));
        }
        while (_done.TryDequeue(out var done))
        {
            Interlocked.Decrement(ref _pending);
            if (KeepsShapes) Interlocked.Decrement(ref _residentsPending);
            Interlocked.Decrement(ref _allPending);
            if (_took.TryRemove(done.Id, out var took)) Landed?.Invoke(done.Id, took);
            if (TookCostume(_rigs.GetValueOrDefault(done.Id), done.Id, done.Person, done.Key)) break;
            if (!_rigs.TryGetValue(done.Id, out var rig))
            {
                done.Person?.Free();
                continue;
            }
            rig.Queued = false;
            rig.Failed = done.Person == null;
            bool wasStale = rig.Stale;
            // (One asked for in the world before is not them either.)
            if (done.Person == null || rig.WantKey == done.Key) rig.Stale = false;
            if (done.Person == null)
            {
                // It could not be cut (said where it broke): they keep the figure they had until their look changes.
                if (rig.WantKey != done.Key && rig.LookRef != null) Queue(rig, rig.LookRef);
                continue;
            }
            Cuts++;
            _origins[(int)done.Person.Figure.Origin]++;
            GD.Print($"People: {done.Id} {(_notes.TryRemove(done.Id, out var note) ? note : "?")}, managed heap {GC.GetTotalMemory(false) / (1024 * 1024)} MB");
            // (In a towel just now: the new clothes wait where the old ones did.)
            bool beside = rig.Wears != Costume.Own;
            var old = beside ? rig.Dressed : rig.Person;
            var person = done.Person;
            // (In the same world, and seen as themselves: the new figure goes on from the very pose and touch of the old.)
            bool goesOn = old != null && !beside && !wasStale && !rig.Fresh;
            Settle(rig, person, done.Id);
            if (beside) { rig.Dressed = person; person.Visible = false; }
            else { rig.Person = person; rig.Fresh = true; }
            rig.BuiltKey = done.Key;
            rig.Morphing = null;
            rig.ShownFlat = _flats.GetValueOrDefault(done.Key);
            if (_flats.Count > 4 * Math.Max(8, _rigs.Count)) _flats.Clear();
            var since = Godot.Time.GetTicksUsec();
            using (Prof.Lap("arrive")) AddChild(person);
            LongFrames.Did($"{done.Id} came in", since);
            if (old != null)
            {
                if (goesOn)
                {
                    person.TakeFrom(old); rig.Took = true;
                    // (Out of the water a moment ago: their hair is as wet on the new figure.)
                    if (rig.WetShown > 0) person.Figure.Wet(rig.WetShown);
                }
                else person.MoveTo(old.Position.X, old.Position.Z, old.Rotation.Y);
                old.QueueFree();
            }
            // The look moved on while this one was cut: cut the newer one.
            if (rig.WantKey != done.Key && rig.LookRef != null) Queue(rig, rig.LookRef);
            // While only the loading page is drawn, give all the residents already
            // read from disk to the renderer together. In play, still one a frame.
            if (!KeepsShapes || !Preparing.Joining) break;
            Preparing.Between();
        }
    }

    // Whose eye it is, this frame.
    Camera3D? _camera;
    Vector3 _eye;
    readonly Plane[] _frustum = new Plane[6];

    void Look()
    {
        _camera = GetViewport()?.GetCamera3D();
        if (_camera == null) return;
        _eye = _camera.GlobalPosition;
        var planes = _camera.GetFrustum();
        for (var i = 0; i < 6 && i < planes.Count; i++) _frustum[i] = planes[i];
    }

    /// <summary>
    /// How often a person is posed: every frame near by, thirty times a second across the street, fifteen down the lane
    /// (a step there is under a pixel or two), and ten when out of the picture, where only a shadow might show.
    /// </summary>
    void Attend(Person person)
    {
        if (_camera == null) return;
        var middle = person.Position + new Vector3(0, 0.9f, 0);
        var away = middle.DistanceTo(_eye);
        var seen = true;
        foreach (var plane in _frustum) if (plane.DistanceTo(middle) > 1.5f) { seen = false; break; }
        // (A hair under the step, so it lands on every second or fourth frame at 60, not every third or fifth.)
        person.Every = !seen ? 0.095f : away > 45 ? 0.062f : away > 22 ? 0.03f : 0;
        person.Afar = Math.Clamp((away - 2.8f) / 5.5f, 0, 1);
        if (person.Figure is { } figure) figure.TeethBack = 0.0030f * Math.Clamp((away - 4f) / 4f, 0, 1);
        person.FaceHidden = away > Figure.FaceReach || !seen;
    }

    /// <summary>The full meshes only for those the camera is near (<see cref="Figure.KeepNear"/>).</summary>
    void KeepNear(Rig rig, Person person)
    {
        if (person.Figure is not { } figure) return;
        var away = _camera == null ? 0 : person.Visible ? person.Position.DistanceTo(_eye) : float.PositiveInfinity;
        figure.UseDistantShade(PictureSettings.Applied == PictureQuality.Medium);
        figure.KeepNear(away);
        // (Their file is gone or spoilt: a new cut makes it again.)
        if (figure.NearLost && !rig.Queued && !rig.Failed && rig.LookRef != null) Queue(rig, rig.LookRef);
    }

    /// <summary>
    /// The sim puts whoever begins a shift at their place at once: they are seen to walk the step or two there, and back
    /// from the piece (<see cref="WorkSpots"/>) to where the sim has them when it is over.
    /// </summary>
    void ToWork(Rig rig, Person person, in AgentSnapshot agent, ref Placement place)
    {
        var at = WorkSpots.Of(agent) != null;
        if (!at && rig.ToWork == null) return;
        var goal = new Vector2(place.X, place.Z);
        if (rig.ToWork is not { } from)
        {
            from = new Vector2(person.Position.X, person.Position.Z);
            if (rig.Fresh || !person.Visible || from.DistanceTo(goal) > 4) from = goal;
        }
        var way = goal - from;
        if (way.Length() > (at ? 0.03f : 0.12f) && way.Length() < 4)
        {
            // (Away from it they are already walking: a little quicker than that, to be where they are.)
            from = from.MoveToward(goal, (float)_dt * (at ? 1.1f : 2.4f));
            (place.X, place.Z, place.Yaw, place.Kind) = (from.X, from.Y, MathF.Atan2(way.X, way.Y), PoseKind.Idle);
            rig.ToWork = from;
        }
        else rig.ToWork = at ? goal : null;
    }

    void Place(Rig rig, Person person, in AgentSnapshot agent, SimSnapshot snap)
    {
        var place = Placing.Of(agent, snap, _objects);
        InShower(rig, ref place);
        AtStation(rig, agent, ref place);
        AtBed(rig, agent, ref place);
        InWashroom(rig, ref place);
        InNook(rig, ref place);
        CabSeat inCar = default;
        var rides = place.Hidden && Cabs is { } cabs && cabs.Seat(rig.Id, out inCar);
        if (rides) place = InCab(rig, person, inCar);
        else { rig.Boards = null; rig.CabWas = null; }
        person.Puppet.Grown = agent.Grown && Growth.Grown(person.Look);
        person.Visible = !place.Hidden && !rig.Stale;
        KeepNear(rig, person);
        if (place.Hidden) { rig.Duvet?.Release(); rig.Duvet = null; rig.WasHidden = true; return; }
        if (rig.WasHidden) (rig.WasHidden, rig.Fresh, rig.Took) = (false, true, false);
        var story = (float)agent.Story;
        Attend(person);
        if (Posted.TryGetValue(rig.Id, out var post))
        {
            if ((post.To - post.At).LengthSquared() > 1e-4f) (post.Yaw, post.At) = (MathF.Atan2(post.To.X - post.At.X, post.To.Y - post.At.Y), post.At.MoveToward(post.To, (float)_dt * 0.95f));
            Posted[rig.Id] = post;
            place = new Placement { X = post.At.X, Z = post.At.Y, Yaw = post.Yaw, Kind = PoseKind.Idle };
            story = 0;
        }
        var standing = place.Kind is PoseKind.Idle or PoseKind.Walk or PoseKind.Talk or PoseKind.Work;
        // Sat out on a shaped lawn: the seat where its piece stands, each foot on its own grass.
        rig.OnDeck = false;
        rig.OnGrass = !rides && (place.Kind == PoseKind.Sit && !place.OnBed || OnFloor.GetValueOrDefault(rig.Id)) && story == 0 && Occupy.WalkField().Terrain.Count > 0 &&
            Hearth.Core.Sim.Layout.InsideClosedHouse(place.X, place.Z) == null;
        if (rig.OnGrass) place.Floor = (float)Occupy.SeatGround(place.X, place.Z);
        float floor;
        if (place.Floor is { } given) floor = given;
        else
        {
            var at = rig.FloorAt; var (fx, fz) = place.Feet ?? (place.X, place.Z);
            // (In the shower and on a machine, the room's floor: felt for under them it would be the tray, the bench or the deck.)
            if ((rig.Tray != null || rig.Training != null || rig.Bath != null || rig.Toilet != null) && agent.ObjectId is { } tray && _objects.TryGetValue(tray, out var bath))
            {
                floor = rig.TrayFloor ??= FloorUnder((float)bath.UseX, (float)bath.UseZ, story, rig.Floor, true, false);
                // (Out on a shaped lawn: in a tub or on a machine, the level it stands on; before a grill or a plant, the grass where they stand themselves.)
                if (OnBareLawn(bath, story, floor))
                {
                    bool before = rig.Training is { Station.Up: <= 0 };
                    floor = (float)(before ? Occupy.TerrainHeight(fx, fz) : Occupy.SeatGround(bath.X, bath.Z));
                    rig.FloorAt = (fx, fz, story, standing);
                    rig.OnDeck = rig.Training is { Station.Up: > 0 };
                }
            }
            else if (at.Story == story && at.Standing == standing && MathF.Abs(at.X - fx) + MathF.Abs(at.Z - fz) < 0.01f && _clock - rig.FloorTime < 0.5) floor = rig.Floor;
            else
            {
                floor = FloorUnder(fx, fz, story, rig.Floor, standing, agent.Climbing);
                rig.FloorAt = (fx, fz, story, standing);
                rig.FloorTime = _clock;
            }
        }
        ToWork(rig, person, agent, ref place);
        var x = place.X;
        var z = place.Z;
        var yaw = place.Yaw;
        MadeBed? made = null;
        if (place.InBed)
        {
            // The back on the mattress and the head on the pillow of the bed that is drawn there.
            if ((made = Beds?.Of(agent.ObjectId ?? "")) is { } bed)
            {
                (x, z) = person.LieOn(bed.Shape, floor, bed.Duvet != null);
                yaw = bed.Shape.Yaw;
            }
            else
            {
                // On the bare floor: curled up on one side, the head on an arm. (The last bed's length and cover were kept.)
                person.BedHeight = place.Seat;
                person.Puppet.PillowRise = 0.08f;
                (person.Puppet.Posing.Covered, person.Puppet.Posing.LegRoom) = (false, 0.5f);
            }
        }
        if (OnFloor.TryGetValue(rig.Id, out bool down) && down) (place.Kind, place.Seat) = (PoseKind.Sit, Little.FloorSeat);
        rig.Home = (new Vector2(x, z), yaw, place.Kind);
        var touch = person.Puppet.Touch;
        if (touch != null && !(place.InBed || place.OnBed))
        {
            var with = touch.Partner(person.Puppet);
            var theirs = new Vector2(with.Motion.X, with.Motion.Z);
            foreach (var near in _rigs.Values) if (near.Person?.Puppet == with) theirs = near.Home.At;
            var (at, turned) = touch.Place(person.Puppet, new Vector2(x, z), yaw, theirs);
            (x, z, yaw) = (at.X, at.Y, turned);
            if (place.Kind == PoseKind.Talk) place.Kind = PoseKind.Idle;
            if (touch.Act.Beside && place.Kind != PoseKind.Sit && touch.Close > 0.45f) (place.Kind, place.Seat) = (PoseKind.Sit, with.SeatHeight);
            var (_, sat, seat) = touch.Carried(person.Puppet);
            if (sat) (place.Kind, place.Seat) = (PoseKind.Sit, seat);
            place.Talking = false;
        }
        // Whoever is stood too near two at a touch makes room for them, and comes back after.
        var give = Vector2.Zero;
        if (touch == null && place.Kind is PoseKind.Idle or PoseKind.Talk && agent.Action != "use")
        {
            foreach (var pair in _touches) if (give == Vector2.Zero) give = pair.Room(new Vector2(x, z));
            if (give == Vector2.Zero) give = DoorRoom(rig, new Vector2(x, z));
        }
        rig.Give = rig.Give.Lerp(give, 1 - MathF.Exp(-(float)_dt / 0.35f));
        if (touch != null || rig.Give.LengthSquared() < 1e-6f) rig.Give = Vector2.Zero;
        (x, z) = (x + rig.Give.X, z + rig.Give.Y);
        CoverUp(rig, person, made, place.OnBed);
        rig.Floor = floor;
        person.Puppet.SeatFloor = rig.OnGrass ? floor : null;
        // (Kept while they get up: the sitting body fades out over a moment yet, and with no seat under it it was on the floor.)
        if (place.Kind == PoseKind.Sit || place.Seat > 0) person.SeatHeight = place.Seat;
        if (place.Kind == PoseKind.Sit && !place.OnBed) person.Puppet.Posing.LegsUp = 0;
        if (place.OnBed && Beds?.Of(agent.ObjectId ?? "") is { } under)
        {
            // (On the made bed's cover, or on the mattress where that is turned down.)
            var at = person.SitUpOn(under.Shape, floor, under.Duvet != null, rig.Duvet == null && under.Duvet is { } over ? over.Top : under.Shape.Top, new Vector2(place.FromX, place.FromZ), place.On, agent.Stage == "exit", out bool sits);
            (x, z) = (at.X, at.Y);
            place.Kind = sits ? PoseKind.Sit : PoseKind.Idle;
            if (place.Kind == PoseKind.Sit) yaw = under.Shape.Yaw;
        }
        // (Whoever was not here a moment ago is so already: they were drawn standing in the sofa they sit on, and let themselves down through it.)
        if (rig.Fresh && !rig.Took) { person.SetPose(place.Kind is PoseKind.Walk ? PoseKind.Idle : place.Kind, 0); person.Puppet.Put(); }
        else if (place.Kind is PoseKind.Idle or PoseKind.Walk)
        {
            if (person.Kind is not (PoseKind.Idle or PoseKind.Walk)) person.SetPose(PoseKind.Idle, 0.35f);
        }
        else person.SetPose(place.Kind, person.Puppet.Little is { Now: Doing.Tumble or Doing.Tantrum } ? 0.24f : place.Kind is PoseKind.Sleep or PoseKind.Sit ? 0.5f : 0.3f);
        // Talking, face where the partner is drawn (on their seat, not at its use point).
        if (place.Talking && place.Kind == PoseKind.Talk && agent.PartnerId is { } partner && _rigs.TryGetValue(partner, out var other) && other.Person is { Visible: true } them)
        {
            var tx = them.Position.X - x;
            var tz = them.Position.Z - z;
            if (tx * tx + tz * tz > 0.04f) yaw = MathF.Atan2(tx, tz);
        }
        // (Sat in a car that drives they go with it, and do not run behind it.)
        if (rides && inCar.Stage == CabStage.Drives) person.Puppet.Put();
        person.MoveTo(x, z, yaw + (rig.Whirl < 1 ? MathF.Tau * Mixer<int>.Smooth(rig.Whirl) : 0));
        person.Talking = place.Talking;
        // What is in hand (a book, a plate, groceries) is drawn from the prop GLBs where there is one.
        person.HeldOwner = agent.Id;
        if (agent.Held == "baby")
            foreach (var infant in snap.Infants) if (infant.HeldBy == agent.Id) person.HeldSkin = infant.Skin;
        // (Shopping is set down for work and for a party.)
        // (Nor a plate into the water, or out of it in a towel.)
        // The cupboard animation supplies the plate only when the hand reaches the shelf.
        bool cupboardPlate = agent.Held == "plate" && agent.Action == "use" && agent.Stage is "enter" or "hold"
            && agent.ObjectId is { } cupboardId && Doored(cupboardId, agent.Clip);
        person.Held = cupboardPlate || Posted.ContainsKey(agent.Id) || rig.PlateAt != null && agent.Action == "use" && agent.Clip == "eat" && agent.Stage == "exit" || rig.Shower != null || rig.Bath != null || rig.Toilet != null || rig.Wears is Costume.Towel or Costume.Swim || agent.Held is "groceries" or "bag" && (agent.LingerAt != null || agent.Action == "shift") ? null : agent.Held;
        person.Eating = place.Eating;
        person.Shelter = rides || story > 0 || Weathers.IsSheltered(x, z) ? 0 : 1;
        // Who holds the floor: both sides of a pair agree from the shared clock.
        // With a conversation beat (Live mode), whoever said the line holds the floor.
        person.Speaking = place.Talking && (agent.TalkTopic != null ? agent.TalkSpeaker : Turns.Speaks(agent.Id, agent.PartnerId ?? "", _clock));

        // The face and the carriage: the sim's emotion, a reaction to a fresh memory.
        var strength = agent.EmotionStrength > 0 ? (float)agent.EmotionStrength
            : FaceMap.StrengthFrom(agent.Emotion, (float)agent.Hunger, (float)agent.Energy, (float)agent.Social, (float)agent.Purpose, (float)agent.Fun, (float)agent.Hygiene, (float)agent.Comfort);
        // (Asleep on a seat, eyes shut and the head sunk: only lying down did that, and they sat and stared all night.)
        person.Mood = place.Sleeping && person.Kind == PoseKind.Sit ? FaceMap.Table["asleep"] with { Droop = 1, Slump = 1 }
            : Felt.TryGetValue(agent.Id, out var felt) ? FaceMap.For(felt, 1) : FaceMap.For(agent.Emotion, strength);
        if (agent.MemoryStamp > rig.MemoryStamp)
        {
            // (The first sight of someone is not news.)
            if (rig.MemoryStamp >= 0) person.React((float)agent.MemorySlant);
            rig.MemoryStamp = agent.MemoryStamp;
        }
        if (touch == null && agent.TalkStamp >= 0 && agent.TalkStamp != rig.TalkStamp)
        {
            // A fresh line: the speaker gestures by topic, the listeners show how it landed.
            if (rig.TalkStamp >= 0 || agent.TalkSpeaker) LiveGestures.Beat(person, agent.TalkSpeaker, agent.TalkTopic, agent.TalkReaction);
            rig.TalkStamp = agent.TalkStamp;
        }
        if (!Posted.ContainsKey(agent.Id) && agent.ReactKind is { } kind && rig.React != (kind, agent.ReactStamp))
        {
            // Someone came into sight: a wave, a nod, a face turned away (old news on first sight of them).
            if (rig.React.At >= 0 || snap.Day * 1440 + snap.Minute - agent.ReactStamp < 2)
            {
                rig.ReactLook = LiveGestures.React(person, kind) ? agent.ReactTarget : null;
                rig.ReactLeft = LiveGestures.LookFor;
            }
            rig.React = (kind, agent.ReactStamp);
        }
        // What the body is at: a piece in use, a shift, a happening, a row, or nothing, by how they feel.
        var act = touch != null || person.Puppet.Little != null ? null : rides ? inCar.Driver ? Acts.ById("drive") : null : ActOf(rig, person, agent, place, snap);
        person.Do(act, act is null ? null : rig.Top, LeftOf(rig, agent), rig.Away);
        person.LookTarget = touch != null ? touch.Mien(person.Puppet).Look
            : person.Puppet.Little is { Looks: { } spot } ? spot : LookFor(rig, person, agent, place, snap);
    }

    /// <summary>The height of a car's wheel over its cabin's floor (art/fittings/street.py).</summary>
    const float Wheel = 0.64f;

    /// <summary>Sat in a car, or on the way into it or out of it.</summary>
    Placement InCab(Rig rig, Person person, in CabSeat seat)
    {
        var cab = seat.Cab;
        var turn = MathF.Atan2(cab.Basis.Z.X, cab.Basis.Z.Z);
        if (rig.CabWas is { } was) person.Puppet.CabTravel += cab.Origin - was;
        rig.CabWas = cab.Origin;
        if (rig.Boards != seat.Stage)
        {
            // (From where they are drawn, if that is near. Whoever was not seen before comes from the kerb.)
            var here = person.Position;
            var near = person.Visible && !rig.Fresh && new Vector2(here.X - cab.Origin.X, here.Z - cab.Origin.Z).LengthSquared() < 9;
            var local = near ? cab.AffineInverse() * here : new Vector3(CabDoor.Kerb.X, 0, CabDoor.Kerb.Y);
            rig.CameFrom = new Vector2(local.X, local.Z);
            rig.CameTurned = near ? person.Rotation.Y - turn : MathF.PI / 2;
            rig.Boards = seat.Stage;
            var beside = cab * new Vector3(CabDoor.Beside.X, 0, CabDoor.Beside.Y);
            if (seat.Stage != CabStage.Drives) rig.Pavement = FloorUnder(beside.X, beside.Z, 0, rig.Floor, true, false);
            // (First seen as the car comes near: they have been sitting in it all the time.)
            else if (!person.Visible) person.SetPose(PoseKind.Sit, 0);
        }
        var marks = person.Puppet.Plan.Marks;
        var hips = seat.Hips;
        hips.Y = CabDoor.HipsFor(hips.Y, (marks.Crown - marks.HipY) * marks.Scale);
        var sit = marks.SitHeight * marks.Scale;
        var (at, yaw, sits, height, floor) = CabDoor.Place(seat.Stage, seat.Time, hips, rig.CameFrom, rig.CameTurned, 0.34f + sit, rig.Pavement);
        var spot = cab * new Vector3(at.X, 0, at.Y);
        if (seat.Driver) rig.Top = Wheel;
        return new Placement
        {
            X = spot.X, Z = spot.Z, Yaw = turn + yaw, Floor = sits ? floor : null, Kind = sits ? PoseKind.Sit : PoseKind.Idle, Seat = height - sit - floor,
        };
    }

    /// <summary>Small children sat on the floor just now, by id (<see cref="LittleOnes"/>).</summary>
    public Dictionary<string, bool> OnFloor { get; } = new();

    /// <summary>Someone's figure, once it is there.</summary>
    public Person? Of(string id) => _rigs.TryGetValue(id, out var rig) ? rig.Person : null;

    readonly List<Touch> _touches = new();
    /// <summary>Feelings held for a look at them (a play script), by id.</summary>
    public Dictionary<string, string> Felt { get; } = new();
    /// <summary>People a play script has stood somewhere, or sent walking to somewhere, whatever the sim has them at: for filming.</summary>
    public Dictionary<string, (Vector2 At, float Yaw, Vector2 To)> Posted { get; } = new();

    /// <summary>Put two people at a touch now (a play script; the sim's own come through <see cref="Touches"/>): not one their ages do not allow, whoever asks.</summary>
    public bool Stage(string lead, string other, string kind)
    {
        if (Of(lead) is not { } a || Of(other) is not { } b || PairActs.For(kind) is not { } act || !Touch.May(act, a.Puppet, b.Puppet)) return false;
        foreach (var p in new[] { a, b }) if (p.Puppet.Touch is { } had) { had.Release(); _touches.Remove(had); }
        _touches.Add(new Touch(act, a.Puppet, b.Puppet));
        return true;
    }

    /// <summary>
    /// Begin, carry on and end the touches the sim has two people at (<see cref="Touches"/>): once for each stamp, when both
    /// are drawn, have come to a stand (or are both sat) and have their hands free.
    /// </summary>
    void Meet(SimSnapshot snap)
    {
        for (var i = _touches.Count - 1; i >= 0; i--)
        {
            var touch = _touches[i];
            Rig? a = null, b = null;
            foreach (var rig in _rigs.Values) if (rig.Person?.Puppet.Touch == touch) { if (touch.RoleOf(rig.Person.Puppet) == 0) a = rig; else b = rig; }
            var keep = false;
            if (a == null || b == null || !a.Person!.Visible || !b.Person!.Visible || !Touch.May(touch.Act, a.Person.Puppet, b.Person.Puppet)) touch.Alive = false;
            else
            {
                bool free = true;
                foreach (var agent in snap.Agents)
                {
                    if (agent.Id != a.Id && agent.Id != b.Id) continue;
                    if (agent.Id == a.Id) keep = touch.Wanted(agent.Touch, b.Id);
                    // (Off somewhere, or lying down: let go.)
                    if (Posted.ContainsKey(agent.Id)) continue;
                    if (agent.Posture is "go" or "ride" || (agent.Id == a.Id ? a : b).Home.Kind is PoseKind.Sleep or PoseKind.Work) free = false;
                }
                if (!free) touch.End();
                if (a.Home.At.DistanceTo(b.Home.At) > 3) touch.Alive = false;
            }
            touch.Step((float)_dt, keep);
            if (!touch.Done) continue;
            touch.Release();
            _touches.RemoveAt(i);
        }
        foreach (var agent in snap.Agents)
        {
            if (agent.Touch is not { Leads: true } want || !_rigs.TryGetValue(agent.Id, out var lead) || lead.TouchStamp == want.Stamp) continue;
            if (!_rigs.TryGetValue(want.With, out var other) || lead.Person is not { Visible: true } one || other.Person is not { Visible: true } two) continue;
            // (Out of one and straight into the next, when it is the same two.)
            var had = one.Puppet.Touch;
            if (had != two.Puppet.Touch || had is { Leaving: false } || had is { Act: { Beside: true } or { Lifts: true } }) continue;
            if (agent.Held != null || _camera == null) continue;
            foreach (var them in snap.Agents) if (them.Id == want.With && (them.Held != null || them.Posture is "go" or "ride")) goto later;
            var (ka, kb) = (lead.Home.Kind, other.Home.Kind);
            var kind = want.Kind;
            // Sat side by side, two who would take each other's hands lean together instead.
            bool sat = ka == PoseKind.Sit && kb == PoseKind.Sit;
            if (sat && kind is Touches.HOLD_HANDS or Touches.CUDDLE && sat) kind = Touches.CUDDLE;
            var stands = ka is PoseKind.Talk or PoseKind.Idle && kb is PoseKind.Talk or PoseKind.Idle;
            if (kind == Touches.CUDDLE ? ka != PoseKind.Sit || !sat && want.Kind != Touches.CUDDLE : !stands) continue;
            var apart = lead.Home.At.DistanceTo(other.Home.At);
            if (apart > (kind == Touches.CUDDLE ? 2.4f : 1.9f) || had == null && (one.Motion.Speed > 0.15f || two.Motion.Speed > 0.15f) || PairActs.For(kind) is not { } act || !Touch.May(act, one.Puppet, two.Puppet)) continue;
            lead.TouchStamp = want.Stamp;
            // (The other, sat to the right of them, is the one who puts the arm round.)
            var (first, second) = (one, two);
            if (act.Beside && sat && new Vector2(MathF.Cos(lead.Home.Yaw), -MathF.Sin(lead.Home.Yaw)).Dot(other.Home.At - lead.Home.At) < 0) (first, second) = (two, one);
            if (had != null) _touches.Remove(had);
            var begun = had != null && !act.Beside && !act.Lifts ? new Touch(act, first.Puppet, second.Puppet, had) : new Touch(act, first.Puppet, second.Puppet);
            begun.Asked = (want.Kind, want.Stamp);
            _touches.Add(begun);
            later:;
        }
    }

    /// <summary>What they mean to do at the piece they are off to, or at the bench: the things for it are read on the way (not across the street: nobody sees them in hand there).</summary>
    void Bring(Rig rig, in AgentSnapshot agent)
    {
        if (rig.Person is not { } person || person.Position.DistanceTo(_eye) > 40) return;
        var work = WorkSpots.Of(agent) is { } spot ? Acts.ById(spot.Act) : rig.Nook?.Act;
        if (work != null && rig.BroughtFor != work.Id) { rig.BroughtFor = work.Id; Person.Fetch(new[] { work }); }
        if (agent.Action is not ("go" or "use") || agent.ObjectId is not { } id || rig.Brought == (id, agent.Clip) || !_objects.TryGetValue(id, out var piece)) return;
        rig.Brought = (id, agent.Clip);
        Person.Fetch(Acts.At(piece.Fixture, agent.Clip));
    }

    /// <summary>The act (core/Sim/Live/Acts) for what someone is doing now; null while they are on the way to it or asleep.</summary>
    Act? ActOf(Rig rig, Person person, in AgentSnapshot agent, in Placement place, SimSnapshot snap)
    {
        // (On a belt they walk and run where they are: that is the act.)
        if (place.Sleeping || person.Kind is PoseKind.Walk && person.Anim is not { Acts.OnBelt: true } || person.Kind is PoseKind.Sleep or PoseKind.Lie) return null;
        if (Posted.ContainsKey(agent.Id)) return IdleOf(person, agent, snap);
        if (agent.Action == "use" && agent.ObjectId is { } id && _objects.TryGetValue(id, out var obj))
        {
            var clip = agent.Clip ?? ObjectActions.ClipFor(agent.Verb ?? "sit");
            var use = id + " " + clip;
            if (use != rig.Using) { rig.Using = use; rig.Roll = FilmRoll ?? _random.NextDouble(); rig.Top = null; rig.Away = 0; }
            // (A chore is begun as soon as they stand there.)
            bool early = agent.Stage == "enter" && rig.Training != null && AtDoors(id, clip) && agent.StageTime > Begun * ObjectActions.ENTER_SECONDS[clip];
            if (rig.Bath is { } bath) { if (bath.Move == "") return null; }
            else if (rig.Visit is { } visit) { if (!visit.Acts) return null; }
            else if (agent.Stage is not (null or "hold") && !early && rig.Wears != Costume.Lowered || rig.Shower is { Washing: false } || rig.Toilet is { Stands: true }) return null;
            if (rig.BedAt != null && rig.BedOn < 0.95f) return null;
            if (rig.Top == null && clip == "eat") rig.Away = Beyond(person, Placing.TopOf(clip, obj.Fixture), rig.Floor);
            rig.Top ??= obj.Fixture == "chess" ? 0.73f : clip == "cook" && obj.Fixture == "grill" ? (Lidded(id) ? 0.88f : 0.85f) : clip == "rinse" && rig.Roll >= 0.5 && TapOf(obj) is { } tap ? tap.Tip.Y - rig.Floor - 0.22f : TopAhead(person, Placing.TopOf(clip, obj.Fixture), rig.Floor);
            var act = FilmAct != null && rig.Training != null ? Acts.ById(FilmAct) : ForPiece(id, clip, obj, agent, rig.Roll);
            if (act.Id == "toilet" && rig.Wears == Costume.Lowered) return Acts.ById("toilet, undone");
            // (Free hands on a seat go by the mood.)
            if (act.Id == "sit") return IdleOf(person, agent, snap);
            return act;
        }
        (rig.Using, rig.Away) = (null, 0);
        if (place.Talking)
        {
            if (person.Kind != PoseKind.Talk) return null;
            return Acts.ForTone(agent.TalkTone, person.Speaking);
        }
        if (WorkSpots.Of(agent) is { } spot)
        {
            if (place.Kind == PoseKind.Idle) return null;
            rig.Top = spot.Top;
            return Acts.ById(spot.Act);
        }
        if (rig.Nook is { } nook) { rig.Top = nook.Top; return nook.Settled ? nook.Act : null; }
        // (At work with no bench of their own free: they stand by.)
        if (agent.Action == "shift") return IdleOf(person, agent, snap);
        if (agent.LingerAt is { } at) { rig.Top = at == "planting" ? 0 : 0.8f; return Acts.ForAction("linger", at); }
        if (agent.Posture is "go" or "ride" || agent.Held != null) return null;
        return IdleOf(person, agent, snap);
    }

    /// <summary>The seconds there are for what the body is at (NaN: not known).</summary>
    float LeftOf(Rig rig, in AgentSnapshot agent)
    {
        if (agent.Action != "use" || agent.HoldLeft < 0) return float.NaN;
        float left = (float)(agent.HoldLeft / _minutesASecond);
        if (agent.Stage == "enter") left += (float)(ObjectActions.ENTER_SECONDS.GetValueOrDefault(agent.Clip ?? "", 0.9) - agent.StageTime);
        if (rig.BedAt is { } bed) return MathF.Max(0.3f, left - MathF.Max(0, bed.Takes - BedOut));
        return rig.Shower is null ? left : MathF.Max(0.5f, left - ShowerWay.Out);
    }

    Act IdleOf(Person person, in AgentSnapshot agent, SimSnapshot snap)
    {
        var outside = agent.Story <= 0 && Hearth.Core.Sim.Layout.InsideClosedHouse(agent.X, agent.Z) == null && !Weathers.IsSheltered(agent.X, agent.Z);
        return Acts.Idle(Felt.GetValueOrDefault(agent.Id) ?? agent.Emotion, Felt.ContainsKey(agent.Id) ? 1 : agent.EmotionStrength, person.Kind == PoseKind.Sit, outside, snap.Celsius, agent.Nature, agent.LifeStage == "child");
    }

    /// <summary>The height over the floor of what is drawn in front of someone at a counter, a desk or a table, near <paramref name="usual"/> (null: no top).</summary>
    float? TopAhead(Person person, float? usual, float floor)
    {
        if (usual is not { } y || GetWorld3D()?.DirectSpaceState is not { } space) return usual;
        var ahead = person.Position + new Vector3(MathF.Sin(person.Rotation.Y), 0, MathF.Cos(person.Rotation.Y)) * 0.36f;
        _ray.From = new Vector3(ahead.X, floor + y + 0.35f, ahead.Z);
        _ray.To = new Vector3(ahead.X, floor + y - 0.25f, ahead.Z);
        using var hit = space.IntersectRay(_ray);
        // (Something stood on it, or a box drawn round the whole piece: the usual height is nearer the truth.)
        return hit.Count > 0 && ((Vector3)hit[HitAt]).Y - floor is var top && MathF.Abs(top - y) < 0.13f ? top : y;
    }

    /// <summary>The bed's duvet drawn up over whoever lies in it, turned down as they get up, and made again.</summary>
    void CoverUp(Rig rig, Person person, MadeBed? made, bool on)
    {
        // (A new figure, a moved bed or another one: begin again.)
        if (rig.Duvet is { } had && (had.Of != person || !had.Holds || (made != null && !had.Over(made)))) { had.Release(); rig.Duvet = null; }
        if (rig.Duvet == null)
        {
            var first = rig.SeenAs != person;
            rig.SeenAs = person;
            if (made?.Duvet == null || person.Figure == null) return;
            foreach (var other in _rigs.Values)
            {
                if (other.Duvet?.Over(made) == true) return;
                // (Whoever makes it leaves it to them.)
                if (other.Making?.Over(made) == true) { other.Making.Release(); other.Making = null; }
            }
            // (Someone first seen asleep has it over them already.)
            AddChild(rig.Duvet = new DuvetView(made, person, person.Kind == PoseKind.Sleep || first));
        }
        if (!rig.Duvet.Step(person, made != null, (float)_dt, on)) { rig.Duvet.Release(); rig.Duvet = null; }
    }

    /// <summary>
    /// What a person attends to: the one they talk with, the piece they use (where the hands are), or
    /// someone passing near in front of them now and then.
    /// </summary>
    Vector3? LookFor(Rig rig, Person person, in AgentSnapshot agent, Placement place, SimSnapshot snap)
    {
        if (place.Sleeping || rig.Boards != null || rig.Shower != null || rig.Bath != null || rig.Whirl < 1) return null;
        if (agent.Attention == "search-ground")
            return new Vector3((float)agent.X + MathF.Sin((float)agent.Yaw), rig.Floor, (float)agent.Z + MathF.Cos((float)agent.Yaw));
        if (rig.ReactLeft > 0)
        {
            rig.ReactLeft -= (float)_dt;
            return rig.ReactLook is { } seen && _rigs.TryGetValue(seen, out var sr) && sr.Person is { Visible: true } sp ? sp.HeadWorld : null;
        }
        if (place.Talking && agent.PartnerId is { } partner && _rigs.TryGetValue(partner, out var other) && other.Person is { Visible: true } them)
            return them.HeadWorld;
        if (agent.Action == "use" && agent.ObjectId is { } id && _objects.TryGetValue(id, out var obj))
        {
            var floor = rig.Floor;
            float y = place.Working || place.Eating ? 0.8f : place.Kind == PoseKind.Sit ? 1.1f : 1.0f;
            if (obj.Fixture is "television" or "screen") return ScreenOf(id) ?? new Vector3((float)obj.X, floor + 0.9f, (float)obj.Z);
            if (place.Kind == PoseKind.Sit && obj.Fixture is "seat" or "bench" or "lounge") return null;
            return new Vector3((float)obj.X, floor + y, (float)obj.Z);
        }
        // Two at a touch are what there is to look at: now the one, now the other, and now and then away.
        foreach (var pair in _touches)
        {
            var off = pair.Middle - new Vector2(person.Position.X, person.Position.Z);
            if (off.LengthSquared() is > 16 or < 0.1f) continue;
            float beat = (float)_clock * 0.23f + rig.Id.Length * 0.37f + rig.Id[0] * 0.13f; beat -= MathF.Floor(beat);
            if (beat > 0.85f) break;
            foreach (var one in _rigs.Values) if (one.Person is { Visible: true } p && p.Puppet.Touch == pair && pair.RoleOf(p.Puppet) == (beat < 0.45f ? 0 : 1)) return p.HeadWorld;
        }
        // Someone close in front, for a few seconds at a time.
        rig.GlanceLeft -= (float)_dt;
        if (rig.GlanceLeft > 0) return rig.Glance is { } g && _rigs.TryGetValue(g, out var gr) && gr.Person is { Visible: true } gp ? gp.HeadWorld : null;
        rig.GlanceLeft = 2.5f + (float)_random.NextDouble() * 4;
        rig.Glance = null;
        if (_random.NextDouble() < 0.45) return null;
        float best = 4.5f;
        var at = person.Position;
        var ahead = new Vector3(MathF.Sin(person.Rotation.Y), 0, MathF.Cos(person.Rotation.Y));
        foreach (var o in _rigs.Values)
        {
            if (o == rig || o.Person is not { Visible: true } op) continue;
            var to = op.Position - at;
            to.Y = 0;
            float d = to.Length();
            if (d < 0.3f || d > best || to.Normalized().Dot(ahead) < 0.1f) continue;
            best = d;
            rig.Glance = o.Id;
        }
        return rig.Glance is { } id2 && _rigs.TryGetValue(id2, out var r2) && r2.Person is { } p2 ? p2.HeadWorld : null;
    }

    /// <summary>Whether this foot stands on the shaped lawn, and how high that is there.</summary>
    static bool OnLawn(Rig rig, float x, float z, out float height)
    {
        height = 0;
        // (Not looked for yet, just after another game is opened: what they stood on is all there is.)
        if (rig.FloorAt.Story != 0 || !rig.OnGrass && float.IsNaN(rig.FloorAt.X) || Occupy.WalkField().Terrain.Count == 0) return false;
        height = (float)Occupy.TerrainHeight(x, z);
        if (rig.OnGrass || rig.OnDeck && Hearth.Core.Sim.Layout.InsideClosedHouse(x, z) == null) return true;
        // A tread or porch caught by the ray carries the whole stance.
        var centre = Occupy.TerrainHeight(rig.FloorAt.X, rig.FloorAt.Z);
        if (rig.Floor > centre + .005 || height == 0 && centre == 0) return false;
        return Hearth.Core.Sim.Layout.InsideClosedHouse(x, z) == null;
    }

    /// <summary>Whether people come to this piece over the shaped lawn itself, not a floor or a step laid on it.</summary>
    static bool OnBareLawn(in ObjectSnapshot piece, float story, float floor) =>
        story == 0 && Occupy.WalkField().Terrain.Count > 0 && MathF.Abs(floor - (float)Occupy.TerrainHeight(piece.UseX, piece.UseZ)) < 0.03f &&
        Hearth.Core.Sim.Layout.InsideClosedHouse(piece.UseX, piece.UseZ) == null;

    static float SoleHeight(Rig rig, float x, float z) => OnLawn(rig, x, z, out var height) ? height : rig.Floor;

    static Vector2 SoleSlope(Rig rig, float x, float z)
    {
        if (!OnLawn(rig, x, z, out _)) return Vector2.Zero;
        // Over the length of a shoe.
        const double e = .09;
        return new Vector2((float)((Occupy.TerrainHeight(x + e, z) - Occupy.TerrainHeight(x - e, z)) / (2 * e)),
            (float)((Occupy.TerrainHeight(x, z + e) - Occupy.TerrainHeight(x, z - e)) / (2 * e)));
    }

    /// <summary>The finished floor a story stands on here, before looking.</summary>
    static float FloorEstimate(float x, float z, float story)
    {
        if (story > 0) return (float)Stories.FinishedFloorY(story, AshLoft.ASH_WALL_TOP);
        return Hearth.Core.Sim.Layout.InsideClosedHouse(x, z) != null ? (float)Stories.FINISHED_FLOOR : (float)Occupy.TerrainHeight(x, z);
    }

    /// <summary>
    /// The floor under the feet (surfaceY): a short ray down the city's collision from a little above
    /// the story's floor, so treads, curbs and slabs carry the body. Nothing near: the story's floor.
    /// </summary>
    readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = LaneCollision.WorldLayer };
    static readonly Variant HitAt = "position";

    float FloorUnder(float x, float z, float story, float last, bool standing, bool climbing)
    {
        var guess = FloorEstimate(x, z, story);
        if (!standing) return guess;
        // (On the stairs the tread is known, and is more than a sill above the floor from the fourth one on.)
        if (Hearth.Core.Building.Occupy.TreadUnder(x, z, story, last, climbing) is { } tread) return (float)tread;
        var space = GetWorld3D()?.DirectSpaceState;
        if (space == null) return guess;
        var top = MathF.Max(guess, last) + 0.75f;
        // (Every person, every frame: the query and its answer are freed here, not left to the finalizer.)
        _ray.From = new Vector3(x, top, z);
        _ray.To = new Vector3(x, guess - 0.9f, z);
        using var hit = space.IntersectRay(_ray);
        if (hit.Count == 0) return guess;
        var y = ((Vector3)hit[HitAt]).Y;
        // Reject the old level sheet through a hollow, and any buried tread.
        if (story == 0 && guess != 0 && Occupy.WalkField().Terrain.Count > 0 &&
            (y < guess || MathF.Abs(y) < .05f) && Occupy.TerrainHeight(x, z) != 0) return guess;
        // (A table top or a sill under the point is no floor.)
        return y > guess + 0.62f ? guess : y;
    }
}
