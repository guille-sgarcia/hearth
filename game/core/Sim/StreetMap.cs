using System;
using System.Collections.Generic;
using Hearth.Core.CharacterMind;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>street-map.ts: the street graph and rooms of Cinder Lane, for character-mind routing.</summary>
public static class StreetMap
{
    /// <summary>Carriageway the street graph follows. A ride stays on this line.</summary>
    public const double LANE_Z = -4.2;

    static CompiledCity? compiled;
    static readonly object gate = new();

    public static CompiledCity LaneCity()
    {
        if (compiled != null) return compiled;
        lock (gate) compiled ??= Mind.CompileCity(LaneMap());
        return compiled;
    }

    /// <summary>Waypoints from character-mind. Null: the streets do not connect, use the grid.</summary>
    public static List<Spot>? RouteTo(Spot from, Spot to, string? spotId)
    {
        if (spotId == null && JsMath.Hypot(to.X - from.X, to.Z - from.Z) <= 6) return null;
        // Keep the old graph unchanged for every existing destination.
        if (to.X > 68 && to.X < 84 && to.Z < -13 && to.Z > -25)
            return new() { new(from.X, LANE_Z), new(76, LANE_Z), Station.Approach, new(76, -13), new(77.8, -14.2), new(77.8, -16.5), to };
        var city = LaneCity();
        var room = !string.IsNullOrEmpty(spotId) ? Mind.FindRoomRoute(city, new CityPoint(from.X, from.Z), spotId) : null;
        var route = room ?? RouteOnLane(city, from, to);
        if (route == null) return null;
        var points = new List<Spot>(route.Points.Count + 1);
        foreach (var point in route.Points) points.Add(new Spot(point.X, point.Z));
        var endsOnSpot = room != null && room.SpotId == spotId;
        if (!endsOnSpot && (points.Count == 0 || JsMath.Hypot(points[^1].X - to.X, points[^1].Z - to.Z) > 0.2))
        {
            points.Add(new Spot(to.X, to.Z));
        }
        var drop = 0;
        while (drop < points.Count)
        {
            var first = points[drop];
            if (JsMath.Hypot(first.X - from.X, first.Z - from.Z) >= 0.2) break;
            drop += 1;
        }
        if (drop > 0) points.RemoveRange(0, drop);
        return points.Count > 0 ? points : null;
    }

    static Route? RouteOnLane(CompiledCity city, Spot from, Spot to)
    {
        var place = Mind.PlaceContaining(city, new CityPoint(to.X, to.Z)) ?? NearestPlace(city, to);
        if (place == null) return null;
        return Mind.FindRoute(city, new CityPoint(from.X, from.Z), place.Id);
    }

    static CityPlace? NearestPlace(CompiledCity city, Spot point)
    {
        CityPlace? best = null;
        var bestDist = double.PositiveInfinity;
        foreach (var place in city.Places.Values)
        {
            var dist = JsMath.Hypot(place.X - point.X, place.Z - point.Z);
            if (dist < bestDist)
            {
                best = place;
                bestDist = dist;
            }
        }
        return best;
    }

    static PropTemplate? Prop(string id)
    {
        foreach (var prop in Layout.PROP_TEMPLATES) if (prop.Id == id) return prop;
        return null;
    }

