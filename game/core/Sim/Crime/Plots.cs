using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The path: a dark thought, then a few things to do on different days, each of them something the person really goes and
/// does on the lane. It can fail, be put off, be seen, leave a trace, or be let go. Friends who notice talk to them, and most
/// plans end there. The same rules serve the player's person and a resident; the player chooses, a resident follows their
/// nature. (The card the player reads is in <see cref="PlotCards"/>, the last hour in <see cref="Deed"/>.)
/// </summary>
public static class Plots
{
    public static readonly string[] STEPS = { "habits", "way", "thing", "alibi" };
    /// <summary>Tries that may go wrong, and hours that may be put off, before a resident gives it up.</summary>
    const double TRIES = 4, POSTPONED = 8;
    /// <summary>Days of quiet on the lane after a plan of a resident's has ended: longer when it came to something.</summary>
    const double CALM_AFTER = 8, CALM_AFTER_DEED = 24;

    static readonly string[] OVER = { "passed", "talked", "failed", "heart", "warned", "attempt", "killing" };
    internal static bool Ended(string? how) => how != null && Array.IndexOf(OVER, how) >= 0;

    public static Plan? PlanOf(World world, string? who) => who == null ? null : world.Life?.Crime?.Plans.Find((plan) => plan.Who == who && plan.State != "over");

    internal static bool Active(CrimeState state) => state.Plans.Exists((plan) => plan.State != "over");

    // ---- who, and against whom

    /// <summary>
    /// Can there be a plan by this one against that one at all? The reason why not, or null. No child, ever, on either side; and
    /// nobody who is all some child has.
    /// </summary>
    public static string? MayBegin(World world, Agent who, Agent target)
    {
        if (Crime.DarkOf(world) == "off" || world.LifeOff) return "Not here";
        if (Crime.DarkOf(world) == "mine" && who.Role != "player") return "Not unless the player begins it";
        if (who.Id == target.Id || !Grown.Is(who) || !Grown.Is(target)) return "No";
        if (Law.Kept(world, who.Id) || Law.Kept(world, target.Id)) return "Not now";
        if (PlanOf(world, who.Id) != null) return "One dark thought at a time";
        if (OnlyCarer(world, target)) return $"There is a child who has only {Life.First(target)}";
        if (Brooding.Temper(who, Brooding.Level(world, who, target.Id).Why?.Kind ?? "feud") <= 0.3) return $"{Life.First(who)} does not have it in them";
        return Brooding.HeatOf(world, who, target.Id) >= Brooding.DARK ? null : $"{Life.First(who)} has no such thoughts about {Life.First(target)}";
    }

    /// <summary>
    /// What may never happen, whatever has gone before: asked when a plan is begun, every minute it runs, and once more at the instant
    /// of the deed. The reason why not, or null. (The setting may have been changed since, or a child come to the house.)
    /// </summary>
    internal static string? Forbidden(World world, Plan plan, Agent who, Agent target)
    {
        var dark = Crime.DarkOf(world);
        if (dark == "off" || world.LifeOff || dark == "mine" && who.Role != "player") return "It is not that sort of story any more";
        if (!Grown.Is(who) || !Grown.Is(target)) return "Not with a child in it";
        if (Law.Kept(world, who.Id) || Law.Kept(world, target.Id)) return $"{(Law.Kept(world, who.Id) ? Life.First(who) : Life.First(target))} is locked in";
        if (OnlyCarer(world, target)) return $"There is a child now who has only {Life.First(target)}";
        if (plan.Place == "home" && (world.Agents.Exists((other) => other.HouseholdId == target.HouseholdId && !Grown.Is(other)) || Family.InfantsAt(world, target.HouseholdId).Any())) return $"There is a child in {Life.First(target)}'s house now";
        return null;
    }

    /// <summary>The only grown-up some child or little one lives with.</summary>
    internal static bool OnlyCarer(World world, Agent agent) =>
        (Family.InfantsAt(world, agent.HouseholdId).Any() || world.Agents.Exists((other) => other.HouseholdId == agent.HouseholdId && !Grown.Is(other)))
        && !Family.GrownAt(world, agent.HouseholdId).Exists((other) => other.Id != agent.Id);

