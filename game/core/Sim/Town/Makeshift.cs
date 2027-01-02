using System;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// A night without a bed: the sofa, else a chair, else the floor. Someone exhausted whose home has no bed for them could
/// answer that in no way, so whatever they began was broken off for being exhausted, all night and all the next day. They
/// wake less rested than from a bed, and know why.
/// </summary>
public static class Makeshift
{
    public const string SOFA = "Sleep on the sofa";
    public const string CHAIR = "Sleep in the chair";
    public const string FLOOR = "Sleep on the floor";
    public const string FLOOR_ID = "floor-sleep";
    /// <summary>Below this someone without a bed takes what there is at any hour; past bedtime, below the second.</summary>
    const double SPENT = 25, WEARY = 70;
    /// <summary>Energy a minute on the floor (the sofa and the chair are in <see cref="Needs.UseGain"/>).</summary>
    public const double FLOOR_ENERGY = 0.8;

    /// <summary>As rested as anyone gets there, or null for what is no makeshift bed.</summary>
    public static double? Rest(string? label) => label switch { SOFA => 80, CHAIR => 65, FLOOR => 55, _ => null };

    /// <summary>Their home has no bed they could lie down in: none at all, none to be reached, or another sleeps in each.</summary>
    public static bool NoBed(World world, Agent agent)
    {
        foreach (var obj in world.Objects)
        {
            if (obj.Kind != "bed" || obj.ChunkId != agent.HomeChunkId || obj.Unreachable == true || Headway.Avoids(world, agent, obj.Id)) continue;
            var holder = ObjectActions.UsedBy(world, obj.Id, agent.Id);
            if (holder == null || !Abed(holder)) return false;
        }
        return true;
    }

    static bool Abed(Agent holder) => holder.Action is { Type: "use", Verb: "sleep" } or { Type: "go", Next.Verb: "sleep" };

    /// <summary>Whether the sofa or the chair is offered as a bed.</summary>
    public static bool Shows(World world, Agent agent, SimObject obj) =>
        (agent.Needs.Energy < WEARY || agent.Role == "player" && Rhythm.NightHours(world.Clock.Minute)) &&
        obj.ChunkId == agent.HomeChunkId && NoBed(world, agent);

    public static void Offer(World world, Agent agent, System.Action<double, Intent> consider)
    {
        var energy = agent.Needs.Energy;
        if (energy >= WEARY && agent.Role != "player") return;
        var minute = world.Clock.Minute;
        var late = (minute < 12 * 60 ? minute + 1440 : minute) >= Rhythm.BedMinute(world, agent) && (minute >= 12 * 60 || minute < 4.5 * 60);
        if (energy >= SPENT && !late) return;
        if (!NoBed(world, agent)) return;
        SimObject? best = null;
        var bestScore = double.NegativeInfinity;
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || obj.Unreachable == true || ObjectActions.FixtureOf(obj) is not ("lounge" or "seat") || ObjectActions.ReservedBy(world, obj.Id, agent.Id) || Headway.Avoids(world, agent, obj.Id)) continue;
            var score = (ObjectActions.FixtureOf(obj) == "lounge" ? 60 : 0) - JsMath.Hypot(obj.UseX - agent.X, obj.UseZ - agent.Z);
            if (score <= bestScore) continue;
            best = obj;
            bestScore = score;
        }
        // (Dead on their feet it comes before a wash; only someone starving eats first.)
        var need = 55 + (100 - energy) * 0.6 + (energy < 6 ? 40 : 0);
        if (best != null) consider(need, Intent.Use("sleep", best.Id, ObjectActions.FixtureOf(best) == "lounge" ? "sofa-bed" : "chair-bed"));
        else consider(need - 10, new Intent { Type = "sleep", OfferId = FLOOR_ID });
    }

    /// <summary>Where at home to lie down: by a piece that nobody is after at night, along a wall and out of the way, or by any.</summary>
    internal static SimObject? FloorSpot(World world, Agent agent) => world.Objects
        .Where((o) => o.ChunkId == agent.HomeChunkId && o.Unreachable != true)
        .OrderBy((o) => ObjectActions.FixtureOf(o) is "bookcase" or "plant" or "desk" or "stereo" or "television" ? 0 : 1)
        .ThenBy((o) => JsMath.Hypot(o.UseX - agent.X, o.UseZ - agent.Z)).ThenBy((o) => o.Id, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>
    /// Room to lie down near a spot, and the way the feet go: the whole body off walls, furniture and whoever else lies
    /// there. Null when there is none. (They lay across the bookcase they had stood at.)
    /// </summary>
    internal static (double X, double Z, double Yaw)? LyingRoom(World world, Agent agent, double x, double z, double story)
    {
        bool Clear(double cx, double cz, double yaw)
        {
            var (dx, dz) = (JsTrig.Sin(yaw), JsTrig.Cos(yaw));
            if (Grid.BodyBlocked(cx, cz, Grid.BODY_RADIUS, story)) return false;
            // (From the hips: the head, the chest, the knees and the feet.)
            foreach (var along in new[] { -0.7, -0.35, 0.3, 0.55 }) if (Grid.BodyBlocked(cx + dx * along, cz + dz * along, 0.24, story)) return false;
            return world.Agents.All((other) => other.Id == agent.Id || (other.Story ?? 0) != story || new[] { -0.6, 0, 0.5 }.All((along) => JsMath.Hypot(cx + dx * along - other.X, cz + dz * along - other.Z) > 0.7));
        }
        for (var ring = 0; ring <= 5; ring++)
        {
            for (var k = 0; k < (ring == 0 ? 1 : 12); k++)
            {
                var (cx, cz) = (x + JsTrig.Cos(k * Math.PI / 6) * ring * 0.25, z + JsTrig.Sin(k * Math.PI / 6) * ring * 0.25);
                // (Not on the far side of a wall.)
                if (ring > 0 && !Actions.WalkedStraight(x, z, cx, cz, story)) continue;
                for (var turn = 0; turn < 8; turn++) if (Clear(cx, cz, turn * Math.PI / 4)) return (cx, cz, turn * Math.PI / 4);
            }
        }
        return null;
    }

    /// <summary>Up again: stiff, and it says from what.</summary>
    public static void Woke(World world, Agent agent, string? label)
    {
        if (Rest(label) == null) return;
        var (where, value) = label switch { SOFA => ("on the sofa", -4), CHAIR => ("in a chair", -7), _ => ("on the floor", -10) };
        Life.AddMoodlet(world, agent, "no-bed", $"Slept {where}: no bed", value, "tense", 480);
    }
}