    static CityMap LaneMap()
    {
        var places = new List<CityPlace>();
        var walk = new List<WalkNode>();
        var links = new List<WalkLink>();
        var rooms = new List<FloorRoom>();
        var doors = new List<Doorway>();
        var spots = new List<RoomSpot>();

        double[] spineX = { -40, -29, -12.5, 10, 20, 26, 36 };
        foreach (var x in spineX) walk.Add(new WalkNode { Id = SpineId(x), X = x, Z = LANE_Z });
        for (var index = 0; index < spineX.Length - 1; index += 1)
        {
            var left = spineX[index];
            var right = spineX[index + 1];
            links.Add(new WalkLink { From = SpineId(left), To = SpineId(right) });
            links.Add(new WalkLink { From = SpineId(right), To = SpineId(left) });
        }
        foreach (var x in spineX)
        {
            var side = $"side-{JsNumber.Format(x)}";
            walk.Add(new WalkNode { Id = side, X = x, Z = 1.6 });
            links.Add(new WalkLink { From = side, To = SpineId(x) });
            links.Add(new WalkLink { From = SpineId(x), To = side });
        }

        foreach (var structure in Layout.STRUCTURES)
        {
            if (structure.Kind != "house" || structure.DoorX == null) continue;
            var doorX = structure.DoorX.Value;
            var southSide = structure.MinZ > 0;
            var curbZ = southSide ? structure.MinZ - 1.4 : structure.MaxZ + 1.4;
            var curbId = $"{structure.Id}-curb";
            walk.Add(new WalkNode { Id = curbId, X = doorX, Z = curbZ });
            var spine = NearestSpine(spineX, doorX);
            links.Add(new WalkLink { From = curbId, To = SpineId(spine) });
            links.Add(new WalkLink { From = SpineId(spine), To = curbId });

            var centerX = (structure.MinX + structure.MaxX) / 2;
            var centerZ = (structure.MinZ + structure.MaxZ) / 2;
            places.Add(new CityPlace { Id = structure.Id, Name = structure.Name, Kind = "residence", X = centerX, Z = centerZ, Radius = 6.4, GateNodeId = curbId });

            if (structure.Id == "ash-house") AddAshRooms(rooms, doors, spots);
            else if (structure.Id == "birch-house") AddBirchRooms(rooms, doors, spots);
            else AddShell(structure.Id, structure, southSide, rooms, doors, spots);
        }

        places.Add(new CityPlace { Id = "cinder-green", Name = "Cinder Green", Kind = "commons", X = 25.5, Z = 10.5, Radius = 6, GateNodeId = "green-curb" });
        walk.Add(new WalkNode { Id = "green-curb", X = 25.6, Z = 4.6 });
        links.Add(new WalkLink { From = "green-curb", To = SpineId(26) });
        links.Add(new WalkLink { From = SpineId(26), To = "green-curb" });
        rooms.Add(new FloorRoom { Id = "green-floor", PlaceId = "cinder-green", Name = "Cafe", MinX = 21, MinZ = 6.4, MaxX = 30, MaxZ = 14.4 });
        doors.Add(new Doorway { Id = "green-door", X = 25.6, Z = 6.4, A = "outside", B = "green-floor" });
        var counter = Prop("green-counter");
        if (counter != null)
        {
            spots.Add(new RoomSpot { Id = counter.Id, PlaceId = "cinder-green", RoomId = "green-floor", Name = counter.Label, X = counter.UseX, Z = counter.UseZ });
        }

        return new CityMap { Places = places, Walk = walk, Links = links, Interiors = (rooms, doors, spots) };
    }

    static string SpineId(double x) => $"lane-{JsNumber.Format(x)}";

    static double NearestSpine(double[] xs, double x)
    {
        var best = xs.Length > 0 ? xs[0] : 0;
        var bestDist = double.PositiveInfinity;
        foreach (var candidate in xs)
        {
            var dist = Math.Abs(candidate - x);
            if (dist < bestDist)
            {
                best = candidate;
                bestDist = dist;
            }
        }
        return best;
    }

    static void AddSpot(List<RoomSpot> spots, string id, string placeId, string roomId)
    {
        var prop = Prop(id);
        if (prop == null) return;
        spots.Add(new RoomSpot { Id = id, PlaceId = placeId, RoomId = roomId, Name = prop.Label, X = prop.UseX, Z = prop.UseZ });
    }

    static FloorRoom Room(string id, string placeId, string name, double minX, double minZ, double maxX, double maxZ) =>
        new() { Id = id, PlaceId = placeId, Name = name, MinX = minX, MinZ = minZ, MaxX = maxX, MaxZ = maxZ };

