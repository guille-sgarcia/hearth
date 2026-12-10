using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>goals.ts</summary>
public static class Goals
{
    public static double HorizonMinutes(string horizon) => horizon switch
    {
        "now" => 30,
        "today" => 1440,
        "week" => 1440 * 7,
        "month" => 1440 * 30,
        "year" => 1440 * 365,
        _ => double.PositiveInfinity,
    };

    static readonly string[] HORIZONS = { "now", "today", "week", "month", "year", "life" };

    static double Weight(string horizon) => horizon switch
    {
        "now" => 12, "today" => 9, "week" => 8, "month" => 6, "year" => 5, _ => 4,
    };

    static double Pull(string horizon) => horizon switch
    {
        "now" => 0.85, "today" => 0.7, "week" => 0.55, "month" => 0.4, "year" => 0.3, _ => 0.2,
    };

    public const double GOAL_CAP = 12;

    public static double ClockMinute(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    static List<string> Leans(Agent agent)
    {
        var ranked = new List<(string Action, double Value)>
        {
            ("social", Needs.TraitAxis(agent.Traits.Sociability, 0.5)),
            ("work", Needs.TraitAxis(agent.Traits.Diligence, 0.5)),
            ("fun", Needs.TraitAxis(agent.Traits.Playfulness, 0.5)),
            ("wash", Needs.TraitAxis(agent.Traits.Neatness, 0.5)),
        };
        JsMath.StableSort(ranked, (a, b) =>
        {
            var d = b.Value - a.Value;
            return d != 0 && !double.IsNaN(d) ? d : (string.CompareOrdinal(a.Action, b.Action) < 0 ? -1 : 1);
        });
        return ranked.Select((item) => item.Action).ToList();
    }

    public static string PressingAction(Agent agent)
    {
        var levels = Needs.MotiveLevelsOf(agent);
        var rows = new List<(string Action, double Urge)>
        {
            ("eat", 100 - agent.Needs.Hunger),
            ("sleep", 100 - agent.Needs.Energy),
            ("fun", 100 - levels.Fun),
            ("wash", 100 - levels.Hygiene),
        };
        if (Needs.NeedSetOf(agent) == "wellbeing")
        {
            rows.Add(("social", 100 - agent.Needs.Social));
            rows.Add(("work", 100 - agent.Needs.Purpose));
            rows.Add(("comfort", 100 - levels.Comfort));
        }
        JsMath.StableSort(rows, (a, b) => b.Urge - a.Urge);
        if (rows.Count == 1 || rows[0].Urge - rows[1].Urge > 12) return rows[0].Action;
        var lean = Leans(agent);
        return lean.Count > 0 ? lean[0] : "fun";
    }

    public static List<Goal> SeedGoals(Agent agent, double now)
    {
        var preference = Leans(agent);
        string Chosen(string horizon) => horizon switch
        {
            "now" => PressingAction(agent),
            "today" => preference[0],
            "week" => preference[1],
            "month" => preference[2],
            "year" => preference[3],
            _ => preference[0],
        };
        return HORIZONS.Select((horizon) => new Goal
        {
            Id = $"{agent.Id}:{horizon}",
            Horizon = horizon,
            Action = Chosen(horizon),
            Progress = 0,
            Weight = Weight(horizon),
            Since = now,
        }).ToList();
    }

    public static void MaintainGoals(World world)
    {
        var now = ClockMinute(world);
        foreach (var agent in world.Agents)
        {
            if (agent.Goals == null || agent.Goals.Count == 0)
            {
                agent.Goals = SeedGoals(agent, now);
                continue;
            }
            foreach (var goal in agent.Goals)
            {
                var span = HorizonMinutes(goal.Horizon);
                var expired = double.IsFinite(span) && now - goal.Since >= span;
                var done = goal.Horizon == "now" && goal.Progress >= 1;
                if (!expired && !done) continue;
                goal.Progress = 0;
                goal.Since = now;
                if (goal.Horizon == "now") goal.Action = PressingAction(agent);
            }
        }
    }

    static bool Matches(string goal, string kind) => goal == kind || (goal == "social" && kind == "seek");

    public static double GoalBias(Agent agent, string kind)
    {
        if (agent.Goals == null || agent.Goals.Count == 0) return 0;
        double sum = 0;
        foreach (var goal in agent.Goals)
        {
            if (!Matches(goal.Action, kind)) continue;
            var progress = Math.Max(0, Math.Min(1, goal.Progress));
            sum += goal.Weight * (1 - progress) * Pull(goal.Horizon);
        }
        return Math.Min(GOAL_CAP, sum);
    }

    public static void CreditGoal(Agent agent, string kind)
    {
        foreach (var goal in agent.Goals ?? new List<Goal>())
        {
            if (!Matches(goal.Action, kind)) continue;
            var step = goal.Horizon == "life" ? 0.08 : goal.Horizon == "now" ? 1 : goal.Horizon == "year" ? 0.12 : 0.35;
            goal.Progress = Math.Min(1, goal.Progress + step);
        }
    }
}

/// <summary>study.ts: Adele's reading at the Ash bookcase.</summary>
public static class Study
{
    public const string TRAINING_ROOM_ID = "reading-room";
    public const string TRAINING_ROOM_NAME = "Reading room";
    public const string TRAINING_ROOM_OBJECT = "ash-bookcase";
    public const double TRAINING_ROOM_X = 5.35;
    public const double TRAINING_ROOM_Z = 9.3;
    public const double TRAINING_ROOM_RADIUS = 1.6;
    public const string STUDENT_ID = "adele";
    public const double SKILL_GAIN_PER_MINUTE = 1;
    public const double SKILL_FADE_PER_MINUTE = 0.04;

