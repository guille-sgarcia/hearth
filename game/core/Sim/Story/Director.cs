using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>One way to answer a situation, for the card.</summary>
public sealed record StoryChoice(string Id, string Label, string Hint);

/// <summary>A situation waiting for the player: what it is, why it has come up, and the ways to answer it.</summary>
public sealed record StoryCard(string Id, string Kind, string Title, string Me, string? Other, string Cause, string Text, IReadOnlyList<StoryChoice> Choices, double Until);

/// <summary>
/// The lane's story director. Every so often it looks for something that could honestly come up now, out of what is
/// already so (<see cref="Situations"/>: who told whom what, who owes rent, whose lamp is on at three), and lets it.
/// Somebody of the played household waits for the player's word, for a day; anyone else, and anyone left waiting too
/// long, answers by their nature. What an answer sets going comes back days later, and is remembered by whoever it
/// touched.
/// <para>
/// It keeps its hands folded most of the time: anything from a day to four between one thing and the next, nothing twice
/// in <see cref="REST"/> days, nobody in two in a row, and nothing at all while somebody is newly in grief.
/// </para>
/// </summary>
public static class Director
{
    /// <summary>Situations open to the player at once, and past ones kept.</summary>
    public const int AT_ONCE = 1, KEEP = 60;
    /// <summary>Days before the same situation may come up again, for anyone.</summary>
    public const double REST = 24;
    /// <summary>Days somebody has been in one before they are in another.</summary>
    const double LET_BE = 4;
    /// <summary>Days between one and the next: at least, and how many more it may be (short waits oftener than long ones).</summary>
    const double GAP = 0.8, SPREAD = 3.6;
    /// <summary>How long the player has.</summary>
    public const double WAITS = 1440;
    /// <summary>How much sooner something comes to the played household than to another.</summary>
    const double OWN = 5;

    public static bool On(World world) => Life.On(world) && Family.On(world);

    public static StoryState StateOf(World world) => (world.Life ?? Life.Ensure(world)).Story ??= new StoryState();

    internal static string Serial(StoryState state)
    {
        var id = $"s{JsNumber.Format(state.NextId)}";
        state.NextId += 1;
        return id;
    }

    internal static Agent? Find(World world, string? id)
    {
        if (id != null) foreach (var agent in world.Agents) if (agent.Id == id) return agent;
        return null;
    }

    /// <summary>Whether a result on its way is one the game still knows how to tell.</summary>
    internal static bool Known(string? kind, string? answer) =>
        kind != null && answer != null && (kind.StartsWith("work:", StringComparison.Ordinal) ? WorkMoments.Returns(kind[5..], answer) : Situations.Def(kind)?.Answer(answer)?.Later != null);

    // ---- the clock

    /// <summary>Each life minute.</summary>
    internal static void Tick(World world, bool halfHour)
    {
        if (!On(world)) return;
        var state = StateOf(world);
        var now = Life.Now(world);
        if (state.NextAt <= 0) state.NextAt = now + (0.8 + Life.Hash(world, "story", "first") * 0.7) * 1440;
        // Somebody died, or moved off: what was between them goes too.
        state.Open.RemoveAll((ask) => See(world, ask) == null);
        foreach (var ask in state.Open.Where((ask) => now >= ask.Until).ToList())
        {
            var view = See(world, ask)!;
            state.Open.Remove(ask);
            if (Situations.Holds(view)) Resolve(world, view, ByNature(view), ask.Id, true);
        }
        if (!halfHour) return;
        var hour = Commute.MinuteOfDay(world.Clock.Minute) / 60;
        if (hour is >= 8 and < 21.5) foreach (var row in state.Later.Where((row) => now >= row.Due).ToList()) Come(world, state, row);
        Endings.Tick(world, state);
        if (now < state.NextAt || hour is < 8.5 or >= 20.5 || state.Open.Count > 0) return;
        if (!Begin(world, state, now)) state.NextAt = now + 180;
    }

    static StoryView? See(World world, StoryAsk ask)
    {
        var (me, other, third) = (Find(world, ask.Me), Find(world, ask.Other), Find(world, ask.Third));
        if (Situations.Def(ask.Kind) is not { } def || me?.Life == null || ask.Other != null && other == null || ask.Third != null && third == null) return null;
        return new StoryView(world, def, me, other, third, ask.What);
    }

    // ---- something comes up

