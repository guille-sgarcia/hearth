using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.CharacterMind;

// character-mind/src types, city.ts, rooms.ts and pathing.ts (the rest of the package is in Life.cs, Schema.cs, Lane.cs):
// the street and room graph `street-map.ts` routes on.

public sealed class MindInputError : Exception
{
    public MindInputError(string message) : base(message) { }
}

public readonly record struct CityPoint(double X, double Z);

public sealed class CityPlace
{
    public string Id = "";
    public string Name = "";
    public string Kind = "";
    public double X, Z, Radius;
    public string? GateNodeId;
}

public sealed class WalkNode
{
    public string Id = "";
    public double X, Z;
    public CityPoint P => new(X, Z);
}

public sealed class WalkLink
{
    public string From = "";
    public string To = "";
    public double? Meters;
}

public sealed class FloorRoom
{
    public string Id = "", PlaceId = "", Name = "";
    public double MinX, MinZ, MaxX, MaxZ;
}

public sealed class Doorway
{
    public string Id = "";
    public double X, Z;
    public string A = "", B = "";
}

public sealed class RoomSpot
{
    public string Id = "", PlaceId = "", RoomId = "", Name = "";
    public double X, Z;
}

public sealed class Edge
{
    public string To = "";
    public double Meters;
}

public sealed class CompiledRooms
{
    public OrderedMap<FloorRoom> Rooms = new();
    public OrderedMap<Doorway> Doors = new();
    public OrderedMap<RoomSpot> Spots = new();
    public OrderedMap<WalkNode> Nodes = new();
    public OrderedMap<List<Edge>> Out = new();
}

public sealed class CityMap
{
    public List<CityPlace> Places = new();
    public List<WalkNode> Walk = new();
    public List<WalkLink> Links = new();
    public (List<FloorRoom> Rooms, List<Doorway> Doors, List<RoomSpot> Spots)? Interiors;
}

public sealed class CompiledCity
{
    public OrderedMap<CityPlace> Places = new();
    public OrderedMap<WalkNode> Nodes = new();
    public OrderedMap<List<Edge>> Out = new();
    public CompiledRooms? Interior;
}

public sealed class RouteSegment
{
    public CityPoint From, To;
    public double Meters;
}

public sealed class Route
{
    public string? DestinationId;
    public string? SpotId;
    public List<RouteSegment> Segments = new();
    public double Meters;
    public List<CityPoint> Points = new();
}

/// <summary>character-mind city.ts, rooms.ts and pathing.ts.</summary>
public static partial class Mind
{
    private static readonly string[] PLACE_KINDS = { "residence", "workplace", "shop", "commons" };
    public const string OUTSIDE = "outside";

    private static int Cmp(string a, string b) => string.CompareOrdinal(a, b);

    public static double Distance(CityPoint l, CityPoint r) => JsMath.Hypot(l.X - r.X, l.Z - r.Z);

    public static bool IsInsidePlace(CityPlace place, CityPoint point)
    {
        var dx = point.X - place.X;
        var dz = point.Z - place.Z;
        return dx * dx + dz * dz <= place.Radius * place.Radius;
    }

    public static CityPoint BoundaryPoint(CityPoint from, CityPlace place)
    {
        var dx = place.X - from.X;
        var dz = place.Z - from.Z;
        var dist = JsMath.Hypot(dx, dz);
        if (dist <= place.Radius || dist == 0) return from;
        var inset = Math.Min(1e-6, place.Radius * 0.01);
        var travel = (dist - place.Radius + inset) / dist;
        return new CityPoint(from.X + dx * travel, from.Z + dz * travel);
    }

