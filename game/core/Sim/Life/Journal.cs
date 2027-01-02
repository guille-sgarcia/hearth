using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>One thing that happened, in a plain sentence, with who it was about. Written when it happens, never made up later.</summary>
public sealed class JournalEntry : JsObject
{
    /// <summary>"j12".</summary>
    public string Id { get; set; } = "";
    public double Day { get; set; }
    public double Minute { get; set; }
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public List<string> Who { get; set; } = new();
    /// <summary>How much it matters, 0..100.</summary>
    public double Weight { get; set; }
    /// <summary>The memory it was written from, if any (<see cref="Memory.Id"/>).</summary>
    public string? Source { get; set; }
    public double? X { get; set; }
    public double? Z { get; set; }
    public double? Story { get; set; }
    public List<string>? Names { get; set; }
    /// <summary>The events a line gathers when it speaks of several ("spent time with Nia, Ren and Tess").</summary>
    public List<string>? Of { get; set; }
    /// <summary>In the evening's recap; the rest of the page is under "Also".</summary>
    public bool? Top { get; set; }
}

/// <summary>A day's page: the recap's lines and a few more, in the order they happened.</summary>
public sealed class JournalDay : JsObject
{
    public double Day { get; set; }
    /// <summary>The household it was written for.</summary>
    public string Household { get; set; } = "";
    public List<JournalEntry> Lines { get; set; } = new();
}

/// <summary>A week in a few lines, kept long after its days have gone.</summary>
public sealed class JournalWeek : JsObject
{
    /// <summary>1 for days 1 to 7.</summary>
    public double Week { get; set; }
    /// <summary>"2 new friendships · 1 falling-out": counted over the whole lane.</summary>
    public string Tally { get; set; } = "";
    public List<JournalEntry> Lines { get; set; } = new();
}

public sealed class JournalState : JsObject
{
    /// <summary>What has happened today, so far.</summary>
    public List<JournalEntry> Today { get; set; } = new();
    /// <summary>Past pages, oldest first.</summary>
    public List<JournalDay> Days { get; set; } = new();
    public List<JournalWeek> Weeks { get; set; } = new();
    /// <summary>What this week's tally has counted, by kind.</summary>
    public OrderedMap<double> Counts { get; set; } = new();
    public double NextId { get; set; } = 1;
    /// <summary>The last day whose recap was offered (0: none yet).</summary>
    public double Offered { get; set; }
    /// <summary>Goes up with every change, so the view redraws only then. Not saved.</summary>
    [JsonIgnore] public long Revision { get; set; }
}

/// <summary>
/// The household journal. Everything worth telling is written down as it happens (<see cref="Note"/>:
/// the lane's story lines, and the memories the household and its neighbours make), and at the day's end,
/// when the played person goes to bed or at midnight, three to six lines are picked for the household's
/// recap: by how much they matter, whom they concern, and whether they are news after the last few days'.
/// Nothing is written that did not happen: a line is an entry, or several of the same small kind gathered.
/// The save keeps <see cref="KEEP_DAYS"/> pages of at most <see cref="PAGE"/> lines and <see cref="KEEP_WEEKS"/> weeks.
/// </summary>
public static partial class Journal
{
    public const int KEEP_DAYS = 28, KEEP_WEEKS = 26, PAGE = 10, KEEP_TODAY = 60;
    public const int FEWEST = 3, MOST = 6;
    /// <summary>A line past the third has to matter at least this much.</summary>
    const double WORTH = 34;

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    static string Name(World world, string? id) => Life.NameOf(world, id);

    static JournalState StateOf(World world) => (world.Life ?? Life.Ensure(world)).Journal ??= new JournalState();

    // ---- writing it down

    /// <summary>Kinds that are the same whichever way round: "Nia and Ren had a good talk" is one event, not two.</summary>
    static readonly HashSet<string> MUTUAL = new() { "talk", "laugh", "confide", "ate", "friends", "drift", "row", "sweet" };

    /// <summary>Write down something that happened. The same thing between the same people the same day stays one entry.</summary>
    public static JournalEntry? Note(World world, string kind, double weight, string text, params string[] who) => Note(world, kind, weight, text, who, null);

