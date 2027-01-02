using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// From five to eighteen: joining the lane as a person of their own, school and homework, bedtimes, what is
/// learned beside a parent, and how home life so far goes into who they become (<see cref="Youth"/>).
/// </summary>
public static class Upbringing
{
    public const double SCHOOL_START = 9 * 60, SCHOOL_END = 14.5 * 60;
    const double SET_OUT = 7.6 * 60;
    public const string SCHOOL = "reading-room", HOMEWORK = "Do homework";

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    static bool Minor(Agent agent) => !Grown.Is(agent);

    public static bool SchoolDay(double day) => Calendar.WeekdayIndex(Math.Floor(day)) < 5;

    public static bool AtSchool(Agent agent) => Workplaces.WorkSiteById(SCHOOL) is { } site && Commute.AtWorkplace(agent, site);

    /// <summary>Has school to go to today.</summary>
    internal static bool Pupil(World world, Agent agent) => Minor(agent) && Aging.YearsOf(agent) >= 5 && SchoolDay(world.Clock.Day) && Today(world) is { State: "planned" or "on" };

    static string EventId(double day) => FormattableString.Invariant($"school-{Math.Floor(day)}");

    static Youth? YouthOf(Agent agent) => agent.Life == null ? null : agent.Life.Youth ??= new Youth();

    // ---- joining in, at five

    /// <summary>A little one turns five: they are a resident now, with the same id, a bed and feelings for whoever raised them.</summary>
    internal static void Join(World world, Infant infant)
    {
        var state = Family.StateOf(world);
        var home = Households.HouseholdById(world, infant.HouseholdId);
        if (home == null) return;
        state.Infants.Remove(infant);
        var look = infant.Look ?? Natural.Settle(LookRandom.RandomLook(LookData.CATALOGUE, new RngStream((uint)(Life.Hash(world, infant.Id, "look") * uint.MaxValue)).Next, Family.PersonOf(world, infant.Id)?.Frame is "feminine" or "masculine" ? Family.PersonOf(world, infant.Id)!.Frame : null), infant.Id);
        var agent = Lodging.NewPerson(world, home, infant.Id, infant.Name, look, 5, infant.Traits);
        foreach (var (id, dear) in infant.Dear)
        {
            if (Find(world, id) is not { } other) continue;
            Dear(world, agent, other, Math.Min(1, dear / 40));
        }
        foreach (var other in world.Agents.Where((other) => other.Id != agent.Id && other.HouseholdId == home.Id))
        {
            var mine = SocialModel.Feelings(world, agent.Id, other.Id);
            var theirs = SocialModel.Feelings(world, other.Id, agent.Id);
            foreach (var row in new[] { mine, theirs })
                (row.Friendship, row.Familiarity, row.Closeness, row.Trust) = (Math.Max(row.Friendship, 40), Math.Max(row.Familiarity, 60), Math.Max(row.Closeness, 35), Math.Max(row.Trust, 45));
        }
        if (!state.Infants.Any((other) => other.HouseholdId == home.Id)) Furnish.PackCot(world, home.Id);
        Life.EnsureAgent(world, agent);
        var first = Life.First(agent);
        Life.Tell(world, $"{first} is five, and starts at the reading-room school", new List<string> { agent.Id }, true, "stage", 82, $"{first} turned five: a bed of their own, and school");
        foreach (var parent in Family.GrownAt(world, home.Id)) if (parent.Life != null) Life.AddMoodlet(world, parent, "milestone", $"{first} is growing up so fast", 6, "happy", 1440);
        Family.OnBirthday(world, agent, 5);
        PlanSchool(world);
    }

    /// <summary>What a child and someone who raised them are to each other, by how much of it they did (0 to 1).</summary>
    internal static void Dear(World world, Agent child, Agent other, double warmth)
    {
        var mine = SocialModel.Feelings(world, child.Id, other.Id);
        (mine.Friendship, mine.Familiarity, mine.Closeness, mine.Trust) = (30 + warmth * 50, 60 + warmth * 35, 30 + warmth * 50, 50 + warmth * 40);
        var theirs = SocialModel.Feelings(world, other.Id, child.Id);
        (theirs.Friendship, theirs.Familiarity, theirs.Closeness, theirs.Trust) = (45 + warmth * 40, 60 + warmth * 35, 40 + warmth * 45, 45 + warmth * 20);
        Relationships.ShiftAffinity(world, child.Id, other.Id, 30 + warmth * 40 - Relationships.AffinityBetween(world, child.Id, other.Id));
    }

