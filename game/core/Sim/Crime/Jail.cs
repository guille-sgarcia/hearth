using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>What somebody locked in may do, or what is asked about them, with why not (null: they may).</summary>
public sealed record JailChoice(string Id, string? To, string Label, string? Not);

/// <summary>How it stands with somebody locked in: for the custody view.</summary>
public sealed record JailCard(string Who, string State, string Case, double From, double Until, double Days, double Served, double Conduct, string Way, bool Early, IReadOnlyList<JailChoice> Choices, IReadOnlyList<string> Visitors, bool MayGoOn);

/// <summary>
/// Custody in the world. Whoever is held or in jail is truly there: in a cell of the station, out of the day's work and the
/// evening's round, fed and slept, seen by those who care to come. What they leave behind is looked after: the children by the
/// rules there are, the job until it cannot wait. And one day they come out, and not everybody has forgotten.
/// </summary>
public static class Jail
{
    public const string SITTING = "In the cell", ASLEEP = "Asleep in the cell";
    /// <summary>How the days are spent: "quiet", "work" (in the laundry) or "trouble".</summary>
    public static readonly string[] WAYS = { "quiet", "work", "trouble" };
    /// <summary>The part of a sentence that has to be done, and the conduct it takes, to be let out early.</summary>
    public const double PART = 0.6, GOOD = 30;
    /// <summary>A job is kept this many days; a visitor may come again after this many.</summary>
    const double NOTICE = 2, AGAIN = 3;
    /// <summary>Marks the town pays somebody it has wronged.</summary>
    public const double AMENDS = 40;
    const double BACK = 0.75;

    /// <summary>At it in a cell, so nobody sets out to have a chat with them.</summary>
    internal static bool InCell(Action action) => action.Type == "linger" && action.Label is SITTING or ASLEEP;

    // ---- where

    /// <summary>The bench of a cell. (Where a lane keeps no station book, it is still the same building.)</summary>
    static Waypoint CellOf(World world, Custody custody)
    {
        var cells = Station.Cells(world);
        if (cells.Count == 0) cells = new[] { new Waypoint(77.55, -21.5, 0), new Waypoint(81.55, -21.5, 0) };
        var n = (int)(custody.Cell ?? 0);
        var cell = cells[n % cells.Count];
        // (More people than cells: they share.)
        return new Waypoint(cell.X, cell.Z + (n / cells.Count) * 0.8, 0);
    }

    static double FreeCell(CrimeState state)
    {
        for (var n = 0; ; n++) if (!state.Custody.Exists((row) => row.State is "held" or "jail" && row.Cell == n)) return n;
    }

    static void Put(World world, Agent agent, Waypoint at)
    {
        Actions.CancelAction(world, agent);
        if (SocialModel.GroupOf(world, agent.Id) != null) SocialModel.DropMember(world, agent.Id);
        (agent.X, agent.Z, agent.Story) = (at.X, at.Z, agent.Story == null ? null : 0);
    }

    // ---- in

    /// <summary>Taken in. The rest of their life is told of it: a meeting falls through, a child goes to somebody who can have them.</summary>
    internal static void Taken(World world, Custody custody, Agent agent)
    {
        custody.Cell = FreeCell(Crime.StateOf(world));
        Actions.CancelAction(world, agent);
        if (SocialModel.GroupOf(world, agent.Id) != null) SocialModel.DropMember(world, agent.Id);
        agent.Commute = null;
        if (agent.Life != null) (agent.Life.OffDay, agent.Life.SelfDirected) = (Math.Floor(world.Clock.Day), null);
        foreach (var bond in world.Life!.Bonds)
        {
            if (bond.MeetingId == null || bond.A != agent.Id && bond.B != agent.Id) continue;
            if (Happenings.EventById(world, bond.MeetingId) is { } meeting) meeting.State = "off";
            bond.MeetingId = null;
        }
        world.Visits.RemoveAll((visit) => visit.GuestId == agent.Id);
        // What they had planned falls through, others go on without them, and the day's work ends here.
        foreach (var item2 in world.Town?.Events ?? new())
        {
            if (item2.State is not ("planned" or "on")) continue;
            if (item2.HostId == agent.Id) item2.State = "off";
            item2.Invited?.Remove(agent.Id);
        }
        if (agent.Life?.Work is { At: not null } book) (book.At, book.Ask, book.AskUntil, book.Closed) = (null, null, null, Math.Floor(world.Clock.Day));
        // (A question about a child is not answered through bars.)
        if (world.Life!.Family?.Ask is { } ask && (ask.From == agent.Id || ask.To == agent.Id)) world.Life.Family.Ask = null;
        if (agent.Life?.Carry != null) (agent.Life.Carry, agent.Life.CarryUntil) = (null, null);
        Children(world, custody, agent);
        Life.AddMoodlet(world, agent, Mark(world, custody, "cell"), "Locked in", -9, "tense", 1440);
        var item = Crime.CaseOf(world, custody.CaseId)!;
        Tell(world, item, $"{Life.First(agent)} has been arrested", new() { agent.Id }, 88, $"{Life.First(agent)} has been arrested over it. {Crime.Title(world, item)}");
        foreach (var other in world.Agents)
            if (other.Id != agent.Id && other.Life != null && Grown.Is(other) && (other.HouseholdId == agent.HouseholdId || Family.Fondness(world, other, agent.Id) >= 55))
                Life.AddMoodlet(world, other, Mark(world, custody, "taken"), $"{Life.First(agent)} was taken away", -7, "sad", 1440);
        if (agent.Role == "player") Actions.Notify(world, $"{Life.First(agent)} is taken to the station. The hearing is tomorrow at ten");
    }

