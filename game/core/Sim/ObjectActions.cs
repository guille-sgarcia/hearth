using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>A menu entry on a piece. Light is set only on a lamp switch.</summary>
public sealed record ObjectOffer(string Id, string Label, string Verb, string Clip, double Hold, bool? UntilRested = null, bool? Light = null);

/// <summary>object-actions.ts: what each piece offers and who holds it.</summary>
public static class ObjectActions
{
    public static readonly IReadOnlyDictionary<string, double> ENTER_SECONDS = new Dictionary<string, double>
    {
        ["sleep"] = 3.4, ["nap"] = 3.0, ["tidy"] = 1.35, ["sit"] = 0.9, ["recline"] = 2.0, ["eat"] = 0.85, ["work"] = 0.95,
        ["snack"] = 1.15, ["cook"] = 1.05, ["dish"] = 1.15, ["wash"] = 1.05, ["dry"] = 1.0, ["toilet"] = 0.95, ["rinse"] = 0.85,
        ["bathe"] = 1.05, ["soak"] = 1.35, ["watch"] = 0.9, ["call"] = 0.8, ["answer"] = 0.55, ["read"] = 2.4, ["listen"] = 0.9,
        // Build mode's furnishings.
        ["water"] = 1.1, ["admire"] = 0.6, ["dance"] = 0.8,
        // Making and mending (core/Sim/Work/Crafts).
        ["craft"] = 0.9, ["exercise"] = 0.8, ["strum"] = 0.8,
    };

    public static readonly IReadOnlyDictionary<string, double> EXIT_SECONDS = new Dictionary<string, double>
    {
        ["sleep"] = 2.8, ["nap"] = 2.5, ["tidy"] = 0.85, ["sit"] = 0.75, ["recline"] = 1.8, ["eat"] = 0.65, ["work"] = 0.75,
        ["snack"] = 0.7, ["cook"] = 0.65, ["dish"] = 0.7, ["wash"] = 0.7, ["dry"] = 0.65, ["toilet"] = 0.75, ["rinse"] = 0.65,
        ["bathe"] = 0.8, ["soak"] = 1.05, ["watch"] = 0.75, ["call"] = 0.6, ["answer"] = 0.4, ["read"] = 1.1, ["listen"] = 0.7,
        ["water"] = 0.7, ["admire"] = 0.5, ["dance"] = 0.6,
        ["craft"] = 0.7, ["exercise"] = 0.6, ["strum"] = 0.6,
    };

    static readonly ObjectOffer[] BED =
    {
        new("sleep", "Sleep", "sleep", "sleep", 36, true),
        new("nap", "Nap", "sleep", "nap", 8),
        new("tidy", "Make bed", "work", "tidy", 3),
    };

    static readonly ObjectOffer[] SEAT = { new("sit", "Sit", "sit", "sit", 12) };

    static readonly ObjectOffer[] LOUNGE =
    {
        new("sit", "Sit", "sit", "sit", 14),
        new("nap", "Nap", "sleep", "recline", 10),
    };

    static readonly ObjectOffer[] DESK =
    {
        new("sit", "Sit", "sit", "sit", 12),
        new("work", "Work", "work", "work", 16),
        new("computer", "Use computer", "sit", "work", 16),
    };

