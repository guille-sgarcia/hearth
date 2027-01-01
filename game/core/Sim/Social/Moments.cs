using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>A short exchange carried by the same speech bubbles and reactions as a chat.
/// Only the cast and the clock are saved; a reload resumes on the right speaker.</summary>
public sealed class SocialMoment : JsObject
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public string? Guest { get; set; }
    public string Kind { get; set; } = "";
    public double At { get; set; }
    public string? EventId { get; set; }
}

public static class Moments
{
    internal static void Start(World w, Agent a, Agent b, string kind, Agent? guest = null, string? eventId = null)
    {
        if (w.Life == null || w.LifeOff) return;
        var list = w.Life.Moments ??= new();
        list.RemoveAll(x => x.A == a.Id || x.B == a.Id || x.A == b.Id || x.B == b.Id);
        list.Add(new() { A = a.Id, B = b.Id, Kind = kind, Guest = guest?.Id, At = Life.Now(w), EventId = eventId });
        if (kind is "triangle" or "rift" or "reconcile" or "breakup" && Sight.Between(a, b, 3))
        {
            foreach (var p in new[] { a, b })
                if (p.Role != "player" && p.Queue is not { Count: > 0 } && Consent.Yields(p, Consent.Breaks.Wish) && p.Action is { Type: "go", Next.Type: "idle" or "talk" })
                    Actions.CancelAction(w, p);
        }
    }

    internal static bool Speaking(World w, Agent a) => a.Role != "player" &&
        w.Life?.Moments?.Any(m => m.Kind != "vows" && (a.Id == m.A || a.Id == m.B) && Life.Now(w) - m.At < 6) == true;

    internal static void Clean(World w)
    {
        if (w.Life?.Moments is not { } list) return;
        var now = Life.Now(w);
        list.RemoveAll(m => m == null || !double.IsFinite(m.At) || m.At > now || m.A == m.B ||
            m.Kind is not ("propose" or "breakup" or "vows" or "rift" or "reconcile" or "triangle") ||
            now - m.At >= (m.Kind == "vows" ? 14 : 6) ||
            !w.Agents.Any(a => a.Id == m.A) || !w.Agents.Any(b => b.Id == m.B));
        if (list.Count == 0) w.Life.Moments = null;
    }

    internal static bool ExchangingVows(World w, TownEvent item, Agent a, Agent b, List<Agent> guests)
    {
        var moment = w.Life?.Moments?.FirstOrDefault(m => m.EventId == item.Id);
        if (moment == null)
        {
            var guest = guests.OrderByDescending(g => Math.Abs(SocialModel.Feelings(w, g.Id, a.Id).Friendship - 30) +
                (Disposition.Has(g, "playful") || Disposition.Has(g, "family-minded") ? 15 : 0)).First();
            Start(w, a, b, "vows", guest, item.Id);
            ReactionHistory.Record(w, a, b, "ceremony", line: $"{Life.First(a)} and {Life.First(b)} gathered for their vows at {item.Place}");
            foreach (var p in guests.Append(a).Append(b))
            {
                if (p.Action is { Type: "linger" } stay) stay.Remaining = Math.Max(32, stay.Remaining ?? 0);
                p.Yaw = Math.Atan2(item.X - p.X, item.Z - p.Z);
            }
            return true;
        }
        return Life.Now(w) - moment.At < 6;
    }

    static string Vow(Agent p, Agent other)
    {
        var name = Life.First(other);
        return Disposition.Of(p).FirstOrDefault()?.Id switch
        {
            "bookish" => $"{name}, let's grow old reading side by side.",
            "loner" or "anxious" => $"{name}, you're the one I can be quiet with.",
            "generous" or "family-minded" => $"There'll always be a place beside me, {name}.",
            "grudge-holder" or "jealous" => $"{name}, I'll ask before I jump to conclusions.",
            "playful" => $"{name}, I promise to make you laugh, even on Mondays.",
            _ => $"{name}, I choose you. Today and every day."
        };
    }

