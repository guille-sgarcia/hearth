using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>
/// A hundred days and more of a lane where dark stories are on. <c>REVIEW_LONG="seed days boil|plain turn|keep"</c>. "boil": every sixth day a pair is
/// brought to the boil; "turn": both settings are turned at random moments. Five times, at random, the lane is saved, read back, and both go on for a day.
/// </summary>
[Collection("Walk field")]
public class ReviewLong : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    readonly SortedDictionary<string, (int Times, string First)> faults = new(StringComparer.Ordinal);
    void Fault(World world, string kind, string what)
    {
        faults[kind] = faults.TryGetValue(kind, out var had) ? (had.Times + 1, had.First) : (1, $"day {Math.Floor(world.Clock.Day):0} {Time.FormatClock(world.Clock.Minute)} {what}");
    }

    static void Go(World world, double minutes, bool boil)
    {
        var end = Life.Now(world) + minutes;
        while (Life.Now(world) < end) { if (boil) Kit.Boil(world); SimLoop.Simulate(world, 1); }
    }

    [Fact]
    public void ALongLife()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_LONG") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        var (seed, days, boil, turn) = (double.Parse(parts[0]), double.Parse(parts[1]), parts[2] == "boil", parts[3] == "turn");
        BuildLife.ResetPublished();
        var world = CrimeSample.NewGame(seed);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var random = new Random((int)seed);
        var from = Life.Now(world);
        var end = from + days * 1440;
        var saves = Enumerable.Range(0, 5).Select((n) => from + (8 + random.NextDouble() * (days - 10)) * 1440).OrderBy((at) => at).ToList();
        var turns = turn ? Enumerable.Range(0, 7).Select((n) => from + (6 + random.NextDouble() * (days - 8)) * 1440).OrderBy((at) => at).ToList() : new List<double>();
        var half = 0.0;
        var week = 0.0;
        var sizes = new List<Dictionary<string, int>>();
        var bytes = new List<int>();
        var since = new Dictionary<string, (object Thing, double At)>();
        var homes = new Dictionary<string, (string Child, string Home, string Parent)>();
        var known = new HashSet<string>();
        var ends = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var small = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var turned = new List<string>();
        var (wrongly, jailed, played) = (0, 0, 0);
        double mineSince = -1;
        while (Life.Now(world) < end)
        {
            if (boil) Kit.Boil(world);
            SimLoop.Simulate(world, 1);
            var now = Life.Now(world);
            if (saves.Count > 0 && now >= saves[0]) { saves.RemoveAt(0); Fork(world, boil); }
            if (forks.Count > 0) Compare(world);
            if (turns.Count > 0 && now >= turns[0] && forks.Count == 0)
            {
                turns.RemoveAt(0);
                var petty = random.Next(3) == 0;
                var to = petty ? (Crime.Petty(world) ? "small off" : "small on") : Crime.DarkOf(world) switch { "everyone" => random.Next(2) == 0 ? "off" : "mine", _ => "everyone" };
                if (petty) Crime.SetPetty(world, to == "small on"); else Crime.SetDark(world, to);
                turned.Add($"{(now - from) / 1440:0}:{to}");
                mineSince = to == "mine" ? now : petty ? mineSince : -1;
                After(world, to);
            }
            var state = world.Life!.Crime;
            if (state == null || now < half) continue;
            half = now + 30;
            Look(world, state, now, since, homes, known, mineSince);
            foreach (var plan in state.Plans.Where((plan) => plan.State == "over" && known.Add("plan" + plan.Id))) ends[plan.End ?? "?"] = ends.GetValueOrDefault(plan.End ?? "?") + 1;
            foreach (var item in state.Cases.Where((item) => !Crime.IsDark(item.Kind) && known.Add("case" + item.Id))) small[item.Kind] = small.GetValueOrDefault(item.Kind) + 1;
            foreach (var row in state.Custody.Where((row) => row.State == "jail" && known.Add("jail" + row.Id))) { jailed++; if (Crime.CaseOf(world, row.CaseId)?.Doer != row.Who) wrongly++; }
            if (now < week) continue;
            week = now + 14 * 1440;
            sizes.Add(Sizes(world));
            bytes.Add(SaveFormat.SaveWorld(world, "x").Length);
        }
        sizes.Add(Sizes(world));
        bytes.Add(SaveFormat.SaveWorld(world, "x").Length);
        Kit.Out($"LONG {asked} grown {world.Agents.Count(Grown.Is)} of {world.Agents.Count} plans {string.Join(" ", ends.Select((row) => $"{row.Key}:{row.Value}"))} | small {string.Join(" ", small.Select((row) => $"{row.Key}:{row.Value}"))} | jailed {jailed} wrongly {wrongly} | turned {string.Join(" ", turned)} | save kB {string.Join(" ", bytes.Select((n) => n / 1000))}");
        // What has more at the end than in the middle, and more in the middle than after two weeks.
        var middle = sizes.Count / 2;
        foreach (var (path, count) in sizes[^1].OrderByDescending((row) => row.Value - sizes[middle].GetValueOrDefault(row.Key)))
            if (count >= 12 && count > sizes[middle].GetValueOrDefault(path) * 1.25 && sizes[middle].GetValueOrDefault(path) > sizes[1].GetValueOrDefault(path))
                Kit.Out($"GROWS {seed} {path} {string.Join(" ", sizes.Select((row) => row.GetValueOrDefault(path)))}");
        foreach (var (path, count) in sizes[^1].Where((row) => row.Key.StartsWith("Life.Crime", StringComparison.Ordinal) || row.Key.StartsWith("Life.Police", StringComparison.Ordinal))) Kit.Out($"SIZE {seed} {path} {string.Join(" ", sizes.Select((row) => row.GetValueOrDefault(path)))}");
        foreach (var (kind, (times, first)) in faults) Kit.Out($"FAULT {seed} {parts[2]} {parts[3]} {kind} x{times}: {first}");
        if (Environment.GetEnvironmentVariable("REVIEW_STRICT") == "1") Assert.Empty(faults);
    }

    void Fork(World world, bool boil)
    {
        var text = SaveFormat.SaveWorld(world, "x");
        var one = SaveFormat.LoadWorld(text);
        foreach (var (path, what) in ReviewSaves.Parts(text, SaveFormat.SaveWorld(one, "x"))) Fault(world, "save-differs " + path, what);
        // (What goes on must not be the lane itself, or looking would change it: two copies, one of them of a copy's own save.)
        var state = world.Life!.Crime;
        var stage = state == null ? "" : $"plans {string.Join(",", state.Plans.Where((plan) => plan.State != "over").Select((plan) => plan.State))} bodies {state.Bodies.Count} open {state.Cases.Count((item) => item.State is "open" or "charged")} kept {state.Custody.Count((row) => row.State is "held" or "jail")}";
        one.Clock.TimeScale = world.Clock.TimeScale;
        // The lane as it runs on against the one that was read back: the running one is saved first, and is compared at the end of the day.
        forks.Add((Life.Now(world) + 1440, one, stage));
        Go(one, 1440, boil);
        Published(world);
    }

    readonly List<(double At, World Copy, string Stage)> forks = new();

    /// <summary>The walk field is the lane's again.</summary>
    static void Published(World world) => BuildLife.PublishHousehold(world);

    void Compare(World world)
    {
        foreach (var fork in forks.Where((fork) => Life.Now(world) >= fork.At).ToList())
        {
            forks.Remove(fork);
            var parts = ReviewSaves.Parts(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(fork.Copy, "x"));
            Kit.Out($"FORK day {world.Clock.Day:0} {fork.Stage}: {(parts.Count == 0 ? "same" : $"{parts.Count} places {string.Join(" ", parts.Keys.Take(14))}")}");
            foreach (var (path, what) in parts) Fault(world, "goes-on-differently " + path, $"{fork.Stage}: {what}");
        }
    }

    void After(World world, string to)
    {
        var state = world.Life!.Crime;
        if (to == "off")
        {
            if (state!.Cases.Exists((item) => Crime.IsDark(item.Kind)) || state.Plans.Count + state.Grudges.Count + state.Bodies.Count + state.Signs.Count > 0) Fault(world, "off-keeps-records", $"{state.Cases.Count} {state.Plans.Count}");
            foreach (var agent in world.Agents)
            {
                foreach (var memory in agent.Memory) if ((memory.Kind ?? "").StartsWith("dark", StringComparison.Ordinal) || memory.Text.Contains("kill", StringComparison.Ordinal) || memory.Text.Contains("jail", StringComparison.Ordinal) || memory.Text.Contains("arrest", StringComparison.Ordinal)) Fault(world, $"off-keeps-memory-{memory.Kind}", $"{agent.Id}: {memory.Text}");
                foreach (var mood in agent.Life?.Moodlets ?? new()) if (mood.Id.StartsWith("dark", StringComparison.Ordinal)) Fault(world, "off-keeps-mood", mood.Label);
            }
            foreach (var note in world.Town?.Notes ?? new()) if (note.Text.Contains("kill", StringComparison.Ordinal) || note.Text.Contains("jail", StringComparison.Ordinal) || note.Text.Contains("arrest", StringComparison.Ordinal)) Fault(world, "off-keeps-notice", note.Text);
            var journal = world.Life.Journal;
            foreach (var (_, line) in Kit.Words(journal)) if (line.Contains("killed", StringComparison.Ordinal) || line.Contains(" jail", StringComparison.Ordinal) || line.Contains("sworn", StringComparison.Ordinal) || line.Contains("arrested", StringComparison.Ordinal)) Fault(world, "off-keeps-journal", line);
        }
        if (to == "small off" && state!.Cases.Exists((item) => !Crime.IsDark(item.Kind))) Fault(world, "small-off-keeps", "");
        if (state!.Custody.Exists((row) => row.State != "over" && Crime.CaseOf(world, row.CaseId) == null)) Fault(world, "custody-of-nothing", "");
        foreach (var agent in world.Agents) if (!Law.Kept(world, agent.Id) && Channels.RunningActivities(agent).Exists(Jail.InCell)) cells[agent.Id] = Life.Now(world);
    }

    readonly Dictionary<string, double> cells = new();
    readonly Dictionary<string, double> alone = new();

    void Look(World world, CrimeState state, double now, Dictionary<string, (object Thing, double At)> since, Dictionary<string, (string Child, string Home, string Parent)> homes, HashSet<string> known, double mineSince)
    {
        // (Ours: a household of nobody is there only as long as nobody knows it.)
        foreach (var home in world.Households) if (home.MemberIds.Count == 0 && home.Id != "ash" && !state.Bodies.Exists((body) => body.HouseholdId == home.Id)) Fault(world, "empty-household", home.Id);
        foreach (var body in state.Bodies) if (now - body.At > 15 * 60) Fault(world, "never-found", body.Who);
        foreach (var home in world.Economy!.Households) if (!world.Households.Exists((one) => one.Id == home.Id)) Fault(world, "purse-of-nobody", home.Id);
        var dark = Crime.DarkOf(world);
        if (world.Agents.Count((agent) => agent.Role == "player") != 1) Fault(world, "not-one-player", $"{world.Agents.Count((agent) => agent.Role == "player")}");
        // ---- jail
        foreach (var row in state.Custody)
        {
            if (row.State == "over")
            {
                // (Nobody waits for ever to be taken home: only a killer's children stay where they are.)
                var item = Crime.CaseOf(world, row.CaseId);
                if (row.Children.Count > 0 && item?.Kind != "killing" && now - row.Until > 1440) Fault(world, "children-still-waiting", $"{row.Who} {string.Join(",", row.Children)}");
                continue;
            }
            if (Crime.Find(world, row.Who) is not { } who) { Fault(world, "custody-of-nobody", $"{row.Who} {row.State}"); continue; }
            if (!Grown.Is(who)) Fault(world, "child-in-custody", who.Id);
            if (now - row.Until > 90) Fault(world, "term-never-ends", $"{row.Who} {row.State} until {row.Until / 1440:0.0} now {now / 1440:0.0}");
            if (row.State is "held" or "jail")
            {
                if (Crime.CaseOf(world, row.CaseId) == null) Fault(world, "locked-in-for-nothing", row.Who);
                if (row.Inside == true && Trail.PlaceOf(who) != Station.Id) Fault(world, "prisoner-out", $"{who.Id} at {Trail.PlaceOf(who)} {who.X:0.0},{who.Z:0.0}");
                if (row.Inside != true && now - row.From > 120) Fault(world, "never-brought-in", who.Id);
                if (who.Needs.Hunger < 10 || who.Needs.Energy < 8) Fault(world, "prisoner-in-need", $"{who.Id} hunger {who.Needs.Hunger:0} energy {who.Needs.Energy:0}");
                foreach (var event2 in world.Town?.Events ?? new()) if (event2.State is "planned" or "on" && (event2.HostId == who.Id || event2.Invited?.Contains(who.Id) == true) && now - row.From > 60) Fault(world, "prisoner-invited", $"{who.Id} {event2.Kind} {event2.Title}");
            }
        }
        foreach (var agent in world.Agents)
        {
            var kept = Law.Kept(world, agent.Id);
            if (!kept && Channels.RunningActivities(agent).Exists(Jail.InCell)) { if (!cells.TryGetValue(agent.Id, out var at)) cells[agent.Id] = now; else if (now - at > 60) Fault(world, "sits-in-a-cell-free", agent.Id); }
            else cells.Remove(agent.Id);
            // ---- children
            if (!Grown.Is(agent) && Family.GrownAt(world, agent.HouseholdId).Count == 0) { if (!alone.TryGetValue(agent.Id, out var from)) alone[agent.Id] = now; else if (now - from >= 30) Fault(world, "child-alone", $"{agent.Id} at {agent.HouseholdId}, for {now - from:0} min, others {string.Join(",", world.Agents.Where((other) => other.HouseholdId == agent.HouseholdId).Select((other) => other.Id))}"); }
            else alone.Remove(agent.Id);
            // ---- shifts
            var shift = Channels.RunningActivities(agent).Find((action) => action.Type == "shift");
            if (shift != null)
            {
                var site = Workplaces.WorkSiteById(shift.WorkplaceId!);
                var open = site != null && (Shift.CareerWindowOpen(world.Clock.Minute, site.CareerId) || Duties.DutyPostOf(world, site.Id)?.Late == true);
                if (!open) { if (!since.TryGetValue("late" + agent.Id, out var late) || late.Thing != shift) since["late" + agent.Id] = (shift, now); else if (now - late.At > 90) Fault(world, "shift-never-ends", $"{agent.Id} {shift.WorkplaceId} {shift.Label}"); }
                if (shift.PoliceOrder is { } order) { if (!since.TryGetValue("order" + agent.Id, out var had) || had.Thing != order) since["order" + agent.Id] = (order, now); else if (now - had.At > 240) Fault(world, "order-never-ends", $"{agent.Id} {order.Task} {order.Target} left {order.Left:0} way {shift.Waypoints?.Count}"); }
                if (kept) Fault(world, "works-from-a-cell", agent.Id);
            }
            // (Nobody stands at one and the same thing for a day.)
            var doing = agent.Action;
            if (doing != null && !kept) { if (!since.TryGetValue("doing" + agent.Id, out var same) || same.Thing != doing) since["doing" + agent.Id] = (doing, now); else if (now - same.At > 1200) Fault(world, "stuck-in-" + doing.Type, $"{agent.Id} {doing.Verb} {doing.Label} {(now - same.At) / 60:0} h"); }
        }
        foreach (var infant in Family.InfantsAll(world))
            if (Family.GrownAt(world, infant.HouseholdId).Count == 0) { if (!alone.TryGetValue(infant.Id, out var from)) alone[infant.Id] = now; else if (now - from >= 30) Fault(world, "infant-alone", $"{infant.Id} at {infant.HouseholdId}"); }
            else alone.Remove(infant.Id);
        // ---- the setting
        foreach (var plan in state.Plans.Where((plan) => plan.State != "over" && plan.Who is { } who && Crime.Find(world, who)?.Role != "player"))
            if (dark == "off" || dark == "mine" && plan.Since > mineSince) Fault(world, $"plan-though-{dark}", plan.Who);
        foreach (var item in state.Cases.Where((item) => Crime.IsDark(item.Kind)))
        {
            if (dark == "off" || dark == "mine" && item.At > mineSince + 2 && Crime.Find(world, item.Doer)?.Role != "player") Fault(world, $"case-though-{dark}", $"{item.Kind} {item.Doer}");
            if (Crime.Find(world, item.Doer) is { } doer && !Grown.Is(doer)) Fault(world, "child-did-it", item.Doer!);
            if (item.State is "open" && now - Math.Max(item.Stirred, item.At) > 40 * 1440) Fault(world, "case-open-for-ever", $"{item.Id} {item.Kind}");
            if (item.State == "charged" && item.Hearing is { } hearing && now - hearing.At > 90) Fault(world, "hearing-never-held", item.Id);
            if (item.State == "charged" && !state.Custody.Exists((row) => row.CaseId == item.Id && row.State == "held")) Fault(world, "charged-nobody-held", item.Id);
        }
        foreach (var item in state.Cases.Where((item) => !Crime.IsDark(item.Kind) && item.State is "open" or "cold" or "hidden" && now - item.At > 30 * 1440)) Fault(world, $"small-case-kept-{item.State}", $"{item.Id} {item.Kind} {Crime.IsDark(item.Kind)}");
        foreach (var clue in state.Clues.Where((clue) => clue.CaseId == "" && clue.PlanId != null && !state.Plans.Exists((plan) => plan.Id == clue.PlanId && plan.State != "over"))) if (known.Add("orphan" + clue.Id)) Fault(world, "clue-of-a-dead-plan", $"{clue.Id} {clue.Text}");
        foreach (var body in state.Bodies) if (now - body.At > 15 * 60) Fault(world, "body-never-found", body.Who);
        if (state.Bodies.Exists((body) => world.Agents.Exists((agent) => agent.Id == body.Who))) Fault(world, "body-walks", "");
    }

    /// <summary>How long every list and table of the world is, added up by what it is.</summary>
    static Dictionary<string, int> Sizes(World world)
    {
        var sizes = new Dictionary<string, int>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Walk(object? thing, string at, int deep)
        {
            if (thing == null || deep > 9 || thing is string) return;
            var type = thing.GetType();
            if (type.IsValueType || type.IsPrimitive) return;
            if (!seen.Add(thing)) return;
            if (thing is IDictionary map) { sizes[at] = sizes.GetValueOrDefault(at) + map.Count; foreach (var value in map.Values) Walk(value, at + "[]", deep + 1); return; }
            if (thing is IEnumerable list) { var n = 0; foreach (var item in list) { n++; Walk(item, at + "[]", deep + 1); } sizes[at] = sizes.GetValueOrDefault(at) + n; return; }
            if (type.Namespace?.StartsWith("Hearth", StringComparison.Ordinal) != true) return;
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.GetIndexParameters().Length > 0 || prop.Name is "Extra" or "Look") continue;
                object? value;
                try { value = prop.GetValue(thing); } catch { continue; }
                Walk(value, at.Length > 0 ? $"{at}.{prop.Name}" : prop.Name, deep + 1);
            }
        }
        Walk(world, "", 0);
        return sizes;
    }
}
