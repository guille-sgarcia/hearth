using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Five life stages over the base sim's three (child, adult, elder), with their needs rates and what they may do.</summary>
public static class LifeStages
{
    public static readonly string[] ALL = { "child", "teen", "young", "adult", "elder" };

    public static string Of(double years)
    {
        if (years < 13) return "child";
        if (years < 18) return "teen";
        if (years < 30) return "young";
        if (years < 65) return "adult";
        return "elder";
    }

    public static string Label(string stage) => stage switch
    {
        "child" => "Child",
        "teen" => "Teen",
        "young" => "Young adult",
        "elder" => "Elder",
        _ => "Adult",
    };

    public static string Article(string stage) => stage is "adult" or "elder" ? "an" : "a";

    /// <summary>Children and teens: no jobs, no romance, no moving out.</summary>
    public static bool Young(string stage) => stage is "child" or "teen";

    /// <summary>The stage somebody is drawn at, with a grown-up's years to the nearest four ("adult:52"): fifty does not look like thirty.</summary>
    public static string Drawn(Agent agent) => StageOf(agent) is var stage && stage is "adult" or "elder" ? FormattableString.Invariant($"{stage}:{Math.Floor(Aging.YearsOf(agent) / 4) * 4:0}") : StageOf(agent);

    public static string StageOf(Agent agent) => agent.Life?.Stage is { Length: > 0 } stage ? stage : Of(Aging.YearsOf(agent));

    /// <summary>How fast a need runs down at this stage (1 for adults). Only with a life.</summary>
    public static double Rate(Agent agent, string need)
    {
        if (agent.Life == null) return 1;
        // Carrying a baby: hungrier, sooner tired, sooner uncomfortable.
        var carrying = agent.Life.Expecting == null ? 1 : need switch { "hunger" => 1.35, "energy" => 1.4, "comfort" => 1.3, _ => 1 };
        return carrying * (agent.Life.Stage, need) switch
        {
            ("child", "hunger") => 1.2, ("child", "energy") => 1.15, ("child", "social") => 1.1, ("child", "purpose") => 0.5, ("child", "fun") => 1.3,
            ("teen", "hunger") => 1.15, ("teen", "energy") => 0.95, ("teen", "social") => 1.2, ("teen", "purpose") => 0.8, ("teen", "fun") => 1.15,
            ("elder", "hunger") => 0.9, ("elder", "energy") => 1.2, ("elder", "social") => 1.1, ("elder", "purpose") => 0.9, ("elder", "fun") => 0.9,
            _ => 1,
        };
    }

    /// <summary>Two people may become romantic: both grown (<see cref="Grown"/>), not kin, and not too far apart in years.</summary>
    public static bool RomanceFits(World world, Agent a, Agent b) =>
        a.Id != b.Id && !Grown.SawGrowUp(world, a.Id, b.Id) && Grown.Is(a) && Grown.Is(b) && Grown.Fits(Aging.YearsOf(a), Aging.YearsOf(b)) && !SocialModel.IsKin(world, a.Id, b.Id);
}

/// <summary>
/// Mood as the sum of labelled moodlets: needs, notable memories, the surroundings (rain, the dark, a
/// cosy or messy home, good company) and timed events. The emotion is the one most of them push.
/// </summary>
public static class Moods
{
    static readonly HashSet<string> POSITIVE = new() { "happy", "flirty", "cheerful", "content" };

    /// <summary>The names an emotion can take: the base sim's nine plus the life layer's happy, sad, angry, tense and flirty.</summary>
    public static readonly string[] EMOTIONS = { "content", "cheerful", "hungry", "tired", "lonely", "bored", "grubby", "restless", "uneasy", "happy", "sad", "angry", "tense", "flirty" };

    static void Need(List<Moodlet> list, string id, string label, double level, double from, double scale, string emotion)
    {
        if (level >= from) return;
        list.Add(new Moodlet { Id = id, Label = label, Value = -Math.Round((from - level) * scale + 2, 1), Emotion = emotion, Source = "need" });
    }

