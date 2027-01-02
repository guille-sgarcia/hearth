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
        var job = Careers.JobNow(world, agent.Id);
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
            if (Happenings.Private(item)) continue;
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
            if (memory.Repaired == true || memory.Kind == null || memory.About == null || memory.Id == null) continue;
            if (memory.About == speaker.Id || present.Contains(memory.About)) continue;
            if (memory.Kind is "want" or "news" or "birthday") continue;
            if (SocialStories.PrivateMemory(memory)) continue;
            if (present.Any((id) => id != speaker.Id && Reactions.In(memory, id))) continue;
            if (!world.Agents.Any((a) => a.Id == memory.About)) continue;
            if (Family.On(world) && Family.Private(world, speaker, memory, present)) continue;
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
            if (memory.Kind is "heard" or "want" or "crush" || Secrets.Is(memory)) continue;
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
        if (fits && (mine.Attraction >= 34 || romance is "flirting" or "dating" or "partners" or "living") &&
            !world.Agents.Any(a => present.Contains(a.Id) && !Grown.Is(a)))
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

    /// <summary>The line as said: short enough for a bubble (<see cref="Lines.Say"/>; this does not note it as heard).</summary>
    public static string Line(World world, Agent speaker, Agent listener, TopicOption topic, double salt) =>
        Lines.Say(world, speaker, listener, topic, salt).Line;

    /// <summary>How a listener's reaction reads in a bubble.</summary>
    public static string ReactionWord(string kind, string topic) => kind switch
    {
        "lands" => topic is "joke" or "tease" ? "Laughs" : topic == "flirt" ? "Blushes" : topic is "deep" or "memory" ? "Moved" : "Nods along",
        "awkward" => "Awkward",
        "offends" => "Offended",
        _ => "Shrugs",
    };
}
