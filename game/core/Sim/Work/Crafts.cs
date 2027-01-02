using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>What a level of a skill brings, for the panel. Every line is something the rules do.</summary>
public sealed record SkillPerk(int Level, string Line);

/// <summary>
/// Things to do that make something or make somebody better: painting, singing, herbs, carving, preserves,
/// exercise, the accounts, and mending what broke. Shown on the pieces they are done at, beside
/// <see cref="LiveOffers"/>. What comes out goes by skill and mood.
/// </summary>
public static class Crafts
{
    public const string PAINT = "Paint a picture", SING = "Sing along", BUSK = "Sing for passers-by", HERBS = "Pick a basket of herbs", CARVE = "Carve something small",
        PRESERVE = "Put up preserves", EXERCISE = "Exercise", ACCOUNTS = "Do the accounts";
    /// <summary>Sittings to a painting, and to a story.</summary>
    public const double SITTINGS = 3;
    const double HERB_DAYS = 3, ACCOUNT_DAYS = 4;

    static readonly string[] MENDED = { "washer", "dryer", "shower", "tub", "sink", "toilet", "television", "stereo", "radio", "counter", "larder", "cupboard", "phone", "grill" };

    static readonly (string Fixture, ObjectOffer Offer)[] ALL = new (string, ObjectOffer)[]
    {
        ("desk", new("paint", PAINT, "work", "work", 28)),
        ("easel", new("paint", PAINT, "work", "craft", 28)),
        ("desk", new("accounts", ACCOUNTS, "work", "work", 12)),
        ("stereo", new("sing", SING, "work", "strum", 12)),
        ("radio", new("sing", SING, "work", "strum", 12)),
        ("bench", new("busk", BUSK, "work", "strum", 24)),
        ("plant", new("herbs", HERBS, "work", "craft", 8)),
        ("counter", new("carve", CARVE, "work", "craft", 22)),
        ("counter", new("preserve", PRESERVE, "work", "craft", 18)),
        ("bed", new("exercise", EXERCISE, "work", "exercise", 14)),
    }.Concat(MENDED.SelectMany((fixture) => new (string, ObjectOffer)[]
    {
        (fixture, new("mend", Upkeep.MEND, "work", "craft", 16)),
        (fixture, new("service", Upkeep.SERVICE, "work", "craft", 8)),
    })).ToArray();

    public static IEnumerable<(string Fixture, ObjectOffer Offer)> EveryOffer => ALL;

    static bool Shows(World world, Agent agent, SimObject obj, string id)
    {
        var home = obj.ChunkId == agent.HomeChunkId;
        if (id == "mend") return !LifeStages.Young(agent.Life!.Stage) && Upkeep.Broken(world, obj.Id) && (home || Selling.TakenJob(world, agent, obj.Id) != null);
        if (id == "busk") return !obj.ChunkId.EndsWith("-house", StringComparison.Ordinal) && Skills.Level(agent, "music") >= 1;
        if (!home) return false;
        return id switch
        {
            "service" => Skills.Level(agent, "handiness") >= 1 && !Upkeep.Broken(world, obj.Id) && Upkeep.Worn(world, obj.Id) >= 30,
            "accounts" => Skills.Level(agent, "logic") >= 1 && !LifeStages.Young(agent.Life!.Stage) && !Works.Did(world, "accounts:" + agent.HouseholdId, ACCOUNT_DAYS),
            "herbs" => !Works.Did(world, "herbs:" + obj.Id, HERB_DAYS - (Skills.Level(agent, "gardening") >= 3 ? 1 : 0)),
            "carve" => Skills.Level(agent, "handiness") >= 2,
            "preserve" => Skills.Level(agent, "cooking") >= 2 && obj.Servings is not <= 0 && !Works.Did(world, "preserve:" + agent.Id),
            _ => LifeStages.StageOf(agent) != "child" || id != "paint",
        };
    }

    internal static void For(World world, Agent agent, SimObject obj, List<ObjectOffer> list)
    {
        if (!Works.On(world)) return;
        var fixture = ObjectActions.FixtureOf(obj);
        foreach (var (on, offer) in ALL) if (on == fixture && Shows(world, agent, obj, offer.Id)) list.Add(offer);
    }

    /// <summary>How something made comes out, 0..1: the skill, the mood, and the day's luck.</summary>
    public static double Quality(World world, Agent agent, string skill) => Math.Clamp(
        0.14 + Skills.Level(agent, skill) * 0.13 + Math.Clamp(MoodNow(world, agent), -40, 40) / 40 * 0.1 + (Life.Hash(world, agent.Id, "craft-" + skill, Life.Now(world)) - 0.5) * 0.24, 0, 1);