    public static CompiledCity CompileCity(CityMap map)
    {
        if (map.Places.Count == 0) throw new MindInputError("a city needs at least one place");
        var places = new OrderedMap<CityPlace>();
        foreach (var place in map.Places)
        {
            if (string.IsNullOrEmpty(place.Id)) throw new MindInputError("place id must be a non-empty id");
            if (!PLACE_KINDS.Contains(place.Kind)) throw new MindInputError($"place \"{place.Id}\" has unknown kind \"{place.Kind}\"");
            if (!double.IsFinite(place.Radius) || place.Radius <= 0) throw new MindInputError($"place \"{place.Id}\" radius must be greater than 0");
            if (places.ContainsKey(place.Id)) throw new MindInputError($"duplicate place \"{place.Id}\"");
            places[place.Id] = new CityPlace { Id = place.Id, Name = place.Name, Kind = place.Kind, X = place.X, Z = place.Z, Radius = place.Radius, GateNodeId = place.GateNodeId };
        }
        var nodes = new OrderedMap<WalkNode>();
        foreach (var node in map.Walk)
        {
            if (nodes.ContainsKey(node.Id) || places.ContainsKey(node.Id)) throw new MindInputError($"duplicate walk node \"{node.Id}\"");
            nodes[node.Id] = new WalkNode { Id = node.Id, X = node.X, Z = node.Z };
        }
        foreach (var (_, place) in places)
            if (place.GateNodeId != null && !nodes.ContainsKey(place.GateNodeId))
                throw new MindInputError($"place \"{place.Id}\" opens onto unknown street node \"{place.GateNodeId}\"");
        var output = new OrderedMap<List<Edge>>();
        foreach (var (id, _) in nodes) output[id] = new List<Edge>();
        foreach (var link in map.Links)
        {
            if (!nodes.TryGetValue(link.From, out var from) || !nodes.TryGetValue(link.To, out var to))
                throw new MindInputError($"walk link \"{link.From}\" -> \"{link.To}\" is missing a node");
            if (link.From == link.To) throw new MindInputError($"walk link \"{link.From}\" cannot loop");
            var meters = link.Meters ?? Distance(from.P, to.P);
            if (!double.IsFinite(meters) || meters <= 0) throw new MindInputError($"walk link \"{link.From}\" -> \"{link.To}\" must be longer than 0 meters");
            var edges = output[from.Id];
            var prior = edges.FirstOrDefault((edge) => edge.To == to.Id);
            if (prior == null) edges.Add(new Edge { To = to.Id, Meters = meters });
            else if (meters < prior.Meters) prior.Meters = meters;
        }
        foreach (var (_, edges) in output) JsMath.StableSort(edges, (l, r) => Cmp(l.To, r.To));
        var interior = CompileInterior(map, places, nodes, output);
        return new CompiledCity { Places = places, Nodes = nodes, Out = output, Interior = interior };
    }

    /// <summary>Smallest containing place, then the lexicographically smaller id.</summary>
    public static CityPlace? PlaceContaining(CompiledCity city, CityPoint point)
    {
        CityPlace? best = null;
        foreach (var (_, place) in city.Places)
        {
            if (!IsInsidePlace(place, point)) continue;
            if (best == null || place.Radius < best.Radius || (place.Radius == best.Radius && Cmp(place.Id, best.Id) < 0)) best = place;
        }
        return best;
    }

    // ---- rooms.ts
    public static string DoorNodeId(string id) => $"door:{id}";
    public static string SpotNodeId(string id) => $"spot:{id}";

    public static bool RoomContains(FloorRoom room, double x, double z) =>
        x >= room.MinX - 1e-9 && x <= room.MaxX + 1e-9 && z >= room.MinZ - 1e-9 && z <= room.MaxZ + 1e-9;

    private static bool OnBoundary(FloorRoom room, double x, double z)
    {
        if (!RoomContains(room, x, z)) return false;
        var onX = Math.Abs(x - room.MinX) <= 1e-6 || Math.Abs(x - room.MaxX) <= 1e-6;
        var onZ = Math.Abs(z - room.MinZ) <= 1e-6 || Math.Abs(z - room.MaxZ) <= 1e-6;
        return onX || onZ;
    }

    private static bool StrictlyInside(FloorRoom room, double x, double z) =>
        x > room.MinX + 1e-6 && x < room.MaxX - 1e-6 && z > room.MinZ + 1e-6 && z < room.MaxZ - 1e-6;

    public static List<string> RoomsAt(CompiledCity city, CityPoint point)
    {
        var ids = new List<string>();
        if (city.Interior == null) return ids;
        foreach (var (_, room) in city.Interior.Rooms) if (RoomContains(room, point.X, point.Z)) ids.Add(room.Id);
        JsMath.StableSort(ids, (l, r) => Cmp(l, r));
        return ids;
    }