    static string MemoryEmotion(Memory memory)
    {
        var slant = memory.Slant ?? 0;
        return memory.Kind switch
        {
            "argument" or "broken_promise" or "feud" or "jealous" => "angry",
            // (Other people's rows are unpleasant to be near, not a sorrow of one's own.)
            "saw_row" or "saw_breakup" => "tense",
            "saw_couple" when slant < 0 => "tense",
            "first_kiss" or "flirt" or "together" => "flirty",
            "turned_away" or "breakup" or "left" or "lost_job" or "grief" or "heard_death" or "dark_news" => "sad",
            "heard" when slant < 0 => "tense",
            _ => slant >= 0 ? "happy" : "sad",
        };
    }

    /// <summary>Every moodlet acting on the person now, strongest first.</summary>
    public static List<Moodlet> Compute(World world, Agent agent)
    {
        var list = new List<Moodlet>();
        var life = agent.Life;
        var levels = Needs.MotiveLevelsOf(agent);
        var full = Needs.NeedSetOf(agent) == "wellbeing";
        Need(list, "hungry", levels.Hunger < 12 ? "Starving" : "Hungry", levels.Hunger, 50, 0.36, "hungry");
        Need(list, "tired", levels.Energy < 12 ? "Exhausted" : "Tired", levels.Energy, 45, 0.36, "tired");
        Need(list, "bored", "Bored", levels.Fun, 40, 0.3, "bored");
        Need(list, "grubby", "Grubby", levels.Hygiene, 38, 0.3, "grubby");
        if (full)
        {
            Need(list, "lonely", "Lonely", agent.Needs.Social, 42, 0.36, "lonely");
            Need(list, "restless", "Restless", agent.Needs.Purpose, 36, 0.28, "restless");
            Need(list, "uneasy", "Uncomfortable", levels.Comfort, 34, 0.25, "uneasy");
        }
        if (levels.Energy > 85) list.Add(new Moodlet { Id = "rested", Label = "Well rested", Value = 3, Emotion = "happy", Source = "need" });
        if (levels.Hunger > 85) list.Add(new Moodlet { Id = "fed", Label = "Well fed", Value = 2, Emotion = "content", Source = "need" });

        // Surroundings.
        var minute = world.Clock.Minute;
        var night = Time.PhaseOf(minute) == "night";
        var chunk = Layout.ChunkContaining(agent.X, agent.Z);
        var indoors = chunk?.Kind == "house" || Weathers.IsSheltered(agent.X, agent.Z);
        // Keep the original season length for mood replays, including custom-season saves.
        var sky = Weathers.WeatherAt(world.Seed, world.Clock.Day, minute, Seasons.DEFAULT_SEASON_DAYS, world.Town?.FairStart == true);
        if (sky.Wet && !indoors) list.Add(new Moodlet { Id = "rain", Label = sky.Kind == "storm" ? "Out in the storm" : "Caught in the rain", Value = sky.Kind == "storm" ? -8 : -5, Emotion = "sad", Source = "place" });
        else if (sky.Kind == "clear" && !indoors && !night) list.Add(new Moodlet { Id = "sun", Label = "Sunshine", Value = 3, Emotion = "happy", Source = "place" });
        var afraidOfDark = life?.Fears.Contains("dark") == true;
        if (night && !indoors) list.Add(new Moodlet { Id = "dark", Label = afraidOfDark ? "Afraid of the dark" : "Out in the dark", Value = afraidOfDark ? -7 : -2, Emotion = "tense", Source = afraidOfDark ? "fear" : "place" });
        var atHome = chunk?.Id == agent.HomeChunkId;
        if (atHome)
        {
            var tidy = Life.TidyOf(world, agent.HouseholdId);
            var neat = Needs.TraitAxis(agent.Traits.Neatness, 0.5);
            if (tidy < 32)
            {
                var minded = life?.Fears.Contains("mess") == true;
                list.Add(new Moodlet { Id = "mess", Label = "Messy home", Value = -Math.Round(3 + neat * 6 + (minded ? 3 : 0), 1), Emotion = minded ? "tense" : "sad", Source = minded ? "fear" : "place" });
            }
            else if (tidy > 75) list.Add(new Moodlet { Id = "tidy", Label = "Tidy home", Value = Math.Round(1 + neat * 3, 1), Emotion = "content", Source = "place" });
            var evening = Time.PhaseOf(minute) is "dusk" or "night";
            if (evening && agent.Action?.Verb != "sleep")
            {
                var lit = world.Objects.Any((obj) => obj.Kind == "lamp" && obj.ChunkId == agent.HomeChunkId && obj.Lit != false);
                list.Add(lit
                    ? new Moodlet { Id = "cosy", Label = "Cosy home", Value = 3, Emotion = "content", Source = "place" }
                    : new Moodlet { Id = "dim", Label = "Dark house", Value = -3, Emotion = "tense", Source = "place" });
            }
        }
        // The room they are in: its light, size, decor and view (HomeRooms), at home or visiting.
        if (indoors && HomeRooms.MoodletFor(world, agent) is { } room) list.Add(room);
        var group = SocialModel.GroupOf(world, agent.Id);
        if (group != null && group.MemberIds.Count >= 2)
        {
            if (group.Tone is "fight" or "breakup") list.Add(new Moodlet { Id = "fight", Label = "In a row", Value = -6, Emotion = "angry", Source = "event" });
            else if (group.Tone is "fond") list.Add(new Moodlet { Id = "company", Label = "Sweet company", Value = 6, Emotion = "flirty", Source = "event" });
            else list.Add(new Moodlet { Id = "company", Label = "Good company", Value = 4, Emotion = "happy", Source = "event" });
        }

        // Fears that stand on the person's state.
        if (life != null && life.Fears.Contains("leftout") && agent.Needs.Social < 35) list.Add(new Moodlet { Id = "leftout", Label = "Left out", Value = -6, Emotion = "sad", Source = "fear" });
        if (life != null && full && life.Fears.Contains("alone") && agent.Needs.Social < 30)
        {
            list.Add(new Moodlet { Id = "fear-alone", Label = "Afraid of being alone", Value = -6, Emotion = "tense", Source = "fear" });
        }

        AddRemembered(list, agent);

        if (life != null)
        {
            foreach (var d in Disposition.Of(agent))
                if (d.When(agent)) list.Add(new Moodlet { Id = "nature:" + d.Id, Label = $"{d.Name}: {d.Mood}",
                    Value = d.Feeling is "happy" or "content" ? 3 : -4, Emotion = d.Feeling, Source = "trait" });
            foreach (var moodlet in life.Moodlets) list.Add(moodlet);
            if (Perks.Has(agent, "light_heart")) list.Add(new Moodlet { Id = "light-heart", Label = "Light heart", Value = Perks.HEART, Emotion = "happy", Source = "event" });
        }
        JsMathSort(list);
        return list;
    }

