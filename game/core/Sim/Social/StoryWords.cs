using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    internal static bool PrivateMemory(Memory m) => (m.Told ?? m.Kind) is "plan_date" or "date_kept" or "invite" or "walk_kept"
        && m.Participants is not { Count: > 2 };

    internal static (string Line, string Key)? EventWords(World w, Agent speaker, Agent listener, TopicOption topic, double salt)
    {
        var item = Happenings.EventById(w, topic.About) ?? Topics.EventToTalkAbout(w);
        if (item == null) return null;
        var on = item.State == "on";
        string[] lines;
        if (Happenings.Private(item)) lines = new[] { "Shall we take a walk?", "Have you got plans later?" };
        else if (item.HostId == speaker.Id)
            lines = on ? new[] { "How's it going? I'm a little nervous.", "I hope everyone's comfortable." }
                : new[] { "I hope you can make it.", "I keep wondering who'll come." };
        else if (item.HostId == listener.Id)
            lines = on ? new[] { "How does it feel to be hosting?", "Can I help with anything?" }
                : new[] { "How's the planning going?", "Do you need a hand getting ready?" };
        else return null;
        var index = (int)(Life.Hash(w, speaker.Id, item.Id, salt) * lines.Length) % lines.Length;
        return (lines[index], $"host.{item.Kind}.{index}");
    }

    static (string Ask, string Reply, string Leak, string Heard) Confidence(World w, Agent owner)
    {
        var name = Life.First(owner);
        return ((int)(Life.Hash(w, owner.Id, "confidence") * 4)) switch
        {
            0 => ("I still get lost on the way home. Don't laugh.", "We can walk back together.",
                $"{name} still gets lost on the way home.", "I wouldn't have guessed."),
            1 => ("I write at night. Nobody's read a word of it.", "I'd love to, if you ever want me to.",
                $"{name} stays up writing in secret.", "I'd love to know what they write."),
            2 => ("I hated it here at first. I couldn't tell anyone.", "I wish you'd told me then.",
                $"{name} used to hate living here.", "They seemed so happy."),
            _ => ("Sometimes I wonder about leaving the lane. Don't tell.", "Have you told anyone else?",
                $"{name} is thinking of leaving the lane.", $"{name}? Leaving? I had no idea.")
        };
    }

    static (string Claim, string Ask, string Reply, string Challenge) Fib(World w, Agent a, Agent b) =>
        ((int)(Life.Hash(w, a.Id, "fib:" + b.Id) * 3)) switch
        {
            0 => ("being a natural cook", "I've never burnt a meal in my life.", "Not even once?", "Never burnt a thing? Really?"),
            1 => ("writing a story", "I wrote a whole story in five minutes.", "Will you read it to me?", "Five minutes? Tell me the truth."),
            _ => ("knowing the lane", "I know every single person on this lane.", "Every one?", "Do you really know everyone?")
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
            "plan_date" => (careful ? "Just us, by the pavilion?" : "Meet me on the Green? Just the two of us.",
                familiar ? "Six tomorrow. Just us." : "Tomorrow at six. It's a date."),
            "propose" => (frank ? "I've made my mind up. Will you marry me?" : "I want all the ordinary Tuesdays with you. Marry me?",
                familiar ? "Yes. I was going to ask you!" : "Yes. Yes! Come here."),
            "wedding" => (careful ? "Could we say our vows out in the open?" : "Let's ask the whole lane to our wedding.",
                eager ? "I'll tell everyone! Six on the Green." : "Six on the Green. I'll be there."),
            "favour" => (careful ? "I need a kind word. Can you spare one?" : "Tell me I can do this?",
                eager ? "Of course you can. I'm cheering for you." : familiar ? "I know you. You've got this." : "I believe in you."),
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

    internal static string[] Recall(Memory memory, Agent speaker)
    {
        if (memory.Participants is { Count: > 2 }) return memory.Kind switch
        {
            "married" => new[] { "I was there for the vows.", "I remember watching you two get married." },
            "propose" => new[] { "I saw the proposal.", "I was there when you got engaged." },
            _ => new[] { "I remember seeing that.", "I was there too, remember?" }
        };
        var asked = memory.Participants?.FirstOrDefault() == speaker.Id;
        return memory.Kind switch
    {
        "propose" => new[] { "My hands were shaking when we got engaged.", asked ? "You said yes before I'd finished asking." : "I had my answer ready before you finished asking." },
        "wedding" => new[] { "Do you think they'll all come?", "Let's walk through the vows again." },
        "married" => new[] { memory.Text.Contains("pavilion") ? "Remember our vows under the pavilion?" : "Remember our vows on the Green?", "I'd marry you all over again." },
        "plan_date" or "date_kept" => new[] { "Another date, just us two?", "I still think of you when I cross the Green." },
        "favour" => asked ? new[] { "You gave me courage.", "Thanks for believing in me." } : new[] { "I meant what I said.", "I'm still cheering for you." },
        "tell_secret" or "trusted_with_secret" or "kept_secret" => new[] { "That thing we talked about… just between us.", "It matters that we can talk like that." },
        "introduce" => new[] { "Glad we got introduced.", "Funny how we met, isn't it?" },
        "apology_for" => new[] { "Glad we cleared the air.", asked ? "It took a bit to say sorry." : "Thanks for saying sorry." },
        "warn" => new[] { "I took that warning to heart.", "Have you thought about that warning?" },
        "believed_lie" => new[] { "I remember what you told me.", "I've been thinking about your story." },
        "lie" => new[] { "About that story I told you…", "I should have said something sooner." },
        _ => new[] { "That was a hard conversation.", "It still bothers me, what happened." }
    };
    }
}
