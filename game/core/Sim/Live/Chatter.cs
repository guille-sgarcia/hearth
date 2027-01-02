using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>What the view and the HUD read of a person's part in a conversation now.</summary>
public readonly record struct TalkView(string Topic, string Label, string Line, string Reaction, bool Speaker, double Stamp, string Say = "");

/// <summary>
/// Conversations with content (Live mode). A conversation group (<see cref="Conversation"/>, from the
/// social model) now has beats: every <see cref="BEAT_MINUTES"/> sim minutes one person raises a topic
/// (<see cref="Topics"/>) and the others react. Each reaction is an outcome (lands well, falls flat,
/// awkward, offends) that moves the relationship axes and, when it matters, leaves a memory. People drift
/// in and out of groups; a person can be asked by the player to raise a topic. Life-world only, hashed,
/// once per sim minute.
/// </summary>
public static class Chatter
{
    public const double BEAT_MINUTES = 3;
    /// <summary>A talk that goes well runs on, up to this long (sim minutes).</summary>
    public const double MAX_EXTRA = 24;
    /// <summary>What a journey to work takes beyond its plan: getting up, out of the house, aboard and in at the door (15.4 measured).</summary>
    const double OUT_AND_IN = 16;
    public const string TOPIC_PREFIX = "topic:";

    public static bool IsTopic(string offerId) => offerId.StartsWith(TOPIC_PREFIX, StringComparison.Ordinal);

    static Agent? Find(World world, string? id)
    {
        if (id == null) return null;
        foreach (var a in world.Agents) if (a.Id == id) return a;
        return null;
    }

    /// <summary>The members who are actually in it: talking, or seated or eating together.</summary>
    static List<Agent> Present(World world, Conversation group)
    {
        var list = new List<Agent>();
        foreach (var id in group.MemberIds)
        {
            var agent = Find(world, id);
            if (agent == null) continue;
            var pose = SocialModel.PostureOf(agent);
            var idlePlayer = agent.Role == "player" && agent.Action == null && Math.Sqrt(Sq(agent.X - group.Center.X) + Sq(agent.Z - group.Center.Z)) < 2.5;
            if (Channels.LiveTalk(agent) != null || pose is "sit" or "eat" || (pose == "work" && agent.Action?.Type == "use") || idlePlayer) list.Add(agent);
        }
        return list;
    }

    static bool Paired(World w, Conversation group, bool joining = false)
    {
        foreach (var id in group.MemberIds)
            if (Find(w, id) is { } p && Channels.LiveTalk(p)?.Stage is { } stage &&
                (stage == "touch" || joining && stage == "greeting")) return true;
        return false;
    }

    // ---- the minute

    /// <summary>Once a sim minute: beats in every conversation, people joining and leaving.</summary>
    public static void Tick(World world)
    {
        if (world.Society == null || world.Life == null) return;
        var now = Life.Now(world);
        foreach (var group in world.Society.Groups.ToList())
        {
            if (!world.Society.Groups.Contains(group)) continue;
            if (group.Tone is "fight" or "breakup") continue;
            if (Paired(world, group)) continue;
            var chat = group.Chat;
            if (chat == null)
            {
                chat = group.Chat = new ChatState { Next = now + 1 };
            }
            if (now < chat.Next) continue;
            // A polite person who meant to go waits for the line to end: now it has.
            foreach (var id in group.MemberIds.ToList())
            {
                var person = Find(world, id);
                if (person?.Life?.Leaving == null || person.Role == "player") continue;
                Leave(world, person);
            }
            if (!world.Society.Groups.Contains(group)) continue;
            var present = Present(world, group);
            if (present.Count < 2)
            {
                chat.Next = now + 1;
                continue;
            }
            Beat(world, group, chat, present, now);
        }
        Joining(world, now);
    }

