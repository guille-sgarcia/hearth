using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Hearth.Core.Sim;

/// <summary>A happening as the HUD shows it.</summary>
public sealed record TownEventView(string Id, string Kind, string Title, string Place, double Day, double Start, double End,
    string State, bool Covered, bool Indoors, double X, double Z, double Radius, string? HostId, int Came, string When);

/// <summary>A notice as the HUD shows it.</summary>
public sealed record TownNoteView(double Day, double Minute, string Kind, string Text, IReadOnlyList<string> Who);

/// <summary>
/// The town as the view reads it: the date, the happenings and the notices. Immutable, built on the
/// sim thread only when the town changes (its revision or the hour), and shared between snapshots.
/// </summary>
public sealed class TownView
{
    public long Revision { get; init; }
    public SeasonDate Date { get; init; } = Seasons.DateOf(1);
    public double SeasonDays { get; init; } = Seasons.DEFAULT_SEASON_DAYS;
    public bool FairStart { get; init; }
    /// <summary>Happenings on now, then those to come, soonest first.</summary>
    public IReadOnlyList<TownEventView> Events { get; init; } = Array.Empty<TownEventView>();
    /// <summary>Newest last.</summary>
    public IReadOnlyList<TownNoteView> Notes { get; init; } = Array.Empty<TownNoteView>();

    public static readonly TownView Empty = new();

    sealed class Cache { public long Revision = -1; public double Hour = -1; public TownView View = Empty; }
    static readonly ConditionalWeakTable<TownState, Cache> cache = new();

    /// <summary>The view of this world's town, rebuilt only when something in it changed.</summary>
    public static TownView Of(World world)
    {
        var town = world.Town;
        if (town == null) return Empty;
        var held = cache.GetValue(town, (_) => new Cache());
        var hour = world.Clock.Day * 24 + Math.Floor(world.Clock.Minute / 60);
        if (held.Revision == town.Revision && held.Hour == hour) return held.View;
        held.Revision = town.Revision;
        held.Hour = hour;
        held.View = new TownView
        {
            Revision = town.Revision,
            Date = Seasons.DateOf(world),
            SeasonDays = Seasons.SeasonDaysOf(world),
            FairStart = town.FairStart == true,
            Events = town.Events
                .Where((item) => item.State is "on" or "planned" && !Happenings.Private(item))
                .OrderBy((item) => item.State == "on" ? 0 : 1).ThenBy((item) => item.StartsAt).ThenBy((item) => item.Id, StringComparer.Ordinal)
                .Select((item) => new TownEventView(item.Id, item.Kind, item.Title, item.Place, item.Day, item.Start, item.End, item.State,
                    item.Covered, item.Indoors, item.X, item.Z, item.Radius, item.HostId, item.Came.Count, Happenings.When(world, item)))
                .ToList(),
            Notes = town.Notes.Select((note) => new TownNoteView(note.Day, note.Minute, note.Kind, note.Text, note.Who?.ToArray() ?? Array.Empty<string>())).ToList(),
        };
        return held.View;
    }
}
