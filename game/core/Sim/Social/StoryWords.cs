using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    static (string Ask, string Reply, string Leak, string Heard) Confidence(World w, Agent owner)
    {
        var name = Life.First(owner);
        return ((int)(Life.Hash(w, owner.Id, "confidence") * 4)) switch
        {
            0 => ("I still get lost on the way home. Don't laugh.", "We can walk back together.",
                $"{name} still gets lost on the way home.", "Is that why they always walk with you?"),
            1 => ("I write at night. Nobody's read a word of it.", "I'd love to, if you ever want me to.",
                $"{name} stays up writing in secret.", "I'd love to know what they write."),
            2 => ("I hated it here at first. I couldn't tell anyone.", "I wish you'd told me then.",
                $"{name} used to hate living here.", "They seemed so happy."),
            _ => ("I nearly left the lane last spring. Don't tell.", "So that's why you went quiet in spring.",
                $"{name} nearly left the lane last spring.", name == "Mira" ? "Mira? Leaving? She never said." : $"{name}? Leaving? They never said.")
        };
    }

    static (string Claim, string Ask, string Reply, string Challenge) Fib(World w, Agent a, Agent b) =>
        ((int)(Life.Hash(w, a.Id, "fib:" + b.Id) * 3)) switch
        {
            0 => ("cooking supper", "I cooked supper all by myself.", "Save me some next time?", "Did you really cook that supper?"),
            1 => ("writing a story", "I finished my story last night.", "Will you read it to me?", "Is that story really finished?"),
            _ => ("going to the market", "I was at the market all morning.", "Did you see anyone I know?", "You weren't really at the market, were you?")
        };

    internal static (string Ask, string Reply) Words(World w, Agent a, Agent b, string id)
    {
        var parts = id.Split(':', 2);
        var name = parts.Length == 2 ? Life.NameOf(w, parts[1]) : "";
        var close = SocialModel.Feelings(w, b.Id, a.Id).Closeness >= 55;
        var familiar = close && Life.Hash(w, a.Id, id, w.Clock.Day) > 0.35;
        var eager = Disposition.Has(b, "playful") || Disposition.Has(b, "generous");
        var frank = Disposition.Has(a, "hot-headed") || Disposition.Has(a, "ambitious");
        var careful = Disposition.Has(a, "anxious") || Disposition.Has(a, "loner");
        return parts[0] switch
        {
            "plan_date" => (careful ? "Just us, by the pavilion?" : "Meet me on the Green? I'll bring a picnic.",
                familiar ? "Six tomorrow. Just us." : "Tomorrow at six. It's a date."),
            "propose" => (frank ? "I've made my mind up. Will you marry me?" : "I want all the ordinary Tuesdays with you. Marry me?",
                familiar ? "Yes. I was going to ask you!" : "Yes. Yes! Come here."),
            "wedding" => (careful ? "Could we say our vows out in the open?" : "Let's ask the whole lane to our wedding.",
                eager ? "I'll tell everyone! Six on the Green." : "Six on the Green. I'll be there."),
            "favour" => (careful ? "Could you spare a hand with the washing?" : "I'll dry if you wash. Deal?",
                eager ? "You sit down. I'll do both." : familiar ? "Your turn next time." : "All right. I'll help."),
            "tell_secret" => (Confidence(w, a).Ask, familiar ? Confidence(w, a).Reply : "That stays between us."),
            "keep_secret" => (frank ? "I told them it's none of their business." : "What you told me… I haven't told a soul.",
                familiar ? "I knew I picked the right person." : "Thank you. I can breathe again."),
            "betray_secret" => ConfidenceLeaked(w, parts[1], b),
            "lie" => (Fib(w, a, b).Ask, Fib(w, a, b).Reply),
            "challenge_lie" => (Fib(w, b, a).Challenge,
                familiar ? "I wanted you to be proud of me." : "I made it up. Sorry."),
            "insult" => (frank ? "You could bore the paint off a door." : "Do you ever let anyone else finish a sentence?",
                Disposition.Has(b, "hot-headed") ? "Say that again. Go on." : familiar ? "From you, that hurts." : "That was uncalled for."),
            "apology_for" => (parts[1] == "broken_promise" ? "I said I'd come, and I didn't. I'm sorry." :
                $"I'm sorry about {Reasons[parts[1]]}. {(frank ? "I was wrong." : "Can we try again?")}",
                Disposition.Has(b, "grudge-holder") ? "I heard you. Give me time." : familiar ? "I missed you, you fool." : "Thanks for saying it."),
            "warn" => (careful ? $"I'd think twice before trusting {name}." : $"Be careful round {name}. I learnt the hard way.",
                familiar ? "I trust you. What happened?" : "I'll keep my eyes open."),
            "introduce" => (familiar ? $"At last, the two of you in one place! This is {name}." : $"{Life.First(b)}, meet {name}. You two should talk.",
                eager ? $"Hello, {name}! Come sit by me." : $"Good to meet you, {name}."),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
    }

    static (string, string) ConfidenceLeaked(World w, string owner, Agent listener)
    {
        var story = Confidence(w, w.Agents.First(p => p.Id == owner));
        return (story.Leak, Disposition.Has(listener, "gossip") ? story.Heard : "Were you meant to tell me that?");
    }

    internal static void Speak(World w, Agent a, Agent b, string id, string reply)
    {
        if (SocialModel.SharedGroup(w, a.Id, b.Id) is not { } group) return;
        var chat = group.Chat ??= new ChatState();
        chat.SpeakerId = a.Id;
        chat.ToId = b.Id;
        chat.Line = Words(w, a, b, id).Ask;
        chat.Topic = id is "plan_date" or "propose" or "wedding" ? "flirt" : "deep";
        chat.At = Life.Now(w);
        chat.Next = chat.At + Chatter.BEAT_MINUTES;
        chat.Beats++;
        chat.Reactions = new() { new() { Id = b.Id, Kind = id == "insult" ? "offends" : "lands",
            Say = reply[(reply.IndexOf('“') + 1)..].TrimEnd('”') } };
    }

    internal static string[] Recall(string? kind) => kind switch
    {
        "propose" => new[] { "My hands were shaking when we got engaged.", "You said yes before I'd finished asking." },
        "wedding" => new[] { "Do you think they'll all come?", "Let's walk through the vows again." },
        "married" => new[] { "Remember our vows on the Green?", "I'd marry you all over again." },
        "plan_date" or "date_kept" => new[] { "Another picnic, just us two?", "I still think of you when I cross the Green." },
        "favour" => new[] { "We made short work of those dishes.", "Those chores went quicker together." },
        "tell_secret" or "trusted_with_secret" or "kept_secret" => new[] { "That thing we talked about… just between us.", "Thanks for trusting me." },
        "introduce" => new[] { "Glad we got introduced.", "Funny how we met, isn't it?" },
        "apology_for" => new[] { "Glad we cleared the air.", "It took a bit to say sorry." },
        "warn" => new[] { "I took that warning to heart.", "Have you thought about that warning?" },
        "believed_lie" or "lie" => new[] { "About that story the other day…", "I should have said something sooner." },
        _ => new[] { "That was a hard conversation.", "It still bothers me, what happened." }
    };
}
