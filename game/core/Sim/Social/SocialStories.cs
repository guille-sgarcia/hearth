using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Stories travel as memories, not as a second reputation ledger. The menu and direct
/// commands have the same preconditions. A third person's id follows the colon in a directed offer.</summary>
public static partial class SocialStories
{
    internal static string StoryName(World w, Agent person)
    {
        var first = Life.First(person);
        return w.Agents.Any(a => a.Id != person.Id && Life.First(a) == first) ? person.Name : first;
    }

    static string Verb(string id) => id.Split(':', 2)[0];
    internal static bool Command(string id) => Verb(id) is "plan_date" or "propose" or "wedding" or "favour" or
        "tell_secret" or "keep_secret" or "betray_secret" or "lie" or "challenge_lie" or "insult" or
        "apology_for" or "warn" or "introduce" or "make_amends";

    static Memory? Latest(Agent a, string other, params string[] kinds) =>
        a.Memory.LastOrDefault(m => m.About == other && (m.Heard == null || m.Kind == "betrayed_secret") && m.Participants is not { Count: > 2 } && kinds.Contains(m.Kind));

    static bool CanWarn(Memory m, string about) =>
        m.About == about && m.Slant < -0.25 && Life.Settles(m) &&
        !(m.Kind == "argument" && m.Text.StartsWith("Had a row with ", StringComparison.Ordinal));

    static bool Holds(Agent holder, string owner) =>
        Latest(holder, owner, "trusted_with_secret", "kept_secret", "betrayed_secret")?.Kind == "trusted_with_secret";

    public static string? ApologyId(World w, Agent a, Agent b)
    {
        var pose = SocialModel.PostureOf(b);
        if (pose is "sleep" or "wash" || a.Id == b.Id) return null;
        if (pose != "work" && !w.LifeOff && a.Life != null && b.Life != null && SpecificApology(a, b) is { } offer &&
            !SocialDay.RefusedYesterdayOffer(w, a.Id, b.Id, offer.Id)) return offer.Id;
        return SocialModel.Feelings(w, b.Id, a.Id).Resentment > 22 &&
            !SocialDay.RefusedYesterdayOffer(w, a.Id, b.Id, "apology") ? "apology" : null;
    }

    static SocialOffer? SpecificApology(Agent a, Agent b)
    {
        var hurt = Latest(b, a.Id, Repairable);
        return hurt?.Kind is { } kind && Life.Settles(hurt) && Reasons.TryGetValue(kind, out var reason)
            ? new($"apology_for:{kind}", $"Apologize for {reason}") : null;
    }

    static string Key(Agent a, Agent b, string id)
    {
        var (lo, hi) = Relationships.PairKey(a.Id, b.Id);
        return $"social:{lo}:{hi}:{Verb(id)}";
    }

    static bool Betrayed(World w, Agent a, Agent b) => a.Memory.Any(m =>
        m.About == b.Id && Life.Settles(m) && m.Kind == "betrayed_secret" && m.Participants is { Count: 2 } && Life.Now(w) - (m.Day * 1440 + m.Minute) < 3 * 1440);

    internal static IEnumerable<SocialOffer> Offers(World w, Agent a, Agent b) =>
        Available(w, a, b).Where(o => !Works.Did(w, Key(a, b, o.Id)));

