using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>The lane's works: one state for what wears, what is made and what is sold, its daily round, and reading it back from a save.</summary>
public static class Works
{
    public static bool On(World world) => Careers.On(world);

    internal static WorksState State(World world) => (world.Life ?? Life.Ensure(world)).Works ??= new WorksState();

    internal static double Today(World world) => Math.Floor(world.Clock.Day);

    /// <summary>Whether this was done today (or within some days).</summary>
    public static bool Did(World world, string what, double within = 1) =>
        world.Life?.Works is { } works && works.Did.TryGetValue(what, out var day) && Today(world) - day < within;

    internal static void Note(World world, string what) => State(world).Did[what] = Today(world);

    /// <summary>Each life minute: once a morning, the round.</summary>
    public static void Tick(World world)
    {
        if (!On(world)) return;
        Selling.Tick(world);
        var today = Today(world);
        if (world.Clock.Minute < 330) return;
        if (world.Life!.Works is { } was && was.Day >= today) return;
        var works = State(world);
        var first = works.Day < 0;
        works.Day = today;
        if (first) return;
        foreach (var kind in works.Sold.Keys.ToList())
        {
            works.Sold[kind] = works.Sold[kind] * 0.75;
            if (works.Sold[kind] < 0.1) works.Sold.Remove(kind);
        }
        foreach (var what in works.Did.Where((row) => today - row.Value > 40).Select((row) => row.Key).ToList()) works.Did.Remove(what);
        Selling.Morning(world, works, today);
        Upkeep.Morning(world, works, today);
    }
}

public static class WorksSave
{
    /// <summary>A home or a person is gone: what was kept for them goes too, as a load would have it.</summary>
    internal static void Forget(World world, string? home, string? who = null)
    {
        if (world.Life?.Works is not { } works) return;
        if (home != null)
        {
            works.Table.Remove(home);
            works.Repairs.RemoveAll((job) => job.HomeId == home);
        }
        if (who == null) return;
        works.Sittings.Remove(who);
        works.SittingsWent.Remove(who);
        works.Made.RemoveAll((made) => made.By == who);
        works.Repairs.RemoveAll((job) => job.For == who);
        foreach (var job in works.Repairs) if (job.TakenBy == who) job.TakenBy = null;
    }

    static readonly HashSet<string> KINDS = new() { "painting", "basket", "preserve", "carving", "story" };

    static OrderedMap<double> Numbers(OrderedMap<double>? map, Func<string, bool> keep, double least, double most)
    {
        var clean = new OrderedMap<double>();
        foreach (var (key, value) in map ?? new()) if (!string.IsNullOrEmpty(key) && keep(key) && double.IsFinite(value)) clean[key] = Math.Clamp(value, least, most);
        return clean;
    }

    public static void Clean(World world, LifeState state, HashSet<string> people, HashSet<string> homes)
    {
        if (state.Works is not { } works) return;
        works.Worn = Numbers(works.Worn, (id) => true, 0, 100);
        works.Broken = Numbers(works.Broken, (id) => true, 0, 1e6);
        works.Sold = Numbers(works.Sold, KINDS.Contains, 0, 100);
        works.Did = Numbers(works.Did, (key) => key.Contains(':'), -1, 1e6);
        works.Sittings = Numbers(works.Sittings, people.Contains, 0, 10);
        works.SittingsWent = Numbers(works.SittingsWent, people.Contains, 0, 10);
        var table = new OrderedMap<string>();
        foreach (var (home, how) in works.Table ?? new()) if (homes.Contains(home) && how is "well" or "fine") table[home] = how;
        works.Table = table;
        works.Made = (works.Made ?? new()).Where((made) => made != null && KINDS.Contains(made.Kind ?? "") && people.Contains(made.By ?? "") && !string.IsNullOrEmpty(made.Id) && double.IsFinite(made.Quality) && double.IsFinite(made.Day))
            .Select((made) => { made.Quality = Math.Clamp(made.Quality, 0, 1); made.Label ??= made.Kind; return made; }).GroupBy((made) => made.Id).Select((g) => g.First()).ToList();
        works.Repairs = (works.Repairs ?? new()).Where((job) => job != null && !string.IsNullOrEmpty(job.Id) && homes.Contains(job.HomeId ?? "") && people.Contains(job.For ?? "") && double.IsFinite(job.Until) && double.IsFinite(job.Marks))
            .Select((job) =>
            {
                job.Marks = Math.Clamp(Math.Floor(job.Marks), 1, 200);
                job.Label ??= "something";
                if (job.TakenBy != null && !people.Contains(job.TakenBy)) job.TakenBy = null;
                return job;
            }).GroupBy((job) => job.Id).Select((g) => g.First()).ToList();
        if (!double.IsFinite(works.Day)) works.Day = -1;
        works.Serial = double.IsFinite(works.Serial) && works.Serial >= 1 ? Math.Floor(works.Serial) : 1 + works.Made.Count + works.Repairs.Count;
    }
}
