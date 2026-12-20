using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>A topic someone could raise with someone else now, how much they would like to, and how the HUD names it.</summary>
public readonly record struct TopicOption(string Id, string Label, double Weight, string? About = null, string? MemoryId = null);

/// <summary>
/// What people talk about (Live mode). Which topics a person can raise with another comes from the
/// pair's history (memories, stage, romance), the speaker's mood and traits, their work and hobbies,
/// the weather and the season, and what is on in town. All local and hashed: no rng, no calls out.
/// </summary>
public static class Topics
{
    public static readonly string[] ALL = { "small_talk", "weather", "work", "hobby", "event", "gossip", "memory", "flirt", "deep", "complain", "joke", "tease" };

    /// <summary>Topics that can hurt as well as fall flat; the safe ones are at worst awkward.</summary>
    public static bool Risky(string topic) => topic is "gossip" or "flirt" or "deep" or "complain" or "joke" or "tease";

    public static string Label(string topic) => topic switch
    {
        "small_talk" => "Small talk",
        "weather" => "The weather",
        "work" => "Work",
        "hobby" => "Hobbies",
        "event" => "What's on",
        "gossip" => "Gossip",
        "memory" => "Old times",
        "flirt" => "Flirt",
        "deep" => "Deep talk",
        "complain" => "Complain",
        "joke" => "Joke",
        "tease" => "Tease",
        _ => topic,
    };

    static readonly string[] HOBBIES = { "gardening", "music", "books", "cooking", "fishing", "pottery", "walking", "cards", "baking", "birdwatching" };

    /// <summary>One or two hobbies from the traits and a hash of the person: the playful play cards, the neat garden, the night owls watch the stars.</summary>
    public static List<string> HobbiesOf(World world, Agent agent)
    {
        var list = new List<string>();
        var play = Needs.TraitAxis(agent.Traits.Playfulness, 0.5);
        var neat = Needs.TraitAxis(agent.Traits.Neatness, 0.5);
        var diligent = Needs.TraitAxis(agent.Traits.Diligence, 0.5);
        if (agent.Traits.NightOwl) list.Add("stargazing");
        else if (play >= 0.65) list.Add(play >= 0.8 ? "cards" : "music");
        else if (neat >= 0.65) list.Add("gardening");
        else if (diligent >= 0.7) list.Add("books");
        var pick = HOBBIES[(int)Math.Floor(Life.Hash(world, agent.Id, "hobby") * HOBBIES.Length) % HOBBIES.Length];
        if (!list.Contains(pick)) list.Add(pick);
        return list;
    }

    public static string? SharedHobby(World world, Agent a, Agent b)
    {
        var theirs = HobbiesOf(world, b);
        return HobbiesOf(world, a).FirstOrDefault(theirs.Contains);
    }

    static string? WorkplaceOf(World world, Agent agent)
    {
        var job = Jobs.JobFor(agent.Id);
        return job != null ? Workplaces.WorkSiteById(job.WorkplaceId)?.Name : null;
    }

    static string StageOf(World world, Agent a, Agent b) => Life.BondOf(world, a.Id, b.Id)?.Stage ?? "stranger";

    static int Rank(string stage) => Array.IndexOf(new[] { "stranger", "acquaintance", "friend", "good_friend", "close_friend" }, stage);

    /// <summary>A town happening on now or later today (the next one), for "Going to the bonfire?"</summary>
    public static TownEvent? EventToTalkAbout(World world)
    {
        if (world.Town == null) return null;
        TownEvent? best = null;
        foreach (var item in world.Town.Events)
        {
            if (item.State == "on") return item;
            if (item.State == "planned" && item.Day == world.Clock.Day && item.Start > world.Clock.Minute && (best == null || item.Start < best.Start)) best = item;
        }
        return best;
    }

