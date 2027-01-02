using System;
using System.Collections.Generic;
using Hearth.Core.Sim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>Where and how a person is drawn this frame.</summary>
public struct Placement
{
    public float X, Z, Yaw;
    /// <summary>The floor under the body (world metres); null to find it under the feet.</summary>
    public float? Floor;
    /// <summary>Getting onto a seat or off it: where in front of it the feet stand, for the floor to be felt for there (under the body it is the cushion).</summary>
    public (float X, float Z)? Feet;
    public PoseKind Kind;
    /// <summary>Sitting: the cushion above the floor. Lying: the mattress top above the floor.</summary>
    public float Seat;
    /// <summary>Lying in bed: the bed's centre and the way its foot points.</summary>
    public bool InBed;
    /// <summary>Getting into a bed or out of it, sat up on it: from where they stood by it, and how far on (0..1).</summary>
    public bool OnBed;
    public float FromX, FromZ, On;
    public bool Hidden, Talking, Eating, Working, Sleeping;
    /// <summary>Follow the sim's own heading (a walk) rather than this yaw.</summary>
    public bool FreeYaw;
}

/// <summary>
/// The pose of an agent from its action and channels, as <c>updateCharacter</c> and <c>placeClip</c>
/// in character.ts read them, without the measured contact probes: a use is played toward the hold
/// point (the use point moved in onto the piece), a sit settles on the piece's cushion height facing
/// away from it (or the seat's own facing for a meal or a screen), a sleep lies along the bed, a talk
/// faces the partner, a shift or a desk works. The view decides nothing for the sim.
/// </summary>
public static class Placing
{
    static readonly HashSet<string> SatOn = new() { "bed", "lounge", "bench", "toilet", "tub" };
    static readonly HashSet<string> Sits = new() { "sit", "sleep", "nap", "recline", "toilet", "soak" };
    static readonly HashSet<string> SeatFixtures = new() { "seat", "bench", "lounge" };
    /// <summary>Clips that end sat down (their last key drops the hips).</summary>
    static readonly HashSet<string> Seated = new() { "sit", "toilet", "recline", "soak", "work", "watch" };
    /// <summary>Clips that end with the hands busy at the piece.</summary>
    static readonly HashSet<string> Handy = new() { "cook", "craft", "dry", "wash", "rinse", "tidy" };

    public static float StopShort(string clip, string fixture) => clip switch
    {
        "sleep" or "nap" => 0.22f,
        "tidy" => 0.95f,
        "recline" => 0.16f,
        "sit" or "work" => fixture switch { "desk" => 0.62f, "lamp" => 0.55f, "lounge" => 0.2f, "bench" => 0.1f, _ => 0.05f },
        "eat" => 0.5f,
        "wash" or "dry" or "craft" => 0.58f,
        "toilet" => 0.12f,
        "rinse" => 0.4f,
        "bathe" => 0.18f,
        "soak" => 0.02f,
        "call" => 0.55f,
        "read" or "listen" => 0.62f,
        "exercise" => (float)(Workouts.Short(fixture) ?? 0.25),
        _ => 0.46f,
    };

    public static float ContactHeight(string clip, string fixture)
    {
        if (clip is "sleep" or "nap") return 0.5f;
        if (clip == "soak" || fixture == "tub") return 0.3f;
        if (clip == "toilet" || fixture == "toilet") return 0.46f;
        if (clip == "recline" || fixture == "lounge") return 0.42f;
        if (fixture == "bench") return 0.44f;
        if (fixture == "clubstool") return 0.82f; // (Its counter is at 1.07.)
        if (fixture == "seat") return 0.47f; // (chairs are 46 to 48 centimetres high)
        return 0.46f;
    }

    /// <summary>The top a piece is used at, above the floor, where nothing better is known (metres); null: it is not used at one.</summary>
    public static float? TopOf(string clip, string fixture) => clip switch
    {
        "cook" => fixture == "grill" ? 0.88f : 0.91f,
        "rinse" => 0.88f,
        "wash" or "dry" or "craft" => 0.9f,
        "eat" or "work" => fixture == "bench" ? null : 0.75f,
        "sit" when fixture == "table" => 0.75f,
        "tidy" => fixture == "rug" ? null : 0.53f,
        _ => null,
    };

