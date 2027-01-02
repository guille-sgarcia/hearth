using System;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>The last date, an unresolved hurt and a period of space. No prewritten
/// outcome: the decision to repair is made when they actually meet again.</summary>
public sealed class Partnership : JsObject
{
    public double? LastDate { get; set; }
    public double? LastIssue { get; set; }
    public string? Hurt { get; set; }
    public string? RepairId { get; set; }
    public string? ReasonId { get; set; }
    // An open issue can outlive the resident's capped memory list.
    public Memory? OpenHurt { get; set; }
    public string? Admirer { get; set; }
    public string? AdmissionId { get; set; }
    public string? Approached { get; set; }
    public double? ConfidedAt { get; set; }
    public int Repairs { get; set; }
    public double? SecondChanceAt { get; set; }
}

public static partial class SocialStories
{
    internal static void RepairPartnership(PairBond pair, double now)
    {
        if (pair.Partnership is not { } p) return;
        if (pair.Romance is not ("dating" or "partners" or "living")) { pair.Partnership = null; return; }
        if (p.LastDate is double date && (!double.IsFinite(date) || date > now)) p.LastDate = null;
        if (p.LastIssue is double at && (!double.IsFinite(at) || at > now)) p.LastIssue = null;
        if (p.ConfidedAt is double told && (!double.IsFinite(told) || told > now)) p.ConfidedAt = null;
        if (p.LastIssue == null || p.Hurt != pair.A && p.Hurt != pair.B) p.Hurt = p.ReasonId = null;
        if (p.Hurt == null || p.OpenHurt?.Id != p.ReasonId ||
            p.OpenHurt?.About != (p.Hurt == pair.A ? pair.B : pair.A)) p.OpenHurt = null;
        if (p.Hurt == null || p.SecondChanceAt is double start &&
            (!double.IsFinite(start) || start < p.LastIssue || start > now)) p.SecondChanceAt = null;
        p.Repairs = Math.Clamp(p.Repairs, 0, 100);
    }

    static bool Independent(Agent p) => p.Role != "player" && Grown.Is(p) && Autonomy.Full(p);
    static bool Available(Agent p) => p.Queue is not { Count: > 0 } && p.Needs.Hunger > 25 && p.Needs.Energy > 20 &&
        SocialModel.PostureOf(p) is not ("sleep" or "wash" or "work" or "eat") && p.Action?.Type is not ("ride" or "shift");

    static double QuietDays(World w, PairBond pair, Agent a, Agent b)
    {
        var p = pair.Partnership;
        var since = Math.Max(pair.PartnersSince ?? pair.RomanceSince, p?.LastDate ?? 0);
        var patience = Disposition.Has(a, "romantic") || Disposition.Has(b, "romantic") ? 10 :
            Disposition.Has(a, "loner") || Disposition.Has(b, "loner") ? 19 : 14;
        return (Life.Now(w) - since) / 1440 - patience - Math.Floor(Life.Hash(w, pair.A, pair.B + ":waiting") * 6);
    }

    static Memory? Wound(World w, Agent me, Agent them, Partnership p)
    {
        var since = Math.Max(p.LastIssue ?? 0, Life.Now(w) - 7 * 1440);
        return me.Memory.LastOrDefault(m => m.About == them.Id && (m.Heard == null || m.Kind == "betrayed_secret") &&
            Life.Settles(m) && m.Day * 1440 + m.Minute > since && m.Participants is not { Count: > 2 } && m.Slant < -0.4 &&
            m.Kind != null && Stories.TryGetValue(m.Kind, out var story) && story.Rift);
    }

