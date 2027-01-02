using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// How the long goals ended (<see cref="LifeGoals"/>), and the lane's memory of it. An ending is news on its day; after
/// that somebody brings it up now and then, fondly or not, and whoever it is about hears of it. The oldest are let go.
/// </summary>
public static class Endings
{
    public const int KEEP = 30;
    /// <summary>Days before an ending is brought up, and between one telling and the next.</summary>
    const double FIRST = 6, AGAIN = 12;

    internal static void Add(World world, Agent agent, string key, string text, bool good)
    {
        var state = Director.StateOf(world);
        state.Endings.RemoveAll((row) => row.Who == agent.Id && row.Key == key);
        state.Endings.Add(new StoryEnding { Who = agent.Id, Name = Life.First(agent), Key = key, Text = text, Good = good, Day = Math.Floor(world.Clock.Day) });
        if (state.Endings.Count > KEEP) state.Endings.RemoveAt(0);
    }

    /// <summary>What the lane remembers of a person, newest first.</summary>
    public static List<StoryEnding> Of(World world, string id) => (world.Life?.Story?.Endings ?? new()).Where((row) => row.Who == id).Reverse().ToList();

    /// <summary>Of an evening, somebody who was there brings an old one up. Checked each half hour; once in several days at most.</summary>
    internal static void Tick(World world, StoryState state)
    {
        var minute = Commute.MinuteOfDay(world.Clock.Minute);
        if (minute is < 18.5 * 60 or >= 19 * 60 || state.Endings.Count == 0) return;
        var today = Math.Floor(world.Clock.Day);
        if (Life.Hash(world, "ending", "told", today) > 0.3 || state.Endings.Any((row) => today - (row.Told ?? -99) < 5)) return;
        var due = state.Endings.Where((row) => today - row.Day >= FIRST && today - (row.Told ?? row.Day) >= (row.Told == null ? FIRST : AGAIN)).ToList();
        if (due.Count == 0) return;
        var pick = due[(int)(Life.Hash(world, "ending", "which", today) * due.Count)];
        var about = Director.Find(world, pick.Who);
        // Whoever knew them well enough to have a view.
        var teller = world.Agents.Where((agent) => agent.Id != pick.Who && agent.Life != null && Grown.Is(agent) && !Law.Kept(world, agent.Id) && (about == null || SocialModel.Feelings(world, agent.Id, pick.Who).Familiarity >= 22))
            .OrderBy((agent) => Life.Hash(world, agent.Id, "teller", today)).FirstOrDefault();
        if (teller == null) return;
        pick.Told = today;
        var place = about == null || about.HouseholdId != teller.HouseholdId ? "over supper" : "at the sink";
        var (t, text) = (Life.First(teller), pick.Text);
        // (Everybody tells it their own way.)
        var line = pick.Good
            ? Voice.Say(teller, $"{t} was telling again, {place}, {text}", ("gruff", $"{t} says it was well done, {text}"), ("old", $"{t} likes to tell people {text}"), ("shy", $"{t} mentioned quietly, {place}, {text}"), ("wag", $"{t} had everybody laughing, {place}, about {text}"))
            : Voice.Say(teller, $"{t} was talking, {place}, about {text}", ("old", $"{t} still thinks it is a pity {text}"), ("shy", $"{t} mentioned quietly, {place}, {text}"));
        Life.Tell(world, line,
            about != null ? new List<string> { teller.Id, about.Id } : new List<string> { teller.Id }, false, "legend", 38);
        if (about?.Life == null) return;
        if (pick.Good)
        {
            Life.AddMoodlet(world, about, "remembered", "People still talk about what I did", 5, "happy", 1440);
            SocialModel.Nudge(world, teller.Id, about.Id, ("respect", 3));
        }
        else
        {
            Life.AddMoodlet(world, about, "remembered", "People still talk about how it went", -3, "tense", 720);
            SocialModel.Nudge(world, teller.Id, about.Id, ("friendship", 2));
        }
    }
}
