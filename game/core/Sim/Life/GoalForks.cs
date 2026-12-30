using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// The place where a goal turns one of two ways. Up to <c>After</c> steps are the same for everyone; then the person says
/// which it is to be. The first way is the goal's own remaining steps; the second has others, and another ending.
/// </summary>
public sealed record GoalFork(int After, string Question, string FirstLabel, string FirstHint, string SecondLabel, string SecondHint,
    Func<GoalView, List<GoalStep>> Second, string SecondLine, Func<GoalView, double> LeansSecond)
{
    /// <summary>Whether there is a second way for this person at all (null: always).</summary>
    public Func<GoalView, bool>? If { get; init; }
    /// <summary>What the lane feels of it, beside the goal's own reward, when it ends the first way or the second.</summary>
    public Action<GoalView>? FirstEnds { get; init; }
    public Action<GoalView>? SecondEnds { get; init; }
}

/// <summary>A goal waiting for somebody to say which way it is to go.</summary>
public sealed record GoalChoice(string AgentId, string Key, string Title, string Question, IReadOnlyList<StoryChoice> Choices);

/// <summary>Goals that turn, goals that are lost, and what is said of either after.</summary>
public static partial class LifeGoals
{
    /// <summary>How long the player has to say which way, before they go the way they lean.</summary>
    const double FORK_WAITS = 2 * 1440;
    /// <summary>A goal that was lost is not taken up again for this long.</summary>
    const double LOST_FOR = 20 * 1440;

    static double Days(GoalView v, double? since) => since is double at ? (Life.Now(v.World) - at) / 1440 : 0;

    static double BestPupil(GoalView v, string skill) => v.World.Agents.Where((a) => a.Id != v.Me.Id && (a.HouseholdId == v.Me.HouseholdId || PairFriendship(v.World, v.Me.Id, a.Id) >= 40))
        .Select((a) => Math.Floor(Skills.Points(a, skill))).DefaultIfEmpty(0).Max();