    private static void AddLink(OrderedMap<List<Edge>> output, string from, string to, double meters)
    {
        if (!(meters > 0) || from == to) return;
        if (!output.TryGetValue(from, out var list)) list = new List<Edge>();
        var prior = list.FirstOrDefault((edge) => edge.To == to);
        if (prior == null) list.Add(new Edge { To = to, Meters = meters });
        else if (meters < prior.Meters) prior.Meters = meters;
        output[from] = list;
    }

    private static WalkNode? Nearest(IEnumerable<WalkNode> nodes, CityPoint point)
    {
        WalkNode? best = null;
        var bestDist = double.PositiveInfinity;
        foreach (var node in nodes)
        {
            var dist = Distance(node.P, point);
            if (dist < bestDist || (dist == bestDist && (best == null || Cmp(node.Id, best.Id) < 0)))
            {
                best = node;
                bestDist = dist;
            }
        }
        return best;
    }

    private static List<string> NodeRooms(CompiledRooms interior, string nodeId)
    {
        if (nodeId.StartsWith("spot:", StringComparison.Ordinal))
        {
            return interior.Spots.TryGetValue(nodeId["spot:".Length..], out var spot) ? new List<string> { spot.RoomId } : new List<string>();
        }
        if (nodeId.StartsWith("door:", StringComparison.Ordinal))
        {
            if (!interior.Doors.TryGetValue(nodeId["door:".Length..], out var door)) return new List<string>();
            return new[] { door.A, door.B }.Where((side) => side != OUTSIDE).ToList();
        }
        return new List<string>();
    }

    public static bool SharesRoom(CompiledRooms interior, string nodeId, IReadOnlyList<string> roomIds) =>
        NodeRooms(interior, nodeId).Any((roomId) => roomIds.Contains(roomId));