    static IEnumerable<SocialOffer> Available(World w, Agent a, Agent b)
    {
        if (w.LifeOff || a.Life == null || b.Life == null || a.Id == b.Id || SocialModel.PostureOf(b) is "work" or "sleep" or "wash") yield break;
        if (!Sight.Between(a, b, 3)) yield break;
        var bond = Life.BondOf(w, a.Id, b.Id);
        if (LifeStages.RomanceFits(w, a, b) && !Life.Taken(w, a.Id, b.Id) && !Life.Taken(w, b.Id, a.Id))
        {
            if (b.Role != "player" && bond?.Partnership?.SecondChanceAt != null && Life.Together(w, a.Id, b.Id))
                yield return new("make_amends", "Talk it through");
            if (bond?.MeetingId == null && (bond?.Romance == "flirting" || Life.Together(w, a.Id, b.Id)))
                yield return new("plan_date", "Plan a date on the Green");
            if (bond is { Romance: "partners" or "living", Union: null } && (a.Role == "player" || ReadyToPropose(w, a, b)))
                yield return new("propose", "Propose marriage");
            if (bond is { Union: "engaged", MeetingId: null })
            {
                yield return new("wedding", "Invite guests to a wedding on the Green");
                if (a.Role == "player" && bond.Rebooked == true)
                    for (var offset = 3; offset <= 5; offset++)
                        if (MeetingDay(w, a, b, $"wedding:{offset}") is double day)
                            yield return new($"wedding:{offset}", $"Wedding · {Calendar.WeekdayName(day)} at six");
            }
        }
        if (!Betrayed(w, b, a)) yield return new("favour", "Ask for help with chores");
        if (!Holds(b, a.Id)) yield return new("tell_secret", "Tell a secret");
        if (Holds(a, b.Id)) yield return new("keep_secret", "Promise to keep their secret");
        yield return new("lie", $"Lie about {Fib(w, a, b).Claim}");
        if (Latest(a, b.Id, "believed_lie", "caught_lie") is { Kind: "believed_lie", Repaired: not true })
            yield return new("challenge_lie", $"Question the story about {Fib(w, b, a).Claim}");
        if (Grown.Is(a) == Grown.Is(b)) yield return new("insult", "Insult their manners");
        if (SpecificApology(a, b) is { } apology) yield return apology;
        foreach (var third in w.Agents)
        {
            if (third == a || third == b || third.Life == null) continue;
            var name = Life.First(third);
            if (Holds(a, third.Id)) yield return new("betray_secret:" + third.Id, $"Betray {name}'s secret");
            if (a.Memory.Any(m => CanWarn(m, third.Id)))
                yield return new("warn:" + third.Id, $"Warn about {name}");
            if (Sight.Between(a, third, 5) && Sight.Between(b, third, 5) && SocialModel.PostureOf(third) is not ("sleep" or "wash")
                && CanIntroduce(w, a, b, third))
                yield return new("introduce:" + third.Id, $"Introduce to {name}");
        }
    }

    internal static SocialReply? Answer(World w, Agent a, Agent b, string id)
    {
        if (!Command(id)) return null;
        var name = Life.First(b);
        if (!Sight.Between(a, b, 3)) return SocialReply.Refuse($"Come closer to {name} first.");
        if (id == "propose" && ProposalWait(w, a, b) is { } wait) return SocialReply.Refuse(wait) with { Busy = true };
        if (Works.Did(w, Key(a, b, id))) return SocialReply.Refuse($"{name}: “Once today was enough.”") with { ReasonKind = "time" };
        if (id == "favour" && Betrayed(w, b, a))
            return SocialReply.Refuse($"{name}: “I need a few days after that secret got out.”") with { FromBond = true };
        if (!(w.PreviewMenu?.Offers.Any(o => o.Id == id) ?? Available(w, a, b).Any(o => o.Id == id))) return SocialReply.Refuse("That no longer fits.");
        var toward = SocialModel.Feelings(w, b.Id, a.Id);
        if (Verb(id) is "plan_date" or "wedding" && MeetingDay(w, a, b, id) == null)
            return SocialReply.Refuse("There's already something on that evening.") with { Busy = true };
        return id switch
        {
            "plan_date" when toward.Attraction < 40 || toward.Friendship < 30 => SocialReply.Refuse($"{name} would rather stay friends.") with { FromBond = toward.Friendship < 30, Personal = true, Note = toward.Attraction < 40 ? "They do not feel that attraction." : $"{name} would like to know {Life.First(a)} better." },
            "propose" when toward.Trust < 55 || toward.Closeness < 55 || toward.Resentment >= 30 => SocialReply.Refuse($"{name} isn't ready to marry.") with { FromBond = true, Note = toward.Trust < 55 ? "There isn’t enough trust yet." : toward.Closeness < 55 ? "They aren’t close enough yet." : "There’s still too much resentment." },
            "favour" when toward.Friendship < 30 || toward.Trust < 25 || toward.Resentment > 35 => SocialReply.Refuse($"{name} won't do {Life.First(a)} a favor just now.") with { FromBond = true, Note = toward.Friendship < 30 ? "They aren’t close enough yet." : toward.Trust < 25 ? "There isn’t enough trust yet." : "There’s still too much resentment." },
            "tell_secret" when toward.Trust < 30 => SocialReply.Refuse($"{name} would rather not know.") with { FromBond = true, Note = "There isn’t enough trust yet." },
            "lie" when Latest(b, a.Id, "caught_lie") is { } lie && Life.Settles(lie) => SocialReply.Refuse($"{name}: “That story wasn't true last time either.”") with { FromBond = true },
            _ => SocialReply.Accept($"{name}: “{Words(w, a, b, id).Reply}”")
        };
    }