    /// <summary>"Think dark thoughts". Returns the plan, or why there is none.</summary>
    public static (Plan? Plan, string? Refused) Begin(World world, Agent who, Agent target)
    {
        if (MayBegin(world, who, target) is { } why) return (null, why);
        var state = Crime.StateOf(world);
        var now = Life.Now(world);
        if (Brooding.GrudgeOf(world, who.Id, target.Id) is not { } grudge)
        {
            var (level, wrong) = Brooding.Level(world, who, target.Id);
            state.Grudges.Add(grudge = new Grudge { Who = who.Id, Target = target.Id, Since = now, Eased = now, Heat = Math.Min(100, level), Kind = wrong?.Kind ?? "", Text = wrong?.Text ?? "", MemoryId = wrong?.MemoryId });
        }
        var plan = new Plan { Id = Crime.PlanId(world), Who = who.Id, Target = target.Id, Kind = grudge.Kind, Text = grudge.Text, Since = now, Next = now + 600, Steps = STEPS.Select((id) => new PlanStep { Id = id }).ToList() };
        state.Plans.Add(plan);
        if (state.Plans.Count > 24) state.Plans.Remove(state.Plans.FirstOrDefault((old) => old.State == "over" && old.CaseId == null) ?? state.Plans.First((old) => old.State == "over"));
        Life.AddMoodlet(world, who, "dark:thoughts", $"Dark thoughts about {Life.First(target)}", -5, "tense", 1440);
        return (plan, null);
    }

    /// <summary>Let it go, whoever or whatever brought it about.</summary>
    internal static void End(World world, Plan plan, string how, string? because = null)
    {
        var state = Crime.StateOf(world);
        (plan.State, plan.End, plan.Errand, plan.MomentUntil, plan.Because) = ("over", how, null, null, because);
        var deed = how is "attempt" or "killing";
        if (Crime.Find(world, plan.Who) is not { } who) return;
        if (who.Role != "player" || deed) state.Calm = Math.Max(state.Calm, Life.Now(world) + (deed ? CALM_AFTER_DEED : CALM_AFTER) * 1440);
        // (It has happened, and the one it was meant for knows it: nothing is left to be warned of.)
        if (deed) { state.Signs.RemoveAll((sign) => sign.PlanId == plan.Id); return; }
        who.Life?.Moodlets.RemoveAll((moodlet) => moodlet.Id == "dark:thoughts");
        if (Brooding.GrudgeOf(world, plan.Who, plan.Target) is { } grudge) grudge.Heat *= how is "talked" or "heart" ? 0.35 : 0.6;
        // (Nothing of it came to anything: those who wondered stop wondering, and the signs lead nowhere.)
        Swept(state, plan);
        var relief = how switch { "talked" => "Glad somebody talked to me", "heart" => "I could not do it, and I am glad", "warned" => "The police had a word", "failed" => "It was never going to work", _ => "It has let go of me" };
        if (because != null && who.Role == "player") Actions.Notify(world, $"The plan is off. {because}");
        Life.AddMoodlet(world, who, "dark:relief", relief, how == "warned" ? -4 : 5, how == "warned" ? "tense" : "content", 1440);
        if (who.Role == "player" && because == null) Actions.Notify(world, "The plan is off. " + how switch
        {
            "talked" => $"{Life.First(who)} has been talked out of it",
            "heart" => $"{Life.First(who)} stood there, and could not do it",
            "warned" => $"The police have been to see {Life.First(who)} about it",
            _ => $"{Life.First(who)} has let go of it",
        });
    }

    /// <summary>However it ended: what was bought or written for it, and what others noticed, is of no case and never will be.</summary>
    internal static void Swept(CrimeState state, Plan plan)
    {
        state.Signs.RemoveAll((sign) => sign.PlanId == plan.Id);
        state.Clues.RemoveAll((clue) => clue.PlanId == plan.Id && clue.CaseId == "");
    }

