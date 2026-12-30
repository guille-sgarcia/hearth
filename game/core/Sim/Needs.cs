using System;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

/// <summary>What a minute of an activity gives. Zero means the key is absent.</summary>
public struct Gain
{
    public double Hunger, Energy, Fun, Hygiene, Social, Purpose, Comfort;

    public double Of(string need) => need switch
    {
        "hunger" => Hunger,
        "energy" => Energy,
        "fun" => Fun,
        "hygiene" => Hygiene,
        "social" => Social,
        "purpose" => Purpose,
        "comfort" => Comfort,
        _ => 0,
    };
}

public readonly record struct MotiveLevels(double Hunger, double Energy, double Fun, double Hygiene, double Comfort)
{
    public double Of(string id) => id switch
    {
        "hunger" => Hunger,
        "energy" => Energy,
        "fun" => Fun,
        "hygiene" => Hygiene,
        _ => Comfort,
    };
}

/// <summary>needs.ts</summary>
public static class Needs
{
    internal const double HUNGER_DECAY = 0.16, ENERGY_DECAY = 0.1, HYGIENE_DECAY = 0.06;
    static readonly (string Id, double Rate)[] DECAY = { ("hunger", HUNGER_DECAY), ("energy", ENERGY_DECAY), ("social", 0.07), ("purpose", 0.08) };
    const double FUN_DECAY = 0.09;
    const double COMFORT_DECAY = 0.045;

    public static Motives StartingMotives(NeedValues needs) => new()
    {
        Fun = ClampNeed(68 + (needs.Social % 17)),
        Hygiene = ClampNeed(74 - (needs.Purpose % 13)),
        Comfort = ClampNeed(76 - (needs.Energy % 11)),
    };

    public static double TraitAxis(double? value, double fallback)
    {
        if (value == null || !double.IsFinite(value.Value)) return fallback;
        return Math.Max(0, Math.Min(1, value.Value));
    }

    /// <summary>"simple" or "wellbeing".</summary>
    public static string NeedSetOf(Agent agent)
    {
        if (agent.NeedSet == "simple" || agent.NeedSet == "wellbeing") return agent.NeedSet;
        return agent.Role == "player" ? "simple" : "wellbeing";
    }

    public static void SetNeedSet(Agent agent, string needSet) => agent.NeedSet = needSet;

    public static List<string> ShownNeedIds(Agent agent)
    {
        var simple = new List<string> { "hunger", "energy", "fun", "hygiene" };
        if (NeedSetOf(agent) == "simple") return simple;
        simple.AddRange(new[] { "social", "purpose", "comfort" });
        return simple;
    }

    static Motives SideMotives(Agent agent)
    {
        agent.Motives ??= StartingMotives(agent.Needs);
        if (agent.Motives.Comfort == null || !double.IsFinite(agent.Motives.Comfort.Value))
        {
            agent.Motives.Comfort = StartingMotives(agent.Needs).Comfort;
        }
        return agent.Motives;
    }

    public static MotiveLevels MotiveLevelsOf(Agent agent)
    {
        var side = SideMotives(agent);
        return new MotiveLevels(agent.Needs.Hunger, agent.Needs.Energy, side.Fun, side.Hygiene, side.Comfort!.Value);
    }

    public static double ShownNeedValue(Agent agent, string id)
    {
        if (id == "social") return agent.Needs.Social;
        if (id == "purpose") return agent.Needs.Purpose;
        return MotiveLevelsOf(agent).Of(id);
    }

    public const double NAP_ENERGY = 1.4;