    static Doorway Door(string id, double x, double z, string a, string b) => new() { Id = id, X = x, Z = z, A = a, B = b };

    static void AddAshRooms(List<FloorRoom> rooms, List<Doorway> doors, List<RoomSpot> spots)
    {
        rooms.Add(Room("ash-east", "ash-house", "Ash east", 9.05, 3.25, 15.7, 8.15));
        rooms.Add(Room("ash-west", "ash-house", "Ash west", 4.4, 3.25, 9.05, 8.15));
        rooms.Add(Room("ash-north", "ash-house", "Ash north", 4.4, 8.15, 15.7, 12.65));
        doors.Add(Door("ash-front", 10, 3.25, "outside", "ash-east"));
        doors.Add(Door("ash-mid", 9.05, 5.8, "ash-east", "ash-west"));
        doors.Add(Door("ash-hall", 10, 8.15, "ash-east", "ash-north"));
        AddSpot(spots, "ash-fridge", "ash-house", "ash-west");
        AddSpot(spots, "ash-washer", "ash-house", "ash-west");
        AddSpot(spots, "ash-dryer", "ash-house", "ash-west");
        AddSpot(spots, "ash-bookcase", "ash-house", "ash-north");
        AddSpot(spots, "ash-bed", "ash-house", "ash-east");
        AddSpot(spots, "ash-desk", "ash-house", "ash-east");
        AddSpot(spots, "ash-desk-chair", "ash-house", "ash-east");
        AddSpot(spots, "ash-sofa", "ash-house", "ash-north");
        AddSpot(spots, "ash-toilet", "ash-house", "ash-north");
        AddSpot(spots, "ash-sink", "ash-house", "ash-north");
        AddSpot(spots, "ash-shower", "ash-house", "ash-north");
        AddSpot(spots, "ash-tub", "ash-house", "ash-north");
        AddSpot(spots, "ash-television", "ash-house", "ash-north");
        AddSpot(spots, "ash-phone", "ash-house", "ash-north");
        AddSpot(spots, "ash-seat", "ash-house", "ash-north");
    }

    static void AddBirchRooms(List<FloorRoom> rooms, List<Doorway> doors, List<RoomSpot> spots)
    {
        rooms.Add(Room("birch-south", "birch-house", "Birch south", -17.6, 3.25, -7.4, 8));
        rooms.Add(Room("birch-north", "birch-house", "Birch north", -17.6, 8, -7.4, 11.6));
        doors.Add(Door("birch-front", -12.5, 3.25, "outside", "birch-south"));
        doors.Add(Door("birch-hall", -12.5, 8, "birch-south", "birch-north"));
        AddSpot(spots, "birch-cupboard", "birch-house", "birch-south");
        AddSpot(spots, "birch-bed", "birch-house", "birch-north");
    }

    static void AddShell(string placeId, Structure structure, bool southSide, List<FloorRoom> rooms, List<Doorway> doors, List<RoomSpot> spots)
    {
        var roomId = $"{placeId}-floor";
        var minX = structure.MinX + 0.45;
        var maxX = structure.MaxX - 0.45;
        var minZ = structure.MinZ + 0.45;
        var maxZ = structure.MaxZ - 0.45;
        rooms.Add(Room(roomId, placeId, placeId, minX, minZ, maxX, maxZ));
        if (structure.DoorX != null)
        {
            doors.Add(Door($"{placeId}-door", structure.DoorX.Value, southSide ? minZ : maxZ, "outside", roomId));
        }
        foreach (var prop in Layout.PROP_TEMPLATES)
        {
            if (prop.ChunkId != placeId || (prop.Story ?? 0) != 0) continue;
            if (prop.UseX <= minX || prop.UseX >= maxX || prop.UseZ <= minZ || prop.UseZ >= maxZ) continue;
            spots.Add(new RoomSpot { Id = prop.Id, PlaceId = placeId, RoomId = roomId, Name = prop.Label, X = prop.UseX, Z = prop.UseZ });
        }
    }
}
