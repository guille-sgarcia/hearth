using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// Long-term goals: what a person is living toward. The base sim's Goals (core/Sim/Goals.cs) are the next
// hour's business; these run for a week or three. A goal is three or four steps, each a plain question
// asked of the sim (a skill, a room's score, how two people feel, shifts kept, the purse), so any road
// that gets there counts. Some turn one of two ways, some can be lost, and the lane remembers how they
// ended (GoalForks.cs, core/Sim/Story/Endings.cs). Nothing here starts a scene.

/// <summary>One goal a person has held: which, about whom, and the steps already behind them. Kept when they turn to another.</summary>
public sealed class HeldGoal : JsObject
{
    /// <summary>"cook", or "mend:ren" for one about someone.</summary>
    public string Key { get; set; } = "";
    /// <summary>The sim minute it was first taken up.</summary>
    public double Since { get; set; }
    /// <summary>Indexes of the finished steps, in the order they were finished.</summary>
    public List<double> Done { get; set; } = new();
    /// <summary>The sim minute the last step was finished; null while it is open.</summary>
    public double? Finished { get; set; }
    /// <summary>A measure fixed when it was taken up (a day's pay, for saving), so the mark does not move.</summary>
    public double? Size { get; set; }
    /// <summary>Which way it went where it forks (<see cref="GoalFork"/>): "a" or "b", or null: not come to, or there is no fork. When, and since when the player has been asked.</summary>
    public string? Path { get; set; }
    public double? Turned { get; set; }
    public double? Asked { get; set; }
    /// <summary>How good everybody was at it when it turned to teaching: whoever could do it already was not taught.</summary>
    public Dictionary<string, double>? Before { get; set; }
    /// <summary>The sim minute it was lost for good, or null.</summary>
    public double? Failed { get; set; }
}

/// <summary>A person's goals, the perks they earned, and the counts the steps read that nothing else keeps.</summary>
public sealed class GoalBook : JsObject
{
    /// <summary>The key of the goal they are living toward now; null between goals.</summary>
    public string? Now { get; set; }
    public List<HeldGoal> Held { get; set; } = new();
    public List<string> Perks { get; set; } = new();
    public double Cooked { get; set; }
    /// <summary>Different days they cooked, wrote and studied on, and the last of each.</summary>
    public double CookDays { get; set; }
    public double WriteDays { get; set; }
    public double StudyDays { get; set; }
    public double? CookedOn { get; set; }
    public double? WroteOn { get; set; }
    public double? StudiedOn { get; set; }
    /// <summary>Times someone else sat down to their cooking and liked it.</summary>
    public double Fed { get; set; }
    public double Shifts { get; set; }
    public double Raises { get; set; }
    /// <summary>Gatherings hosted that at least two guests came to, and the most guests at one.</summary>
    public double Hosted { get; set; }
    public double Crowd { get; set; }
    /// <summary>Times they saw to a little one (core/Sim/Family/Care).</summary>
    public double Cared { get; set; }
    /// <summary>What the open step asks for next, as a want's kind and target (so wants and choices lean the same way).</summary>
    public string? NextKind { get; set; }
    public string? NextTarget { get; set; }
    public string? NextLabel { get; set; }
    /// <summary>A resident left to themselves takes up another goal after this sim minute.</summary>
    public double ChooseAt { get; set; }
}

/// <summary>A lasting gain from a goal, with the effect named in words the sim keeps to.</summary>
public sealed record PerkDef(string Id, string Label, string Effect);

public static class Perks
{
    public static readonly PerkDef[] ALL =
    {
        new("quick_study", "Quick study", "Every skill grows a quarter faster"),
        new("tidy_cook", "Tidy cook", "Cooking leaves hardly any mess"),
        new("sure_hand", "Sure hand", "Meals come out better"),
        new("homely", "House-proud", "The house stays tidy longer"),
        new("light_heart", "Light heart", "A little happier, always"),
        new("peacemaker", "Peacemaker", "Grudges with them fade faster"),
        new("warm_hello", "Warm hello", "New people warm to them faster"),
        new("open_door", "Open door", "More people come when they host"),
        new("well_placed", "Well thought of", "Shifts count for more, and raises come sooner"),
        new("good_with_money", "Good with money", "A mark more for each paid hour"),
    };

    public static PerkDef? Def(string id) => ALL.FirstOrDefault((perk) => perk.Id == id);

    public static bool Has(Agent? agent, string id) => agent?.Life?.Goals is { } book && book.Perks.Contains(id);

    public const double STUDY_RATE = 1.25;
    public const double COOK_QUALITY = 0.12;
    public const double TIDY_RATE = 0.6;
    public const double HEART = 4;
    public const double PEACE_PER_DAY = 2.5;
    /// <summary>How much more a kind word counts from someone who hardly knows them yet.</summary>
    public const double HELLO_RATE = 1.5;
    public const double HELLO_BELOW = 30;
    public const double DOOR_PULL = 14;
    public const double SHIFT_STANDING = 0.5;
    public const double RAISE_LUCK = 0.2;
}

/// <summary>What a step asks and what it gives. <c>Measure</c> is how far along (have, need); have ≥ need is done.</summary>
public sealed record GoalStep(
    string Label, Func<GoalView, (double Have, double Need)> Measure,
    Func<GoalView, (string Kind, string? Target, string Label)?>? Next = null, string? Perk = null, double Marks = 0);

/// <summary>A goal: its steps, who it suits, and how strongly it suggests itself (null when it does not fit them).</summary>
public sealed record GoalDef(
    string Id, Func<GoalView, string> Title, Func<GoalView, List<GoalStep>> Steps,
    Func<GoalView, (double Pull, string Why)?> Suits, string DoneLine, bool Targeted = false, string? After = null, bool PlayedOnly = false);

/// <summary>What a goal is read against: the world, the person, their book, and who it is about.</summary>
public sealed record GoalView(World World, Agent Me, GoalBook Book, Agent? Other, HeldGoal? Held)
{
    public string Name => Other != null ? Life.First(Other) : "";
    public DirectedFeelings Mine => SocialModel.Feelings(World, Me.Id, Other!.Id);
    public DirectedFeelings Theirs => SocialModel.Feelings(World, Other!.Id, Me.Id);
}

/// <summary>A goal on offer: its key, title, why it suits them, and the steps in words.</summary>
public sealed record GoalOffer(string Key, string Title, string Why, IReadOnlyList<string> Steps, int Done);

/// <summary>One step as it stands.</summary>
public sealed record StepStand(string Label, bool Done, double Have, double Need, string Reward);

public static partial class LifeGoals
{
    /// <summary>Residents who have got nowhere in this many days turn to something else.</summary>
    const double GIVE_UP = 24 * 1440;
    const double REST_AFTER = 1440;

    // ---- the questions the steps ask

