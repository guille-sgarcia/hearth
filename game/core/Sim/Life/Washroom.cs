using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// One at a time in a bathroom while somebody showers or bathes there. Whoever wants the basin or the toilet then, or the shower while
/// another is at the basin, has it on their list and waits beside the door outside; whoever only stands about in there goes out.
/// Nobody waits for ever: who has waited a whole wash for the toilet goes in, who has waited that long to wash comes before anyone new,
/// and a child in somebody's arms never waits. Only in lived worlds, and only where the bathroom is a room of its own with its door: a tub in a one-room house is everybody's.
/// </summary>
public static class Washroom
{
    internal const string WAIT = "Wait for the bathroom";
    /// <summary>A wash's usual length, and the longest anyone is given precedence for having waited (sim minutes).</summary>
    const double A_WASH = 16, LONGEST = 60;

    static bool Washes(string fixture) => fixture is "shower" or "tub";
    static bool Belongs(string fixture) => Washes(fixture) || fixture is "sink" or "toilet";

    /// <summary>Who keeps this person from a piece of a bathroom, though the piece itself is free (null: nobody).</summary>
    public static Agent? Holder(World world, SimObject piece, string exceptId)
    {
        if (!Rhythm.On(world)) return null;
        var fixture = ObjectActions.FixtureOf(piece);
        if (!Belongs(fixture)) return null;
        var alone = Washes(fixture);
        RoomScore? room = null;
        var me = world.Agents.Find((agent) => agent.Id == exceptId);
        if (me?.Life?.Carry == "baby") return null;
        // (Let in already: whoever sets off for it after them is the one to wait.)
        if (me != null) foreach (var action in Channels.ActivitiesOf(me)) if (action.ObjectId == piece.Id || action.Next?.ObjectId == piece.Id) return null;
        if (me != null && TURN.TryGetValue(me, out var turn) && turn == piece.Id) return null;
        var mine = Waited(world, me, piece.Id);
        if (fixture == "toilet" && mine >= A_WASH) return null;
        // (Whoever still stands in there comes out first, or the two meet in the doorway.)
        if (alone && mine is > 0 and < LONGEST && (room = RoomOf(world, piece)) != null)
            foreach (var agent in world.Agents)
                if (agent.Id != exceptId && (agent.Story ?? 0) == room.Story && JsMath.Hypot(agent.X - piece.X, agent.Z - piece.Z) < 12 && ReferenceEquals(HomeRooms.RoomAt(world, agent.X, agent.Z, room.Story), room)) return agent;
        foreach (var agent in world.Agents)
        {
            if (agent.Id == exceptId) continue;
            // (Washing takes the room to oneself: with one after another at the basin their turn would never come.)
            if (agent.Queue is { Count: > 0 } list && list[0].Since != null && Waited(world, agent, list[0].ObjectId) is var theirsSoFar and >= A_WASH and < LONGEST && theirsSoFar > mine &&
                world.Objects.Find((one) => one.Id == list[0].ObjectId) is { } after && after.Id != piece.Id && Washes(ObjectActions.FixtureOf(after)) &&
                (room ??= RoomOf(world, piece)) != null && ReferenceEquals(RoomOf(world, after), room)) return agent;
            foreach (var action in Channels.ActivitiesOf(agent))
            {
                var id = action.Type == "use" ? action.Clip == "answer" ? null : action.ObjectId : action.Type == "go" && action.Next!.Type == "use" ? action.Next.ObjectId : null;
                if (id == null || id == piece.Id) continue;
                SimObject? other = null;
                foreach (var one in world.Objects) if (one.Id == id) { other = one; break; }
                if (other == null || other.ChunkId != piece.ChunkId || (other.Story ?? 0) != (piece.Story ?? 0)) continue;
                var theirs = ObjectActions.FixtureOf(other);
                if (!Belongs(theirs) || !alone && !Washes(theirs)) continue;
                room ??= RoomOf(world, piece);
                if (room == null) return null;
                if (ReferenceEquals(RoomOf(world, other), room)) return agent;
            }
        }
        return null;
    }

