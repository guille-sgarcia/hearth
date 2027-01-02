using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>What a resident sets out to do. `Type` says which fields it carries.</summary>
public sealed class Intent
{
    public string Type = "wander";
    public string? ObjectId;
    public string? OfferId;
    public string? WorkplaceId;
    public string? HostHouseholdId;
    public string? PartnerId;
    /// <summary>"event": the happening on the town calendar (Town/Happenings).</summary>
    public string? EventId;

    public static Intent Wander() => new() { Type = "wander" };
    public static Intent Use(string type, string objectId, string? offerId = null) => new() { Type = type, ObjectId = objectId, OfferId = offerId };
}

public readonly record struct ScoredIntent(double Score, Intent Intent);

/// <summary>decisions.ts: local utility choice.</summary>
public static class Decisions
{
    static readonly string[] FOOD = { "fridge", "cupboard" };
    static readonly string[] BED = { "bed" };
    static readonly string[] DESK = { "desk" };

    const double STALE_MINUTES = 150;
    const double STALE_COST = 14;
    const double TIE_BAND = 3;
    public const double VISIT_BASE = 30;
    const double REPEAT_COST = 9;
    const double CHORE_BELOW_DESK = 14;

    static readonly ConditionalWeakTable<Agent, Dictionary<string, double>> RECENT = new();

    public static void NoteUsed(World world, Agent agent, string objectId)
    {
        var map = RecentOf(agent) ?? RECENT.GetValue(agent, (_) => new Dictionary<string, double>());
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        map[objectId] = now;
        // Kept with their life too (what still counts of it), so a loaded game does not forget.
        if (agent.Life != null) agent.Life.Used = map.Where((row) => now - row.Value < STALE_MINUTES).ToDictionary((row) => row.Key, (row) => row.Value);
    }

    /// <summary>What they used lately: this run's own record, or on a world just loaded the one saved with their life.</summary>
    static Dictionary<string, double>? RecentOf(Agent agent)
    {
        if (RECENT.TryGetValue(agent, out var map)) return map;
        return agent.Life?.Used is { } saved ? RECENT.GetValue(agent, (_) => new Dictionary<string, double>(saved)) : null;
    }

    /// <summary>Used (or, by its household, called at) within the last couple of hours.</summary>
    internal static bool Lately(World world, Agent agent, string id) =>
        RecentOf(agent) is { } map && map.TryGetValue(id, out var at) && world.Clock.Day * 1440 + world.Clock.Minute - at < STALE_MINUTES;

    /// <summary>Forget who used what (the TypeScript's module state starts empty in each process).</summary>
    public static void ResetRecent(Agent agent) => RECENT.Remove(agent);

    internal static double Staleness(World world, Agent agent, string objectId)
    {
        if (RecentOf(agent) is not { } map || !map.TryGetValue(objectId, out var at)) return 0;
        var ago = world.Clock.Day * 1440 + world.Clock.Minute - at;
        return ago >= STALE_MINUTES ? 0 : STALE_COST * (1 - ago / STALE_MINUTES);
    }

    static readonly HashSet<string> PUBLIC_SEATS = new() { "seat", "bench", "lounge", "counter", "table" };

    static double Urge(double value) => 100 - value;

    static double Dist(Agent agent, double x, double z) => JsMath.Hypot(agent.X - x, agent.Z - z);

    static bool Free(World world, Agent agent, SimObject obj)
    {
        if (obj.Unreachable == true || ObjectActions.ReservedBy(world, obj.Id, agent.Id)) return false;
        if (obj.Servings != null && obj.Servings <= 0 && agent.Carried?.Kind != "food") return false;
        // (A shut counter turned them away, and they chose it again, all night. The parity world keeps to what the base sim did.)
        return !Rhythm.On(world) || !Actions.CafeShut(world, obj);
    }

    /// <summary>What a meal at home takes, the way to it and the wait for it included (the town's minutes).</summary>
    internal const double MEAL_MINUTES = 25;

    /// <summary>
    /// Nobody goes out to an evening hungry while there is time to eat at home: a promised meeting lasts for hours and has no table.
    /// They are there in time all the same: whoever has less to spare than a meal takes goes hungry.
    /// </summary>
    static Intent? MealBefore(World world, Agent agent, TownEvent promised)
    {
        if (!Rhythm.On(world) || agent.Needs.Hunger >= 40 || !Commute.AtHome(agent)) return null;
        var spare = promised.StartsAt - Life.Now(world) - WalkMinutes(agent, promised.X, promised.Z);
        if (spare < MEAL_MINUTES) return null;
        var meal = Usable(world, agent, FOOD)
            .Where((o) => o.ChunkId == agent.HomeChunkId && o.Fixture != "bookcase")
            .OrderBy((o) => Dist(agent, o.UseX, o.UseZ))
            .Select((o) => Intent.Use("eat", o.Id))
            .FirstOrDefault((one) => !Headway.Avoids(world, agent, one));
        if (meal != null) return meal;
        // (Somebody else is at the cupboard: they wait while there is still time for a meal after it.)
        return world.Objects.Any((o) => o.ChunkId == agent.HomeChunkId && Array.IndexOf(FOOD, o.Kind) >= 0 && o.Fixture != "bookcase" &&
                o.Unreachable != true && o.Servings is not <= 0 && ObjectActions.ReservedBy(world, o.Id, agent.Id))
            ? new Intent { Type = "eat", OfferId = Actions.WAIT_FOR_KITCHEN } : null;
    }