    static readonly Dictionary<string, ObjectOffer[]> OFFERS = new()
    {
        ["bed"] = BED,
        ["seat"] = SEAT,
        ["bench"] = SEAT,
        ["lounge"] = LOUNGE,
        ["table"] = new[] { new ObjectOffer("eat", "Eat", "eat", "eat", 6) },
        ["desk"] = DESK,
        ["larder"] = new[] { new ObjectOffer("snack", "Get a snack", "eat", "snack", 4) },
        ["counter"] = new[] { new ObjectOffer("cook", "Prepare a meal", "work", "cook", 8) },
        ["cupboard"] = new[] { new ObjectOffer("dish", "Grab a dish", "eat", "dish", 4) },
        ["washer"] = new[] { new ObjectOffer("wash", "Wash clothes", "work", "wash", 6) },
        ["dryer"] = new[] { new ObjectOffer("dry", "Dry clothes", "work", "dry", 6) },
        ["lamp"] = new[]
        {
            new ObjectOffer("turn-on", "Turn on", "work", "work", 0, null, true),
            new ObjectOffer("turn-off", "Turn off", "work", "work", 0, null, false),
        },
        ["grill"] = new[] { new ObjectOffer("cook-out", "Cook out", "work", "cook", 8) },
        ["toilet"] = new[] { new ObjectOffer("use", "Use", "sit", "toilet", 6) },
        ["sink"] = new[] { new ObjectOffer("wash", "Wash", "work", "rinse", 5) },
        ["shower"] = new[] { new ObjectOffer("wash-up", "Wash up", "work", "bathe", 16) },
        ["tub"] = new[] { new ObjectOffer("wash-up", "Wash up", "work", "soak", 8) },
        ["television"] = new[] { new ObjectOffer("watch", "Watch", "sit", "watch", 12) },
        ["phone"] = new[] { new ObjectOffer("chat", "Chat", "sit", "call", 5) },
        ["bookcase"] = new[] { new ObjectOffer("read", "Read", "work", "read", 16) },
        ["stereo"] = new[] { new ObjectOffer("listen", "Listen", "sit", "listen", 12) },
        // Build mode's furnishings (Catalog.FURNISH_SHELF).
        ["plant"] = new[] { new ObjectOffer("water", "Water", "work", "water", 3) },
        ["rug"] = new[] { new ObjectOffer("shake", "Shake out", "work", "tidy", 3) },
        ["art"] = new[] { new ObjectOffer("admire", "Admire", "work", "admire", 3) },
        ["radio"] = new[]
        {
            new ObjectOffer("listen", "Listen", "sit", "listen", 12),
            new ObjectOffer("dance", "Dance", "work", "dance", 8),
        },
        // Things to do (HomeShelf.DECOR).
        ["easel"] = new[] { new ObjectOffer("admire", "Admire", "work", "admire", 3) },
        ["chess"] = new[] { new ObjectOffer("chess", CHESS, "work", "admire", 12) },
        ["guitar"] = new[] { new ObjectOffer("play", GUITAR, "work", "strum", 12) },
        ["telescope"] = new[] { new ObjectOffer("look", STARS, "work", "admire", 8) },
        ["treadmill"] = Workouts.For("treadmill"),
        ["bike"] = Workouts.For("bike"),
        ["press"] = Workouts.For("press"),
        ["dumbbells"] = Workouts.For("dumbbells"),
        ["pullup"] = Workouts.For("pullup"),
        ["punchbag"] = Workouts.For("punchbag"),
        // The Bellows (Club).
        ["clubdesk"] = new[] { Still("club-day", Club.PAY, 1.5), Still("club-join", Club.JOIN, 2) },
        ["clubbar"] = new[] { Still("club-water", Club.WATER, 2), Still("club-drink", Club.DRINK, 5), Still("club-snack", Club.SNACK, 6) },
        ["clublocker"] = new[] { Still("club-change", Club.CHANGE, 2), Still("club-back", Club.BACK, 2) },
        ["clubchair"] = new[] { new ObjectOffer("club-chess", Club.CHESS, "sit", "sit", 16) },
        ["clubstool"] = new[] { new ObjectOffer("club-perch", Club.PERCH, "sit", "sit", 9) },
        ["clubboard"] = new[] { Still("club-notices", Club.NOTICES, 2.5) },
        ["clubcooler"] = new[] { Still("club-water", Club.WATER, 2) },
        ["clubfloor"] = new[] { new ObjectOffer("club-dance", Club.DANCE, "work", "dance", 8) },
        ["mat"] = new[] { new ObjectOffer("exercise", Crafts.EXERCISE, "work", "exercise", 14) },
    };

    static ObjectOffer Still(string id, string label, double hold) => new(id, label, "work", "admire", hold);

    public const string GUITAR = "Play guitar", CHESS = "Think over a chess game", STARS = "Look through the telescope";

    /// <summary>Every offer there is, by the fixture that makes it.</summary>
    public static IEnumerable<(string Fixture, ObjectOffer Offer)> EveryOffer => OFFERS.SelectMany((of) => of.Value.Select((offer) => (of.Key, offer)));