    static float Smooth(float v)
    {
        var x = Math.Clamp(v, 0, 1);
        return x * x * (3 - 2 * x);
    }

    public static float TurnBetween(float a, float b)
    {
        var d = (b - a) % (MathF.PI * 2);
        if (d > MathF.PI) d -= MathF.PI * 2;
        if (d < -MathF.PI) d += MathF.PI * 2;
        return d;
    }

    /// <summary>clipAmount: 0 at the use point, 1 settled.</summary>
    public static float Amount(string clip, string? stage, double stageTime)
    {
        if (stage == "exit") return 1 - Smooth((float)(stageTime / ObjectActions.EXIT_SECONDS.GetValueOrDefault(clip, 0.7)));
        if (stage == "enter") return Smooth((float)(stageTime / ObjectActions.ENTER_SECONDS.GetValueOrDefault(clip, 0.9)));
        return 1;
    }

    static (float X, float Z) SeatFacing(in ObjectSnapshot seat)
    {
        if (seat.Front is { } front) return (MathF.Sin((float)front), MathF.Cos((float)front));
        var dx = (float)(seat.X - seat.UseX);
        var dz = (float)(seat.Z - seat.UseZ);
        var len = MathF.Sqrt(dx * dx + dz * dz);
        if (len < 1e-6f) len = 1;
        var fromFront = seat.Fixture is "lounge" or "bench" || (seat.Fixture == "seat" && Furnish.SeatedFromFront(seat.Id));
        return fromFront ? (-dx / len, -dz / len) : (dx / len, dz / len);
    }