    static bool MayUse(World world, Agent agent, SimObject obj) => Households.MayEnter(world, agent, obj);

    internal static bool FoodAvailable(World world, Agent agent)
    {
        if (agent.Carried?.Kind == "food") return true;
        var meal = LiveOffers.MealFor(world, agent.HouseholdId);
        foreach (var obj in world.Objects)
        {
            var store = Array.IndexOf(FOOD, obj.Kind) >= 0 && obj.Fixture != "bookcase";
            if (!store && !(meal != null && !meal.Ate.Contains(agent.Id) &&
                obj.ChunkId == agent.HomeChunkId && ObjectActions.FixtureOf(obj) == "table")) continue;
            if (MayUse(world, agent, obj) && Free(world, agent, obj) && !Headway.Avoids(world, agent, obj.Id)) return true;
        }
        return false;
    }

    static List<SimObject> Usable(World world, Agent agent, string[] kind) =>
        world.Objects.Where((obj) => Array.IndexOf(kind, obj.Kind) >= 0 && MayUse(world, agent, obj) && Free(world, agent, obj)).ToList();

    readonly record struct Fed(SimObject Object, ObjectOffer Offer, double Gain);

    static List<Fed> Feeding(World world, Agent agent, string motive, double least)
    {
        var found = new List<Fed>();
        foreach (var obj in world.Objects)
        {
            if (!MayUse(world, agent, obj)) continue;
            ObjectOffer? best = null;
            var bestGain = least;
            foreach (var offer in ObjectActions.OffersFor(obj))
            {
                if (offer.Light != null || Workouts.WhyNot(agent, offer.Label) != null) continue;
                var gain = Needs.UseGain(offer.Verb, offer.Clip).Of(motive);
                // Compare a full shower's cleaning on the same eight-minute
                // scale as the bath. The animation is longer, not less useful.
                if (motive == "hygiene" && offer.Clip == "bathe") gain *= offer.Hold / 8;
                if (gain >= bestGain)
                {
                    best = offer;
                    bestGain = gain;
                }
            }
            if (best != null && Free(world, agent, obj)) found.Add(new Fed(obj, best, bestGain));
        }
        return found;
    }

    static double PersonalityBias(Agent agent, string kind, bool night)
    {
        var sociability = Needs.TraitAxis(agent.Traits.Sociability, 0.5);
        var diligence = Needs.TraitAxis(agent.Traits.Diligence, 0.5);
        var play = Needs.TraitAxis(agent.Traits.Playfulness, 1 - diligence * 0.45);
        var neat = Needs.TraitAxis(agent.Traits.Neatness, 0.5);
        switch (kind)
        {
            case "work": return (diligence - 0.5) * 26;
            case "fun": return (play - 0.5) * 26;
            case "wash": return (neat - 0.5) * 26;
            case "social":
            case "seek": return (sociability - 0.5) * 18;
            case "sleep":
                if (agent.Traits.NightOwl && night) return 6;
                if (agent.Traits.NightOwl) return -4;
                return 0;
            default: return 0;
        }
    }

    static double EmotionBias(Emotion emotion, string kind)
    {
        if (emotion.Strength < 0.35) return 0;
        double value = (emotion.Name, kind) switch
        {
            ("hungry", "eat") => 6,
            ("tired", "sleep") => 6,
            ("lonely", "social") => 6,
            ("lonely", "seek") => 6,
            ("bored", "fun") => 6,
            ("grubby", "wash") => 6,
            ("restless", "work") => 6,
            ("uneasy", "comfort") => 6,
            ("cheerful", "fun") => 3,
            ("cheerful", "work") => -2,
            // The life layer's emotions.
            ("happy", "seek") => 3,
            ("happy", "fun") => 3,
            ("sad", "comfort") => 6,
            ("sad", "seek") => 3,
            ("sad", "work") => -4,
            ("angry", "work") => 3,
            ("angry", "fun") => 3,
            ("angry", "seek") => -4,
            ("tense", "work") => 4,
            ("tense", "comfort") => 4,
            ("tense", "fun") => -2,
            ("flirty", "seek") => 6,
            ("flirty", "social") => 3,
            _ => 0,
        };
        return value * emotion.Strength;
    }

    /// <summary>Among scores near the best, any of them may be next.</summary>
    public static Intent PickIntent(World world, List<ScoredIntent> options)
    {
        if (options.Count == 0) return Intent.Wander();
        var best = double.NegativeInfinity;
        foreach (var option in options) if (option.Score > best) best = option.Score;
        var band = options.Where((option) => best - option.Score <= TIE_BAND).ToList();
        var acted = band.Where((option) => option.Intent.Type != "wander" && option.Score > 9).ToList();
        if (acted.Count > 0) band = acted;
        if (band.Count == 1) return band[0].Intent;
        var roll = Rng.NextRng(world.Rng);
        world.Rng = roll.State;
        var index = Math.Min(band.Count - 1, (int)Math.Floor(roll.Value * band.Count));
        return band[index].Intent;
    }

    static double WetCost(string kind) => kind == "storm" ? 28 : kind == "rain" ? 22 : 0;