    [ThreadStatic] static double[]? felt;

    /// <summary>
    /// The four strongest notable memories. The same thing remembered twice ("Laughed with Jonah" on two evenings) counts once,
    /// at its strongest. (Looked through for the strongest four times over: a moodlet made for each memory of everybody, every
    /// minute, and all of them sorted, was the dearest thing the lane did.)
    /// </summary>
    internal static void AddRemembered(List<Moodlet> list, Agent agent)
    {
        var memories = agent.Memory;
        if (felt == null || felt.Length < memories.Count) felt = new double[Math.Max(128, memories.Count * 2)];
        var values = felt;
        var any = false;
        for (var i = 0; i < memories.Count; i++)
        {
            var memory = memories[i];
            values[i] = 0;
            if (memory.Kind == null) continue;
            var value = (memory.Slant ?? 0) * (memory.Weight ?? 0) * 0.2 * (memory.Heard != null ? 0.5 : 1);
            if (!(Math.Abs(value) >= 2)) continue;
            if (memory.Repaired == true || memory.Kind == "feud") continue;
            // Remorse can affect the speaker’s mood without being a grievance against the listener.
            if (SocialStories.Unattributed(memory) || SocialStories.OwnAct(memory) && !SocialStories.Stories[memory.Kind].Remorse) continue;
            // (Math.Round to one place, spelled out.)
            values[i] = Math.Round(Math.Max(-14, Math.Min(14, value)) * 10) / 10;
            any = true;
        }
        var first = list.Count;
        while (any && list.Count < first + 4)
        {
            var best = -1;
            for (var i = 0; i < memories.Count; i++)
            {
                if (values[i] == 0 || best >= 0 && !(Math.Abs(values[i]) > Math.Abs(values[best]))) continue;
                best = i;
            }
            if (best < 0) return;
            var memory = memories[best];
            var known = false;
            for (var i = first; i < list.Count; i++) known |= list[i].Label == memory.Text;
            if (!known) list.Add(new Moodlet { Id = memory.Id ?? memory.Text, Label = memory.Text, Value = values[best], Emotion = MemoryEmotion(memory), Source = "memory" });
            values[best] = 0;
        }
    }