    internal static void Refused(World w, Agent a, Agent b, string id, SocialReply reply)
    {
        if (!(reply.FromBond || reply.Personal) || Works.Did(w, Key(a, b, id))) return;
        Works.Note(w, Key(a, b, id));
        if (id != "propose")
        {
            var (kind, reason) = id switch
            {
                "plan_date" => ("date_refused", "would rather stay friends"),
                "favour" => ("favour_refused", "wouldn't help with the chores"),
                "tell_secret" => ("secret_refused", "didn't want to hear my secret"),
                _ => ("", "")
            };
            if (kind == "") return;
            var line = $"{Life.First(b)} {reason}";
            var memory = Life.Remember(w, a, kind, line, b.Id, -0.4, 45);
            ReactionHistory.Result(w, b, a, "refuse", memory);
            Life.AddMoodlet(w, a, $"{kind}:{b.Id}", line, -4, id == "favour" ? "tense" : "sad", 180);
            if (id == "plan_date")
                Journal.Note(w, "turned_down", 38, $"{Life.First(b)} declined a date with {Life.First(a)}", new[] { a.Id, b.Id }, memory.Id);
            return;
        }
        var text = $"{Life.First(b)} turned down {Life.First(a)}'s proposal";
        var result = Life.Remember(w, a, "proposal_refused", text, b.Id, -0.75, 78);
        ReactionHistory.Result(w, b, a, "refuse", result);
        Journal.Note(w, "proposal_refused", 60, text, new[] { a.Id, b.Id }, result.Id);
        Life.Remember(w, b, "proposal_refused", text, a.Id, -0.35, 56);
        Life.AddMoodlet(w, a, "proposal-refused", $"Not ready to marry me · {Life.First(b)}", -9, "sad", 720);
        Reactions.Stage(w, "proposal_refused", a, b);
    }

