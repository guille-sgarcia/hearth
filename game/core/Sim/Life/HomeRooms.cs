using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// The rooms of every house on the lane, scored (<see cref="RoomScores"/>) from what is in them, and what
/// that does to the people inside: a "Cosy living room +3" or "Cramped bedroom −2" moodlet while they are
/// in it, and friends who visit after a renovation that lifted the house noticing it.
///
/// A house the household has edited is scored from its build model (its walls, windows and placed pieces)
/// plus the pieces it came with; every other house from its baked walls, read once as build mode would
/// adopt them, and the pieces in it. Scores are cached per world and recomputed only when the house is
/// edited (the build revision), the world's objects are republished, or the world is replaced: never per tick.
/// </summary>
public static class HomeRooms
{
    /// <summary>A renovation lifts the house's mean room score by this much before visitors notice it.</summary>
    public const double NOTICE_GAIN = 1.5;
    /// <summary>Days a renovation stays news.</summary>
    public const double NEWS_DAYS = 6;

    sealed class Cache
    {
        public double Revision = double.NaN;
        public object? Building;
        public object? Objects;
        public int Count = -1;
        public readonly Dictionary<string, List<RoomScore>> Houses = new();
        public List<RoomScore>? Lot;
    }

    static readonly ConditionalWeakTable<World, Cache> CACHES = new();
    // (Read for everybody each minute, and written seven times in all: a new table takes the old one's place, and reading waits for nobody.)
    static volatile Dictionary<(string House, bool Bath), HouseholdModel?> BAKED = new();
    static readonly object BAKED_LOCK = new();

    /// <summary>What a piece the house came with adds to a room (the shelf's decor for the same kind of piece).</summary>
    static double FixtureDecor(string fixture) => fixture switch
    {
        "bed" or "lounge" or "stereo" or "lamp" => 1,
        "bookcase" => 1.5,
        "television" or "table" or "desk" or "cupboard" or "seat" => 0.5,
        "plant" or "art" => 2,
        _ => 0,
    };

    /// <summary>The house's baked walls as build mode adopts them, made once per process.</summary>
    static HouseholdModel? Baked(World world, string structureId)
    {
        var bath = structureId == AshBath.HOUSE && BuildLife.AshBathOn(world);
        if (BAKED.TryGetValue((structureId, bath), out var made)) return made;
        lock (BAKED_LOCK)
        {
            if (BAKED.TryGetValue((structureId, bath), out var known)) return known;
            HouseholdModel? model = null;
            if (Layout.StructureById(structureId) is { Kind: "house" })
                model = BuildLife.AdoptStructure(Sample.CreateHousehold($"rooms-{structureId}", structureId), structureId, bath);
            BAKED = new(BAKED) { [(structureId, bath)] = model };
            return model;
        }
    }

    static Cache Fresh(World world)
    {
        var cache = CACHES.GetValue(world, (_) => new Cache());
        if (cache.Revision.Equals(world.BuildRevision) && ReferenceEquals(cache.Building, world.Building) &&
            ReferenceEquals(cache.Objects, world.Objects) && cache.Count == world.Objects.Count) return cache;
        cache.Revision = world.BuildRevision;
        cache.Building = world.Building;
        cache.Objects = world.Objects;
        cache.Count = world.Objects.Count;
        cache.Houses.Clear();
        cache.Lot = null;
        return cache;
    }

    /// <summary>Something the rooms are scored from changed in place (a better piece bought): score them again when next asked.</summary>
    internal static void Forget(World world) => CACHES.Remove(world);

    static bool Edited(World world, string structureId) =>
        world.Buildings.ContainsKey(structureId);

    /// <summary>The scored rooms of a house (by its structure id, e.g. "ash-house"); empty for a place that is not a house.</summary>
    public static List<RoomScore> Of(World world, string structureId)
    {
        var cache = Fresh(world);
        if (cache.Houses.TryGetValue(structureId, out var known)) return known;
        var scored = Edited(world, structureId) ? ScoreShell(world, world.Buildings[structureId], structureId) : Baked(world, structureId) is { } baked ? ScoreShell(world, baked, structureId) : new List<RoomScore>();
        cache.Houses[structureId] = scored;
        return scored;
    }

    /// <summary>The household's own lot when it is not an adopted house (the build lot on Cinder Green).</summary>
    static List<RoomScore> LotRooms(World world)
    {
        var cache = Fresh(world);
        if (cache.Lot != null) return cache.Lot;
        var model = world.Buildings.GetValueOrDefault("cinder-green");
        cache.Lot = model == null || model.AdoptedStructureId != null || model.Walls.Count == 0 ? new List<RoomScore>() : ScoreShell(world, model, null);
        return cache.Lot;
    }