    // A third person can admit a real attraction. Only the person present learns
    // about it; their partner hears it later, face to face, not across the street.
    static void Confession(World w, Agent me, Agent partner, Partnership p)
    {
        if (!Available(me) || SocialModel.GroupOf(w, me.Id) != null) return;
        foreach (var third in w.Agents)
        {
            if (third == me || third == partner || !Independent(third) || !Available(third) ||
                !Sight.Between(me, third, 3) || !LifeStages.RomanceFits(w, third, me) ||
                Life.PartnerOf(w, third.Id) != null || NeedsSpace(w, me, third) || ReservedHour(w, third)) continue;
            var feelings = SocialModel.Feelings(w, third.Id, me.Id);
            if (feelings.Friendship < 28 || feelings.Attraction < 34 || Spark(w, me.Id, third.Id) < 0.68) continue;
            if (Works.Did(w, Key(me, third, "confession"), 35)) continue;
            p.Admirer = third.Id;
            p.Approached = me.Id;
            p.ConfidedAt = Life.Now(w);
            Works.Note(w, Key(me, third, "confession"));
            var line = $"{Life.First(third)} admitted having feelings for {Life.First(me)}, who is with {Life.First(partner)}";
            var memory = Life.Remember(w, me, "admission", line, third.Id, -0.25, 69);
            Life.Remember(w, third, "admission", line, me.Id, 0.25, 56);
            p.AdmissionId = memory.Id;
            var confession = ReactionHistory.Record(w, third, me, "triangle", 1, line);
            if (confession != null)
            {
                confession.ResultId = memory.Id;
                confession.RuleInputs = FormattableString.Invariant($"friendship {feelings.Friendship:F1} >=28, attraction {feelings.Attraction:F1} >=34, spark {Spark(w, me.Id, third.Id):F3} >=0.68, within 3m");
                confession.ReasonKind = "bond";
                confession.Note = $"{Life.First(third)} was falling for {Life.First(me)} and finally said so.";
                confession.Background = BondLedger.Background(w, BondLedger.Current(w, feelings, 1),
                    c => c.Friendship + c.Attraction, "What brought them closer");
            }
            if (feelings.Contributions != null)
            {
                var pivotal = BondLedger.Select(BondLedger.Current(w, feelings, 1).Where(c => c.Friendship > 0 || c.Attraction > 0),
                    set => BondLedger.Without(feelings, set) is { Friendship: < 28 } or { Attraction: < 34 });
                BondLedger.Attach(w, confession, pivotal, pivotal == null ? confession?.Note ?? "" :
                    BondLedger.Without(feelings, pivotal).Attraction < 34 ? "Their attraction has grown." : "Their friendship has grown.");
            }
            Moments.Start(w, third, me, "triangle");
            Life.AddMoodlet(w, me, "torn", $"How do I tell {Life.First(partner)}?", -5, "tense", 360);
            return;
        }
    }

    internal static void RelationshipsTick(World w)
    {
        if (!Rhythm.On(w) || w.Life == null || (int)w.Clock.Minute % 5 != 0 || w.Clock.Minute is < 410 or > 1320) return;
        var now = Life.Now(w);
        foreach (var pair in w.Life.Bonds.ToArray())
        {
            if (pair.Romance is not ("dating" or "partners" or "living") || pair.MeetingId != null) continue;
            var a = w.Agents.FirstOrDefault(x => x.Id == pair.A);
            var b = w.Agents.FirstOrDefault(x => x.Id == pair.B);
            if (a == null || b == null || !Independent(a) || !Independent(b) ||
                !LifeStages.RomanceFits(w, a, b) || ReservedHour(w, a) || ReservedHour(w, b)) continue;
            var since = pair.PartnersSince ?? pair.RomanceSince;
            if (now - since < 4 * 1440) continue;
            var p = pair.Partnership ??= new();
            var near = Sight.Between(a, b, 3) && Available(a) && Available(b);
            if (p.Hurt != null)
            {
                if (near && now - p.LastIssue >= 1440 && !NeedsSpace(w, a, b) &&
                    (p.SecondChanceAt == null || now - p.SecondChanceAt >= RepairMinutes || p.RepairId != null))
                    Resolve(w, pair, p, p.Hurt == a.Id ? a : b, p.Hurt == a.Id ? b : a);
                continue;
            }
            if (now - p.LastIssue < 21 * 1440 || Works.Did(w, "lane:rift", 5)) continue;
            if (p.Admirer == null && !Works.Did(w, "lane:triangle", 6))
            {
                Confession(w, a, b, p);
                if (p.Admirer == null) Confession(w, b, a, p);
                if (p.Admirer != null) Works.Note(w, "lane:triangle");
            }
            if (!near || now - p.ConfidedAt < 10) continue;
            if (p.Admirer != null && w.Agents.FirstOrDefault(x => x.Id == p.Admirer) is { } admirer)
            {
                var other = a.Id == p.Approached ? a : b;
                var me = a == other ? b : a;
                var hurt = Life.Remember(w, me, "jealous", $"{Life.First(other)} told me that {Life.First(admirer)} has feelings for {Life.First(other)}", other.Id,
                    Disposition.Has(me, "jealous") ? -0.9 : -0.55, 78);
                var admission = other.Memory.FirstOrDefault(m => m.Id != null && m.Id == p.AdmissionId);
                var jealousy = ReactionHistory.Record(w, me, other, "jealous", line: hurt.Text, trigger: admission, holder: other);
                if (jealousy != null) jealousy.ResultId = hurt.Id;
                p.AdmissionId = null;
                SocialModel.NudgeFrom(w, me.Id, admirer.Id, hurt, ("resentment", 12));
                p.Admirer = p.Approached = null;
                OpenRift(w, pair, p, me, other, hurt, $"{Life.First(admirer)} admitted their feelings for {Life.First(other)}");
                continue;
            }
            var first = Wound(w, a, b, p);
            var second = Wound(w, b, a, p);
            if (first != null || second != null)
            {
                var hurt = first ?? second!;
                var me = first != null ? a : b;
                var other = me == a ? b : a;
                var why = hurt.Kind switch
                {
                    "broken_promise" => $"{Life.First(other)} broke a promise",
                    "betrayed_secret" => "a confidence was betrayed",
                    "caught_lie" => "a lie came out",
                    "missed_meeting" => $"{Life.First(me)} was left waiting",
                    _ => "a row still stung"
                };
                OpenRift(w, pair, p, me, other, hurt, why);
            }
            else if (QuietDays(w, pair, a, b) >= 0)
            {
                var me = Disposition.Has(b, "romantic") || b.Needs.Social < a.Needs.Social ? b : a;
                var other = me == a ? b : a;
                var days = (int)((now - Math.Max(since, p.LastDate ?? 0)) / 1440);
                var hurt = Life.Remember(w, me, "neglected", $"No date with {Life.First(other)} for {days} days", other.Id, -0.6, 75);
                OpenRift(w, pair, p, me, other, hurt, $"they hadn't made time for a date in {days} days");
            }
        }
    }