    /// <summary>Whose turn it is at which piece, in the moment between their list and the way there.</summary>
    static readonly ConditionalWeakTable<Agent, string> TURN = new();
    internal static void LetIn(Agent agent, string? pieceId)
    {
        if (pieceId == null) TURN.Remove(agent);
        else TURN.AddOrUpdate(agent, pieceId);
    }

    /// <summary>How long they have stood waiting for this piece (sim minutes; 0: they do not).</summary>
    static double Waited(World world, Agent? agent, string pieceId) =>
        agent?.Queue is { Count: > 0 } queue && queue[0].ObjectId == pieceId && queue[0].Since is { } since && (agent.Channels?.Posture ?? agent.Action) is null or { Type: "go", Next.Type: "idle" } ? Math.Max(0, Life.Now(world) - since) : 0;

    static RoomScore? RoomOf(World world, SimObject piece) => HomeRooms.RoomAt(world, piece.X, piece.Z, piece.Story ?? 0) is { Kind: "bathroom" } room ? room : null;

    /// <summary>The door, and the places to wait, the best first: beside it along the wall, then behind those.</summary>
    sealed record Threshold(Vec2 Door, Vec2[] Beside);
    static readonly ConditionalWeakTable<RoomScore, Threshold> DOORS = new();
    static readonly Threshold NONE = new(default, Array.Empty<Vec2>());

    /// <summary>The bathroom's door and the places beside it on the other side of the wall, out of the way of whoever comes out (city metres).</summary>
    static Threshold DoorOf(World world, RoomScore room, SimObject piece)
    {
        if (DOORS.TryGetValue(room, out var known)) return known;
        var found = NONE;
        if (HomeRooms.ModelAt(world, piece.X, piece.Z) is { } model)
            foreach (var door in model.Openings)
            {
                if (door.Kind != "door" || model.Walls.FirstOrDefault((w) => w.Id == door.WallId) is not { } wall || (wall.Story ?? 0) != room.Story) continue;
                double dx = wall.B.X - wall.A.X, dz = wall.B.Z - wall.A.Z, length = JsMath.Hypot(dx, dz);
                if (length < 1e-6) continue;
                (dx, dz) = (dx / length, dz / length);
                var middle = new Vec2(wall.A.X + dx * (door.Along + door.Width / 2), wall.A.Z + dz * (door.Along + door.Width / 2));
                Vec2 At(double out_, double side) => new(middle.X - dz * out_ + dx * side, middle.Z + dx * out_ + dz * side);
                bool left = Geom.PointInPolygon(At(0.4, 0), room.Polygon), right = Geom.PointInPolygon(At(-0.4, 0), room.Polygon);
                if (left == right) continue;
                double way = (left ? -1 : 1) * (wall.Thickness / 2 + 0.55), back = way + Math.Sign(way) * 0.7, aside = door.Width / 2 + 0.5;
                Vec2 City(double out_, double side) => Geom.LocalToCity(model.CityAnchor, At(out_, side));
                bool Open(double out_, double side)
                {
                    for (var k = 0.2; k < 1; k += 0.2)
                    {
                        var on = City(way + (out_ - way) * k, side * k);
                        if (Grid.BodyBlocked(on.X, on.Z, 0.05, room.Story)) return false;
                    }
                    return true;
                }
                var places = new List<Vec2>();
                foreach (var (o, a) in new[] { (way, aside), (way, aside + 0.7), (back, aside + 0.2), (back, aside + 0.9) })
                    foreach (var side in new[] { a, -a })
                        if (Open(o, side)) places.Add(City(o, side));
                found = new Threshold(Geom.LocalToCity(model.CityAnchor, middle), places.ToArray());
                break;
            }
        DOORS.Add(room, found);
        return found;
    }