    static (Agent Speaker, Agent Other, string Line, string Gesture) Beat(World w, SocialMoment m, int i, Agent a, Agent b)
    {
        var guest = w.Agents.FirstOrDefault(g => g.Id == m.Guest);
        if (m.Kind == "vows")
        {
            if (i == 0) return (a, b, "Come a little closer, everyone.", "wave");
            if (i == 1) return (a, b, Vow(a, b), "smile");
            if (i == 2) return (b, a, Vow(b, a), "smile");
            if (i == 3 && guest != null)
            {
                if (SocialModel.Feelings(w, guest.Id, a.Id).Resentment >= 40)
                    return (guest, a, "I didn't think you'd go through with it.", "stare");
                if (Disposition.Has(guest, "family-minded")) return (guest, a, "Oh, look at you both. I'm going to cry.", "smile");
                if (Disposition.Has(guest, "playful")) return (guest, b, "Can we start dancing yet?", "wave");
                return (guest, a, $"Here's to {Life.First(a)} and {Life.First(b)}!", "wave");
            }
            return i switch
            {
                4 => (b, a, "We did it.", "smile"),
                5 => (a, b, "Stay and celebrate with us!", "wave"),
                _ => (b, a, "Save me the first dance.", "smile")
            };
        }
        var reason = Life.BondOf(w, a.Id, b.Id)?.Partnership?.ReasonId;
        var hurt = reason == null ? null : a.Memory.Find(x => x.Id == reason && x.About == b.Id && x.Repaired != true);
        var opening = hurt?.Kind switch
        {
            "jealous" when hurt.Text.Contains(" told me ", StringComparison.Ordinal) => "I can't stop thinking about what you told me.",
            "jealous" when hurt.Heard == null => "I can't get what I saw out of my head.",
            "insult" or "argument" => "I'm still hurt by what you said.",
            "neglected" => "When did we last make time for each other?",
            "broken_promise" => "I waited. You didn't come.",
            _ => "I miss how we used to be."
        };
        var lines = m.Kind switch
        {
            "propose" => ("There's something I've been wanting to ask.", SocialStories.Words(w, a, b, "propose").Ask, "Yes. Yes! Come here."),
            "breakup" => ("We need to talk.", "I can't keep doing this. I want to part.", "That hurts. I hear you."),
            "triangle" => ("I know you're with someone.", "I still have feelings for you.", "I need to be honest with them."),
            "rift" => (opening, "I need some time apart.", "All right. I'll give you room."),
            _ => ("Can we try again?", "I want to hear your side.", "Then let's make time for each other.")
        };
        return i == 2 ? (b, a, lines.Item3, m.Kind is "rift" or "breakup" ? "hurt" : "smile") :
            (a, b, i == 0 ? lines.Item1 : lines.Item2, m.Kind is "rift" or "breakup" ? "away" : "stare");
    }

    public static TalkView? View(World w, Agent speaker)
    {
        if (w.Life?.Moments is not { } list) return null;
        foreach (var m in list)
        {
            if (speaker.Id != m.A && speaker.Id != m.B && speaker.Id != m.Guest) continue;
            var index = (int)Math.Floor((Life.Now(w) - m.At) / 2);
            if (index < 0 || index >= (m.Kind == "vows" ? 7 : 3)) continue;
            var a = w.Agents.FirstOrDefault(p => p.Id == m.A);
            var b = w.Agents.FirstOrDefault(p => p.Id == m.B);
            if (a == null || b == null || Sight.Gap(a, b) > 10) continue;
            var beat = Beat(w, m, index, a, b);
            if (beat.Speaker == speaker && Sight.Gap(beat.Speaker, beat.Other) < 10)
                return new TalkView("deep", m.Kind switch
                {
                    "vows" => index < 3 ? "Wedding vows" : "Wedding party",
                    "propose" => "A proposal", "breakup" => "Parting ways", "rift" => "Time apart",
                    "reconcile" => "Making up", _ => "A confession"
                }, beat.Line, "", true, m.At + index * 2);
            return null;
        }
        return null;
    }

    internal static void Tick(World w)
    {
        Clean(w);
        if (w.Life?.Moments is not { } list) return;
        foreach (var m in list)
        {
            var i = (int)((Life.Now(w) - m.At) / 2);
            var a = w.Agents.First(p => p.Id == m.A);
            var b = w.Agents.First(p => p.Id == m.B);
            if (Sight.Gap(a, b) > 10) continue;
            var (speaker, other, _, gesture) = Beat(w, m, i, a, b);
            if (speaker.Life == null || !Sight.Between(speaker, other, 10)) continue;
            if (speaker.Action?.Type is "linger" or "talk" or null)
                speaker.Yaw = Math.Atan2(other.X - speaker.X, other.Z - speaker.Z);
            if (Autonomy.Acts(speaker)) speaker.Life.React = new Reaction(gesture, other.Id, m.At + 2 * i);
            if (m.Kind == "vows" && i == 3 && speaker.Id == m.Guest &&
                !Works.Did(w, "toast:" + m.EventId))
            {
                Works.Note(w, "toast:" + m.EventId);
                var kind = gesture == "stare" ? "offended" : "kind";
                Life.Remember(w, b, kind, gesture == "stare" ? $"{Life.First(speaker)} doubted our vows" :
                    $"{Life.First(speaker)} spoke at our wedding", speaker.Id, gesture == "stare" ? -0.5 : 0.7, 58);
            }
        }
    }
}
