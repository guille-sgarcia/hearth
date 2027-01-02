using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// One small line over a person: who it is over, what kind ("bond", "skill", "want", "goal", "money", "mood"),
/// the line, a quieter second line (why), whether it is good news, and the short sound that goes with it
/// ("up", "down", "coin", "goal").
/// </summary>
public sealed record Pop(string AgentId, string Kind, string Text, string Note, bool Good, string Sound);

/// <summary>
/// Changes the player should feel, gathered as the sim makes them and handed out a few at a time. Only the
/// played household, and what someone they deal with comes to feel about them, is kept. What happens together
/// is said together: a talk's many small nudges become one line with its reason. Nothing here is saved and
/// nothing in the sim reads it, so it changes no outcome.
/// </summary>
public static class Feedback
{
    /// <summary>Real seconds between two lines over one person, and between any two lines.</summary>
    public const double PER_PERSON = 2.4;
    public const double BETWEEN = 0.45;
    /// <summary>Most lines handed out in one go.</summary>
    public const int AT_ONCE = 2;
    /// <summary>A line that has waited this long is old news. Goals and skills wait longer.</summary>
    public const double STALE = 10;
    /// <summary>A feeling has to move this much, all told, to be worth a line.</summary>
    public const double BOND_LEAST = 2.5;
    /// <summary>How long small changes between two people add up before they are forgotten.</summary>
    const double BOND_WINDOW = 40;
    const double MOOD_LEAST = 9;
    const double MOOD_EVERY = 40;

    sealed class Item
    {
        public string Kind = "", AgentId = "", OtherId = "", Text = "", Note = "";
        public double Amount;
        /// <summary>The other direction of a pair, used only when the first has nothing.</summary>
        public double Back;
        public BondChange? ForwardReason, BackReason;
        public double ForwardImpact, BackImpact;
        public double At = double.NaN;
        public bool Good = true;
        public bool Big;
    }

    sealed class Desk
    {
        public readonly List<Item> Waiting = new();
        public readonly Dictionary<string, double> Said = new();
        public readonly Dictionary<string, (string Name, double Mood, double At)> Moods = new();
        public double LastSaid = double.NegativeInfinity;
        public string? Home;
        public double Purse;
        public int Entries;
        /// <summary>Marks already told by name (a goal's gift), to take off the purse's change.</summary>
        public double Told;
    }

    static readonly ConditionalWeakTable<World, Desk> DESKS = new();

    static Desk Of(World world) => DESKS.GetValue(world, (_) => new Desk());

    static string? PlayedHome(World world)
    {
        foreach (var agent in world.Agents) if (agent.Role == "player") return agent.HouseholdId;
        return null;
    }

    static Agent? Find(World world, string id)
    {
        foreach (var agent in world.Agents) if (agent.Id == id) return agent;
        return null;
    }

    static bool Mine(World world, string agentId) => PlayedHome(world) is { } home && Find(world, agentId)?.HouseholdId == home;

    static void Put(World world, Item item)
    {
        var desk = Of(world);
        desk.Waiting.Add(item);
        // Nobody is looking (a test, a server): do not grow.
        if (desk.Waiting.Count > 48) desk.Waiting.RemoveAt(0);
    }

    // ---- what the sim tells

    /// <summary>A feeling moved (from <see cref="SocialModel.Nudge"/>): kept when one of the two is in the played household.</summary>
    public static void Bond(World world, string from, string to, IReadOnlyList<(string Axis, double Delta)> delta, BondChange? reason = null)
    {
        if (world.LifeOff) return;
        double sum = 0;
        foreach (var (axis, value) in delta)
        {
            sum += value * axis switch { "friendship" => 1, "trust" => 0.6, "closeness" => 0.6, "attraction" => 0.5, "respect" => 0.3, "resentment" => -1, _ => 0 };
        }
        if (sum == 0) return;
        var home = PlayedHome(world);
        if (home == null) return;
        var a = Find(world, from);
        var b = Find(world, to);
        if (a == null || b == null) return;
        // Said over the one the player is not: how they now feel about the household's person.
        bool toward;
        if (b.Role == "player") toward = true;
        else if (a.Role == "player") toward = false;
        else if (b.HouseholdId == home) toward = a.HouseholdId != home || string.CompareOrdinal(from, to) < 0;
        else if (a.HouseholdId == home) toward = false;
        else return;
        var (who, about) = toward ? (from, to) : (to, from);
        var desk = Of(world);
        var item = desk.Waiting.FirstOrDefault((w) => w.Kind == "bond" && w.AgentId == who && w.OtherId == about);
        if (item == null) Put(world, item = new Item { Kind = "bond", AgentId = who, OtherId = about });
        if (toward)
        {
            item.Amount += sum;
            if (Math.Abs(sum) >= Math.Abs(item.ForwardImpact)) (item.ForwardReason, item.ForwardImpact) = (reason, sum);
        }
        else
        {
            item.Back += sum;
            if (Math.Abs(sum) >= Math.Abs(item.BackImpact)) (item.BackReason, item.BackImpact) = (reason, sum);
        }
    }

