using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// The children too small to be residents yet: a baby in its cot as a wrapped bundle (in arms it is held
/// like anything else in hand, see <see cref="PeopleView"/>), and from two years old a small figure of
/// their own: about the room on their feet or on hands and knees, down with a bump, sat with their blocks, arms up to
/// whoever comes near, in a tantrum when nobody does, carried on the arm by whoever has them, or asleep in the cot. Where a
/// small one goes within the room is this view's own affair: the sim has them by their cot all the while.
/// </summary>
public partial class LittleOnes : Node3D
{
    readonly Dictionary<string, Node3D> _bundles = new();
    readonly LittleLooks _looks = new();
    /// <summary>The skin each wrapped baby was last given.</summary>
    readonly Dictionary<string, string> _tints = new();
    readonly SimSnapshot _snap = new();
    readonly LaneState _state = new();
    readonly HashSet<string> _seen = new();
    readonly List<string> _gone = new();
    PeopleView? _walkers;
    float _time, _dt;

    /// <summary>What one of them is up to.</summary>
    sealed class Ways
    {
        public readonly Little Body = new();
        public Vector2 At, Home, Goal;
        public float Yaw, Left = 1, Upset;
        public bool Placed, Falls;
        public Touch? Arms;
        public Node3D? Blocks;
        public Random Dice = new();
    }
    readonly Dictionary<string, Ways> _ways = new();
    long _world;
    /// <summary>The grown people, for whoever picks one up or comes near.</summary>
    public PeopleView? Grown { get; set; }

    public LittleOnes() => Name = "LittleOnes";

    /// <summary>The figures of those on their feet, if there are any (for scripts and stills).</summary>
    public PeopleView? Walkers => _walkers;

    public void Sync(SimSnapshot snap, Vector3 near)
    {
        if (snap.Infants.Count == 0 && _bundles.Count == 0 && _walkers == null) return;
        _dt = MathF.Min(0.1f, (float)GetProcessDeltaTime()); _time += _dt;
        if (snap.WorldVersion != _world)
        {
            _world = snap.WorldVersion;
            foreach (var way in _ways.Values) { way.Arms?.Release(); way.Arms = null; way.Placed = false; }
            _walkers?.Arrive();
        }
        _seen.Clear();
        _snap.Agents.Clear();
        _snap.Objects.Clear();
        foreach (var infant in snap.Infants)
        {
            ObjectSnapshot? cot = null;
            foreach (var obj in snap.Objects) if (obj.Id == infant.CotId) { cot = obj; break; }
            if (cot is not { } bed) continue;
            if (!infant.Swaddled) Walk(infant, bed, snap);
            else if (infant.HeldBy == null) Lay(infant, bed);
        }
        _gone.Clear();
        foreach (var id in _bundles.Keys) if (!_seen.Contains(id)) _gone.Add(id);
        List<string>? grown = null;
        foreach (var id in _ways.Keys) { bool here = false; foreach (var infant in snap.Infants) here |= infant.Id == id && !infant.Swaddled; if (!here) (grown ??= new()).Add(id); }
        if (grown != null) foreach (var id in grown) { _ways[id].Arms?.Release(); _ways[id].Blocks?.QueueFree(); _ways.Remove(id); _looks.Forget(id); _walkers?.OnFloor.Remove(id); }
        foreach (var id in _gone)
        {
            _bundles[id].QueueFree();
            _bundles.Remove(id); _tints.Remove(id);
        }
        if (_walkers == null) return;
        _snap.CopyClock(snap);
        foreach (var agent in _snap.Agents) if (_walkers.Of(agent.Id) is { } one && _ways.TryGetValue(agent.Id, out var way)) one.Puppet.Little = agent.Action == "use" ? null : way.Body;
        _walkers.Sync(_snap, null, near, _state);
    }