    static bool Begin(World world, StoryState state, double now)
    {
        var today = Math.Floor(world.Clock.Day);
        // (A house in mourning is left alone, and so is a lane that is burying somebody.)
        if (world.Agents.Any((agent) => agent.Memory.Any((memory) => memory.Kind == "grief" && today - memory.Day <= 2))) return false;
        var lately = state.Past.Where((row) => today - row.Day < REST).Select((row) => row.Kind).ToHashSet();
        var busy = state.Past.Where((row) => today - row.Day < LET_BE).SelectMany((row) => new[] { row.Me, row.Other }).Where((id) => id != null).ToHashSet();
        var last = state.Past.LastOrDefault()?.Me;
        var found = new List<(StoryView View, double Weight)>();
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null || busy.Contains(agent.Id) || agent.Id == last) continue;
            var played = LifeGoals.Played(world, agent);
            foreach (var def in Situations.ALL)
            {
                if (lately.Contains(def.Id) || def.Young == Grown.Is(agent) || def.Young && Aging.YearsOf(agent) < 8) continue;
                if (def.Find(new StoryView(world, def, agent, null, null, null)) is not { } at) continue;
                if (at.Other != null && busy.Contains(at.Other.Id)) continue;
                // (Of two people it fits, sometimes the one and sometimes the other.)
                found.Add((new StoryView(world, def, agent, at.Other, at.Third, at.What), def.Weight * (played ? OWN : 1) * (0.4 + Life.Hash(world, agent.Id, def.Id, today))));
            }
        }
        if (found.Count == 0) return false;
        var roll = Life.Hash(world, "story", "pick", now) * found.Sum((row) => row.Weight);
        Raise(world, found.FirstOrDefault((row) => (roll -= row.Weight) < 0) is { View: not null } picked ? picked.View : found[^1].View);
        state.NextAt = now + (GAP + Math.Pow(Life.Hash(world, "story", "gap", now), 1.6) * SPREAD) * 1440;
        return true;
    }

    /// <summary>It comes up: put to the player if it is their household's, else answered there and then.</summary>
    internal static void Raise(World world, StoryView view)
    {
        var state = StateOf(world);
        var id = Serial(state);
        if (!LifeGoals.Played(world, view.Me))
        {
            Resolve(world, view, ByNature(view), id, false);
            return;
        }
        var now = Life.Now(world);
        state.Open.Add(new StoryAsk { Id = id, Kind = view.Def.Id, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, What = view.What, Since = now, Until = now + WAITS });
        Actions.Notify(world, $"{view.Def.Title}: {view.M} has something to decide");
    }

    /// <summary>Set one going now, if it holds for this person (a test, a preview, a script). False when it does not.</summary>
    public static bool Start(World world, string kind, string meId)
    {
        if (!On(world) || Situations.Def(kind) is not { } def || Find(world, meId) is not { Life: not null } me || StateOf(world).Open.Count >= AT_ONCE) return false;
        if (def.Young == Grown.Is(me) || def.Find(new StoryView(world, def, me, null, null, null)) is not { } at) return false;
        Raise(world, new StoryView(world, def, me, at.Other, at.Third, at.What));
        return true;
    }

    // ---- answers

    /// <summary>The start of a card's id when it is a goal come to a turning (<see cref="LifeGoals.Turning"/>): the rest is whose.</summary>
    const string GOAL = "goal:";

    /// <summary>What waits for the player now, or null: a situation first, else a goal of the household's that has come to a turning.</summary>
    public static StoryCard? Waiting(World world)
    {
        if (world.LifeOff) return null;
        if (world.Life?.Story?.Open.FirstOrDefault() is not { } ask || See(world, ask) is not { } view)
        {
            foreach (var agent in world.Agents)
                if (agent.Life?.Goals?.Now != null && LifeGoals.Played(world, agent) && LifeGoals.Turning(world, agent) is { } turn)
                    return new StoryCard(GOAL + agent.Id, "goal", turn.Title, agent.Id, null, $"{Life.First(agent)} has got this far, and there are two ways on.", turn.Question, turn.Choices, 0);
            return null;
        }
        return new StoryCard(ask.Id, ask.Kind, view.Def.Title, view.Me.Id, view.Other?.Id, view.Def.Cause(view), view.Def.Text(view), view.Def.Answers.Where((answer) => answer.If?.Invoke(view) != false).Select((answer) => new StoryChoice(answer.Id, answer.Label(view), answer.Hint)).ToList(), ask.Until);
    }

    /// <summary>The player's word on it. Returns how it went, to show.</summary>
    public static (bool Ok, string Line) Answer(World world, string askId, string answerId)
    {
        if (askId.StartsWith(GOAL, StringComparison.Ordinal)) return Find(world, askId[GOAL.Length..]) is { } whose ? LifeGoals.Turn(world, whose, answerId) : (false, "That has passed");
        if (world.Life?.Story is not { } state || state.Open.FirstOrDefault((ask) => ask.Id == askId) is not { } open || See(world, open) is not { } view) return (false, "That has passed");
        if (view.Def.Answer(answerId) is not { } answer || answer.If?.Invoke(view) == false) return (false, "That cannot be done now");
        state.Open.Remove(open);
        return (true, Resolve(world, view, answer, open.Id, true));
    }

    /// <summary>What this person would do, left to themselves: their nature, with a little of the day in it.</summary>
    internal static StoryAnswer ByNature(StoryView view) => view.Def.Answers.Where((answer) => answer.If?.Invoke(view) != false)
        .OrderByDescending((answer) => answer.Leans(view) + Life.Hash(view.World, view.Me.Id, view.Def.Id + answer.Id, Math.Floor(view.World.Clock.Day)) * 0.3).First();

    static string Resolve(World world, StoryView view, StoryAnswer answer, string id, bool own)
    {
        var state = StateOf(world);
        var now = Life.Now(world);
        var line = answer.Do(view);
        state.Past.Add(new StoryPast { Id = id, Kind = view.Def.Id, Me = view.Me.Id, Other = view.Other?.Id, Answer = answer.Id, Day = Math.Floor(world.Clock.Day), Line = line });
        if (state.Past.Count > KEEP) state.Past.RemoveAt(0);
        if (answer.Later != null)
        {
            // Some days on, at an hour when people are about.
            var day = Math.Floor(world.Clock.Day) + answer.Days.From + Math.Floor(Life.Hash(world, id, "later", now) * (answer.Days.To - answer.Days.From + 1));
            state.Later.Add(new StoryLater { Id = id, Kind = view.Def.Id, Answer = answer.Id, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, What = view.What, Since = now, Due = day * 1440 + (9 + Life.Hash(world, id, "hour", now) * 10) * 60 });
        }
        Life.Tell(world, line, Who(view), false, "story", own ? 62 : 46);
        return line;
    }

    static List<string> Who(StoryView view) => new[] { view.Me.Id, view.Other?.Id, view.Third?.Id }.Where((id) => id != null).Select((id) => id!).ToList();

    /// <summary>The day has come for what an answer set going.</summary>
    static void Come(World world, StoryState state, StoryLater row)
    {
        state.Later.Remove(row);
        var (me, other, third) = (Find(world, row.Me), Find(world, row.Other), Find(world, row.Third));
        // Somebody it was about has gone: it stays unfinished, as some things do.
        if (me?.Life == null || row.Other != null && other?.Life == null || row.Third != null && third?.Life == null) return;
        if (row.Kind.StartsWith("work:", StringComparison.Ordinal))
        {
            WorkMoments.Return(world, me, row.Kind[5..], row.Answer);
            return;
        }
        if (Situations.Def(row.Kind) is not { } def || def.Answer(row.Answer)?.Later is not { } later) return;
        var view = new StoryView(world, def, me, other, third, row.What) { Id = row.Id, Since = row.Since };
        var line = later(view);
        if (line.Length == 0) return;
        if (state.Past.LastOrDefault((past) => past.Id == row.Id) is { } was) was.Came = line;
        var own = Who(view).Any((id) => LifeGoals.Played(world, Find(world, id)!));
        Life.Tell(world, line, Who(view), own, "story", own ? 66 : 50);
    }

    /// <summary>A result that has another of its own, some days further on (<paramref name="answer"/> is one nobody is offered).</summary>
    internal static void Follow(StoryView view, string answer, double from, double to)
    {
        var (world, state, now) = (view.World, StateOf(view.World), Life.Now(view.World));
        var day = Math.Floor(world.Clock.Day) + from + Math.Floor(Life.Hash(world, view.Id + answer, "later", now) * (to - from + 1));
        state.Later.Add(new StoryLater { Id = view.Id, Kind = view.Def.Id, Answer = answer, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, What = view.What, Since = view.Since, Due = day * 1440 + (9 + Life.Hash(world, view.Id + answer, "hour", now) * 10) * 60 });
    }

    /// <summary>What has been going on, newest first, for whoever wants to read back: the household's own, or the whole lane's.</summary>
    public static List<StoryPast> Lately(World world, bool all = false, int most = 12) => (world.Life?.Story?.Past ?? new())
        .Where((row) => all || Find(world, row.Me) is { } me && LifeGoals.Played(world, me) || Find(world, row.Other) is { } other && LifeGoals.Played(world, other)).Reverse().Take(most).ToList();
}