    static void Beat(World world, Conversation group, ChatState chat, List<Agent> present, double now)
    {
        var salt = chat.Beats + Math.Floor(now);
        // Who speaks: the one the player asked, else anyone but the last speaker, the sociable more often.
        Agent? speaker = chat.Asked != null ? present.FirstOrDefault((a) => a.Id == chat.AskedBy) : null;
        if (speaker == null)
        {
            var pool = present.Where((a) => a.Id != chat.SpeakerId).ToList();
            if (pool.Count == 0) pool = present;
            var total = pool.Sum((a) => 0.5 + Needs.TraitAxis(a.Traits.Sociability, 0.5));
            var roll = Life.Hash(world, group.Id, "speaker", salt) * total;
            foreach (var a in pool)
            {
                roll -= 0.5 + Needs.TraitAxis(a.Traits.Sociability, 0.5);
                if (roll <= 0) { speaker = a; break; }
            }
            speaker ??= pool[^1];
        }
        var others = present.Where((a) => a.Id != speaker.Id).ToList();
        Agent listener = (chat.Asked != null ? others.FirstOrDefault((a) => a.Id == chat.AskedTo) : null)
            ?? others[(int)Math.Floor(Life.Hash(world, group.Id, "to", salt) * others.Count) % others.Count];
        var ids = group.MemberIds;
        var offered = Topics.Offered(world, speaker, listener, ids);
        TopicOption topic;
        if (chat.Asked != null && chat.AskedBy == speaker.Id && offered.FirstOrDefault((t) => t.Id == chat.Asked) is { Id.Length: > 0 } asked) topic = asked;
        else
        {
            // The player can explicitly raise this topic; unsolicited interest goes
            // through the timed question, never through an automatic chat beat.
            if (speaker.Role == "player" || listener.Role == "player") offered.RemoveAll(t => t.Id == "flirt");
            topic = Choose(world, group, chat, speaker, offered, salt);
        }
        chat.Asked = null;
        chat.AskedBy = null;
        chat.AskedTo = null;

        chat.Topic = topic.Id;
        chat.SpeakerId = speaker.Id;
        chat.ToId = listener.Id;
        chat.About = topic.About;
        chat.MemoryId = topic.MemoryId;
        var (line, key) = Lines.Say(world, speaker, listener, topic, salt);
        chat.Line = line;
        foreach (var other in present) if (other.Id != speaker.Id) Lines.Heard(world, speaker.Id, other.Id, key);
        chat.At = now;
        chat.Next = now + BEAT_MINUTES;
        chat.Beats += 1;
        chat.Used.Add(topic.Id);
        if (chat.Used.Count > 6) chat.Used.RemoveAt(0);
        chat.Reactions = new List<ChatReaction>();
        var landed = false;
        var sour = true;
        foreach (var other in others)
        {
            var kind = Outcome(world, speaker, other, topic, salt);
            chat.Reactions.Add(new ChatReaction { Id = other.Id, Kind = kind, Say = Lines.React(world, other, topic.Id, kind, salt) });
            Apply(world, speaker, other, topic, kind, other.Id == listener.Id);
            if (kind == "lands") landed = true;
            if (kind is "lands" or "flat") sour = false;
        }
        chat.Dull = landed ? 0 : chat.Dull + 1;
        if (Skills.Practice(speaker, "charisma", landed ? 0.35 : 0.15)) LiveOffers.LevelUp(world, speaker, "charisma");
        // A talk that goes well runs on; one that sours ends sooner.
        if (landed)
        {
            var news = chat.Beats <= 5 && (Disposition.Has(speaker, "gossip") || Disposition.Has(listener, "gossip"));
            Extend(world, group, news ? 5 : 1.5);
        }
        if (sour && chat.Reactions.Any((r) => r.Kind == "offends")) Extend(world, group, -3);
        Drift(world, group, chat, present);
    }