    /// <summary>The next thing to do, by how they feel and who is near.</summary>
    void Next(Ways way, in InfantSnapshot infant, Vector3? someone)
    {
        var body = way.Body;
        double roll = way.Dice.NextDouble();
        // (From the floor they get up first, or go on on hands and knees.)
        if (body.Now == Doing.Tumble) { body.Do(roll < 0.4 ? Doing.Sit : Doing.Stand); way.Left = 1.2f; return; }
        bool near = someone is { } them && new Vector2(them.X, them.Z).DistanceTo(way.At) < 2.4f;
        if (near && roll < 0.3) { body.Do(Doing.Reach); way.Left = 2.5f + 2 * (float)way.Dice.NextDouble(); return; }
        if (roll < 0.62 && Room(way) is { } spot)
        {
            way.Goal = spot;
            bool crawls = way.Dice.NextDouble() < (infant.Years < 3 ? 0.35 : 0.12);
            body.Do(crawls ? Doing.Crawl : Doing.Toddle);
            way.Falls = !crawls && way.Dice.NextDouble() < (infant.Years < 3 ? 0.4 : 0.15);
            way.Left = 12;
            return;
        }
        if (roll < 0.9) { body.Do(Doing.Play); way.Left = 6 + 8 * (float)way.Dice.NextDouble(); return; }
        body.Do(Doing.Stand); way.Left = 1.5f + 2 * (float)way.Dice.NextDouble();
    }

    readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = LaneCollision.WorldLayer };

    /// <summary>Somewhere within a few steps of the cot with nothing in the way, or null.</summary>
    Vector2? Room(Ways way)
    {
        if (GetWorld3D()?.DirectSpaceState is not { } space) return null;
        for (int i = 0; i < 8; i++)
        {
            float turn = (float)way.Dice.NextDouble() * MathF.Tau, far = 0.7f + 1.5f * (float)way.Dice.NextDouble();
            var to = way.Home + new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * far;
            var go = to - way.At;
            if (go.Length() < 0.5f) continue;
            var on = go.Normalized(); var aside = new Vector2(on.Y, -on.X) * 0.2f;
            bool clear = true;
            foreach (float side in new[] { -1f, 0, 1f })
            {
                float floor = (float)Steps.HOUSE_FLOOR;
                var a = way.At + aside * side; var b = to + on * 0.3f + aside * side;
                _ray.From = new Vector3(a.X, floor + 0.22f, a.Y); _ray.To = new Vector3(b.X, floor + 0.22f, b.Y);
                using var hit = space.IntersectRay(_ray);
                if (hit.Count > 0) { clear = false; break; }
            }
            if (clear && Hearth.Core.Sim.Layout.InsideClosedHouse(to.X, to.Y) != null) return to;
        }
        return null;
    }

    /// <summary>A frame of one who is up and about.</summary>
    void About(Ways way, in InfantSnapshot infant, SimSnapshot snap)
    {
        var home = new Vector2((float)infant.X, (float)infant.Z);
        if (!way.Placed || way.At.DistanceTo(home) > 4) { way.Placed = true; way.At = way.Home = home; way.Yaw = (float)infant.Yaw; way.Dice = new Random((int)(infant.Id.Length * 7919 + home.X * 100)); foreach (char c in infant.Id) way.Dice = new Random(way.Dice.Next() ^ c); }
        if (infant.HeldBy == null) way.Home = home;
        // Whoever is nearest of the household.
        Vector3? someone = null; float best = 3;
        if (Grown is { } people)
            foreach (var (_, person) in people.People())
            {
                float d = new Vector2(person.Position.X, person.Position.Z).DistanceTo(way.At);
                if (d < best && MathF.Abs(person.Position.Y - (float)Steps.HOUSE_FLOOR) < 0.6f) { best = d; someone = person.HeadWorld; }
            }
        var body = way.Body;
        body.Looks = body.Now is Doing.Reach or Doing.Sit or Doing.Stand ? someone : null;
        way.Left -= _dt;
        // (Crying with nobody coming, it is on the floor with them.)
        way.Upset = infant.Crying ? way.Upset + _dt : 0;
        if (infant.Crying) { if (body.Now != Doing.Tantrum && way.Upset > 1.5f) { body.Do(best < 1.1f ? Doing.Reach : Doing.Tantrum); way.Left = 4; } else if (way.Left < 0) { body.Do(best < 1.1f && body.Now != Doing.Reach ? Doing.Reach : Doing.Tantrum); way.Left = 5; } }
        else if (body.Now == Doing.Tantrum) { body.Do(Doing.Sit); way.Left = 2; }
        else if (way.Left <= 0) Next(way, infant, someone);
        if (body.Now is Doing.Toddle or Doing.Crawl)
        {
            var go = way.Goal - way.At; float far = go.Length();
            if (far < 0.05f) { body.Do(way.Dice.NextDouble() < 0.5 ? Doing.Stand : Doing.Play); way.Left = body.Now == Doing.Play ? 8 : 1.5f; }
            else if (way.Falls && body.For > 1.1f && far < 0.9f) { way.Falls = false; body.Do(Doing.Tumble); way.Left = 1.8f; }
            else
            {
                float pace = body.Now == Doing.Crawl ? 0.36f : 0.58f;
                // (Off slowly, and slowly to a stop; a little to one side and the other on the way.)
                pace *= Math.Clamp(body.For * 1.6f, 0.15f, 1) * Math.Clamp(far * 4, 0.3f, 1);
                float want = MathF.Atan2(go.X, go.Y) + 0.28f * MathF.Sin(body.For * 2.1f) * Math.Clamp(far - 0.3f, 0, 1), round = want - way.Yaw;
                round -= MathF.Floor((round + MathF.PI) / MathF.Tau) * MathF.Tau;
                way.Yaw += Math.Clamp(round, -3.4f * _dt, 3.4f * _dt);
                if (MathF.Abs(round) < 1) way.At += new Vector2(MathF.Sin(way.Yaw), MathF.Cos(way.Yaw)) * (pace * _dt);
            }
        }
        else if (body.Now == Doing.Reach && someone is { } face)
        {
            float round = MathF.Atan2(face.X - way.At.X, face.Z - way.At.Y) - way.Yaw; round -= MathF.Floor((round + MathF.PI) / MathF.Tau) * MathF.Tau;
            way.Yaw += Math.Clamp(round, -3 * _dt, 3 * _dt);
        }
        // Their blocks, on the floor between their feet while they play.
        if (way.Blocks == null && body.Now == Doing.Play && ResourceLoader.Exists(BLOCKS)) { way.Blocks = GD.Load<PackedScene>(BLOCKS).Instantiate<Node3D>(); way.Blocks.Scale = Vector3.One * 0.55f; AddChild(way.Blocks); }
        if (way.Blocks != null)
        {
            bool shown = body.Now == Doing.Play && body.For > 0.6f && infant.HeldBy == null;
            if (shown && !way.Blocks.Visible || body.For < 0.7f) way.Blocks.GlobalPosition = new Vector3(way.At.X + MathF.Sin(way.Yaw) * 0.27f, (float)Steps.HOUSE_FLOOR, way.At.Y + MathF.Cos(way.Yaw) * 0.27f);
            way.Blocks.Visible = shown;
        }
    }
    const string BLOCKS = "res://models/props/home/toy-blocks.glb";

    /// <summary>Up on the arm of whoever has them now, and down again when they are let go.</summary>
    void Carry(Ways way, in InfantSnapshot infant)
    {
        if (way.Arms is { } arms)
        {
            var small = _walkers?.Of(infant.Id);
            if (small == null || !small.Visible || arms.RoleOf(small.Puppet) == 0) arms.Alive = false;
            if (infant.HeldBy == null) arms.End();
            arms.Step(_dt, infant.HeldBy != null);
            if (arms.Done)
            {
                arms.Release(); way.Arms = null;
                if (small != null) (way.At, way.Yaw) = (new Vector2(small.Motion.X, small.Motion.Z), small.Rotation.Y);
                way.Body.Do(Doing.Stand); way.Left = 1.5f;
            }
            return;
        }
        if (infant.HeldBy is not { } id || Grown?.Of(id) is not { Visible: true, Kind: not (PoseKind.Sleep or PoseKind.Sit) } them || _walkers?.Of(infant.Id) is not { Visible: true } one || them.Puppet.Touch != null) return;
        if (new Vector2(them.Motion.X, them.Motion.Z).DistanceTo(way.At) > 2.2f) (way.At, way.Yaw) = (new Vector2(them.Motion.X, them.Motion.Z) + new Vector2(them.Basis.Z.X, them.Basis.Z.Z).Normalized() * 0.7f, them.Rotation.Y + MathF.PI);
        way.Body.Do(Doing.Stand);
        if (!Touch.May(PairActs.For(Touches.PICK_UP)!, them.Puppet, one.Puppet)) return;
        way.Arms = new Touch(PairActs.For(Touches.PICK_UP)!, them.Puppet, one.Puppet);
    }

    void Lay(in InfantSnapshot infant, in ObjectSnapshot cot)
    {
        _seen.Add(infant.Id);
        if (!_bundles.TryGetValue(infant.Id, out var bundle))
        {
            if (!ResourceLoader.Exists(Bundle.Model)) return;
            bundle = GD.Load<PackedScene>(Bundle.Model).Instantiate<Node3D>();
            bundle.Name = infant.Id;
            AddChild(bundle);
            _bundles[infant.Id] = bundle;
        }
        // (By the skin, not once by the name: another day's baby lay there in this one's.)
        if (_tints.GetValueOrDefault(infant.Id) != infant.Skin) { Bundle.Tint(bundle, infant.Skin); _tints[infant.Id] = infant.Skin; }
        var floor = (float)Steps.HOUSE_FLOOR;
        var yaw = Mathf.Atan2((float)(cot.UseX - cot.X), (float)(cot.UseZ - cot.Z));
        // Crying is a restless wrap; asleep and content are still.
        var stir = infant.Crying ? 0.05f * Mathf.Sin(_time * 7) * (0.6f + 0.4f * Mathf.Sin(_time * 1.7f)) : 0;
        bundle.Position = new Vector3((float)cot.X, floor + MATTRESS, (float)cot.Z);
        bundle.Rotation = new Vector3(stir, yaw, 0);
    }

    /// <summary>The cot's mattress over the floor (art/sculta/cot.sculta).</summary>
    const float MATTRESS = 0.47f;

    void Walk(in InfantSnapshot infant, in ObjectSnapshot cot, SimSnapshot snap)
    {
        if (infant.Look == null) return;
        if (_walkers == null)
        {
            _walkers = new PeopleView { KeepsShapes = false };
            AddChild(_walkers);
        }
        var look = _looks.Of(infant.Id, infant.Look, Math.Floor(infant.Years));
        var asleep = infant.Asleep && infant.HeldBy == null;
        if (!_ways.TryGetValue(infant.Id, out var way)) _ways[infant.Id] = way = new Ways();
        Carry(way, infant);
        if (asleep) { way.Placed = false; if (way.Blocks != null) way.Blocks.Visible = false; }
        else if (way.Arms == null) About(way, infant, snap);
        else way.Body.Looks = null;
        // (Sat on the floor: a posture the view's own pose table has no piece for.)
        _walkers.OnFloor[infant.Id] = !asleep && way.Arms == null && way.Body.Under == PoseKind.Sit;
        _snap.Objects.Add(cot);
        _snap.Agents.Add(new AgentSnapshot(infant.Id, infant.Name, "child", asleep ? infant.X : way.At.X, asleep ? infant.Z : way.At.Y, asleep ? infant.Yaw : way.Yaw, 0, asleep ? "use" : null, asleep ? "sleep" : null, asleep ? cot.Id : null, null,
            80, 80, 80, 60, 70, 80, 80, 0, infant.Crying ? "sad" : "content", null, null, look)
        { Stage = asleep ? "hold" : null, EmotionStrength = infant.Crying ? 1 : 0.4 });
    }
}