    /// <summary>Where this person waits for a piece of a bathroom, and the way they look there; null where it has no door to wait at.</summary>
    internal static (double X, double Z, double Yaw)? WaitAt(World world, Agent agent, SimObject piece)
    {
        if (RoomOf(world, piece) is not { } room) return null;
        var door = DoorOf(world, room, piece);
        (double X, double Z, double Yaw)? best = null;
        var nearest = double.MaxValue;
        for (var i = 0; i < door.Beside.Length; i++)
        {
            var spot = door.Beside[i];
            if (Grid.BodyBlocked(spot.X, spot.Z, Grid.BODY_RADIUS, room.Story)) continue;
            if (world.Agents.Any((other) => other != agent && (Near(other.X, other.Z, other.Story ?? 0) ||
                (other.Channels?.Posture ?? other.Action) is { Type: "go", Waypoints: { Count: > 0 } way } && Near(way[^1].X, way[^1].Z, way[^1].Story ?? 0)))) continue;
            bool Near(double x, double z, double story) => story == room.Story && JsMath.Hypot(x - spot.X, z - spot.Z) < 0.5;
            var far = JsMath.Hypot(agent.X - spot.X, agent.Z - spot.Z);
            // (Who stands at one already stays there.)
            far = far < 0.3 && (agent.Story ?? 0) == room.Story ? -1 : far + i / 2;
            if (far >= nearest) continue;
            nearest = far;
            best = (spot.X, spot.Z, JsTrig.Atan2(door.Door.X - spot.X, door.Door.Z - spot.Z));
        }
        return best;
    }

    /// <summary>Once a minute: whoever has nothing else to do and waits for the bathroom goes to its door, and nobody stands about in it.</summary>
    public static void Tick(World world)
    {
        if (!Rhythm.On(world)) return;
        foreach (var agent in world.Agents)
        {
            var posture = agent.Channels?.Posture ?? agent.Action;
            if (posture != null || Channels.LiveTalk(agent) != null) continue;
            SimObject? wanted = null;
            if (agent.Queue is { Count: > 0 } queue)
            {
                if (queue[0].To != null || world.Objects.FirstOrDefault((o) => o.Id == queue[0].ObjectId) is not { } next || !Belongs(ObjectActions.FixtureOf(next)) || !ObjectActions.ReservedBy(world, next.Id, agent.Id)) continue;
                queue[0].Since ??= Life.Now(world);
                // (A basin or a toilet somebody else is at, with nobody washing: they wait where they are, as at any other piece.)
                if (!Washes(ObjectActions.FixtureOf(next)) && Holder(world, next, agent.Id) == null) continue;
                wanted = next;
            }
            else if (HomeRooms.RoomAt(world, agent.X, agent.Z, agent.Story ?? 0) is { Kind: "bathroom" } here)
                wanted = world.Objects.FirstOrDefault((o) => Washes(ObjectActions.FixtureOf(o)) && (o.Story ?? 0) == here.Story && ReferenceEquals(RoomOf(world, o), here) &&
                    (Washer(world, o, agent.Id) != null || world.Agents.Any((other) => other != agent && Waited(world, other, o.Id) > 0)));
            if (wanted == null || WaitAt(world, agent, wanted) is not { } spot) continue;
            if (JsMath.Hypot(agent.X - spot.X, agent.Z - spot.Z) < 0.3) agent.Yaw = spot.Yaw;
            else Actions.WaitBeside(world, agent, spot.X, spot.Z, wanted.Story ?? 0, WAIT);
        }
    }

    /// <summary>Who is at a shower or bath, or on the way to it.</summary>
    static Agent? Washer(World world, SimObject piece, string exceptId)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Id == exceptId) continue;
            foreach (var action in Channels.ActivitiesOf(agent))
                if (action.Type == "use" && action.ObjectId == piece.Id || action.Type == "go" && action.Next!.Type == "use" && action.Next.ObjectId == piece.Id) return agent;
        }
        return null;
    }
}