    /// <summary>seatBeside: the nearest free seat to a screen (one that faces it) or a table.</summary>
    static ObjectSnapshot? SeatBeside(SimSnapshot snap, in ObjectSnapshot screen, string agentId, double reach)
    {
        ObjectSnapshot? best = null;
        var bestDistance = reach;
        var watching = screen.Fixture == "television";
        foreach (var obj in snap.Objects)
        {
            if (obj.Id == screen.Id || !SeatFixtures.Contains(obj.Fixture)) continue;
            if (obj.OccupantId != null && obj.OccupantId != agentId) continue;
            if (watching)
            {
                var facing = SeatFacing(obj);
                var tx = screen.X - obj.X;
                var tz = screen.Z - obj.Z;
                var len = Math.Sqrt(tx * tx + tz * tz);
                if (len < 1e-6 || (facing.X * tx + facing.Z * tz) / len < 0.5) continue;
            }
            if (obj.OccupantId != agentId)
            {
                var taken = false;
                foreach (var other in snap.Agents)
                {
                    if (other.Id != agentId && other.Action == "go" && other.ObjectId == obj.Id) { taken = true; break; }
                }
                if (taken) continue;
            }
            var distance = Math.Sqrt((obj.X - screen.X) * (obj.X - screen.X) + (obj.Z - screen.Z) * (obj.Z - screen.Z));
            if (distance >= bestDistance) continue;
            best = obj;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>
    /// Whether they are sitting this far onto a seat: they go down while they back onto it and are up again before they
    /// leave it. (Begun half way both times, the calves went through its front and they rose standing out of it.)
    /// </summary>
    static bool Down(float u, bool leaving) => u > (leaving ? 0.85f : 0.3f);

    // The Ash two-seater has two separate cushions. Approach the left cushion
    // in its local frame instead of sitting in the seam, even after rotation.
    static void SeatOnCushion(ref Placement place, in ObjectSnapshot seat, float onto)
    {
        if (seat.Id != "ash-sofa") return;
        var (x, z) = SeatFacing(seat);
        place.X -= (.333f * z + .12f * x) * onto;
        place.Z += (.333f * x - .12f * z) * onto;
        place.Seat = .442f;
    }

    /// <summary>Sat on `seat` facing `yaw`: on the seat point, at its cushion.</summary>
    static Placement SitOn(in ObjectSnapshot seat, float yaw, float u, bool leaving, float approachX, float approachZ)
    {
        var dx = (float)(seat.X - seat.UseX);
        var dz = (float)(seat.Z - seat.UseZ);
        var len = MathF.Max(1e-4f, MathF.Sqrt(dx * dx + dz * dz));
        var full = MathF.Max(0, len - StopShort("sit", seat.Fixture));
        var onto = Smooth(u / 0.72f);
        var approach = MathF.Atan2(dx, dz);
        var place = new Placement
        {
            X = (float)seat.UseX + dx / len * full * onto,
            Z = (float)seat.UseZ + dz / len * full * onto,
            Yaw = approach + TurnBetween(approach, yaw) * Smooth(u / 0.45f),
            Kind = Down(u, leaving) ? PoseKind.Sit : PoseKind.Idle,
            Seat = ContactHeight("sit", seat.Fixture),
            Feet = ((float)seat.UseX, (float)seat.UseZ),
        };
        SeatOnCushion(ref place, seat, onto);
        return place;
    }

    public static Placement Of(in AgentSnapshot agent, SimSnapshot snap, IReadOnlyDictionary<string, ObjectSnapshot> objects)
    {
        var place = new Placement { X = (float)agent.X, Z = (float)agent.Z, Yaw = (float)agent.Yaw, Kind = PoseKind.Idle, FreeYaw = true };
        var action = agent.Action;
        // PeopleView puts the rider in the car only when the street has a visible seat.
        if (agent.Posture == "ride" || action == "ride")
        {
            place.Hidden = true;
            return place;
        }
        // Station seat contacts are separate from the unobstructed walking targets.
        if (Station.SeatOf(agent) is { } chair)
            return new() { X = chair.X, Z = chair.Z, Seat = .46f, Floor = 0, Kind = PoseKind.Sit, Yaw = chair.Yaw };
        var talking = agent.Attention == "talk" || action == "talk" || agent.Speaking;
        if (action == "use" && agent.ObjectId is { } id && objects.TryGetValue(id, out var obj))
        {
            var clip = agent.Clip ?? ObjectActions.ClipFor(agent.Verb ?? "sit");
            var u = Amount(clip, agent.Stage, agent.StageTime);
            var placed = Use(agent, snap, obj, clip, u);
            placed.Sleeping = (clip is "sleep" or "nap" or "recline" || agent.Verb == "sleep") && u > 0.62f;
            placed.Talking = talking && !placed.Sleeping;
            placed.Eating = !placed.Sleeping && (agent.Verb == "eat" || clip == "eat");
            placed.Working = clip is "work" or "cook" or "tidy" && u > 0.35f;
            return placed;
        }
        if (action == "linger" && agent.Verb == "sleep")
        {
            // Without a bed, a sofa or a chair (Makeshift): on the floor where they stand.
            (place.Kind, place.InBed, place.Seat, place.Sleeping) = (PoseKind.Sleep, true, 0, true);
            return place;
        }
        place.Talking = talking;
        // (On the way somewhere on duty they walk, and do not write as they go.)
        place.Working = action == "shift" && !agent.Walking;
        if (talking && agent.Posture != "go") place.Kind = PoseKind.Talk;
        else if (place.Working) place.Kind = PoseKind.Work;
        // At work they are at the piece they work at, not a step away from it.
        if (WorkSpots.Of(agent) is { } spot)
        {
            (place.X, place.Z, place.Yaw, place.FreeYaw) = (spot.X, spot.Z, spot.Yaw, false);
            if (spot.Seat is { } seat) (place.Kind, place.Seat) = (PoseKind.Sit, seat);
        }
        // Talking where they stand, they face the one they talk with.
        if (talking && agent.Posture != "go" && agent.PartnerId is { } partnerId)
        {
            foreach (var other in snap.Agents)
            {
                if (other.Id != partnerId) continue;
                var tx = other.X - agent.X;
                var tz = other.Z - agent.Z;
                if (tx * tx + tz * tz > 0.04 && place.Kind != PoseKind.Sit) place.Yaw = MathF.Atan2((float)tx, (float)tz);
                break;
            }
        }
        return place;
    }

    static Placement Use(in AgentSnapshot agent, SimSnapshot snap, in ObjectSnapshot obj, string clip, float u)
    {
        var dx = (float)(obj.X - obj.UseX);
        var dz = (float)(obj.Z - obj.UseZ);
        var len = MathF.Sqrt(dx * dx + dz * dz);
        if (len < 1e-4f) len = 1;
        var fx = dx / len;
        var fz = dz / len;
        var approach = MathF.Atan2(dx, dz);
        var fixture = obj.Fixture;

        if (clip == "watch")
        {
            if (SeatBeside(snap, obj, agent.Id, 2.5) is { } seat)
            {
                var facing = SeatFacing(seat);
                return SitOn(seat, MathF.Atan2(facing.X, facing.Z), u, agent.Stage == "exit", dx, dz);
            }
            return new Placement { X = (float)agent.X, Z = (float)agent.Z, Yaw = approach, Kind = PoseKind.Idle };
        }
        if (clip == "eat" && fixture == "table" && SeatBeside(snap, obj, agent.Id, ObjectActions.TABLE_SEAT_REACH) is { } chair)
            return SitOn(chair, MathF.Atan2((float)(obj.X - chair.X), (float)(obj.Z - chair.Z)), u, agent.Stage == "exit", dx, dz);

        if (clip is "sleep" or "nap" && obj.Kind == "bed" && u > 0.62f && agent.Stage is null or "hold")
        {
            // Lying along the bed, the feet toward the side walked up to, the hips about its middle.
            var bedYaw = MathF.Atan2((float)(obj.UseX - obj.X), (float)(obj.UseZ - obj.Z));
            return new Placement { X = (float)obj.X, Z = (float)obj.Z, Yaw = bedYaw, Kind = PoseKind.Sleep, InBed = true, Seat = 0.53f };
        }
        if (clip == "sleep" && obj.Kind == "cot")
            // (Only the little ones: along the cot, on its low mattress.)
            return new Placement { X = (float)obj.X, Z = (float)obj.Z, Yaw = MathF.Atan2(dx, dz) + MathF.PI / 2, Kind = PoseKind.Sleep, Seat = 0.47f };
        if (clip == "answer")
            return new Placement { X = (float)agent.X, Z = (float)agent.Z, Yaw = (float)agent.Yaw, Kind = PoseKind.Idle };
        if (clip == "tidy")
            return new Placement { X = (float)agent.X, Z = (float)agent.Z, Yaw = MathF.Atan2((float)(obj.X - agent.X), (float)(obj.Z - agent.Z)), Kind = u > 0.3f ? PoseKind.Work : PoseKind.Idle };

        var holdBack = StopShort(clip, fixture);
        var full = MathF.Max(0, len - holdBack);
        var satOn = Sits.Contains(clip) && (SatOn.Contains(fixture) || (fixture == "seat" && Furnish.SeatedFromFront(obj.Id)));
        var settled = !satOn ? approach : obj.Front is { } front ? (float)front : MathF.Atan2(-dx, -dz);
        var yaw = approach + TurnBetween(approach, settled) * Smooth(u / 0.42f);
        // (A lamp is "worked" on their feet.)
        var seated = Seated.Contains(clip) && !(clip == "work" && fixture == "lamp") || clip is "sleep" or "nap";
        var onto = seated ? Smooth(u / 0.72f) : Smooth(u);
        var place = new Placement
        {
            X = (float)obj.UseX + fx * full * onto,
            Z = (float)obj.UseZ + fz * full * onto,
            Yaw = yaw,
            Kind = PoseKind.Idle,
        };
        if (seated)
        {
            place.Feet = ((float)obj.UseX, (float)obj.UseZ);
            place.Kind = Down(u, agent.Stage == "exit") ? PoseKind.Sit : PoseKind.Idle;
            // (In bed the legs go along it: sat on its middle they went through it to the floor.)
            if (clip is "sleep" or "nap" && obj.Kind == "bed")
            {
                place.OnBed = true;
                (place.FromX, place.FromZ, place.On) = ((float)obj.UseX, (float)obj.UseZ, Math.Clamp((u - 0.15f) / 0.75f, 0, 1));
                (place.X, place.Z) = ((float)obj.UseX + fx * full * Smooth(place.On), (float)obj.UseZ + fz * full * Smooth(place.On));
            }
            if (place.OnBed) place.Kind = u > (agent.Stage == "exit" ? 0.35f : 0.3f) ? PoseKind.Sit : PoseKind.Idle;
            place.Seat = obj.Kind == "bed" ? 0.5f : fixture == "toilet" || clip == "toilet" ? 0.46f : ContactHeight(clip, fixture);
            if (clip == "sit") SeatOnCushion(ref place, obj, onto);
        }
        else if (Handy.Contains(clip) && u > 0.35f) place.Kind = PoseKind.Work;
        return place;
    }
}