    static readonly Dictionary<string, GoalFork> FORKS = new()
    {
        ["cook"] = new(2, "People have started turning up around mealtimes. Is it to be the best table on the lane, or somebody else's hands at the stove?",
            "The best there is", "Feed them all, and let nobody cook better", "Pass it on", "Teach somebody at home, or a friend, until they need no telling",
            (v) => new()
            {
                new("Somebody close to them at cooking level 2", (x) => (BestPupil(x, "cooking"), 40), Cook, Marks: 10),
                new("Cook on 8 different days", (x) => (x.Book.CookDays, 8), Cook, "sure_hand"),
            }, "has handed the wooden spoon on", (v) => Axis(v.Me.Traits.Sociability) * 0.7),

        ["work"] = new(2, "The boss nods to them now. So does the crew, but it is not the same nod.",
            "Go up", "The next post, and what comes with it", "Stay beside the crew", "Be the one they would follow out of the door",
            (v) => new()
            {
                new("The crew relies on them", (x) => (Math.Floor(x.Me.Life!.Work?.Crew ?? 0), 34), Shift, Marks: 12),
                new("Keep 8 shifts running", (x) => (x.Me.Life!.Streak, 8), Shift, "peacemaker"),
            }, "is the one the whole crew would follow", (v) => Axis(v.Me.Traits.Sociability) * 0.6 + (v.Me.Life?.Work?.Crew ?? 0) / 200)
        { If = (v) => Careers.On(v.World) },

        ["mend"] = new(1, "The worst of it is over. How far is it to go?",
            "Friends again", "All the way back, or further", "Civil, and no more", "A nod over the gate, that can be relied on",
            (v) => new()
            {
                new("Six days without a cross word", (x) => (Math.Floor(Math.Min(Days(x, x.Held?.Turned), x.Me.Memory.Concat(x.Other!.Memory).Where((m) => m.Kind == "argument" && (m.About == x.Other.Id || m.About == x.Me.Id)).Select((m) => (Life.Now(x.World) - (m.Day * 1440 + m.Minute)) / 1440).DefaultIfEmpty(99).Min())), 6)),
                new($"{v.Name} can be trusted with the time of day", (x) => (Math.Floor(Least(x, "trust")), 26), TalkTo, "peacemaker"),
            }, "and {0} nod to each other over the gate, and mean it", (v) => 0.7 - Axis(v.Me.Traits.Sociability) * 0.6),

        ["love"] = new(2, "There are two toothbrushes in one glass, some days. Is it to be every day?",
            "One door", "Partners, and a home in it", "Two doors", "Together, each with a door of their own to shut",
            (v) => new()
            {
                new($"Ten days with {v.Name}, and a door each", (x) => (Romance(x) >= 2 && x.Other!.HouseholdId != x.Me.HouseholdId ? Math.Floor(Days(x, x.Held?.Turned)) : 0, 10), TalkTo),
                new($"Close, all the same", (x) => (Math.Floor(Least(x, "closeness")), 55), TalkTo, "light_heart"),
            }, "and {0} keep two doors, and a key to each", (v) => 0.55 - Axis(v.Me.Traits.Sociability) * 0.5)
        { If = (v) => v.Other!.HouseholdId != v.Me.HouseholdId },

        ["save"] = new(2, "The jar is too heavy to lift with one hand. What is it for?",
            "Keep it by", "A week's pay and more, against the day it rains", "The house", "Buy the roof they are under, and be done with the agent",
            (v) => new()
            {
                new($"Own {HomeName(v)}", (x) => (Home(x)?.Tenure == "own" ? 1 : 0, 1), Shift),
                new("10 marks left in the jar after it", (x) => (Home(x)?.Tenure == "own" ? Math.Floor(Purse(x)) : 0, 10), Shift, "homely"),
            }, "bought the roof over their head", (v) => 0.3 + Axis(v.Me.Traits.Neatness) * 0.5)
        { If = (v) => Home(v)?.Tenure != "own" },

        ["street"] = new(2, "They came, and they stayed late. Is it to be everybody, or the few who help wash up?",
            "Everybody", "The whole lane, round one fire", "The few", "One friend who needs no asking, and a table that is always laid",
            (v) => new()
            {
                new("One good friend on the lane", (x) => (Math.Floor(x.World.Agents.Where((a) => a.Id != x.Me.Id).Select((a) => PairFriendship(x.World, x.Me.Id, a.Id)).DefaultIfEmpty(0).Max()), 64), Company, Marks: 10),
                new("Host 3 gatherings", (x) => (x.Book.Hosted, 3), Host, "open_door"),
            }, "keeps a table that is always laid", (v) => 0.75 - Axis(v.Me.Traits.Sociability) * 0.7),

        ["write"] = new(2, "There is a drawer full. It has begun, by itself, to be about something.",
            "The lane, as it is", "Everybody in it, by name. Not all of them will thank them", "Something nobody has ever seen", "Made up, from the first line, and sold across the water",
            (v) => new()
            {
                new("Write on 5 different days", (x) => (x.Book.WriteDays, 5), (_) => ("write", null, "Write a few pages")),
                SkillStep("writing", 4, (_) => ("write", null, "Write a few pages"), marks: 60),
            }, "has written something nobody had ever seen", (v) => Axis(v.Me.Traits.Playfulness) * 0.6)
        { FirstEnds = InTheBook },

        ["mind"] = new(2, "They have got to the end of the shelf. There is a longer shelf; and there are those who never got to this one.",
            "The longer shelf", "Further in, for its own sake", "Go back for the others", "Teach somebody at home, or a friend, to do it without them",
            (v) => new()
            {
                new("Somebody close to them at logic level 1", (x) => (BestPupil(x, "logic"), 20), (_) => ("study", null, "Study a while"), Marks: 10),
                new("Study on 5 different days", (x) => (x.Book.StudyDays, 5), (_) => ("study", null, "Study a while"), "warm_hello"),
            }, "taught somebody else to wonder about things", (v) => Axis(v.Me.Traits.Sociability) * 0.65),
    };