    /// <summary>The player thinks better of it.</summary>
    public static bool Drop(World world, Agent who)
    {
        if (PlanOf(world, who.Id) is not { State: "planning" or "ready" } plan) return false;
        End(world, plan, "passed", $"{Life.First(who)} has thought better of it");
        return true;
    }

    /// <summary>All is ready, and the player would rather not wait for the hour. Null: on the way; else why not.</summary>
    public static string? Now(World world, Agent who)
    {
        if (PlanOf(world, who.Id) is not { State: "ready" } plan || who.Role != "player") return "It is not all ready";
        if (plan.Errand != null) return "On the way already";
        if (plan.Place == "out" && !Deed.Dark(world)) return "It wants the dark";
        if (!Free(world, who)) return "Not in the middle of something else";
        plan.Errand = new PlanErrand { For = "deed", Until = Life.Now(world) + 240 };
        plan.Next = Life.Now(world);
        plan.Seen.Clear();
        return null;
    }

    /// <summary>Not like that after all: the way is chosen anew, and what it takes with it.</summary>
    public static bool Rethink(World world, Agent who)
    {
        if (PlanOf(world, who.Id) is not { State: "planning" or "ready", Errand: null, Way: not null } plan || who.Role != "player") return false;
        (plan.Way, plan.Place, plan.Hour, plan.State) = (null, null, null, "planning");
        foreach (var step in plan.Steps) if (step.Id is "way" or "thing") (step.State, step.At) = ("todo", null);
        return true;
    }

    // ---- the steps

    public static string StepName(string id) => id switch { "habits" => "Learn their habits", "way" => "Choose a way, a place and an hour", "thing" => "Get what it takes", _ => "Have somewhere to have been" };

    internal static bool Done(Plan plan, string id) => plan.Steps.Exists((step) => step.Id == id && step.State == "done");

    /// <summary>How well it is thought through, 0..1: what has been done, and whether this is somebody who thinks things through.</summary>
    internal static double Care(World world, Plan plan)
    {
        var who = Crime.Find(world, plan.Who);
        var care = plan.Steps.Count((step) => step.State == "done") * 0.17 + Needs.TraitAxis(who?.Traits.Diligence ?? 0.5, 0.5) * 0.3;
        return Math.Clamp(who != null && Disposition.Has(who, "hot-headed") ? care - 0.12 : care, 0, 1);
    }

    /// <summary>Where a step is done, for how long, and whether it can be done now; null when there is nowhere.</summary>
    static PlanErrand? ErrandFor(World world, Plan plan, Agent who, string step)
    {
        var now = Life.Now(world);
        PlanErrand At(string place, double x, double z, double need, double story = 0) => new() { For = step, Place = place, X = x, Z = z, Story = story, Need = need, Until = now + 210 };
        switch (step)
        {
            case "habits":
            {
                // Across the way from where they live, for as long as it takes to see who comes and goes.
                if (Crime.Find(world, plan.Target) is not { } target || Households.DoorStep(target.HomeChunkId) is not { } door) return null;
                var over = door.Z > -6 ? -4.6 : -8.2;
                return At("cinder-street", door.X + 3, over, 25);
            }
            case "way":
                return At(who.HomeChunkId, who.X, who.Z, 12, who.Story ?? 0);
            case "thing":
            {
                if (Way.Of(plan.Way) is not { Thing: not null, Own: false }) return null;
                var site = Workplaces.WorkSiteById("ellison-stall")!;
                return At(site.Id, site.DoorX, site.OutsideZ, 6);
            }
            default:
            {
                // Somewhere there are people who would say so: a friend's, or the Green.
                var place = plan.Alibi ?? AlibiFor(world, plan, who);
                plan.Alibi = place;
                if (Households.DoorStep(place) is { } step2 && Layout.ChunkById(place)?.Kind == "house") return At(place, step2.X, step2.Z, 8);
                return At("cinder-green", 25, 4.2, 8);
            }
        }
    }