    /// <summary>The strongest memory the speaker holds about someone not in the talk, if any is worth passing on.</summary>
    public static Memory? GossipMemory(World world, Agent speaker, IReadOnlyCollection<string> present)
    {
        Memory? best = null;
        double strongest = 7;
        foreach (var memory in speaker.Memory)
        {
            if (memory.Kind == null || memory.About == null || memory.Id == null) continue;
            if (memory.About == speaker.Id || present.Contains(memory.About)) continue;
            if (memory.Kind is "want" or "news" or "birthday") continue;
            if (!world.Agents.Any((a) => a.Id == memory.About)) continue;
            var force = Math.Abs((memory.Slant ?? 0) * (memory.Weight ?? 0));
            if (force <= strongest) continue;
            strongest = force;
            best = memory;
        }
        return best;
    }

    /// <summary>A good memory the speaker shares with the listener: a talk, a meal, a happening they both went to.</summary>
    public static Memory? SharedMemory(Agent speaker, Agent listener, double now)
    {
        Memory? best = null;
        double strongest = 8;
        foreach (var memory in speaker.Memory)
        {
            if ((memory.Slant ?? 0) < 0.2) continue;
            // Old times: not something from this morning.
            if (now - (memory.Day * 1440 + memory.Minute) < 360) continue;
            var with = memory.About == listener.Id || (memory.Participants?.Contains(listener.Id) ?? false);
            if (!with || memory.Heard != null) continue;
            if (memory.Kind is "heard" or "want" or "crush") continue;
            var force = (memory.Slant ?? 0) * (memory.Weight ?? 0);
            if (force <= strongest) continue;
            strongest = force;
            best = memory;
        }
        return best;
    }

    static bool Low(Agent agent) =>
        agent.Needs.Hunger < 30 || agent.Needs.Energy < 25 || Needs.MotiveLevelsOf(agent).Hygiene < 25 || Needs.MotiveLevelsOf(agent).Fun < 22;

    static string Feeling(Agent agent) => agent.Life?.Feeling is { Strength: >= 0.3 } feeling ? feeling.Name : "content";

    /// <summary>Every topic the speaker could raise with the listener now, with how much they would like to. Never empty.</summary>
    public static List<TopicOption> Offered(World world, Agent speaker, Agent listener, IReadOnlyCollection<string> present)
    {
        var list = new List<TopicOption>();
        var mine = SocialModel.Feelings(world, speaker.Id, listener.Id);
        var stage = Rank(StageOf(world, speaker, listener));
        var feeling = Feeling(speaker);
        var sociable = Needs.TraitAxis(speaker.Traits.Sociability, 0.5);
        var playful = Needs.TraitAxis(speaker.Traits.Playfulness, 0.5);
        var diligent = Needs.TraitAxis(speaker.Traits.Diligence, 0.5);

        list.Add(new("small_talk", "Small talk", stage <= 0 ? 6 : 2.5));
        var sky = Weathers.WeatherOf(world).Kind;
        var celsius = world.Town != null ? Seasons.TemperatureOf(world) : 12;
        var season = world.Town != null ? Seasons.DateOf(world).Name : "";
        var wild = sky is "rain" or "storm" or "snow" || celsius < 3 || celsius > 26;
        list.Add(new("weather", sky switch { "rain" => "The rain", "storm" => "The storm", "snow" => "The snow", _ => season.Length > 0 ? $"{season} weather" : "The weather" }, wild ? 4 : 1.5));

        var place = WorkplaceOf(world, speaker);
        if (place != null) list.Add(new("work", $"Work at the {place}", 1.5 + diligent * 3 + (WorkplaceOf(world, listener) == place ? 3 : 0)));

        var hobbies = HobbiesOf(world, speaker);
        var shared = SharedHobby(world, speaker, listener);
        var hobby = shared ?? hobbies[0];
        list.Add(new("hobby", Cap(hobby), 1.5 + playful + (shared != null && mine.Familiarity >= 30 ? 3.5 : 0), hobby));

        var happening = EventToTalkAbout(world);
        if (happening != null) list.Add(new("event", Cap(Happenings.Named(world, happening)), happening.State == "on" ? 4 : 2.5, happening.Id));

        if (stage >= 1)
        {
            var told = GossipMemory(world, speaker, present);
            if (told != null) list.Add(new("gossip", $"Gossip about {Life.NameOf(world, told.About)}", 0.8 + sociable * 3 + (stage >= 2 ? 1 : 0), told.About, told.Id));
            var memory = SharedMemory(speaker, listener, Life.Now(world));
            if (memory != null) list.Add(new("memory", "Old times", 1 + mine.Closeness * 0.02, null, memory.Id));
        }

        var romance = Life.RomanceOf(world, speaker.Id, listener.Id);
        var fits = LifeStages.RomanceFits(world, speaker, listener) && !Life.Taken(world, speaker.Id, listener.Id);
        if (fits && (mine.Attraction >= 38 || romance is "flirting" or "dating" or "partners" or "living"))
            list.Add(new("flirt", "Flirt", Math.Max(0.5, (mine.Attraction - 30) * 0.12) + (feeling == "flirty" ? 4 : 0) + (romance.Length > 0 && romance != "ex" ? 2 : 0)));

        if (mine.Trust >= 38 || stage >= 3)
            list.Add(new("deep", "Deep talk", 1 + mine.Closeness * 0.04 + (feeling == "sad" ? 3 : 0)));

        if (feeling is "sad" or "angry" or "tense" or "tired" or "hungry" || Low(speaker))
            list.Add(new("complain", "Complain", 1.5 + (feeling is "angry" or "tense" ? 3 : 1)));

        list.Add(new("joke", "Joke", 0.6 + playful * 3.5 + (feeling is "happy" or "cheerful" ? 2 : 0) - (feeling == "sad" ? 1 : 0)));

        var feud = Life.FeudOf(world, speaker.Id, listener.Id);
        if ((mine.Friendship >= 45 && playful >= 0.45) || feud.Length > 0)
            list.Add(new("tease", "Tease", playful * 2.5 + (feud.Length > 0 ? 3 : 0) + (feeling == "angry" ? 2 : 0)));
        return list;
    }

