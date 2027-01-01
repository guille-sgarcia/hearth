using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>The handset of a telephone is off its stand while it is at somebody's ear.</summary>
public sealed partial class HandsetFitting : Fitting
{
    readonly Node3D? _handset;
    bool _taken;
    float _idle;

    public HandsetFitting(Node3D piece)
    {
        Name = "Handset in use";
        _handset = piece.FindChild("*handset*", true, false) as Node3D;
    }

    /// <summary>This frame of someone at it: whether they have it in the hand.</summary>
    public void Drive(bool taken) { _idle = 0; _taken = taken; }

    public override void CarryOn(Fitting old) { if (old is HandsetFitting was) (_taken, _idle) = (was._taken, was._idle); }
    public override string State => _taken ? "off its stand" : "on its stand";

    public override bool Step(float dt)
    {
        _idle += dt;
        if (_idle > 0.1f) _taken = false;
        if (_handset != null) _handset.Visible = !_taken;
        Moved(_taken);
        return _idle > 0.5f;
    }

    public override void _ExitTree()
    {
        Moved(false);
        if (_handset != null && IsInstanceValid(_handset)) _handset.Visible = true;
    }
}

/// <summary>What answers the hands about the house: the cover of a bed that is made, the plate left where they ate, a desk that has its own things on it.</summary>
public partial class PeopleView
{
    sealed partial class Rig
    {
        /// <summary>The cover of the bed they make, and the bed.</summary>
        public DuvetView? Making;
        /// <summary>Where they stand to make it, which way they look there and how long the way takes; how far along they are, and how long they have been at it.</summary>
        public (string Bed, Vector2 At, float Yaw, float Takes)? BedAt;
        public float BedOn, BedFor;
        /// <summary>The plate they ate from, where it stood last; and what is left of it on the table.</summary>
        public Transform3D? PlateAt;
        public Node3D? Plate;
        public string PlateOn = "";
        public Vector3 PlateBy;
        public float PlateFor;
        /// <summary>How much further ahead than usual the table they eat at begins.</summary>
        public float Away;
        /// <summary>The desk they are at, and whether something stands on it where theirs would.</summary>
        public string Desk = "";
    }

    /// <summary>After everyone is in their place: what each of them is at answers.</summary>
    void AtHome(Rig rig, Person person, in AgentSnapshot agent)
    {
        var acts = person.Anim.Acts;
        bool uses = agent.Action == "use" && !Posted.ContainsKey(agent.Id);
        Makes(rig, person, agent, uses && agent.Clip == "tidy");
        Plates(rig, person, agent, uses && agent.Clip == "eat");
        if (uses && agent.Clip == "call" && agent.ObjectId is { } phone && Beds is { } drawn && acts.Move != "")
        {
            _fittings ??= new Fittings(drawn.Drawn, this);
            (_fittings.Had<HandsetFitting>(phone) ?? _fittings.Of(phone, static node => new HandsetFitting(node)))?.Drive(acts.Has && Array.IndexOf(acts.With, "receiver") >= 0);
        }
        bool desk = uses && agent.ObjectId is { } at && _objects.TryGetValue(at, out var piece) && piece.Fixture == "desk";
        if (!desk) { rig.Desk = ""; person.Without = null; }
        else if (acts.Move is "type" or "mouse" && rig.Desk != agent.ObjectId) { rig.Desk = agent.ObjectId!; person.Without = Taken(rig, person, rig.Desk) ? "laptop" : null; }
    }

    /// <summary>How much further off than it is drawn a plate has to stand to be on the table, and not over its edge: a chair stands back from it.</summary>
    float Beyond(Person person, float? usual, float floor)
    {
        if (usual is not { } y || GetWorld3D()?.DirectSpaceState is not { } space) return 0;
        for (float far = 0.20f; far < 0.56f; far += 0.03f)
        {
            var ahead = person.Position + new Vector3(MathF.Sin(person.Rotation.Y), 0, MathF.Cos(person.Rotation.Y)) * far;
            _ray.From = new Vector3(ahead.X, floor + y + 0.35f, ahead.Z);
            _ray.To = new Vector3(ahead.X, floor + y - 0.13f, ahead.Z);
            using var hit = space.IntersectRay(_ray);
            // (Half a plate, and a finger's breadth of table before it.)
            if (hit.Count > 0) return Math.Clamp(far + 0.14f - 0.36f, 0, 0.24f);
        }
        return 0;
    }