    static double Mean(GoalView v, string axis) => (v.Mine[axis] + v.Theirs[axis]) / 2;
    static double Least(GoalView v, string axis) => Math.Min(v.Mine[axis], v.Theirs[axis]);

    static IEnumerable<Agent> Neighbours(GoalView v) => v.World.Agents.Where((a) => a.Id != v.Me.Id && a.HouseholdId != v.Me.HouseholdId);

    static double Known(GoalView v) => Neighbours(v).Count((a) => SocialModel.Feelings(v.World, v.Me.Id, a.Id).Familiarity >= 22);

    static double PairFriendship(World world, string a, string b) =>
        (SocialModel.Feelings(world, a, b).Friendship + SocialModel.Feelings(world, b, a).Friendship) / 2;

    static double Friends(GoalView v) => v.World.Agents.Count((a) => a.Id != v.Me.Id && PairFriendship(v.World, v.Me.Id, a.Id) >= 48);

    static double Purse(GoalView v) => v.World.Economy?.Households.FirstOrDefault((h) => h.Id == v.Me.HouseholdId)?.Marks ?? v.Me.Money;

    static List<Building.RoomScore> RoomsOf(GoalView v) => HomeRooms.Of(v.World, v.Me.HomeChunkId).Where((r) => r.Kind != "hall").ToList();

    /// <summary>The best of the rooms people live in (a bathroom is too easily bright to count).</summary>
    static double BestRoom(GoalView v) => RoomsOf(v).Where((r) => r.Kind != "bathroom").Select((r) => r.Score).DefaultIfEmpty(0).Max();
    static double WorstRoom(GoalView v) => RoomsOf(v) is { Count: > 0 } rooms ? rooms.Min((r) => r.Score) : -5;

    static Household? Home(GoalView v) => v.World.Households.FirstOrDefault((h) => h.Id == v.Me.HouseholdId);
    static string HomeName(GoalView v) => Home(v)?.Name ?? "home";
    static bool Shares(GoalView v) => Home(v) is { } home && home.MemberIds.Count >= 2;

    static bool HasPiece(GoalView v, params string[] fixtures) =>
        v.World.Objects.Any((o) => o.ChunkId == v.Me.HomeChunkId && fixtures.Contains(ObjectActions.FixtureOf(o)));

    static Economy.Career? CareerOf(GoalView v)
    {
        var job = Life.EconomyHomeOf(v.World, v.Me.Id)?.Employments.FirstOrDefault((j) => j.CharacterId == v.Me.Id);
        return job == null ? null : Careers.CareerOf(job.CareerId);
    }

    static string WorkPlace(GoalView v) => CareerOf(v) is { } career ? Life.WorkName(career.Id) : "work";

    /// <summary>The next rung exists (or they already climbed one).</summary>
    static bool Ladder(GoalView v) => v.Book.Raises >= 1 || CareerOf(v) is { } career && Life.JobStep(v.World, v.Me.Id) + 1 < career.Steps.Count;

    /// <summary>What the household's jobs bring in on a working day: the measure a saver saves against.</summary>
    static double DaysPay(World world, Agent agent)
    {
        double total = 0;
        foreach (var job in world.Economy?.Households.FirstOrDefault((h) => h.Id == agent.HouseholdId)?.Employments ?? new List<Economy.Employment>())
        {
            var career = Careers.CareerOf(job.CareerId);
            var step = career?.Steps.ElementAtOrDefault((int)Math.Max(0, job.StepIndex));
            if (career == null || step == null || !(step.BlockSimSeconds > 0)) continue;
            total += step.Marks * Math.Floor((career.ShiftEndSeconds - career.ShiftStartSeconds) / step.BlockSimSeconds);
        }
        return Math.Max(12, total);
    }

    static double Round10(double value) => Math.Max(10, Math.Round(value / 10) * 10);

    static double SaveFor(GoalView v, double days) => Round10((v.Held?.Size ?? DaysPay(v.World, v.Me)) * days);

    static Agent? Stranger(GoalView v) => Neighbours(v).Where((a) => Life.FeudOf(v.World, v.Me.Id, a.Id) == "")
        .OrderBy((a) => SocialModel.Feelings(v.World, v.Me.Id, a.Id).Familiarity >= 22 ? 1 : 0)
        .ThenByDescending((a) => SocialModel.Feelings(v.World, v.Me.Id, a.Id).Familiarity).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();