    public static void Skill(World world, Agent agent, string skill)
    {
        if (!Mine(world, agent.Id)) return;
        Put(world, new Item { Kind = "skill", AgentId = agent.Id, Text = $"{Skills.Label(skill)} level {Skills.Level(agent, skill)}", Big = true });
    }

    public static void Want(World world, Agent agent, string label)
    {
        if (Mine(world, agent.Id)) Put(world, new Item { Kind = "want", AgentId = agent.Id, Text = label, Note = "Wanted, and done" });
    }

    public static void Goal(World world, string agentId, string label, string gain, bool done)
    {
        if (Mine(world, agentId)) Put(world, new Item { Kind = "goal", AgentId = agentId, Text = label, Note = done ? gain.Length > 0 ? gain : "A goal reached" : gain, Big = true });
    }

    /// <summary>Marks with a name of their own (a goal's gift), so the purse's change is not told twice.</summary>
    public static void Money(World world, string agentId, double marks, string why)
    {
        if (!Mine(world, agentId)) return;
        Of(world).Told += marks;
        Put(world, new Item { Kind = "money", AgentId = agentId, Amount = marks, Note = why, Good = marks > 0 });
    }

    // ---- what the view takes

    /// <summary>The lines to show now. <paramref name="seconds"/> is real time, so the pace of the day does not crowd them.</summary>
    public static List<Pop> Take(World world, double seconds)
    {
        var said = new List<Pop>();
        var home = PlayedHome(world);
        if (world.LifeOff || home == null) return said;
        var desk = Of(world);
        if (desk.Home != home)
        {
            // Another household is played: start afresh.
            desk.Waiting.Clear();
            desk.Moods.Clear();
            desk.Home = home;
            desk.Purse = double.NaN;
        }
        ReadPurse(world, desk, home);
        ReadMoods(world, desk, home, seconds);
        foreach (var item in desk.Waiting) if (double.IsNaN(item.At)) item.At = seconds;
        desk.Waiting.RemoveAll((item) => seconds - item.At > (item.Kind == "bond" && !Ready(item) ? BOND_WINDOW : item.Big ? STALE * 3 : STALE) || Find(world, item.AgentId) == null);
        while (said.Count < AT_ONCE && seconds - desk.LastSaid >= (said.Count == 0 ? BETWEEN : 0))
        {
            Item? next = null;
            foreach (var item in desk.Waiting)
            {
                if (!Ready(item) || desk.Said.TryGetValue(item.AgentId, out var last) && seconds - last < PER_PERSON) continue;
                if (next == null || Rank(item.Kind) > Rank(next.Kind)) next = item;
            }
            if (next == null) break;
            // Whatever else is ready about the same person goes under it, not after it.
            var with = desk.Waiting.Where((item) => item != next && item.AgentId == next.AgentId && Ready(item)).OrderByDescending((item) => Rank(item.Kind)).ToList();
            said.Add(Say(world, next, with));
            desk.Waiting.Remove(next);
            foreach (var item in with) desk.Waiting.Remove(item);
            desk.Said[next.AgentId] = seconds;
        }
        if (said.Count > 0) desk.LastSaid = seconds;
        return said;
    }

    static int Rank(string kind) => kind switch { "goal" => 6, "skill" => 5, "want" => 4, "bond" => 3, "money" => 2, _ => 1 };

    static double Weight(Item item) => Math.Abs(item.Amount) >= BOND_LEAST ? item.Amount : Math.Abs(item.Back) >= BOND_LEAST ? item.Back : 0;

    static bool Ready(Item item) => item.Kind != "bond" || Weight(item) != 0;

    static (string Text, string Note, bool Good) Line(World world, Item item)
    {
        switch (item.Kind)
        {
            case "bond":
            {
                var weight = Weight(item);
                var theirs = Math.Abs(item.Amount) >= BOND_LEAST;
                var name = Life.NameOf(world, item.OtherId);
                var text = theirs
                    ? weight >= 7 ? $"Much warmer to {name}" : weight > 0 ? $"Warmer to {name}" : weight <= -7 ? $"Hurt by {name}" : $"Cooler to {name}"
                    : weight > 0 ? $"{name} likes them more" : $"{name} likes them less";
                return (text, Why(world, item, weight > 0), weight > 0);
            }
            case "money":
                return ($"{(item.Amount > 0 ? "+" : "−")}{JsNumber.Format(Math.Abs(item.Amount))} marks", item.Note, item.Amount > 0);
            default:
                return (item.Text, item.Note, item.Good);
        }
    }