    internal static string AlibiFor(World world, Plan plan, Agent who)
    {
        var friend = world.Agents.Where((other) => other.Id != plan.Target && other.HouseholdId != who.HouseholdId && Grown.Is(other) && Crime.Find(world, plan.Target)?.HouseholdId != other.HouseholdId)
            .Select((other) => (other, How: Family.Fondness(world, who, other.Id))).Where((row) => row.How >= 40).OrderByDescending((row) => row.How).ThenBy((row) => row.other.Id, StringComparer.Ordinal).FirstOrDefault().other;
        return friend?.HomeChunkId ?? "cinder-green";
    }

    /// <summary>Can this be begun now? The reason why not, or null.</summary>
    internal static string? MayStep(World world, Plan plan, Agent who, string step)
    {
        if (plan.State != "planning" || plan.Errand != null) return "One thing at a time";
        if (plan.Steps.Find((row) => row.Id == step) is not { State: "todo" }) return "That is done";
        if (Life.Now(world) < plan.Next) return $"Enough for now. Not before {Time.FormatClock(plan.Next % 1440)}{(Math.Floor(plan.Next / 1440) > world.Clock.Day ? " tomorrow" : "")}";
        if (step == "thing")
        {
            if (Way.Of(plan.Way) is not { } way) return "Choose a way first";
            if (way.Thing == null || way.Own) return "There is nothing to get";
            if (!Calendar.PlaceOpen("ellison-stall", world.Clock.Day, world.Clock.Minute)) return "The stall is shut";
            if (Life.PurseOf(world, who) < PRICE) return "There is not enough in the purse";
        }
        if (step == "way" && Trail.PlaceOf(who) != who.HomeChunkId) return "Go home first: nobody looks over your shoulder there";
        if (step == "alibi" && !(world.Clock.Minute is >= 9 * 60 and < 21 * 60)) return "Between nine and nine, when people are about";
        return null;
    }

    public const double PRICE = 4;

    /// <summary>Set out to do a step. For "way" the player says which way and where; a resident goes by nature.</summary>
    internal static string? Start(World world, Plan plan, string step, string? choice = null)
    {
        if (Crime.Find(world, plan.Who) is not { } who) return "They are not here";
        if (MayStep(world, plan, who, step) is { } why) return why;
        if (step == "way")
        {
            var target = Crime.Find(world, plan.Target);
            var way = Way.Of(choice) ?? (who.Role != "player" && target != null ? Way.For(world, who, target, plan) : null);
            if (way == null) return "Which way?";
            (plan.Way, plan.Place) = (way.Id, way.Places[0]);
            plan.Hour = way.Places[0] == "out" ? 19 * 60 + 45 : 19 * 60 + 15 + Math.Floor(Life.Hash(world, plan.Id, "hour") * 75);
            // Nothing to get: that is one thing less to do, and one less to be seen at.
            if (way.Thing == null || way.Own) plan.Steps.Find((row) => row.Id == "thing")!.State = "done";
            else if (plan.Steps.Find((row) => row.Id == "thing") is { State: "done", At: null } got) got.State = "todo";
        }
        if (ErrandFor(world, plan, who, step) is not { } errand) return "There is nowhere to do that";
        plan.Errand = errand;
        plan.Steps.Find((row) => row.Id == step)!.State = "doing";
        Go(world, who, errand, Life.Now(world));
        return null;
    }

    /// <summary>The player's person walks in real time whatever the pace of the day: as long as they are on their way, it is not too late.</summary>
    internal static void OnFoot(Agent who, PlanErrand errand, double now)
    {
        if (who.Role == "player" && errand.Sent > 0 && now - errand.Sent < 900 && Channels.RunningActivities(who).Exists((action) => action.Type == "go")) errand.Until = Math.Max(errand.Until, now + 60);
    }