    static readonly Dictionary<string, string> KIND_FIXTURE = new()
    {
        ["bed"] = "bed", ["fridge"] = "larder", ["desk"] = "desk", ["sofa"] = "lounge", ["counter"] = "counter", ["bench"] = "bench",
        ["cupboard"] = "cupboard", ["washer"] = "washer", ["dryer"] = "dryer", ["lamp"] = "lamp", ["grill"] = "grill", ["toilet"] = "toilet",
        ["sink"] = "sink", ["shower"] = "shower", ["tub"] = "tub", ["television"] = "television", ["phone"] = "phone", ["bookcase"] = "bookcase",
    };

    static readonly Regex SEAT_LABEL = new("seat|chair", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex TABLE_LABEL = new("table", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string FixtureOf(SimObject obj)
    {
        if (!string.IsNullOrEmpty(obj.Fixture)) return obj.Fixture;
        if (obj.Kind == "sofa" && SEAT_LABEL.IsMatch(obj.Label)) return "seat";
        if (obj.Kind == "counter" && TABLE_LABEL.IsMatch(obj.Label)) return "table";
        return KIND_FIXTURE.TryGetValue(obj.Kind, out var fixture) ? fixture : obj.Kind;
    }

    public static IReadOnlyList<ObjectOffer> OffersFor(SimObject obj)
    {
        var fixture = FixtureOf(obj);
        var offers = OFFERS.TryGetValue(fixture, out var list) ? list : Array.Empty<ObjectOffer>();
        if (fixture != "lamp") return offers;
        var on = obj.Lit != false;
        return offers.Where((offer) => offer.Light != on).ToList();
    }

    /// <summary>A bath in a lived world: time to get in, wash and lie back. (The worlds replayed against the first sim keep the offer's eight.)</summary>
    public const double BATH = 20;
    public static double HoldIn(World world, string? clip, double hold) => clip == "soak" && Rhythm.On(world) ? Math.Max(BATH, hold) : hold;

    public static bool ApplyOffer(SimObject obj, ObjectOffer offer)
    {
        if (offer.Light == null) return false;
        obj.Lit = offer.Light;
        return true;
    }

    /// <summary>A light that hangs from the ceiling: its switch is on the wall, and it has no place to stand at (BuildLife gives it its own).</summary>
    public static bool Overhead(SimObject obj) => FixtureOf(obj) == "lamp" && obj.UseX == obj.X && obj.UseZ == obj.Z;

    /// <summary>Somebody's hand is at this lamp to do what the offer of that name says; false: it is no lamp.</summary>
    public static bool Switched(SimObject? obj, string? label) =>
        obj != null && FixtureOf(obj) == "lamp" && OFFERS["lamp"].FirstOrDefault((offer) => offer.Label == label) is { } offer && ApplyOffer(obj, offer);

    static readonly string[] SEAT_FIXTURES = { "seat", "bench", "lounge" };

    public const double TABLE_SEAT_REACH = 1.3;

    public static Spot SeatFacing(SimObject seat)
    {
        if (seat.Front is { } front) return new Spot(JsTrig.Sin(front), JsTrig.Cos(front));
        var dx = seat.X - seat.UseX;
        var dz = seat.Z - seat.UseZ;
        var len = JsMath.Hypot(dx, dz);
        if (len == 0 || double.IsNaN(len)) len = 1;
        var fixture = FixtureOf(seat);
        var fromFront = fixture == "lounge" || fixture == "bench" || (fixture == "seat" && Furnish.SeatedFromFront(seat.Id));
        return fromFront ? new Spot(-dx / len, -dz / len) : new Spot(dx / len, dz / len);
    }

    public const double WATCH_SEAT_TURN = Math.PI / 3;
    /// <summary>Math.cos(WATCH_SEAT_TURN) as V8 computes it.</summary>
    const double COS_WATCH_SEAT_TURN = 0.5000000000000001;

    public static bool SeatFaces(SimObject seat, SimObject screen)
    {
        var facing = SeatFacing(seat);
        var tx = screen.X - seat.X;
        var tz = screen.Z - seat.Z;
        var len = JsMath.Hypot(tx, tz);
        if (len < 1e-6) return false;
        return (facing.X * tx + facing.Z * tz) / len >= COS_WATCH_SEAT_TURN;
    }

    public static SimObject? SeatBeside(World world, SimObject screen, string exceptId, double reach = 2.5)
    {
        SimObject? best = null;
        var bestDistance = reach;
        var watching = FixtureOf(screen) == "television";
        foreach (var obj in world.Objects)
        {
            if (obj.Id == screen.Id) continue;
            if (Array.IndexOf(SEAT_FIXTURES, FixtureOf(obj)) < 0) continue;
            if (watching && !SeatFaces(obj, screen)) continue;
            if (!string.IsNullOrEmpty(obj.OccupantId) && obj.OccupantId != exceptId) continue;
            if (obj.OccupantId != exceptId && world.Agents.Any((agent) => agent.Id != exceptId && Channels.ActivitiesOf(agent).Any((action) => action.Type == "go" && action.Next!.Type == "use" && action.Next.ObjectId == obj.Id))) continue;
            var distance = JsMath.Hypot(obj.X - screen.X, obj.Z - screen.Z);
            if (distance >= bestDistance) continue;
            best = obj;
            bestDistance = distance;
        }
        return best;
    }

    public static Spot ApproachOf(World world, SimObject obj, string agentId, string? clip = null)
    {
        var fixture = FixtureOf(obj);
        if (clip != "craft" && (fixture == "television" || fixture == "table"))
        {
            var seat = fixture == "table" ? SeatBeside(world, obj, agentId, TABLE_SEAT_REACH) : SeatBeside(world, obj, agentId);
            if (seat != null) return new Spot(seat.UseX, seat.UseZ);
        }
        if (clip == "tidy" || clip == "exercise" && !(Club.Is(obj) || fixture is "treadmill" or "press"))
        {
            var side = BedSide(obj);
            if (side != null) return side.Value;
        }
        return new Spot(obj.UseX, obj.UseZ);
    }

    public const double TIDY_OUT = Grid.BODY_RADIUS + 0.06;

    static readonly double[] TO_FOOT = { 0.25, 0.05, 0.45 };
    static readonly double[] SIGNS = { 1, -1 };

    public static Spot? BedSide(SimObject bed)
    {
        var dx = bed.X - bed.UseX;
        var dz = bed.Z - bed.UseZ;
        var length = JsMath.Hypot(dx, dz);
        if (length < 1e-6) return null;
        var fx = dx / length;
        var fz = dz / length;
        var sx = -fz;
        var sz = fx;
        var across = bed.Block != null ? Math.Abs(sx) * (bed.Block.Sx / 2) + Math.Abs(sz) * (bed.Block.Sz / 2) : 0.6;
        var story = bed.Story ?? 0;
        foreach (var toFoot in TO_FOOT)
        {
            foreach (var sign in SIGNS)
            {
                var x = bed.X + sx * sign * (across + TIDY_OUT) - fx * toFoot;
                var z = bed.Z + sz * sign * (across + TIDY_OUT) - fz * toFoot;
                if (!Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story)) return new Spot(x, z);
            }
        }
        return null;
    }

    public static string ClipFor(string verb) => verb switch
    {
        "sleep" => "sleep",
        "eat" => "eat",
        "work" => "work",
        _ => "sit",
    };

    public static QueuedUse ToQueued(SimObject obj, ObjectOffer offer) => new()
    {
        ObjectId = obj.Id,
        Verb = offer.Verb,
        Clip = offer.Clip,
        Label = offer.Label,
        Hold = offer.Hold,
        UntilRested = offer.UntilRested,
    };

    static readonly Dictionary<string, double> FULL = Layout.PROP_TEMPLATES.Where((prop) => prop.Servings != null).ToDictionary((prop) => prop.Id, (prop) => prop.Servings!.Value);

    public static double ServingsHeld(SimObject obj)
    {
        if (FULL.TryGetValue(obj.Id, out var authored)) return authored;
        return obj.Kind == "fridge" ? 8 : obj.Kind == "cupboard" ? 6 : (obj.Servings ?? 0);
    }

    const double SHARED_SPOT = 0.45;

    public static List<SimObject> SpotMates(World world, SimObject obj)
    {
        var mates = new List<SimObject> { obj };
        foreach (var other in world.Objects)
        {
            if (ReferenceEquals(other, obj) || (other.Story ?? 0) != (obj.Story ?? 0)) continue;
            if (Math.Abs(other.UseX - obj.UseX) > SHARED_SPOT || Math.Abs(other.UseZ - obj.UseZ) > SHARED_SPOT) continue;
            if (JsMath.Hypot(other.UseX - obj.UseX, other.UseZ - obj.UseZ) <= SHARED_SPOT) mates.Add(other);
        }
        return mates;
    }

    static SimObject? Find(World world, string id)
    {
        foreach (var item in world.Objects) if (item.Id == id) return item;
        return null;
    }

    static List<string> IdsAround(World world, string objectId, SimObject? obj) =>
        obj != null ? SpotMates(world, obj).Select((item) => item.Id).ToList() : new List<string> { objectId };

    /// <summary>Somebody else has it, or is alone in the bathroom it stands in (<see cref="Washroom"/>).</summary>
    public static bool ReservedBy(World world, string objectId, string exceptId) =>
        PieceTaken(world, objectId, exceptId) || Rhythm.On(world) && Find(world, objectId) is { } obj && Washroom.Holder(world, obj, exceptId) != null;

    /// <summary>Somebody else is at the piece itself, on the way to it, or has it on their list.</summary>
    public static bool PieceTaken(World world, string objectId, string exceptId)
    {
        var obj = Find(world, objectId);
        var ids = IdsAround(world, objectId, obj);
        foreach (var id in ids)
        {
            var piece = id == objectId ? obj : Find(world, id);
            if (!string.IsNullOrEmpty(piece?.OccupantId) && piece!.OccupantId != exceptId) return true;
        }
        foreach (var agent in world.Agents)
        {
            if (agent.Id == exceptId) continue;
            if (agent.Queue != null && agent.Queue.Any((item) => ids.Contains(item.ObjectId))) return true;
            foreach (var action in Channels.ActivitiesOf(agent))
            {
                if (action.Type == "use" && action.Clip == "answer") continue;
                if (action.Type == "use" && ids.Contains(action.ObjectId!)) return true;
                if (action.Type == "go" && action.Next!.Type == "use" && ids.Contains(action.Next.ObjectId!)) return true;
            }
        }
        return false;
    }

    public static Agent? UsedBy(World world, string objectId, string exceptId)
    {
        var obj = Find(world, objectId);
        var ids = IdsAround(world, objectId, obj);
        foreach (var agent in world.Agents)
        {
            if (agent.Id == exceptId) continue;
            foreach (var action in Channels.ActivitiesOf(agent))
            {
                if (action.Type == "use" && action.Clip != "answer" && ids.Contains(action.ObjectId!)) return agent;
                if (action.Type == "go" && action.Next!.Type == "use" && ids.Contains(action.Next.ObjectId!)) return agent;
            }
            if (agent.Queue != null && agent.Queue.Any((item) => ids.Contains(item.ObjectId))) return agent;
        }
        foreach (var id in ids)
        {
            var piece = Find(world, id);
            var holder = !string.IsNullOrEmpty(piece?.OccupantId) && piece!.OccupantId != exceptId ? world.Agents.FirstOrDefault((agent) => agent.Id == piece.OccupantId) : null;
            if (holder != null) return holder;
        }
        return obj != null ? Washroom.Holder(world, obj, exceptId) : null;
    }

    public static void ClaimWatchSeat(World world, SimObject screen, string agentId)
    {
        var fixture = FixtureOf(screen);
        if (fixture != "television" && fixture != "table") return;
        var seat = fixture == "table" ? SeatBeside(world, screen, agentId, TABLE_SEAT_REACH) : SeatBeside(world, screen, agentId);
        if (seat != null && !ReservedBy(world, seat.Id, agentId)) seat.OccupantId = agentId;
    }
}
