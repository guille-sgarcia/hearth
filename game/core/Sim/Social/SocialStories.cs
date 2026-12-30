using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Stories travel as memories, not as a second reputation ledger. The menu and direct
/// commands have the same preconditions. A third person's id follows the colon in a directed offer.</summary>
public static class SocialStories
{
    static readonly Dictionary<string, string> Reasons = new()
    {
        ["insult"] = "the insult", ["caught_lie"] = "lying", ["betrayed_secret"] = "telling the secret",
        ["argument"] = "the row", ["broken_promise"] = "breaking a promise", ["offended"] = "what I said"
    };
    static readonly string[] Repairable = Reasons.Keys.Append("apology_for").ToArray();

    static readonly HashSet<string> Stories = new()
    {
        "plan_date", "date_kept", "propose", "wedding", "married", "missed_meeting", "favour",
        "tell_secret", "trusted_with_secret", "kept_secret", "betrayed_secret", "lie", "believed_lie",
        "caught_lie", "insult", "apology_for", "warn", "introduce"
    };

    public static bool Known(string? kind) => kind != null && Stories.Contains(kind);
    static string Verb(string id) => id.Split(':', 2)[0];
    static bool Command(string id) => Verb(id) is "plan_date" or "propose" or "wedding" or "favour" or
        "tell_secret" or "keep_secret" or "betray_secret" or "lie" or "challenge_lie" or "insult" or
        "apology_for" or "warn" or "introduce";