    internal static void Accepted(World w, Agent a, Agent b, PairBond bond, string id)
    {
        if (!Command(id) || !Offers(w, a, b).Any(o => o.Id == id) || id == "propose" && !ReadyToPropose(w, a, b)) return;
        Works.Note(w, Key(a, b, id));
        var names = (A: StoryName(w, a), B: StoryName(w, b));
        var parts = id.Split(':', 2);
        var third = parts.Length == 2 ? w.Agents.FirstOrDefault(p => p.Id == parts[1]) : null;
        var kind = parts[0];
        if (a.Role != "player")
        {
            Works.Note(w, "stories:lane");
            Works.Note(w, "stories:" + kind);
            Works.Note(w, "teller:" + a.Id);
        }
        switch (kind)
        {
            case "make_amends":
                TalkItThrough(w, bond, a, b);
                break;
            case "plan_date":
            case "wedding":
                var wedding = kind == "wedding";
                var title = $"{names.A} and {names.B}'s {(wedding ? "wedding" : "date")}";
                var invited = wedding ? w.Agents.Select(p => p.Id) : new[] { b.Id };
                if (MeetingDay(w, a, b, id) is not double day) return;
                var item = Happenings.HostGathering(w, a.Id, kind, title, day, 1080, 1260, "cinder-green", invited);
                if (item == null) return;
                bond.MeetingId = item.Id;
                Record(w, a, b, kind, FormattableString.Invariant($"{title} was set for day {item.Day:0} at six on the Green"), 0.7);
                break;
            case "propose":
                bond.Union = "engaged";
                Moments.Start(w, a, b, "propose");
                Record(w, a, b, kind, $"{names.A} proposed and {names.B} said yes", 0.9);
                break;
            case "favour":
                Help(w, a, b);
                break;
            case "tell_secret":
                // People can gossip about the confidence, never its contents.
                Record(w, a, b, kind, $"{names.A} trusted {names.B} with a secret", 0.6, "trusted_with_secret");
                break;
            case "keep_secret":
                Record(w, a, b, "kept_secret", $"{names.A} kept {names.B}'s secret", 0.8);
                break;
            case "betray_secret":
                var leak = $"{names.A} told {names.B} a secret belonging to {StoryName(w, third!)}";
                var disclosure = Record(w, a, b, "betrayed_secret", leak, -0.65,
                    trigger: Latest(a, third!.Id, "trusted_with_secret"), owner: third.Id);
                var spent = Life.Remember(w, a, "betrayed_secret", leak, third.Id, -0.5, 65, participants: new() { a.Id, third.Id });
                spent.StoryId = disclosure.Id;
                if (Sight.Between(third, a, 3) && SocialModel.PostureOf(third) != "sleep")
                    DiscoverLeak(w, third, a, leak, source: disclosure);
                break;
            case "lie":
                Record(w, a, b, kind, $"{names.A} told {names.B} a story about {Fib(w, a, b).Claim}", 0.4, "believed_lie");
                break;
            case "challenge_lie":
                Record(w, b, a, "caught_lie", $"{names.A} caught {names.B} lying about {Fib(w, b, a).Claim}", -0.85);
                break;
            case "insult":
                Record(w, a, b, kind, Insult(w, a, b).Memory, -0.75);
                // It's the insult, not a busy neighbour turning down a chat, that can
                // start a row. Friends give each other the benefit of the doubt.
                if (Grown.Is(a) && Grown.Is(b) && SocialModel.Feelings(w, b.Id, a.Id).Friendship < 40)
                {
                    var sting = Disposition.Has(b, "forgiving") ? 9 : Disposition.Has(b, "grudge-holder") ? 32 : 23;
                    var insult = Latest(b, a.Id, "insult");
                    SocialModel.NudgeFrom(w, b.Id, a.Id, insult, ("resentment", sting), ("friendship", -12));
                    var row = Life.Remember(w, a, "argument", $"Had a row with {Life.First(b)}", b.Id, -0.45, 48);
                    SocialModel.NudgeFrom(w, a.Id, b.Id, row, ("resentment", 22), ("friendship", -8));
                    if (insult != null) BondLedger.LinkAccounts(w, a, b, row, insult);
                    var cooled = new List<BondChange>();
                    BondLedger.PendingAffinity(w, cooled, a.Id, b.Id, -8);
                    BondLedger.Commit(w, b.Id, a.Id, insult, cooled);
                }
                break;
            case "apology_for":
                var reason = parts[1] == "offended" ? "a hurtful remark" : Reasons[parts[1]];
                Record(w, a, b, kind, $"{names.A} apologized to {names.B} for {reason}", 0.6);
                foreach (var hurt in b.Memory.Where(m => m.About == a.Id && m.Kind == parts[1] && Life.Settles(m) && (m.Heard == null || m.Kind == "betrayed_secret") && m.Participants is not { Count: > 2 }))
                {
                    if (bond.Partnership is { } partnership && partnership.ReasonId == hurt.Id && hurt.Repaired != true)
                        partnership.RepairId = Latest(b, a.Id, kind)?.Id;
                    if (hurt.Id != null && hurt.Id == bond.BrokenPromiseId)
                        (bond.BrokenPromiseId, bond.BrokenPromiseAt) = (null, null);
                    hurt.Repaired = true;
                    hurt.Slant *= 0.3;
                }
                Wants.Fulfil(w, a, want => want.Kind == "make_up" && want.Target == b.Id);
                break;
            case "warn":
                var warning = $"{names.A} warned {names.B} about {Life.First(third!)}";
                Record(w, a, b, kind, warning, 0.45, triggers: a.Memory.Where(m => CanWarn(m, third!.Id)));
                var receivedMemory = Life.Remember(w, b, kind, warning, third!.Id, -0.7, 70);
                SocialModel.NudgeFrom(w, b.Id, third.Id, receivedMemory, ("trust", -12));
                break;
            case "introduce":
                var met = $"{names.A} introduced {names.B} to {Life.First(third!)}";
                Works.Note(w, Key(b, third!, "met"));
                Record(w, a, b, kind, met, 0.5);
                foreach (var (one, other) in new[] { (b, third!), (third!, b) })
                {
                    var introduction = Life.Remember(w, one, kind, met, other.Id, 0.55, 60);
                    SocialModel.NudgeFrom(w, one.Id, other.Id, introduction, ("familiarity", 22), ("friendship", 5));
                }
                break;
        }
    }