    static void OpenRift(World w, PairBond pair, Partnership p, Agent me, Agent other, Memory hurt, string why)
    {
        var now = Life.Now(w);
        p.SecondChanceAt = null;
        p.RepairId = null;
        p.OpenHurt = (Memory)hurt.ShallowCopy();
        (p.Hurt, p.LastIssue, p.ReasonId) = (me.Id, now, hurt.Id);
        pair.SpaceUntil = now + (Disposition.Has(me, "grudge-holder") ? 3 : 1) * 1440;
        Works.Note(w, "lane:rift");
        var line = $"{Life.First(me)} asked {Life.First(other)} for space because {why}";
        var record = ReactionHistory.Record(w, me, other, "rift", line: line, trigger: hurt);
        if (record != null) record.RuleInputs = FormattableString.Invariant($"trigger {hurt.Kind}, day {hurt.Day}, weight {hurt.Weight:F1}, slant {hurt.Slant:F2}, {why}");
        SocialModel.NudgeFrom(w, me.Id, other.Id, hurt, ("trust", -18), ("closeness", -18), ("resentment", 21));
        var space = Life.Remember(w, other, "rift", line, me.Id, -0.5, 70);
        SocialModel.NudgeFrom(w, other.Id, me.Id, space, ("closeness", -11), ("resentment", 8));
        Life.AddMoodlet(w, me, "rift", hurt.Text, -8, hurt.Kind == "jealous" ? "angry" : "sad", 720);
        Life.AddMoodlet(w, other, "rift", $"{Life.First(me)} needs space", -6, "sad", 720);
        Life.Tell(w, line, new() { me.Id, other.Id }, true, "rift", 78, line, record?.EventSource);
        Moments.Start(w, me, other, "rift");
    }