    static double RepeatedMorning(World world, Agent agent, string kind, string objectId)
    {
        if (!Calendar.MorningWindow(world.Clock.Minute)) return 0;
        var dawn = agent.Dawn;
        if (dawn == null || dawn.Day != world.Clock.Day - 1) return 0;
        if (dawn.Kind != kind || dawn.ObjectId != objectId) return 0;
        return 18;
    }

    static string? MorningStop(Intent intent) => intent.Type switch
    {
        "seek" => intent.PartnerId,
        "job" => intent.WorkplaceId,
        "visit" => intent.HostHouseholdId,
        "wander" or "tend" or "study" => null,
        _ => intent.ObjectId,
    };

    // Estimate walking time along the street grid in sim minutes, without
    // planning paths or reserving furnishings while weighing alternatives.
    internal static double WalkMinutes(Agent a, double x, double z) =>
        (Math.Abs(a.X - x) + Math.Abs(a.Z - z)) * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;

    static double WalkMinutes(World w, Agent a, Intent choice)
    {
        if (choice.OfferId == "day-walk" && w.Town != null)
        {
            var green = Seasons.SeasonIndex(w.Clock.Day, w.Town.SeasonDays) == 1 ? Happenings.PICNIC : Happenings.MARKET;
            return WalkMinutes(a, green.X, green.Z);
        }
        if (choice.OfferId == Club.GO_ID) return WalkMinutes(a, ClubPlan.Inside.X, ClubPlan.Inside.Z);
        if (choice.ObjectId != null && w.Objects.FirstOrDefault(o => o.Id == choice.ObjectId) is { } obj)
            return WalkMinutes(a, obj.UseX, obj.UseZ);
        if (choice.WorkplaceId != null && Workplaces.WorkSiteById(choice.WorkplaceId) is { } work)
            return WalkMinutes(a, work.UseX, work.UseZ);
        if (choice.PartnerId != null && w.Agents.FirstOrDefault(p => p.Id == choice.PartnerId) is { } friend)
            return WalkMinutes(a, friend.X, friend.Z);
        if (choice.HostHouseholdId != null && Households.HouseholdById(w, choice.HostHouseholdId) is { } host &&
            Households.DoorStep(host.HomeChunkId) is { } door) return WalkMinutes(a, door.X, door.Z);
        if (choice.EventId != null && Happenings.EventById(w, choice.EventId) is { } item)
            return WalkMinutes(a, item.X, item.Z);
        return 0;
    }

    static double HungerRate(Agent agent) => Needs.HUNGER_DECAY * LifeStages.Rate(agent, "hunger") - Rhythm.AWAKE_HUNGER;

    // Someone leaving work can still eat their packed lunch here. Allow enough
    // for the walk to an available meal, even after the café closes.
    internal static double HungerOnWayToFood(World world, Agent agent)
    {
        var nearest = double.PositiveInfinity;
        foreach (var o in world.Objects)
        {
            var cafe = o.Id == "green-counter";
            if (!cafe && o.Kind is not ("fridge" or "cupboard") &&
                !(o.ChunkId == agent.HomeChunkId && ObjectActions.FixtureOf(o) == "table")) continue;
            if (!Free(world, agent, o) || !MayUse(world, agent, o) || Headway.Avoids(world, agent, o.Id)) continue;
            var walk = WalkMinutes(agent, o.UseX, o.UseZ);
            if (cafe && !Calendar.PlaceOpen(o.ChunkId, world.Clock.Day, world.Clock.Minute + walk + 5)) continue;
            nearest = Math.Min(nearest, walk);
        }
        return nearest * HungerRate(agent);
    }

    // A pressing need can lose the ordinary score to low fun or a friend across town.
    // Check both the walk to the proposed activity and the shortest walk to relief.
    // When more than one need is low, attend to the one with the least time left.
    static Intent BeforeAnOuting(World world, Agent agent, MotiveLevels levels, List<ScoredIntent> options, Intent picked)
    {
        if (picked.Type == "care" || levels.Hunger > 45 && levels.Energy > 35 && levels.Hygiene > 35) return picked;
        var outing = WalkMinutes(world, agent, picked);
        var best = picked;
        var least = double.PositiveInfinity;
        void Check(string type, double level, double rate)
        {
            if (level > 45 || level / rate >= least) return;
            var nearest = double.PositiveInfinity;
            foreach (var option in options)
                if (option.Intent.Type == type) nearest = Math.Min(nearest, WalkMinutes(world, agent, option.Intent));
            if (!double.IsFinite(nearest) || level - rate * Math.Max(outing, nearest) >= 19) return;
            least = level / rate;
            // Let tastes and the usual scores decide among places within a short walk of each other.
            var nearby = options.Where(o => o.Intent.Type == type && WalkMinutes(world, agent, o.Intent) <= nearest + 10).ToList();
            best = nearby.Any(o => o.Intent == picked) ? picked : PickIntent(world, nearby);
        }
        Check("eat", levels.Hunger, HungerRate(agent));
        Check("sleep", levels.Energy, Needs.ENERGY_DECAY * LifeStages.Rate(agent, "energy") - Rhythm.AWAKE_ENERGY);
        Check("wash", levels.Hygiene, Needs.HYGIENE_DECAY);
        return best;
    }