    static TopicOption Choose(World world, Conversation group, ChatState chat, Agent speaker, List<TopicOption> offered, double salt)
    {
        var recent = chat.Used.Skip(Math.Max(0, chat.Used.Count - 3)).ToList();
        var weights = offered.Select((t) => recent.Contains(t.Id) && t.Id != "small_talk" ? t.Weight * 0.15 : t.Weight).ToList();
        if (Disposition.Has(speaker, "gossip"))
            for (var i = 0; i < offered.Count; i++)
                if (offered[i].Id == "gossip") weights[i] *= 4;
        // The first line of a talk is an opener.
        if (chat.Beats == 0)
        {
            for (var i = 0; i < offered.Count; i++) if (offered[i].Id is "small_talk" or "weather") weights[i] += 3;
        }
        var total = weights.Sum();
        var roll = Life.Hash(world, speaker.Id + group.Id, "topic", salt) * total;
        for (var i = 0; i < offered.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0) return offered[i];
        }
        return offered[^1];
    }

    static string Feeling(Agent agent) => agent.Life?.Feeling is { Strength: >= 0.3 } feeling ? feeling.Name : "content";

    /// <summary>How the listener takes it: "lands", "flat", "awkward" or "offends".</summary>
    public static string Outcome(World world, Agent speaker, Agent listener, TopicOption topic, double salt)
    {
        var toward = SocialModel.Feelings(world, listener.Id, speaker.Id);
        var feeling = Feeling(listener);
        var playful = Needs.TraitAxis(listener.Traits.Playfulness, 0.5);
        var sociable = Needs.TraitAxis(listener.Traits.Sociability, 0.5);
        var diligent = Needs.TraitAxis(listener.Traits.Diligence, 0.5);
        double score = topic.Id switch
        {
            "small_talk" => 0.3,
            "weather" => 0.2,
            "work" => 0.1 + (diligent - 0.5) * 0.6 + (Careers.JobNow(world, listener.Id)?.WorkplaceId is { } w && w == Careers.JobNow(world, speaker.Id)?.WorkplaceId ? 0.4 : 0),
            "hobby" => topic.About != null && Topics.HobbiesOf(world, listener).Contains(topic.About) ? 0.85 : -0.15 + playful * 0.2,
            "event" => 0.25 + sociable * 0.3,
            "gossip" => GossipScore(world, listener, topic, sociable),
            "memory" => 0.65 + toward.Closeness * 0.004,
            "flirt" => FlirtScore(world, speaker, listener, toward, feeling),
            "deep" => (toward.Trust - 38) / 40 + (toward.Closeness - 30) / 90 + (feeling == "sad" ? 0.2 : 0),
            "complain" => -0.05 + sociable * 0.3 + (feeling is "sad" or "tense" ? 0.2 : 0) - (feeling is "happy" or "cheerful" ? 0.15 : 0),
            "joke" => 0.15 + playful * 0.6 - (feeling == "sad" ? 0.7 : 0) - (feeling == "angry" ? 0.6 : 0),
            "tease" => (toward.Friendship - 52) / 40 + playful * 0.4 - (feeling is "sad" or "angry" ? 0.8 : 0) - (Life.FeudOf(world, speaker.Id, listener.Id).Length > 0 ? 0.7 : 0),
            _ => 0.2,
        };
        // The listener's mood and how they feel about the speaker.
        score += feeling switch
        {
            "happy" or "cheerful" or "flirty" => 0.22,
            "angry" => -0.4,
            "sad" => topic.Id is "deep" or "complain" or "memory" ? 0.1 : -0.2,
            "tired" or "hungry" => -0.15,
            "tense" => -0.12,
            _ => 0,
        };
        score += (toward.Friendship - 40) / 220 - toward.Resentment / 180;
        // A practised talker carries a line.
        score += Skills.Level(speaker, "charisma") * 0.06;
        score += 0.1 + (Life.Hash(world, speaker.Id + listener.Id, topic.Id, salt) - 0.5) * 0.7;
        if (score >= 0.35) return "lands";
        if (score >= -0.15) return "flat";
        if (score >= -0.5 || !Topics.Risky(topic.Id)) return "awkward";
        return "offends";
    }

    static double GossipScore(World world, Agent listener, TopicOption topic, double sociable)
    {
        var about = topic.About;
        if (about == null) return 0;
        if (about == listener.Id) return -1.5;
        var toThem = SocialModel.Feelings(world, listener.Id, about);
        var close = SocialModel.IsKin(world, listener.Id, about) || Life.PartnerOf(world, listener.Id) == about;
        return 0.1 + sociable * 0.4 - (toThem.Friendship >= 55 ? 0.8 : 0) + (toThem.Resentment >= 30 ? 0.45 : 0) - (close ? 1.2 : 0);
    }

    static double FlirtScore(World world, Agent speaker, Agent listener, DirectedFeelings toward, string feeling)
    {
        if (!LifeStages.RomanceFits(world, speaker, listener)) return -2;
        if (Life.Taken(world, listener.Id, speaker.Id)) return -1.3;
        return (toward.Attraction - 40) / 40 + (feeling == "flirty" ? 0.4 : 0) + (Life.RomanceOf(world, speaker.Id, listener.Id) is "dating" or "partners" or "living" ? 0.5 : 0);
    }

    /// <summary>What a reaction does: the axes the listener feels toward the speaker, a memory when it matters, moodlets.</summary>
    public static void Apply(World world, Agent speaker, Agent listener, TopicOption topic, string kind, bool addressed)
    {
        var s = Life.First(speaker);
        // A flirt is there to be seen, however it lands.
        if (topic.Id == "flirt" && addressed) Reactions.Stage(world, "flirt", speaker, listener, kind == "lands");
        var share = addressed ? 1.0 : 0.5;
        double R(double v) => Math.Round(v * share);
        var pending = new List<BondChange>();
        Memory? eventMemory = null;
        switch (kind)
        {
            case "lands":
            {
                var warm = topic.Id is "memory" or "deep" or "joke" ? 2 : 1;
                BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("friendship", R(warm)), ("familiarity", R(1)), ("closeness", R(topic.Id is "deep" or "memory" ? 2 : 0)), ("resentment", -R(1)));
                if (topic.Id == "deep") BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("trust", R(3)));
                if (topic.Id is "work" or "hobby") BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("respect", R(2)));
                if (topic.Id == "flirt") BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("attraction", R(4)));
                SocialModel.Nudge(world, speaker.Id, listener.Id, ("familiarity", R(1)));
                if (addressed) BondLedger.PendingAffinity(world, pending, speaker.Id, listener.Id, 1);
                if (!addressed) break;
                switch (topic.Id)
                {
                    case "deep":
                        eventMemory = Life.Remember(world, listener, "confided", $"Opened up with {s}", speaker.Id, 0.55, 42);
                        Life.Remember(world, speaker, "confided", $"Opened up with {Life.First(listener)}", listener.Id, 0.5, 38);
                        break;
                    case "memory":
                        eventMemory = Life.Remember(world, listener, "good_talk", $"Reminisced with {s}", speaker.Id, 0.5, 36);
                        var old = speaker.Memory.FirstOrDefault((m) => m.Id == topic.MemoryId);
                        if (old != null) old.Weight = Memories.ClampWeight((old.Weight ?? 0) + 6);
                        break;
                    case "joke":
                    case "tease":
                        eventMemory = Life.Remember(world, listener, "good_talk", $"Laughed with {s}", speaker.Id, 0.45, 32);
                        // Making someone laugh stays with the one who told it, too.
                        Life.Remember(world, speaker, "good_talk", $"Made {Life.First(listener)} laugh", listener.Id, 0.4, 28);
                        break;
                    case "flirt":
                        Life.AddMoodlet(world, listener, $"flirt-{speaker.Id}", $"{s} flirted with me", 5, "flirty", 240);
                        var bond = Life.BondOf(world, speaker.Id, listener.Id);
                        if (bond != null && bond.Romance is "" or "attracted" && SocialModel.Feelings(world, listener.Id, speaker.Id).Attraction >= 45)
                            Life.OnAccepted(world, speaker, listener, "fond");
                        break;
                    case "hobby" when topic.About != null && Topics.HobbiesOf(world, listener).Contains(topic.About):
                        eventMemory = Life.Remember(world, listener, "good_talk", $"Talked {topic.About} with {s}", speaker.Id, 0.4, 30);
                        break;
                    case "complain":
                        Life.AddMoodlet(world, speaker, "vented", "Got it off my chest", 4, "happy", 180);
                        SocialModel.Nudge(world, speaker.Id, listener.Id, ("closeness", 2), ("trust", 1));
                        break;
                    case "gossip":
                        Pass(world, speaker, listener, topic);
                        break;
                }
                break;
            }
            case "flat":
                BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("familiarity", R(1)));
                if (topic.Id == "complain" && addressed) Life.AddMoodlet(world, listener, $"moan-{speaker.Id}", $"{s} moaned at me", -2, "tense", 90);
                break;
            case "awkward":
                BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("familiarity", R(1)), ("friendship", -R(1)));
                if (topic.Id == "flirt") BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("attraction", -R(2)));
                if (addressed) Life.AddMoodlet(world, speaker, "awkward", "An awkward moment", -3, "tense", 90);
                break;
            case "offends":
                BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("friendship", -R(5)), ("resentment", R(6)), ("trust", -R(3)));
                if (topic.Id == "flirt") BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("attraction", -R(4)));
                SocialModel.Nudge(world, speaker.Id, listener.Id, ("familiarity", 1));
                if (addressed) BondLedger.PendingAffinity(world, pending, speaker.Id, listener.Id, -2);
                if (!addressed) break;
                if (Grown.Is(listener) && Grown.Is(speaker) && !Disposition.Has(listener, "forgiving") &&
                    SocialModel.Feelings(world, listener.Id, speaker.Id).Friendship < 40 &&
                    !(Life.Now(world) - Life.BondOf(world, speaker.Id, listener.Id)?.PeaceAt < 5 * 1440) &&
                    listener.Memory.Any(m => m.About == speaker.Id && m.Repaired != true && !SocialStories.OwnAct(m) && m.Kind is "offended" or "insult" or "snubbed"))
                {
                    BondLedger.Pending(world, pending, listener.Id, speaker.Id, ("resentment", 23), ("friendship", -8));
                    BondLedger.Pending(world, pending, speaker.Id, listener.Id, ("resentment", 17), ("friendship", -5));
                    Life.AddMoodlet(world, listener, $"again:{speaker.Id}", $"{s} crossed the line again", -6, "angry", 240);
                }
                var what = topic.Id switch
                {
                    "gossip" => $"{s} badmouthed {Life.NameOf(world, topic.About)} to me",
                    "flirt" => $"{s} came on too strong",
                    "tease" => $"{s}'s teasing went too far",
                    "joke" => $"{s} made a tasteless joke",
                    "deep" => $"{s} pried too much",
                    _ => $"{s} wouldn't stop complaining",
                };
                eventMemory = Life.Remember(world, listener, "offended", what, speaker.Id, -0.5, 44);
                Life.AddMoodlet(world, listener, $"offended-{speaker.Id}", what, -4, "angry", 120);
                break;
        }
        BondLedger.Commit(world, listener.Id, speaker.Id, eventMemory, pending);
        // The listener alone owns the memory of being offended.
        if (kind == "offends" && pending.Any(c => c.Holder == speaker.Id && c.Resentment > 0))
        {
            var row = Life.Remember(world, speaker, "argument", $"Had a row with {Life.First(listener)}", listener.Id, -0.35, 32);
            BondLedger.Commit(world, speaker.Id, listener.Id, row, pending);
            if (eventMemory != null) BondLedger.LinkAccounts(world, speaker, listener, row, eventMemory);
        }
    }

    /// <summary>Gossip that lands: the listener takes in the speaker's memory, second-hand and weaker.</summary>
    static void Pass(World world, Agent speaker, Agent listener, TopicOption topic)
    {
        var told = speaker.Memory.FirstOrDefault((m) => m.Id == topic.MemoryId);
        if (!Life.CanHear(listener, speaker) || told?.Repaired == true || told?.About == null || told.Id == null || told.About == listener.Id) return;
        if (listener.Memory.Any((m) => m.From == told.Id)) return;
        if (SocialStories.PersonalReport(world, listener, speaker, told)) return;
        var aboutName = Life.NameOf(world, told.About);
        var slant = (told.Slant ?? 0) * 0.6;
        var subject = Life.HeardSubject(world, listener, told, ref slant);
        var text = slant >= 0 ? $"{Life.First(speaker)} says {aboutName} is good people" : $"{Life.First(speaker)} told me about {aboutName}";
        var heard = Life.Remember(world, listener, "heard", (told.Heard == null ? Reactions.Retell(world, speaker, told) : null) ?? text, subject, slant, (told.Weight ?? 0) * 0.45, null, speaker.Id, told.Id);
        heard.Told = Repute.ToldAs(told);
        if (told.Heard == null) Reactions.OnHeard(world, listener, speaker, told);
        if (slant >= 0) SocialModel.NudgeFrom(world, listener.Id, subject, heard, ("friendship", Math.Round(slant * 5)));
        else SocialModel.NudgeFrom(world, listener.Id, subject, heard, ("friendship", Math.Round(slant * 5)), ("resentment", Math.Round(-slant * 5)));
    }

    /// <summary>
    /// Whether a resident in the talk would be late for work if it ran on this much longer. A talk is finished before
    /// anybody leaves for a shift (<see cref="Workday"/>), so it must not grow past the last moment to leave.
    /// </summary>
    static bool MakesLate(World world, Conversation group, double minutes)
    {
        var people = group.MemberIds.Select((id) => Find(world, id)).OfType<Agent>().ToList();
        var left = people.Max((person) => Channels.LiveTalk(person)?.Remaining ?? 0);
        foreach (var person in people)
            if (person.Role == "resident" && Commute.Today(world, person) is { } job && world.Clock.Minute < job.Start && !Commute.AtWorkplace(person, job.Site))
            {
                var trip = Commute.Plan(world, person, job);
                // A routed cab already counts getting in and out in its duration.
                if (world.Clock.Minute + left + minutes + trip.Minutes + OUT_AND_IN - trip.BoardingMinutes > job.Start) return true;
            }
        return false;
    }

    /// <summary>Run the talk on (or cut it short) by some sim minutes.</summary>
    static void Extend(World world, Conversation group, double minutes)
    {
        var chat = group.Chat!;
        if (minutes > 0 && (chat.Beats * BEAT_MINUTES > 12 + MAX_EXTRA || MakesLate(world, group, minutes))) return;
        group.Remaining = Math.Max(1, group.Remaining + minutes);
        foreach (var id in group.MemberIds)
        {
            var person = Find(world, id);
            var talk = person != null ? Channels.LiveTalk(person) : null;
            if (talk != null && talk.Stage != "greeting") talk.Remaining = Math.Max(0.5, (talk.Remaining ?? 0) + minutes);
        }
    }

    // ---- joining and leaving

    /// <summary>After a beat: the bored and the full drift off (residents who choose for themselves).</summary>
    static void Drift(World world, Conversation group, ChatState chat, List<Agent> present)
    {
        if (present.Count < 3 && chat.Dull < 3) return;
        foreach (var person in present)
        {
            if (person.Role == "player" || person.Life == null || !Autonomy.Acts(person)) continue;
            var bored = chat.Dull >= 2 && Life.Hash(world, person.Id, group.Id + "bored", chat.Beats) < 0.4;
            var full = person.Needs.Social >= 97 && chat.Beats >= 5;
            var hurt = chat.Reactions.Any((r) => r.Id == person.Id && r.Kind == "offends") && Feeling(person) == "angry";
            if (!bored && !full && !hurt) continue;
            if (hurt) Life.Tell(world, $"{Life.First(person)} walked off from {Life.NameOf(world, chat.SpeakerId)}", new List<string> { person.Id, chat.SpeakerId }, false, "offended", 36, $"{Life.First(person)} walked off in the middle of a talk with {Life.NameOf(world, chat.SpeakerId)}");
            Leave(world, person);
            if (!world.Society.Groups.Contains(group)) return;
        }
    }

    /// <summary>Step out of the talk now.</summary>
    public static void Leave(World world, Agent person)
    {
        if (person.Life != null) person.Life.Leaving = null;
        if (SocialModel.GroupOf(world, person.Id) == null && Channels.LiveTalk(person) == null) return;
        Actions.LeaveTalk(world, person);
        person.SocialCooldown = Math.Max(person.SocialCooldown, 10);
        person.ThinkAt = Life.Now(world);
    }

    /// <summary>A resident wandering near a good-natured talk may join it.</summary>
    static void Joining(World world, double now)
    {
        if (world.Society.Groups.Count == 0) return;
        foreach (var person in world.Agents)
        {
            if (person.Role == "player" || person.Life == null || !Autonomy.Full(person)) continue;
            if (person.SocialCooldown > 0 || person.Needs.Social >= 72 || Live.TalkedOut(person) || SocialModel.GroupOf(world, person.Id) != null) continue;
            var running = Channels.RunningActivities(person);
            var free = running.Count == 0 || (running.Count == 1 && running[0].Type == "go" && running[0].Next?.Type == "idle");
            if (!free) continue;
            foreach (var group in world.Society.Groups)
            {
                if (group.Tone is "fight" or "breakup" or "fond" or "confide" || group.MemberIds.Count >= 5 || group.Mode == "walk") continue;
                if (group.Chat == null || group.Chat.Beats < 1) continue;
                if (Math.Abs(group.Story - (person.Story ?? 0)) > 0.1) continue;
                if (Math.Sqrt(Sq(group.Center.X - person.X) + Sq(group.Center.Z - person.Z)) > 6) continue;
                if (Paired(world, group, joining: true)) continue;
                var liked = group.MemberIds.Select((id) => SocialModel.Feelings(world, person.Id, id).Friendship).DefaultIfEmpty(0).Max();
                var pull = (liked - 25) / 60 + Needs.TraitAxis(person.Traits.Sociability, 0.5) * 0.4;
                if (Life.Hash(world, person.Id, group.Id + "join", Math.Floor(now)) > pull * 0.35) continue;
                var target = group.MemberIds.FirstOrDefault((id) => Find(world, id) is { Role: not "player" }) ?? group.MemberIds[0];
                Actions.OfferSocial(world, person, target, "join");
                break;
            }
        }
    }

    static double Sq(double v) => v * v;

    // ---- the player

    /// <summary>
    /// The player picked a topic on someone's card ("topic:gossip"). In a talk with them already, the
    /// played person raises it next; otherwise they start a talk (which may be refused) and raise it first.
    /// </summary>
    public static SocialResult Raise(World world, Agent actor, Agent target, string offerId)
    {
        var topic = offerId[TOPIC_PREFIX.Length..];
        var shared = SocialModel.SharedGroup(world, actor.Id, target.Id);
        var line = $"You bring up {Topics.Label(topic).ToLowerInvariant()} with {Life.First(target)}.";
        // A new talk keeps the chat's moves (the walk over and the talk itself): dropping them left the
        // pair in a group with nobody talking, so the topic was never raised.
        SocialResult? started = null;
        if (shared == null)
        {
            var result = SocialOffers.PerformSocial(world, actor, target, "chat");
            if (result.Refused) return result;
            shared = SocialModel.SharedGroup(world, actor.Id, target.Id);
            if (shared == null) return result;
            line = result.Line;
            started = result;
        }
        var now = Life.Now(world);
        shared.Chat ??= new ChatState { Next = now };
        shared.Chat.Asked = topic;
        shared.Chat.AskedBy = actor.Id;
        shared.Chat.AskedTo = target.Id;
        if (actor.Role == "player") Guide.Do(world, "talk");
        // Raised on the next beat, but not cutting off a line just said.
        shared.Chat.Next = Math.Min(shared.Chat.Next, Math.Max(now, shared.Chat.At + 1));
        return new SocialResult(line, actor.Role == "player", false, started?.ReleaseIds ?? new List<string>(), started?.Moves ?? new List<SocialMove>());
    }

    /// <summary>The topics the played person can raise with someone, for their card.</summary>
    public static List<TopicOption> TopicsFor(World world, Agent actor, Agent target)
    {
        if (world.LifeOff || actor.Life == null || target.Life == null) return new List<TopicOption>();
        var pose = SocialModel.PostureOf(target);
        if (pose is "sleep" or "wash") return new List<TopicOption>();
        var present = SocialModel.GroupOf(world, target.Id)?.MemberIds ?? new List<string> { actor.Id, target.Id };
        return Topics.Offered(world, actor, target, present);
    }

    // ---- what the view reads

    public static TalkView? ViewOf(World world, Agent agent)
    {
        if (Moments.View(world, agent) is { } moment) return moment;
        var group = SocialModel.GroupOf(world, agent.Id);
        var chat = group?.Chat;
        if (chat == null || chat.Topic.Length == 0) return null;
        if (chat.SpeakerId == agent.Id) return new TalkView(chat.Topic, Topics.Label(chat.Topic), chat.Line, "", true, chat.At);
        var reaction = chat.Reactions.FirstOrDefault((r) => r.Id == agent.Id);
        if (reaction == null) return null;
        return new TalkView(chat.Topic, Topics.Label(chat.Topic), "", reaction.Kind, false, chat.At, reaction.Say ?? "");
    }
}