    public static CompiledRooms? CompileInterior(CityMap map, OrderedMap<CityPlace> places, OrderedMap<WalkNode> streetNodes, OrderedMap<List<Edge>> streetOut)
    {
        if (map.Interiors == null) return null;
        var (roomList, doorList, spotList) = map.Interiors.Value;
        if (roomList.Count == 0) throw new MindInputError("interiors need at least one room");
        var seen = new HashSet<string>();
        var rooms = new OrderedMap<FloorRoom>();
        foreach (var room in roomList)
        {
            if (room.Id == OUTSIDE) throw new MindInputError("room id \"outside\" is reserved for the street");
            if (!places.ContainsKey(room.PlaceId)) throw new MindInputError($"room \"{room.Id}\" is in an unknown place");
            if (room.MinX >= room.MaxX || room.MinZ >= room.MaxZ) throw new MindInputError($"room \"{room.Id}\" has an empty floor");
            if (!seen.Add(room.Id)) throw new MindInputError($"duplicate room \"{room.Id}\"");
            rooms[room.Id] = room;
        }
        var doors = new OrderedMap<Doorway>();
        foreach (var door in doorList)
        {
            if (seen.Contains(door.Id) || rooms.ContainsKey(door.Id)) throw new MindInputError($"duplicate door \"{door.Id}\"");
            if (door.A == door.B) throw new MindInputError($"door \"{door.Id}\" opens onto the same side twice");
            foreach (var side in new[] { door.A, door.B })
            {
                if (side == OUTSIDE) continue;
                if (!rooms.TryGetValue(side, out var room)) throw new MindInputError($"door \"{door.Id}\" opens onto unknown room \"{side}\"");
                if (!OnBoundary(room, door.X, door.Z)) throw new MindInputError($"door \"{door.Id}\" is not on the boundary of room \"{side}\"");
            }
            seen.Add(door.Id);
            doors[door.Id] = door;
        }
        var spots = new OrderedMap<RoomSpot>();
        foreach (var spot in spotList)
        {
            if (seen.Contains(spot.Id) || rooms.ContainsKey(spot.Id)) throw new MindInputError($"duplicate spot \"{spot.Id}\"");
            if (!rooms.TryGetValue(spot.RoomId, out var room)) throw new MindInputError($"spot \"{spot.Id}\" is in an unknown room");
            if (spot.PlaceId != room.PlaceId) throw new MindInputError($"spot \"{spot.Id}\" place does not match its room");
            if (!StrictlyInside(room, spot.X, spot.Z)) throw new MindInputError($"spot \"{spot.Id}\" is not inside room \"{room.Id}\"");
            seen.Add(spot.Id);
            spots[spot.Id] = spot;
        }

        var nodes = new OrderedMap<WalkNode>();
        var output = new OrderedMap<List<Edge>>();
        foreach (var (id, node) in streetNodes)
        {
            nodes[id] = new WalkNode { Id = node.Id, X = node.X, Z = node.Z };
            output[id] = (streetOut.TryGetValue(id, out var e) ? e : new List<Edge>()).Select((edge) => new Edge { To = edge.To, Meters = edge.Meters }).ToList();
        }
        foreach (var (_, door) in doors)
        {
            nodes[DoorNodeId(door.Id)] = new WalkNode { Id = DoorNodeId(door.Id), X = door.X, Z = door.Z };
            output[DoorNodeId(door.Id)] = new List<Edge>();
        }
        foreach (var (_, spot) in spots)
        {
            nodes[SpotNodeId(spot.Id)] = new WalkNode { Id = SpotNodeId(spot.Id), X = spot.X, Z = spot.Z };
            output[SpotNodeId(spot.Id)] = new List<Edge>();
        }
        var byRoom = new OrderedMap<List<string>>();
        foreach (var (_, room) in rooms) byRoom[room.Id] = new List<string>();
        foreach (var (_, spot) in spots) if (byRoom.TryGetValue(spot.RoomId, out var l)) l.Add(SpotNodeId(spot.Id));
        foreach (var (_, door) in doors)
            foreach (var side in new[] { door.A, door.B })
            {
                if (side == OUTSIDE) continue;
                if (byRoom.TryGetValue(side, out var l)) l.Add(DoorNodeId(door.Id));
            }
        foreach (var (_, room) in rooms)
        {
            var members = byRoom.TryGetValue(room.Id, out var m) ? m : new List<string>();
            JsMath.StableSort(members, (l, r) => Cmp(l, r));
            var center = new CityPoint((room.MinX + room.MaxX) / 2, (room.MinZ + room.MaxZ) / 2);
            var hub = members.FirstOrDefault((id) => nodes.TryGetValue(id, out var node) && Distance(node.P, center) <= 1e-4);
            if (hub == null)
            {
                hub = $"room:{room.Id}";
                nodes[hub] = new WalkNode { Id = hub, X = center.X, Z = center.Z };
                output[hub] = new List<Edge>();
            }
            foreach (var member in members)
            {
                if (member == hub) continue;
                if (!nodes.TryGetValue(member, out var node) || !nodes.TryGetValue(hub, out var hubNode)) continue;
                var meters = Distance(node.P, hubNode.P);
                AddLink(output, member, hub, meters);
                AddLink(output, hub, member, meters);
            }
        }
        var outsideDoors = new List<WalkNode>();
        var streetList = streetNodes.Values.ToList();
        foreach (var (_, door) in doors)
        {
            if (door.A != OUTSIDE && door.B != OUTSIDE) continue;
            if (!nodes.TryGetValue(DoorNodeId(door.Id), out var doorNode)) continue;
            outsideDoors.Add(doorNode);
            var street = Nearest(streetList, new CityPoint(door.X, door.Z));
            if (street == null) continue;
            var meters = Distance(doorNode.P, street.P);
            AddLink(output, doorNode.Id, street.Id, meters);
            AddLink(output, street.Id, doorNode.Id, meters);
        }
        if (streetNodes.Count == 0 && outsideDoors.Count > 1)
        {
            for (var left = 0; left < outsideDoors.Count; left += 1)
                for (var right = left + 1; right < outsideDoors.Count; right += 1)
                {
                    var a = outsideDoors[left];
                    var b = outsideDoors[right];
                    var meters = Distance(a.P, b.P);
                    AddLink(output, a.Id, b.Id, meters);
                    AddLink(output, b.Id, a.Id, meters);
                }
        }
        foreach (var (_, edges) in output) JsMath.StableSort(edges, (l, r) => Cmp(l.To, r.To));
        return new CompiledRooms { Rooms = rooms, Doors = doors, Spots = spots, Nodes = nodes, Out = output };
    }

    // ---- pathing.ts
    private sealed class PathPick
    {
        public double Meters;
        public int Hops;
        public string Key = "";
        public List<string> Ids = new();
        public List<double> LinkMeters = new();
    }

