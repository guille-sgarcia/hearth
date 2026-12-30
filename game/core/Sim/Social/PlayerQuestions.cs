using System;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public sealed class PlayerQuestion : JsObject
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Line { get; set; } = "";
    public double Until { get; set; }
}

public sealed record QuestionView(string From, string To, string Kind, string Line, double Until);

public static partial class SocialStories
{
    public static QuestionView? Pending(World w) => w.Life?.Question is { } q && q.Until > Life.Now(w) &&
        w.Agents.Any(p => p.Id == q.To && p.Role == "player") ? new(q.From, q.To, q.Kind, q.Line, q.Until) : null;

    internal static void CleanQuestion(World w)
    {
        if (w.Life?.Question is not { } q) return;
        if (q.Kind is not ("invite" or "fond" or "favour" or "plan_date") || !double.IsFinite(q.Until) ||
            q.Until > Life.Now(w) + 45 || string.IsNullOrEmpty(q.Line) ||
            q.From == q.To || !w.Agents.Any(p => p.Id == q.From) || !w.Agents.Any(p => p.Id == q.To)) w.Life.Question = null;
    }

    internal static void Questions(World w)
    {
        if (w.Life is not { } life) return;
        if (life.Question is { } pending)
        {
            if (Pending(w) == null || !w.Agents.Any(p => p.Id == pending.From)) life.Question = null;
            return;
        }
        if (w.Clock.Minute is < 480 or > 1230 || (int)w.Clock.Minute % 5 != 0 || Works.Did(w, "question:lane", 2)) return;
        var me = w.Agents.FirstOrDefault(p => p.Role == "player");
        if (me == null || !Autonomy.Acts(me) || SocialModel.PostureOf(me) is "sleep" or "wash" or "work" ||
            ReservedHour(w, me)) return;
        foreach (var a in w.Agents)
        {
            if (a == me || !Autonomy.Full(a) || a.Life == null || !Sight.Between(a, me, 3) || NeedsSpace(w, a, me) ||
                SocialModel.PostureOf(a) is "sleep" or "wash" or "work" || ReservedHour(w, a) ||
                Works.Did(w, "question:" + a.Id, 5)) continue;
            var row = SocialModel.Feelings(w, a.Id, me.Id);
            var close = row.Friendship >= 30;
            var romance = close && LifeStages.RomanceFits(w, a, me) && !Life.Taken(w, a.Id, me.Id) && !Life.Taken(w, me.Id, a.Id);
            var pair = Life.BondOf(w, me.Id, a.Id);
            var kind = romance && pair?.MeetingId == null && (pair?.Romance is "flirting" or "dating" or "partners" or "living" || row.Attraction >= 48)
                ? "plan_date" : romance && (row.Attraction >= 32 || Disposition.Has(a, "romantic")) ? "fond"
                : close && (a.Needs.Purpose < 60 || Life.Hash(w, a.Id, "chores", w.Clock.Day) < 0.5) ? "favour" : "invite";
            if (kind is "invite" or "plan_date" && MeetingDay(w, a, me, kind) == null) continue;
            var line = kind switch
            {
                "invite" => "Fancy a walk on the Green tomorrow at six?",
                "fond" => "I like you. Would you like to be more than friends?",
                "plan_date" => "Meet me on the Green tomorrow at six? Just us, for a date.",
                _ => "Can you give me a hand with the washing?"
            };
            life.Question = new() { From = a.Id, To = me.Id, Kind = kind, Line = $"{Life.First(a)}: “{line}”", Until = Life.Now(w) + 45 };
            Works.Note(w, "question:lane");
            Works.Note(w, "question:" + a.Id);
            Actions.Notify(w, life.Question.Line);
            return;
        }
    }

    // The deadline identifies this exact prompt; a stale click must never answer its successor.
    public static bool Reply(World w, double until, bool yes)
    {
        if (Pending(w) is not { } q || q.Until != until) return false;
        w.Life!.Question = null;
        var a = w.Agents.FirstOrDefault(p => p.Id == q.From);
        var b = w.Agents.FirstOrDefault(p => p.Id == q.To);
        if (a == null || b == null) return false;
        if (!yes) return true;
        if (q.Kind is "fond" or "plan_date" && (!LifeStages.RomanceFits(w, a, b) || Life.Taken(w, a.Id, b.Id) || Life.Taken(w, b.Id, a.Id))) return false;
        if (q.Kind == "fond")
        {
            Life.OnAccepted(w, a, b, "fond");
            return true;
        }
        var pair = Pair(w, a, b);
        if (q.Kind == "favour")
        {
            if (Works.Did(w, Key(a, b, q.Kind)) || Betrayed(w, a, b) || Betrayed(w, b, a)) return false;
            Help(w, a, b);
            Works.Note(w, Key(a, b, q.Kind));
            return true;
        }
        if (MeetingDay(w, a, b, q.Kind) is not double day || pair.MeetingId != null) return false;
        var title = $"{Life.First(a)} and {Life.First(b)}'s {(q.Kind == "invite" ? "walk" : "date")}";
        var item = Happenings.HostGathering(w, a.Id, q.Kind, title, day, 1080, 1260, "cinder-green", new[] { b.Id });
        if (item == null) return false;
        pair.MeetingId = item.Id;
        Record(w, a, b, q.Kind, FormattableString.Invariant($"{title} was set for day {day:0} at six on the Green"), 0.6);
        return true;
    }

    static void Help(World w, Agent a, Agent b)
    {
        a.Needs.Purpose = Needs.ClampNeed(a.Needs.Purpose + 15);
        b.Needs.Energy = Needs.ClampNeed(b.Needs.Energy - 4);
        Record(w, a, b, "favour", $"{Life.First(b)} helped {Life.First(a)} with chores", 0.6);
    }
}