    public static Gain UseGain(string verb, string clip)
    {
        switch (clip)
        {
            case "eat":
            case "dish":
                return new Gain { Hunger = 8.4 };
            case "snack":
                return new Gain();
            case "cook":
                return new Gain { Purpose = 1.8 };
            case "sleep":
                return verb == "sleep" ? new Gain { Energy = 2.2, Comfort = 0.35 } : new Gain { Energy = 0.4, Comfort = 0.2 };
            case "nap":
                return new Gain { Energy = NAP_ENERGY, Comfort = 0.5 };
            case "recline":
                return verb == "sleep" ? new Gain { Energy = NAP_ENERGY, Comfort = 0.8 } : new Gain { Fun = 1.4, Energy = 0.3, Comfort = 1.1 };
            case "tidy":
                return new Gain { Purpose = 1.6 };
            case "work":
                return verb == "work" ? new Gain { Purpose = 2.4 } : new Gain { Fun = 2.3, Purpose = 0.4 };
            case "wash":
                return new Gain { Purpose = 1.6 };
            case "dry":
                return new Gain { Purpose = 1.6 };
            case "rinse":
                return new Gain { Hygiene = 4.5 };
            case "bathe":
                return new Gain { Hygiene = 3.5 };
            case "soak":
                return new Gain { Hygiene = 5.5, Fun = 1, Energy = 0.3, Comfort = 1.2 };
            case "toilet":
                return new Gain { Hygiene = 0.6 };
            case "watch":
                return new Gain { Fun = 2.6 };
            case "listen":
                return new Gain { Fun = 2.4 };
            case "read":
                return new Gain { Fun = 1.6, Purpose = 1.2 };
            case "water":
                return new Gain { Purpose = 1.6, Comfort = 0.2 };
            case "admire":
                return new Gain { Fun = 1.6, Comfort = 0.4 };
            case "craft":
                return new Gain { Purpose = 1.8, Fun = 0.4 };
            case "exercise":
                return new Gain { Fun = 1.6, Purpose = 0.6 };
            case "strum":
                return new Gain { Fun = 2.6, Social = 0.2 };
            case "dance":
                return new Gain { Fun = 3.2, Social = 0.3 };
            case "call":
                return new Gain { Social = 3.2, Fun = 0.5 };
            case "answer":
                return new Gain { Social = 1.2 };
            case "sit":
                // (Asleep in a chair: Makeshift.)
                return verb == "sleep" ? new Gain { Energy = 1, Comfort = 0.1 } : new Gain { Fun = 1.1, Energy = 0.2, Comfort = 0.7 };
            default:
                if (verb == "eat") return new Gain { Hunger = 8.4 };
                if (verb == "sleep") return new Gain { Energy = 2.2 };
                if (verb == "work") return new Gain { Purpose = 2.4 };
                return new Gain { Fun = 1.1 };
        }
    }

    public const double PUBLIC_SOCIAL = 1.3;

    public static void ApplyUseNeeds(Agent agent, string verb, string clip, double simMinutes, bool outside = false)
    {
        var gain = UseGain(verb, clip);
        if (outside && verb == "sit") gain.Social = PUBLIC_SOCIAL;
        if (gain.Hunger != 0) agent.Needs.Hunger = ClampNeed(agent.Needs.Hunger + gain.Hunger * simMinutes);
        if (gain.Energy != 0) agent.Needs.Energy = ClampNeed(agent.Needs.Energy + gain.Energy * simMinutes);
        if (gain.Social != 0) agent.Needs.Social = ClampNeed(agent.Needs.Social + gain.Social * simMinutes);
        if (gain.Purpose != 0) agent.Needs.Purpose = ClampNeed(agent.Needs.Purpose + gain.Purpose * simMinutes);
        if (gain.Fun != 0 || gain.Hygiene != 0 || gain.Comfort != 0)
        {
            var side = SideMotives(agent);
            if (gain.Fun != 0) side.Fun = ClampNeed(side.Fun + gain.Fun * simMinutes);
            if (gain.Hygiene != 0) side.Hygiene = ClampNeed(side.Hygiene + gain.Hygiene * simMinutes);
            if (gain.Comfort != 0) side.Comfort = ClampNeed(side.Comfort!.Value + gain.Comfort * simMinutes);
        }
    }

    public static double ClampNeed(double value)
    {
        if (!double.IsFinite(value)) return 0;
        return Math.Max(0, Math.Min(100, value));
    }

    public static void DecayNeeds(Agent agent, double simMinutes)
    {
        var use = agent.Action?.Type == "use" ? agent.Action : null;
        var talking = agent.Action?.Type == "talk" || SocialModel.IsSpeaking(agent);
        Gain? gain = use != null && (use.Stage ?? "hold") == "hold" ? UseGain(use.Verb!, use.Clip ?? use.Verb!) : null;
        foreach (var (need, rate) in DECAY)
        {
            var paused = (gain?.Of(need) ?? 0) != 0 || (need == "social" && talking);
            if (paused) continue;
            agent.Needs[need] = ClampNeed(agent.Needs[need] - rate * LifeStages.Rate(agent, need) * simMinutes);
        }
        var side = SideMotives(agent);
        if ((gain?.Fun ?? 0) == 0) side.Fun = ClampNeed(side.Fun - FUN_DECAY * LifeStages.Rate(agent, "fun") * simMinutes);
        if ((gain?.Hygiene ?? 0) == 0) side.Hygiene = ClampNeed(side.Hygiene - HYGIENE_DECAY * simMinutes);
        if ((gain?.Comfort ?? 0) == 0) side.Comfort = ClampNeed(side.Comfort!.Value - COMFORT_DECAY * simMinutes);
        agent.Emotion = ReadEmotion(agent);
    }

    public static string MoodLabel(Agent agent)
    {
        var n = agent.Needs;
        var side = SideMotives(agent);
        var (fun, hygiene, comfort) = (side.Fun, side.Hygiene, side.Comfort!.Value);
        if (n.Hunger < 28) return "Hungry";
        if (n.Energy < 24) return "Worn out";
        if (hygiene < 22) return "Grubby";
        if (NeedSetOf(agent) == "wellbeing" && n.Social < 28) return "Lonely";
        if (fun < 22) return "Bored";
        if (NeedSetOf(agent) == "wellbeing" && n.Purpose < 26) return "Restless";
        if (NeedSetOf(agent) == "wellbeing" && comfort < 24) return "Unsettled";
        var average = (n.Hunger + n.Energy + n.Social + n.Purpose + fun + hygiene + comfort) / 7;
        if (average > 72) return "Content";
        return "Steady";
    }