    // Before a discretionary outing, allow for the return leg and the time
    // spent there. A promised meeting may keep the person out even longer.
    // Do something useful here first only when the round trip would be long
    // and the need is likely to send them straight back.
    internal static Intent ErrandsFirst(World world, Agent agent, MotiveLevels levels,
        List<ScoredIntent> options, Intent outing)
    {
        if (outing.Type is not ("seek" or "social" or "visit" or "comfort" or "fun" or "work" or "wander" or "walk")) return outing;
        // An urgent need is no longer a discretionary trip. The safety
        // check in BeforeAnOuting has already weighed more pressing needs.
        if (outing.Type == "fun" && levels.Fun < 30 || outing.Type == "comfort" && levels.Comfort < 30 ||
            outing.Type is "seek" or "social" or "visit" && agent.Needs.Social < 30) return outing;
        var trip = WalkMinutes(world, agent, outing);
        if (trip < 12) return outing;
        var away = 2 * trip + (outing.Type is "seek" or "visit" ? 45 : 25);
        var appointment = false;
        if (world.Life != null)
        {
            foreach (var bond in world.Life.Bonds)
            {
                if (bond.A != agent.Id && bond.B != agent.Id || bond.MeetingId == null ||
                    Happenings.EventById(world, bond.MeetingId) is not { State: "planned" } meeting) continue;
                var until = meeting.StartsAt - Life.Now(world);
                if (until <= 0 || until > away + 60) continue;
                appointment = true;
                away = Math.Max(away, meeting.EndsAt - Life.Now(world));
            }
        }
        var best = outing;
        var pressure = 0.0;
        var bedtime = Rhythm.BedMinute(world, agent);
        var nearBed = world.Clock.Minute >= 18 * 60 && world.Clock.Minute + away >= bedtime - 30;
        foreach (var option in options)
        {
            var candidate = option.Intent;
            var need = candidate.Type switch
            {
                "eat" => 48 - (levels.Hunger - HungerRate(agent) * away),
                "wash" => 54 - (levels.Hygiene - Needs.HYGIENE_DECAY * away),
                "sleep" when !appointment && (nearBed || levels.Energy < 35) =>
                    (nearBed ? 78 : 30) - (levels.Energy - (Needs.ENERGY_DECAY - Rhythm.AWAKE_ENERGY) * away),
                _ => 0
            };
            if (need <= 0 || candidate.ObjectId == null) continue;
            var detour = WalkMinutes(world, agent, candidate);
            if (detour > Math.Min(18, trip * 0.75) || Lately(world, agent, candidate.ObjectId)) continue;
            if (need - detour * .3 <= pressure) continue;
            pressure = need - detour * .3;
            best = candidate;
        }
        return best;
    }