    /// <summary>The mood as things stand this moment, not as last taken.</summary>
    internal static double MoodNow(World world, Agent agent)
    {
        if (agent.Life == null) return 0;
        Moods.EmotionOf(Moods.Compute(world, agent), out var mood);
        return mood;
    }

    /// <summary>Practice at home: the better they are, the less another go at it teaches.</summary>
    internal static void Learn(World world, Agent agent, string skill, double amount)
    {
        var practice = amount * Fresh(world, agent, skill) / (1 + 0.3 * Skills.Level(agent, skill));
        if (Skills.HomePractice(world, agent, skill, practice)) LiveOffers.LevelUp(world, agent, skill);
    }

    /// <summary>The first time in a day teaches the most.</summary>
    static double Fresh(World world, Agent agent, string what)
    {
        var key = $"{what}:{agent.Id}";
        var again = Works.Did(world, key);
        Works.Note(world, key);
        return again ? 0.15 : 1;
    }

    static void Say(World world, Agent agent, string line)
    {
        if (agent.Role == "player") Actions.Notify(world, line);
    }

    /// <summary>A sitting at something that takes several. Returns how well it went when it is done.</summary>
    static double? Sat(World world, Agent agent, double quality)
    {
        var works = Works.State(world);
        works.Sittings[agent.Id] = (works.Sittings.TryGetValue(agent.Id, out var sat) ? sat : 0) + 1;
        works.SittingsWent[agent.Id] = (works.SittingsWent.TryGetValue(agent.Id, out var went) ? went : 0) + quality;
        if (works.Sittings[agent.Id] < SITTINGS) return null;
        var mean = works.SittingsWent[agent.Id] / works.Sittings[agent.Id];
        works.Sittings.Remove(agent.Id);
        works.SittingsWent.Remove(agent.Id);
        return mean;
    }

    static readonly string[] SUBJECTS = { "the lane in rain", "the harbour", "a bowl of pears", "the old bridge", "an empty chair", "the orchard", "somebody asleep", "the ferry at dusk" };
    static readonly string[] SHAPES = { "wooden bird", "spoon", "toy boat", "small box", "fox" };

    static string Pick(World world, Agent agent, string[] from) => from[(int)(Life.Hash(world, agent.Id, "subject", Life.Now(world)) * from.Length) % from.Length];

    /// <summary>A use is done: what it wore, what it made, what it taught. From <see cref="LiveOffers.OnFinished"/>.</summary>
    internal static void Finished(World world, Agent agent, string clip, SimObject? obj, string? label)
    {
        if (obj == null || !Works.On(world) || agent.Life == null) return;
        if (Workouts.Of(label) is { } workout) Workouts.Done(world, agent, obj, workout);
        if (Club.Is(obj))
        {
            if (label == EXERCISE) Exercised(world, agent);
            Club.Finished(world, agent, obj, clip, label);
            return;
        }
        if (label == LiveOffers.WRITE && Skills.Level(agent, "writing") >= 1) Wrote(world, agent);
        switch (label)
        {
            case Upkeep.MEND:
                var job = Selling.TakenJob(world, agent, obj.Id);
                Upkeep.Mended(world, agent, obj, false);
                if (job != null && !Upkeep.Broken(world, obj.Id)) Selling.Paid(world, agent, job);
                return;
            case Upkeep.SERVICE:
                Upkeep.Mended(world, agent, obj, true);
                return;
            case PAINT:
                var went = Sat(world, agent, Quality(world, agent, "painting"));
                Learn(world, agent, "painting", 4 * HomePurse.Practice(world, obj));
                if (went is not { } quality)
                {
                    Say(world, agent, "The picture is coming along");
                    return;
                }
                var picture = Selling.Make(world, agent, "painting", $"Painting of {Pick(world, agent, SUBJECTS)}", quality);
                Life.AddMoodlet(world, agent, "made", quality >= 0.55 ? "Painted something good" : "Finished a picture", 3 + Math.Round(quality * 6), "happy", 720);
                Life.Remember(world, agent, "made", $"Finished a {Selling.Word(quality)} painting", null, 0.4, 32);
                Say(world, agent, $"Finished: a {Selling.Word(quality)} {char.ToLowerInvariant(picture.Label[0])}{picture.Label[1..]}");
                return;
            case SING:
                Learn(world, agent, "music", 3);
                Life.AddMoodlet(world, agent, "sang", "Sang at the top of their voice", 2 + Skills.Level(agent, "music"), "happy", 240);
                return;
            case ObjectActions.GUITAR:
                Learn(world, agent, "music", 3);
                return;
            case BUSK:
                Busked(world, agent);
                return;
            case HERBS:
                Works.Note(world, "herbs:" + obj.Id);
                var basket = Quality(world, agent, "gardening");
                Selling.Make(world, agent, "basket", "Basket of herbs", basket);
                Learn(world, agent, "gardening", 4);
                Say(world, agent, $"A {Selling.Word(basket)} basket of herbs, to sell within three days");
                return;
            case CARVE:
                var carved = Quality(world, agent, "handiness");
                var shape = Pick(world, agent, SHAPES);
                Selling.Make(world, agent, "carving", $"Carved {shape}", carved);
                Learn(world, agent, "handiness", 3);
                Say(world, agent, $"A {Selling.Word(carved)} carved {shape}");
                return;
            case PRESERVE:
                Works.Note(world, "preserve:" + agent.Id);
                if (obj.Servings is > 0) obj.Servings = Math.Max(0, obj.Servings.Value - 1);
                var jar = Quality(world, agent, "cooking");
                Selling.Make(world, agent, "preserve", "Jars of preserves", jar);
                Learn(world, agent, "cooking", 3);
                Say(world, agent, $"{Selling.Word(jar)[..1].ToUpperInvariant()}{Selling.Word(jar)[1..]} preserves, put up in jars");
                return;
            case EXERCISE:
                Exercised(world, agent);
                return;
            case ACCOUNTS:
                Works.Note(world, "accounts:" + agent.HouseholdId);
                Learn(world, agent, "logic", 3);
                Say(world, agent, $"The accounts are straight: {JsNumber.Format(Math.Round(AccountsOff(world, agent.HouseholdId) * 100))}% off dues and rates for four days");
                return;
        }
        if (clip == "water") Learn(world, agent, "gardening", 1.5);
        Upkeep.Used(world, agent, obj);
    }