    static Memory Record(World w, Agent a, Agent b, string kind, string text, double value, string? received = null,
        Memory? trigger = null, IEnumerable<Memory>? triggers = null, string? owner = null)
    {
        if (!Known(kind)) throw new InvalidOperationException($"Declare the roles for {kind} before recording it.");
        // The social story names the liar first. The challenger is the one reacting.
        var (actor, target) = kind == "caught_lie" ? (b, a) : (a, b);
        trigger ??= kind switch
        {
            "caught_lie" => Latest(b, a.Id, "believed_lie"),
            "apology_for" => Latest(b, a.Id, Repairable),
            "kept_secret" => Latest(a, b.Id, "trusted_with_secret"),
            "wedding" => Latest(a, b.Id, "propose"),
            "married" => Latest(a, b.Id, "wedding"),
            "date_kept" => Latest(a, b.Id, "plan_date"),
            "missed_meeting" => Latest(a, b.Id, "plan_date", "wedding"),
            _ => null
        };
        ReactionHistory.Record(w, actor, target, kind, line: text, trigger: trigger,
            holder: kind == "apology_for" ? b : null, triggers: triggers);
        var weight = kind is "propose" or "married" ? 95 : 68;
        // Only the challenger learned that the other person lied.
        if (kind == "caught_lie" && trigger != null) trigger.Repaired = true;
        var result = kind == "caught_lie"
            ? Life.Remember(w, a, "admitted_lie", text, null, -0.4, weight)
            : Life.Remember(w, a, kind, text, b.Id, value, weight,
                participants: owner != null ? new() { a.Id, b.Id, owner } : ActorFirst(kind) ? new() { a.Id, b.Id } : null);
        ReactionHistory.Result(w, actor, target, kind, result);
        var receivedMemory = Life.Remember(w, b, received ?? kind, text, a.Id, value, weight,
            participants: owner != null ? new() { a.Id, b.Id, owner } : new() { a.Id, b.Id }, refreshReceived: owner == null);
        if (owner != null) result.StoryId = receivedMemory.StoryId = result.Id;
        if (kind is not ("lie" or "mutual_miss")) SocialModel.NudgeFrom(w, b.Id, a.Id, receivedMemory, ("trust", TrustFor(w, a, b, kind, value)), ("resentment", -value * 20));
        if (kind != "mutual_miss") Reactions.Stage(w, kind, a, b);
        if (kind is "married" or "propose")
            Life.Tell(w, text, new() { a.Id, b.Id }, true, kind, 85, source: result.Id);
        return result;
    }

    internal static void Witness(World w, Agent viewer, Agent a, Agent b, string kind)
    {
        var fact = kind switch
        {
            "caught_lie" => Latest(b, a.Id, kind),
            "betrayed_secret" => a.Memory.LastOrDefault(m => m.Kind == kind && m.About == b.Id &&
                m.Participants is { Count: 3 } ids && ids[0] == a.Id),
            _ => Latest(a, b.Id, kind)
        };
        if (fact == null) return;
        var participants = new List<string> { viewer.Id, a.Id, b.Id };
        if (kind == "betrayed_secret")
        {
            if (fact.Participants is not { } ids || ids[2] == viewer.Id) return;
            participants = new() { viewer.Id, b.Id, a.Id, ids[2] };
        }
        var sourceId = fact.StoryId ?? fact.Id;
        if (viewer.Memory.Any(m => m.Kind == kind && m.StoryId == sourceId &&
            m.Participants?.SequenceEqual(participants) == true)) return;
        var seen = Life.Remember(w, viewer, kind, "Saw: " + fact.Text, a.Id, kind is "plan_date" or "wedding" or "married" or "propose" ? 0 : (fact.Slant ?? 0) * 0.85, 68,
            participants: participants);
        seen.StoryId = sourceId;
        ReactionHistory.Record(w, viewer, a, "witness", line: seen.Text, trigger: seen);
        if (kind is "insult" or "caught_lie" or "betrayed_secret") Disposition.SawRow(w, viewer, a);
    }