    /// <summary>Everybody young at home whom nobody grown is left with goes to somebody who can have them, by the rules there are (<see cref="Passing.TakeIn"/>).</summary>
    static void Children(World world, Custody custody, Agent agent)
    {
        if (Households.HouseholdById(world, agent.HouseholdId) is not { } home || Family.GrownAt(world, home.Id).Count > 0) return;
        var infants = Family.InfantsAt(world, home.Id).ToList();
        var young = world.Agents.Where((other) => other.HouseholdId == home.Id && !Grown.Is(other)).ToList();
        if (infants.Count + young.Count == 0) return;
        // Until the hearing an infant can be minded at home, without moving or counting as neglected.
        if (custody.State == "held" && infants.Count > 0 && young.Count == 0 &&
            Passing.Guardian(world, infants[0].Id, home.Id) is { } guardian)
        {
            Care.StandIn(world, home.Id, guardian.Id);
            return;
        }
        Passing.TakeIn(world, home);
    }

    // ---- by the minute

    internal static void Minute(World world, CrimeState state, double now)
    {
        foreach (var custody in state.Custody.ToList())
        {
            if (custody.State is not ("held" or "jail") || Crime.Find(world, custody.Who) is not { Life: not null } agent) continue;
            var cell = CellOf(world, custody);
            agent.Life.OffDay = Math.Floor(world.Clock.Day);
            agent.Commute = null;
            var far = Math.Abs(agent.X - cell.X) + Math.Abs(agent.Z - cell.Z);
            if (custody.Inside != true)
            {
                // Led there on foot; and if the way is long or barred, there all the same.
                if (far < 1.3 || now - custody.From >= 90) { Put(world, agent, cell); custody.Inside = true; }
                else if (now - (custody.Sent ?? 0) >= 6 && !Actions.Sent(agent))
                {
                    custody.Sent = now;
                    if (agent.Action != null) Actions.CancelAction(world, agent);
                    Actions.QueueWalk(world, agent, cell.X, cell.Z, 0);
                }
                continue;
            }
            var minute = world.Clock.Minute;
            var night = minute >= 22 * 60 || minute < 7 * 60;
            var talking = SocialModel.GroupOf(world, agent.Id) != null;
            if (far > 1.8)
            {
                Put(world, agent, cell);
                talking = false;
                if (agent.Role == "player") Actions.Notify(world, $"{Life.First(agent)} is locked in");
            }
            if (!talking && agent.Action?.Label != (night ? ASLEEP : SITTING)) Actions.InTheCell(world, agent, night);
            else if (agent.Action is { Type: "linger" } sits) sits.Remaining = 60;
            Kept(agent, minute, night);
            Visiting(world, custody, agent, cell, now);
        }
    }