    static Memory? Latest(Agent a, string other, params string[] kinds) =>
        a.Memory.LastOrDefault(m => m.About == other && m.Heard == null && m.Participants is not { Count: > 2 } && kinds.Contains(m.Kind));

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
        return hurt?.Kind is { } kind && Reasons.TryGetValue(kind, out var reason) &&
            (!Known(kind) || hurt.Participants?.FirstOrDefault() == a.Id)
            ? new($"apology_for:{kind}", $"Apologise for {reason}") : null;
    }

    internal static IEnumerable<SocialOffer> Offers(World w, Agent a, Agent b)
    {
        if (w.LifeOff || a.Life == null || b.Life == null || a.Id == b.Id || SocialModel.PostureOf(b) is "work" or "sleep" or "wash") yield break;
        var bond = Life.BondOf(w, a.Id, b.Id);
        if (LifeStages.RomanceFits(w, a, b) && !Life.Taken(w, a.Id, b.Id) && !Life.Taken(w, b.Id, a.Id))
        {
            if (bond?.MeetingId == null && (bond?.Romance == "flirting" || Life.Together(w, a.Id, b.Id)))
                yield return new("plan_date", "Plan a date on the Green");
            if (bond is { Romance: "partners" or "living", Union: null })
                yield return new("propose", "Propose marriage");
            if (bond is { Union: "engaged", MeetingId: null })
                yield return new("wedding", "Invite guests to a wedding on the Green");
        }
        yield return new("favour", "Ask for help with chores");
        if (!Holds(b, a.Id)) yield return new("tell_secret", "Tell a secret");
        if (Holds(a, b.Id)) yield return new("keep_secret", "Promise to keep their secret");
        yield return new("lie", "Lie about winning a prize");
        if (Latest(a, b.Id, "believed_lie", "caught_lie")?.Kind == "believed_lie")
            yield return new("challenge_lie", "Check the prize list and confront them");
        if (Grown.Is(a) == Grown.Is(b)) yield return new("insult", "Insult their manners");
        if (SpecificApology(a, b) is { } apology) yield return apology;
        foreach (var third in w.Agents)
        {
            if (third == a || third == b || third.Life == null) continue;
            var name = Life.First(third);
            if (Holds(a, third.Id)) yield return new("betray_secret:" + third.Id, $"Betray {name}'s secret");
            if (a.Memory.Any(m => m.About == third.Id && m.Slant < -0.25))
                yield return new("warn:" + third.Id, $"Warn about {name}");
            if (Sight.Between(a, third, 5) && Sight.Between(b, third, 5) && SocialModel.PostureOf(third) is not ("sleep" or "wash"))
                yield return new("introduce:" + third.Id, $"Introduce to {name}");
        }
    }

    internal static SocialReply? Answer(World w, Agent a, Agent b, string id)
    {
        if (!Command(id)) return null;
        var name = Life.First(b);
        if (!(w.PreviewMenu?.Offers.Any(o => o.Id == id) ?? Offers(w, a, b).Any(o => o.Id == id))) return SocialReply.Refuse("That no longer fits.");
        var toward = SocialModel.Feelings(w, b.Id, a.Id);
        if (id is "plan_date" or "wedding" && w.Town?.Events.Any(e => e.HostId == a.Id && e.Day == w.Clock.Day + 1 && e.State is "on" or "planned") == true)
            return SocialReply.Refuse("You already have plans for tomorrow evening.");
        return id switch
        {
            "plan_date" when toward.Attraction < 40 || toward.Friendship < 30 => SocialReply.Refuse($"{name} would rather stay friends.") with { FromBond = toward.Friendship < 30 },
            "propose" when toward.Trust < 55 || toward.Closeness < 55 || toward.Resentment >= 30 => SocialReply.Refuse($"{name} isn't ready to marry.") with { FromBond = true },
            "plan_date" or "wedding" => SocialReply.Accept($"{name} agrees: tomorrow at six on the Green."),
            "propose" => SocialReply.Accept($"{name} says yes!"),
            "favour" when toward.Friendship < 30 || toward.Trust < 25 || toward.Resentment > 35 => SocialReply.Refuse($"{name} won't do you a favour just now.") with { FromBond = true },
            "tell_secret" when toward.Trust < 30 => SocialReply.Refuse($"{name} would rather not know.") with { FromBond = true },
            "insult" => SocialReply.Accept($"{name} flinches."),
            "challenge_lie" => SocialReply.Accept($"{name} admits the prize was made up."),
            _ => SocialReply.Accept($"{name} listens.")
        };
    }

    internal static void Accepted(World w, Agent a, Agent b, PairBond bond, string id)
    {
        if (!Command(id) || !Offers(w, a, b).Any(o => o.Id == id)) return;
        var names = (A: Life.First(a), B: Life.First(b));
        var parts = id.Split(':', 2);
        var third = parts.Length == 2 ? w.Agents.FirstOrDefault(p => p.Id == parts[1]) : null;
        var kind = parts[0];
        switch (kind)
        {
            case "plan_date":
            case "wedding":
                var wedding = kind == "wedding";
                var title = $"{names.A} and {names.B}'s {(wedding ? "wedding" : "date")}";
                var invited = wedding ? w.Agents.Select(p => p.Id) : new[] { b.Id };
                var item = Happenings.HostGathering(w, a.Id, kind, title, w.Clock.Day + 1, 1080, 1260, "cinder-green", invited);
                if (item == null) return;
                bond.MeetingId = item.Id;
                Record(w, a, b, kind, $"{title} was set for day {item.Day:0} at six on the Green", 0.7);
                break;
            case "propose":
                bond.Union = "engaged";
                Record(w, a, b, kind, $"{names.A} proposed and {names.B} said yes", 0.9);
                break;
            case "favour":
                a.Needs.Purpose = Needs.ClampNeed(a.Needs.Purpose + 15);
                b.Needs.Energy = Needs.ClampNeed(b.Needs.Energy - 4);
                Record(w, a, b, kind, $"{names.B} helped {names.A} with chores", 0.6);
                break;
            case "tell_secret":
                // People can gossip about the confidence, never its contents.
                Record(w, a, b, kind, $"{names.A} trusted {names.B} with a secret", 0.6, "trusted_with_secret");
                break;
            case "keep_secret":
                Record(w, a, b, "kept_secret", $"{names.A} kept {names.B}'s secret", 0.8);
                break;
            case "betray_secret":
                var leak = $"{names.A} told {names.B} a secret belonging to {Life.First(third!)}";
                Record(w, a, b, "betrayed_secret", leak, -0.65, trigger: Latest(a, third!.Id, "trusted_with_secret"));
                Life.Remember(w, third!, "betrayed_secret", leak, a.Id, -0.9, 85).Participants = new() { a.Id, third!.Id };
                Life.Remember(w, a, "betrayed_secret", leak, third!.Id, -0.5, 65);
                SocialModel.Nudge(w, third.Id, a.Id, ("trust", -28), ("resentment", 22));
                break;
            case "lie":
                Record(w, a, b, kind, $"{names.A} told {names.B} they'd won a prize", 0.4, "believed_lie");
                break;
            case "challenge_lie":
                Record(w, b, a, "caught_lie", $"{names.A} caught {names.B} lying about the prize", -0.85);
                break;
            case "insult":
                Record(w, a, b, kind, $"{names.A} called {names.B} a bore", -0.75);
                break;
            case "apology_for":
                Record(w, a, b, kind, $"{names.A} apologised to {names.B} for {Reasons[parts[1]]}", 0.6);
                Wants.Fulfil(w, a, want => want.Kind == "make_up" && want.Target == b.Id);
                break;
            case "warn":
                var warning = $"{names.A} warned {names.B} about {Life.First(third!)}";
                Record(w, a, b, kind, warning, 0.45, triggers: a.Memory.Where(m => m.About == third!.Id && m.Slant < -0.25));
                Life.Remember(w, b, kind, warning, third!.Id, -0.7, 70);
                SocialModel.Nudge(w, b.Id, third.Id, ("trust", -12));
                break;
            case "introduce":
                var met = $"{names.A} introduced {names.B} to {Life.First(third!)}";
                Record(w, a, b, kind, met, 0.5);
                foreach (var (one, other) in new[] { (b, third!), (third!, b) })
                {
                    Life.Remember(w, one, kind, met, other.Id, 0.55, 60);
                    SocialModel.Nudge(w, one.Id, other.Id, ("familiarity", 22), ("friendship", 5));
                }
                break;
        }
    }

    static void Record(World w, Agent a, Agent b, string kind, string text, double value, string? received = null,
        Memory? trigger = null, IEnumerable<Memory>? triggers = null)
    {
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
        var result = Life.Remember(w, a, kind, text, b.Id, value, 70);
        ReactionHistory.Result(w, actor, target, kind, result);
        Life.Remember(w, b, received ?? kind, text, a.Id, value, 70).Participants = new() { a.Id, b.Id };
        SocialModel.Nudge(w, b.Id, a.Id, ("trust", value * 12), ("resentment", -value * 20));
        Reactions.Stage(w, kind, a, b);
        if (kind is "married" or "propose" or "date_kept")
            Life.Tell(w, text, new() { a.Id, b.Id }, true, kind, 85, source: result.Id);
    }

    internal static void Witness(World w, Agent viewer, Agent a, Agent b, string kind)
    {
        if (Latest(a, b.Id, kind) is not { } fact || viewer.Memory.Any(m => m.Kind == kind && m.Text == $"Saw: {fact.Text}" && m.Day == w.Clock.Day)) return;
        var seen = Life.Remember(w, viewer, kind, $"Saw: {fact.Text}", a.Id, (fact.Slant ?? 0) * 0.85, 68);
        ReactionHistory.Record(w, viewer, a, "witness", line: seen.Text, trigger: seen);
        seen.Participants = new() { viewer.Id, a.Id, b.Id };
        if (kind is "insult" or "caught_lie" or "betrayed_secret") Disposition.SawRow(w, viewer, a);
    }

    public static Memory? Reason(Agent a, string other) =>
        a.Memory.LastOrDefault(m => m.About == other && Known(m.Told ?? m.Kind) && m.Weight > 10);

    public static double Pull(Agent a, string other) => Reason(a, other) is { } m
        ? Math.Clamp((m.Slant ?? 0) * (m.Weight ?? 0) * 0.45, -28, 28) : 0;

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
            if (item == null || a == null || b == null || !LifeStages.RomanceFits(w, a, b) ||
                bond.Romance is "" or "ex" || item.Kind == "wedding" && bond.Union != "engaged")
            {
                bond.MeetingId = null;
                if (item != null) item.State = "off";
                continue;
            }
            if (item.State == "planned") continue;
            if (item.State != "on")
            {
                bond.MeetingId = null;
                Record(w, a, b, "missed_meeting", $"{Life.First(a)} and {Life.First(b)} missed their plans on the Green", -0.45);
                continue;
            }
            bool Here(Agent p) => (p.Story ?? 0) == 0 && Math.Pow(p.X - item.X, 2) + Math.Pow(p.Z - item.Z, 2) <= item.Radius * item.Radius;
            if (!Here(a) || !Here(b)) continue;
            var guests = w.Agents.Where(p => p != a && p != b && item.Invited?.Contains(p.Id) == true && Here(p)).ToList();
            var wedding = item.Kind == "wedding";
            if (wedding && guests.Count == 0) continue;
            bond.MeetingId = null;
            if (wedding) bond.Union = "married";
            var text = $"{Life.First(a)} and {Life.First(b)} {(wedding ? "married" : "met for a date")} on the Green";
            var kind = wedding ? "married" : "date_kept";
            Record(w, a, b, kind, text, 0.95);
            foreach (var p in guests.Append(a).Append(b))
            {
                if (!item.Came.Contains(p.Id)) item.Came.Add(p.Id);
                if (p != a && p != b) Witness(w, p, a, b, kind);
                else Wants.Fulfil(w, p, want => want.Kind == "date" && want.Target == (p == a ? b : a).Id);
            }
            item.Most = Math.Max(item.Most, guests.Count + 2);
        }
    }

    internal static void Invite(World w, Agent a, Action<double, Intent> consider)
    {
        if (w.LifeOff || w.Life == null || !Autonomy.Full(a)) return;
        foreach (var bond in w.Life.Bonds)
        {
            if (bond.MeetingId == null || Happenings.EventById(w, bond.MeetingId) is not { State: "on" } item) continue;
            var couple = bond.A == a.Id || bond.B == a.Id;
            if (!couple && item.Invited?.Contains(a.Id) != true) continue;
            if (a.Needs.Hunger < 28 || a.Needs.Energy < 24) continue;
            consider(couple ? 245 : 110, new Intent { Type = "event", EventId = item.Id });
        }
    }
}