    static string Cap(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    // ---- the lines

    static string Pick(World world, string[] lines, string key, double salt) =>
        lines[(int)Math.Floor(Life.Hash(world, key, "line", salt) * lines.Length) % lines.Length];

    /// <summary>The line as said: short enough for a bubble.</summary>
    public static string Line(World world, Agent speaker, Agent listener, TopicOption topic, double salt)
    {
        var key = speaker.Id + topic.Id;
        var them = Life.First(listener);
        switch (topic.Id)
        {
            case "weather":
            {
                var sky = Weathers.WeatherOf(world).Kind;
                var celsius = world.Town != null ? Seasons.TemperatureOf(world) : 12;
                var season = world.Town != null ? Seasons.DateOf(world).Name : "Spring";
                if (sky == "snow") return Pick(world, new[] { "Snow again!", "Look at all this snow.", "Mind the ice out there." }, key, salt);
                if (sky is "rain" or "storm") return Pick(world, new[] { "Some rain, eh?", "Soaked on the way here.", "Will it ever stop?" }, key, salt);
                if (celsius < 3) return Pick(world, new[] { "Cold one today.", "My hands are frozen." }, key, salt);
                if (celsius > 24) return Pick(world, new[] { "Hot one today!", "Too warm to move." }, key, salt);
                return Pick(world, new[] { $"{season} already.", "Lovely day for it.", "Nice out, isn't it?" }, key, salt);
            }
            case "work":
            {
                var place = WorkplaceOf(world, speaker) ?? "work";
                return Pick(world, new[] { $"Long day at the {place}.", $"The {place} was busy today.", $"Things at the {place}..." }, key, salt);
            }
            case "hobby":
            {
                var hobby = topic.About ?? "books";
                return Pick(world, new[] { $"Done any {hobby} lately?", $"I've been into {hobby} again.", $"Got a minute for {hobby} talk?" }, key, salt);
            }
            case "event":
            {
                var happening = topic.About != null ? Happenings.EventById(world, topic.About) : null;
                var name = happening != null ? Happenings.Named(world, happening) : "the happening";
                return happening?.State == "on"
                    ? Pick(world, new[] { $"Some crowd at {name}!", $"Isn't {name} fun?" }, key, salt)
                    : Pick(world, new[] { $"Going to {name}?", $"Can't wait for {name}." }, key, salt);
            }
            case "gossip":
            {
                var memory = speaker.Memory.FirstOrDefault((m) => m.Id == topic.MemoryId);
                var name = Life.NameOf(world, topic.About);
                if ((memory?.Slant ?? 0) < 0) return Pick(world, new[] { $"Did you hear about {name}?", $"{name}... don't get me started.", $"You won't believe what {name} did." }, key, salt);
                return Pick(world, new[] { $"{name} has been so kind lately.", $"Have you met {name} properly?", $"{name}'s good company, you know." }, key, salt);
            }
            case "memory":
            {
                var memory = speaker.Memory.FirstOrDefault((m) => m.Id == topic.MemoryId);
                return memory != null ? Remembering(memory) : "Remember that?";
            }
            case "flirt":
                return Pick(world, new[] { "You look nice today.", $"I like talking to you, {them}.", "Has anyone told you that smile...", "Doing anything later?" }, key, salt);
            case "deep":
                return Pick(world, new[] { "Can I tell you something?", "Do you ever wonder where it's all going?", "I've been thinking about my life.", "What do you want, really?" }, key, salt);
            case "complain":
                if (speaker.Needs.Hunger < 30) return "I'm starving.";
                if (speaker.Needs.Energy < 25) return "I'm so tired.";
                return Pick(world, new[] { "What a day.", "Nothing's going right.", "Honestly, some people!" }, key, salt);
            case "joke":
                return Pick(world, new[] { "So a ferry walks into a bar...", "Heard the one about the kiln?", "Knock knock.", "Why did the goose cross Cinder Lane?" }, key, salt);
            case "tease":
                return Life.FeudOf(world, speaker.Id, listener.Id).Length > 0
                    ? Pick(world, new[] { $"Nice shoes, {them}. Not.", "Still here, are you?" }, key, salt)
                    : Pick(world, new[] { $"Oh, {them}, you would.", "Still losing at cards?", "Nice hat. Very brave." }, key, salt);
            default:
                return Pick(world, new[] { "How's your day going?", "Busy day?", "Good to see you.", "What have you been up to?" }, key, salt);
        }
    }

    /// <summary>A shared memory as said: "Remember the bonfire?"</summary>
    static string Remembering(Memory memory)
    {
        var text = memory.Text;
        if (text.StartsWith("Went to ", StringComparison.Ordinal))
        {
            var rest = text["Went to ".Length..];
            var with = rest.IndexOf(" with ", StringComparison.Ordinal);
            return $"Remember {(with > 0 ? rest[..with] : rest)}?";
        }
        if (text.StartsWith("Had people round for ", StringComparison.Ordinal)) return $"Remember {text["Had people round for ".Length..]}?";
        return memory.Kind switch
        {
            "meal" => "Remember that meal we had?",
            "good_talk" or "confided" => "I keep thinking about our talk.",
            "first_kiss" => "Remember our first kiss?",
            "gift" => "I still have that gift.",
            "friends" => "Glad we're friends, you know.",
            "kind" => "You were so kind the other day.",
            "together" => "Still can't believe we're together.",
            _ => "Remember that?",
        };
    }

    /// <summary>How a listener's reaction reads in a bubble.</summary>
    public static string ReactionWord(string kind, string topic) => kind switch
    {
        "lands" => topic is "joke" or "tease" ? "Laughs" : topic == "flirt" ? "Blushes" : topic is "deep" or "memory" ? "Moved" : "Nods along",
        "awkward" => "Awkward",
        "offends" => "Offended",
        _ => "Shrugs",
    };
}
