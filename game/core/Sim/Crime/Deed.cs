using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The last hour of a plan, the moment, and getting away. The moment is two minutes behind a cloud of dust. It goes through,
/// or the other gets away, or at the last the one who came cannot do it.
/// </summary>
static class Deed
{
    const double WINDOW = 210, MOMENT = 2;

    internal static bool Dark(World world) => world.Clock.Minute is >= 19.75 * 60 or < 5 * 60;

    /// <summary>Nobody else is there to see, of any age: not in the house, or not in sight of either of them out of doors.</summary>
    static bool Alone(World world, Agent who, Agent target)
    {
        var place = Trail.PlaceOf(target);
        var indoors = Layout.InsideClosedHouse(target.X, target.Z) != null;
        if (indoors && Family.InfantsAt(world, target.HouseholdId).Any()) return false;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || other.Id == target.Id) continue;
            if (indoors ? Trail.PlaceOf(other) == place : Sight.Between(other, target, 13) || Sight.Between(other, who, 13)) return false;
        }
        return true;
    }

    /// <summary>By the minute, once everything is ready: wait for the hour, go to them, and wait to be alone with them.</summary>
    internal static void Hour(World world, Plan plan, Agent who, Agent target, double now)
    {
        var state = Crime.StateOf(world);
        var way = Way.Of(plan.Way) ?? Way.All[0];
        if (plan.Errand == null)
        {
            var minute = world.Clock.Minute;
            if (now < plan.Next || plan.Hour is not double hour || minute < hour || minute > hour + 30) return;
            plan.Errand = new PlanErrand { For = "deed", Until = now + WINDOW };
            plan.Seen.Clear();
            if (who.Role == "player") Actions.Notify(world, $"{Life.First(who)} sets out. It is tonight, unless you let it go");
        }
        var errand = plan.Errand;
        Plots.OnFoot(who, errand, now);
        if (now > errand.Until)
        {
            Later(world, plan, way, now, errand.Why);
            return;
        }
        Watch(world, plan, who, target, now);
        if (Math.Floor(now) % 3 == 0) Others(world, plan, who, target, now);
        var home = Trail.PlaceOf(target) == target.HomeChunkId && Layout.InsideClosedHouse(target.X, target.Z) != null;
        var there = plan.Place == "out" ? Trail.Outdoors(target.X, target.Z) && (Sight.Gap(who, target) > 4 || Trail.Outdoors(who.X, who.Z)) && Dark(world) : home;
        var them = Life.First(target);
        // (What stood in the way last is what they will say of the evening.)
        errand.Why = !there ? plan.Place == "out" ? $"{them} was never out alone in the dark" : $"{them} was not at home" : SocialModel.PostureOf(target) == "sleep" ? $"{them} had gone to bed" : errand.Why;
        if (!there || SocialModel.PostureOf(target) == "sleep" || !Danger.MayStrike(world, state, plan, target, now)) return;
        (errand.X, errand.Z, errand.Story, errand.Place) = (target.X, target.Z, target.Story ?? 0, Trail.PlaceOf(target));
        var gap = Sight.Gap(who, target);
        if (plan.Place != "out" && who.HouseholdId != target.HouseholdId && Danger.Locked(world, target.HouseholdId) && gap < 14)
        {
            Danger.Give(world, plan, "door", "Somebody tried the door tonight, and went away again", null);
            plan.Doubt += who.Role == "player" ? 0 : 14;
            Later(world, plan, way, now, $"{them} keeps the door locked");
            return;
        }
        if (gap > 2.4 || Math.Abs((who.Story ?? 0) - (target.Story ?? 0)) > 0.4 || Sight.Blocked(who.X, who.Z, target.X, target.Z, target.Story ?? 0))
        {
            Plots.Go(world, who, errand, now);
            return;
        }
        if (!Alone(world, who, target)) { errand.Why = $"{them} was not alone for a minute"; return; }
        // It happens now.
        (plan.State, plan.MomentUntil, plan.Errand) = ("moment", now + MOMENT, null);
        foreach (var agent in new[] { who, target })
        {
            if (agent.Role == "player" && agent == target) { Actions.Notify(world, $"{Life.First(who)} is here. Get away!"); continue; }
            if (SocialModel.GroupOf(world, agent.Id) != null) Actions.LeaveTalk(world, agent);
            Actions.StopAction(world, agent);
        }
    }

    internal static void CalledOff(World world, Plan plan, double now) => Later(world, plan, Way.Of(plan.Way) ?? Way.All[0], now);

    /// <summary>Not tonight.</summary>
    static void Later(World world, Plan plan, Way way, double now, string? why = null)
    {
        plan.Errand = null;
        plan.Postponed += 1;
        if (Crime.Find(world, plan.Who)?.Role != "player") plan.Doubt = Math.Min(100, plan.Doubt + 4);
        plan.Next = (Math.Floor(now / 1440) + 1) * 1440;
        if (Crime.Find(world, plan.Who) is not { } who) return;
        if (who.Role == "player") Actions.Notify(world, $"Not tonight. {why ?? "There was no right moment"}");
        // They are never out alone after dark: it has to be another way.
        else if (plan.Postponed is 2 or 5 && plan.Place == "home") (plan.Way, plan.Place, plan.Hour) = ("dark", "out", 19 * 60 + 45);
        else if (plan.Postponed is 2 or 5 && plan.Place == "out" && !(world.Agents.Exists((other) => other.HouseholdId == Crime.Find(world, plan.Target)?.HouseholdId && !Grown.Is(other)) || Family.InfantsAt(world, Crime.Find(world, plan.Target)?.HouseholdId ?? "").Any()))
            (plan.Way, plan.Place, plan.Hour) = ("stairs", "home", 20 * 60);
    }

    /// <summary>Who truly sees them on the way there, or away. Every other minute is enough.</summary>
    static void Watch(World world, Plan plan, Agent who, Agent target, double now)
    {
        if (plan.Errand?.Sent is not > 0) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || other.Id == target.Id || !Grown.Is(other) || !Sight.Sees(other, who, Dark(world) ? 7 : Sight.RANGE)) continue;
            var seen = plan.Seen.Find((row) => row.Who == other.Id && row.Of == null);
            // (The last they saw of them is what they remember.)
            if (seen == null) plan.Seen.Add(seen = new Sighting { Who = other.Id });
            (seen.Place, seen.X, seen.Z, seen.Story, seen.At, seen.Dark) = (Trail.PlaceOf(who), who.X, who.Z, who.Story ?? 0, now, Dark(world) && Sight.Gap(other, who) > 3 ? true : null);
        }
    }

    /// <summary>Minutes after it in which whoever is about is remembered.</summary>
    internal const double AFTER = 25;

    /// <summary>
    /// Somebody who truly sees them now, and is not the one it is done to. The one who does it is out there with eyes of their own, and tells of it like
    /// anybody else: were it never them, whoever tells of something would be cleared by it.
    /// </summary>
    internal static Agent? Witness(World world, Agent other, string? who, string? target, string of) =>
        world.Agents.Where((witness) => witness.Id != other.Id && witness.Id != target && Grown.Is(witness) && Sight.Sees(witness, other, Dark(world) ? 7 : Sight.RANGE))
            
            // (Of all who have seen it one is asked about it here. The others get round to telling of the one who did it as well, and so have twice the cause to speak.)
            .OrderBy((witness) => Life.Hash(world, of + other.Id, witness.Id) * (witness.Id == who ? 0.35 : 1)).FirstOrDefault();

    /// <summary>Whoever else is out this evening and is seen by somebody: the lane has more people in it than the two. Once for each quarter of an hour.</summary>
    static void Others(World world, Plan plan, Agent who, Agent target, double now)
    {
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || other.Id == target.Id || !Grown.Is(other) || !Trail.Outdoors(other.X, other.Z)) continue;
            if (Witness(world, other, who.Id, target.Id, plan.Id) is not { } saw) continue;
            var seen = plan.Seen.Find((row) => row.Of == other.Id && Math.Floor(row.At / 15) == Math.Floor(now / 15));
            if (seen == null) plan.Seen.Add(seen = new Sighting { Of = other.Id });
            (seen.Who, seen.Place, seen.X, seen.Z, seen.At) = (saw.Id, Trail.PlaceOf(other), other.X, other.Z, now);
        }
    }

    internal static void Moment(World world, Plan plan, Agent who, Agent target, double now)
    {
        if (now < plan.MomentUntil) return;
        var way = Way.Of(plan.Way) ?? Way.All[0];
        plan.MomentUntil = null;
        // Once more, now: these rules know no "it had already begun".
        if (Plots.Forbidden(world, plan, who, target) is { } never) { Plots.End(world, plan, "passed", never); return; }
        double Dice(string what) => Life.Hash(world, plan.Id, what);
        var played = who.Role == "player";
        var temper = Brooding.Temper(who, plan.Kind);
        // At the last: can they?
        if (Dice("heart") < (played ? plan.Doubt / 600 : 0.12 + plan.Doubt / 220 + (1 - temper) * 0.3))
        {
            Life.Remember(world, who, "dark_heart", $"I stood there, and could not do it", null, 0.2, 60);
            Plots.End(world, plan, "heart");
            return;
        }
        var warned = Danger.SignsOf(world, target.Id).Any((sign) => sign.PlanId == plan.Id);
        var odds = way.Odds + Plots.Care(world, plan) * 0.2 + (played ? 0.12 : 0) - (warned ? 0.18 : 0) - (Skills.Level(target, "fitness") - Skills.Level(who, "fitness")) * 0.03;
        var away = Sight.Gap(who, target) > 5;
        var dead = !away && Dice("odds") < Math.Clamp(odds, 0.05, 0.9);
        // What they saw goes by what there was to see: a face in a lit room, a voice they know in the dark, or a shape.
        var known = SocialModel.Feelings(world, target.Id, who.Id).Familiarity;
        var knew = !dead && Dice("knew") < (way.Id switch { "dark" => known >= 40 ? 0.6 : 0.15, "cup" => 0.75, _ => 0.88 });
        var state = Crime.StateOf(world);
        foreach (var old in state.Cases) if (old.Kind == "threat" && old.PlanId == plan.Id && old.State is "open" or "cold") (old.State, old.Closed) = ("closed", now);
        // (Where they lie, there is room to lie: not half through a wall.)
        if (dead) (target.X, target.Z) = Room(target.X, target.Z, target.Story ?? 0);
        var item = Crime.Happened(world, dead ? "killing" : "attempt", Trail.PlaceOf(target), target.X, target.Z, target.Story ?? 0, target.Id, who.Id);
        (item.PlanId, item.Alibi, item.Stays) = (plan.Id, Plots.Done(plan, "alibi") ? plan.Alibi : null, Trail.Around(state, now));
        // Cold ones feel nothing. The others will carry it.
        var cold = Needs.TraitAxis(who.Traits.Sociability, 0.5) < 0.4 && (Disposition.Has(who, "loner") || Disposition.Has(who, "grudge-holder"));
        item.Guilt = cold ? null : Math.Round((dead ? 55 : 30) + (1 - temper) * 40);
        plan.CaseId = item.Id;
        Traces.Deed(world, plan, item, who, target, way, dead, knew, now);
        plan.End = dead ? "killing" : "attempt";
        plan.State = "away";
        // (It has happened: there is nothing left to be warned of.)
        state.Signs.RemoveAll((sign) => sign.PlanId == plan.Id);
        // On to where they mean to have been.
        var place = item.Alibi ?? who.HomeChunkId;
        var step = Layout.ChunkById(place)?.Kind == "house" ? Households.DoorStep(place) : new Spot(25, 4.2);
        plan.Errand = new PlanErrand { For = "away", Place = place, X = step?.X ?? who.X, Z = step?.Z ?? who.Z, Need = place == who.HomeChunkId ? 1 : 20, Until = now + 150 };
        Life.Remember(world, who, "dark_did", dead ? $"What I did to {Life.First(target)}" : $"I went for {Life.First(target)}, and it came to nothing", null, item.Guilt == null ? -0.1 : -0.8, 80, 0.002);
        if (played) Actions.Notify(world, dead ? $"It is done. {Life.First(target)} is dead, and nobody knows it yet" : $"{Life.First(target)} got away, and {(knew ? $"knows that it was {Life.First(who)}" : "may not know who it was")}");
        if (dead) Aftermath.Killed(world, state, item, target, now);
        else Aftermath.Escaped(world, item, who, target, knew, now);
    }

    /// <summary>
    /// The nearest place within a step or two where somebody can lie, as the view draws it (two metres by one and a half, a little turned),
    /// with no wall across it; where they stood, if there is none.
    /// </summary>
    internal static (double X, double Z) Room(double x, double z, double story)
    {
        bool Clear(double cx, double cz)
        {
            if (Grid.BodyBlocked(cx, cz, Grid.BODY_RADIUS, story) || Sight.Blocked(x, z, cx, cz, story)) return false;
            foreach (var (u, v) in new[] { (1.0, 0.7), (1.0, -0.7), (-1.0, 0.7), (-1.0, -0.7), (1.0, 0.0), (-1.0, 0.0) })
                if (Sight.Blocked(cx, cz, cx + u * 0.96 - v * 0.28, cz + u * 0.28 + v * 0.96, story)) return false;
            return true;
        }
        // (Nothing stands in it either: a cover does not go through an oven or a table.)
        bool Bare(double cx, double cz)
        {
            for (var u = -4; u <= 4; u++)
                for (var v = -2; v <= 2; v++)
                    if (Grid.BodyBlocked(cx + u * 0.25 * 0.96 - v * 0.24 * 0.28, cz + u * 0.25 * 0.28 + v * 0.24 * 0.96, 0.04, story)) return false;
            return true;
        }
        foreach (var bare in new[] { true, false })
            for (var ring = 0; ring <= (bare ? 9 : 6); ring++)
                for (var turn = 0; turn < (ring == 0 ? 1 : 12); turn++)
                {
                    var (cx, cz) = (x + Math.Cos(turn * Math.PI / 6) * ring * 0.3, z + Math.Sin(turn * Math.PI / 6) * ring * 0.3);
                    if (Clear(cx, cz) && (!bare || Bare(cx, cz))) return (cx, cz);
                }
        return (x, z);
    }

    /// <summary>Getting away. Whoever sees them now remembers that as well.</summary>
    internal static void Away(World world, Plan plan, Agent who, double now)
    {
        var item = Crime.CaseOf(world, plan.CaseId);
        if (plan.Errand is not { } errand || item == null || now > errand.Until || errand.Stood >= errand.Need)
        {
            if (item != null && plan.Errand != null) Traces.CameIn(world, plan, item, who, now);
            Plots.End(world, plan, plan.End ?? "attempt");
            return;
        }
        if (now - item.At < AFTER)
            foreach (var other in world.Agents)
                if (other.Id != who.Id && other.Id != item.Victim && Grown.Is(other) && Sight.Sees(other, who, Dark(world) ? 7 : Sight.RANGE))
                    Traces.Seen(world, item, plan, new Sighting { Who = other.Id, Place = Trail.PlaceOf(who), X = who.X, Z = who.Z, Story = who.Story ?? 0, At = now, Dark = Dark(world) && Sight.Gap(other, who) > 3 ? true : null });
        if (Math.Abs(who.X - errand.X) + Math.Abs(who.Z - errand.Z) < 3) errand.Stood += 1;
        else Plots.Go(world, who, errand, now);
    }
}