    static void Resolve(World w, PairBond pair, Partnership p, Agent me, Agent other)
    {
        var hurt = me.Memory.FirstOrDefault(m => m.Id == p.ReasonId) ?? p.OpenHurt;
        var row = SocialModel.Feelings(w, me.Id, other.Id);
        var second = p.SecondChanceAt != null;
        var draw = Life.Hash(w, me.Id, (second ? "second-chance:" : "try-again:") + other.Id, p.Repairs);
        var trait = Disposition.Has(me, "forgiving") ? 0.3 : Disposition.Has(me, "grudge-holder") ? -0.2 : 0;
        double Chance(DirectedFeelings f, bool repaired, bool withTrait = true, bool withHistory = true, bool withHurt = true) =>
            Math.Clamp((f.Trust + f.Closeness - (withHurt ? f.Resentment : 0)) / 240 +
                (withTrait ? trait : 0) + (repaired ? 0.3 : 0) - (withHistory ? p.Repairs * 0.20 : 0), 0.12, 0.92);
        bool Willing(DirectedFeelings f, bool fixedHurt) => draw < Chance(f, fixedHurt);
        var repaired = hurt?.Repaired == true || p.RepairId != null;
        var willing = Willing(row, repaired);
        var closed = second && (hurt == null || repaired || p.RepairId != null);
        if (!willing && !second && StrongBond(row))
        {
            if (!repaired && hurt != null)
            {
                ExtendRift(w, p, me, other, hurt);
                return;
            }
            closed = true;
        }
        willing |= closed;
        var repair = closed && p.RepairId != null ? me.Memory.Find(m => m.Id == p.RepairId &&
            m.About == other.Id && m.Repaired != true && m.Slant > 0) : null;
        var record = ReactionHistory.Record(w, me, other, willing ? "reconcile" : "breakup", willing ? 1 : -1, trigger: repair);
        if (record != null)
        {
            record.RuleInputs = FormattableString.Invariant($"{(second ? "second conversation, " : "")}trust {row.Trust:F1}, closeness {row.Closeness:F1}, resentment {row.Resentment:F1}, trait {trait:F2}, repaired {repaired}, prior repairs {p.Repairs}, draw {draw:F4} vs {Chance(row, repaired):F4}");
            var score = row.Trust + row.Closeness - row.Resentment;
            record.ReasonKind = "bond";
            if (closed)
            {
                record.Note = repaired || p.RepairId != null ? "They made amends." : "The old hurt no longer stood between them.";
                record.ReasonKind = "rule";
            }
            else if (willing && repaired && !Willing(row, false))
            {
                record.Note = "Making amends helped them try again.";
                record.ReasonKind = "rule";
            }
            else if (willing && trait > 0 && draw >= Chance(row, repaired, withTrait: false))
            {
                record.Note = $"{Life.First(me)} finds it easy to forgive.";
                record.ReasonKind = "trait";
            }
            else if (!willing && trait < 0 && draw < Chance(row, repaired, withTrait: false))
            {
                record.Note = $"{Life.First(me)} has a hard time letting go of a grudge.";
                record.ReasonKind = "trait";
            }
            else if (!willing && draw < Chance(row, repaired, withHistory: false))
            {
                record.Note = "They had tried to mend things before.";
                record.ReasonKind = "rule";
            }
            else if (willing && draw >= 0.12 && score / 240 > 0.12) record.Note = "Trust and closeness still outweighed the hurt.";
            else if (!willing && draw < Chance(row, repaired, withHurt: false))
                record.Note = "There was still too much resentment to try again.";
            else if (!willing && draw < 0.92 && score / 240 <= 0.12 && Chance(row, repaired) == 0.12)
                record.Note = "There was too little trust and closeness to make up for the hurt.";
            else
            {
                // A draw can go against even a very strong bond. Report the
                // choice honestly and do not count it as an explanation.
                record.Note = willing ? $"{Life.First(me)} chose to give it another try." :
                    $"{Life.First(me)} decided to end the relationship after some time apart.";
                record.ReasonKind = "nothing";
            }
            if (!repaired && hurt?.About == other.Id)
                record.Background = FormattableString.Invariant($"What still hurt\n{Life.First(me)} · Day {hurt.Day:0} · {ReactionThread.Account(Life.First(me), hurt.Text)}");
            if (!closed && row.Contributions != null)
                BondLedger.Attach(w, record, BondLedger.Select(BondLedger.Current(w, row, willing ? 1 : -1).Where(c =>
                    (c.Trust + c.Closeness - c.Resentment) * (willing ? 1 : -1) > 0),
                    set => Willing(BondLedger.Without(row, set),
                        repaired && !set.Any(c => c.Chain[0].Id == p.RepairId)) != willing), record.Note);
        }
        if (!willing)
        {
            Life.Breakup(w, me, other, hurt, decision: record);
            return;
        }
        var reason = hurt?.Kind == "jealous" ? "talking honestly about the other person" :
            hurt?.Kind == "neglected" ? "agreeing to make time for a date" : "talking through what went wrong";
        var line = $"{Life.First(me)} and {Life.First(other)} tried again after {reason}";
        if (record != null) record.Line = line;
        if (hurt != null) hurt.Repaired = true;
        foreach (var (one, two) in new[] { (me, other), (other, me) })
        {
            var memory = Life.Remember(w, one, "reconcile", line, two.Id, 0.7, 72);
            SocialModel.NudgeFrom(w, one.Id, two.Id, memory, ("trust", 10), ("closeness", 12), ("resentment", -18));
            Life.AddMoodlet(w, one, "trying", $"A fresh start with {Life.First(two)}", 7, "happy", 720);
        }
        p.SecondChanceAt = null;
        p.OpenHurt = null;
        p.Hurt = p.ReasonId = p.RepairId = null;
        p.LastIssue = Life.Now(w);
        p.Repairs++;
        if (pair.MeetingId == null && MeetingDay(w, me, other, "plan_date") is double day)
        {
            var meeting = Happenings.HostGathering(w, me.Id, "plan_date", $"{Life.First(me)} and {Life.First(other)}'s date",
                day, 1080, 1260, "cinder-green", new[] { other.Id });
            pair.MeetingId = meeting?.Id;
        }
        Moments.Start(w, me, other, "reconcile");
        Life.Tell(w, line, new() { me.Id, other.Id }, true, "reconcile", 80, line, record?.EventSource);
    }
}
