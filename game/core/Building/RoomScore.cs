using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

/// <summary>
/// Something in a room that counts toward how it feels, in the model's own (local) metres: a placed piece,
/// or a piece the house came with. <c>Fixture</c> is the sim's name for what it is (bed, lounge, lamp...);
/// <c>Area</c> is the floor it takes (0 for a rug or a picture, which take none).
/// </summary>
public readonly record struct RoomThing(Vec2 At, double Story, string Fixture, double Decor, double Light, double Area)
{
    /// <summary>How much better than plain it is: 1 good, 2 fine (<c>HomePurse.Grade</c>).</summary>
    public int Grade { get; init; }
}

/// <summary>A window, in local metres: its middle, how wide, and the story it is on.</summary>
public readonly record struct RoomWindow(Vec2 At, double Story, double Width);

/// <summary>One reason a room feels as it does: "Bright +2", "Cramped −2".</summary>
public sealed record RoomFactor(string Id, string Label, double Value);

/// <summary>How a room feels to the people in it: a score from −5 to +5, the factors that made it, and a name for it.</summary>
public sealed record RoomScore
{
    public string RoomId { get; init; } = "";
    public double Story { get; init; }
    /// <summary>bedroom, kitchen, living room, bathroom, study, dining room, room, or hall (empty: no feeling).</summary>
    public string Kind { get; init; } = "room";
    public List<Vec2> Polygon { get; init; } = new();
    public Vec2 Centre { get; init; }
    public double Area { get; init; }
    public double Score { get; init; }
    /// <summary>The one word for it ("Cosy", "Bright", "Cramped", "Dark"), or "" when it is plain.</summary>
    public string Mood { get; init; } = "";
    public List<RoomFactor> Factors { get; init; } = new();

    /// <summary>"Cosy living room", or the bare kind for a plain room.</summary>
    public string Title => Mood.Length > 0 ? $"{Mood} {Kind}" : char.ToUpperInvariant(Kind[0]) + Kind[1..];

    /// <summary>Strong enough to be felt (a moodlet): ±2 or more, in a room with something in it.</summary>
    public bool Felt => Kind != "hall" && Math.Abs(Score) >= 2;
}

/// <summary>
/// Rooms that matter to the people in them. Each closed room of a house is scored from its contents and
/// its shape: light (windows and lamps for its floor area), size (too small for what it is for, or
/// crowded with pieces), decor (plants, art, rugs, good finishes), and a view out. Pure and
/// deterministic: the same house and things give the same scores, so the sim can cache them per edit.
/// </summary>
public static class RoomScores
{
    /// <summary>Fixtures that say what a room is for, and how strongly.</summary>
    static readonly (string Kind, string[] Fixtures, double Weight)[] KINDS =
    {
        ("bedroom", new[] { "bed" }, 3),
        ("kitchen", new[] { "larder", "counter", "cupboard", "grill" }, 1),
        ("living room", new[] { "lounge", "television", "stereo", "radio" }, 1),
        ("bathroom", new[] { "toilet", "tub", "shower" }, 0.6),
        ("study", new[] { "desk" }, 1.5),
        ("dining room", new[] { "table" }, 1),
    };

    /// <summary>Floor area below which a room of this kind feels cramped.</summary>
    static double TightBelow(string kind) => kind switch
    {
        "bedroom" => 7,
        "kitchen" => 6,
        "living room" => 10,
        "bathroom" => 3,
        "study" => 5,
        "dining room" => 7,
        _ => 4,
    };

    static double Round1(double v) => JsMath.Round(v * 10) / 10;

    /// <summary>Score every closed room on every story of the model.</summary>
    public static List<RoomScore> Score(HouseholdModel model, IReadOnlyList<RoomThing> things, IReadOnlyList<RoomWindow> windows)
    {
        var scores = new List<RoomScore>();
        for (var story = 0; story <= (int)Stories.MAX_STORY; story++)
        {
            var rooms = Rooms.DeriveRooms(model, story);
            foreach (var room in rooms) scores.Add(ScoreRoom(room, story, things, windows));
        }
        return scores;
    }