    /// <summary>Something else stands on the desk where they would open their own.</summary>
    bool Taken(Rig rig, Person person, string desk)
    {
        if (GetWorld3D()?.DirectSpaceState is not { } space || rig.Top is not { } top) return false;
        var own = Beds?.Drawn(desk);
        for (int i = 0; i < 3; i++)
        {
            var ahead = person.Position + new Vector3(MathF.Sin(person.Rotation.Y), 0, MathF.Cos(person.Rotation.Y)) * (0.40f + 0.08f * i);
            _ray.From = new Vector3(ahead.X, rig.Floor + top + 0.5f, ahead.Z);
            _ray.To = new Vector3(ahead.X, rig.Floor + top + 0.02f, ahead.Z);
            using var hit = space.IntersectRay(_ray);
            if (hit.Count > 0 && hit["collider"].As<Node>() is { } thing && own?.IsAncestorOf(thing) != true) return true;
        }
        return false;
    }

    static readonly float BedOut = (float)ObjectActions.EXIT_SECONDS.GetValueOrDefault("tidy", 0.6);

    /// <summary>
    /// A bed is made from beside it. Where people come to one is at its head, or well off it: they go on from there to the
    /// middle of the nearer side that is free, or to its foot, and back before they are done.
    /// </summary>
    void AtBed(Rig rig, in AgentSnapshot agent, ref Placement place)
    {
        if (agent.Action != "use" || agent.Clip != "tidy" || Posted.ContainsKey(agent.Id) || agent.ObjectId is not { } id) { rig.BedAt = null; return; }
        var from = new Vector2(place.X, place.Z);
        if (rig.BedAt?.Bed != id)
        {
            if (agent.Stage == "exit" || Beds?.Of(id)?.Duvet is not { } duvet) { rig.BedAt = null; return; }
            rig.BedAt = Beside(duvet, from, rig.Floor) is { } spot ? (id, spot.At, spot.Yaw, MathF.Max(0.35f, from.DistanceTo(spot.At) / 1.35f)) : (id, from, place.Yaw, 0.01f);
            rig.BedFor = 0;
        }
        var (_, at, yaw, takes) = rig.BedAt!.Value;
        if (!_stopped) rig.BedFor += (float)_dt;
        float rest = agent.Stage == "exit" ? BedOut - (float)agent.StageTime : agent.HoldLeft < 0 ? 99 : (float)(agent.HoldLeft / _minutesASecond) + BedOut;
        bool back = rest < takes;
        rig.BedOn = Mixer<int>.Smooth(Math.Clamp(MathF.Min(rig.BedFor, rest) / takes, 0, 1));
        var there = from.Lerp(at, rig.BedOn); var way = back ? from - at : at - from;
        float turned = way.LengthSquared() > 0.09f && rig.BedOn < 0.75f ? MathF.Atan2(way.X, way.Y) : yaw;
        place = new Placement { X = there.X, Z = there.Y, Yaw = turned, Kind = rig.BedOn > 0.95f ? PoseKind.Work : PoseKind.Idle, Talking = false };
    }

    /// <summary>The nearest place to make a bed from that can be walked to straight (null: none).</summary>
    (Vector2 At, float Yaw)? Beside(Duvet duvet, Vector2 from, float floor)
    {
        if (GetWorld3D()?.DirectSpaceState is not { } space) return null;
        const float off = 0.34f;
        float mid = (duvet.Left + duvet.Right) / 2, along = duvet.Start + duvet.Long * 0.45f;
        (Vector2, float)? best = null; float least = 2.2f;
        foreach (var (x, z, inX, inZ) in new[] { (duvet.Left - off, along, 1f, 0f), (duvet.Right + off, along, -1f, 0f), (mid, duvet.Bed.Length + off, 0f, -1f) })
        {
            Vector3 spot = duvet.Out(x, 0, z), into = duvet.Out(x + inX, 0, z + inZ) - spot;
            var at = new Vector2(spot.X, spot.Z); float far = from.DistanceTo(at);
            if (far >= least) continue;
            bool free = true;
            // (At the knee and at the hip, a shoulder's width; and nothing on the floor where they stand.)
            var aside = far > 0.05f ? (at - from).Orthogonal() / far * 0.16f : Vector2.Zero;
            for (int i = 0; i < 4 && free; i++)
            {
                var o = i % 2 == 0 ? aside : -aside; float y = floor + (i < 2 ? 0.3f : 0.75f);
                _ray.From = new Vector3(from.X + o.X, y, from.Y + o.Y); _ray.To = new Vector3(at.X + o.X, y, at.Y + o.Y);
                using var hit = space.IntersectRay(_ray);
                free = hit.Count == 0;
            }
            if (free)
            {
                _ray.From = new Vector3(at.X, floor + 1.2f, at.Y); _ray.To = new Vector3(at.X, floor + 0.12f, at.Y);
                using var hit = space.IntersectRay(_ray);
                free = hit.Count == 0;
            }
            if (free) (best, least) = ((at, MathF.Atan2(into.X, into.Z)), far);
        }
        return best;
    }

