using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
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
        public string BuiltKey = "";
        public bool Queued;
        public float Floor;
        public bool Seen;
    }

    readonly Dictionary<string, Rig> _rigs = new();
    readonly Dictionary<string, ObjectSnapshot> _objects = new();
    readonly BlockingCollection<(string Id, People.LookData.Appearance Look, string Key)> _jobs = new();
    readonly ConcurrentQueue<(string Id, Person Person, string Key)> _done = new();
    readonly bool _threaded;
    Thread? _builder;
    int _pending;
    long _objectsFrame = -1;

    /// <summary>Figures waiting to be built or being built.</summary>
    public int BuildQueue => Volatile.Read(ref _pending);
    /// <summary>Agents with a figure in the world.</summary>
    public int Built { get; private set; }
    public int Agents => Math.Min(_rigs.Count, MaxFigures);
    /// <summary>At most this many figures are built (a debugging and memory cap).</summary>
    public int MaxFigures { get; set; } = int.MaxValue;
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
        if (!_threaded) return;
        _builder = new Thread(BuildLoop) { IsBackground = true, Name = "Hearth figures", Priority = ThreadPriority.BelowNormal };
        _builder.Start();
    }

    public override void _ExitTree()
    {
        _jobs.CompleteAdding();
    }

    void BuildLoop()
    {
        foreach (var job in _jobs.GetConsumingEnumerable())
        {
            try
            {
                var person = Person.Build(job.Look);
                _done.Enqueue((job.Id, person, job.Key));
            }
            catch (Exception error)
            {
                GD.PushError($"Could not build {job.Id}: {error.Message}");
                Interlocked.Decrement(ref _pending);
            }
        }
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

        // New faces and new looks go on the build queue, the controlled one and the nearest first.
        List<(float, Rig, CoreLook)>? wanted = null;
        foreach (var agent in snap.Agents)
        {
            if (!_rigs.TryGetValue(agent.Id, out var rig)) _rigs[agent.Id] = rig = new Rig { Id = agent.Id };
            rig.Seen = true;
            if (!ReferenceEquals(rig.LookRef, agent.Appearance))
            {
                rig.LookRef = agent.Appearance;
                var key = LookBridge.KeyOf(agent.Appearance);
                if (key != rig.WantKey)
                {
                    rig.WantKey = key;
                    if (!rig.Queued)
                    {
                        var d = agent.Id == controlledId ? -1 : new Vector2((float)agent.X - near.X, (float)agent.Z - near.Z).Length();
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
                _rigs[id].Person?.QueueFree();
                _rigs.Remove(id);
            }
        }
        TakeBuilt(snap);

        state.Bodies.Clear();
        var built = 0;
        foreach (var agent in snap.Agents)
        {
            var rig = _rigs[agent.Id];
            if (rig.Person is not { } person) continue;
            built++;
            Place(rig, person, agent, snap);
            if (person.Visible) state.Bodies.Add(person.Position);
        }
        Built = built;
    }

    void Queue(Rig rig, CoreLook look)
    {
        rig.Queued = true;
        Interlocked.Increment(ref _pending);
        var drawn = LookBridge.ToDrawn(look);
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
            _done.Enqueue((job.Id, Person.Build(job.Look), job.Key));
        }
        while (_done.TryDequeue(out var done))
        {
            Interlocked.Decrement(ref _pending);
            if (!_rigs.TryGetValue(done.Id, out var rig))
            {
                done.Person.Free();
                continue;
            }
            rig.Queued = false;
            GD.Print($"People: {done.Id} built in {Figure.LastBuild.GetValueOrDefault("total")} ms");
            var old = rig.Person;
            var person = done.Person;
            person.Name = done.Id;
            person.Manner = (int)((uint)done.Id.GetHashCode() % 4);
            person.Ground = (_, _) => rig.Floor;
            rig.Person = person;
            rig.BuiltKey = done.Key;
            AddChild(person);
            if (old != null)
            {
                person.MoveTo(old.Position.X, old.Position.Z, old.Rotation.Y);
                old.QueueFree();
            }
            // The look moved on while this one was cut: cut the newer one.
            if (rig.WantKey != done.Key && rig.LookRef != null) Queue(rig, rig.LookRef);
        }
    }

    void Place(Rig rig, Person person, in AgentSnapshot agent, SimSnapshot snap)
    {
        var place = Placing.Of(agent, snap, _objects);
        person.Visible = !place.Hidden;
        if (place.Hidden) return;
        var story = (float)agent.Story;
        var floor = place.Floor ?? FloorUnder(place.X, place.Z, story, rig.Floor, place.Kind is PoseKind.Idle or PoseKind.Walk or PoseKind.Talk or PoseKind.Work);
        var x = place.X;
        var z = place.Z;
        if (place.InBed && person.Figure is { } figure)
        {
            // The back on the mattress: the hip joint a hand's width above it.
            var hip = figure.Plan.Joints[0].Y * figure.Plan.Marks.Scale;
            floor = FloorEstimate(x, z, story) + place.Seat + 0.12f - hip;
        }
        rig.Floor = floor;
        person.SeatHeight = place.Seat;
        if (place.Kind is PoseKind.Idle or PoseKind.Walk)
        {
            if (person.Kind is not (PoseKind.Idle or PoseKind.Walk)) person.SetPose(PoseKind.Idle, 0.35f);
        }
        else person.SetPose(place.Kind, place.Kind is PoseKind.Sleep or PoseKind.Sit ? 0.5f : 0.3f);
        // Talking, face where the partner is drawn (on their seat, not at its use point).
        var yaw = place.Yaw;
        if (place.Talking && place.Kind == PoseKind.Talk && agent.PartnerId is { } partner && _rigs.TryGetValue(partner, out var other) && other.Person is { Visible: true } them)
        {
            var tx = them.Position.X - x;
            var tz = them.Position.Z - z;
            if (tx * tx + tz * tz > 0.04f) yaw = MathF.Atan2(tx, tz);
        }
        person.MoveTo(x, z, yaw);
        person.Talking = place.Talking;
        person.Shelter = story > 0 || Weathers.IsSheltered(x, z) ? 0 : 1;

        // The face: mood sets the resting look; talking, eating and working play over it.
        float smile = 0, frown = 0, browDown = 0, browUp = 0, jaw = Figure.RestJaw, pucker = 0;
        if (agent.Mood == "Content") smile = 0.5f;
        else if (agent.Mood == "Steady") smile = 0.12f;
        else
        {
            frown = 0.55f;
            browDown = 0.25f;
        }
        if (place.Talking)
        {
            browUp = MathF.Max(0, MathF.Sin(person.Phase * 3.1f * 0.31f)) * 0.6f;
            frown *= 0.3f;
        }
        else if (place.Eating)
        {
            jaw = Figure.RestJaw + 0.22f * MathF.Max(0, MathF.Sin(person.Phase * 2.4f));
            pucker = 0.2f;
        }
        else if (place.Working) browDown = MathF.Max(browDown, 0.3f);
        else if (place.Sleeping)
        {
            smile = frown = browDown = 0;
            jaw = Figure.RestJaw + 0.08f;
        }
        else browUp = MathF.Pow(MathF.Max(0, MathF.Sin(person.Phase * 0.17f + agent.Name.Length)), 6) * 0.5f;
        person.Express("smile", smile);
        person.Express("frown", frown);
        person.Express("browDown", browDown);
        person.Express("browUp", browUp);
        person.Express("jaw", jaw);
        person.Express("pucker", pucker);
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
    float FloorUnder(float x, float z, float story, float last, bool standing)
    {
        var guess = FloorEstimate(x, z, story);
        if (!standing) return guess;
        var space = GetWorld3D()?.DirectSpaceState;
        if (space == null) return guess;
        var top = MathF.Max(guess, last) + 0.75f;
        var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(x, top, z), new Vector3(x, guess - 0.9f, z), LaneCollision.WorldLayer));
        if (hit.Count == 0) return guess;
        var y = ((Vector3)hit["position"]).Y;
        // (A table top or a sill under the point is no floor.)
        return y > guess + 0.62f ? guess : y;
    }
}