    /// <summary>The household's edited shell, scored: its adopted house, or its own lot.</summary>
    public static List<RoomScore> OfBuilding(World world) =>
        world.Building?.AdoptedStructureId is { } id ? Of(world, id) : LotRooms(world);

    /// <summary>The house as it stood before anyone edited it (its baked walls and pieces).</summary>
    public static double BakedScore(World world, string structureId) =>
        Baked(world, structureId) is { } baked ? RoomScores.HouseScore(ScoreShell(world, baked, structureId, bakedOnly: true)) : 0;

    static List<RoomScore> ScoreShell(World world, HouseholdModel model, string? structureId, bool bakedOnly = false)
    {
        var anchor = model.CityAnchor;
        var things = new List<RoomThing>();
        var placed = !bakedOnly && ReferenceEquals(model, world.Buildings.GetValueOrDefault(model.ResidencePlaceId));
        if (structureId != null)
        {
            foreach (var obj in world.Objects)
            {
                if (obj.ChunkId != structureId || obj.Id.StartsWith("raised-", StringComparison.Ordinal)) continue;
                // A builtin the shell carries is scored as its piece (where it now stands, with its finish).
                if (placed && Builtins.Governed(model, obj.Id)) continue;
                var fixture = ObjectActions.FixtureOf(obj);
                var area = obj.Block != null ? obj.Block.Sx * obj.Block.Sz : 0;
                // A spare bed still takes floor space but doesn't turn the family lounge
                // into a bedroom (its room vote alone outweighs the sofa and television).
                var purpose = fixture == "bed" && Furnish.IsSpare(obj.Id) ? "" : fixture;
                things.Add(new RoomThing(Geom.CityToLocal(anchor, new Vec2(obj.X, obj.Z)), obj.Story ?? 0, purpose, FixtureDecor(fixture), fixture == "lamp" ? 1 : 0, area));
            }
        }
        if (placed) things.AddRange(RoomScores.ThingsOf(model, BuildLife.FixtureOfPiece, FixtureDecor));
        // Better things make a room nicer to be in, in a house nobody has built on as well.
        if (!bakedOnly && (structureId ?? model.ResidencePlaceId) is { } place)
            foreach (var obj in world.Objects)
                if (obj.ChunkId == place && HomePurse.Grade(world, obj.Id) is > 0 and var grade)
                    things.Add(new RoomThing(Geom.CityToLocal(anchor, new Vec2(obj.X, obj.Z)), obj.Story ?? 0, "", 0, 0, 0) { Grade = grade });
        var windows = RoomScores.WindowsOf(model);
        if (structureId != null) windows.AddRange(BakedWindows(model, structureId));
        return RoomScores.Score(model, things, windows);
    }

    /// <summary>
    /// The windows of a baked house's outer walls (the lane's walls say only that a wall has windows):
    /// one for about every three metres of it, spread along it, while a wall of the shell still stands there.
    /// </summary>
    static IEnumerable<RoomWindow> BakedWindows(HouseholdModel model, string structureId)
    {
        // Once adopted, use the real windows so removing or replacing one changes the score.
        foreach (var wall in Layout.WALLS)
        {
            if (model.AdoptedWindows == true) break;
            if (wall.StructureId != structureId || !wall.Window || !wall.Exterior) continue;
            var alongX = wall.Sx >= wall.Sz;
            var length = alongX ? wall.Sx : wall.Sz;
            var count = Math.Max(1, (int)JsMath.Round(length / 3.2));
            for (var i = 0; i < count; i++)
            {
                var t = (i + 0.5) / count - 0.5;
                var city = alongX ? new Vec2(wall.X + t * length, wall.Z) : new Vec2(wall.X, wall.Z + t * length);
                var local = Geom.CityToLocal(model.CityAnchor, city);
                var standing = model.Walls.Any((w) => Stories.StoryOf(w.Story) == 0 && Geom.DistToSegment(w.A, w.B, local) < 0.25);
                if (standing) yield return new RoomWindow(local, 0, 1);
            }
        }
        // Ash House's loft has a window in each of its walls.
        if (structureId == "ash-house")
        {
            foreach (var wall in model.Walls.Where((w) => w.Id.StartsWith("ash-loft-", StringComparison.Ordinal)))
                yield return new RoomWindow(Geom.Lerp(wall.A, wall.B, 0.5), 1, 1);
        }
    }

    /// <summary>The walls and doors of the house at a place, as they stand (null: none, or the household's own lot).</summary>
    internal static HouseholdModel? ModelAt(World world, double x, double z) =>
        Layout.InsideClosedHouse(x, z) is { } house ? Edited(world, house.Id) ? world.Buildings[house.Id] : Baked(world, house.Id) : world.Buildings.GetValueOrDefault("cinder-green");

