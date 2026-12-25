using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Skills that grow with use (Live mode): cooking, talking, writing, logic, handiness, gardening, music, painting and fitness. They live in the agent's
/// existing <see cref="Agent.Skills"/> list beside the reading-room's page skill, with <c>Part = "life"</c>
/// and <see cref="Skill.Tick"/> as points 0..100 (a level each 20). Unlike the page skill they do not fade.
/// </summary>
public static class Skills
{
    public const string PART = "life";
    public static readonly string[] IDS = { "cooking", "charisma", "writing", "logic", "handiness", "gardening", "music", "painting", "fitness" };

    public static bool Known(string id) => Array.IndexOf(IDS, id) >= 0;

    public static string Label(string id) => id switch
    {
        "cooking" => "Cooking",
        "charisma" => "Talking",
        "writing" => "Writing",
        "logic" => "Logic",
        "handiness" => "Handiness",
        "gardening" => "Gardening",
        "music" => "Music",
        "painting" => "Painting",
        "fitness" => "Fitness",
        _ => id,
    };

    public static double Points(Agent agent, string id) =>
        agent.Skills?.FirstOrDefault((s) => s.Id == id && s.Part == PART)?.Tick ?? 0;

    /// <summary>0..5.</summary>
    public static int Level(Agent agent, string id) => (int)Math.Min(5, Math.Floor(Points(agent, id) / 20));

    /// <summary>Practice: points come slower the better one is. Returns true when a level was gained.</summary>
    public static bool Practice(Agent agent, string id, double amount)
    {
        if (!Known(id) || !(amount > 0)) return false;
        var skill = agent.Skills?.FirstOrDefault((s) => s.Id == id && s.Part == PART);
        if (skill == null)
        {
            skill = new Skill { Id = id, Part = PART, Tick = 0 };
            agent.Skills = new List<Skill>(agent.Skills ?? new List<Skill>()) { skill };
        }
        if (Perks.Has(agent, "quick_study")) amount *= Perks.STUDY_RATE;
        var before = Level(agent, id);
        skill.Tick = Math.Min(100, skill.Tick + amount * (1.1 - skill.Tick / 125));
        return Level(agent, id) > before;
    }
}
