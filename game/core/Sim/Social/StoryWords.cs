using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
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
                familiar ? "Six tomorrow. Bring that blanket I like." : "Tomorrow at six. It's a date."),
            "propose" => (frank ? "I've made my mind up. Will you marry me?" : "I want all the ordinary Tuesdays with you. Marry me?",
                familiar ? "Yes. I was going to ask you!" : "Yes! Here, let me hold that hand."),
            "wedding" => (careful ? "Could we say our vows out in the open?" : "Let's ask the whole lane to our wedding.",
                eager ? "I'll tell everyone! Tomorrow at six." : "Tomorrow, six on the Green. I'll be there."),
            "favour" => (careful ? "Could you spare a hand with the washing?" : "I'll dry if you wash. Deal?",
                eager ? "Pass the apron. You sit down." : familiar ? "You owe me a cup of tea." : "All right. Where's the cloth?"),
            "tell_secret" => (careful ? "I nearly left the lane last spring. Don't tell." : "I packed my bags once. Nobody knows.",
                familiar ? "Is that why you gave me the key?" : "That stays between us."),
            "keep_secret" => (frank ? "I told them it's none of their business." : "Your bags, last spring… I haven't told a soul.",
                familiar ? "I knew I picked the right person." : "Thank you. I can breathe again."),
            "betray_secret" => (familiar ? $"Remember that suitcase? {name} nearly left us." : $"Don't let on, but {name} nearly left last spring.", Disposition.Has(b, "gossip")
                ? "That explains the suitcase!" : "Were you meant to tell me that?"),
            "lie" => (frank ? "First prize. Beat the lot of them." : "They picked my entry! First prize!",
                eager ? "Did they give you a ribbon?" : familiar ? "And you didn't even tell me you'd entered!" : "I'll look for your name on the board."),
            "challenge_lie" => (frank ? "No prize. I read the list." : "I checked twice. Your name wasn't there.",
                familiar ? "I wanted you to be proud of me." : "I made it up. Sorry."),
            "insult" => (frank ? "You could bore the paint off a door." : "Do you ever let anyone else finish a sentence?",
                Disposition.Has(b, "hot-headed") ? "Say that again. Go on." : familiar ? "From you, that hurts." : "That was uncalled for."),
            "apology_for" => ($"I'm sorry about {Reasons[parts[1]]}. {(frank ? "I was wrong." : "Can we try again?")}",
                Disposition.Has(b, "grudge-holder") ? "I heard you. Give me time." : familiar ? "I missed you, you fool." : "Thanks for saying it."),
            "warn" => (careful ? $"I'd think twice before trusting {name}." : $"Be careful round {name}. I learnt the hard way.",
                familiar ? "I trust you. What happened?" : "I'll keep my eyes open."),
            "introduce" => (familiar ? $"At last, the two of you in one place! This is {name}." : $"{Life.First(b)}, meet {name}. You two should talk.",
                eager ? $"Hello, {name}! Come sit by me." : $"Good to meet you, {name}."),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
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
        "propose" => new[] { "My hands were shaking when we got engaged.", "That little word, yes. I still hear it." },
        "wedding" => new[] { "Do you think they'll all come?", "Let's walk through the vows again." },
        "married" => new[] { "Remember our vows on the Green?", "I'd marry you all over again." },
        "plan_date" or "date_kept" => new[] { "Another picnic, just us two?", "I still think of you when I cross the Green." },
        "favour" => new[] { "We made short work of those dishes.", "Those chores went quicker together." },
        "tell_secret" or "trusted_with_secret" or "kept_secret" => new[] { "That thing about last spring… just between us.", "Thanks for trusting me." },
        "introduce" => new[] { "Glad we got introduced.", "Funny how we met, isn't it?" },
        "apology_for" => new[] { "Glad we cleared the air.", "It took a bit to say sorry." },
        "warn" => new[] { "I took that warning to heart.", "Have you thought about that warning?" },
        "believed_lie" or "lie" => new[] { "About that prize…", "We never did see a ribbon." },
        _ => new[] { "That was a hard conversation.", "It still bothers me, what happened." }
    };
}