    public static Skill? ReadingSkill(Agent agent) => agent.Skills?.FirstOrDefault((skill) => skill.Id == "reading" && skill.Part == "page");

    public static bool InTrainingRoom(Agent agent) => JsMath.Hypot(agent.X - TRAINING_ROOM_X, agent.Z - TRAINING_ROOM_Z) <= TRAINING_ROOM_RADIUS;

    public static bool BookcaseOpen(double day, double minute) => BlockLife.ShopOpen("reading-room", day, minute);

    public static double? StudyOffer(World world, Agent agent)
    {
        if (agent.Id != STUDENT_ID || !BookcaseOpen(world.Clock.Day, world.Clock.Minute)) return null;
        if (agent.Needs.Hunger < 40 || agent.Needs.Energy < 35) return null;
        if (InTrainingRoom(agent)) return null;
        var distance = JsMath.Hypot(TRAINING_ROOM_X - agent.X, TRAINING_ROOM_Z - agent.Z);
        return 64 - distance * 0.2;
    }

    static Skill EnsureReading(Agent agent)
    {
        var found = ReadingSkill(agent);
        if (found != null) return found;
        var skill = new Skill { Id = "reading", Part = "page", Tick = 0 };
        agent.Skills = new List<Skill>(agent.Skills ?? new List<Skill>()) { skill };
        return skill;
    }

    public static void PracticeSkill(World world, double simMinutes)
    {
        if (!(simMinutes > 0)) return;
        var teaching = BookcaseOpen(world.Clock.Day, world.Clock.Minute);
        foreach (var agent in world.Agents)
        {
            var present = agent.Id == STUDENT_ID && InTrainingRoom(agent) && teaching;
            if (!present && ReadingSkill(agent) == null) continue;
            var skill = EnsureReading(agent);
            if (present) skill.Tick = Math.Min(100, skill.Tick + simMinutes * SKILL_GAIN_PER_MINUTE);
            else skill.Tick = Math.Max(0, skill.Tick - simMinutes * SKILL_FADE_PER_MINUTE);
        }
    }
}