    public static Emotion ReadEmotion(Agent agent)
    {
        // With a life, the emotion comes from the moodlets (Moods.Refresh, once a sim minute).
        if (agent.Life?.Feeling is { } feeling) return new Emotion { Name = feeling.Name, Strength = feeling.Strength };
        var levels = MotiveLevelsOf(agent);
        var full = NeedSetOf(agent) == "wellbeing";
        var candidates = new List<(string, double)>
        {
            ("hungry", levels.Hunger),
            ("tired", levels.Energy),
            ("bored", levels.Fun),
            ("grubby", levels.Hygiene),
        };
        if (full)
        {
            candidates.Add(("lonely", agent.Needs.Social));
            candidates.Add(("restless", agent.Needs.Purpose));
            candidates.Add(("uneasy", levels.Comfort));
        }
        var name = "content";
        double worst = 100;
        foreach (var (candidate, value) in candidates)
        {
            if (value < worst)
            {
                worst = value;
                name = candidate;
            }
        }
        if (worst >= 62)
        {
            var slant = Memories.MemorySlant(agent);
            if (slant > 0.2 && levels.Fun > 58) return new Emotion { Name = "cheerful", Strength = Math.Min(1, slant) };
            return new Emotion { Name = "content", Strength = Math.Max(0, Math.Min(1, (worst - 62) / 38)) };
        }
        return new Emotion { Name = name, Strength = Math.Max(0, Math.Min(1, (62 - worst) / 40)) };
    }
}

/// <summary>aging.ts</summary>
public static class Aging
{
    public const double DEFAULT_YEARS_PER_DAY = 1.0 / 365;
    public const double DEFAULT_ADULT_YEARS = 32;

    static readonly Dictionary<string, double> KNOWN_AGE = new() { ["mira"] = 29, ["jonah"] = 31, ["adele"] = 44, ["ren"] = 27, ["soren"] = 36, ["maren"] = 41, ["tess"] = 33, ["hugo"] = 52 };

    public static double KnownAge(string id) => KNOWN_AGE.TryGetValue(id, out var age) ? age : DEFAULT_ADULT_YEARS;

    public static double YearsOf(Agent agent)
    {
        var years = agent.AgeYears;
        if (double.IsFinite(years) && years >= 0) return years;
        return KnownAge(agent.Id);
    }

    public static string LifeStageOf(double years)
    {
        if (years < 18) return "child";
        if (years < 65) return "adult";
        return "elder";
    }

    public static string StageLabel(string stage) => stage == "child" ? "Child" : stage == "elder" ? "Elder" : "Adult";

    public static void SetAgeSpeed(World world, double yearsPerDay) => world.AgeYearsPerDay = CleanAgeSpeed(yearsPerDay);

    public static double CleanAgeSpeed(double? value)
    {
        if (value != null && double.IsFinite(value.Value) && value.Value >= 0) return value.Value;
        return DEFAULT_YEARS_PER_DAY;
    }

    public static void CleanAgentLife(Agent agent)
    {
        agent.AgeYears = YearsOf(agent);
        agent.LifeStage = LifeStageOf(agent.AgeYears);
    }

    public static void AgePeople(World world, double simMinutes)
    {
        var speed = world.AgeYearsPerDay;
        if (!double.IsFinite(speed) || speed <= 0 || !double.IsFinite(simMinutes) || simMinutes <= 0) return;
        // The lane's own calendar runs each stage at its own pace; any speed set by hand is kept to as it is.
        var stages = Lifespan.On(world);
        var gained = (simMinutes / 1440) * speed;
        foreach (var agent in world.Agents)
        {
            var beforeYears = YearsOf(agent);
            if (stages) gained = (simMinutes / 1440) * Lifespan.YearsPerDay(world, beforeYears);
            var before = !string.IsNullOrEmpty(agent.LifeStage) ? agent.LifeStage : LifeStageOf(beforeYears);
            agent.AgeYears = beforeYears + gained;
            var after = LifeStageOf(agent.AgeYears);
            agent.LifeStage = after;
            if (after == before) continue;
            var first = agent.Name.Split(' ')[0];
            if (first.Length == 0) first = agent.Name;
            var article = after == "child" ? "a" : "an";
            Memories.RecordMemory(world, agent, new MemoryInput
            {
                Text = $"{first} is {article} {after} now",
                Participants = new List<string> { agent.Id },
                Place = agent.HomeChunkId,
                Weight = 70,
            });
        }
    }
}