    static void Exercised(World world, Agent agent)
    {
        Learn(world, agent, "fitness", 3);
        agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy - 6);
        Life.AddMoodlet(world, agent, "exercised", "Good and stretched", 2 + Skills.Level(agent, "fitness"), "happy", 360);
    }

    static void Wrote(World world, Agent agent)
    {
        // Pages add up over the days it takes.
        var key = "pages:" + agent.Id;
        if (!Works.Did(world, key, 1) && Life.Hash(world, agent.Id, "pages", Works.Today(world)) < 0.4 + 0.1 * Skills.Level(agent, "writing"))
        {
            var quality = Quality(world, agent, "writing");
            Selling.Make(world, agent, "story", "Story for the paper", quality);
            Say(world, agent, $"A {Selling.Word(quality)} story, ready to sell");
        }
        Works.Note(world, key);
    }

    static void Busked(World world, Agent agent)
    {
        var level = Skills.Level(agent, "music");
        var near = world.Agents.Where((other) => other.Id != agent.Id && JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) < 9).ToList();
        var fresh = Fresh(world, agent, "busk");
        Learn(world, agent, "music", 4);
        agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + 6 + near.Count * 2);
        foreach (var other in near) SocialModel.Nudge(world, other.Id, agent.Id, ("familiarity", 2), ("friendship", level >= 2 ? 1 : 0));
        var tips = Math.Floor((1 + level + Math.Min(near.Count, 8) * (0.4 + 0.35 * level)) * fresh);
        if (!(tips > 0)) return;
        Link.DepositWage(world, agent, tips);
        Feedback.Money(world, agent.Id, tips, "Tips");
        Say(world, agent, $"{JsNumber.Format(tips)} marks in the hat");
    }

    /// <summary>The part taken off dues and rates while the accounts are straight.</summary>
    public static double AccountsOff(World world, string householdId)
    {
        if (!Works.Did(world, "accounts:" + householdId, ACCOUNT_DAYS)) return 0;
        var best = 0;
        foreach (var agent in world.Agents) if (agent.HouseholdId == householdId) best = Math.Max(best, Skills.Level(agent, "logic"));
        return 0.08 * best;
    }

    // ---- lessons -----------------------------------------------------------------------------------

    public static double LessonMarks(Agent agent, string skill) => 18 + 8 * Skills.Level(agent, skill);

    /// <summary>Marks for a skill: an hour with somebody who knows, every other day.</summary>
    public static string LessonWhy(World world, Agent agent, string skill) =>
        !Works.On(world) || !Skills.Known(skill) || agent.Life == null ? "There are no lessons to be had"
        : Skills.Points(agent, skill) >= 100 ? "There is nobody left who could teach them"
        : Works.Did(world, "lesson:" + agent.Id, 2) ? "A lesson every other day is plenty"
        : Upkeep.Purse(world, agent.HouseholdId) < LessonMarks(agent, skill) ? "The purse is short" : "";

    public static (bool Ok, string Line) Lesson(World world, Agent agent, string skill)
    {
        if (LessonWhy(world, agent, skill) is { Length: > 0 } why) return (false, why);
        if (!Link.SpendPurse(world, agent, LessonMarks(agent, skill), agent.HomeChunkId, "lesson")) return (false, "The purse is short");
        Works.Note(world, "lesson:" + agent.Id);
        // A paid lesson already has a two-day cooldown, separate from home practice.
        if (Skills.Practice(agent, skill, 8 / (1 + 0.3 * Skills.Level(agent, skill)))) LiveOffers.LevelUp(world, agent, skill);
        return (true, $"A lesson in {Skills.Label(skill).ToLowerInvariant()}");
    }

    // ---- what the levels bring ---------------------------------------------------------------------

    public static SkillPerk[] Perks(string skill) => skill switch
    {
        "cooking" => new SkillPerk[] { new(1, "Meals come out better with each level"), new(2, "Can put up preserves to sell") },
        "charisma" => new SkillPerk[] { new(1, "Better prices, and a boss who listens"), new(3, "Can talk most people round at work") },
        "writing" => new SkillPerk[] { new(1, "Some days' pages are a story to sell"), new(3, "Writing lifts them far more") },
        "logic" => new SkillPerk[] { new(1, "Can do the accounts: less for dues and rates"), new(2, "Each level takes more off") },
        "handiness" => new SkillPerk[] { new(1, "Can look things over before they break, and mend for neighbours"), new(2, "No more shocks, and can carve to sell"), new(4, "Every mend holds") },
        "gardening" => new SkillPerk[] { new(1, "Better baskets with each level"), new(3, "Herbs grow back a day sooner") },
        "music" => new SkillPerk[] { new(1, "Can sing on the green for tips"), new(2, "Those who hear it like them for it") },
        "painting" => new SkillPerk[] { new(1, "Pictures sell for more with each level"), new(3, "Fine work, most days") },
        "fitness" => new SkillPerk[] { new(1, "Less worn out by a day's work with each level"), new(2, "Sticks out the long days at work") },
        _ => Array.Empty<SkillPerk>(),
    };

    // ---- on their own ------------------------------------------------------------------------------

    static readonly string[] LIKES = { "paint", "sing", "herbs", "exercise", "carve" };

    /// <summary>What a resident might do with an evening: mend what broke, or the thing they are fond of.</summary>
    internal static void Offer(World world, Agent agent, Action<double, Intent> consider)
    {
        if (!Works.On(world) || agent.Life == null || agent.Needs.Energy < 35 || agent.Needs.Hunger < 35) return;
        var likes = LIKES[(int)(Life.Hash(world, agent.Id, "likes", 0) * LIKES.Length) % LIKES.Length];
        var fun = 100 - (agent.Motives?.Fun ?? 60);
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || obj.Unreachable == true) continue;
            var broken = Upkeep.Broken(world, obj.Id);
            var fixture = ObjectActions.FixtureOf(obj);
            var id = broken ? "mend" : fixture switch { "desk" or "easel" => "paint", "stereo" or "radio" => "sing", "plant" => "herbs", "bed" or "mat" => "exercise", "treadmill" or "press" => Workouts.Own(agent, fixture)?.OfferId ?? "", "counter" => "carve", _ => "" };
            var machine = !broken && fixture is "treadmill" or "press";
            if (id.Length == 0 || !broken && (machine ? "exercise" : id) != likes || ObjectActions.ReservedBy(world, obj.Id, agent.Id) || !Shows(world, agent, obj, id)) continue;
            var far = JsMath.Hypot(agent.X - obj.UseX, agent.Z - obj.UseZ) * 0.35;
            if (broken)
            {
                if (Life.Hash(world, agent.Id, "tries", Works.Today(world)) < 0.35 + 0.15 * Skills.Level(agent, "handiness")) consider(24 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 12 - far, Intent.Use("work", obj.Id, "mend"));
            }
            else consider(6 + fun * 0.3 + (Works.Did(world, $"{(id == "sing" ? "music" : "fitness")}:{agent.Id}") ? -12 : 0) + (machine ? 4 : 0) - far, Intent.Use("work", obj.Id, id));
        }
    }
}
