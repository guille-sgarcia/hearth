using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Hud;

/// <summary>A line of the journal: when, what, who it is about, and whether the recap had it.</summary>
public sealed record HudJournalLine(string Time, string Text, IReadOnlyList<string> Who, bool Top, double Weight)
{
    public string Id { get; init; } = "";
    public string? Source { get; init; }
}

/// <summary>A day's page, newest first in <see cref="HudJournal.Days"/>. <see cref="Title"/> is "Saturday · day 6".</summary>
public sealed record HudJournalDay(int Day, int Week, string Title, string Home, IReadOnlyList<HudJournalLine> Lines);

/// <summary>A week in short: "2 new friendships · 1 falling-out", and the days that mattered.</summary>
public sealed record HudJournalWeek(int Week, string Tally, IReadOnlyList<HudJournalLine> Lines);

/// <summary>The journal as the HUD shows it. Built anew only when <see cref="Revision"/> moves.</summary>
public sealed record HudJournal(long Revision, int Offered, IReadOnlyList<HudJournalDay> Days, IReadOnlyList<HudJournalWeek> Weeks,
    IReadOnlyList<HudJournalPerson> People)
{
    public IReadOnlyList<HudJournalLine> Today { get; init; } = System.Array.Empty<HudJournalLine>();
}

public sealed record HudJournalPerson(string Id, string Name);

/// <summary>The journal and the lane's opinions, read off the world for the HUD (on the sim's thread).</summary>
public static class JournalCapture
{
    static (JournalState Of, long Revision, int People, HudJournal View)? kept;

    public static HudJournal? Of(World world)
    {
        var journal = world.LifeOff ? null : world.Life?.Journal;
        if (journal == null) return null;
        // A new note also advances the revision.
        if (kept is { } last && ReferenceEquals(last.Of, journal) && last.Revision == journal.Revision && last.People == world.Agents.Count) return last.View;
        var view = new HudJournal(journal.Revision, (int)journal.Offered,
            journal.Days.Select((page) => new HudJournalDay((int)page.Day, WeekOf(page.Day), $"{Calendar.WeekdayName(page.Day)} · day {page.Day:0}",
                world.Households.FirstOrDefault((home) => home.Id == page.Household)?.Name ?? "",
                page.Lines.Select((line) => Line(line, false)).ToList())).Reverse().ToList(),
            journal.Weeks.Select((week) => new HudJournalWeek((int)week.Week, week.Tally, week.Lines.Select((line) => Line(line, true)).ToList())).Reverse().ToList(),
            world.Agents.Select((agent) => new HudJournalPerson(agent.Id, Life.First(agent))).ToList())
            { Today = journal.Today.Select(line => Line(line, false)).Reverse().ToArray() };
        kept = (journal, journal.Revision, world.Agents.Count, view);
        return view;
    }

    static int WeekOf(double day) => (int)((day - 1) / 7) + 1;

    static HudJournalLine Line(JournalEntry line, bool byDay) =>
        new(byDay ? Calendar.WeekdayName(line.Day)[..3] : Time.FormatClock(line.Minute), line.Text, line.Who.ToList(), byDay || line.Top == true, line.Weight) { Id = line.Id, Source = line.Source };

    public static List<HudStanding> StandingOf(World world, string id) =>
        world.LifeOff || world.Life == null ? new() : Repute.Of(world, id).Select((said) => new HudStanding(said.Label, said.Reason, said.Good)).ToList();
}