    /// <summary>The windows a model has, plus <paramref name="extra"/> (a house's own windows the model does not hold).</summary>
    public static List<RoomWindow> WindowsOf(HouseholdModel model)
    {
        var list = new List<RoomWindow>();
        var walls = model.Walls.ToDictionary((wall) => wall.Id);
        foreach (var opening in model.Openings)
        {
            if (opening.Kind != "window" || !walls.TryGetValue(opening.WallId, out var wall)) continue;
            if (Geom.PointAlong(wall.A, wall.B, opening.Along + opening.Width / 2) is not { } mid) continue;
            list.Add(new RoomWindow(mid, Stories.StoryOf(wall.Story), opening.Width));
        }
        return list;
    }

    /// <summary>The things a model's own pieces are, by their shelf entries.</summary>
    /// <param name="bakedDecor">The decor of a piece the house came with that is on no shelf (a television, a bookcase), by fixture.</param>
    public static List<RoomThing> ThingsOf(HouseholdModel model, Func<FurniturePiece, string?> fixtureOf, Func<string, double>? bakedDecor = null)
    {
        var list = new List<RoomThing>();
        foreach (var piece in model.Furniture)
        {
            var entry = Catalog.EntryOf(piece);
            var mount = entry?.Mount;
            var area = mount != null ? 0 : piece.Footprint.Width * piece.Footprint.Depth;
            var fixture = fixtureOf(piece) ?? "";
            var light = entry?.Light ?? (fixture == "lamp" ? 1 : 0);
            list.Add(new RoomThing(piece.Position, Stories.StoryOf(piece.Story), fixture, Catalog.DecorOf(piece) + (entry == null && piece.Builtin != null ? bakedDecor?.Invoke(fixture) ?? 0 : 0), light, area));
        }
        return list;
    }

    static bool OnEdge(IReadOnlyList<Vec2> polygon, Vec2 point, double within)
    {
        for (var i = 0; i < polygon.Count; i++)
        {
            if (Geom.DistToSegment(polygon[i], polygon[(i + 1) % polygon.Count], point) <= within) return true;
        }
        return false;
    }