    private static bool BetterPath(PathPick next, PathPick prev)
    {
        if (next.Meters != prev.Meters) return next.Meters < prev.Meters;
        if (next.Hops != prev.Hops) return next.Hops < prev.Hops;
        return Cmp(next.Key, prev.Key) < 0;
    }

    private static WalkNode? NearestNode(CompiledCity city, CityPoint point) => Nearest(city.Nodes.Values, point);

    private static WalkNode? EntryNode(CompiledCity city, CityPoint from)
    {
        var here = PlaceContaining(city, from);
        if (!string.IsNullOrEmpty(here?.GateNodeId)) return city.Nodes.Get(here.GateNodeId);
        return NearestNode(city, from);
    }

    private static PathPick? SearchGraph(Func<string, bool> hasNode, Func<string, IReadOnlyList<Edge>> edgesFrom, string startId, string goalId)
    {
        if (!hasNode(startId) || !hasNode(goalId)) return null;
        if (startId == goalId) return new PathPick { Meters = 0, Hops = 1, Key = startId, Ids = new() { startId } };
        var best = new Dictionary<string, PathPick>();
        var start = new PathPick { Meters = 0, Hops = 1, Key = startId, Ids = new() { startId } };
        best[startId] = start;
        var queue = new List<PathPick> { start };
        while (queue.Count > 0)
        {
            var pickIndex = 0;
            for (var index = 1; index < queue.Count; index += 1)
                if (BetterPath(queue[index], queue[pickIndex])) pickIndex = index;
            var current = queue[pickIndex];
            queue.RemoveAt(pickIndex);
            var nodeId = current.Ids[^1];
            if (!best.TryGetValue(nodeId, out var recorded) || recorded.Key != current.Key || recorded.Meters != current.Meters) continue;
            if (nodeId == goalId) return current;
            foreach (var edge in edgesFrom(nodeId))
            {
                var nextIds = current.Ids.Append(edge.To).ToList();
                var next = new PathPick
                {
                    Meters = current.Meters + edge.Meters,
                    Hops = nextIds.Count,
                    Key = string.Join("\0", nextIds),
                    Ids = nextIds,
                    LinkMeters = current.LinkMeters.Append(edge.Meters).ToList(),
                };
                if (best.TryGetValue(edge.To, out var previous) && !BetterPath(next, previous)) continue;
                best[edge.To] = next;
                queue.Add(next);
            }
        }
        return null;
    }

    private static void PushSegment(List<RouteSegment> segments, CityPoint from, CityPoint to, double meters)
    {
        if (meters <= 1e-9) return;
        segments.Add(new RouteSegment { From = from, To = to, Meters = meters });
    }

    public static Route FinishRoute(string? destinationId, List<RouteSegment> segments, CityPoint fallback, string? spotId = null)
    {
        var points = new List<CityPoint>();
        if (segments.Count == 0) points.Add(fallback);
        else
        {
            points.Add(segments[0].From);
            foreach (var segment in segments) points.Add(segment.To);
        }
        double meters = 0;
        foreach (var segment in segments) meters += segment.Meters;
        return new Route { DestinationId = destinationId, SpotId = spotId, Segments = segments, Meters = meters, Points = points };
    }

    private static readonly IReadOnlyList<Edge> NoEdges = Array.Empty<Edge>();

    public static Route? FindRoute(CompiledCity city, CityPoint from, string destinationId)
    {
        if (!city.Places.TryGetValue(destinationId, out var dest)) throw new MindInputError($"unknown place \"{destinationId}\"");
        if (IsInsidePlace(dest, from)) return FinishRoute(destinationId, new(), from);
        if (city.Nodes.Count == 0)
        {
            var stop = BoundaryPoint(from, dest);
            var segs = new List<RouteSegment>();
            PushSegment(segs, from, stop, Distance(from, stop));
            return FinishRoute(destinationId, segs, from);
        }
        var entry = EntryNode(city, from);
        var exit = dest.GateNodeId != null ? city.Nodes.Get(dest.GateNodeId) : NearestNode(city, new CityPoint(dest.X, dest.Z));
        if (entry == null || exit == null) return null;
        var path = SearchGraph((id) => city.Nodes.ContainsKey(id), (id) => city.Out.TryGetValue(id, out var e) ? e : NoEdges, entry.Id, exit.Id);
        if (path == null) return null;
        var segments = new List<RouteSegment>();
        PushSegment(segments, from, entry.P, Distance(from, entry.P));
        for (var index = 0; index < path.LinkMeters.Count; index += 1)
        {
            var left = city.Nodes[path.Ids[index]];
            var right = city.Nodes[path.Ids[index + 1]];
            PushSegment(segments, left.P, right.P, path.LinkMeters[index]);
        }
        if (!IsInsidePlace(dest, exit.P))
        {
            var stop = BoundaryPoint(exit.P, dest);
            PushSegment(segments, exit.P, stop, Distance(exit.P, stop));
        }
        return FinishRoute(destinationId, segments, from);
    }

