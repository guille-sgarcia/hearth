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

    /// <summary>What is said of it long after. "{me}" and "{0}" are the one whose goal it was, and whoever it was about.</summary>
    static readonly Dictionary<string, string> TOLD = new()
    {
        ["cook"] = "how {me} came to cook for the whole lane, and nobody would eat at home", ["cook:b"] = "how {me} stood behind the stove with folded arms, and said nothing, and the dinner was perfect",
        ["home"] = "what {me} made of that house, when you think what it was", ["showpiece"] = "how people used to walk the long way round to look in at {me}'s windows",
        ["mend"] = "how {me} and {0} mended it, after all that", ["mend:b"] = "how {me} and {0} would nod over the gate, and that you could set a clock by it", ["mend:lost"] = "how {me} went to make it up with {0}, and you could hear it from the ferry",
        ["friend"] = "how {me} and {0} hardly knew each other once, if you can credit it", ["friend:lost"] = "how {me} and {0} were nearly friends",
        ["love"] = "how {me} and {0} got together, and who saw it first", ["love:b"] = "how {me} and {0} kept two doors, and wore a path between them", ["love:lost"] = "how it was with {me} and {0}, and that nobody could have told them",
        ["work"] = "how {me} started at the bottom of the ladder, with a broom", ["work:b"] = "how {me} was offered the office, and stayed downstairs with the rest of them", ["work:lost"] = "how {me} had it all ahead of them at that place, and then had not",
        ["street"] = "how nobody on the lane spoke to each other much, until {me} put a table out", ["street:b"] = "how there was always a place laid at {me}'s, and it was never for anyone in particular",
        ["listen"] = "how you could tell {me} anything, and did", ["write"] = "what {me} put in the book, and what {me} left out", ["write:b"] = "how the book by {me} was read in places none of them had been to",
        ["mind"] = "how {me} worked out the tides from the kitchen table, and was right", ["mind:b"] = "how {me} would never tell you the answer, only ask you the next thing",
        ["save"] = "how {me} had a jar, and what was in it, and that nobody knew", ["save:b"] = "how {me} paid for the house in small coins, and the agent had to count it", ["save:lost"] = "how {me} had very nearly got there, and then there was the rent",
        ["family"] = "how {me}'s were always out on the lane in all weathers, and look at them now", ["school"] = "how {me} used to be bottom of the class, and top of the wall", ["playmates"] = "how you never saw {me} but there were two more behind",
        ["table"] = "how there were fourteen at {me}'s one night, and enough", ["pillar"] = "how, when anything happened, people went and stood outside {me}'s",
    };

    static string Told(GoalView v, string id) => (TOLD.TryGetValue(id, out var text) ? text : "what {me} set out to do, and did").Replace("{me}", Life.First(v.Me), StringComparison.Ordinal).Replace("{0}", v.Name, StringComparison.Ordinal);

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
