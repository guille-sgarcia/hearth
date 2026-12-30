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
    sealed class Rig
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
        /// <summary>The last figure asked for could not be cut.</summary>
        public bool Failed;
        /// <summary>This figure has just come and has not been stood in its place yet.</summary>
        public bool Fresh;
        public float Floor;
        /// <summary>Where and when the floor was last felt for: it is asked again when they have moved, or a moment later.</summary>
        public (float X, float Z, float Story, bool Standing) FloorAt = (float.NaN, 0, 0, false);
        public double FloorTime;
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
        public Person? SeenAs;
    }
    readonly Random _random = Person.Seed is { } seed ? new Random(seed) : new Random();
    double _clock, _dt;
    ulong _lastTicks;

    readonly Dictionary<string, Rig> _rigs = new();
    readonly Dictionary<string, ObjectSnapshot> _objects = new();
    readonly BlockingCollection<(string Id, People.LookData.Appearance Look, string Key)> _jobs = new();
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

    Person Build(People.LookData.Appearance look) => Cut(look, KeepsShapes);

    /// <summary>A person of this look, from the figure cache or cut and put there (any thread).</summary>
    public static Person Cut(People.LookData.Appearance look, bool keepsShapes)
    {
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

    public PeopleView(bool threaded = true)
    {
        Name = "People";
        _threaded = threaded;
    }

    public override void _Ready()
    {
        // The asset is loaded here, once, so the builder never races to load it.
        HumanAsset.Load();
        FigureShaders.Ready();
        // While figures are cut beside the game, full collections run beside it too rather than stop it.
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
        Figure.Lines = Math.Max(720, GetTree().Root.Size.Y);
        if (!_threaded) return;
        _builder = new Thread(BuildLoop) { IsBackground = true, Name = "Hearth figures", Priority = ThreadPriority.BelowNormal };
        Builders.Add(_builder);
        Views.Add(this);
        _builder.Start();
    }

    public override void _ExitTree()
    {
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
                Quiet.Pool();
                var allocated = GC.GetTotalAllocatedBytes();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var person = Build(job.Look);
                _took[job.Id] = clock.Elapsed.TotalMilliseconds;
                _notes[job.Id] = $"{clock.Elapsed.TotalMilliseconds:0} ms, {(GC.GetTotalAllocatedBytes() - allocated) / (1024.0 * 1024.0):0} MB allocated";
                if (Timings) GD.Print($"Cut {job.Id}: {string.Join(", ", System.Linq.Enumerable.Select(Figure.LastBuild, (l) => $"{l.Key} {l.Value:0}"))} | {Prof.Report()}");
                _done.Enqueue((job.Id, person, job.Key));
                // (One read back from disk leaves little behind: not worth stopping for each time.)
                _loose += GC.GetTotalAllocatedBytes() - allocated;
                if (_jobs.Count == 0 || _loose > 400L << 20) { _loose = 0; Tidy(_jobs.Count == 0); }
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
        }
        foreach (var rig in _rigs.Values) rig.Seen = false;
        var ticks = Godot.Time.GetTicksMsec();
        _dt = _lastTicks == 0 ? 0 : Math.Min(0.25, (ticks - _lastTicks) / 1000.0);
        _lastTicks = ticks;
        _clock += _dt;

        // New faces and new looks go on the build queue, the controlled one and the nearest first.
        List<(float, Rig, CoreLook)>? wanted = null;
        foreach (var agent in snap.Agents)
        {
            if (!_rigs.TryGetValue(agent.Id, out var rig)) _rigs[agent.Id] = rig = new Rig { Id = agent.Id };
            rig.Seen = true;
            if (!ReferenceEquals(rig.LookRef, agent.Appearance) || rig.Stage != agent.LifeStage)
            {
                rig.LookRef = agent.Appearance;
                bool older = rig.Stage != "" && rig.Stage != agent.LifeStage;
                rig.Stage = agent.LifeStage;
                var key = LookBridge.KeyOf(agent.Appearance) + "|" + rig.Stage;
                if (key != rig.WantKey)
                {
                    rig.WantKey = key;
                    // On a figure in the world, paint and height are set in place and one shape key
                    // morphs at once (the creator's fast path); only the rest waits for a new figure.
                    if (!older && !rig.Queued && rig.Person != null && TakeInPlace(rig, agent.Appearance, key)) continue;
                    if (!rig.Queued)
                    {
                        var d = agent.Id == controlledId ? -2 : Faces.Contains(agent.Id) ? -1 : new Vector2((float)agent.X - near.X, (float)agent.Z - near.Z).Length();
                        (wanted ??= new()).Add((d, rig, agent.Appearance));
                    }
                }
            }
        }
        if (wanted != null)
        {
            wanted.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            foreach (var (_, rig, look) in wanted)
            {
                if (rig.Person == null && _cut >= MaxFigures) continue;
                if (rig.Person == null) _cut++;
                Queue(rig, look);
            }
        }
        // Gone from the world: gone from the street.
        List<string>? gone = null;
        foreach (var rig in _rigs.Values) if (!rig.Seen) (gone ??= new()).Add(rig.Id);
        if (gone != null)
        {
            foreach (var id in gone)
            {
                _rigs[id].Duvet?.Release();
                _rigs[id].Person?.QueueFree();
                _rigs.Remove(id);
            }
        }
        TakeBuilt(snap);
        foreach (var rig in _rigs.Values) if (rig.Morphing != null) StepMorph(rig);

        state.Bodies.Clear();
        Look();
        _whole = controlledId;
        var built = 0;
        foreach (var agent in snap.Agents)
        {
            var rig = _rigs[agent.Id];
            if (rig.Person is not { } person)
            {
                // (Nothing more is coming for them: whoever waits for everybody need not wait on.)
                if (rig.Failed) built++;
                continue;
            }
            built++;
            Place(rig, person, agent, snap);
            // (A node added now is not processed before the next frame, and one still at the world's middle counts as out of
            // sight: whoever changed clothes was gone for a tenth of a second.)
            if (rig.Fresh && person.Visible)
            {
                rig.Fresh = false;
                person.Appear();
            }
            if (person.Visible) state.Bodies.Add(person.Position);
        }
        Built = built;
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
        if (rig.Person is not { } person || rig.Morphing is not { } drawn || rig.WantKey != rig.MorphKey)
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
        Interlocked.Increment(ref _pending);
        if (KeepsShapes) Interlocked.Increment(ref _residentsPending);
        Interlocked.Increment(ref _allPending);
        var drawn = LookBridge.ToDrawn(look, rig.Id, rig.Stage);
        _flats[rig.WantKey] = LookPalette.Flat(look.ToRender());
        if (_threaded) _jobs.Add((rig.Id, drawn, rig.WantKey));
        else _sync.Enqueue((rig.Id, drawn, rig.WantKey));
    }
    readonly Queue<(string Id, People.LookData.Appearance Look, string Key)> _sync = new();

    void TakeBuilt(SimSnapshot snap)
    {
        // Without the builder thread, one figure a frame.
        if (!_threaded && _sync.Count > 0)
        {
            var job = _sync.Dequeue();
            _done.Enqueue((job.Id, Build(job.Look), job.Key));
        }
        while (_done.TryDequeue(out var done))
        {
            Interlocked.Decrement(ref _pending);
            if (KeepsShapes) Interlocked.Decrement(ref _residentsPending);
            Interlocked.Decrement(ref _allPending);
            if (_took.TryRemove(done.Id, out var took)) Landed?.Invoke(done.Id, took);
            if (!_rigs.TryGetValue(done.Id, out var rig))
            {
                done.Person?.Free();
                continue;
            }
            rig.Queued = false;
            rig.Failed = done.Person == null;
            if (done.Person == null)
            {
                // It could not be cut (said where it broke): they keep the figure they had until their look changes.
                if (rig.WantKey != done.Key && rig.LookRef != null) Queue(rig, rig.LookRef);
                continue;
            }
            Cuts++;
            GD.Print($"People: {done.Id} built in {(_notes.TryRemove(done.Id, out var note) ? note : "?")}, managed heap {GC.GetTotalMemory(false) / (1024 * 1024)} MB");
            var old = rig.Person;
            var person = done.Person;
            person.Name = done.Id;
            person.Manner = (int)((uint)done.Id.GetHashCode() % 4);
            person.Ground = (_, _) => rig.Floor;
            var id = done.Id;
            person.Footfall += (_, at) => Footfall?.Invoke(id, at);
            rig.Person = person;
            rig.Fresh = true;
            rig.BuiltKey = done.Key;
            rig.Morphing = null;
            rig.ShownFlat = _flats.GetValueOrDefault(done.Key);
            if (_flats.Count > 4 * Math.Max(8, _rigs.Count)) _flats.Clear();
            using (Prof.Lap("arrive")) AddChild(person);
            if (old != null)
            {
                person.MoveTo(old.Position.X, old.Position.Z, old.Rotation.Y);
                old.QueueFree();
            }
            // The look moved on while this one was cut: cut the newer one.
            if (rig.WantKey != done.Key && rig.LookRef != null) Queue(rig, rig.LookRef);
            // (One a frame: read back from disk, several can be ready at once.)
            break;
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
        person.FaceHidden = away > Figure.FaceReach || !seen;
    }

    /// <summary>Whose portrait the HUD draws: always wanted whole.</summary>
    string? _whole;

    /// <summary>The full meshes only for those the camera is near (<see cref="Figure.KeepNear"/>).</summary>
    void KeepNear(Rig rig, Person person)
    {
        if (person.Figure is not { } figure) return;
        var away = rig.Id == _whole || _camera == null ? 0 : person.Visible ? person.Position.DistanceTo(_eye) : float.PositiveInfinity;
        figure.KeepNear(away);
        // (Their file is gone or spoilt: a new cut makes it again.)
        if (figure.NearLost && !rig.Queued && !rig.Failed && rig.LookRef != null) Queue(rig, rig.LookRef);
    }

    void Place(Rig rig, Person person, in AgentSnapshot agent, SimSnapshot snap)
    {
        var place = Placing.Of(agent, snap, _objects);
        person.Visible = !place.Hidden;
        KeepNear(rig, person);
        if (place.Hidden) { rig.Duvet?.Release(); rig.Duvet = null; return; }
        var story = (float)agent.Story;
        Attend(person);
        var standing = place.Kind is PoseKind.Idle or PoseKind.Walk or PoseKind.Talk or PoseKind.Work;
        float floor;
        if (place.Floor is { } given) floor = given;
        else
        {
            var at = rig.FloorAt;
            if (at.Story == story && at.Standing == standing && MathF.Abs(at.X - place.X) + MathF.Abs(at.Z - place.Z) < 0.01f && _clock - rig.FloorTime < 0.5) floor = rig.Floor;
            else
            {
                floor = FloorUnder(place.X, place.Z, story, rig.Floor, standing);
                rig.FloorAt = (place.X, place.Z, story, standing);
                rig.FloorTime = _clock;
            }
        }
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
            else person.BedHeight = place.Seat;
        }
        CoverUp(rig, person, made, place.OnBed);
        rig.Floor = floor;
        person.SeatHeight = place.Seat;
        if (place.Kind == PoseKind.Sit && !place.OnBed) person.Puppet.Posing.LegsUp = 0;
        if (place.OnBed && Beds?.Of(agent.ObjectId ?? "") is { } under)
        {
            // (On the made bed's cover, or on the mattress where that is turned down.)
            var at = person.SitUpOn(under.Shape, floor, under.Duvet != null, rig.Duvet == null && under.Duvet is { } over ? over.Top : under.Shape.Top, new Vector2(place.FromX, place.FromZ), place.On, agent.Stage == "exit", out bool sits);
            (x, z) = (at.X, at.Y);
            place.Kind = sits ? PoseKind.Sit : PoseKind.Idle;
            if (place.Kind == PoseKind.Sit) yaw = under.Shape.Yaw;
        }
        if (place.Kind is PoseKind.Idle or PoseKind.Walk)
        {
            if (person.Kind is not (PoseKind.Idle or PoseKind.Walk)) person.SetPose(PoseKind.Idle, 0.35f);
        }
        else person.SetPose(place.Kind, place.Kind is PoseKind.Sleep or PoseKind.Sit ? 0.5f : 0.3f);
        // Talking, face where the partner is drawn (on their seat, not at its use point).
        if (place.Talking && place.Kind == PoseKind.Talk && agent.PartnerId is { } partner && _rigs.TryGetValue(partner, out var other) && other.Person is { Visible: true } them)
        {
            var tx = them.Position.X - x;
            var tz = them.Position.Z - z;
            if (tx * tx + tz * tz > 0.04f) yaw = MathF.Atan2(tx, tz);
        }
        person.MoveTo(x, z, yaw);
        person.Talking = place.Talking;
        // What is in hand (a book, a plate, groceries) is drawn from the prop GLBs where there is one.
        person.HeldOwner = agent.Id;
        if (agent.Held == "baby")
            foreach (var infant in snap.Infants) if (infant.HeldBy == agent.Id) person.HeldSkin = infant.Skin;
        person.Held = agent.Held;
        person.Eating = place.Eating;
        person.Shelter = story > 0 || Weathers.IsSheltered(x, z) ? 0 : 1;
        // Who holds the floor: both sides of a pair agree from the shared clock.
        // With a conversation beat (Live mode), whoever said the line holds the floor.
        person.Speaking = place.Talking && (agent.TalkTopic != null ? agent.TalkSpeaker : Turns.Speaks(agent.Id, agent.PartnerId ?? "", _clock));

        // The face and the carriage: the sim's emotion, a reaction to a fresh memory.
        var strength = agent.EmotionStrength > 0 ? (float)agent.EmotionStrength
            : FaceMap.StrengthFrom(agent.Emotion, (float)agent.Hunger, (float)agent.Energy, (float)agent.Social, (float)agent.Purpose, (float)agent.Fun, (float)agent.Hygiene, (float)agent.Comfort);
        person.Mood = FaceMap.For(agent.Emotion, strength);
        if (agent.MemoryStamp > rig.MemoryStamp)
        {
            // (The first sight of someone is not news.)
            if (rig.MemoryStamp >= 0) person.React((float)agent.MemorySlant);
            rig.MemoryStamp = agent.MemoryStamp;
        }
        if (agent.TalkStamp >= 0 && agent.TalkStamp != rig.TalkStamp)
        {
            // A fresh line: the speaker gestures by topic, the listeners show how it landed.
            if (rig.TalkStamp >= 0 || agent.TalkSpeaker) LiveGestures.Beat(person, agent.TalkSpeaker, agent.TalkTopic, agent.TalkReaction);
            rig.TalkStamp = agent.TalkStamp;
        }
        if (agent.ReactKind is { } kind && rig.React != (kind, agent.ReactStamp))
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
        var act = ActOf(rig, person, agent, place, snap);
        person.Do(act, act is null ? null : rig.Top);
        person.LookTarget = LookFor(rig, person, agent, place, snap);
    }

    /// <summary>The act (core/Sim/Live/Acts) for what someone is doing now; null while they are on the way to it or asleep.</summary>
    Act? ActOf(Rig rig, Person person, in AgentSnapshot agent, in Placement place, SimSnapshot snap)
    {
        if (place.Sleeping || person.Kind is PoseKind.Walk or PoseKind.Sleep or PoseKind.Lie) return null;
        if (agent.Action == "use" && agent.ObjectId is { } id && _objects.TryGetValue(id, out var obj))
        {
            var clip = agent.Clip ?? ObjectActions.ClipFor(agent.Verb ?? "sit");
            var use = id + " " + clip;
            if (use != rig.Using) { rig.Using = use; rig.Roll = _random.NextDouble(); rig.Top = null; }
            if (agent.Stage is not (null or "hold")) return null;
            rig.Top ??= TopAhead(person, Placing.TopOf(clip, obj.Fixture), rig.Floor);
            var act = Acts.ForUse(clip, obj.Fixture, agent.UseLabel, rig.Roll);
            // (Free hands on a seat go by the mood.)
            if (act.Id == "sit") return IdleOf(person, agent, snap);
            return act;
        }
        rig.Using = null;
        if (place.Talking)
        {
            if (person.Kind != PoseKind.Talk) return null;
            return Acts.ForTone(agent.TalkTone, person.Speaking);
        }
        if (agent.Action == "shift") { rig.Top = Placing.TopOf("cook", ""); return Acts.ForAction("shift"); }
        if (agent.LingerAt is { } at) { rig.Top = at == "planting" ? 0 : 0.8f; return Acts.ForAction("linger", at); }
        if (agent.Posture is "go" or "ride" || agent.Held != null) return null;
        return IdleOf(person, agent, snap);
    }

    Act IdleOf(Person person, in AgentSnapshot agent, SimSnapshot snap)
    {
        var outside = agent.Story <= 0 && Hearth.Core.Sim.Layout.InsideClosedHouse(agent.X, agent.Z) == null && !Weathers.IsSheltered(agent.X, agent.Z);
        return Acts.Idle(agent.Emotion, agent.EmotionStrength, person.Kind == PoseKind.Sit, outside, snap.Celsius, agent.Nature);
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
        return hit.Count > 0 && ((Vector3)hit[Position]).Y - floor is var top && MathF.Abs(top - y) < 0.13f ? top : y;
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
            foreach (var other in _rigs.Values) if (other.Duvet?.Over(made) == true) return;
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
        if (place.Sleeping) return null;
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
            if (obj.Fixture is "television" or "screen") y = 1.0f;
            if (place.Kind == PoseKind.Sit && obj.Fixture is "seat" or "bench" or "lounge") return null;
            return new Vector3((float)obj.X, floor + y, (float)obj.Z);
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

    /// <summary>The finished floor a story stands on here, before looking.</summary>
    static float FloorEstimate(float x, float z, float story)
    {
        if (story > 0) return (float)Stories.FinishedFloorY(story, AshLoft.ASH_WALL_TOP);
        return Hearth.Core.Sim.Layout.InsideClosedHouse(x, z) != null ? (float)Stories.FINISHED_FLOOR : 0;
    }

    /// <summary>
    /// The floor under the feet (surfaceY): a short ray down the city's collision from a little above
    /// the story's floor, so treads, curbs and slabs carry the body. Nothing near: the story's floor.
    /// </summary>
    readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = LaneCollision.WorldLayer };
    static readonly Variant Position = "position";

    float FloorUnder(float x, float z, float story, float last, bool standing)
    {
        var guess = FloorEstimate(x, z, story);
        if (!standing) return guess;
        var space = GetWorld3D()?.DirectSpaceState;
        if (space == null) return guess;
        var top = MathF.Max(guess, last) + 0.75f;
        // (Every person, every frame: the query and its answer are freed here, not left to the finalizer.)
        _ray.From = new Vector3(x, top, z);
        _ray.To = new Vector3(x, guess - 0.9f, z);
        using var hit = space.IntersectRay(_ray);
        if (hit.Count == 0) return guess;
        var y = ((Vector3)hit[Position]).Y;
        // (A table top or a sill under the point is no floor.)
        return y > guess + 0.62f ? guess : y;
    }
}