    /// <summary>Strongest first; ties keep their order.</summary>
    static void JsMathSort(List<Moodlet> list) => Hearth.Core.Js.JsMath.StableSort(list, (a, b) => Math.Abs(b.Value) - Math.Abs(a.Value));

    /// <summary>The emotion most moodlets push, and how strongly (0..1).</summary>
    public static Emotion EmotionOf(List<Moodlet> moodlets, out double mood)
    {
        mood = 0;
        var tally = new Dictionary<string, double>();
        var order = new List<string>();
        foreach (var moodlet in moodlets)
        {
            mood += moodlet.Value;
            var positive = POSITIVE.Contains(moodlet.Emotion);
            if (positive != (moodlet.Value > 0)) continue;
            if (!tally.ContainsKey(moodlet.Emotion))
            {
                tally[moodlet.Emotion] = 0;
                order.Add(moodlet.Emotion);
            }
            tally[moodlet.Emotion] += Math.Abs(moodlet.Value);
        }
        mood = Math.Max(-100, Math.Min(100, mood));
        string? worst = null;
        double worstTally = 0;
        string? best = null;
        double bestTally = 0;
        foreach (var name in order)
        {
            var value = tally[name];
            if (POSITIVE.Contains(name))
            {
                if (value > bestTally) { best = name; bestTally = value; }
            }
            else if (value > worstTally) { worst = name; worstTally = value; }
        }
        if (worst != null && worstTally >= 6 && (worstTally >= bestTally || mood < 0))
        {
            return new Emotion { Name = worst, Strength = Math.Round(Math.Min(1, worstTally / 24), 3) };
        }
        if (best == "flirty" && bestTally >= 6) return new Emotion { Name = "flirty", Strength = Math.Round(Math.Min(1, bestTally / 20), 3) };
        if (mood >= 16) return new Emotion { Name = "happy", Strength = Math.Round(Math.Min(1, (mood - 8) / 30), 3) };
        if (mood >= 6) return new Emotion { Name = "cheerful", Strength = Math.Round(Math.Min(1, mood / 20), 3) };
        return new Emotion { Name = "content", Strength = Math.Round(Math.Max(0, Math.Min(1, (mood + 10) / 30)), 3) };
    }

    /// <summary>Work out the person's moodlets, mood and emotion (once a sim minute).</summary>
    public static void Refresh(World world, Agent agent)
    {
        var life = agent.Life;
        if (life == null) return;
        var list = Compute(world, agent);
        var feeling = EmotionOf(list, out var mood);
        life.Shown = list;
        life.Mood = Math.Round(mood, 1);
        life.Feeling = feeling;
        agent.Emotion = new Emotion { Name = feeling.Name, Strength = feeling.Strength };
    }

    /// <summary>A short line for the causes: "+6 Good company".</summary>
    public static string Line(Moodlet moodlet) => FormattableString.Invariant($"{(moodlet.Value >= 0 ? "+" : "−")}{Math.Abs(Math.Round(moodlet.Value))} {moodlet.Label}");
}