    // ---- the day

    internal static void NewDay(World world)
    {
        foreach (var agent in world.Agents)
        {
            if (!Minor(agent) || YouthOf(agent) is not { } youth) continue;
            HomeDay(world, agent, youth);
        }
        PlanSchool(world);
    }

    /// <summary>What yesterday was like at home, read from what they remember of it.</summary>
    static void HomeDay(World world, Agent agent, Youth youth)
    {
        var yesterday = world.Clock.Day - 1;
        foreach (var memory in agent.Memory)
        {
            if (memory.Day != yesterday || memory.Kind == null || Find(world, memory.About)?.HouseholdId != agent.HouseholdId) continue;
            if (memory.Slant >= 0.3) youth.Warm += 1;
            else if (memory.Slant <= -0.3 || memory.Kind == "saw_row") youth.Hard += 1;
        }
        // Home and habit bend their nature a little, day by day, their whole childhood long.
        double Bend(double? had, double toward, double by) => Math.Round(Math.Max(0.02, Math.Min(0.98, Needs.TraitAxis(had, 0.5) + (toward - Needs.TraitAxis(had, 0.5)) * by)), 4);
        var grown = Family.GrownAt(world, agent.HouseholdId);
        if (grown.Count == 0) return;
        agent.Traits.Neatness = Bend(agent.Traits.Neatness, grown.Average((a) => Needs.TraitAxis(a.Traits.Neatness, 0.5)), 0.012);
        agent.Traits.Diligence = Bend(agent.Traits.Diligence, youth.Homework >= yesterday ? 0.85 : 0.35, 0.012);
        agent.Traits.Sociability = Bend(agent.Traits.Sociability, youth.Warm >= youth.Hard ? 0.7 : 0.3, 0.008);
    }

    /// <summary>A school day is a happening at the reading room that only its pupils go to.</summary>
    static void PlanSchool(World world)
    {
        var day = Math.Floor(world.Clock.Day);
        if (world.Town == null || !SchoolDay(day) || world.Clock.Minute > SCHOOL_START) return;
        var pupils = world.Agents.Where((agent) => Minor(agent) && Aging.YearsOf(agent) >= 5).Select((agent) => agent.Id).ToList();
        if (pupils.Count == 0) return;
        if (world.Town.Events.FirstOrDefault((item) => item.Id == EventId(day)) is { } planned)
        {
            planned.Invited = pupils;
            return;
        }
        world.Town.Events.Add(new TownEvent
        {
            Id = EventId(day), Kind = "school", Title = "At school", Place = "The reading room", Venue = SCHOOL, X = 130.0, Z = 6.1, Radius = 1.7,
            Day = day, Start = SCHOOL_START, End = SCHOOL_END, Indoors = true, Invited = pupils,
        });
        world.Town.Revision++;
    }

    static TownEvent? Today(World world) => Happenings.EventById(world, EventId(world.Clock.Day));

    internal static void Tick(World world, double minute)
    {
        var ofDay = ((minute % 1440) + 1440) % 1440;
        var school = SchoolDay(world.Clock.Day) ? Today(world) : null;
        var beside = Math.Floor(minute) % 5 == 0;
        foreach (var agent in world.Agents)
        {
            if (!Minor(agent) || agent.Life == null) continue;
            if (school != null) SchoolRun(world, agent, school, ofDay);
            if (beside && ofDay >= 6 * 60) AtHome(world, agent, minute);
        }
    }