    static Agent? NearFriend(GoalView v) => v.World.Agents.Where((a) => a.Id != v.Me.Id && PairFriendship(v.World, v.Me.Id, a.Id) < 48 && Life.FeudOf(v.World, v.Me.Id, a.Id) == "")
        .OrderByDescending((a) => PairFriendship(v.World, v.Me.Id, a.Id)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();

    // ---- what a step leans them toward (a want)

    static (string, string?, string)? Cook(GoalView v) => ("cook", null, "Cook something good");
    static (string, string?, string)? Tidy(GoalView v) => ("fix_house", null, "Fix up the house");
    static (string, string?, string)? TalkTo(GoalView v) => ("talk", v.Other!.Id, $"Talk to {v.Name}");
    static (string, string?, string)? MakeUp(GoalView v) => ("make_up", v.Other!.Id, $"Make up with {v.Name}");
    static (string, string?, string)? Shift(GoalView v) => ("shift", null, $"Keep the shift at the {WorkPlace(v)}");
    static (string, string?, string)? Raise(GoalView v) => ("promotion", null, "Get promoted");
    static (string, string?, string)? Host(GoalView v) => ("host", null, "Have people round");
    static (string, string?, string)? Meet(GoalView v) => Stranger(v) is { } who ? ("meet_new", who.Id, $"Get to know {Life.First(who)}") : null;
    static (string, string?, string)? Befriend(GoalView v) => NearFriend(v) is { } who ? ("talk", who.Id, $"Talk to {Life.First(who)}") : null;
    static (string, string?, string)? Charm(GoalView v) =>
        v.World.Agents.Where((a) => a.Id != v.Me.Id && SocialModel.Feelings(v.World, a.Id, v.Me.Id).Friendship < WARM && Life.FeudOf(v.World, v.Me.Id, a.Id) == "")
            .OrderByDescending((a) => SocialModel.Feelings(v.World, a.Id, v.Me.Id).Friendship).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault() is { } who
            ? ("talk", who.Id, $"Talk to {Life.First(who)}") : null;
    static (string, string?, string)? Company(GoalView v) =>
        v.World.Agents.Where((a) => a.Id != v.Me.Id).OrderByDescending((a) => PairFriendship(v.World, v.Me.Id, a.Id)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault() is { } who
            ? ("talk", who.Id, $"Talk to {Life.First(who)}") : null;

    static (string, string?, string)? Courting(GoalView v) => Life.RomanceOf(v.World, v.Me.Id, v.Other!.Id) switch
    {
        "flirting" => ("kiss", v.Other!.Id, $"Kiss {v.Name}"),
        "dating" => ("partner", v.Other!.Id, $"Ask {v.Name} to be partners"),
        "partners" or "living" => null,
        _ => ("date", v.Other!.Id, $"Flirt with {v.Name}"),
    };

    /// <summary>How many have begun to like them (the other's own feeling, a good way short of friends).</summary>
    static double Warm(GoalView v) => v.World.Agents.Count((a) => a.Id != v.Me.Id && SocialModel.Feelings(v.World, a.Id, v.Me.Id).Friendship >= WARM);
    const double WARM = 20;

    static double Points(GoalView v, string skill) => Math.Floor(Skills.Points(v.Me, skill));

    static GoalStep SkillStep(string skill, int level, Func<GoalView, (string, string?, string)?> next, string? perk = null, double marks = 0) =>
        new($"{Skills.Label(skill)} level {level}", (v) => (Points(v, skill), level * 20), next, perk, marks);

    static int Along(GoalView v, string skill) => Skills.Level(v.Me, skill);

    static double Axis(double? trait) => Needs.TraitAxis(trait, 0.5);

    static (double, string)? SkillSuits(GoalView v, string skill, bool can, double leaning, string leaningWhy)
    {
        if (!can) return null;
        var level = Along(v, skill);
        return (8 + leaning * 18 + level * 5, level >= 1 ? $"{Skills.Label(skill)} is already at {level}" : leaningWhy);
    }

    static double Romance(GoalView v) => Life.RomanceOf(v.World, v.Me.Id, v.Other!.Id) switch { "flirting" => 1, "dating" => 2, "partners" => 3, "living" => 4, _ => 0 };

    static double Raising(GoalView v) => Family.ChildrenOf(v.World, v.Me.Id).Count((child) => child.Died == null);

    static double Thriving(GoalView v) => Family.ChildrenOf(v.World, v.Me.Id).Count((child) =>
        v.World.Agents.FirstOrDefault((a) => a.Id == child.Id) is { } grown && (Grown.Is(grown) || grown.Life?.Youth?.Grade >= 65));

    // ---- the goals

    public static readonly GoalDef[] ALL =
    {
        new("cook", (_) => "Become the lane's best cook", (v) => new()
        {
            new("Cook 3 meals", (x) => (x.Book.Cooked, 3), Cook),
            SkillStep("cooking", 2, Cook, "tidy_cook"),
            Shares(v) ? new("Cook 10 meals someone else enjoys", (x) => (x.Book.Fed, 10), (_) => ("cook", null, "Cook for the household"), Marks: 12)
                : new("Cook on 7 different days", (x) => (x.Book.CookDays, 7), Cook, Marks: 12),
            new("Cooking level 4, and nobody on the lane better", (x) => (Points(x, "cooking"), Math.Max(80, Math.Floor(x.World.Agents.Where((a) => a.Id != x.Me.Id).Max((a) => (double?)Skills.Points(a, "cooking")) ?? 0))), Cook, "sure_hand"),
        }, (v) => SkillSuits(v, "cooking", HasPiece(v, "larder", "counter", "cupboard"), Axis(v.Me.Traits.Neatness) * 0.5 + Axis(v.Me.Traits.Diligence) * 0.5, "Patient, and good with their hands"),
            "is the best cook on the lane"),

        new("home", (v) => $"Make a real home of {HomeName(v)}", (v) => new()
        {
            new("Have the house really tidy", (x) => (Math.Floor(Life.TidyOf(x.World, x.Me.HouseholdId)), 80), Tidy),
            new($"Own {HomeName(v)}", (x) => (Home(x)?.Tenure == "own" ? 1 : 0, 1), Marks: 10),
            new("A room to live in that feels wonderful (3 or more)", (x) => (BestRoom(x), 3), Perk: "homely"),
            // (The last of the three waits for the house to be right.)
            new("Host 3 gatherings, the house feeling good all through (2 or more)", (x) => (HomeRooms.HouseScore(x.World, x.Me.HomeChunkId) >= 2 ? x.Book.Hosted : Math.Min(2, x.Book.Hosted), 3), Host, "light_heart"),
        }, (v) => HomeRooms.HouseScore(v.World, v.Me.HomeChunkId) >= 2 && Home(v)?.Tenure == "own" ? null
            : (16 + Axis(v.Me.Traits.Neatness) * 16, WorstRoom(v) < 0 ? "One of the rooms here is hard to be in" : Home(v)?.Tenure == "own" ? "The place is theirs, but still plain" : "They still pay rent on it"),
            "has made a real home of the place", PlayedOnly: true),

        new("mend", (v) => $"Mend things with {v.Name}", (v) => new()
        {
            new("Clear the air", (x) => (100 - Math.Ceiling(Math.Max(x.Mine.Resentment, x.Theirs.Resentment)), 85), MakeUp),
            new($"Trust between them again", (x) => (Math.Floor(Least(x, "trust")), 42), TalkTo, Marks: 6),
            new($"Friends with {v.Name}", (x) => (Math.Floor(Mean(x, "friendship")), 50), TalkTo, "peacemaker"),
        }, (v) =>
        {
            var sore = Math.Max(v.Mine.Resentment, v.Theirs.Resentment);
            var feud = Life.FeudOf(v.World, v.Me.Id, v.Other!.Id);
            var hurt = v.Me.Memory.Any((m) => m.About == v.Other!.Id && m.Kind is "argument" or "broken_promise" or "drifted" or "feud" or "breakup" && (m.Slant ?? 0) < 0);
            if (sore < 20 && feud == "" && !hurt) return null;
            return (12 + sore * 0.35 + v.Mine.Familiarity * 0.1 + (SocialModel.IsKin(v.World, v.Me.Id, v.Other!.Id) ? 10 : 0),
                feud != "" ? $"They and {v.Name} are {feud}" : hurt ? $"Something {v.Name} did still stings" : $"There is bad blood with {v.Name}");
        }, "has mended things with {0}", Targeted: true),

        new("friend", (v) => $"Find a true friend in {v.Name}", (v) => new()
        {
            new($"Get to know {v.Name} well", (x) => (Math.Floor(Mean(x, "familiarity")), 34), TalkTo),
            new("Earn each other's trust", (x) => (Math.Floor(Least(x, "trust")), 48), TalkTo, "warm_hello"),
            new($"Be good friends with {v.Name}", (x) => (Math.Floor(Mean(x, "friendship")), 66), TalkTo, Marks: 10),
        }, (v) =>
        {
            if (Life.FeudOf(v.World, v.Me.Id, v.Other!.Id) != "" || Mean(v, "friendship") >= 60 || (Mean(v, "friendship") >= 40 && Least(v, "trust") >= 34)) return null;
            var same = v.Other.HouseholdId == v.Me.HouseholdId;
            return (6 + Mean(v, "friendship") * 0.3 + v.Mine.Familiarity * 0.1 + Axis(v.Me.Traits.Sociability) * 6 - (same ? 6 : 0),
                same ? "Under one roof, and still finding each other" : v.Mine.Familiarity < 22 ? $"{v.Name} is still nearly a stranger" : $"There is something easy about {v.Name}");
        }, "has a true friend in {0}", Targeted: true),

        new("love", (v) => $"Build a life with {v.Name}", (v) => new()
        {
            new($"Let {v.Name} know", (x) => (Romance(x), 1), Courting),
            new("Be a couple", (x) => (Romance(x), 2), Courting, Marks: 6),
            new("Be partners", (x) => (Romance(x), 3), Courting, "light_heart"),
        }, (v) =>
        {
            if (!LifeStages.RomanceFits(v.World, v.Me, v.Other!) || Life.Taken(v.World, v.Me.Id, v.Other!.Id) || Life.Taken(v.World, v.Other.Id, v.Me.Id)) return null;
            var at = Romance(v);
            if (at >= 3 || (at == 0 && v.Mine.Attraction < 40)) return null;
            // (Once it has started, it is what is on their mind.)
            return (14 + v.Mine.Attraction * 0.25 + at * 14, at >= 1 ? $"It has started with {v.Name}" : $"They keep thinking about {v.Name}");
        }, "and {0} are building a life together", Targeted: true),

        new("work", (v) => $"Rise at the {WorkPlace(v)}", (v) => new()
        {
            new("Keep 2 shifts", (x) => (x.Book.Shifts, 2), Shift),
            new("Be well thought of at work", (x) => (x.Me.Life!.Step > 0 ? 7 : Math.Floor(x.Me.Life!.Standing), 7), Shift, Marks: 15),
            Ladder(v) ? new("Earn a raise", (x) => (x.Book.Raises, 1), Raise, "well_placed")
                : new("Keep 10 shifts running", (x) => (x.Me.Life!.Streak, 10), Shift, "well_placed"),
        }, (v) => CareerOf(v) is not { } career || LifeStages.Young(v.Me.Life!.Stage) ? null
            : (12 + Axis(v.Me.Traits.Diligence) * 18, Ladder(v) ? $"There is a ladder to climb as {(career.Name.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(career.Name[0])) ? "an" : "a")} {career.Name.ToLowerInvariant()}" : $"The {WorkPlace(v)} needs someone to count on"),
            "has made their name at work"),

        new("street", (_) => "Bring the street together", (v) => new()
        {
            new("Know 3 of the neighbours", (x) => (Known(x), 3), Meet, "warm_hello"),
            new("Host a gathering that 2 guests come to", (x) => (x.Book.Hosted, 1), Host, Marks: 10),
            new("Have 2 friends on the lane", (x) => (Friends(x), 2), Befriend),
            new("Host a gathering with 3 guests", (x) => (x.Book.Crowd, 3), Host, "open_door"),
        }, (v) => v.Me.Life!.Stage == "child" ? null : (8 + Axis(v.Me.Traits.Sociability) * 24, Axis(v.Me.Traits.Sociability) >= 0.5 ? "Happiest with people around" : "The lane is full of people who hardly speak"),
            "has brought the street together"),

        new("listen", (_) => "Be someone people love to talk to", (_) => new()
        {
            new("Have 2 people warm to them", (x) => (Warm(x), 2), Charm),
            SkillStep("charisma", 1, Company),
            SkillStep("charisma", 2, Company, "warm_hello"),
            SkillStep("charisma", 3, Company, marks: 15),
        }, (v) => SkillSuits(v, "charisma", true, Axis(v.Me.Traits.Sociability) * 0.6 + Axis(v.Me.Traits.Playfulness) * 0.4, "Quick with a word, when they try"),
            "is someone people love to talk to"),

        new("write", (_) => "Write something worth reading", (_) => new()
        {
            SkillStep("writing", 1, (_) => ("write", null, "Write a few pages")),
            SkillStep("writing", 2, (_) => ("write", null, "Write a few pages"), "quick_study"),
            new("Write on 7 different days", (x) => (x.Book.WriteDays, 7), (_) => ("write", null, "Write a few pages"), Marks: 10),
            SkillStep("writing", 4, (_) => ("write", null, "Write a few pages"), marks: 30),
        }, (v) => SkillSuits(v, "writing", HasPiece(v, "desk"), (1 - Axis(v.Me.Traits.Sociability)) * 0.6 + (v.Me.Traits.NightOwl ? 0.4 : 0.1), v.Me.Traits.NightOwl ? "Up late, with a desk to hand" : "Keeps a good deal to themselves"),
            "has written something worth reading"),

        new("mind", (_) => "Learn how things work", (_) => new()
        {
            SkillStep("logic", 1, (_) => ("study", null, "Study a while")),
            SkillStep("logic", 2, (_) => ("study", null, "Study a while"), "quick_study"),
            new("Study on 7 different days", (x) => (x.Book.StudyDays, 7), (_) => ("study", null, "Study a while"), Marks: 10),
            SkillStep("logic", 4, (_) => ("study", null, "Study a while"), marks: 20),
        }, (v) => SkillSuits(v, "logic", HasPiece(v, "desk"), Axis(v.Me.Traits.Diligence) * 0.5 + (1 - Axis(v.Me.Traits.Playfulness)) * 0.4, "Likes to know why"),
            "knows how things work"),

        new("save", (_) => "Put something by", (v) => new()
        {
            new($"{JsNumber.Format(SaveFor(v, 2))} marks in the purse", (x) => (Math.Floor(Purse(x)), SaveFor(x, 2)), Shift),
            new($"{JsNumber.Format(SaveFor(v, 4))} marks in the purse", (x) => (Math.Floor(Purse(x)), SaveFor(x, 4)), Shift),
            new($"{JsNumber.Format(SaveFor(v, 7))} marks in the purse", (x) => (Math.Floor(Purse(x)), SaveFor(x, 7)), Shift, "good_with_money"),
        }, (v) => LifeStages.Young(v.Me.Life!.Stage) || CareerOf(v) == null ? null
            : (7 + Axis(v.Me.Traits.Diligence) * 10 + (Purse(v) < 30 ? 8 : 0), Purse(v) < 30 ? "The purse is thin" : "Careful by nature"),
            "has something put by"),

        // Families.
        new("family", (_) => "Raise a family", (v) => new()
        {
            new("A child of their own to raise", (x) => (Raising(x), 1), (x) => Life.PartnerOf(x.World, x.Me.Id) is { } who && Expect.Of(x.World, x.Me.Id) == null ? ("child", who, $"Talk to {Life.NameOf(x.World, who)} about a child") : null),
            new("See to a little one 15 times", (x) => (x.Book.Cared, 15), (_) => ("care", null, "Look after the little one"), "light_heart"),
            new("A child doing well at school, or grown", (x) => (Thriving(x), 1), Company, Marks: 20),
        }, (v) =>
        {
            if (!Family.On(v.World) || !Grown.Is(v.Me)) return null;
            if (Raising(v) > 0) return (26, "There is somebody small to raise");
            if (Life.PartnerOf(v.World, v.Me.Id) is not { } id || v.World.Agents.FirstOrDefault((a) => a.Id == id) is not { } partner || Life.RomanceOf(v.World, v.Me.Id, id) is not ("partners" or "living")) return null;
            return Expect.Leaning(v.World, v.Me, partner) >= Expect.LONGS ? (30, "They would love a child") : null;
        }, "has raised a family"),

        new("school", (_) => "Do well at school", (_) => new()
        {
            new("Go to school on 5 days", (x) => (x.Me.Life?.Youth?.SchoolDays ?? 5, 5)),
            new("Do the homework on 3 days", (x) => (x.Me.Life?.Youth?.HomeworkDays ?? 3, 3), (_) => ("homework", null, "Get the homework done")),
            new("Be among the best at school", (x) => (Math.Floor(x.Me.Life?.Youth?.Grade ?? 0), 75), (_) => ("homework", null, "Get the homework done"), "quick_study"),
        }, (v) => v.Me.Life?.Youth is { } youth && youth.Grade < 75 ? (14 + Axis(v.Me.Traits.Diligence) * 18, youth.Grade < 40 ? "School has been hard" : "They like to get things right") : null,
            "is doing well at school"),

        new("playmates", (_) => "Have friends of my own", (_) => new()
        {
            new("Play with somebody 5 times", (x) => (x.Me.Life?.Youth?.Played ?? 0, 5), Befriend),
            new("A friend outside the family", (x) => (x.World.Agents.Count((a) => a.HouseholdId != x.Me.HouseholdId && PairFriendship(x.World, x.Me.Id, a.Id) >= 40), 1), Befriend),
            new("Two good friends outside the family", (x) => (x.World.Agents.Count((a) => a.HouseholdId != x.Me.HouseholdId && PairFriendship(x.World, x.Me.Id, a.Id) >= 50), 2), Befriend, "warm_hello"),
        }, (v) => LifeStages.Young(v.Me.Life!.Stage) ? (12 + Axis(v.Me.Traits.Sociability) * 18, "They want people of their own") : null,
            "has friends of their own"),

        // What the first goals open.
        new("table", (_) => "Keep an open table", (v) => new()
        {
            Shares(v) ? new("Cook 25 meals someone else enjoys", (x) => (x.Book.Fed, 25), (_) => ("cook", null, "Cook for the household"), Marks: 15)
                : new("Cook on 14 different days", (x) => (x.Book.CookDays, 14), Cook, Marks: 15),
            SkillStep("cooking", 5, Cook, "homely"),
            new("Host a gathering with 4 guests", (x) => (x.Book.Crowd, 4), Host, "open_door"),
        }, (_) => (30, "The lane's best cook ought to have guests"), "keeps an open table", After: "cook"),

        new("showpiece", (v) => $"Make {HomeName(v)} the talk of the lane", (_) => new()
        {
            new("No room that feels poor (every one 1 or more)", (x) => (WorstRoom(x), 1), Marks: 15),
            new("A house that feels lovely all through (3 or more)", (x) => (HomeRooms.HouseScore(x.World, x.Me.HomeChunkId), 3), Perk: "homely"),
            new("Host a gathering with 4 guests", (x) => (x.Book.Crowd, 4), Host, "open_door"),
        }, (_) => (30, "A home this good should be seen"), "has the house everyone talks about", After: "home", PlayedOnly: true),

        new("pillar", (_) => "Be the one the lane leans on", (_) => new()
        {
            new("Have 4 friends on the lane", (x) => (Friends(x), 4), Befriend, "peacemaker"),
            new("Host 4 gatherings", (x) => (x.Book.Hosted, 4), Host, Marks: 20),
            SkillStep("charisma", 4, Company, "light_heart"),
        }, (_) => (30, "People already look their way"), "is the one the lane leans on", After: "street"),
    };

    public static GoalDef? Def(string? key) => key == null ? null : ALL.FirstOrDefault((goal) => goal.Id == key.Split(':')[0]);

    static string? TargetOf(string key) => key.IndexOf(':') is var at and >= 0 ? key[(at + 1)..] : null;

    // ---- reading a book

    static HeldGoal? HeldOf(GoalBook book, string? key) => key == null ? null : book.Held.FirstOrDefault((held) => held.Key == key);

    /// <summary>The view a goal is read through, or null when it is about someone who is gone or does not exist.</summary>
    static GoalView? See(World world, Agent agent, string key)
    {
        var def = Def(key);
        if (def == null || agent.Life == null) return null;
        var target = TargetOf(key);
        var other = target != null ? world.Agents.FirstOrDefault((a) => a.Id == target) : null;
        if (def.Targeted != (target != null) || (def.Targeted && (other == null || other.Id == agent.Id))) return null;
        var book = agent.Life.Goals ?? new GoalBook();
        return new GoalView(world, agent, book, other, HeldOf(book, key));
    }

    public static string? Current(Agent agent) => agent.Life?.Goals?.Now;

    public static string TitleOf(World world, Agent agent, string key) => See(world, agent, key) is { } view ? Def(key)!.Title(view) : "";

    /// <summary>The steps of a goal as they stand for this person.</summary>
    public static List<StepStand> StepsOf(World world, Agent agent, string key)
    {
        if (See(world, agent, key) is not { } view) return new List<StepStand>();
        var steps = StepsFor(Def(key)!, view, known: true);
        var list = new List<StepStand>();
        for (var i = 0; i < steps.Count; i++)
        {
            var (have, need) = steps[i].Measure(view);
            var done = view.Held?.Done.Contains(i) == true;
            var reward = steps[i].Perk is { } perk ? Perks.Def(perk)?.Label ?? "" : steps[i].Marks > 0 ? $"{JsNumber.Format(steps[i].Marks)} marks" : "";
            list.Add(new StepStand(steps[i].Label, done, done ? need : Math.Max(0, Math.Min(have, need)), need, reward));
        }
        // (Past a turning nothing is settled: it is said that there is one.)
        if (view.Held is { Path: null, Finished: null } && ForkOf(Def(key)!, view) is { } fork)
            list.Add(new StepStand($"Then a choice: {char.ToLowerInvariant(fork.FirstLabel[0])}{fork.FirstLabel[1..]}, or {char.ToLowerInvariant(fork.SecondLabel[0])}{fork.SecondLabel[1..]}", false, 0, 1, ""));
        return list;
    }

    /// <summary>The played household: whose goals the player picks, and who the pop-ups are about.</summary>
    public static bool Played(World world, Agent agent)
    {
        foreach (var other in world.Agents) if (other.Role == "player") return other.HouseholdId == agent.HouseholdId;
        return false;
    }

    /// <summary>
    /// Three to five goals that come from who they are: traits, skills, work, the people they know, the house.
    /// One already started and put down is always among them; one that is nearly all true already is not.
    /// </summary>
    public static List<GoalOffer> Suggest(World world, Agent agent, bool? played = null)
    {
        var rows = new List<(string Key, double Pull, string Why, List<string> Steps, int Done, string Title)>();
        if (agent.Life == null) return new List<GoalOffer>();
        var book = agent.Life.Goals ?? new GoalBook();
        var mine = played ?? Played(world, agent);
        var finished = book.Held.Count((held) => held.Finished != null);
        foreach (var def in ALL)
        {
            if (def.PlayedOnly && !mine) continue;
            // Left to themselves, half the lane would sooner nurse a grudge: feuds still happen.
            if (def.Id == "mend" && !mine && Life.Hash(world, agent.Id, "forgiving") >= 0.5) continue;
            if (def.After != null && !book.Held.Any((held) => held.Finished != null && held.Key == def.After)) continue;
            var keys = def.Targeted ? world.Agents.Where((a) => a.Id != agent.Id).Select((a) => $"{def.Id}:{a.Id}") : new[] { def.Id };
            var best = new List<(string Key, double Pull, string Why, List<string> Steps, int Done, string Title)>();
            foreach (var key in keys)
            {
                if (key == book.Now) continue;
                var held = HeldOf(book, key);
                if (held?.Finished != null || held != null && !Rested(world, held) || See(world, agent, key) is not { } view) continue;
                var suits = def.Suits(view);
                if (suits == null && held == null) continue;
                var steps = StepsFor(def, view);
                var open = steps.Where((step, i) => held?.Done.Contains(i) != true).Count((step) => step.Measure(view) is var (have, need) && have < need);
                // A goal that would finish itself is no goal.
                if (held == null && open < Math.Min(2, steps.Count)) continue;
                var begun = held is { Failed: null, Done.Count: > 0 };
                var pull = (suits?.Pull ?? 10) + Life.Hash(world, agent.Id, key, finished) * 8 + (begun ? 40 : 0);
                best.Add((key, pull, begun || suits == null ? held?.Failed != null ? "It went wrong before. It need not again" : $"Taken up before: {held?.Done.Count ?? 0} of {steps.Count} done" : suits.Value.Why, steps.Select((s) => s.Label).ToList(), held?.Done.Count ?? 0, def.Title(view)));
            }
            JsMath.StableSort(best, (a, b) => b.Pull - a.Pull);
            // One of a kind, and a second only to make up the numbers.
            for (var i = 0; i < Math.Min(2, best.Count); i++) rows.Add(i == 0 || best[i].Done > 0 ? best[i] : best[i] with { Pull = best[i].Pull - 100 });
        }
        JsMath.StableSort(rows, (a, b) => b.Pull - a.Pull);
        var most = Math.Max(3, Math.Min(5, rows.Count((row) => row.Pull > 0)));
        return rows.Take(most).Select((row) => new GoalOffer(row.Key, row.Title, row.Why, row.Steps, row.Done)).ToList();
    }

    // ---- choosing and changing

    /// <summary>Take up a goal (or, with null, put the present one down). What was done toward the others is kept.</summary>
    public static bool Choose(World world, Agent agent, string? key)
    {
        if (agent.Life == null) return false;
        if (key != null && (See(world, agent, key) == null || HeldOf(agent.Life.Goals ?? new(), key) is { } was && (was.Finished != null || !Rested(world, was)))) return false;
        var book = agent.Life.Goals ??= new GoalBook();
        if (book.Now == key) return key != null;
        // The last goal's own want goes with it, unless it is pinned.
        agent.Life.Wants.RemoveAll((want) => !want.Pinned && want.Kind == book.NextKind && want.Target == book.NextTarget);
        book.Now = key;
        (book.NextKind, book.NextTarget, book.NextLabel) = (null, null, null);
        if (key == null) return true;
        // (One that was lost is begun again from nothing.)
        if (HeldOf(book, key) is { Failed: not null } lost) book.Held.Remove(lost);
        if (HeldOf(book, key) == null)
        {
            book.Held.Add(new HeldGoal { Key = key, Since = Life.Now(world), Size = Def(key)!.Id == "save" ? DaysPay(world, agent) : null });
        }
        Aim(world, agent);
        if (book.NextKind != null) Wants.Offer(world, agent, book.NextKind, book.NextTarget, book.NextLabel ?? "", true);
        return true;
    }

    /// <summary>Set what the first open step asks for next.</summary>
    static void Aim(World world, Agent agent)
    {
        var book = agent.Life!.Goals!;
        (book.NextKind, book.NextTarget, book.NextLabel) = (null, null, null);
        if (book.Now == null || See(world, agent, book.Now) is not { } view) return;
        var steps = StepsFor(Def(book.Now)!, view, known: true);
        for (var i = 0; i < steps.Count; i++)
        {
            if (view.Held?.Done.Contains(i) == true || steps[i].Next?.Invoke(view) is not { } next) continue;
            (book.NextKind, book.NextTarget, book.NextLabel) = next;
            return;
        }
    }

    // ---- running

    /// <summary>Once a sim minute for the played household, every half hour for everyone: what has come true, and who needs a goal.</summary>
    public static void Tick(World world, bool halfHour)
    {
        string? home = null;
        foreach (var agent in world.Agents) if (agent.Role == "player") { home = agent.HouseholdId; break; }
        foreach (var agent in world.Agents)
        {
            var played = home != null && agent.HouseholdId == home;
            if (!played && !halfHour) continue;
            if (halfHour && !played) ChooseAlone(world, agent);
            if (agent.Life?.Goals?.Now == null) continue;
            Check(world, agent, played);
            if (halfHour && agent.Life.Goals.Now != null) Aim(world, agent);
        }
    }

    /// <summary>The goal of the romance they are in the first steps of, if there is one to build on.</summary>
    static string? Started(World world, Agent agent)
    {
        foreach (var bond in world.Life!.Bonds)
        {
            if (bond.Romance is not ("flirting" or "dating") || (bond.A != agent.Id && bond.B != agent.Id)) continue;
            var key = $"love:{(bond.A == agent.Id ? bond.B : bond.A)}";
            if (See(world, agent, key) is { } view && Def(key)!.Suits(view) != null) return key;
        }
        return null;
    }

    static void ChooseAlone(World world, Agent agent)
    {
        var life = agent.Life;
        if (life == null) return;
        var now = Life.Now(world);
        var book = life.Goals;
        if (book?.Now != null)
        {
            var gone = See(world, agent, book.Now) == null;
            // A romance that has started comes before the rest, once: the other goal keeps what was done.
            if (!gone && Started(world, agent) is { } heart && HeldOf(book, heart) == null)
            {
                Choose(world, agent, heart);
                return;
            }
            var held = HeldOf(book, book.Now);
            if (!gone && (held == null || now - held.Since < GIVE_UP)) return;
            if (!gone && held != null) held.Since = now;
            // (Set on buying the house while the player had them, or in an older save: nobody buys it for them now.)
            if (held is { Key: "save", Path: "b" }) held.Path = "a";
            Choose(world, agent, null);
        }
        book = life.Goals ??= new GoalBook { ChooseAt = now + Life.Hash(world, agent.Id, "goal") * 360 };
        if (now < book.ChooseAt) return;
        var offers = Suggest(world, agent, false);
        book.ChooseAt = now + REST_AFTER;
        if (offers.Count == 0) return;
        // Mostly the one that suits best, sometimes the next.
        var roll = Life.Hash(world, agent.Id, "goal-pick", book.Held.Count);
        Choose(world, agent, offers[roll < 0.6 || offers.Count == 1 ? 0 : roll < 0.87 || offers.Count == 2 ? 1 : 2].Key);
    }

    /// <summary>See whether a step has come true (one at a time, so each is felt), and finish the goal with the last.</summary>
    public static bool Check(World world, Agent agent, bool? played = null)
    {
        var book = agent.Life?.Goals;
        if (book?.Now == null || See(world, agent, book.Now) is not { Held: { } held } view || held.Finished != null) return false;
        var def = Def(book.Now)!;
        if (Lost(def, view) is { } why)
        {
            Lose(world, agent, view, def, why);
            return false;
        }
        // (Nowhere to turn for this one: it goes on as it always did.)
        if (held.Path == null && FORKS.ContainsKey(def.Id) && ForkOf(def, view) == null) held.Path = "a";
        if (Waits(world, agent, def, view, played ?? Played(world, agent))) return false;
        var steps = StepsFor(def, view, known: true);
        for (var i = 0; i < steps.Count; i++)
        {
            if (held.Done.Contains(i)) continue;
            var (have, need) = steps[i].Measure(view);
            if (have < need) continue;
            held.Done.Add(i);
            FinishStep(world, agent, view, steps[i], !(held.Path == null && ForkOf(def, view) != null) && held.Done.Count >= steps.Count, def, played ?? Played(world, agent));
            return true;
        }
        return false;
    }

    static void FinishStep(World world, Agent agent, GoalView view, GoalStep step, bool last, GoalDef def, bool played)
    {
        var book = view.Book;
        var gain = "";
        if (step.Perk != null && !book.Perks.Contains(step.Perk))
        {
            book.Perks.Add(step.Perk);
            gain = Perks.Def(step.Perk) is { } perk ? $"{perk.Label}: {char.ToLowerInvariant(perk.Effect[0])}{perk.Effect[1..]}" : "";
        }
        else if (step.Marks > 0 || step.Perk != null)
        {
            // A perk they already have comes as marks instead.
            var marks = step.Marks > 0 ? step.Marks : 15;
            Link.DepositWage(world, agent, marks);
            gain = $"{JsNumber.Format(marks)} marks";
            Feedback.Money(world, agent.Id, marks, last ? def.Title(view) : step.Label);
        }
        agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + 20);
        if (!last)
        {
            Life.AddMoodlet(world, agent, "goal-step", $"One step closer: {step.Label}", 8, "happy", 1440);
            Life.Remember(world, agent, "goal", step.Label, view.Other?.Id, 0.5, 50);
            Feedback.Goal(world, agent.Id, step.Label, gain, false);
            Journal.Note(world, "goal_step", 26, $"{Life.First(agent)} is a step closer to the goal \"{def.Title(view)}\": {char.ToLowerInvariant(step.Label[0])}{step.Label[1..]}", view.Other != null ? new[] { agent.Id, view.Other.Id } : new[] { agent.Id });
            if (played && gain.Length > 0) Actions.Notify(world, $"{Life.First(agent)}: {step.Label}. {gain}");
            Aim(world, agent);
            return;
        }
        view.Held!.Finished = Life.Now(world);
        var title = def.Title(view);
        var name = Life.First(agent);
        var second = view.Held.Path == "b";
        var line = string.Format(second ? FORKS[def.Id].SecondLine : def.DoneLine, view.Name);
        book.Now = null;
        (book.NextKind, book.NextTarget, book.NextLabel) = (null, null, null);
        book.ChooseAt = Life.Now(world) + REST_AFTER;
        Life.AddMoodlet(world, agent, "goal-done", $"Did it: {title}", 16, "happy", 4320);
        Life.Remember(world, agent, "goal_done", title, view.Other?.Id, 0.9, 95);
        Life.Tell(world, $"{name} {line}", view.Other != null ? new List<string> { agent.Id, view.Other.Id } : new List<string> { agent.Id }, kind: "goal", weight: 74);
        Feedback.Goal(world, agent.Id, title, gain, true);
        Endings.Add(world, agent, view.Held.Key, Told(view, second ? def.Id + ":b" : def.Id), true);
        if (FORKS.TryGetValue(def.Id, out var fork)) (second ? fork.SecondEnds : fork.FirstEnds)?.Invoke(view);
        if (played && gain.Length > 0) Actions.Notify(world, $"{name} gains {gain}");
        // Those close to them are glad of it.
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.Life == null) continue;
            if (other.HouseholdId != agent.HouseholdId && SocialModel.Feelings(world, other.Id, agent.Id).Friendship < 48) continue;
            Life.AddMoodlet(world, other, $"goal-{agent.Id}", $"Glad for {name}", 5, "happy", 1440);
            Life.Remember(world, other, "news", $"{name} {line}", agent.Id, 0.3, 34);
        }
    }

    /// <summary>How the open step leans a choice they are weighing: gently, on top of the want it brings.</summary>
    public static double Bias(World world, Agent agent, Intent intent, string? clip)
    {
        var book = agent.Life?.Goals;
        return book?.NextKind == null ? 0 : Wants.Pull(intent, clip, book.NextKind, book.NextTarget) * 0.35;
    }

    /// <summary>A resident living toward a gathering is likelier to throw one.</summary>
    public static bool WantsToHost(Agent agent) => agent.Life?.Goals?.NextKind == "host";

    // ---- counts

    static GoalBook? Book(Agent agent) => agent.Life == null ? null : agent.Life.Goals ??= new GoalBook();

    /// <summary>Something changed under their goal: what it asks for next is read again.</summary>
    public static void Touch(Agent agent)
    {
        if (agent.Life?.Goals is { Now: not null } book) (book.NextKind, book.NextTarget, book.NextLabel) = (null, null, null);
    }

    public static void NoteCared(World world, Agent agent)
    {
        if (Book(agent) is { } book) book.Cared += 1;
    }

    public static void NoteCooked(World world, Agent agent)
    {
        if (Book(agent) is not { } book) return;
        book.Cooked += 1;
        if (book.CookedOn == world.Clock.Day) return;
        book.CookedOn = world.Clock.Day;
        book.CookDays += 1;
    }

    public static void NoteWrote(World world, Agent agent)
    {
        if (Book(agent) is not { } book || book.WroteOn == world.Clock.Day) return;
        book.WroteOn = world.Clock.Day;
        book.WriteDays += 1;
    }

    public static void NoteStudied(World world, Agent agent)
    {
        if (Book(agent) is not { } book || book.StudiedOn == world.Clock.Day) return;
        book.StudiedOn = world.Clock.Day;
        book.StudyDays += 1;
    }

    public static void NoteFed(Agent agent) { if (Book(agent) is { } book) book.Fed += 1; }
    public static void NoteShift(Agent agent) { if (Book(agent) is { } book) book.Shifts += 1; }
    public static void NoteRaise(Agent agent) { if (Book(agent) is { } book) book.Raises += 1; }

    /// <summary>A gathering ended: guests are those who came and do not live with the host.</summary>
    public static void NoteGathering(World world, TownEvent item)
    {
        if (world.LifeOff || item.HostId == null) return;
        var host = world.Agents.FirstOrDefault((a) => a.Id == item.HostId);
        if (host == null || Book(host) is not { } book) return;
        var guests = item.Came.Distinct().Count((id) => world.Agents.FirstOrDefault((a) => a.Id == id) is { } guest && guest.HouseholdId != host.HouseholdId);
        if (guests >= 2)
        {
            book.Hosted += 1;
            Wants.Fulfil(world, host, (want) => want.Kind == "host");
        }
        book.Crowd = Math.Max(book.Crowd, guests);
    }

    // ---- having people round

    /// <summary>What food and drink for a gathering costs the purse.</summary>
    public const double HOST_COST = 6;

    /// <summary>The same where homes cost what they cost (<see cref="HomePurse"/>): a proper supper.</summary>
    public static double HostCost(World world) => HomePurse.Costs(world) ? 14 : HOST_COST;

    /// <summary>The gathering this person has coming up or on, if any.</summary>
    public static TownEvent? Hosting(World world, Agent agent) =>
        world.Town?.Events.FirstOrDefault((item) => item.HostId == agent.Id && item.State is "planned" or "on");

    /// <summary>
    /// The player asks people round: this evening if there is time, else tomorrow. Everyone they know a little is
    /// asked; who comes is up to them. Returns the line to show.
    /// </summary>
    public static (bool Ok, string Line) HostOne(World world, Agent agent)
    {
        if (world.LifeOff || agent.Life == null) return (false, "");
        if (Hosting(world, agent) is { } held) return (false, $"{held.Title} is already {(held.State == "on" ? "on" : "planned")}");
        if (Home(See(world, agent, "listen")!) is not { } home) return (false, "There is no home to host at");
        // (Everybody they would ask, for all they know. Who cannot come does not come.)
        var guests = Believed.In(world, () => world.Agents.Where((a) => a.Id != agent.Id && a.HouseholdId != agent.HouseholdId && Life.FeudOf(world, agent.Id, a.Id) == ""
            && (SocialModel.Feelings(world, a.Id, agent.Id).Familiarity >= 10 || Relationships.AffinityBetween(world, agent.Id, a.Id) >= 5)).Select((a) => a.Id).ToList());
        if (guests.Count == 0) return (false, "They know nobody to ask yet");
        if (!Link.SpendPurse(world, agent, HostCost(world), agent.HomeChunkId, "host")) return (false, $"Food and drink come to {JsNumber.Format(HostCost(world))} marks, and the purse is short");
        var minute = world.Clock.Minute % 1440;
        var today = minute < 16.5 * 60;
        var item = Happenings.HostGathering(world, agent.Id, "supper", $"Supper at {home.Name}", Math.Floor(world.Clock.Day) + (today ? 0 : 1), invited: guests);
        if (item == null)
        {
            Link.DepositWage(world, agent, HostCost(world));
            return (false, "It cannot be held here");
        }
        Believed.Asked(world, item, guests);
        return (true, $"{guests.Count} asked to {Happenings.Named(world, item)}, {(today ? "this evening" : "tomorrow")} at {Time.FormatClock(item.Start)}");
    }

    // ---- reading from a save

    public static void Clean(AgentLife life)
    {
        var book = life.Goals;
        if (book == null) return;
        static double Count(double value) => double.IsFinite(value) && value > 0 ? Math.Floor(value) : 0;
        book.Held = (book.Held ?? new()).Where((held) => held != null && Def(held.Key) is { } def && def.Targeted == (TargetOf(held.Key) != null))
            .GroupBy((held) => held.Key).Select((g) => g.First()).ToList();
        foreach (var held in book.Held)
        {
            if (!double.IsFinite(held.Since)) held.Since = 0;
            held.Done = (held.Done ?? new()).Where((i) => i is >= 0 and < 4 && i == Math.Floor(i)).Distinct().ToList();
            if (held.Finished is double at && !double.IsFinite(at)) held.Finished = null;
            if (held.Size is double size && !(double.IsFinite(size) && size > 0)) held.Size = null;
            if (held.Path is not (null or "a" or "b") || !FORKS.TryGetValue(Def(held.Key)!.Id, out var fork)) held.Path = null;
            // (A goal from before it forked is gone on with as it was begun.)
            else if (held.Path == null && held.Done.Any((i) => i >= fork.After)) held.Path = "a";
            if (held.Before != null) held.Before = held.Path == "b" ? held.Before.Where((row) => double.IsFinite(row.Value)).ToDictionary((row) => row.Key, (row) => row.Value) : null;
            if (held.Turned is double turned && !double.IsFinite(turned)) held.Turned = null;
            if (held.Asked is double asked && !double.IsFinite(asked)) held.Asked = null;
            if (held.Failed is double failed && !double.IsFinite(failed)) held.Failed = null;
        }
        if (book.Now != null && !book.Held.Any((held) => held.Key == book.Now && held.Finished == null && held.Failed == null)) book.Now = null;
        if (book.Now == null) (book.NextKind, book.NextTarget, book.NextLabel) = (null, null, null);
        book.Perks = (book.Perks ?? new()).Where((id) => id != null && Perks.Def(id) != null).Distinct().ToList();
        book.Cooked = Count(book.Cooked);
        book.CookDays = Math.Min(book.Cooked, Count(book.CookDays));
        book.WriteDays = Count(book.WriteDays);
        book.StudyDays = Count(book.StudyDays);
        book.Fed = Count(book.Fed);
        book.Shifts = Count(book.Shifts);
        book.Raises = Count(book.Raises);
        book.Hosted = Count(book.Hosted);
        book.Crowd = Count(book.Crowd);
        if (!double.IsFinite(book.ChooseAt)) book.ChooseAt = 0;
    }
}