    public static JournalEntry? Note(World world, string kind, double weight, string text, IReadOnlyList<string> who, string? source)
    {
        if (!Life.On(world) || string.IsNullOrWhiteSpace(text)) return null;
        var state = StateOf(world);
        var people = who.Where((id) => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var same = state.Today.FirstOrDefault((entry) => entry.Kind == kind && entry.Who.Count == people.Count
            && (MUTUAL.Contains(kind) ? entry.Who.All(people.Contains) : entry.Who.SequenceEqual(people)));
        state.Revision += 1;
        if (same != null)
        {
            // It happened again: it matters a little more, and the first telling stands.
            if (kind == "row" && world.Life?.RecentReactions?.LastOrDefault() is { Kind: "argue" } row && row.EventSource == source)
                row.EventSource = same.Source;
            same.Weight = Math.Min(100, Math.Max(same.Weight, weight) + 1);
            return same;
        }
        var subject = people.Count > 0 ? Find(world, people[0]) : null;
        var entry = new JournalEntry
        {
            Id = $"j{JsNumber.Format(state.NextId)}", Day = world.Clock.Day, Minute = Math.Floor(world.Clock.Minute), Kind = kind,
            X = subject?.X, Z = subject?.Z, Story = subject == null ? null : subject.Story ?? 0,
            Names = people.Select(id => Find(world, id)?.Name ?? Family.NameOf(world, id)).ToList(),
            Text = Sentence(text), Who = people, Weight = Math.Max(0, Math.Min(100, weight)), Source = source,
        };
        state.NextId += 1;
        state.Today.Add(entry);
        if (Counted(kind) != null) state.Counts[kind] = (state.Counts.TryGetValue(kind, out var had) ? had : 0) + 1;
        // Tally the event, but don't print an identical sentence again this week.
        if (PrintedRecently(state, entry.Day, entry.Text)) { state.Today.Remove(entry); return null; }
        if (state.Today.Count > KEEP_TODAY)
        {
            var least = state.Today.Take(state.Today.Count - 1).OrderBy((item) => item.Weight).ThenBy((item) => item.Minute).First();
            state.Today.Remove(least);
        }
        return entry;
    }

    static string Sentence(string text)
    {
        var clean = text.Trim();
        clean = char.ToUpperInvariant(clean[0]) + clean[1..];
        return clean[^1] is '.' or '!' or '?' ? clean : clean + ".";
    }

    static bool PrintedRecently(JournalState state, double day, string text) =>
        state.Days.Any(p => p.Day < day && day - p.Day < 7 && p.Lines.Any(l => l.Text == text));

    /// <summary>Someone saw it happen: the entry for it says so.</summary>
    public static void Saw(World world, Agent witness, string kind, string a, string b)
    {
        var entry = world.Life?.Journal?.Today.LastOrDefault((item) => item.Kind == kind && item.Who.Count >= 2 && item.Who.Take(2).Contains(a) && item.Who.Take(2).Contains(b));
        if (entry == null || entry.Who.Contains(witness.Id) || entry.Who.Count > 2) return;
        entry.Names ??= entry.Who.Select(id => Family.NameOf(world, id)).ToList();
        entry.Names.Add(witness.Name);
        entry.Who.Add(witness.Id);
        entry.Text = $"{entry.Text} {Life.First(witness)} saw it all.";
        entry.Weight = Math.Min(100, entry.Weight + 3);
        world.Life!.Journal!.Revision += 1;
    }

    // ---- the day's end

    /// <summary>Once a sim minute: the played person has gone to bed for the night, so the day can be told.</summary>
    public static void Tick(World world)
    {
        var state = world.Life?.Journal;
        if (state == null || state.Offered >= world.Clock.Day || Commute.MinuteOfDay(world.Clock.Minute) < 19 * 60) return;
        var player = world.Agents.FirstOrDefault((agent) => agent.Role == "player");
        if (player?.Action is not { Type: "use", Verb: "sleep", Stage: "hold" } use || use.Clip == "nap" || use.Label == LiveOffers.RELAX) return;
        Offer(world, state, world.Clock.Day);
    }

    static void Offer(World world, JournalState state, double day)
    {
        var page = Page(world, state, day);
        state.Offered = day;
        state.Revision += 1;
        if (page.Lines.Count == 0) state.Days.Remove(page);
    }

    /// <summary>A day has turned: the last one is told if it was not yet, its late events are added, and a full week is summed up.</summary>
    public static void EndDay(World world, double day)
    {
        var state = world.Life?.Journal;
        if (state == null) return;
        if (state.Offered < day) Offer(world, state, day);
        else if (state.Days.LastOrDefault((page) => page.Day == day) is { } told) Later(world, state, told);
        state.Today.RemoveAll((entry) => entry.Day <= day);
        if (day % 7 == 0) SumUp(world, state, day / 7);
        while (state.Days.Count > KEEP_DAYS) state.Days.RemoveAt(0);
        while (state.Weeks.Count > KEEP_WEEKS) state.Weeks.RemoveAt(0);
        state.Revision += 1;
    }

    /// <summary>What happened after the recap was given goes on the page too, under "Also" (or in the recap's place, if it was a big thing).</summary>
    static void Later(World world, JournalState state, JournalDay page)
    {
        var held = page.Lines.SelectMany((line) => line.Of ?? new List<string> { line.Id }).ToHashSet();
        var after = Candidates(world, state, page.Day, HomeOf(world, page.Household)).Where((item) => !held.Contains(item.Entry.Id) && item.Score >= WORTH && item.Entry.Of == null).OrderByDescending((item) => item.Score);
        foreach (var (entry, score) in after)
        {
            if (page.Lines.Count >= PAGE) break;
            if (page.Lines.Any((line) => Clash(line, entry))) continue;
            entry.Top = score >= 70 && page.Lines.Count((line) => line.Top == true) < MOST ? true : null;
            page.Lines.Add(entry);
        }
        page.Lines = InOrder(page.Lines);
    }

    static List<JournalEntry> InOrder(IEnumerable<JournalEntry> lines) => lines.OrderBy((line) => line.Minute).ThenBy((line) => line.Id, StringComparer.Ordinal).ToList();

    static Household? HomeOf(World world, string id) => world.Households.FirstOrDefault((home) => home.Id == id);

    static Household? Played(World world)
    {
        var player = world.Agents.FirstOrDefault((agent) => agent.Role == "player");
        return player != null ? HomeOf(world, player.HouseholdId) : world.Households.FirstOrDefault();
    }

    static JournalDay Page(World world, JournalState state, double day)
    {
        var home = Played(world);
        var page = new JournalDay { Day = day, Household = home?.Id ?? "" };
        var pool = Candidates(world, state, day, home);
        var chosen = new List<JournalEntry>();
        while (chosen.Count < MOST && pool.Count > 0)
        {
            // The best of what is left, less what repeats a line already on the page.
            var best = pool.Select((item) => (item.Entry, Score: item.Score - Sameness(chosen, item.Entry))).OrderByDescending((item) => item.Score).ThenBy((item) => item.Entry.Minute).First();
            pool.RemoveAll((item) => item.Entry == best.Entry);
            if (chosen.Any((line) => Clash(line, best.Entry))) continue;
            if (chosen.Count >= FEWEST && best.Score < WORTH) break;
            if (best.Score < 0) break;
            best.Entry.Top = true;
            chosen.Add(best.Entry);
        }
        foreach (var (entry, score) in pool.OrderByDescending((item) => item.Score))
        {
            if (chosen.Count >= PAGE || score < WORTH * 0.7) break;
            if (!chosen.Any((line) => Clash(line, entry))) chosen.Add(entry);
        }
        foreach (var line in chosen)
            line.Names ??= line.Who.Select(id => Find(world, id)?.Name ?? Family.NameOf(world, id)).ToList();
        page.Lines = InOrder(chosen);
        state.Days.RemoveAll((item) => item.Day == day);
        state.Days.Add(page);
        return page;
    }

    /// <summary>Steps of one thing between the same people: the page keeps the biggest ("had their first kiss" says they flirted).</summary>
    static readonly string[][] THREADS =
    {
        new[] { "crush", "flirting", "dating", "partners", "movein", "sweet", "seen" },
        new[] { "talk", "laugh", "confide", "ate", "friends", "kindness", "sweet" },
        new[] { "expecting", "baby_news", "born" },
        new[] { "row", "feud", "breakup", "offended", "snub", "turned_down", "cold" },
    };

    static bool Clash(JournalEntry a, JournalEntry b)
    {
        if (a.Text == b.Text) return true;
        // One pot of stew is one line, whether it says who cooked it or who liked it; a birthday that makes an elder says so once.
        if (a.Kind is "cooking" or "cooked" && b.Kind is "cooking" or "cooked" && a.Who.Count > 0 && b.Who.Count > 0) return a.Who[^1] == b.Who[^1];
        if (a.Kind is "birthday" or "stage" && b.Kind is "birthday" or "stage") return a.Who.SequenceEqual(b.Who);
        if (a.Who.Count < 2 || b.Who.Count < 2) return a.Id == b.Id;
        if (!(a.Who.Take(2).All(b.Who.Take(2).Contains))) return false;
        return a.Kind == b.Kind || THREADS.Any((thread) => thread.Contains(a.Kind) && thread.Contains(b.Kind));
    }

    static double Sameness(List<JournalEntry> chosen, JournalEntry entry)
    {
        double sum = 0;
        foreach (var line in chosen)
        {
            if (line.Kind == entry.Kind) sum += 16;
            if (line.Who.Count > 0 && entry.Who.Count > 0 && line.Who.All(entry.Who.Contains)) sum += 10;
        }
        return sum;
    }

    /// <summary>The day's entries with what each is worth to this household: its own first, then the people it knows; strangers only for big news.</summary>
    static List<(JournalEntry Entry, double Score)> Candidates(World world, JournalState state, double day, Household? home)
    {
        var members = home?.MemberIds ?? new List<string>();
        var today = state.Today.Where((entry) => entry.Day == day).ToList();
        var pool = Gather(world, today, members);
        var recent = state.Days.Where((page) => page.Day < day && page.Day >= day - 4).ToList();
        var list = new List<(JournalEntry, double)>();
        foreach (var entry in pool)
        {
            if (PrintedRecently(state, day, entry.Text)) continue;
            var score = entry.Weight;
            if (entry.Who.Take(2).Any(members.Contains)) score += 26;
            else if (entry.Who.Any(members.Contains)) score += 16;
            else
            {
                var tie = entry.Who.SelectMany((id) => members.Select((member) => Tie(world, member, id))).DefaultIfEmpty(0).Max();
                if (tie <= 0 && entry.Weight < 60) continue;
                score += tie;
                if (entry.Weight < 24) continue;
            }
            foreach (var page in recent)
            {
                var ago = day - page.Day;
                foreach (var line in page.Lines)
                {
                    if (line.Top != true || line.Kind != entry.Kind) continue;
                    score -= line.Who.Count == entry.Who.Count && line.Who.All(entry.Who.Contains) ? (entry.Weight < 50 ? 34 : 20) / ago : 7 / ago;
                }
            }
            list.Add((entry, score));
        }
        return list;
    }

    /// <summary>How well a household member knows someone: more for a friend, a romance or a feud, nothing for a stranger.</summary>
    static double Tie(World world, string member, string id)
    {
        var bond = Life.BondOf(world, member, id);
        if (bond == null) return 0;
        if (bond.Romance is not ("" or "attracted") || bond.Feud.Length > 0) return 14;
        return bond.Stage switch { "close_friend" => 14, "good_friend" => 11, "friend" => 8, "acquaintance" => 2, _ => 0 };
    }

    /// <summary>A member's small talk of the day becomes one line; everything else stands by itself.</summary>
    static List<JournalEntry> Gather(World world, List<JournalEntry> today, List<string> members)
    {
        var small = today.Where((entry) => entry.Kind is "talk" or "laugh" or "ate").ToList();
        var left = today.Except(small).ToList();
        var taken = new HashSet<string>();
        foreach (var member in members)
        {
            var mine = small.Where((entry) => entry.Who.Contains(member) && !taken.Contains(entry.Id)).ToList();
            var others = mine.SelectMany((entry) => entry.Who).Where((id) => id != member).Distinct().ToList();
            if (others.Count < 2) continue;
            foreach (var entry in mine) taken.Add(entry.Id);
            var names = others.Select((id) => Name(world, id)).ToList();
            var shown = names.Count > 4 ? names.Take(3).Append($"{names.Count - 3} others").ToList() : names;
            var laughs = mine.Count((entry) => entry.Kind == "laugh") * 2 > mine.Count;
            left.Add(new JournalEntry
            {
                X = mine[^1].X, Z = mine[^1].Z, Story = mine[^1].Story,
                Id = mine[0].Id, Day = mine[0].Day, Minute = mine[^1].Minute, Kind = "company",
                Text = Sentence($"{Name(world, member)} {(laughs ? "had a laugh with" : "spent time with")} {And(shown)}"),
                Who = others.Prepend(member).ToList(), Weight = 12 + Math.Min(4, others.Count) * 2, Of = mine.Select((entry) => entry.Id).ToList(),
            });
        }
        // Doorstep calls are gathered too: where a member called, and who came by.
        foreach (var member in members)
        {
            var mine = left.Where((entry) => entry.Kind == "visit" && entry.Who.Count == 2 && entry.Who[1] == member).ToList();
            var hosts = mine.Select((entry) => entry.Who[0]).Distinct().ToList();
            if (hosts.Count < 2) continue;
            left.RemoveAll(mine.Contains);
            left.Add(new JournalEntry
            {
                X = mine[^1].X, Z = mine[^1].Z, Story = mine[^1].Story,
                Id = mine[0].Id, Day = mine[0].Day, Minute = mine[^1].Minute, Kind = "visit", Text = Sentence($"{Name(world, member)} went visiting, and {And(hosts.Select((id) => Name(world, id)).ToList())} asked them in"),
                Who = hosts.Prepend(member).ToList(), Weight = 20, Of = mine.Select((entry) => entry.Id).ToList(),
            });
        }
        var calls = left.Where((entry) => entry.Kind == "visit" && entry.Of == null && members.Contains(entry.Who[0])).ToList();
        var callers = calls.Select((entry) => entry.Who[1]).Distinct().ToList();
        if (callers.Count >= 2)
        {
            left.RemoveAll(calls.Contains);
            left.Add(new JournalEntry
            {
                X = calls[^1].X, Z = calls[^1].Z, Story = calls[^1].Story,
                Id = calls[0].Id, Day = calls[0].Day, Minute = calls[^1].Minute, Kind = "visit", Text = Sentence($"{And(callers.Select((id) => Name(world, id)).ToList())} came by {HomeOf(world, Find(world, calls[0].Who[0])!.HouseholdId)?.Name ?? "the house"}"),
                Who = callers.Prepend(calls[0].Who[0]).ToList(), Weight = 20, Of = calls.Select((entry) => entry.Id).ToList(),
            });
        }
        left.AddRange(small.Where((entry) => !taken.Contains(entry.Id)));
        return left;
    }

    /// <summary>"Nia", "Nia and Ren", "Nia, Ren and Tess".</summary>
    public static string And(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "nobody",
        1 => names[0],
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
    };

    // ---- the week

    /// <summary>What the week's tally says of a kind: one of it, and more.</summary>
    static (string One, string Many)? Counted(string kind) => kind switch
    {
        "friends" => ("new friendship", "new friendships"),
        "dating" => ("new couple", "new couples"),
        "movein" => ("move", "moves"),
        "breakup" => ("breakup", "breakups"),
        "feud" => ("falling-out", "fallings-out"),
        "peace" => ("peace made", "peaces made"),
        "row" => ("row", "rows"),
        "birthday" => ("birthday", "birthdays"),
        "gathering" => ("gathering", "gatherings"),
        "work" => ("job change", "job changes"),
        "goal" => ("goal reached", "goals reached"),
        "born" => ("new arrival", "new arrivals"),
        "died" => ("farewell", "farewells"),
        "moved" => ("new address", "new addresses"),
        _ => null,
    };

    static void SumUp(World world, JournalState state, double week)
    {
        var from = week * 7 - 6;
        var lines = state.Days.Where((page) => page.Day >= from && page.Day <= week * 7).SelectMany((page) => page.Lines).Where((line) => line.Weight >= 34 && line.Kind is not ("outing" or "birthday")).ToList();
        var best = new List<JournalEntry>();
        while (best.Count < 4 && lines.Count > 0)
        {
            var next = lines.OrderByDescending((line) => line.Weight - Sameness(best, line)).ThenBy((line) => line.Day).First();
            lines.Remove(next);
            if (best.Any((line) => Clash(line, next))) continue;
            best.Add(next);
        }
        var tally = new List<string>();
        foreach (var (kind, count) in state.Counts)
            if (Counted(kind) is { } words) tally.Add($"{JsNumber.Format(count)} {(count == 1 ? words.One : words.Many)}");
        state.Counts = new OrderedMap<double>();
        if (best.Count == 0 && tally.Count == 0) return;
        state.Weeks.RemoveAll((item) => item.Week == week);
        state.Weeks.Add(new JournalWeek
        {
            Week = week, Tally = string.Join(" · ", tally),
            Lines = best.OrderBy((line) => line.Day).ThenBy((line) => line.Minute).Select((line) => new JournalEntry
            {
                X = line.X, Z = line.Z, Story = line.Story, Names = line.Names?.ToList(),
                Id = line.Id, Day = line.Day, Minute = line.Minute, Kind = line.Kind, Text = line.Text, Who = line.Who.ToList(), Weight = line.Weight, Source = line.Source, Of = line.Of?.ToList(),
            }).ToList(),
        });
    }

    // ---- saves

    static double Finite(double value, double fallback) => double.IsFinite(value) ? value : fallback;

    static List<JournalEntry> Clean(List<JournalEntry>? lines, int most) => (lines ?? new())
        .Where((line) => line != null && !string.IsNullOrEmpty(line.Id) && !string.IsNullOrEmpty(line.Text) && double.IsFinite(line.Day))
        .Select((line) =>
        {
            line.Kind ??= "";
            line.Minute = Finite(line.Minute, 0);
            line.Weight = Math.Max(0, Math.Min(100, Finite(line.Weight, 0)));
            line.Who = (line.Who ?? new()).Where((id) => !string.IsNullOrEmpty(id)).ToList();
            if (!double.IsFinite(line.X ?? 0) || !double.IsFinite(line.Z ?? 0) || !double.IsFinite(line.Story ?? 0))
                line.X = line.Z = line.Story = null;
            line.Names = line.Names?.Take(line.Who.Count).Select(n => string.IsNullOrWhiteSpace(n) ? "someone" : n).ToList();
            line.Of = line.Of?.Where((id) => !string.IsNullOrEmpty(id)).ToList();
            return line;
        }).Take(most).ToList();

    /// <summary>A saved journal, checked: broken entries go, and the bounds hold.</summary>
    public static void Repair(LifeState life)
    {
        var state = life.Journal;
        if (state == null) return;
        state.Revision++;
        state.Today = Clean(state.Today, KEEP_TODAY);
        // (Tonight's page is written before the oldest one goes, at midnight: one more than is kept, till then.)
        state.Days = (state.Days ?? new()).Where((page) => page != null && double.IsFinite(page.Day))
            .Select((page) => { page.Household ??= ""; page.Lines = Clean(page.Lines, PAGE); return page; })
            .Where((page) => page.Lines.Count > 0).GroupBy((page) => page.Day).Select((group) => group.Last()).OrderBy((page) => page.Day).TakeLast(KEEP_DAYS + 1).ToList();
        state.Weeks = (state.Weeks ?? new()).Where((week) => week != null && double.IsFinite(week.Week))
            .Select((week) => { week.Tally ??= ""; week.Lines = Clean(week.Lines, 4); return week; }).OrderBy((week) => week.Week).TakeLast(KEEP_WEEKS).ToList();
        var counts = new OrderedMap<double>();
        foreach (var (kind, count) in state.Counts ?? new OrderedMap<double>()) if (Counted(kind) != null && double.IsFinite(count) && count > 0) counts[kind] = count;
        state.Counts = counts;
        state.Offered = Finite(state.Offered, 0);
        // An evening's page holds the day's own entries, not copies: what happens again after it is written still tells on both.
        // Read back they were two of each, and only one of them went on counting.
        // Gathered visits reuse the first visit's id and kind, but summarise several distinct entries.
        foreach (var page in state.Days)
            page.Lines = page.Lines.Select((line) => line.Of != null ? line :
                state.Today.FirstOrDefault((entry) => entry.Id == line.Id && entry.Day == line.Day && entry.Kind == line.Kind) ?? line).ToList();
        var highest = state.Today.Concat(state.Days.SelectMany((page) => page.Lines)).Select((line) => line.Id.StartsWith('j') && double.TryParse(line.Id[1..], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        state.NextId = Math.Max(highest + 1, Math.Floor(Finite(state.NextId, 1)));
    }
}