    public static Intent ChooseIntent(World world, Agent agent)
    {
        var played = agent.Role == "player";
        if (played && (world.LifeOff || !Autonomy.Acts(agent))) return Intent.Wander();
        // Before a promise, a lesson or anything else.
        if (Hunger.Seek(world, agent) is { } food)
        {
            Autonomy.Note(world, agent, food, "Starving");
            return food;
        }
        if (SocialStories.Appointment(world, agent) is { } appointment)
        {
            if (MealBefore(world, agent, appointment) is { } meal) return meal;
            var going = new Intent { Type = "event", EventId = appointment.Id };
            if (!Headway.Avoids(world, agent, going))
            {
                Autonomy.Note(world, agent, going, $"Promised to be there · {appointment.Title}");
                return going;
            }
        }
        if (Upbringing.InClass(world, agent) is { } lesson) return lesson;
        var plan = Calendar.DayPlanOf(world.Clock.Day, world.Clock.Minute);
        var weather = Weathers.WeatherOf(world);
        var night = Time.IsNight(world.Clock.Minute);
        var workHours = !plan.Weekend && Time.IsDayWork(world.Clock.Minute);
        // The compact HUD hides social, purpose and comfort; they still decay.
        var full = played || Needs.NeedSetOf(agent) == "wellbeing";
        var emotion = Needs.ReadEmotion(agent);
        agent.Emotion = emotion;
        var motives = Needs.MotiveLevelsOf(agent);
        var outdoorPull = world.Town != null ? Seasons.OutdoorPull(Seasons.TemperatureOf(world), weather.Kind) : 0;
        double PlaceAdjust(double x, double z, bool home)
        {
            var extra = home ? plan.Home : plan.Outing;
            var soaked = WetCost(weather.Kind);
            if (soaked > 0 && !Weathers.IsSheltered(x, z) && Dist(agent, x, z) > 2) extra -= soaked;
            else if (weather.Kind == "clear" && !Weathers.IsSheltered(x, z) && Dist(agent, x, z) > 2) extra += 8;
            // The season (Town/Seasons): cold keeps people in, a fine summer day draws them out.
            if (outdoorPull != 0 && !Weathers.IsSheltered(x, z) && Dist(agent, x, z) > 2) extra += outdoorPull;
            return extra;
        }
        var options = new List<ScoredIntent>();
        var dispositions = world.LifeOff ? Array.Empty<Disposition>() : Disposition.Of(agent).ToArray();

        Calendar.MorningLean? lean = Calendar.MorningWindow(world.Clock.Minute) ? Calendar.MorningLeanOf(world.Seed, world.Clock.Day, agent.Id) : null;
        // Live mode keeps the parts of each score, so the HUD can say why a choice was made.
        var why = agent.Life != null && !world.LifeOff ? new List<(double Need, double Trait, double Emotion, double Goal, double Life, double Other)>() : null;
        double Adjust(double score, Intent intent)
        {
            var trait = PersonalityBias(agent, intent.Type, night);
            if (dispositions.Length != 0)
            {
                var obj = intent.ObjectId == null ? null : world.Objects.FirstOrDefault(o => o.Id == intent.ObjectId);
                var otherPerson = intent.PartnerId == null ? null : world.Agents.FirstOrDefault(p => p.Id == intent.PartnerId);
                double named = 0;
                foreach (var d in dispositions) named += d.Preference(world, agent, intent, obj, otherPerson);
                trait += Math.Clamp(named, -60, 60);
            }
            var feel = EmotionBias(emotion, intent.Type);
            var goal = Goals.GoalBias(agent, intent.Type);
            var total = score + trait + feel;
            total += goal;
            var life = agent.Life != null ? Life.IntentBias(world, agent, intent) : 0;
            if (agent.Life != null) total += life;
            double other = 0;
            if (agent.LastAct == intent.Type) { total -= REPEAT_COST; other -= REPEAT_COST; }
            if (lean != null && intent.Type == lean.Value.Up) { total += 4; other += 4; }
            if (lean != null && intent.Type == lean.Value.Down) { total -= 3; other -= 3; }
            why?.Add((score, trait, feel, goal, life, other));
            return total;
        }
        var dueAtWork = false;
        double? leaveIn = null;
        CommuteJob? morning = null;
        var hungerBeforeWork = 25.0;
        var keeps = Care.Keeps(world, agent);
        void Consider(double score, Intent intent)
        {
            // (The only one at home with a little one stays in.)
            if (keeps && Care.LeavesHome(world, agent, intent)) return;
            if (!Upbringing.Allows(world, agent, intent) || Headway.Avoids(world, agent, intent) || Leisure.Spent(world, agent, intent)) return;
            // Keep the morning free of errands that would run past departure.
            // Care and pressing needs can still make someone late.
            if (morning != null && intent.Type is not ("care" or "wander") &&
                leaveIn <= 0 && !(intent.Type == "eat" && motives.Hunger < 20)) return;
            if (morning != null && intent.ObjectId != null && intent.Type != "care" &&
                !(intent.Type == "eat" && motives.Hunger < 20 || intent.Type == "sleep" && motives.Energy < 16))
            {
                if (!Workday.Fits(world, agent, morning, intent)) return;
                if (intent.Type == "eat" && motives.Hunger < 77 && Commute.AtHome(agent)) score += 45;
            }
            else if (leaveIn > 0 && intent.Type is not ("job" or "care" or "wander") &&
                !(intent.Type == "eat" && motives.Hunger < 40 || intent.Type == "sleep" && motives.Energy < 30 ||
                  intent.Type == "wash" && motives.Hygiene < 30) &&
                (2 * WalkMinutes(world, agent, intent) + 15 > leaveIn ||
                 // (A book up in the loft is the way there, the reading and the way back down.)
                 intent.ObjectId != null && Commute.Today(world, agent) is { } today && !Workday.Fits(world, agent, today, intent))) return;
            if (played)
            {
                if (!Autonomy.Allows(world, agent, intent)) return;
                // Work is a commitment. Low fun, comfort or purpose shouldn't send
                // someone to a distant bench or back to make the beds instead.
                if (dueAtWork && intent.Type != "care" &&
                    !(intent.Type == "eat" && motives.Hunger < hungerBeforeWork) &&
                    !(intent.Type == "sleep" && motives.Energy < 30) &&
                    !(intent.Type == "wash" && motives.Hygiene < 26)) return;
                var level = intent.Type switch
                {
                    "eat" => motives.Hunger, "sleep" => motives.Energy, "wash" => motives.Hygiene,
                    "fun" => motives.Fun, "comfort" => motives.Comfort,
                    "social" or "seek" => agent.Needs.Social, "work" => agent.Needs.Purpose,
                    _ => 100
                };
                if (level < 30) score += 145;
                if (intent.Type == "sleep" && Rhythm.On(world) && Rhythm.NightHours(world.Clock.Minute) &&
                    (world.Clock.Minute >= 22 * 60 || world.Clock.Minute < 270) && motives.Hunger > 28 && motives.Hygiene > 24)
                    score += 125;
            }
            var stop = MorningStop(intent);
            var next = !string.IsNullOrEmpty(stop) ? score - RepeatedMorning(world, agent, intent.Type, stop) : score;
            options.Add(new ScoredIntent(Adjust(next, intent), intent));
        }

        var lateForWork = Autonomy.OfferWork(world, agent, Consider, out leaveIn);
        if (!played && Commute.Today(world, agent) is { } duty && world.Clock.Minute < duty.Start &&
            world.Clock.Minute >= duty.Start - 150)
        {
            morning = duty;
            leaveIn = Commute.Plan(world, agent, duty).LeaveBy - world.Clock.Minute;
        }
        if (options.FirstOrDefault(option => option.Intent.Type == "job").Intent is { } job)
        {
            dueAtWork = !(leaveIn > 0);
            // At the workplace they can take their packed lunch. Make sure
            // they can get there without running out on the way.
            hungerBeforeWork = Math.Max(hungerBeforeWork, Shift.LUNCH_BELOW + WalkMinutes(world, agent, job) * HungerRate(agent));
        }
        Consider(9, Intent.Wander());

        foreach (var obj in Usable(world, agent, FOOD))
        {
            if (obj.Fixture == "bookcase") continue;
            // Prefer a table for a meal in hand, but a household without one can eat standing.
            if (agent.Carried?.Kind == "food" && obj.Kind == "fridge" && world.Objects.Any(o =>
                o.ChunkId == agent.HomeChunkId && ObjectActions.FixtureOf(o) == "table" && Free(world, agent, o))) continue;
            var hunger = Urge(agent.Needs.Hunger);
            var score = hunger * 1.35 - Dist(agent, obj.UseX, obj.UseZ) * 0.45 - Staleness(world, agent, obj.Id);
            if (agent.Needs.Hunger < 35) score += 25;
            if (agent.Needs.Hunger < 45) score -= 10;
            if (obj.ChunkId == agent.HomeChunkId) score += 4;
            score += plan.Meal;
            if (plan.Meal == 0 && agent.Needs.Hunger > 56) score -= 26;
            score += PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId);
            Consider(score, Intent.Use("eat", obj.Id));
        }

        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || ObjectActions.FixtureOf(obj) != "table" || !Free(world, agent, obj)) continue;
            var hunger = Urge(agent.Needs.Hunger);
            var score = hunger * 1.35 - Dist(agent, obj.UseX, obj.UseZ) * 0.45 - Staleness(world, agent, obj.Id);
            if (agent.Needs.Hunger < 35) score += 25;
            if (agent.Needs.Hunger < 45) score += 6;
            else score -= 12;
            score += plan.Meal;
            if (plan.Meal == 0 && agent.Needs.Hunger > 56) score -= 26;
            score += PlaceAdjust(obj.UseX, obj.UseZ, true);
            Consider(score, Intent.Use("eat", obj.Id, "eat"));
        }

        // Stop at the public counter when a trip all the way home would take
        // much longer. Sinks and food at a host's house already use MayEnter.
        if (played && Rhythm.On(world) && motives.Hunger < 32 &&
            world.Objects.FirstOrDefault(o => o.Id == "green-counter") is { } cafe && Free(world, agent, cafe))
        {
            var walk = WalkMinutes(agent, cafe.UseX, cafe.UseZ);
            if (Calendar.PlaceOpen(cafe.ChunkId, world.Clock.Day, world.Clock.Minute) &&
                Calendar.PlaceOpen(cafe.ChunkId, world.Clock.Day, world.Clock.Minute + walk + 5) &&
                !options.Any(o => o.Intent.Type == "eat" && WalkMinutes(world, agent, o.Intent) <= walk + 12))
                Consider(Urge(motives.Hunger) * 1.35 + 25, Intent.Use("eat", cafe.Id, "cafe-snack"));
        }

        // In a one-fridge household a housemate can reserve supper while
        // still across town. Don't set out on another errand or sleep through
        // the night just because the kitchen is busy at this instant.
        if (played && Rhythm.On(world) && motives.Hunger < 26 && !options.Any(o => o.Intent.Type == "eat") &&
            world.Objects.Any(o => o.ChunkId == agent.HomeChunkId && o.Kind is "fridge" or "cupboard" &&
                o.Unreachable != true && !(o.Servings <= 0) && !Headway.Avoids(world, agent, o.Id) &&
                ObjectActions.ReservedBy(world, o.Id, agent.Id)))
            Consider(120, new Intent { Type = "eat", OfferId = Actions.WAIT_FOR_KITCHEN });

        var rested = agent.Needs.Energy > 88;
        foreach (var obj in rested ? new List<SimObject>() : Usable(world, agent, BED))
        {
            var tired = Urge(agent.Needs.Energy);
            var score = tired * 1.2 - Dist(agent, obj.UseX, obj.UseZ) * 0.35;
            if (night) score += plan.NightRest;
            if (agent.Traits.NightOwl && night) score += 16;
            if (!night && agent.Needs.Energy > 45) score -= 22;
            if (obj.ChunkId == agent.HomeChunkId) score += 10;
            score += PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId);
            Consider(score, Intent.Use("sleep", obj.Id, night || agent.Needs.Energy < 25 ? "sleep" : "nap"));
        }

        if (full)
        {
            foreach (var obj in Usable(world, agent, DESK))
            {
                var restless = Urge(agent.Needs.Purpose);
                var score = restless * (0.55 + agent.Traits.Diligence) - Dist(agent, obj.UseX, obj.UseZ) * 0.3;
                score += workHours ? 12 : -8;
                score += plan.Work + PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId);
                Consider(score, Intent.Use("work", obj.Id, "work"));
            }
            foreach (var (obj, offer, gain) in Feeding(world, agent, "purpose", 1.5))
            {
                if (obj.Kind == "desk") continue;
                var restless = Urge(agent.Needs.Purpose);
                var score = restless * (0.45 + agent.Traits.Diligence * 0.8) * (gain / 2.4) - Dist(agent, obj.UseX, obj.UseZ) * 0.3;
                score -= Staleness(world, agent, obj.Id) + CHORE_BELOW_DESK;
                score += PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId);
                Consider(score, Intent.Use("work", obj.Id, offer.Id));
            }
        }

        foreach (var (obj, offer, gain) in Feeding(world, agent, "fun", 1.5))
        {
            var score = Urge(motives.Fun) * (0.7 + gain * 0.15) - Dist(agent, obj.UseX, obj.UseZ) * 0.35 - Staleness(world, agent, obj.Id);
            if (motives.Fun < 30) score += 18;
            if (night && !agent.Traits.NightOwl) score -= 10;
            score += plan.Fun + PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId);
            Consider(score, Intent.Use("fun", obj.Id, offer.Id));
        }

        foreach (var (obj, offer, gain) in Feeding(world, agent, "hygiene", 4))
        {
            // MakeWay can move neighbours aside but not the player in a conversation.
            // Leave a crowded bathroom entrance alone until the conversation moves on.
            if (Rhythm.On(world) && motives.Hygiene >= 25 && world.Agents.Any(p =>
                p != agent && p.Role == "player" && Channels.LiveTalk(p) != null && (p.Story ?? 0) == (obj.Story ?? 0) &&
                Dist(p, obj.UseX, obj.UseZ) < 2.5)) continue;
            var score = Urge(motives.Hygiene) * (0.75 + gain * 0.05) - Dist(agent, obj.UseX, obj.UseZ) * 0.35 - Staleness(world, agent, obj.Id) * 0.5;
            if (motives.Hygiene < 30) score += 20;
            score += PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId);
            Consider(score, Intent.Use("wash", obj.Id, offer.Id));
        }
        if (leaveIn > 15 && motives.Hygiene < 26 && motives.Hunger > 35 && motives.Energy > 35 &&
            Commute.AtHome(agent) && !options.Any(o => o.Intent.Type == "wash") &&
            world.Objects.Any(o => o.ChunkId == agent.HomeChunkId && o.Kind == "shower" && o.Unreachable != true &&
                ObjectActions.ReservedBy(world, o.Id, agent.Id)))
            Consider(145, new Intent { Type = "wash", OfferId = Actions.WAIT_FOR_SHOWER });

        var afterWork = Rhythm.On(world) && !world.LifeOff && world.Clock.Minute < 22 * 60 &&
            (agent.Life?.Worked == world.Clock.Day ||
                agent.Commute is { Status: "arrived" } trip && trip.Day == world.Clock.Day);
        if (agent.SocialCooldown <= 0 && agent.Needs.Social < (afterWork ? 75 : 70) && Households.VisitingHours(world.Clock.Minute))
        {
            foreach (var home in world.Households)
            {
                if (home.Id == agent.HouseholdId) continue;
                // Called there already: with nobody in at two houses, people went from one door to the other all day.
                if (Rhythm.On(world) && Lately(world, agent, home.Id)) continue;
                if (world.Visits.Any((visit) => visit.GuestId == agent.Id && visit.HostHouseholdId == home.Id)) continue;
                var door = Households.DoorStep(home.HomeChunkId);
                if (door == null) continue;
                var hostNearby = home.MemberIds.Any((id) =>
                {
                    var person = world.Agents.FirstOrDefault((p) => p.Id == id);
                    return person != null && Dist(agent, person.X, person.Z) < 12;
                });
                if (hostNearby) continue;
                double affinity = 0;
                foreach (var id in home.MemberIds) affinity = Math.Max(affinity, Relationships.AffinityBetween(world, agent.Id, id));
                if (affinity < 8) continue;
                var score = VISIT_BASE + Urge(agent.Needs.Social) * 0.6 + affinity * 0.15 - Dist(agent, door.Value.X, door.Value.Z) * 0.2;
                // Early departures leave little time to call round in the
                // morning. Once work is done, make some room for company.
                if (afterWork) score += 12;
                Consider(score, new Intent { Type = "visit", HostHouseholdId = home.Id });
            }
        }

        if (full && motives.Comfort < 62)
        {
            foreach (var (obj, offer, _) in Feeding(world, agent, "comfort", 0.6))
            {
                var score = Urge(motives.Comfort) * 0.8 - Dist(agent, obj.UseX, obj.UseZ) * 0.35 - Staleness(world, agent, obj.Id);
                if (motives.Comfort < 30) score += 16;
                score += PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId);
                Consider(score, Intent.Use("comfort", obj.Id, offer.Id));
            }
        }

        var study = Study.StudyOffer(world, agent);
        if (study != null) Consider(study.Value, new Intent { Type = "study" });
        var tend = LaneShop.TendOffer(world, agent);
        if (tend != null) Consider(tend.Value, new Intent { Type = "tend" });

        // A formerly played resident keeps the compact needs display. It
        // mustn't prevent them from acting on a specific wish for company.
        if (agent.SocialCooldown <= 0 && (full || !world.LifeOff &&
            agent.Life?.Wants.Any(w => w.Kind is "meet_new" or "talk") == true))
        {
            foreach (var other in world.Agents)
            {
                if (other.Id == agent.Id) continue;
                if (Relationships.IsBusy(other)) continue;
                if (SocialStories.NeedsSpace(world, agent, other) || SocialStories.ReservedHour(world, other)) continue;
                var affinity = Relationships.AffinityBetween(world, agent.Id, other.Id);
                var score =
                    Urge(agent.Needs.Social) * (0.45 + agent.Traits.Sociability) +
                    affinity * 0.35 -
                    Dist(agent, other.X, other.Z) * 0.32 +
                    SocialDay.SeekBias(world, agent.Id, other.Id);
                if (affinity >= 55) score += 22;
                if (agent.Life != null && !world.LifeOff)
                    score += SocialStories.Company(world, agent, other);
                score += plan.Social;
                if (afterWork) score += Weathers.IsSheltered(agent.X, agent.Z) ? 4 : 8;
                var soaked = WetCost(weather.Kind);
                if (soaked > 0 && !Weathers.IsSheltered(other.X, other.Z) && Dist(agent, other.X, other.Z) > 2) score -= soaked;
                Consider(score, new Intent { Type = "seek", PartnerId = other.Id });
            }
            var company = Feeding(world, agent, "social", 2).Select((fed) => (fed.Object, fed.Offer)).ToList();
            foreach (var obj in world.Objects)
            {
                if (obj.ChunkId.EndsWith("-house", StringComparison.Ordinal) || Club.Is(obj) || !PUBLIC_SEATS.Contains(ObjectActions.FixtureOf(obj)) || !Free(world, agent, obj)) continue;
                var sit = ObjectActions.OffersFor(obj).FirstOrDefault((offer) => offer.Verb == "sit");
                if (sit != null) company.Add((obj, sit));
            }
            foreach (var (obj, offer) in company)
            {
                var score =
                    Urge(agent.Needs.Social) * (0.45 + agent.Traits.Sociability) +
                    6 -
                    Dist(agent, obj.UseX, obj.UseZ) * 0.4 -
                    Staleness(world, agent, obj.Id);
                Consider(score + plan.Social + PlaceAdjust(obj.UseX, obj.UseZ, obj.ChunkId == agent.HomeChunkId), Intent.Use("social", obj.Id, offer.Id));
            }
        }

        Happenings.Offer(world, agent, plan, Consider);
        if (plan.Weekend) Leisure.Weekend(world, agent, weather, Consider);
        Rhythm.Offer(world, agent, plan, Consider);
        LiveOffers.Offer(world, agent, plan, Consider);
        Club.Offer(world, agent, Consider);
        if (Family.On(world))
        {
            Care.Offer(world, agent, Consider);
            Upbringing.Offer(world, agent, Consider);
        }

        var visit = Club.Steps(world, agent, options);
        var picked = PickIntent(world, visit ?? options);
        if (visit == null && (played || motives.Hunger < 26 || motives.Energy < 16) && Rhythm.On(world))
        {
            picked = BeforeAnOuting(world, agent, motives, options, picked);
            if (played) picked = ErrandsFirst(world, agent, motives, options, picked);
        }
        if (why != null)
        {
            var at = options.FindIndex((option) => ReferenceEquals(option.Intent, picked));
            if (at >= 0)
            {
                var part = why[at];
                var explanation = Autonomy.Explain(world, agent, picked, part.Need, part.Trait, part.Emotion, part.Goal, part.Life, part.Other);
                // A reluctance is invisible on the winning score. Name it when removing the
                // penalty would have put a different activity ahead.
                for (var index = 0; index < options.Count; index++)
                {
                    var option = options[index];
                    if (option.Intent == picked || option.Score > options[at].Score) continue;
                    var gap = options[at].Score - option.Score;
                    if (gap >= 62 || why[index].Trait >= -gap && option.Intent.Type != "seek") continue;
                    var candidate = option.Intent;
                    var piece = candidate.ObjectId == null ? null : world.Objects.FirstOrDefault(o => o.Id == candidate.ObjectId);
                    var person = candidate.PartnerId == null ? null : world.Agents.FirstOrDefault(p => p.Id == candidate.PartnerId);
                    var avoided = dispositions.FirstOrDefault(d => -d.Preference(world, agent, candidate, piece, person) > gap);
                    if (avoided != null && !explanation.Contains(avoided.Name))
                    {
                        explanation += $" · {avoided.Name}: avoiding {Autonomy.What(world, option.Intent)}";
                        break;
                    }
                    if (option.Intent.Type == "seek" && option.Intent.PartnerId is { } id &&
                        -SocialStories.Pull(agent, id) > gap && SocialStories.Reason(agent, id) is { } memory)
                    {
                        if (world.Agents.FirstOrDefault(p => p.Id == id) is { } avoidedPerson)
                            ReactionHistory.Record(world, agent, avoidedPerson, "avoid", trigger: memory);
                        explanation += $" · Keeping away: {memory.Text}";
                        break;
                    }
                }
                if (lateForWork != null) explanation = $"{lateForWork} · {explanation}";
                Autonomy.Note(world, agent, picked, explanation);
            }
            else Autonomy.Note(world, agent, picked, "Nothing pressing");
        }
        return picked;
    }

    /// <summary>Remember the first real stop of this morning.</summary>
    public static void NoteDawn(World world, Agent agent, Intent intent)
    {
        if (!Calendar.MorningWindow(world.Clock.Minute)) return;
        if (agent.Dawn?.Day == world.Clock.Day) return;
        var objectId = MorningStop(intent);
        if (string.IsNullOrEmpty(objectId)) return;
        agent.Dawn = new Dawn { Day = world.Clock.Day, Kind = intent.Type, ObjectId = objectId };
    }
}