    /// <summary>A book with the whole lane in it: each finds themselves there, and has a view.</summary>
    static void InTheBook(GoalView v)
    {
        foreach (var other in v.World.Agents)
        {
            if (other.Id == v.Me.Id || other.Life == null) continue;
            var fond = SocialModel.Feelings(v.World, v.Me.Id, other.Id);
            // (Written about as they were felt about; and some would not like it whatever it said.)
            var liked = fond.Friendship - fond.Resentment + Axis(other.Traits.Playfulness) * 30 > 38;
            Life.Remember(v.World, other, "story", liked ? $"I am in {Life.First(v.Me)}'s book, and rather well done" : $"I am in {Life.First(v.Me)}'s book. I do not say \"well\" as often as that", v.Me.Id, liked ? 0.45 : -0.4, 56);
            SocialModel.Nudge(v.World, other.Id, v.Me.Id, liked ? ("respect", 9) : ("resentment", 9), ("familiarity", 6));
        }
    }

    // ---- how it is lost

    /// <summary>Why a goal can no longer be come to, said of them ("lost the post before it came to anything"), or null.</summary>
    static string? Lost(GoalDef def, GoalView v)
    {
        switch (def.Id)
        {
            case "work" when CareerOf(v) == null:
                return Aging.YearsOf(v.Me) >= Lodging.RETIRES ? "hung up the coat before the last rung" : "lost the post before it came to anything";
            case "love" when v.Held!.Done.Count > 0 && Life.RomanceOf(v.World, v.Me.Id, v.Other!.Id) == "ex":
                return "and {0} could not make it last";
            case "love" when Life.Taken(v.World, v.Other!.Id, v.Me.Id):
                return "waited too long, and {0} is with somebody else";
            case "friend" when Life.FeudOf(v.World, v.Me.Id, v.Other!.Id) != "":
                return "meant to be friends with {0}, and they are not speaking";
            case "mend" when Life.FeudOf(v.World, v.Me.Id, v.Other!.Id) == "enemies" && Days(v, v.Held!.Since) >= 8 && Math.Max(v.Mine.Resentment, v.Theirs.Resentment) >= 86:
                return "tried to mend it with {0}, and made it worse";
            case "save" when v.Held!.Done.Count > 0 && (v.World.Economy?.Households.FirstOrDefault((home) => home.Id == v.Me.HouseholdId)?.Arrears ?? 0) > 0:
                return "had something put by, and the rent ate it";
            default: return null;
        }
    }

    /// <summary>
    /// What is said of it long after. "{me}" and "{0}" are the one whose goal it was, and whoever it was about; "{days}" how
    /// long it took; "{who}" whoever is closest to them, "{pupil}" whoever they taught, "{home}" and "{work}" where it was.
    /// </summary>
    static readonly Dictionary<string, string> TOLD = new()
    {
        ["cook"] = "that {me} burned things for {days}, and then one evening did not", ["cook:b"] = "that {pupil} learned to cook with {me} standing behind and not helping, which is the hardest part of cooking",
        ["home"] = "that {home} was any old house until {me} had it", ["showpiece"] = "that people find a reason to walk past {home}, now that {me} has done it",
        ["mend"] = "that {me} and {0} had every reason not to speak, and gave it up", ["mend:b"] = "that {me} and {0} say good morning, and mean no more by it than that. Some manage less", ["mend:lost"] = "that {me} went to make it up with {0} with the best of intentions, and people came out to listen",
        ["friend"] = "that it took {me} and {0} {days} to get past the weather", ["friend:lost"] = "that {me} and {0} were three sentences away from being friends",
        ["love"] = "that {who} knew about {me} and {0} before {me} and {0} did", ["love:b"] = "that {me} and {0} love each other with a street in between, and have worn a path in it", ["love:lost"] = "that {me} and {0} had {days} of it. Some never get the one",
        ["work"] = "that {me} runs things at the {work} now, and still knows where the broom is kept", ["work:b"] = "that {me} could have had the office at the {work}, and wanted the company", ["work:lost"] = "that the {work} was to be the making of {me}",
        ["street"] = "that it was {me} who first asked everybody, and that everybody came to see who else would", ["street:b"] = "that you can go to {me}'s with nothing to say, and say it",
        ["listen"] = "that {me} asks you one thing and then waits, and out it all comes", ["write"] = "that {me} has put every one of them in a book. {who} has found the page", ["write:b"] = "that {me} made up a whole country at that desk, and somebody across the water paid to go there",
        ["mind"] = "that {me} can tell you why, if you have the afternoon", ["mind:b"] = "that {pupil} will not let a thing rest now, and that it is {me}'s doing",
        ["save"] = "that {me} put it by a mark at a time for {days}, and told nobody until it was done", ["save:b"] = "that {me} owns the roof, and the rain on it", ["save:lost"] = "that {me} had it nearly put by when the rent came",
        ["family"] = "that you can hear {me}'s lot from the ferry, and that {me} would not have them quieter", ["school"] = "that {me} went from the back of the class to the front, and still looks out of the window",
        ["playmates"] = "that where there is {me} there are two more, and one of them is up something", ["table"] = "that {me}'s table was never big enough, and nobody ever had to stand",
        ["pillar"] = "that when anything goes wrong the first thing said is \"has anybody told {me}?\"",
    };