    static Pop Say(World world, Item item, List<Item> with)
    {
        var (text, note, good) = Line(world, item);
        if (with.Count > 0)
        {
            var more = Line(world, with[0]).Text;
            // The reason of a goal or a skill gives way only when there is none.
            note = note.Length > 0 && item.Kind is "goal" or "bond" ? note : more;
        }
        var sound = item.Kind switch { "goal" => "goal", "money" => "coin", _ => good ? "up" : "down" };
        return new Pop(item.AgentId, item.Kind, text, note, good, sound);
    }

    // A pop describes a change, not a decision. Use the actual event from the
    // displayed direction, and stay silent when the batch has no such evidence.
    static string Why(World world, Item item, bool good)
    {
        var forward = Math.Abs(item.Amount) >= BOND_LEAST;
        var reason = forward ? item.ForwardReason : item.BackReason;
        var impact = forward ? item.ForwardImpact : item.BackImpact;
        if (reason?.Chain is not { Count: > 0 } || (impact > 0) != good) return "";
        var memory = reason.Chain[0];
        return reason.Holder == item.AgentId ? memory.Text : $"{Life.NameOf(world, reason.Holder)}: “{memory.Text}”";
    }

    static void ReadPurse(World world, Desk desk, string homeId)
    {
        var home = world.Economy?.Households.FirstOrDefault((h) => h.Id == homeId);
        if (home == null) return;
        var ledger = world.Economy!.Ledger;
        if (double.IsNaN(desk.Purse) || ledger.Count < desk.Entries)
        {
            desk.Purse = home.Marks;
            desk.Entries = ledger.Count;
            desk.Told = 0;
            return;
        }
        var change = home.Marks - desk.Purse - desk.Told;
        desk.Purse = home.Marks;
        desk.Told = 0;
        // Each new entry of the household's book, said over whoever earned or spent it.
        for (var i = desk.Entries; i < ledger.Count; i++)
        {
            var (house, who, marks, why) = ledger[i] switch
            {
                WageEntry w => (w.HouseholdId, w.CharacterId, w.Marks, $"From the {PlaceName(w.PlaceId)}"),
                RentEntry r => (r.HouseholdId, "", -r.Marks, r.Unpaid > 0 ? $"Rent, {JsNumber.Format(r.Unpaid)} short" : "Rent"),
                SpendEntry s => (s.HouseholdId, s.CharacterId, -s.Marks, s.ActionId switch { "host" => "Food for the guests", "home" => "Food and the house", "better" => "Something better", "supper" => "A supper sent in", "treat" => "A small treat", "present" => "A present", _ => "Spent" }),
                _ => ("", "", 0, ""),
            };
            if (house != homeId || marks == 0) continue;
            change -= marks;
            Purse(world, desk, homeId, who, marks, why);
        }
        desk.Entries = ledger.Count;
        if (Math.Abs(change) >= 1) Purse(world, desk, homeId, "", Math.Round(change), change > 0 ? "" : "Spent");
    }

    static string PlaceName(string placeId) => Workplaces.WorkSiteById(placeId)?.Name ?? "work";

    static void Purse(World world, Desk desk, string homeId, string who, double marks, string why)
    {
        if (who.Length == 0 || Find(world, who)?.HouseholdId != homeId) who = world.Agents.First((a) => a.Role == "player").Id;
        var same = desk.Waiting.FirstOrDefault((w) => w.Kind == "money" && w.AgentId == who && w.Amount > 0 == marks > 0);
        if (same == null) desk.Waiting.Add(new Item { Kind = "money", AgentId = who, Amount = marks, Note = why });
        else
        {
            same.Amount += marks;
            if (same.Note.Length == 0) same.Note = why;
        }
    }