    /// <summary>The cover thrown out and smoothed by whoever makes the bed.</summary>
    void Makes(Rig rig, Person person, in AgentSnapshot agent, bool at)
    {
        var made = at ? Beds?.Of(agent.ObjectId ?? "") : null;
        if (rig.Making is { } had && (made == null || had.Of != person || !had.Holds || !had.Over(made))) { had.Release(); rig.Making = null; }
        if (made?.Duvet == null || person.Figure is not { } figure || person.Position.DistanceSquaredTo(_eye) > 26 * 26) return;
        if (rig.Making == null)
        {
            // (Once it lies as it should they are done: nothing is brought out for the last of it.)
            if (agent.Stage is not ("enter" or "hold")) return;
            foreach (var other in _rigs.Values) if (other.Duvet?.Over(made) == true || other.Making?.Over(made) == true) return;
            AddChild(rig.Making = new DuvetView(made, person));
        }
        var acts = person.Anim.Acts; var world = figure.Skeleton.GlobalTransform; var frames = figure.Posing.Frames();
        rig.Making.Air(acts.Move, acts.Round, acts.Done, agent.Stage == "exit", world * frames[Bone.HandL].Origin, world * frames[Bone.HandR].Origin, new Vector2(MathF.Sin(person.Rotation.Y), MathF.Cos(person.Rotation.Y)), _stopped ? 0 : (float)_dt);
    }

    /// <summary>The plate stays on the table, empty, until they take it to be washed.</summary>
    void Plates(Rig rig, Person person, in AgentSnapshot agent, bool eats)
    {
        if (eats && agent.Stage != "exit" && agent.ObjectId is { } table)
        {
            Clear(rig);
            if (Array.IndexOf(person.Anim.Acts.With, "plate") >= 0 && person.Figure is { } figure && _objects.TryGetValue(table, out var on))
                (rig.PlateAt, rig.PlateOn, rig.PlateBy, rig.PlateFor) = (figure.Skeleton.GlobalTransform * figure.Posing.ToolAt(Tools.For("plate")), table, new Vector3((float)on.X, 0, (float)on.Z), 0);
            return;
        }
        if (rig.PlateAt is not { } at) return;
        rig.PlateFor += (float)_dt;
        // (Washed or taken up again; or the table is gone, or somewhere else.)
        bool gone = !agent.Dish && !eats && rig.PlateFor > 1 || agent.Held == "plate" && !eats
            || !_objects.TryGetValue(rig.PlateOn, out var piece) || MathF.Abs((float)piece.X - rig.PlateBy.X) + MathF.Abs((float)piece.Z - rig.PlateBy.Z) > 0.01f;
        if (gone) { Clear(rig); rig.PlateAt = null; return; }
        if (rig.Plate != null) return;
        if (Person.Emptied("plate") is not { } plate) { rig.PlateAt = null; return; }
        plate.Name = "Plate left";
        plate.TopLevel = true;
        AddChild(rig.Plate = plate);
        // (Level, whatever the body did as it rose.)
        plate.GlobalTransform = new Transform3D(new Basis(Vector3.Up, at.Basis.GetEuler().Y), at.Origin);
    }

    static void Clear(Rig rig) { rig.Plate?.QueueFree(); rig.Plate = null; }

    /// <summary>Somebody is gone: what was theirs about the house goes too.</summary>
    static void Away(Rig rig) { Clear(rig); rig.PlateAt = null; rig.Making?.Release(); rig.Making = null; }
}