    /// <summary>
    /// The player's person is on the way to something of this that was asked for (a step, an errand after it, somebody in jail): that trip
    /// keeps up with the clock at every pace, as the way to work does. Any other walk of theirs does not.
    /// </summary>
    internal static bool Booked(World world, Agent agent)
    {
        if (world.Life?.Crime is not { } state || agent.Role != "player" || agent.Action is not { Type: "go", Waypoints: { Count: > 0 } way }) return false;
        bool To(double x, double z) => Math.Abs(way[^1].X - x) + Math.Abs(way[^1].Z - z) < 3;
        foreach (var plan in state.Plans) if (plan.Who == agent.Id && plan.Errand is { Sent: > 0 } step && To(step.X, step.Z)) return true;
        foreach (var item in state.Cases) if (item.Doer == agent.Id && item.Errand is { Sent: > 0 } errand && To(errand.X, errand.Z)) return true;
        foreach (var row in state.Custody) if (row.Visitor is { Sent: > 0 } visit && visit.Who == agent.Id && way[^1].X > 74 && way[^1].Z < -13) return true;
        return false;
    }

    internal static bool There(Agent who, PlanErrand errand) =>
        Math.Abs((who.Story ?? 0) - errand.Story) < 0.5 && Math.Abs(who.X - errand.X) + Math.Abs(who.Z - errand.Z) < 2.6 && Channels.LiveTalk(who) == null;

    /// <summary>Not at work, on a ride, in a talk, at a meal, washing or asleep, nor in need of any of it.</summary>
    internal static bool Free(World world, Agent who)
    {
        if (who.Needs.Hunger < 28 || who.Needs.Energy < 24 || SocialModel.GroupOf(world, who.Id) != null) return false;
        foreach (var action in Channels.RunningActivities(who))
            if (action.Type is "shift" or "ride" or "talk" or "linger" || action.Next?.Type is "shift" or "ride" or "board" or "arrive" || action.Type == "use" && (action.Verb is "sleep" or "eat" || action.Clip is "wash" or "bathe" or "soak" or "toilet" or "cook")) return false;
        if (Minding(world, who)) return false;
        return true;
    }

    // (A little one, or a child's bedtime, comes before any of this.)
    static bool Minding(World world, Agent who) => who.Life?.Tend is double until && until > Life.Now(world) || who.Life?.Carry == "baby";

    internal static void Go(World world, Agent who, PlanErrand errand, double now)
    {
        if (There(who, errand) || now - errand.Sent < 4 || !Free(world, who)) return;
        if (Actions.Sent(who) && errand.For != "deed") return;
        // (The player's person is sent once, and is then the player's again.)
        if (who.Role == "player" && errand.Sent > 0 && errand.For != "deed") return;
        errand.Sent = now;
        if (who.Role != "player" && who.Action != null) Actions.StopAction(world, who);
        Actions.QueueWalk(world, who, errand.X, errand.Z, errand.Story);
    }

    /// <summary>Out on this now: nothing they might fancy comes first (<see cref="SimLoop"/>); a real need does.</summary>
    internal static bool Holds(World world, Agent agent)
    {
        if (world.Life?.Crime is not { } state) return false;
        if (state.Custody.Count > 0 && (Law.Kept(world, agent.Id) || Jail.Holds(world, agent) || Hearings.Holds(state, agent, Life.Now(world)))) return true;
        if (After.Holds(world, state, agent)) return true;
        foreach (var plan in state.Plans)
        {
            if (plan.State == "moment" && (plan.Who == agent.Id || plan.Target == agent.Id)) return true;
            // (The player's person waits where they were sent, and goes when the player says so.)
            if (agent.Role == "player" && plan.Errand is { } here && !There(agent, here)) continue;
            if (plan.Who == agent.Id && plan.Errand is { Sent: > 0 } && agent.Needs.Hunger >= 18 && agent.Needs.Energy >= 14) return true;
        }
        return false;
    }

    // ---- by the minute, while there is a plan