    static void ReadMoods(World world, Desk desk, string homeId, double seconds)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.HouseholdId != homeId || agent.Life?.Feeling is not { } feeling) continue;
            var mood = agent.Life.Mood;
            if (!desk.Moods.TryGetValue(agent.Id, out var last))
            {
                desk.Moods[agent.Id] = (feeling.Name, mood, double.NegativeInfinity);
                continue;
            }
            // A swing: another feeling, and by a good way.
            if (feeling.Name == last.Name || Math.Abs(mood - last.Mood) < MOOD_LEAST || seconds - last.At < MOOD_EVERY) continue;
            var good = mood > last.Mood;
            desk.Moods[agent.Id] = (feeling.Name, mood, seconds);
            var cause = (agent.Role == "player" ? agent.Life.Shown.FirstOrDefault((m) => m.Value > 0 == good) : Secrets.Open(agent, good))?.Label ?? "";
            desk.Waiting.RemoveAll((w) => w.Kind == "mood" && w.AgentId == agent.Id);
            var name = feeling.Name.Length > 0 ? char.ToUpperInvariant(feeling.Name[0]) + feeling.Name[1..] : "";
            desk.Waiting.Add(new Item { Kind = "mood", AgentId = agent.Id, Text = agent.Role == "player" ? good ? "A little brighter" : name : $"{Life.NameOf(world, agent.Id)} is {(good ? "a little brighter" : feeling.Name)}", Note = !good && string.Equals(cause, name, StringComparison.OrdinalIgnoreCase) ? "" : cause, Good = good });
        }
    }
}

/// <summary>Something that wants the player's eye: what, and where to look.</summary>
public sealed record Alert(string Id, string Text, string AgentId, double X, double Z, double Story, bool Urgent);

/// <summary>What needs a decision now, read off the played household each time it is asked. Nothing is kept.</summary>
public static class Attention
{
    /// <summary>Below these a person is in trouble, not just peckish or sleepy.</summary>
    public const double STARVING = 12, EXHAUSTED = 7;
    /// <summary>Hours before the rent that a purse too thin for it is said.</summary>
    public const double RENT_HOURS = 8;
    /// <summary>Minutes a guest counts as just come.</summary>
    public const double AT_DOOR = 12;

    static bool AtHome(World world, Agent guest, Agent host)
    {
        const double step = 3;
        return Layout.StructureById(host.HomeChunkId) is { } house
            && Layout.ChunkContaining(guest.X, guest.Z)?.Id != guest.HomeChunkId
            && guest.X >= house.MinX - step && guest.X <= house.MaxX + step && guest.Z >= house.MinZ - step && guest.Z <= house.MaxZ + step;
    }

    public static List<Alert> For(World world)
    {
        var list = new List<Alert>();
        var player = world.Agents.FirstOrDefault((a) => a.Role == "player");
        if (player == null) return list;
        Alert At(string id, string text, Agent who, bool urgent) => new(id, text, who.Id, who.X, who.Z, who.Story ?? 0, urgent);
        foreach (var agent in world.Agents)
        {
            if (agent.HouseholdId != player.HouseholdId) continue;
            var name = Life.First(agent);
            var eating = agent.Action?.Verb == "eat" || agent.Action?.Next?.Verb == "eat";
            if (agent.Needs.Hunger < STARVING && !eating) list.Add(At($"hunger:{agent.Id}", $"{name} is starving", agent, true));
            var resting = agent.Action?.Verb == "sleep" || agent.Action?.Next?.Verb == "sleep";
            if (agent.Needs.Energy < EXHAUSTED && !resting) list.Add(At($"energy:{agent.Id}", $"{name} can hardly stand", agent, true));
        }
        var purse = world.Economy?.Households.FirstOrDefault((h) => h.Id == player.HouseholdId);
        if (purse != null && purse.WeeklyRentMarks > 0)
        {
            if (purse.Arrears > 0) list.Add(At("rent", $"{JsNumber.Format(purse.Arrears)} marks of rent unpaid", player, true));
            else if (purse.Marks < purse.WeeklyRentMarks && Economy.Time.RentDueTimes(world.Economy!.ClockSimSeconds, world.Economy.ClockSimSeconds + RENT_HOURS * 3600, world.Economy.RentPeriodSimSeconds).Count > 0)
                list.Add(At("rent", $"Rent of {JsNumber.Format(purse.WeeklyRentMarks)} is due tonight, and the purse holds {JsNumber.Format(purse.Marks)}", player, false));
        }
        var now = Life.Now(world);
        foreach (var visit in world.Visits)
        {
            if (visit.HostHouseholdId != player.HouseholdId || visit.Since is not double since || now - since > AT_DOOR) continue;
            var guest = world.Agents.FirstOrDefault((a) => a.Id == visit.GuestId);
            // (A visit can be on the books while the guest is still on the way, or somewhere else.)
            if (guest != null && guest.HouseholdId != player.HouseholdId && AtHome(world, guest, player)) list.Add(At($"guest:{guest.Id}", $"{Life.First(guest)} is at the door", guest, false));
        }
        return list;
    }
}