    private const string HERE = "__here__";

    private static WalkNode? Coincident(IEnumerable<WalkNode> nodes, CityPoint point)
    {
        WalkNode? best = null;
        foreach (var node in nodes)
        {
            if (Distance(node.P, point) > 1e-6) continue;
            if (best == null || Cmp(node.Id, best.Id) < 0) best = node;
        }
        return best;
    }

    public static Route? FindRoomRoute(CompiledCity city, CityPoint from, string spotId)
    {
        var interior = city.Interior;
        if (interior == null) return null;
        if (!interior.Spots.TryGetValue(spotId, out var spot)) return null;
        var goalId = SpotNodeId(spotId);
        if (Distance(from, new CityPoint(spot.X, spot.Z)) <= 1e-6) return FinishRoute(spot.PlaceId, new(), from, spotId);
        var standing = Coincident(interior.Nodes.Values, from);
        var startId = standing?.Id ?? HERE;
        if (startId == goalId) return FinishRoute(spot.PlaceId, new(), from, spotId);

        var nodes = new Dictionary<string, WalkNode>();
        foreach (var (id, node) in interior.Nodes) nodes[id] = node;
        var output = new Dictionary<string, List<Edge>>();
        foreach (var (id, edges) in interior.Out) output[id] = edges;

        if (startId == HERE)
        {
            nodes[HERE] = new WalkNode { Id = HERE, X = from.X, Z = from.Z };
            var hereEdges = new List<Edge>();
            var inside = RoomsAt(city, from);
            if (inside.Count > 0)
            {
                foreach (var (_, node) in interior.Nodes)
                {
                    if (!SharesRoom(interior, node.Id, inside)) continue;
                    hereEdges.Add(new Edge { To = node.Id, Meters = Distance(from, node.P) });
                }
            }
            else if (city.Nodes.Count > 0)
            {
                var street = NearestNode(city, from);
                if (street != null) hereEdges.Add(new Edge { To = street.Id, Meters = Distance(from, street.P) });
            }
            else
            {
                foreach (var (_, door) in interior.Doors)
                {
                    if (door.A != OUTSIDE && door.B != OUTSIDE) continue;
                    if (!interior.Nodes.TryGetValue(DoorNodeId(door.Id), out var node)) continue;
                    hereEdges.Add(new Edge { To = node.Id, Meters = Distance(from, node.P) });
                }
                JsMath.StableSort(hereEdges, (l, r) =>
                {
                    var d = l.Meters - r.Meters;
                    return d != 0 ? d : (Cmp(l.To, r.To) < 0 ? -1 : 1);
                });
                var closest = hereEdges.Count > 0 ? hereEdges[0] : null;
                hereEdges.Clear();
                if (closest != null && closest.Meters > 0) hereEdges.Add(closest);
            }
            JsMath.StableSort(hereEdges, (l, r) => Cmp(l.To, r.To));
            output[HERE] = hereEdges.Where((edge) => edge.Meters > 0).ToList();
        }
        var path = SearchGraph((id) => nodes.ContainsKey(id), (id) => output.TryGetValue(id, out var e) ? e : NoEdges, startId, goalId);
        if (path == null) return null;
        var segments = new List<RouteSegment>();
        for (var index = 0; index < path.LinkMeters.Count; index += 1)
        {
            var fromId = path.Ids[index];
            var left = fromId == HERE ? from : nodes[fromId].P;
            var right = nodes[path.Ids[index + 1]].P;
            PushSegment(segments, left, right, path.LinkMeters[index]);
        }
        return FinishRoute(spot.PlaceId, segments, from, spotId);
    }
}