    static string Told(GoalView v, string id)
    {
        var days = Math.Max(1, Math.Round(Days(v, v.Held?.Since)));
        var closest = v.World.Agents.Where((a) => a.Id != v.Me.Id && a.Id != v.Other?.Id && a.Life != null).OrderByDescending((a) => Family.Fondness(v.World, a, v.Me.Id)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();
        var skill = id.StartsWith("cook", StringComparison.Ordinal) ? "cooking" : "logic";
        var pupil = v.World.Agents.Where((a) => a.Id != v.Me.Id && (a.HouseholdId == v.Me.HouseholdId || PairFriendship(v.World, v.Me.Id, a.Id) >= 40)).OrderByDescending((a) => Skills.Points(a, skill)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();
        var career = CareerOf(v)?.Id ?? v.Me.Life?.LostCareer;
        return (TOLD.TryGetValue(id, out var text) ? text : "that {me} said it would be done, and did it")
            .Replace("{me}", Life.First(v.Me), StringComparison.Ordinal).Replace("{0}", v.Name, StringComparison.Ordinal)
            .Replace("{days}", days == 1 ? "a day" : $"{days:0} days", StringComparison.Ordinal)
            .Replace("{who}", closest != null ? Life.First(closest) : "The cat", StringComparison.Ordinal).Replace("{pupil}", pupil != null ? Life.First(pupil) : "somebody", StringComparison.Ordinal)
            .Replace("{home}", HomeName(v), StringComparison.Ordinal).Replace("{work}", career != null ? Life.WorkName(career) : "place", StringComparison.Ordinal);
    }

    // ---- the steps, once there is a fork in them

    static GoalFork? ForkOf(GoalDef def, GoalView v) => FORKS.TryGetValue(def.Id, out var fork) && fork.If?.Invoke(v) != false ? fork : null;

    /// <summary>The steps this person is on: the goal's own, or those of the second way once it was taken. <paramref name="known"/>: only as far as has been settled.</summary>
    static List<GoalStep> StepsFor(GoalDef def, GoalView v, bool known = false)
    {
        var steps = def.Steps(v);
        if (!FORKS.TryGetValue(def.Id, out var fork)) return steps;
        if (v.Held?.Path == "b") return steps.Take(fork.After).Concat(fork.Second(v)).ToList();
        return known && v.Held is { Path: null } && fork.If?.Invoke(v) != false ? steps.Take(fork.After).ToList() : steps;
    }

    static bool AtFork(GoalDef def, GoalView v) => v.Held is { Path: null, Finished: null } held && ForkOf(def, v) is { } fork && Enumerable.Range(0, fork.After).All((i) => held.Done.Contains(i));

    /// <summary>The turning this person has come to and has not taken, or null.</summary>
    public static GoalChoice? Turning(World world, Agent agent)
    {
        if (agent.Life?.Goals?.Now is not { } key || See(world, agent, key) is not { } view || Def(key) is not { } def || !AtFork(def, view)) return null;
        var fork = FORKS[def.Id];
        return new(agent.Id, key, def.Title(view), fork.Question, new StoryChoice[] { new("a", fork.FirstLabel, fork.FirstHint), new("b", fork.SecondLabel, fork.SecondHint) });
    }

    /// <summary>Say which way: "a" or "b". Returns what to show.</summary>
    public static (bool Ok, string Line) Turn(World world, Agent agent, string way)
    {
        if (Turning(world, agent) is not { } at || way is not ("a" or "b")) return (false, "There is nothing to choose just now");
        var held = HeldOf(agent.Life!.Goals!, at.Key)!;
        (held.Path, held.Turned, held.Asked) = (way, Life.Now(world), null);
        Aim(world, agent);
        var chosen = at.Choices[way == "a" ? 0 : 1];
        var line = $"{Life.First(agent)} has chosen: {char.ToLowerInvariant(chosen.Label[0])}{chosen.Label[1..]}";
        Life.Remember(world, agent, "goal", chosen.Label, null, 0.3, 44);
        Journal.Note(world, "goal_step", 34, $"{line} ({at.Title})", agent.Id);
        return (true, line);
    }

    /// <summary>At a turning: a resident goes the way they lean at once, the player is given time. True while it still waits.</summary>
    static bool Waits(World world, Agent agent, GoalDef def, GoalView view, bool played)
    {
        if (!AtFork(def, view)) return false;
        var held = view.Held!;
        if (played)
        {
            if (held.Asked == null)
            {
                held.Asked = Life.Now(world);
                Actions.Notify(world, $"{def.Title(view)}: {Life.First(agent)} has come to a turning");
            }
            if (Life.Now(world) - held.Asked < FORK_WAITS) return true;
        }
        Turn(world, agent, FORKS[def.Id].LeansSecond(view) + Life.Hash(world, agent.Id, view.Held!.Key + "way") * 0.5 > 0.55 ? "b" : "a");
        return false;
    }

    /// <summary>It is lost: put down, remembered, and known.</summary>
    static void Lose(World world, Agent agent, GoalView view, GoalDef def, string why)
    {
        var book = view.Book;
        var (now, name) = (Life.Now(world), Life.First(agent));
        var line = string.Format(why, view.Name);
        view.Held!.Failed = now;
        (book.Now, book.ChooseAt) = (null, now + REST_AFTER * 2);
        agent.Life!.Wants.RemoveAll((want) => !want.Pinned && want.Kind == book.NextKind && want.Target == book.NextTarget);
        (book.NextKind, book.NextTarget, book.NextLabel) = (null, null, null);
        Life.AddMoodlet(world, agent, "goal-lost", $"It came to nothing: {def.Title(view)}", -9, "sad", 2880);
        Life.Remember(world, agent, "goal_lost", $"It came to nothing: {def.Title(view)}", view.Other?.Id, -0.6, 78);
        Life.Tell(world, $"{name} {line}", view.Other != null ? new List<string> { agent.Id, view.Other.Id } : new List<string> { agent.Id }, kind: "goal_lost", weight: 68);
        Endings.Add(world, agent, view.Held.Key, Told(view, def.Id + ":lost"), false);
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.Life == null || other.Id == view.Other?.Id || SocialModel.Feelings(world, other.Id, agent.Id).Friendship < 48 && other.HouseholdId != agent.HouseholdId) continue;
            Life.Remember(world, other, "news", $"{name} {line}", agent.Id, -0.15, 34);
            if (SocialModel.Feelings(world, other.Id, agent.Id).Friendship >= 55) Wants.Offer(world, other, "talk", agent.Id, $"See how {name} is", true);
        }
    }

    static bool Rested(World world, HeldGoal held) => held.Failed == null || Life.Now(world) - held.Failed >= LOST_FOR;
}