    /// <summary>The scored room a body stands in (city metres, story), or null outside every closed room.</summary>
    public static RoomScore? RoomAt(World world, double x, double z, double story)
    {
        var house = Layout.InsideClosedHouse(x, z);
        if (house != null)
        {
            if (ModelAt(world, x, z) is not { } model) return null;
            var local = Geom.CityToLocal(model.CityAnchor, new Vec2(x, z));
            return Of(world, house.Id).FirstOrDefault((room) => room.Story == story && Geom.PointInPolygon(local, room.Polygon));
        }
        var lot = LotRooms(world);
        if (lot.Count == 0) return null;
        var at = Geom.CityToLocal(world.Buildings["cinder-green"].CityAnchor, new Vec2(x, z));
        return lot.FirstOrDefault((room) => room.Story == story && Geom.PointInPolygon(at, room.Polygon));
    }

    /// <summary>The mean score of a house's furnished rooms.</summary>
    public static double HouseScore(World world, string structureId) => RoomScores.HouseScore(Of(world, structureId));

    /// <summary>The room moodlet for someone standing in a room strong enough to be felt, or null.</summary>
    public static Moodlet? MoodletFor(World world, Agent agent)
    {
        var room = RoomAt(world, agent.X, agent.Z, agent.Story ?? 0);
        if (room == null || !room.Felt) return null;
        var emotion = room.Score > 0 ? "content" : room.Mood is "Dark" or "Cramped" or "Gloomy" ? "tense" : "sad";
        return new Moodlet { Id = "room", Label = room.Title, Value = room.Score, Emotion = emotion, Source = "place" };
    }

    // ---- Renovations ----------------------------------------------------------------------------

    /// <summary>
    /// Once a sim minute: an edited house whose rooms now score well above what it was (its baked self,
    /// or its last renovation) becomes news; a friend who walks in while it is news remembers it, feels
    /// it, and the lane hears of it.
    /// </summary>
    public static void Notice(World world)
    {
        var state = world.Life;
        if (state == null) return;
        foreach (var shell in world.Buildings.Values)
            if (shell.AdoptedStructureId is { } edited && shell.Walls.Count > 0) Track(world, state, edited);
        if (state.Renovations == null || state.Renovations.Count == 0) return;
        var now = Life.Now(world);
        foreach (var news in state.Renovations)
        {
            if (now - news.Day * 1440 > NEWS_DAYS * 1440 || news.After - news.Before < NOTICE_GAIN) continue;
            var home = world.Households.FirstOrDefault((h) => h.HomeChunkId == news.House);
            if (home == null) continue;
            foreach (var guest in world.Agents)
            {
                if (guest.HouseholdId == home.Id || news.Seen.Contains(guest.Id) || guest.Life == null) continue;
                if (Layout.InsideClosedHouse(guest.X, guest.Z)?.Id != news.House) continue;
                var host = home.MemberIds.Select((id) => world.Agents.FirstOrDefault((a) => a.Id == id)).FirstOrDefault((a) => a != null);
                if (host == null) continue;
                var fond = Relationships.AffinityBetween(world, guest.Id, host.Id);
                if (fond < 0) continue;
                news.Seen.Add(guest.Id);
                var text = $"Loved what {Life.First(host)} did with the place";
                Life.Remember(world, guest, "home_admired", text, host.Id, 0.7, 30);
                Life.AddMoodlet(world, guest, "admired-home", text, 3, "happy", 240, "place");
                if (!news.Told)
                {
                    news.Told = true;
                    Life.Tell(world, $"{Life.First(guest)} loved what {Life.First(host)} did with {home.Name}.", new List<string> { guest.Id, host.Id });
                }
            }
        }
    }

    static void Track(World world, LifeState state, string house)
    {
        var score = HouseScore(world, house);
        state.Renovations ??= new List<Renovation>();
        var news = state.Renovations.FirstOrDefault((r) => r.House == house);
        if (news == null)
        {
            var before = BakedScore(world, house);
            if (score - before < NOTICE_GAIN)
            {
                if (state.Renovations.Count == 0) state.Renovations = null;
                return;
            }
            state.Renovations.Add(new Renovation { House = house, Before = before, After = score, Day = world.Clock.Day + world.Clock.Minute / 1440 });
            return;
        }
        if (score == news.After) return;
        // A further lift well past the last one is a new renovation, news again; a smaller change just updates it.
        if (score - news.After >= NOTICE_GAIN && Life.Now(world) - news.Day * 1440 > 1440)
        {
            news.Before = news.After;
            news.Seen.Clear();
            news.Told = false;
            news.Day = world.Clock.Day + world.Clock.Minute / 1440;
        }
        news.After = score;
    }
}
