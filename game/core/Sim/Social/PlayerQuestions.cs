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
    static bool CanHonour(World w, Agent a, Agent b, string kind)
    {
        if (a.Id == b.Id || b.Role != "player" || !Autonomy.Acts(b) || !Autonomy.Full(a)) return false;
        var pair = Life.BondOf(w, a.Id, b.Id);
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        if (pair?.Romance == "ex" || row.Friendship < 25 || pair?.Feud is "enemies" or "rivals") return false;
        if (kind == "favour") return row.Friendship >= 30 && !Works.Did(w, Key(a, b, kind)) &&
            !Betrayed(w, a, b) && !Betrayed(w, b, a);
        if (pair?.MeetingId != null) return false;
        if (kind == "invite") return MeetingDay(w, a, b, kind) != null;
        if (!LifeStages.RomanceFits(w, a, b) || Life.Taken(w, a.Id, b.Id) || Life.Taken(w, b.Id, a.Id)) return false;
        return kind switch
        {
            "fond" => pair?.Romance is null or "" or "attracted",
            "plan_date" => MeetingDay(w, a, b, kind) != null,
            _ => false
        };
    }

    static string QuestionLine(World w, Agent a, Agent me, string kind)
    {
        var familiar = SocialModel.Feelings(w, a.Id, me.Id).Closeness > 50;
        var winter = Seasons.DateOf(w).Id == "winter";
        var home = Commute.AtHome(a);
        var next = Weathers.WeatherAt(w.Seed, w.Clock.Day + 1, 1080, Seasons.SeasonDaysOf(w));
        var where = winter || next.Wet || next.Kind == "snow" ? "by the pavilion" : "on the Green";
        string[] choices = kind switch
        {
            "fond" => new[] { "I keep hoping I'll run into you. Is it the same for you?", "I like you. Could this be more than friendship?", "Can I tell you something? I'm fond of you." },
            "plan_date" => new[] { $"Tomorrow at six {where}? Just us, for a date.", $"How about a date {where} tomorrow at six?", $"Keep six tomorrow for me? A date {where}." },
            "favour" => new[] { "I could use a kind word. Will you cheer me on?", "Tell me I can do this?", "Could you give me a little encouragement?" },
            _ => new[] { $"Walk with me {where} tomorrow at six?", $"Can we catch up {where} tomorrow at six?", $"Meet {where} at six tomorrow for a stroll?" }
        };
        var voice = Disposition.Of(a).FirstOrDefault()?.Id ?? a.Id;
        var i = (int)(Life.Hash(w, a.Id + voice, kind + me.Id, w.Clock.Day) * choices.Length) % choices.Length;
        var start = kind == "invite" && home ? "Let's get out for a bit. " : familiar ? $"{Life.First(me)}! " : "";
        return $"{Life.First(a)}: “{start}{choices[i]}”";
    }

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
            if (!CanHonour(w, a, me, kind)) continue;
            life.Question = new() { From = a.Id, To = me.Id, Kind = kind, Line = QuestionLine(w, a, me, kind), Until = Life.Now(w) + 45 };
            Works.Note(w, "question:lane");
            Works.Note(w, "question:" + a.Id);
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
        if (!yes)
        {
            var words = Disposition.Has(a, "anxious") ? "Oh. I hope I didn't put you on the spot." :
                Disposition.Has(a, "playful") ? "Fair enough. Worth a try!" :
                Disposition.Has(a, "hot-headed") || Disposition.Has(a, "grudge-holder") ? "Right. I'll leave you to it." :
                "All right. Thanks for telling me.";
            Actions.Notify(w, $"{Life.First(a)}: “{words}”");
            Pair(w, a, b).SpaceUntil = Life.Now(w) + 180;
            return true;
        }
        if (!CanHonour(w, a, b, q.Kind)) return false;
        if (q.Kind == "fond")
        {
            Life.OnAccepted(w, a, b, "fond");
            return true;
        }
        var pair = Pair(w, a, b);
        if (q.Kind == "favour")
        {
            Help(w, a, b);
            Actions.Notify(w, $"{Life.First(a)}: “I needed to hear that. Thank you.”");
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
        Life.AddMoodlet(w, a, "encouragement", $"{Life.First(b)} believes in me", 4, "happy", 180);
        Record(w, a, b, "favour", $"{Life.First(b)} gave {Life.First(a)} a word of encouragement", 0.6);
    }
}