    /// <summary>Three meals, a wash in the morning, a bench to sleep on. Nobody goes without in there, and nobody has a good time.</summary>
    static void Kept(Agent agent, double minute, bool night)
    {
        var at = Math.Floor(minute);
        if (at is 480 or 780 or 1110 || agent.Needs.Hunger < 25) agent.Needs.Hunger = Math.Max(agent.Needs.Hunger, 82);
        if (night) agent.Needs.Energy = Math.Min(96, agent.Needs.Energy + 0.3);
        agent.Needs.Energy = Math.Max(agent.Needs.Energy, 22);
        (agent.Needs.Social, agent.Needs.Purpose) = (Math.Max(agent.Needs.Social, 26), Math.Max(agent.Needs.Purpose, 26));
        if (agent.Motives is not { } motives) return;
        if (at == 450) motives.Hygiene = Math.Max(motives.Hygiene, 86);
        (motives.Hygiene, motives.Fun) = (Math.Max(motives.Hygiene, 30), Math.Max(motives.Fun, 26));
        if (motives.Comfort is double comfort) motives.Comfort = Math.Max(comfort, 30);
    }

    // ---- by the day

    /// <summary>Once a day at noon: how they carry themselves, what the job says, who thinks of coming, and whether it is enough.</summary>
    internal static void Noon(World world, CrimeState state, double now)
    {
        foreach (var custody in state.Custody.ToList())
        {
            if (custody.State == "parole" && Crime.Find(world, custody.Who) is { Life: not null } free) Mourning.Parole(world, custody, free);
            if (custody.State is not ("held" or "jail") || Crime.Find(world, custody.Who) is not { Life: not null } agent) continue;
            // (Somebody at home may have died, or a baby come, since.)
            Children(world, custody, agent);
            Job(world, custody, agent, now);
            if (custody.State == "jail")
            {
                if (agent.Role != "player") custody.Way = ByNature(world, custody, agent, now);
                custody.Conduct = Math.Clamp(custody.Conduct + (custody.Way switch { "work" => 8, "trouble" => -16, _ => 5 }), -100, 100);
                if (custody.Way == "work")
                {
                    Life.Spend(world, agent, -2);
                    agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + 25);
                }
                Life.AddMoodlet(world, agent, Mark(world, custody, "cell"), custody.Way == "work" ? "Another day in the laundry" : custody.Way == "trouble" ? "Spoiling for a fight in here" : "Counting the days", custody.Way == "work" ? -4 : -7, custody.Way == "trouble" ? "angry" : "sad", 1500);
                if (Served(custody, now) >= custody.Days * PART && custody.Days >= 2 && custody.Conduct >= GOOD)
                {
                    custody.Until = now;
                    custody.Early = true;
                    continue;
                }
            }
            if (agent.Role != "player" && Life.Hash(world, agent.Id, "letter", Math.Floor(now / 1440)) < 0.3 && Dearest(world, agent) is { } dear) Write(world, agent, dear.Id);
            Call(world, state, custody, agent, now);
        }
    }

    static double Served(Custody custody, double now) => (now - (custody.Jailed ?? custody.From)) / 1440;

    static string ByNature(World world, Custody custody, Agent agent, double now)
    {
        var dice = Life.Hash(world, agent.Id, "cell", Math.Floor(now / 1440));
        if (Disposition.Has(agent, "hot-headed") && dice < 0.3) return "trouble";
        return Needs.TraitAxis(agent.Traits.Diligence, 0.5) > 0.45 ? "work" : "quiet";
    }

    static void Job(World world, Custody custody, Agent agent, double now)
    {
        if (now - custody.From < NOTICE * 1440 || Life.EconomyHomeOf(world, agent.Id)?.Employments.First((job) => job.CharacterId == agent.Id).CareerId is not { } career) return;
        Life.LoseJob(world, agent, Life.WorkName(career), "they could not keep the place open");
        // (Two days later they would have taken anybody else back.)
        agent.Life!.LostCareer = null;
    }

    static Agent? Dearest(World world, Agent agent) => world.Agents.Where((other) => other.Id != agent.Id && Grown.Is(other) && !Law.Kept(world, other.Id)).Select((other) => (other, How: Family.Fondness(world, other, agent.Id)))
        .Where((row) => row.How >= 40).OrderByDescending((row) => row.How).ThenBy((row) => row.other.Id, StringComparer.Ordinal).FirstOrDefault().other;

    // ---- visitors

    /// <summary>In the afternoon somebody who still cares may set out for the station.</summary>
    static void Call(World world, CrimeState state, Custody custody, Agent agent, double now)
    {
        if (custody.Visitor != null) return;
        var victim = Crime.CaseOf(world, custody.CaseId)?.Victim;
        foreach (var other in world.Agents.Where((other) => other.Id != agent.Id && other.Id != victim && other.Role != "player" && Grown.Is(other) && Autonomy.Full(other)).Select((other) => (Who: other, How: Family.Fondness(world, other, agent.Id))).Where((row) => row.How >= 45).OrderByDescending((row) => row.How).ThenBy((row) => row.Who.Id, StringComparer.Ordinal))
        {
            if (custody.Seen.TryGetValue(other.Who.Id, out var last) && now - last < AGAIN * 1440 || state.Custody.Exists((row) => row.Visitor?.Who == other.Who.Id) || Life.Hash(world, other.Who.Id, "visit" + custody.Id, Math.Floor(now / 1440)) > 0.6) continue;
            custody.Visitor = new JailVisit { Who = other.Who.Id, Until = Math.Floor(now / 1440) * 1440 + 21 * 60 };
            return;
        }
    }

    /// <summary>The player's person goes to see somebody in there. Null: they are on their way; else why not.</summary>
    public static string? Visit(World world, Agent visitor, string who)
    {
        if (Law.Kept(world, visitor.Id)) return "Not from in here";
        if (Law.CustodyOf(world, who) is not { State: "held" or "jail" } custody) return "They are not in there";
        if (world.Clock.Minute is < 9 * 60 or >= 20 * 60) return "Visits are from nine to eight";
        if (custody.Seen.TryGetValue(visitor.Id, out var last) && Life.Now(world) - last < 1440) return "Once a day";
        custody.Visitor = new JailVisit { Who = visitor.Id, Until = Life.Now(world) + 600 };
        return null;
    }

    static void Visiting(World world, Custody custody, Agent agent, Waypoint cell, double now)
    {
        if (custody.Visitor is not { } visit) return;
        if (Crime.Find(world, visit.Who) is not { Life: not null } visitor || Law.Kept(world, visit.Who) || now > visit.Until || world.Clock.Minute is >= 21 * 60 or < 9 * 60) { custody.Visitor = null; return; }
        // To the bars: the passage in front of the cells.
        var (x, z) = (cell.X, -18.5);
        if (Math.Abs(visitor.X - x) + Math.Abs(visitor.Z - z) > 2.4)
        {
            if (now - visit.Sent < 5 || visitor.Role == "player" && visit.Sent > 0 || !Plots.Free(world, visitor)) return;
            if (visitor.Role != "player" && Commute.Today(world, visitor) is { } job && world.Clock.Minute < job.End && job.Start - world.Clock.Minute < 200) return;
            visit.Sent = now;
            if (visitor.Role != "player" && visitor.Action != null) Actions.StopAction(world, visitor);
            Actions.QueueWalk(world, visitor, x, z, 0);
            return;
        }
        visit.Stood += 1;
        if (visit.Stood < 15) return;
        custody.Visitor = null;
        custody.Seen[visitor.Id] = now;
        custody.Conduct = Math.Min(100, custody.Conduct + 3);
        var (me, them) = (Life.First(agent), Life.First(visitor));
        var came = Life.Remember(world, agent, Kind(world, custody, "visit"), $"{them} came to see me in there", visitor.Id, 0.7, 60);
        SocialModel.NudgeFrom(world, agent.Id, visitor.Id, came, ("closeness", 6), ("trust", 5), ("friendship", 4));
        Life.Remember(world, visitor, Kind(world, custody, "visit"), $"Went to see {me} at the station", agent.Id, 0.2, 44);
        SocialModel.Nudge(world, visitor.Id, agent.Id, ("closeness", 2));
        Life.AddMoodlet(world, agent, Mark(world, custody, "visit"), $"{them} came to see me", 8, "happy", 720);
        agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + 35);
        visitor.Needs.Social = Needs.ClampNeed(visitor.Needs.Social + 12);
        if (agent.Role == "player" || visitor.Role == "player") Actions.Notify(world, agent.Role == "player" ? $"{them} has come to see {me}" : $"{me} is glad somebody came");
    }

    /// <summary>A visitor at the bars, or on the way: nothing else comes first.</summary>
    internal static bool Holds(World world, Agent agent) => world.Life?.Crime?.Custody.Exists((row) => row.Visitor is { Sent: > 0 } visit && visit.Who == agent.Id && row.State is "held" or "jail") == true && agent.Needs.Hunger >= 18 && agent.Needs.Energy >= 14;

    // ---- what one can do in there

    public static JailCard? Card(World world, string who)
    {
        if (Law.CustodyOf(world, who) is not { State: "held" or "jail" } custody || Crime.Find(world, who) is not { } me) return null;
        var choices = new List<JailChoice>();
        if (custody.State == "jail")
        {
            choices.Add(new("quiet", null, "Keep your head down", null));
            choices.Add(new("work", null, "Work in the laundry", null));
            choices.Add(new("trouble", null, "Make trouble", null));
        }
        foreach (var other in world.Agents.Where((other) => other.Id != who && Grown.Is(other) && SocialModel.Feelings(world, who, other.Id).Familiarity >= 25).OrderByDescending((other) => Family.Fondness(world, me, other.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal).Take(6))
            choices.Add(new("letter", other.Id, $"Write to {Life.First(other)}", Wrote(world, custody) ? "One letter a day" : null));
        if (Crime.CaseOf(world, custody.CaseId) is { } item && item.Doer == who && item.State == "charged") choices.Add(new("confess", null, "Say that it was you", item.Statements.Exists((said) => said.Who == who && said.Topic == "confess") ? "You have said so" : null));
        var now = Life.Now(world);
        return new(who, custody.State, custody.CaseId, custody.From, custody.Until, custody.Days, custody.State == "jail" ? Served(custody, now) : 0, custody.Conduct, custody.Way ?? "quiet", custody.Conduct >= GOOD && custody.Days >= 2, choices, custody.Seen.Keys.ToList(), Others(world, me).Count > 0);
    }

    static bool Wrote(World world, Custody custody) => custody.Wrote == Math.Floor(world.Clock.Day);

    /// <summary>The player's person in there does this: a way to spend the days, a letter, or saying it was them. Null: done; else why not.</summary>
    public static string? Do(World world, Agent me, string id, string? to = null)
    {
        if (Law.CustodyOf(world, me.Id) is not { State: "held" or "jail" } custody) return "They are not locked in";
        switch (id)
        {
            case "quiet" or "work" or "trouble":
                if (custody.State != "jail") return "Not before the hearing";
                custody.Way = id;
                return null;
            case "letter": return Write(world, me, to);
            case "confess": return Aftermath.Confess(world, custody.CaseId, me) ? null : "There is nothing to say";
            default: return "Not in here";
        }
    }

    static readonly string[] ANSWERS =
    {
        "The kettle is on for you, whatever they say", "I do not know what to think. Write again", "Your plant is alive. I water it on Sundays", "It is quiet here without you",
        "They still talk about it at the stall. I walk on", "I was angry for a week. I am less so now", "Eat something. Sleep. The days do pass", "I went by your window. Somebody has to",
    };

    /// <summary>A letter out, one a day. Whoever still cares is touched by it; whoever was hurt is not, or not at once.</summary>
    static string? Write(World world, Agent me, string? to)
    {
        if (Law.CustodyOf(world, me.Id) is not { } custody || Crime.Find(world, to) is not { Life: not null } other || !Grown.Is(other)) return "Nobody to write to";
        if (Wrote(world, custody)) return "One letter a day";
        custody.Wrote = Math.Floor(world.Clock.Day);
        var sore = SocialModel.Feelings(world, other.Id, me.Id).Resentment >= 45;
        var letter = Life.Remember(world, other, Kind(world, custody, "letter"), sore ? $"{Life.First(me)} wrote to me from jail. I put it away unread" : $"{Life.First(me)} wrote to me from jail", me.Id, sore ? -0.1 : 0.4, 40);
        SocialModel.NudgeFrom(world, other.Id, me.Id, letter, sore ? new (string, double)[] { ("resentment", -4) } : new (string, double)[] { ("closeness", 3), ("trust", 3), ("resentment", -5) });
        if (other.Role == "player") Actions.Notify(world, letter.Text);
        // Whoever still cares writes back, and it is read by lamplight.
        else if (!sore && Family.Fondness(world, other, me.Id) >= 30 && Life.Hash(world, custody.Id + other.Id, "answer", Math.Floor(world.Clock.Day)) < 0.7)
        {
            var (dear, line) = (Life.First(other), ANSWERS[(int)(Life.Hash(world, custody.Id + other.Id, "words", Math.Floor(world.Clock.Day)) * ANSWERS.Length)]);
            var back = Life.Remember(world, me, Kind(world, custody, "letter"), $"{dear} has written back: “{line}”", other.Id, 0.5, 46);
            SocialModel.NudgeFrom(world, me.Id, other.Id, back, ("closeness", 3), ("trust", 2));
            Life.AddMoodlet(world, me, Mark(world, custody, "letter"), $"{dear} has written back", 6, "content", 900);
            me.Needs.Social = Needs.ClampNeed(me.Needs.Social + 14);
            if (me.Role == "player") Actions.Notify(world, back.Text);
        }
        return null;
    }

    static List<Agent> Others(World world, Agent me) => Family.GrownAt(world, me.HouseholdId).Where((other) => other.Id != me.Id && !Law.Kept(world, other.Id)).ToList();

    /// <summary>Leave them in there and go on with somebody else of the household. False when there is nobody.</summary>
    public static bool GoOn(World world, string? to = null)
    {
        var me = world.Agents.Find((agent) => agent.Role == "player");
        if (me == null || !Law.Kept(world, me.Id)) return false;
        var others = Others(world, me);
        var next = others.Find((other) => other.Id == to) ?? others.OrderByDescending((other) => Family.Fondness(world, other, me.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
        if (next == null) return false;
        Consent.Control(world, next);
        Actions.Notify(world, $"You go on as {Life.First(next)}");
        return true;
    }

    // ---- the verdict, and what others make of it

    internal static void Convicted(World world, Case item, Custody custody, Agent agent)
    {
        // A sentence needs a guardian for the whole stay, including a child turning five.
        EndMinding(world, agent);
        Children(world, custody, agent);
        var name = Life.First(agent);
        custody.Way = agent.Role == "player" ? "quiet" : ByNature(world, custody, agent, Life.Now(world));
        if (item.Kind == "killing") Mourning.Answered(world, item);
        if (!Crime.IsDark(item.Kind)) return;
        var victim = item.Victim != null ? Family.NameOf(world, item.Victim) : "somebody";
        var text = item.Kind switch { "killing" => $"{name} killed {victim}", "attempt" => $"{name} tried to kill {victim}", _ => $"{name} meant to harm {victim}" };
        var weight = item.Kind == "threat" ? 0.4 : item.Kind == "attempt" ? 0.8 : 1;
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.Life == null) continue;
            var near = item.Victim == null ? 0 : other.Id == item.Victim ? 100 : Family.Fondness(world, other, item.Victim);
            if (other.Memory.FindLast((memory) => memory.Kind == "grief" && memory.About == item.Victim) is { } grief) near = Math.Max(near, 40 + (grief.Weight ?? 0) * 0.5);
            var family = Family.Relation(world, other.Id, agent.Id) != "";
            // Some never forgive it. Those who are his own mostly try to.
            // A child is not told who did what to whom: that somebody will be away, and that they are safe.
            if (!Grown.Is(other))
            {
                Life.Remember(world, other, "dark_away", family || other.HouseholdId == agent.HouseholdId ? $"{name} has to be away for a while. I may write" : $"{name} has gone away for a while. Everybody says we are safe now", null, family ? -0.4 : 0.1, 40);
                continue;
            }
            var never = near >= 60 && !Disposition.Has(other, "forgiving") && Life.Hash(world, other.Id, "never" + item.Id) < (Disposition.Has(other, "grudge-holder") ? 0.9 : 0.55);
            var hurt = weight * (never ? 1.6 : near >= 40 ? 1.2 : family ? 0.4 : 0.8);
            var memory = Life.Remember(world, other, "dark_convicted", never ? $"{text}. I will never forgive it" : text, agent.Id, -Math.Min(0.95, 0.6 * hurt), 45 + 25 * hurt, never ? 0 : 0.0016);
            SocialModel.NudgeFrom(world, other.Id, agent.Id, memory, ("trust", -Math.Round(34 * hurt)), ("friendship", -Math.Round(24 * hurt)), ("resentment", Math.Round((near >= 40 ? 40 : 8) * hurt)));
        }
        if (Life.PartnerOf(world, agent.Id) is { } loved && Crime.Find(world, loved) is { Role: not "player" } partner && item.Kind != "threat" && !Disposition.Has(partner, "forgiving") && Life.Hash(world, partner.Id, "stay" + item.Id) < 0.6)
            Life.Breakup(world, partner, agent, automatic: true);
        Tell(world, item, $"{name} goes to jail", new() { agent.Id }, 94, FormattableString.Invariant($"The hearing found that {text}. {name} goes to jail for {custody.Days:0} days"));
        if (agent.Role == "player") Actions.Notify(world, Others(world, agent).Count > 0 ? $"{name} is in jail. Stay with {name}, or go on with the household" : FormattableString.Invariant($"{name} is in jail for {custody.Days:0} days"));
    }

    /// <summary>A fine is truly paid, from the household's purse. Who cannot pay it sits it out.</summary>
    internal static bool Pays(World world, Hearing hearing, Agent agent)
    {
        if (Life.PurseOf(world, agent) < hearing.Fine) return false;
        Life.Spend(world, agent, hearing.Fine);
        return true;
    }

    static void EndMinding(World world, Agent agent)
    {
        if (world.Life?.Family?.Minding?.GetValueOrDefault(agent.HouseholdId)?.Stand != null)
            Care.StandIn(world, agent.HouseholdId, null);
    }

    // ---- out again

    /// <summary>Out of the cell, by whatever way: on the pavement outside, the children home again, and what the lane thinks of them.</summary>
    internal static void Out(World world, Custody custody, string how)
    {
        if (custody.Freed == true || Crime.Find(world, custody.Who) is not { } agent) return;
        custody.Freed = true;
        EndMinding(world, agent);
        custody.Visitor = null;
        if (custody.Inside == true || Trail.PlaceOf(agent) == Station.Id) Put(world, agent, new Waypoint(Station.Approach.X, Station.Approach.Z, 0));
        else Actions.CancelAction(world, agent);
        if (agent.Life == null) return;
        agent.ThinkAt = 0;
        agent.Life.Moodlets.RemoveAll((moodlet) => moodlet.Id == Mark(world, custody, "cell"));
        var item = Crime.CaseOf(world, custody.CaseId);
        Life.AddMoodlet(world, agent, Mark(world, custody, "out"), how switch { "wrong" => "They had the wrong one, and it was me", "acquitted" => "Free to go, and everybody looks at me", _ => "Out again" }, how == "wrong" ? -4 : 6, how == "wrong" ? "sad" : "content", 1440);
        if (how == "wrong") Righted(world, item, agent);
        // The children come home; but not to somebody who has killed.
        var fit = !(item is { Kind: "killing", Hearing: { Guilty: true } heard } && heard.Who == agent.Id) || how == "wrong";
        if (fit) Home(world, custody, agent);
        if (item != null && how is "wrong" or "served" or "parole") Tell(world, item, how == "wrong" ? $"{Life.First(agent)} was let go. It was not them" : how == "parole" ? FormattableString.Invariant($"{Life.First(agent)} is out, on parole for {Law.PAROLE_DAYS:0} days") : $"{Life.First(agent)} is out again", new() { agent.Id }, how == "wrong" ? 86 : 66);
    }

    /// <summary>Whoever went to live with somebody else because of it comes home again.</summary>
    internal static void Home(World world, Custody custody, Agent agent)
    {
        foreach (var id in custody.Children.ToList())
        {
            // (Home with the first of the two who is out: nobody fetches them a second time.)
            foreach (var other in Crime.StateOf(world).Custody) other.Children.Remove(id);
            if (Crime.Find(world, id) is { } child)
            {
                if (!Grown.Is(child) && child.HouseholdId != agent.HouseholdId) Life.Relocate(world, child, agent.HouseholdId);
            }
            else if (Family.InfantsAll(world).FirstOrDefault((infant) => infant.Id == id) is { } infant && infant.HouseholdId != agent.HouseholdId)
            {
                var from = infant.HouseholdId;
                infant.HouseholdId = agent.HouseholdId;
                if (!Family.InfantsAt(world, from).Any()) Furnish.PackCot(world, from);
                Furnish.Cot(world, agent.HouseholdId);
            }
        }
    }

    /// <summary>It was not them, and they have been out for a while: the lane is told, and takes back what it thought.</summary>
    internal static void Cleared(World world, Case item, Agent agent)
    {
        if (agent.Life == null) return;
        Life.AddMoodlet(world, agent, Crime.IsDark(item.Kind) ? "dark:out" : "jail:out", "They know now that it was not me", 7, "content", 2880);
        Righted(world, item, agent);
        Tell(world, item, $"It was not {Life.First(agent)} after all", new() { agent.Id }, 86);
    }

    /// <summary>
    /// The hearing let them go. A night in a cell is not forgotten: they hold it against whoever took them in, and so do those who
    /// love them; a few others think that there must have been something in it. (The officer's own standing is
    /// <see cref="Careers.ReviewArrest"/>.)
    /// </summary>
    internal static void Acquitted(World world, Case item, Custody custody, Agent agent)
    {
        var (name, officer) = (Life.First(agent), Crime.Find(world, custody.By));
        var by = officer != null ? Life.First(officer) : "The constable";
        var mine = Life.Remember(world, agent, Kind(world, custody, "acquitted"), $"{by} locked me up over it, and could not prove a thing", officer?.Id, -0.55, 60, 0.0025);
        if (officer != null) SocialModel.NudgeFrom(world, agent.Id, officer.Id, mine, ("trust", -20), ("resentment", 24), ("friendship", -10));
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other == officer || other.Life == null || !Grown.Is(other)) continue;
            if (Family.Fondness(world, other, agent.Id) >= 50)
            {
                var memory = Life.Remember(world, other, Kind(world, custody, "acquitted"), $"{by} locked {name} up for nothing", officer?.Id, -0.4, 44);
                if (officer != null) SocialModel.NudgeFrom(world, other.Id, officer.Id, memory, ("trust", -10), ("resentment", 9));
            }
            else if (Life.Hash(world, other.Id, "smoke" + custody.Id) < 0.2)
                SocialModel.NudgeFrom(world, other.Id, agent.Id, Life.Remember(world, other, Kind(world, custody, "talk"), $"They let {name} go. There will have been something in it", agent.Id, -0.2, 34), ("trust", -7));
        }
        if (world.Life?.Police is { } station) station.Standing = Math.Max(0, station.Standing - 5);
        Tell(world, item, $"{name} was let go", new() { agent.Id }, 76, $"The hearing let {name} go: there was not enough. Whoever did it has had a day more");
    }

    /// <summary>It was not them: the lane takes back most of what it thought, the town pays, and something of it stays.</summary>
    internal static void Righted(World world, Case? item, Agent agent)
    {
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id) continue;
            var held = other.Memory.Where((memory) => memory.Kind == "dark_convicted" && memory.About == agent.Id).Select((memory) => memory.Id).ToHashSet();
            other.Memory.RemoveAll((memory) => memory.Id != null && held.Contains(memory.Id));
            other.Memory.RemoveAll((memory) => memory.Kind == "dark_guess" && memory.About == agent.Id);
            // What this very thing cost them with each other is known to the point: three quarters of it comes back.
            var row = SocialModel.Feelings(world, other.Id, agent.Id);
            foreach (var cost in row.Contributions?.Where((change) => held.Contains(change.Chain[0].Id)).ToList() ?? new())
            {
                row.Contributions!.Remove(cost);
                SocialModel.Nudge(world, other.Id, agent.Id, ("trust", Math.Round(-cost.Trust * BACK)), ("friendship", Math.Round(-cost.Friendship * BACK)), ("resentment", Math.Round(-cost.Resentment * BACK)));
            }
            if (row.Contributions?.Count == 0) row.Contributions = null;
        }
        Life.Spend(world, agent, -AMENDS);
        Life.Remember(world, agent, item != null && Crime.IsDark(item.Kind) ? "dark_wronged" : "jail_wronged", "They locked me in for something I did not do", null, -0.6, 70, 0.0025);
    }

    // ---- words

    // (All that comes of a dark case is marked as such, so that turning the setting off can take it back.)
    static bool Dark(World world, Custody custody) => Crime.CaseOf(world, custody.CaseId) is not { } item || Crime.IsDark(item.Kind);
    static string Kind(World world, Custody custody, string what) => (Dark(world, custody) ? "dark_" : "jail_") + what;
    static string Mark(World world, Custody custody, string what) => (Dark(world, custody) ? "dark:" : "jail:") + what;

    static void Tell(World world, Case item, string text, List<string> about, double weight, string? story = null)
    {
        if (Crime.IsDark(item.Kind)) Crime.Say(world, text, about, weight, story);
        else Life.Tell(world, text, about, true, "news", Math.Min(60, weight * 0.6), story);
    }
}