    static void SchoolRun(World world, Agent agent, TownEvent school, double ofDay)
    {
        var youth = YouthOf(agent)!;
        if (ofDay >= SCHOOL_END)
        {
            if (youth.Schooled < world.Clock.Day) Marked(world, agent, youth, school);
            if (ofDay < SCHOOL_END + 240 && agent.Role != "player" && AtSchool(agent) && Autonomy.MayThink(world, agent)) Actions.Travel(world, agent, CommuteAim.Home());
            return;
        }
        if (agent.Role == "player")
        {
            // The player sends themselves; once there they take their place.
            if (ofDay == 8 * 60) Actions.Notify(world, "School starts at nine");
            if (ofDay >= SCHOOL_START - 30 && AtSchool(agent) && Consent.Yields(agent, Consent.Breaks.Wish)) Sit(world, agent, school);
            return;
        }
        // Something from home in their bag, for noon or for whoever skipped breakfast.
        if (youth.Lunch != world.Clock.Day && AtSchool(agent) && (ofDay >= 12 * 60 || agent.Needs.Hunger < 30))
        {
            youth.Lunch = world.Clock.Day;
            agent.Needs.Hunger = Needs.ClampNeed(agent.Needs.Hunger + 50);
        }
        // (What the player has told them comes first, and school after it.)
        if (ofDay < SET_OUT || ofDay > SCHOOL_END - 60 || !Autonomy.MayThink(world, agent) || !Consent.Yields(agent, Consent.Breaks.Wish) && !Consent.Waits(world, agent)) return;
        if (AtSchool(agent)) Sit(world, agent, school);
        // (Late for breakfast is late for school: an hour on the ferry with nothing inside them is worse.)
        else if (agent.Needs.Hunger > 35 || ofDay > 9.5 * 60 && agent.Needs.Hunger > 18) Actions.Travel(world, agent, CommuteAim.Work(SCHOOL));
    }

    /// <summary>In class in school hours: whatever else comes to mind waits (for <see cref="Decisions"/>).</summary>
    internal static Intent? InClass(World world, Agent agent)
    {
        if (!Family.On(world) || Grown.Is(agent) || world.Clock.Minute < SET_OUT || world.Clock.Minute >= SCHOOL_END || !AtSchool(agent)) return null;
        return SchoolDay(world.Clock.Day) && Today(world) is { State: "planned" or "on" } school ? new Intent { Type = "event", EventId = school.Id } : null;
    }

    /// <summary>In class, or out of the house in school hours and as good as there.</summary>
    internal static bool Out(World world, Agent agent) => Family.On(world) && !Grown.Is(agent) && world.Clock.Minute >= SET_OUT && world.Clock.Minute < SCHOOL_END
        && SchoolDay(world.Clock.Day) && Today(world) is { State: "planned" or "on" } && !Commute.AtHome(agent);

    static void Sit(World world, Agent agent, TownEvent school)
    {
        if (school.State is not ("planned" or "on")) return;
        var posture = agent.Channels?.Posture;
        if (posture is { Type: "linger" } || Channels.LiveTalk(agent) != null || posture?.Type == "go" && posture.Next?.Type is "idle") return;
        Actions.BeginEvent(world, agent, new Intent { Type = "event", EventId = school.Id });
    }

    /// <summary>A line on how someone young is doing: "10, a child · doing well at school · homework to do".</summary>
    public static string Report(World world, Agent agent)
    {
        var parts = new List<string> { FormattableString.Invariant($"{Math.Floor(Aging.YearsOf(agent)):0}") };
        if (agent.Life?.Youth is { SchoolDays: > 0 } youth) parts.Add(youth.Grade >= 75 ? "top of the class" : youth.Grade >= 55 ? "doing well at school" : youth.Grade >= 30 ? "getting by at school" : "behind at school");
        if (AtSchool(agent) && SchoolDay(world.Clock.Day) && world.Clock.Minute < SCHOOL_END) parts.Add("at school");
        else if (HasHomework(world, agent)) parts.Add("homework to do");
        return string.Join(" · ", parts);
    }

    public static bool CanSend(World world, Agent agent) =>
        Minor(agent) && Aging.YearsOf(agent) >= 5 && Today(world) != null && world.Clock.Minute >= 6.5 * 60 && world.Clock.Minute < SCHOOL_END - 60 && !AtSchool(agent) && agent.Action?.Type != "ride";

    /// <summary>The player's child is sent off to school (the family panel's button).</summary>
    public static bool Send(World world, string id)
    {
        if (Find(world, id) is not { } agent || !CanSend(world, agent)) return false;
        Actions.Travel(world, agent, CommuteAim.Work(SCHOOL));
        return true;
    }

