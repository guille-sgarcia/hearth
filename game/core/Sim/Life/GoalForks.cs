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
    /// <summary>A goal that was lost is not taken up again for this long.</summary>
    const double LOST_FOR = 20 * 1440;

    static double Days(GoalView v, double? since) => since is double at ? (Life.Now(v.World) - at) / 1440 : 0;

    static IEnumerable<Agent> Close(GoalView v) => v.World.Agents.Where((a) => a.Id != v.Me.Id && (a.HouseholdId == v.Me.HouseholdId || PairFriendship(v.World, v.Me.Id, a.Id) >= 40));

    /// <summary>Those they can be said to have taught: close to them, and not as good as that when the goal turned (a save from before that was kept: anybody close).</summary>
    static IEnumerable<Agent> Pupils(GoalView v, string skill) => Close(v).Where((a) => v.Held?.Before is not { } before || before.TryGetValue(a.Id, out var had) && had < Taught(skill)).OrderByDescending((a) => Skills.Points(a, skill)).ThenBy((a) => a.Id, StringComparer.Ordinal);
    static double Taught(string skill) => skill == "cooking" ? 40 : 20;
    static string TaughtIn(string goal) => goal == "cook" ? "cooking" : "logic";
    static double BestPupil(GoalView v, string skill) => Pupils(v, skill).Select((a) => Math.Floor(Skills.Points(a, skill))).FirstOrDefault();
    /// <summary>There is somebody close who does not know it all already.</summary>
    static bool CanTeach(GoalView v, string skill) => v.Held?.Path == "b" || Close(v).Any((a) => Skills.Points(a, skill) < Taught(skill));

    static readonly Dictionary<string, GoalFork> FORKS = new()
    {
        ["cook"] = new(2, "People like the food. Become the best cook on the lane, or teach somebody else to cook?",
            "Become the best cook", "Keep getting better, and feed everybody", "Teach somebody", "Help somebody at home, or a friend, to cook well",
            (v) => new()
            {
                new("Somebody close to them at cooking level 2", (x) => (BestPupil(x, "cooking"), 40), Cook, Marks: 10),
                new("Cook on 8 different days", (x) => (x.Book.CookDays, 8), Cook, "sure_hand"),
            }, "has taught somebody else to cook", (v) => Axis(v.Me.Traits.Sociability) * 0.7)
        { If = (v) => CanTeach(v, "cooking") },

        ["work"] = new(2, "Work is going well. Aim for a better post, or for the respect of the crew?",
            "Aim for a better post", "Promotion, and better pay", "Stand by the crew", "Become the one your colleagues rely on",
            (v) => new()
            {
                new("The crew relies on them", (x) => (Math.Floor(x.Me.Life!.Work?.Crew ?? 0), 34), Shift, Marks: 12),
                new("Keep 8 shifts running", (x) => (x.Me.Life!.Streak, 8), Shift, "peacemaker"),
            }, "is the one the whole crew relies on", (v) => Axis(v.Me.Traits.Sociability) * 0.6 + (v.Me.Life?.Work?.Crew ?? 0) / 200)
        { If = (v) => Careers.On(v.World) },

        ["mend"] = new(1, "The worst of the quarrel is over. Become friends again, or only get along?",
            "Become friends again", "It takes longer, and means more", "Get along, and no more", "No more quarrels, and a polite distance",
            (v) => new()
            {
                new("Six days without an argument", (x) => (Math.Floor(Math.Min(Days(x, x.Held?.Turned), x.Me.Memory.Concat(x.Other!.Memory).Where((m) => m.Kind == "argument" && (m.About == x.Other.Id || m.About == x.Me.Id)).Select((m) => (Life.Now(x.World) - (m.Day * 1440 + m.Minute)) / 1440).DefaultIfEmpty(99).Min())), 6)),
                new($"{v.Name} and they trust each other a little", (x) => (Math.Floor(Least(x, "trust")), 26), TalkTo, "peacemaker"),
            }, "and {0} get along again, without being friends", (v) => 0.7 - Axis(v.Me.Traits.Sociability) * 0.6),

        ["love"] = new(2, "They are happy together. Move in together, or each keep a home of their own?",
            "Live together", "Become partners, and share a home", "Live apart", "Stay a couple, each with a home of their own",
            (v) => new()
            {
                new($"Ten days together with {v.Name}, living apart", (x) => (Romance(x) >= 2 && x.Other!.HouseholdId != x.Me.HouseholdId ? Math.Floor(Days(x, x.Held?.Turned)) : 0, 10), TalkTo),
                new($"Grow close to {v.Name}", (x) => (Math.Floor(Least(x, "closeness")), 55), TalkTo, "light_heart"),
            }, "and {0} are a couple, and each keep their own home", (v) => 0.55 - Axis(v.Me.Traits.Sociability) * 0.5)
        { If = (v) => v.Other!.HouseholdId != v.Me.HouseholdId },

        ["save"] = new(2, "There is a good sum saved by now. Keep it for hard times, or buy the house?",
            "Keep saving", "Money in reserve, if times get hard", "Buy the house", "No more rent to pay",
            (v) => new()
            {
                new($"Own {HomeName(v)}", (x) => (Home(x)?.Tenure == "own" ? 1 : 0, 1), Shift),
                new("Still have 10 marks after buying it", (x) => (Home(x)?.Tenure == "own" ? Math.Floor(Purse(x)) : 0, 10), Shift, "homely"),
            }, "bought the house they live in", (v) => 0.3 + Axis(v.Me.Traits.Neatness) * 0.5)
        // (Only the player buys houses: a neighbour who set out to would save for ever.)
        { If = (v) => v.Held?.Path == "b" || Home(v)?.Tenure != "own" && Played(v.World, v.Me) },

        ["street"] = new(2, "People enjoyed coming. Invite the whole lane, or keep to a few close friends?",
            "Invite everybody", "Get to know the whole lane", "A few close friends", "One very good friend, and regular evenings together",
            (v) => new()
            {
                new("One good friend on the lane", (x) => (Math.Floor(x.World.Agents.Where((a) => a.Id != x.Me.Id).Select((a) => PairFriendship(x.World, x.Me.Id, a.Id)).DefaultIfEmpty(0).Max()), 64), Company, Marks: 10),
                new("Host 3 gatherings", (x) => (x.Book.Hosted, 3), Host, "open_door"),
            }, "has a few close friends round again and again", (v) => 0.75 - Axis(v.Me.Traits.Sociability) * 0.7),

        ["write"] = new(2, "There are enough pages for a book. Write about the lane, or make something up?",
            "Write about the lane", "With everybody in it. Some will not like that", "Write a made-up story", "Nobody is offended, and it can be sold",
            (v) => new()
            {
                new("Write on 5 different days", (x) => (x.Book.WriteDays, 5), (_) => ("write", null, "Write a few pages")),
                SkillStep("writing", 4, (_) => ("write", null, "Write a few pages"), marks: 60),
            }, "has written and sold a made-up story", (v) => Axis(v.Me.Traits.Playfulness) * 0.6)
        { FirstEnds = InTheBook },

        ["mind"] = new(2, "They have learned a great deal. Study further, or teach somebody else?",
            "Study further", "Learn even more", "Teach somebody", "Help somebody at home, or a friend, to learn too",
            (v) => new()
            {
                new("Somebody close to them at logic level 1", (x) => (BestPupil(x, "logic"), 20), (_) => ("study", null, "Study a while"), Marks: 10),
                new("Study on 5 different days", (x) => (x.Book.StudyDays, 5), (_) => ("study", null, "Study a while"), "warm_hello"),
            }, "has taught somebody else what they learned", (v) => Axis(v.Me.Traits.Sociability) * 0.65)
        { If = (v) => CanTeach(v, "logic") },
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
            Life.Remember(v.World, other, "story", liked ? $"I am in {Life.First(v.Me)}'s book, and I like how" : $"I am in {Life.First(v.Me)}'s book, and I do not like how", v.Me.Id, liked ? 0.45 : -0.4, 56);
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
                return (Aging.YearsOf(v.Me) >= Lodging.RETIRES, v.Held?.Path == "b") switch
                {
                    (true, true) => "retired before the whole crew had come to rely on them", (true, false) => "retired before reaching the top",
                    (false, true) => "lost the job, and the crew they had meant to stand by", _ => "lost the job before getting the promotion",
                };
            case "love" when v.Held!.Done.Count > 0 && Life.RomanceOf(v.World, v.Me.Id, v.Other!.Id) == "ex":
                return "and {0} could not make it last";
            case "love" when Life.Taken(v.World, v.Other!.Id, v.Me.Id):
                return "waited too long, and {0} is with somebody else";
            case "friend" when Life.FeudOf(v.World, v.Me.Id, v.Other!.Id) != "":
                return "meant to be friends with {0}, and they are not speaking";
            case "mend" when Life.FeudOf(v.World, v.Me.Id, v.Other!.Id) == "enemies" && Days(v, v.Held!.Since) >= 8 && Math.Max(v.Mine.Resentment, v.Theirs.Resentment) >= 86:
                return "tried to make up with {0}, and made it worse";
            case "save" when v.Held!.Done.Count > 0 && (v.World.Economy?.Households.FirstOrDefault((home) => home.Id == v.Me.HouseholdId)?.Arrears ?? 0) > 0:
                return "had money saved, but needed it for the rent";
            default: return null;
        }
    }

    /// <summary>
    /// What is said of it long after. "{me}" and "{0}" are the one whose goal it was, and whoever it was about; "{days}" how
    /// long it took; "{who}" whoever is closest to them, "{pupil}" whoever they taught, "{home}" and "{work}" where it was.
    /// </summary>
    static readonly Dictionary<string, string> TOLD = new()
    {
        ["cook"] = "how {me} practised for {days} and became the best cook on the lane", ["cook:b"] = "how {me} taught {pupil} to cook",
        ["home"] = "how {me} made a real home of {home}", ["showpiece"] = "how {me} made {home} the finest house on the lane",
        ["mend"] = "how {me} and {0} made up after their quarrel, and became friends", ["mend:b"] = "how {me} and {0} stopped quarrelling, and agreed to leave each other in peace", ["mend:lost"] = "how {me} tried to make up with {0}, and only made it worse",
        ["friend"] = "how {me} and {0} became close friends in {days}", ["friend:lost"] = "how {me} and {0} nearly became friends, and then fell out",
        ["love"] = "how {me} and {0} fell in love, and set up home together", ["love:b"] = "how {me} and {0} have stayed a couple, each in their own home", ["love:lost"] = "how it did not last between {me} and {0}",
        ["work"] = "how {me} worked their way up at the {work}", ["work:b"] = "how {me} won the trust of the whole crew at the {work}", ["work:lost"] = "how {me} had plans at the {work}, and nothing came of them",
        ["street"] = "how {me} got the whole lane together", ["street:b"] = "how {me} always has a place at the table for a friend",
        ["listen"] = "how {me} became the one everybody confides in", ["write"] = "how {me} wrote a book about everybody on the lane", ["write:b"] = "how {me} made up a story and sold it across the water",
        ["mind"] = "how much {me} has taught themselves", ["mind:b"] = "how {me} got {pupil} interested in learning",
        ["save"] = "how {me} saved up for {days}, a little at a time", ["save:b"] = "how {me} saved up and bought the house", ["save:lost"] = "how {me} had nearly saved enough when the rent fell behind",
        ["family"] = "how {me} always wanted a family, and has one", ["school"] = "how {me} went from the bottom of the class to the top",
        ["playmates"] = "how {me} made friends with the other children", ["table"] = "how {me} got everybody round one table",
        ["pillar"] = "how {me} became the one the whole lane turns to",
    };

    static string Told(GoalView v, string id)
    {
        var days = Math.Max(1, Math.Round(Days(v, v.Held?.Since)));
        var closest = v.World.Agents.Where((a) => a.Id != v.Me.Id && a.Id != v.Other?.Id && a.Life != null).OrderByDescending((a) => Family.Fondness(v.World, a, v.Me.Id)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();
        var skill = id.StartsWith("cook", StringComparison.Ordinal) ? "cooking" : "logic";
        var pupil = Pupils(v, skill).FirstOrDefault();
        var career = CareerOf(v)?.Id ?? v.Me.Life?.LostCareer;
        return (TOLD.TryGetValue(id, out var text) ? text : "how {me} set out to do something, and did it")
            .Replace("{me}", Life.First(v.Me), StringComparison.Ordinal).Replace("{0}", v.Name, StringComparison.Ordinal)
            .Replace("{days}", days == 1 ? "a day" : $"{days.Written()} days", StringComparison.Ordinal)
            .Replace("{who}", closest != null ? Life.First(closest) : "somebody", StringComparison.Ordinal).Replace("{pupil}", pupil != null ? Life.First(pupil) : "somebody", StringComparison.Ordinal)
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

    /// <summary>What the card of a turning says of no answer.</summary>
    public const string UNHURRIED = "There is no hurry. Without an answer nothing is decided, and the goal waits";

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
        if (way == "b" && held.Key is "cook" or "mind") held.Before = world.Agents.Where((a) => a.Id != agent.Id).ToDictionary((a) => a.Id, (a) => Skills.Points(a, TaughtIn(held.Key)));
        Aim(world, agent);
        var chosen = at.Choices[way == "a" ? 0 : 1];
        var line = $"{Life.First(agent)} has chosen: {char.ToLowerInvariant(chosen.Label[0])}{chosen.Label[1..]}";
        Life.Remember(world, agent, "goal", chosen.Label, null, 0.3, 44);
        Journal.Note(world, "goal_step", 34, $"{line} ({at.Title})", agent.Id);
        return (true, line);
    }

    /// <summary>
    /// At a turning: a resident goes the way they lean at once. The player's own household waits for as long as it takes: a way once taken is not
    /// taken back, so nobody takes it for them (<see cref="UNHURRIED"/> says so on the card). True while it still waits.
    /// </summary>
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
            return true;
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