    static void DiscoverLeak(World w, Agent owner, Agent teller, string text, Agent? via = null, Memory? source = null, string? from = null)
    {
        var eventId = source?.StoryId ?? source?.Id;
        if (owner.Memory.Any(m => m.Kind == "betrayed_secret" && m.About == teller.Id &&
            m.Participants is { Count: 2 } && (m.StoryId != null ? m.StoryId == eventId :
                m.Day == source?.Day && m.Minute == source.Minute))) return;
        var receivedMemory = Life.Remember(w, owner, "betrayed_secret", text, teller.Id, -0.9, 85, heard: via?.Id, from: from, participants: new() { teller.Id, owner.Id });
        if (source != null)
        {
            receivedMemory.StoryId = eventId;
            if (via != null) receivedMemory.Told = "betrayed_secret";
            (receivedMemory.Day, receivedMemory.Minute, receivedMemory.Place) = (source.Day, source.Minute, source.Place);
        }
        SocialModel.NudgeFrom(w, owner.Id, teller.Id, receivedMemory, ("trust", -28), ("resentment", 22));
        NewBetrayal(w, owner, teller, receivedMemory);
    }

    // Resolve a report before adding generic gossip. Someone hearing of their
    // own hurt must only get one account, even through a chain of tellers.
    internal static bool PersonalReport(World w, Agent listener, Agent via, Memory told)
    {
        if ((told.Told ?? told.Kind) is not { } kind || !ActorFirst(kind)) return false;
        var fact = told;
        for (var depth = 0; depth < 8 && fact.Kind == "heard"; depth++)
        {
            var source = w.Agents.Find(a => a.Id == fact.Heard)?.Memory.Find(m => m.Id == fact.From);
            if (source == null) return false;
            fact = source;
        }
        if (Parties(fact) is not { } parties) return false;
        if (parties.Actor == listener.Id) return true;
        if (kind == "betrayed_secret" && fact.Participants is { Count: >= 3 } ids && ids[1] == listener.Id) return true;
        if (parties.Hurt != listener.Id) return false;
        if (kind == "betrayed_secret" && w.Agents.Find(p => p.Id == parties.Actor) is { } actor)
            DiscoverLeak(w, listener, actor, fact.Text.Replace("Saw: ", ""), via, fact, told.Id);
        return true;
    }

    static double Force(Memory m) => (m.Slant ?? 0) * (m.Weight ?? 0) *
        ((m.Told ?? m.Kind) is "betrayed_secret" or "caught_lie" ? 1.6 : 1);

    public static Memory? Reason(Agent a, string other) => a.Memory
        .Where(m => m.About == other && Life.Settles(m) && Known(m.Told ?? m.Kind) && m.Weight > 10)
        .OrderByDescending(m => Math.Abs(Force(m))).FirstOrDefault();

    public static double Pull(Agent a, string other)
    {
        double sum = 0;
        foreach (var m in a.Memory)
            if (m.About == other && Life.Settles(m) && Known(m.Told ?? m.Kind) && m.Weight > 10) sum += Force(m);
        return Math.Clamp(sum * 0.35, -38, 38);
    }

