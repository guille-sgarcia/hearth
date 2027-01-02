using System;
using System.Linq;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    static readonly string[] QuietLines =
    {
        "I'm all talked out.",
        "I could use a little quiet.",
        "I've had enough company for now.",
        "Can I have a moment to myself?",
        "I'm out of words for today.",
        "I'd rather curl up with a book.",
        "I need some time on my own.",
        "Can we catch up after I’ve had a little quiet?",
        "I just want a quiet minute at home.",
        "I'd like to get some air on my own."
    };

    internal static int QuietLine(World w, Agent speaker, Agent listener, DirectedFeelings row)
    {
        Span<int> options = stackalloc int[QuietLines.Length];
        int count = 0;
        for (int i = 0; i < QuietLines.Length; i++)
        {
            if (speaker.Life?.LastQuietLine == i) continue;
            var fits = i switch
            {
                5 => Disposition.Has(speaker, "bookish"),
                6 => Disposition.Has(speaker, "loner"),
                7 => row.Closeness >= 25 || Life.Together(w, speaker.Id, listener.Id),
                8 => Layout.ChunkContaining(speaker.X, speaker.Z)?.Id == speaker.HomeChunkId && speaker.HomeChunkId != null,
                9 => Layout.ChunkContaining(speaker.X, speaker.Z)?.Kind != "house",
                _ => true
            };
            if (fits) options[count++] = i;
        }
        var roll = Life.Hash(w, speaker.Id, listener.Id + ":quiet", w.Clock.Day * 11 + (speaker.Life?.LastQuietLine ?? 10));
        return options[(int)(roll * count) % count];
    }

    internal static List<BondChange>? ChatHurt(World w, Agent speaker, Agent listener)
    {
        if (speaker.Needs.Hunger < 16 || speaker.Needs.Energy < 18 || w.LifeOff) return null;
        var row = SocialModel.Feelings(w, speaker.Id, listener.Id);
        if (row.Contributions == null || SocialOffers.Willing(w, listener, speaker, row)) return null;
        return BondLedger.Select(BondLedger.Current(w, row, -1).Where(c => c.Friendship < 0),
            set => SocialOffers.Willing(w, listener, speaker, BondLedger.Without(row, set)));
    }

    internal static string NotNow(World w, Agent speaker, Agent listener) =>
        NotNow(w, speaker, listener, null, ChatHurt(w, speaker, listener));

    internal static string NotNow(World w, Agent speaker, Agent listener, int? quiet, List<BondChange>? hurt)
    {
        var name = Life.First(speaker);
        var other = Life.First(listener);
        var row = SocialModel.Feelings(w, speaker.Id, listener.Id);
        var shared = hurt is { Count: 1 } && hurt[0].Together == null ? hurt[0].Chain[0] : null;
        var line = shared?.Kind switch
        {
            "betrayed_secret" => "I'd rather not risk telling you anything else.",
            "caught_lie" => "I'd need to know you meant it this time.",
            "insult" or "offended" => "That remark still stings.",
            "argument" or "feud" => "I'm not up for another row.",
            "broken_promise" => "I waited long enough last time.",
            _ when hurt != null => "I’m still upset about what happened between us.",
            _ when speaker.Needs.Energy < 18 => "I can barely keep my eyes open.",
            _ when speaker.Needs.Hunger < 16 => "Let me eat first.",
            _ when speaker.Needs.Social >= 70 => QuietLines[quiet ?? QuietLine(w, speaker, listener, row)],
            _ when Disposition.Has(speaker, "loner") => "I need a little quiet.",
            _ when Disposition.Has(speaker, "anxious") => $"There's too much going on, {other}.",
            _ when Disposition.Has(speaker, "hot-headed") => "Give me a minute to cool off.",
            _ when Disposition.Has(speaker, "bookish") => "I'd sooner have a quiet read.",
            _ when Life.Together(w, speaker.Id, listener.Id) => "Can we talk at home later?",
            _ => ((int)(Life.Hash(w, name, other, w.Clock.Day) * 4)) switch
            {
                0 => $"Later, {other}?",
                1 => "Could we talk another time?",
                2 => "I'd like a moment to myself.",
                _ => "Another time, if that's all right."
            }
        };
        return $"{name}: “{line}”";
    }

    internal static string Confided(World w, Agent me, string id, string other)
    {
        var who = Life.First(me);
        if (me.Memory.Any(m => m.About == id && m.Kind == "reconcile")) return $"{who} opened up to {other} again after they made up";
        if (Disposition.Has(me, "loner")) return $"{who} let {other} in a little";
        if (Disposition.Has(me, "anxious")) return $"{who} finally opened up to {other}";
        return ((int)(Life.Hash(w, me.Id, id, w.Clock.Day) * 4)) switch
        {
            0 => $"{other} heard {who} out",
            1 => $"{who} spoke frankly with {other}",
            2 => $"{who} and {other} got past small talk",
            _ => $"{who} confided in {other}"
        };
    }

    static (string Said, string Memory) Insult(World w, Agent a, Agent b)
    {
        var first = StoryName(w, a);
        var other = StoryName(w, b);
        if (a.Memory.Any(m => m.About == b.Id && m.Kind == "broken_promise" && m.Repaired != true))
            return ("Your word isn't worth much.", $"{first} called {other} unreliable");
        if (Disposition.Has(a, "vain")) return ("Did you get dressed in the dark?", $"{first} mocked how {other} dressed");
        if (Disposition.Has(a, "hot-headed")) return ("You could bore the paint off a door.", $"{first} called {other} a bore");
        return Life.Hash(w, a.Id, "insult:" + b.Id, w.Clock.Day) < 0.5
            ? ("Do you ever let anyone else finish a sentence?", $"{first} accused {other} of talking over everyone")
            : ("You think rather a lot of yourself.", $"{first} called {other} conceited");
    }

    internal static bool PrivateMemory(Memory m) => SocialStories.Unattributed(m) || Mourning.Private(m) || m.Kind == "mutual_miss" || (m.Told ?? m.Kind) is "plan_date" or "date_kept" or "invite" or "walk_kept"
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
            "make_amends" => ("Can we talk about what happened?", "Yes. I want us to work this out."),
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
            "insult" => (Insult(w, a, b).Said,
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