    /// <summary>The bell at half past two: was it a day at school, and how is it going?</summary>
    static void Marked(World world, Agent agent, Youth youth, TownEvent school)
    {
        youth.Schooled = world.Clock.Day;
        var there = Happenings.Stayed(school, agent.Id) >= 90;
        var name = Life.First(agent);
        if (!there)
        {
            youth.Grade = Math.Max(0, youth.Grade - 5);
            Life.AddMoodlet(world, agent, "school", "Missed school", -3, "tense", 300);
            foreach (var parent in Family.GrownAt(world, agent.HouseholdId)) if (parent.Life != null) Life.AddMoodlet(world, parent, "school", $"{name} missed school", -3, "tense", 300);
            if (Family.Played(world, agent.HouseholdId)) Actions.Notify(world, $"{name} missed school");
            return;
        }
        youth.SchoolDays += 1;
        var was = youth.Grade;
        var prepared = youth.Homework >= world.Clock.Day - 3;
        var diligence = Needs.TraitAxis(agent.Traits.Diligence, 0.5);
        youth.Grade = Math.Max(0, Math.Min(100, youth.Grade + (prepared ? 2.5 : -2) + (diligence - 0.5) * 3 + (agent.Needs.Energy < 35 ? -1.5 : 0) + (Life.Hash(world, agent.Id, "mark", world.Clock.Day) - 0.5) * 4));
        if (Skills.Practice(agent, "logic", 1.5)) LiveOffers.LevelUp(world, agent, "logic");
        agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + 30);
        var (label, value, emotion) = youth.Grade >= was + 1 ? ("A good day at school", 5.0, "happy") : youth.Grade < was - 1 ? ("School was hard today", agent.Life!.Fears.Contains("school") ? -8.0 : -4.0, "sad") : ("School is out", 2.0, "content");
        Life.AddMoodlet(world, agent, "school", label, value, emotion, 360);
        foreach (var (edge, up) in new[] { (75.0, true), (30.0, false) })
        {
            if (up ? was >= edge || youth.Grade < edge : was < edge || youth.Grade >= edge) continue;
            Life.Remember(world, agent, "school", up ? "Top of the class this term" : "Fell behind at school", null, up ? 0.7 : -0.5, 52);
            foreach (var parent in Family.GrownAt(world, agent.HouseholdId))
                if (parent.Life != null) Life.AddMoodlet(world, parent, "school", up ? $"Proud of {name}" : $"Worried about {name}'s schoolwork", up ? 6 : -4, up ? "happy" : "tense", 720);
            Journal.Note(world, "school", 60, up ? $"{name} is doing very well at school" : $"{name} has fallen behind at school", agent.Id);
        }
    }

    // ---- at home

    static readonly Dictionary<string, (string Skill, string What)> TEACHES = new()
    {
        ["cook"] = ("cooking", "to cook"), [LiveOffers.WRITE] = ("writing", "to write"), [LiveOffers.STUDY] = ("logic", "to think a thing through"),
    };

    /// <summary>Every five minutes at home, awake: what the grown-ups are doing rubs off, good and bad.</summary>
    static void AtHome(World world, Agent agent, double minute)
    {
        if (!Commute.AtHome(agent) || SocialModel.PostureOf(agent) == "sleep") return;
        var youth = YouthOf(agent)!;
        foreach (var other in world.Agents)
        {
            if (other.HouseholdId != agent.HouseholdId || !Grown.Is(other) || other.Action is not { } action) continue;
            var key = action.Clip == "cook" ? "cook" : action.Label;
            if (action.Type != "use" || action.Stage != "hold" || key == null || !TEACHES.TryGetValue(key, out var lesson)) continue;
            if (Math.Abs(other.X - agent.X) + Math.Abs(other.Z - agent.Z) > 6) continue;
            var times = youth.Beside[lesson.Skill] = (youth.Beside.TryGetValue(lesson.Skill, out var had) ? had : 0) + 1;
            if (Skills.Practice(agent, lesson.Skill, 0.8)) LiveOffers.LevelUp(world, agent, lesson.Skill);
            if (times is 3 or 25)
            {
                youth.Warm += 1;
                Life.Remember(world, agent, "taught", $"Learned {lesson.What} beside {Life.First(other)}", other.Id, 0.6, times == 3 ? 46 : 58);
                Life.Remember(world, other, "taught", $"{Life.First(agent)} learned {lesson.What} beside me", agent.Id, 0.55, 44);
                SocialModel.Nudge(world, agent.Id, other.Id, ("closeness", 4), ("respect", 4));
                SocialModel.Nudge(world, other.Id, agent.Id, ("closeness", 4));
                Journal.Note(world, "taught", 50, $"{Life.First(agent)} is learning {lesson.What} beside {Life.First(other)}", agent.Id, other.Id);
            }
            break;
        }
        // Raised voices in the next room.
        var row = world.Society?.Groups.FirstOrDefault((group) => group.Tone is "fight" or "breakup" && group.MemberIds.Count(id => Find(world, id) is { } one && one.HouseholdId == agent.HouseholdId && Grown.Is(one)) >= 2);
        if (row == null || row.MemberIds.Contains(agent.Id) || agent.Life!.Moodlets.Any((item) => item.Id == "shouting")) return;
        var names = row.MemberIds.Select((id) => Find(world, id)).Where((one) => one != null && one.HouseholdId == agent.HouseholdId).Select((one) => Life.First(one!)).ToList();
        youth.Hard += 1;
        Life.AddMoodlet(world, agent, "shouting", $"{Journal.And(names)} were shouting", agent.Life.Fears.Contains("rows") ? -13 : -8, "tense", 240);
        Life.Remember(world, agent, "saw_row", $"{Journal.And(names)} shouted at each other at home", row.MemberIds[0], -0.6, 48);
    }

    /// <summary>What someone young chooses among: homework, and an early bed (<see cref="Rhythm"/> has the bed).</summary>
    internal static void Offer(World world, Agent agent, Action<double, Intent> consider)
    {
        if (!Minor(agent) || agent.Life == null) return;
        var ofDay = world.Clock.Minute;
        var youth = YouthOf(agent)!;
        if (youth.Schooled != world.Clock.Day || youth.Homework >= world.Clock.Day || ofDay < 15.5 * 60 || ofDay > 20.5 * 60) return;
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || obj.Unreachable == true || ObjectActions.ReservedBy(world, obj.Id, agent.Id)) continue;
            var fixture = ObjectActions.FixtureOf(obj);
            if (fixture is not ("desk" or "table" or "bed")) continue;
            consider(26 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 26 + (ofDay - 15.5 * 60) * 0.05 + (fixture == "desk" ? 6 : fixture == "table" ? 4 : 0), Intent.Use("work", obj.Id, "homework"));
        }
    }

    internal static bool HasHomework(World world, Agent agent) => Minor(agent) && agent.Life?.Youth is { } youth && youth.Schooled >= world.Clock.Day - 2 && youth.Schooled > youth.Homework;

    public static void HomeworkDone(World world, Agent agent)
    {
        if (!Minor(agent) || YouthOf(agent) is not { } youth) return;
        youth.Homework = world.Clock.Day;
        youth.HomeworkDays += 1;
        youth.Grade = Math.Min(100, youth.Grade + 1);
        if (Skills.Practice(agent, "logic", 2)) LiveOffers.LevelUp(world, agent, "logic");
        Life.AddMoodlet(world, agent, "homework", "Homework is done", 3, "content", 240);
        Wants.Fulfil(world, agent, (want) => want.Kind == "study");
        LifeGoals.NoteStudied(world, agent);
        // A grown-up at home with the time and the heart for it sits down too.
        var helper = Family.GrownAt(world, agent.HouseholdId)
            .Where((other) => Commute.AtHome(other) && SocialModel.PostureOf(other) is not ("sleep" or "work" or "wash") && Life.Hash(world, other.Id, "help", world.Clock.Day) < 0.3 + Needs.TraitAxis(other.Traits.Diligence, 0.5) * 0.4)
            .OrderByDescending((other) => Family.Fondness(world, other, agent.Id)).FirstOrDefault();
        if (helper == null) return;
        youth.Helped += 1;
        youth.Warm += 1;
        SocialModel.Nudge(world, agent.Id, helper.Id, ("closeness", 2), ("trust", 2), ("friendship", 2));
        SocialModel.Nudge(world, helper.Id, agent.Id, ("closeness", 2), ("friendship", 1));
        Life.AddMoodlet(world, helper, "helped", $"Helped {Life.First(agent)} with homework", 4, "content", 240);
        if (youth.Helped is 1 or 5 or 15) Life.Remember(world, agent, "helped", $"{Life.First(helper)} helped me with my homework", helper.Id, 0.5, 42);
    }

    /// <summary>Two played together: the young one's fun, and a friendship.</summary>
    public static void Played(World world, Agent a, Agent b)
    {
        foreach (var (me, other) in new[] { (a, b), (b, a) })
        {
            if (me.Motives is { } motives) motives.Fun = Needs.ClampNeed(motives.Fun + (Minor(me) ? 28 : 14));
            SocialModel.Nudge(world, me.Id, other.Id, ("friendship", Minor(me) ? 4 : 2), ("familiarity", 3), ("closeness", 1));
            if (me.Life == null) continue;
            Life.AddMoodlet(world, me, "played", $"Played with {Life.First(other)}", 5, "happy", 240);
            if (!Minor(me)) continue;
            var youth = YouthOf(me)!;
            youth.Played += 1;
            if (other.HouseholdId == me.HouseholdId && Grown.Is(other)) youth.Warm += 0.5;
            if (youth.Played is 1 or 8 or 24) Life.Remember(world, me, "played", $"{Life.First(other)} and I played until it got dark", other.Id, 0.6, 46);
        }
    }

    /// <summary>Bedtime for someone young, in minutes of the evening: eight for a child, half past nine for a teen.</summary>
    public static double? Bedtime(Agent agent) => Minor(agent) ? Aging.YearsOf(agent) < 13 ? 20 * 60 : 21.5 * 60 : null;

    public static double? Waking(World world, Agent agent, double day) =>
        !Family.On(world) || !Minor(agent) ? null : SchoolDay(day) ? 6.75 * 60 : 7.5 * 60 + (Aging.YearsOf(agent) >= 13 ? 75 : 0);

    /// <summary>What someone young may choose for themselves: no jobs, no errands after dark for a child, school in school hours.</summary>
    internal static bool Allows(World world, Agent agent, Intent intent)
    {
        if (Grown.Is(agent) || !Family.On(world)) return true;
        if (intent.Type is "job" or "tend") return false;
        if (Bedtime(agent) is not { } bed || world.Clock.Minute < bed - 60 && world.Clock.Minute >= 6 * 60) return true;
        if (intent.Type == "visit") return false;
        if (intent.Type == "seek") return Find(world, intent.PartnerId) is { } other && Commute.AtHome(agent) && other.HomeChunkId == agent.HomeChunkId && Commute.AtHome(other);
        if (intent.Type == "event") return Happenings.EventById(world, intent.EventId)?.Venue == agent.HomeChunkId;
        return intent.Type is "wander" ? !Commute.AtHome(agent) : world.Objects.FirstOrDefault((obj) => obj.Id == intent.ObjectId) is not { } used || used.ChunkId == agent.HomeChunkId;
    }

    // ---- eighteen

    /// <summary>Grown up: the childhood they had goes with them.</summary>
    public static void ComeOfAge(World world, Agent agent)
    {
        if (agent.Life is not { } life) return;
        if (Family.PersonOf(world, agent.Id) is { } person) person.Grew = world.Clock.Day;
        var youth = life.Youth;
        life.Youth = null;
        var name = Life.First(agent);
        if (youth == null) return;
        if (LifeGoals.Current(agent) is "school" or "playmates") LifeGoals.Choose(world, agent, null);
        var parents = Family.PersonOf(world, agent.Id)?.Parents.Select((id) => Find(world, id)).Where((one) => one != null).Select((one) => one!).ToList() ?? new();
        var warm = youth.Warm >= youth.Hard * 1.5;
        var about = parents.OrderByDescending((parent) => Family.Fondness(world, agent, parent.Id)).FirstOrDefault()?.Id;
        Life.Remember(world, agent, "childhood", warm ? "I grew up in a home where people looked out for each other" : "Home was not always easy, growing up", about, warm ? 0.8 : -0.4, 78);
        life.Fears.RemoveAll((fear) => fear is "leftout" or "rows" or "school" or "dark");
        if (!warm && !life.Fears.Contains("alone") && life.Fears.Count < 2) life.Fears.Add("alone");
        if (youth.Grade >= 70) agent.Traits.Diligence = Math.Min(0.95, agent.Traits.Diligence + 0.06);
        foreach (var parent in parents) if (parent.Life != null) Life.Remember(world, parent, "child", $"{name} is all grown up", agent.Id, 0.7, 64);
    }
}