    internal static void Minute(World world, CrimeState state, double now)
    {
        foreach (var plan in state.Plans.ToList())
        {
            if (plan.State == "over") continue;
            var (who, target) = (Crime.Find(world, plan.Who), Crime.Find(world, plan.Target));
            if (who == null || Law.Kept(world, plan.Who)) { (plan.State, plan.End, plan.Errand) = ("over", plan.End ?? "failed", null); Swept(state, plan); continue; }
            if (plan.State == "away") { Deed.Away(world, plan, who, now); continue; }
            if (target == null) { End(world, plan, "passed", $"{Family.NameOf(world, plan.Target)} is not on the lane any more"); continue; }
            if (Forbidden(world, plan, who, target) is { } why)
            {
                // (Another way would still do, where only the house is out of the question.)
                if (plan.Place == "home" && plan.State != "moment" && why.EndsWith("house now", StringComparison.Ordinal)) Elsewhere(world, plan, who, why);
                else End(world, plan, "passed", why);
                continue;
            }
            if (plan.State == "moment") { Deed.Moment(world, plan, who, target, now); continue; }
            if (plan.State == "ready") { Deed.Hour(world, plan, who, target, now); continue; }
            if (plan.Errand is not { } errand) continue;
            OnFoot(who, errand, now);
            if (now > errand.Until) { Wrong(world, plan, who, now); continue; }
            if (!There(who, errand)) { Go(world, who, errand, now); continue; }
            errand.Stood += 1;
            Eyes(world, plan, who, errand, now);
            if (errand.Stood < errand.Need) continue;
            Finish(world, plan, who, errand, now);
        }
    }

    /// <summary>Not at their house, then: out of doors, after dark. The player chooses again.</summary>
    static void Elsewhere(World world, Plan plan, Agent who, string why)
    {
        (plan.Errand, plan.MomentUntil) = (null, null);
        if (who.Role != "player") { (plan.Way, plan.Place, plan.Hour) = ("dark", "out", 19 * 60 + 45); return; }
        (plan.Way, plan.Place, plan.Hour, plan.State) = (null, null, null, "planning");
        foreach (var step in plan.Steps) if (step.Id is "way" or "thing") (step.State, step.At) = ("todo", null);
        Actions.Notify(world, $"{why}. It has to be another way");
    }

    /// <summary>It came to nothing today.</summary>
    static void Wrong(World world, Plan plan, Agent who, double now)
    {
        plan.Steps.Find((row) => row.Id == plan.Errand!.For)!.State = "todo";
        plan.Errand = null;
        plan.Tries += 1;
        plan.Doubt += 8;
        plan.Next = Tomorrow(now);
        if (who.Role == "player") Actions.Notify(world, "Nothing came of it today");
        else if (plan.Tries >= TRIES) End(world, plan, "failed");
    }

    /// <summary>
    /// Somebody of the house has asked them to stop, and they have: then it does not go on by itself a few minutes later either, which nobody else's
    /// walk would. A step is for another day, the evening is not this one, and on the way home they are on their own.
    /// </summary>
    public static void Stopped(World world, Agent who)
    {
        if (who.Role == "player" || world.Life?.Crime is not { } state) return;
        var now = Life.Now(world);
        foreach (var plan in state.Plans.ToList())
        {
            if (plan.Who != who.Id || plan.Errand is not { Sent: > 0 } errand) continue;
            if (plan.State == "away") plan.Errand = null;
            else if (errand.For == "deed") Deed.CalledOff(world, plan, now);
            else if (plan.State != "over") Wrong(world, plan, who, now);
        }
    }

    static double Tomorrow(double now) => (Math.Floor(now / 1440) + 1) * 1440 + 8 * 60;

    static void Finish(World world, Plan plan, Agent who, PlanErrand errand, double now)
    {
        var step = plan.Steps.Find((row) => row.Id == errand.For)!;
        (step.State, step.At) = ("done", now);
        plan.Errand = null;
        plan.Next = Tomorrow(now);
        if (step.Id == "thing")
        {
            Life.Spend(world, who, PRICE);
            Traces.Bought(world, plan, who, now);
        }
        if (step.Id == "way") Traces.Page(world, plan, who, now);
        if (who.Role == "player") Actions.Notify(world, $"{StepName(step.Id)}: done");
        if (plan.Steps.TrueForAll((row) => row.State == "done"))
        {
            plan.State = "ready";
            plan.Next = Math.Max(plan.Next, Tomorrow(now));
        }
    }