    public static RoomScore ScoreRoom(Room room, double story, IReadOnlyList<RoomThing> things, IReadOnlyList<RoomWindow> windows)
    {
        var polygon = room.Polygon;
        var area = Math.Max(0.5, room.Area > 0 ? room.Area : Math.Abs(Geom.PolygonArea(polygon)));
        var inside = things.Where((thing) => thing.Story == story && Geom.PointInPolygon(thing.At, polygon)).ToList();
        var glass = windows.Where((window) => window.Story == story && OnEdge(polygon, window.At, 0.3)).ToList();

        // What it is for: the kind whose fixtures weigh most (ties go to the earlier, more private kind).
        var kind = inside.Count == 0 ? "hall" : "room";
        double best = 0;
        foreach (var (name, fixtures, weight) in KINDS)
        {
            var weighed = inside.Count((thing) => fixtures.Contains(thing.Fixture)) * weight;
            if (weighed > best)
            {
                best = weighed;
                kind = name;
            }
        }

        var factors = new List<RoomFactor>();
        // Light: a metre of window brings in about as much as two lamps; a room wants some for every 10 m².
        var light = glass.Sum((window) => window.Width) * 2 + inside.Sum((thing) => thing.Light);
        var lit = light / Math.Max(1, area / 10);
        if (lit < 0.6) factors.Add(new RoomFactor("dark", "Dark", -2));
        else if (lit < 1.2) factors.Add(new RoomFactor("dim", "Dim", -1));
        else if (lit >= 3) factors.Add(new RoomFactor("bright", "Bright", 2));
        else if (lit >= 2) factors.Add(new RoomFactor("light", "Light", 1));

        // Size: too small for what it is for, crowded with pieces, or roomy.
        var taken = inside.Sum((thing) => thing.Area) / area;
        if (kind != "hall")
        {
            if (area < TightBelow(kind)) factors.Add(new RoomFactor("cramped", "Cramped", -2));
            else if (taken > 0.55) factors.Add(new RoomFactor("crowded", "Crowded", -2));
            else if (taken > 0.4) factors.Add(new RoomFactor("cluttered", "Cluttered", -1));
            else if (area >= TightBelow(kind) * 2.2 && area <= 60 && taken < 0.3) factors.Add(new RoomFactor("roomy", "Roomy", 1));
        }

        // Decor: plants, pictures, rugs, good pieces and finishes, for the room's size (a big room needs more).
        var decor = inside.Sum((thing) => thing.Decor) / Math.Max(1, area / 15);
        if (kind != "hall")
        {
            if (decor >= 7) factors.Add(new RoomFactor("decor", "Lovely things", 3));
            else if (decor >= 4) factors.Add(new RoomFactor("decor", "Well kept", 2));
            else if (decor >= 2) factors.Add(new RoomFactor("decor", "Homely", 1));
            else if (decor < 0.8 && kind != "bathroom") factors.Add(new RoomFactor("bare", "Bare", -1));
        }

        // Better things bought for it, whatever its size: a big plain room can be made a good one without building.
        var grade = inside.Sum((thing) => thing.Grade);
        if (kind != "hall" && grade > 0)
        {
            factors.RemoveAll((factor) => factor.Id == "bare");
            factors.Add(grade >= 4 ? new RoomFactor("fine", "Fine things", 3) : new RoomFactor("fine", "Good things", grade >= 2 ? 2 : 1));
        }

        // A room nobody can see out of.
        if (glass.Count == 0 && kind is not ("hall" or "bathroom")) factors.Add(new RoomFactor("shut", "No window", -1));

        var score = Math.Max(-5, Math.Min(5, factors.Sum((factor) => factor.Value)));
        JsMath.StableSort(factors, (a, b) => Math.Abs(b.Value) - Math.Abs(a.Value));
        return new RoomScore
        {
            RoomId = room.Id,
            Story = story,
            Kind = kind,
            Polygon = polygon.ToList(),
            Centre = Geom.Centroid(polygon),
            Area = Round1(area),
            Score = score,
            Mood = kind == "hall" ? "" : MoodWord(score, factors),
            Factors = factors,
        };
    }

    /// <summary>The word for a room: from its strongest factor on the side the score falls.</summary>
    static string MoodWord(double score, List<RoomFactor> factors)
    {
        if (Math.Abs(score) < 2) return "";
        var lead = factors.Where((factor) => Math.Sign(factor.Value) == Math.Sign(score)).FirstOrDefault();
        if (score > 0)
        {
            return lead?.Id switch
            {
                "bright" or "light" => "Bright",
                "roomy" => "Roomy",
                _ => "Cosy",
            };
        }
        return lead?.Id switch
        {
            "dark" or "dim" => "Dark",
            "cramped" or "crowded" or "cluttered" => "Cramped",
            "shut" => "Gloomy",
            _ => "Bare",
        };
    }

    /// <summary>The house as a whole: the mean of the rooms that have something in them (0 with none).</summary>
    public static double HouseScore(IReadOnlyList<RoomScore> rooms)
    {
        var counted = rooms.Where((room) => room.Kind != "hall").ToList();
        if (counted.Count == 0) return 0;
        return Round1(counted.Average((room) => room.Score));
    }

    /// <summary>"+2 Bright · −1 Bare": the strongest few factors.</summary>
    public static string FactorLine(RoomScore room, int most = 3) =>
        string.Join(" · ", room.Factors.Take(most).Select((factor) => FormattableString.Invariant($"{(factor.Value >= 0 ? "+" : "−")}{Math.Abs(factor.Value)} {factor.Label}")));
}