    // An invitation is not a marriage. Both people must actually arrive, with at least one
    // other guest for the vows. The normal calendar moves the party under cover in bad weather.
    internal static void Meetings(World w)
    {
        if (w.Life == null) return;
        foreach (var bond in w.Life.Bonds)
        {
            if (bond.MeetingId == null) continue;
            var item = Happenings.EventById(w, bond.MeetingId);
            var a = w.Agents.FirstOrDefault(p => p.Id == bond.A);
            var b = w.Agents.FirstOrDefault(p => p.Id == bond.B);
            if (item == null || a == null || b == null || item.Kind != "invite" &&
                (!LifeStages.RomanceFits(w, a, b) || bond.Romance == "ex" || item.Kind == "wedding" && bond.Union != "engaged"))
            {
                bond.MeetingId = null;
                if (item != null) item.State = "off";
                continue;
            }
            if (item.State is "planned" or "on") Prepare(w, item, a, b);
            if (item.State == "planned") continue;
            if (item.State != "on")
            {
                bond.MeetingId = null;
                var stoodUp = item.Came.Contains(a.Id) != item.Came.Contains(b.Id);
                var noGuests = item.Kind == "wedding" && item.Came.Contains(a.Id) && item.Came.Contains(b.Id) &&
                    !item.Came.Any(id => id != a.Id && id != b.Id);
                var (waiting, absent) = item.Came.Contains(a.Id) ? (a, b) : (b, a);
                var occasion = item.Kind switch { "wedding" => "wedding", "invite" => "walk", _ => "date" };
                var missed = stoodUp ? $"{StoryName(w, absent)} left {StoryName(w, waiting)} waiting at their {occasion}"
                    : $"{Life.First(a)} and {Life.First(b)} missed their {occasion} on the Green";
                var hurt = item.Kind == "wedding" ? -0.95 : -0.65;
                if (noGuests)
                    Record(w, a, b, "no_guests", $"{Life.First(a)} and {Life.First(b)} came for their vows but no guests arrived", 0);
                else if (stoodUp) Record(w, absent, waiting, "missed_meeting", missed, hurt);
                else Record(w, a, b, "mutual_miss", missed, -0.15);
                if (stoodUp)
                {
                    Latest(absent, waiting.Id, "missed_meeting")!.Slant = -0.25;
                    Life.AddMoodlet(w, waiting, "stood-up", $"Waited for {Life.First(absent)} in vain", hurt * 15, "sad", 1440);
                    Life.AddMoodlet(w, absent, "let-down", $"Let {Life.First(waiting)} down", -5, "tense", 360);
                }
                if (item.Kind == "wedding") AfterMiss(w, bond, a, b, noGuests);
                continue;
            }
            bool Here(Agent p) => (p.Story ?? 0) == 0 && Math.Pow(p.X - item.X, 2) + Math.Pow(p.Z - item.Z, 2) <= item.Radius * item.Radius;
            if (Here(a) && !item.Came.Contains(a.Id)) item.Came.Add(a.Id);
            if (Here(b) && !item.Came.Contains(b.Id)) item.Came.Add(b.Id);
            if (!Here(a) || !Here(b)) continue;
            if (item.Kind == "wedding" && (WeddingReception.Approaching(a, item) || WeddingReception.Approaching(b, item))) continue;
            var guests = w.Agents.Where(p => p != a && p != b && item.Invited?.Contains(p.Id) == true && Here(p)).ToList();
            var wedding = item.Kind == "wedding";
            if (wedding && guests.Count == 0) continue;
            if (wedding && Moments.ExchangingVows(w, item, a, b, guests)) continue;
            bond.MeetingId = null;
            if (item.Kind == "invite")
            {
                Record(w, a, b, "walk_kept", $"{Life.First(a)} and {Life.First(b)} took a walk {Location(item)}", 0.55);
                continue;
            }
            if (wedding)
            {
                bond.Union = "married";
                (bond.Partnership ??= new()).LastDate = Life.Now(w);
            }
            else
            {
                bond.KeptDates = (bond.KeptDates ?? 0) + 1;
                if (Life.Together(w, a.Id, b.Id)) (bond.Partnership ??= new()).LastDate = Life.Now(w);
            }
            var text = $"{Life.First(a)} and {Life.First(b)} {(wedding ? "married" : "met for a date")} {Location(item)}";
            var kind = wedding ? "married" : "date_kept";
            Record(w, a, b, kind, text, 0.95);
            if (!wedding && bond.Partnership is { SecondChanceAt: not null } chance)
            {
                var owner = chance.Hurt == a.Id ? a : b;
                var other = owner == a ? b : a;
                if (Latest(owner, other.Id, "date_kept") is { } date) KeptWord(w, owner, other, date);
            }
            foreach (var p in guests.Append(a).Append(b))
            {
                if (!item.Came.Contains(p.Id)) item.Came.Add(p.Id);
                if (p != a && p != b) Witness(w, p, a, b, kind);
                else Wants.Fulfil(w, p, want => want.Kind == "date" && want.Target == (p == a ? b : a).Id);
            }
            item.Most = Math.Max(item.Most, guests.Count + 2);
            if (bond.Union == "married") Works.Note(w, Key(a, b, "evening"));
            if (wedding) WeddingReception.Begin(w, item, a, b, guests);
        }
    }

}