    /// <summary>Who truly sees them at it: a few remember it, the one it is about above all.</summary>
    static void Eyes(World world, Plan plan, Agent who, PlanErrand errand, double now)
    {
        if (errand.For is not ("habits" or "thing") || Math.Floor(errand.Stood) % 4 != 0) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || other.Life == null || !Grown.Is(other) || plan.Notices.Exists((row) => row.Who == other.Id && row.Step == errand.For) || !Sight.Sees(other, who)) continue;
            var target = Crime.Find(world, plan.Target);
            var close = other.Id == plan.Target || other.HouseholdId == target?.HouseholdId;
            // (Somebody standing about is easily overlooked. By those who live there, less so.)
            var chance = (close ? 0.5 : 0.2) + (plan.Doubt + (Brooding.GrudgeOf(world, plan.Who, plan.Target)?.Heat ?? 0)) / 800 - Care(world, plan) * 0.2;
            if (Life.Hash(world, plan.Id + other.Id, errand.For, Math.Floor(now)) > chance) continue;
            plan.Notices.Add(new PlanNotice { Who = other.Id, Step = errand.For, At = now });
            Traces.Noticed(world, plan, who, other, errand.For, now);
            if (close) Danger.Give(world, plan, "watched", errand.For == "habits" ? $"{Life.First(who)} stood across the way for a good while, watching the house" : $"{Life.First(who)} was buying {Way.Of(plan.Way)?.Thing ?? "something"}, and would not say what for", null);
        }
    }

    // ---- by the half hour: residents take the next step, and doubt works

    internal static void HalfHour(World world, CrimeState state, double now)
    {
        var minute = world.Clock.Minute;
        foreach (var plan in state.Plans)
        {
            if (plan.State is not ("planning" or "ready") || Crime.Find(world, plan.Who) is not { } who) continue;
            if (who.Role == "player" || plan.Errand != null || plan.State != "planning" || !Autonomy.Full(who) || minute is < 8.5 * 60 or > 20.5 * 60 || !Free(world, who)) continue;
            // Not with work coming up.
            if (Commute.Today(world, who) is { } job && minute < job.End && job.Start - minute < 170) continue;
            foreach (var step in plan.Steps)
                if (step.State == "todo" && MayStep(world, plan, who, step.Id) == null && Life.Hash(world, plan.Id, step.Id, Math.Floor(now / 30)) < 0.3)
                {
                    Start(world, plan, step.Id);
                    break;
                }
        }
    }

    /// <summary>Four times a day, after motives: what makes them let it go.</summary>
    internal static void Step(World world, CrimeState state, double now)
    {
        foreach (var plan in state.Plans.ToList())
        {
            if (plan.State is not ("planning" or "ready") || Crime.Find(world, plan.Who) is not { } who) continue;
            var heat = Brooding.GrudgeOf(world, plan.Who, plan.Target)?.Heat ?? 0;
            var kind = 1 - Brooding.Temper(who, plan.Kind);
            var before = plan.Doubt;
            plan.Doubt = Math.Clamp(plan.Doubt + kind * 2 + (who.Life!.Mood > 18 ? 1 : 0) + (heat < Brooding.DARK ? 2 : heat > 60 ? -2 : 0), 0, 100);
            // The very one it is meant for has said sorry since the last look.
            if (Brooding.Sorry(who, plan.Target, now - Brooding.EVERY)) (plan.Doubt, plan.Swayed) = (Math.Min(100, plan.Doubt + 45), "they said sorry");
            Friends(world, plan, who, now);
            if (plan.Doubt - before > 1) plan.Swayed ??= plan.Doubt - before >= 5 ? "somebody dear was there to talk to" : "it is not in them";
            if (who.Role == "player")
            {
                // (The player's own to decide. Only when nothing at all is left of it does it go by itself.)
                if (heat < 6) End(world, plan, "passed", $"There is nothing left of it: {Life.First(who)} cannot find the anger any more");
                continue;
            }
            if (plan.Doubt >= 100) End(world, plan, plan.Notices.Exists((row) => row.Talked != null) ? "talked" : "passed", plan.Notices.Exists((row) => row.Talked != null) ? "Friends would not leave them alone with it" : $"The doubt was too much: {plan.Swayed}");
            else if (heat < 22) End(world, plan, "passed", "There was not enough anger left");
            else if (plan.Postponed >= POSTPONED || now - plan.Since > 21 * 1440) End(world, plan, "failed", plan.Postponed >= POSTPONED ? "There was never a moment" : "It took too long");
        }
    }

    /// <summary>
    /// A friend who has seen something goes and talks to them; when they have truly had a good talk since, it works on them.
    /// Somebody who is fond of the one it is meant for tells them instead.
    /// </summary>
    static void Friends(World world, Plan plan, Agent who, double now)
    {
        foreach (var notice in plan.Notices)
        {
            if (Crime.Find(world, notice.Who) is not { Life: not null } other || other.Id == plan.Target) continue;
            var forMe = Family.Fondness(world, other, who.Id);
            if (notice.Told != true && other.Role != "player" && Family.Fondness(world, other, plan.Target) >= Math.Max(24, forMe * 0.8))
            {
                notice.Told = true;
                Danger.Give(world, plan, "warned", $"{Life.First(other)} says to look out for {Life.First(who)}", other.Id);
            }
            if (forMe < 34) continue;
            if (other.Role != "player") Wants.Offer(world, other, "talk", who.Id, $"Ask {Life.First(who)} what is wrong", true);
            // (Once is seldom enough: a friend who keeps at it is.)
            var since = notice.Talked ?? notice.At;
            var talked = who.Memory.Exists((memory) => memory.About == other.Id && memory.Heard == null && memory.Kind is "good_talk" or "confided" or "comforted" or "kind" && memory.Day * 1440 + memory.Minute > since);
            // (One such talk a day from the same friend: it is what they carry home from it that works, not how often it is said.)
            if (!talked || notice.Talked is double before && now - before < 1440) continue;
            notice.Talked = now;
            plan.Doubt = Math.Min(100, plan.Doubt + 12 + forMe * 0.2);
            if (Brooding.GrudgeOf(world, plan.Who, plan.Target) is { } grudge) grudge.Heat = Math.Max(0, grudge.Heat - 3);
            Life.AddMoodlet(world, who, "dark:friend", $"{Life.First(other)} asked what is eating me", 4, "content", 720);
            if (who.Role == "player") Actions.Notify(world, $"{Life.First(other)} has noticed something, and talks to {Life.First(who)} about it");
        }
        // (An open talk with anybody dear does a little, notice or no.)
        if (who.Memory.Exists((memory) => memory.Kind is "confided" or "comforted" && memory.Heard == null && memory.About != plan.Target && now - (memory.Day * 1440 + memory.Minute) < Brooding.EVERY)) plan.Doubt = Math.Min(100, plan.Doubt + 3);
    }

    /// <summary>Once a day, early in the evening: does a resident's grudge turn into a plan? One at a time on the whole lane, with long quiet between.</summary>
    internal static void Turn(World world, CrimeState state, double now)
    {
        if (Crime.DarkOf(world) != "everyone" || now < state.Calm || Active(state) || state.Bodies.Count > 0 || world.Clock.Day < 6) return;
        foreach (var grudge in state.Grudges.OrderByDescending((row) => row.Heat).ThenBy((row) => row.Who, StringComparer.Ordinal).ThenBy((row) => row.Target, StringComparer.Ordinal))
        {
            if (grudge.Heat < Brooding.RESOLVED) return;
            if (Crime.Find(world, grudge.Who) is not { Role: not "player" } who || !Autonomy.Full(who) || Crime.Find(world, grudge.Target) is not { } target) continue;
            // A child of theirs would have to have somewhere to go.
            if (!Law.Minded(world, who) || MayBegin(world, who, target) != null) continue;
            if (Life.Hash(world, who.Id + "|" + target.Id, "turn", Math.Floor(now / 1440)) > 0.4 + (grudge.Heat - Brooding.RESOLVED) / 100) continue;
            Begin(world, who, target);
            return;
        }
    }
}
