using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Something the next rung asks for, and whether it is there yet.</summary>
public sealed record WorkNeed(string Label, bool Done);

/// <summary>A place taking somebody on this week.</summary>
public sealed record WorkOpening(string CareerId, string Place, string Title, double Marks, double Start, double End, string Skill, double Chance, string Why);

/// <summary>A way to go about a shift, and what it does.</summary>
public sealed record WorkWay(string Id, string Label, string Effect);

/// <summary>
/// Working lives. Each paid minute at one's own job counts toward how the day went: rested, fed, in good heart
/// and good at the thing it is about makes a good day, and so does choosing how to go about it. At closing the day
/// is settled: standing, the boss's view and the crew's move by it. Good weeks lead up the ladder, bad ones to a warning, a last
/// warning and the door. Whoever is out of work, or tired of theirs, can ask at the places that are hiring; the
/// stall always has room, so nobody is ever without a way back.
/// <para>Only in a game with the day's costs (<see cref="On"/>). Children and teens never work.</para>
/// </summary>
public static partial class Careers
{
    public static bool On(World world) => HomePurse.Costs(world);

    /// <summary>Who runs a workplace, who works beside you there, and the two skills it is about.</summary>
    public sealed record Crew(string Boss, string Mate, string Main, string Second);

    static readonly Dictionary<string, Crew> CREWS = new()
    {
        [Police] = new("Nell", "Kit", "logic", "charisma"),
        ["harbor-clerk"] = new("Berrin", "Cal", "writing", "charisma"),
        ["print-shop"] = new("Lorne", "Wes", "writing", "handiness"),
        ["stall-keeper"] = new("Bram", "Moll", "charisma", "cooking"),
        ["bakery"] = new("Odile", "Pim", "cooking", "fitness"),
        ["ferry"] = new("Hask", "Jory", "fitness", "charisma"),
        ["dye-works"] = new("Ilse", "Rue", "painting", "fitness"),
        ["orchard"] = new("Corin", "Tam", "gardening", "fitness"),
        ["kiln-tender"] = new("Dagny", "Esk", "handiness", "painting"),
        ["clinic"] = new("Amsel", "Linnet", "charisma", "logic"),
        ["reading-room"] = new("Petra", "Fenn", "writing", "logic"),
    };

    static CareerStep Rung(string id, string title, double marks) => new() { Id = id, Title = title, Marks = marks, BlockSimSeconds = 3600, BlocksToPromote = null };

    /// <summary>The rungs above the catalogue's for the careers it stops short in. The economy never sees them: it keeps its own last rung.</summary>
    static readonly Dictionary<string, CareerStep[]> MORE = new()
    {
        ["print-shop"] = new[] { Rung("press-foreman", "Press foreman", 10) },
        ["stall-keeper"] = new[] { Rung("stall-buyer", "Stall buyer", 5), Rung("stall-partner", "Stall partner", 8), Rung("organiser", "Market organiser", 10), Rung("chair", "Market chair", 13) },
        ["orchard"] = new[] { Rung("row-keeper", "Row keeper", 7), Rung("orchard-steward", "Orchard steward", 10) },
        ["kiln-tender"] = new[] { Rung("glazer", "Glazer", 9), Rung("kiln-master", "Kiln master", 12) },
        ["clinic"] = new[] { Rung("ward-keeper", "Ward keeper", 10), Rung("clinic-steward", "Clinic steward", 13), Rung("rounds-lead", "Rounds lead", 15), Rung("clinic-director", "Clinic director", 17) },
        ["reading-room"] = new[] { Rung("cataloguer", "Cataloguer", 8), Rung("head-reader", "Head reader", 11) },
    };

    public static readonly WorkWay[] WAYS =
    {
        new("steady", "Steady", "A plain day's work"),
        new("push", "Push hard", "Better days and a happier boss, for more tiredness and less fun"),
        new("easy", "Go easy", "Home fresher, but the work shows it"),
        new("help", "Help the crew", "The crew thinks more of them"),
        new("learn", "Watch and learn", "Skills come on twice as fast"),
    };

    const double ABSENT = -2.5, WARN_AT = -3, LAST_AT = -5, OUT_AT = -7;
    public const double WORK_PRACTICE = 0.5;

    // ---- the ladder --------------------------------------------------------------------------------

    public static Career? CareerOf(string careerId)
    {
        if (careerId == Police) return PoliceCareer;
        foreach (var career in Catalog.CAREERS) if (career.Id == careerId) return career;
        return null;
    }

    public static Crew? CrewOf(string careerId) => CREWS.TryGetValue(careerId, out var crew) ? crew : null;

    public static int Rungs(string careerId) => (CareerOf(careerId)?.Steps.Count ?? 0) + (MORE.TryGetValue(careerId, out var more) ? more.Length : 0);

    public static CareerStep? StepAt(string careerId, double rung)
    {
        if (CareerOf(careerId) is not { Steps.Count: > 0 } career) return null;
        var at = (int)Math.Clamp(rung, 0, Rungs(careerId) - 1);
        return at < career.Steps.Count ? career.Steps[at] : MORE[careerId][at - career.Steps.Count];
    }

    public static Employment? JobOf(World world, string agentId)
    {
        if (world.Economy == null) return null;
        foreach (var home in world.Economy.Households)
            foreach (var job in home.Employments) if (job.CharacterId == agentId) return job;
        return null;
    }

    /// <summary>Rungs held above the catalogue's last.</summary>
    public static double Above(World world, string agentId) => On(world) ? Life.Find(world, agentId)?.Life?.Work?.Above ?? 0 : 0;

    /// <summary>An hour's pay where they stand now.</summary>
    public static double HourPay(World world, Agent agent) =>
        JobOf(world, agent.Id) is { } job && StepAt(job.CareerId, Life.JobStep(world, agent.Id)) is { } step ? Life.WageOf(agent, step) : 0;

    /// <summary>The rung added here that pays this person, when they stand on one.</summary>
    public static CareerStep? PaidAbove(World world, string agentId, Career career)
    {
        if (!(Above(world, agentId) > 0) || JobOf(world, agentId) is not { } job || job.CareerId != career.Id) return null;
        return StepAt(career.Id, job.StepIndex + Above(world, agentId));
    }

    /// <summary>The job a person holds now, where the lane's first list (<see cref="Jobs.JobFor"/>) may be out of date.</summary>
    public static LaneJob? JobNow(World world, string agentId)
    {
        if (!On(world)) return Jobs.JobFor(agentId);
        var job = JobOf(world, agentId);
        var site = job == null ? null : SiteOf(job.CareerId);
        return site == null ? null : new LaneJob(agentId, job!.CareerId, site.Id);
    }

    /// <summary>Whoever holds the job at a workplace (the first of two).</summary>
    public static string? HolderOf(World world, string workplaceId)
    {
        if (!On(world)) return LaneJobs.LANE_JOBS.FirstOrDefault((job) => job.WorkplaceId == workplaceId)?.CharacterId;
        var careerId = Workplaces.WorkSiteById(workplaceId)?.CareerId;
        foreach (var home in world.Economy.Households)
            foreach (var job in home.Employments) if (job.CareerId == careerId) return job.CharacterId;
        return null;
    }

    static WorkSite? SiteOf(string careerId)
    {
        foreach (var site in Workplaces.AllSites) if (site.CareerId == careerId) return site;
        return null;
    }

    static string Lower(string text) => text.Length > 0 ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    // ---- a day at work -----------------------------------------------------------------------------

    static WorkBook Book(World world, Agent agent) => agent.Life!.Work ??= new WorkBook { Since = Math.Floor(world.Clock.Day) };

    /// <summary>How well they are working this minute, about 0.2 to 1.</summary>
    public static double EffortNow(World world, Agent agent, string careerId)
    {
        var life = agent.Life!;
        var crew = CrewOf(careerId);
        var rung = Life.JobStep(world, agent.Id);
        var effort = 0.5 + (agent.Needs.Energy - 50) / 100 * 0.3 + Math.Clamp(life.Mood, -50, 50) / 50 * 0.12 + (Needs.TraitAxis(agent.Traits.Diligence, 0.5) - 0.5) * 0.2;
        if (agent.Needs.Hunger < 25) effort -= 0.1;
        if (crew != null) effort += Skills.Level(agent, crew.Main) * 0.06 + Skills.Level(agent, crew.Second) * 0.025;
        effort -= Math.Max(0, rung) * (careerId == Police ? 0.035 : careerId is "clinic" or "stall-keeper" ? 0.045 : 0.07);
        effort += (life.Work?.Crew ?? 0) / 100 * 0.05;
        effort += life.Work?.Way switch { "push" => 0.14, "easy" => -0.14, "help" => -0.04, "learn" => -0.04, _ => 0 };
        return Math.Clamp(effort, 0, 1);
    }

    /// <summary>Minutes worked at a career's place, from the pay clock. Only one's own job counts.</summary>
    public static void Worked(World world, Agent agent, string careerId, double minutes)
    {
        if (!(minutes > 0) || !On(world) || agent.Life == null || LifeStages.Young(agent.Life.Stage)) return;
        if (JobOf(world, agent.Id)?.CareerId != careerId) return;
        var today = Math.Floor(world.Clock.Day);
        var book = Book(world, agent);
        if (book.At != null && (book.At != careerId || book.Day != today)) Settle(world, agent);
        if (book.At == null)
        {
            if (book.Closed == today) return;
            (book.At, book.Day, book.Minutes, book.Effort, book.Pace) = (careerId, today, 0, 0, 0.5);
        }
        book.Minutes += minutes;
        book.Effort += minutes * (book.Pace ?? EffortNow(world, agent, careerId));
        if (CrewOf(careerId) is { } crew)
        {
            var pace = WORK_PRACTICE * minutes / 60 * (book.Way == "learn" ? 2 : 1);
            if (Skills.Practice(agent, crew.Main, pace)) LiveOffers.LevelUp(world, agent, crew.Main);
            if (careerId == Police && Skills.Practice(agent, "fitness", pace * 0.5)) LiveOffers.LevelUp(world, agent, "fitness");
            if (Skills.Practice(agent, crew.Second, pace * (careerId == Police ? 0.75 : 0.4))) LiveOffers.LevelUp(world, agent, crew.Second);
        }
        if (book.Way == "push")
        {
            agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy - 0.03 * minutes);
            if (agent.Motives is { } side) side.Fun = Needs.ClampNeed(side.Fun - 0.03 * minutes);
        }
        else if (book.Way == "easy") agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy + 0.03 * minutes);
        else if (book.Way == "help") agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + 0.03 * minutes);
        // Someone fit is less worn out by the same day.
        agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy + 0.006 * Skills.Level(agent, "fitness") * minutes);
        WorkMoments.Tick(world, agent, book);
    }

    /// <summary>Once a life minute, after the moods: how the work goes until the next. (Kept, so a day read back from a save goes on to the same score.)</summary>
    internal static void Pace(World world, Agent agent)
    {
        if (agent.Life?.Work is not { } book) return;
        book.Pace = book.At is { } at ? EffortNow(world, agent, at) : null;
    }

    static double DayMinutes(string careerId) => CareerOf(careerId) is { } career ? (career.ShiftEndSeconds - career.ShiftStartSeconds) / 60 : 480;

    static double Closing(string careerId) => CareerOf(careerId) is { } career ? career.ShiftEndSeconds / 60 : 1080;

    public static string ScoreWord(double score) => score switch { < 0.35 => "poor", < 0.5 => "so-so", < 0.68 => "good", _ => "very good" };

    /// <summary>How the open shift is going, or null between shifts.</summary>
    public static double? Going(Agent agent) => agent.Life?.Work is { At: not null, Minutes: > 0 } book ? book.Effort / book.Minutes : null;

    /// <summary>The day at work is over: what it does to standing, the boss, the crew and the purse.</summary>
    static void Settle(World world, Agent agent)
    {
        var life = agent.Life!;
        var book = life.Work!;
        var careerId = book.At!;
        (book.At, book.Ask, book.AskUntil) = (null, null, null);
        book.Closed = book.Day;
        if (!(book.Minutes > 0)) return;
        var rung = Math.Max(0, Life.JobStep(world, agent.Id));
        var share = Math.Clamp(book.Minutes / DayMinutes(careerId), 0, 1);
        // A trusted hand may keep their own hours a little.
        var missing = Math.Max(0, 1 - share - (rung >= 2 ? 0.2 : 0.08));
        var score = book.Effort / book.Minutes - missing * 0.5;
        if (agent.Role == "player" && SiteOf(careerId) is { } site && Duties.DutyPostOf(world, site.Id) is { Attendance: "follow", Choice.Length: > 0 }) score += 0.06;
        score = Math.Clamp(score, 0, 1);
        RecordExperience(agent, book, careerId, rung, share, score);
        book.Shifts.Add(new ShiftNote { Day = book.Day, Career = careerId, Score = Math.Round(score, 3) });
        if (book.Shifts.Count > 10) book.Shifts.RemoveAt(0);
        var over = score - 0.5;
        life.Standing = Math.Clamp(life.Standing + Math.Clamp(over * 8, -4, 2), -12, 12);
        book.Boss = Math.Clamp(book.Boss + over * 28, -100, 100);
        var kind = (Needs.TraitAxis(agent.Traits.Sociability, 0.5) - 0.5) * 3 + Math.Clamp(life.Mood, -50, 50) / 50 + Skills.Level(agent, "charisma") * 0.4;
        book.Crew = Math.Clamp(book.Crew * 0.98 + kind + (book.Way == "help" ? 6 : book.Way == "push" ? -0.5 : book.Way == "easy" ? -2 : 0.5), -100, 100);
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.Life == null || JobOf(world, other.Id)?.CareerId != careerId) continue;
            SocialModel.Nudge(world, agent.Id, other.Id, ("familiarity", 2), ("friendship", kind >= 0 ? 1 : -1));
        }
        var place = Life.WorkName(careerId);
        var crew = CrewOf(careerId);
        if (score >= 0.68)
        {
            Life.AddMoodlet(world, agent, "work-day", "A very good day at work", 4, "happy", 360);
            // A boss who is pleased shows it now and then: an hour's pay over.
            if (book.Boss >= 30 && StepAt(careerId, rung) is { } step && Life.Hash(world, agent.Id, "bonus", book.Day) < 0.25)
            {
                Link.DepositWage(world, agent, step.Marks);
                Feedback.Money(world, agent.Id, step.Marks, "A little extra");
                Life.Remember(world, agent, "bonus", $"{crew?.Boss ?? "The boss"} paid a little extra for good work", null, 0.5, 34);
            }
        }
        else if (score < 0.35) Life.AddMoodlet(world, agent, "work-day", "A poor day at work", -4, "tense", 360);
        if (agent.Role == "player") Actions.Notify(world, $"A {ScoreWord(score)} day at the {place}");
        Reckon(world, agent, careerId, "the work was not good enough");
    }

    /// <summary>Warnings and the door, by standing. A boss who likes them waits a little longer.</summary>
    static void Reckon(World world, Agent agent, string careerId, string cause)
    {
        var life = agent.Life!;
        var book = Book(world, agent);
        var boss = CrewOf(careerId)?.Boss ?? "The boss";
        var place = Life.WorkName(careerId);
        if (life.Standing >= 1 && book.Warned > 0)
        {
            book.Warned = 0;
            Life.Remember(world, agent, "work_word", $"Back in good standing at the {place}", null, 0.4, 34);
        }
        var patience = book.Boss >= 30 ? 1.5 : 0;
        if (life.Standing <= OUT_AT - patience && book.Warned >= 2)
        {
            Life.LoseJob(world, agent, place, cause);
            return;
        }
        var due = life.Standing <= LAST_AT - patience ? 2 : life.Standing <= WARN_AT - patience ? 1 : 0;
        if (due <= book.Warned) return;
        // A word first, then the last warning, then the door: never two steps at once.
        book.Warned = due = (int)book.Warned + 1;
        Life.Remember(world, agent, "warned", due == 2 ? $"{boss} gave a last warning at the {place}" : $"{boss} had a word about the {place}: {cause}", null, -0.6, due == 2 ? 62 : 48);
        Life.AddMoodlet(world, agent, "warned", due == 2 ? "One more and the job goes" : "Warned at work", due == 2 ? -8 : -5, "tense", 1440);
        if (agent.Role == "player" || due == 2)
            Life.Tell(world, $"{boss} {(due == 2 ? "gave" : "warned")} {Life.First(agent)}{(due == 2 ? " a last warning" : "")} at the {place}: {cause}", new List<string> { agent.Id }, agent.Role == "player", "work", 46);
    }

    /// <summary>A shift was missed outright (the life layer has taken the standing): a word is had before the door.</summary>
    internal static void Missed(World world, Agent agent)
    {
        if (!On(world) || agent.Life == null || JobOf(world, agent.Id) is not { } job) return;
        var book = Book(world, agent);
        book.Closed = Math.Floor(world.Clock.Day);
        (book.At, book.Ask, book.AskUntil) = (null, null, null);
        book.Boss = Math.Max(-100, book.Boss - 5);
        Reckon(world, agent, job.CareerId, "a shift was missed");
    }

    /// <summary>The job is gone or changed: what was thought of them there goes with it.</summary>
    internal static void Forget(Agent agent)
    {
        if (agent.Life?.Work is not { } book) return;
        (book.At, book.Above, book.Boss, book.Crew, book.Warned, book.Ask, book.AskUntil) = (null, 0, 0, 0, 0, null, null);
        book.Experience = null;
        WorkWear.Off(agent);
    }

    // ---- going up ----------------------------------------------------------------------------------

    static (int Skill, double Boss, double Days) Asks(double rung) => rung <= 1 ? (1, 6, 5) : rung <= 2 ? (3, 32, 9) : rung == 3 ? (4, 44, 11) : (5, 58, 14);

    /// <summary>What the next rung asks for, or empty at the top or out of work.</summary>
    public static List<WorkNeed> NextNeeds(World world, Agent agent)
    {
        var list = new List<WorkNeed>();
        if (!On(world) || agent.Life == null || JobOf(world, agent.Id) is not { } job || CrewOf(job.CareerId) is not { } crew) return list;
        var next = Life.JobStep(world, agent.Id) + 1;
        if (next >= Rungs(job.CareerId)) return list;
        var (skill, boss, days) = job.CareerId == Police ? PoliceAsks(next) : Asks(next);
        // Posts come up for review at different times. Show the actual wait in
        // NextNeeds so the date on the card and the automatic decision agree.
        var review = Life.Hash(world, agent.Id, job.CareerId + ":review", next);
        days += Math.Floor(review * 9) + (Disposition.Has(agent, "lazy") ? 1 : Disposition.Has(agent, "ambitious") ? -1 : 0);
        var life = agent.Life;
        list.Add(new($"{Skills.Label(crew.Main)} level {skill}", Skills.Level(agent, crew.Main) >= skill));
        if (job.CareerId == Police)
        {
            if (PolicePostTaken(world, next)) list.Add(new($"Waiting for the {StepAt(Police, next)!.Title} post to open", false));
            var talk = Math.Max(1, (int)next - 1);
            list.Add(new($"Charisma level {talk}", Skills.Level(agent, "charisma") >= talk));
            list.Add(new("Fitness level 1", Skills.Level(agent, "fitness") >= 1));
        }
        list.Add(new($"{crew.Boss} thinks well of them", (life.Work?.Boss ?? 0) >= boss));
        list.Add(new("Good standing", life.Standing >= 6));
        var target = ExperienceNeeded(job.CareerId, next);
        if (target > 0)
        {
            var earned = life.Work?.Experience ?? 0;
            list.Add(new(FormattableString.Invariant($"Experience in this post: {Math.Min(target, Math.Floor(earned))} of {target} shifts"), earned >= target));
        }
        var been = (Life.Now(world) - life.PromotedAt) / 1440;
        list.Add(new(been >= days ? "Time served" : $"{JsNumber.Format(Math.Ceiling(days - been))} more {(Math.Ceiling(days - been) == 1 ? "day" : "days")} in the post", been >= days));
        return list;
    }

    static bool Ready(World world, Agent agent) => NextNeeds(world, agent) is { Count: > 0 } needs && needs.All((need) => need.Done);

    /// <summary>Whether today is the day somebody who has earned it is asked up. Checked each half hour; the luck is the day's.</summary>
    internal static bool Due(World world, Agent agent, double luck)
    {
        if (world.Clock.Minute < 480 + Math.Floor(Life.Hash(world, agent.Id, "review-hour") * 18) * 30 ||
            !Ready(world, agent)) return false;
        var crew = agent.Life!.Work?.Crew ?? 0;
        var chance = 0.25 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 0.25 + luck + (crew >= 30 ? 0.15 : crew <= -30 ? -0.2 : 0);
        return Life.Hash(world, agent.Id, "raise", Math.Floor(Life.Now(world) / 1440)) < chance;
    }

    /// <summary>One rung up, if there is one. The economy's own rungs first, then the ones added here.</summary>
    internal static bool StepUp(World world, Agent agent)
    {
        if (JobOf(world, agent.Id) is not { } job || Life.JobStep(world, agent.Id) + 1 >= Rungs(job.CareerId)) return false;
        if (job.CareerId == Police && PolicePostTaken(world, job.StepIndex + 1)) return false;
        if (job.StepIndex + 1 < (CareerOf(job.CareerId)?.Steps.Count ?? 0))
            Life.SetEmployment(world, agent.Id, (held, _) => held == null ? (null, false) : (held with { StepIndex = held.StepIndex + 1, BlocksOnStep = 0 }, true));
        else Book(world, agent).Above += 1;
        var rung = Life.JobStep(world, agent.Id);
        Book(world, agent).Experience = null;
        Book(world, agent).Been[job.CareerId] = Math.Max(rung, Book(world, agent).Been.TryGetValue(job.CareerId, out var best) ? best : 0);
        WorkWear.On(agent, job.CareerId, rung);
        return true;
    }

    /// <summary>Ask the boss for the next rung now rather than wait to be asked. A no costs a little goodwill.</summary>
    public static (bool Ok, string Line) AskRaise(World world, Agent agent)
    {
        if (!On(world) || agent.Life == null || JobOf(world, agent.Id) is not { } job) return (false, "They have no job to rise in");
        var book = Book(world, agent);
        var boss = CrewOf(job.CareerId)?.Boss ?? "The boss";
        var today = Math.Floor(world.Clock.Day);
        if (Life.JobStep(world, agent.Id) + 1 >= Rungs(job.CareerId)) return (false, "There is no higher post there");
        if (job.CareerId == Police && PolicePostTaken(world, job.StepIndex + 1)) return (false, $"The {StepAt(Police, job.StepIndex + 1)!.Title} post is filled");
        if ((book.Experience ?? 0) < ExperienceNeeded(job.CareerId, Life.JobStep(world, agent.Id) + 1))
            return (false, "They need more experience in this post");
        if (book.Asked is double asked && today - asked < 3) return (false, $"{boss} was asked only lately");
        book.Asked = today;
        var short_ = NextNeeds(world, agent).Where((need) => !need.Done).ToList();
        if (short_.Count == 0 || short_.Count == 1 && Life.Hash(world, agent.Id, "ask", today) < 0.15 + Skills.Level(agent, "charisma") * 0.12)
        {
            Life.Promote(world, agent);
            return (true, $"{boss} said yes");
        }
        book.Boss = Math.Max(-100, book.Boss - 4);
        Life.AddMoodlet(world, agent, "refused", "Asked too soon", -3, "sad", 360);
        return (false, $"{boss} said not yet: {Lower(short_[0].Label)}");
    }

    /// <summary>A day off, asked for: one a week, if the boss has nothing against them.</summary>
    public static (bool Ok, string Line) AskDayOff(World world, Agent agent)
    {
        if (!On(world) || agent.Life == null || JobOf(world, agent.Id) is not { } job) return (false, "They have no job to be away from");
        var book = Book(world, agent);
        var boss = CrewOf(job.CareerId)?.Boss ?? "The boss";
        var today = Math.Floor(world.Clock.Day);
        if (!Town.WorkDay(job.CareerId, today) || book.Closed == today) return (false, "There is no more work today");
        if (book.DayOff is double last && today - last < 7) return (false, last == today ? "Today is off already" : "One day off a week");
        if (book.Boss < -10) return (false, $"{boss} is in no mood to give a day off");
        book.DayOff = today;
        agent.Life.OffDay = today;
        return (true, $"{boss} can do without them today");
    }

    public static void SetWay(World world, Agent agent, string way)
    {
        if (!On(world) || agent.Life == null || WAYS.All((item) => item.Id != way)) return;
        Book(world, agent).Way = way == "steady" ? null : way;
    }

    /// <summary>How a resident goes about it on their own.</summary>
    static string? OwnWay(Agent agent)
    {
        if (agent.Needs.Energy < 35) return "easy";
        var diligent = Needs.TraitAxis(agent.Traits.Diligence, 0.5);
        if (agent.Life!.Work?.Warned > 0 || diligent >= 0.75) return "push";
        if (Needs.TraitAxis(agent.Traits.Sociability, 0.5) >= 0.7) return "help";
        return diligent <= 0.3 ? "easy" : null;
    }

    // ---- another job -------------------------------------------------------------------------------

    static int Holders(World world, string careerId) => world.Economy.Households.Sum((home) => home.Employments.Count((job) => job.CareerId == careerId))
        // (The place of somebody nobody has found is not free: for all anybody knows they are late.)
        + (world.Life?.Crime?.Bodies.Count((body) => body.Left?.Job is { } job && job.CareerId == careerId && !world.Economy.Households.Exists((home) => home.Employments.Exists((held) => held.CharacterId == body.Who))) ?? 0);

    /// <summary>The places taking somebody on this week, as this person would find them. The stall always does.</summary>
    public static List<WorkOpening> Openings(World world, Agent agent)
    {
        var list = new List<WorkOpening>();
        if (!On(world) || agent.Life == null || LifeStages.Young(agent.Life.Stage)) return list;
        var own = JobOf(world, agent.Id)?.CareerId;
        var week = Math.Floor(world.Clock.Day / 7);
        foreach (var site in Workplaces.AllSites)
        {
            if (site.CareerId == own || CareerOf(site.CareerId) is not { } career || CrewOf(career.Id) is not { } crew) continue;
            var held = Holders(world, career.Id);
            var stall = career.Id == "stall-keeper";
            if (career.Id == Police ? held >= 4 || agent.Role != "player" && own != null && Holders(world, own) < 2 : !stall && (held >= 2 || held == 1 && Life.Hash(world, career.Id, "opening", week) > 0.35)) continue;
            var level = Skills.Level(agent, crew.Main);
            // Someone who has held a post there, or is good at it, does not start from the bottom.
            var rung = StartRung(world, agent, career.Id, level);
            var chance = stall ? 1 : Math.Clamp(0.4 + level * 0.14 + Skills.Level(agent, "charisma") * 0.05, 0, 0.95);
            var step = StepAt(career.Id, rung)!;
            var why = agent.Life.Work?.Applied is double last && Math.Floor(world.Clock.Day) - last < 2 && !stall ? "They asked somewhere only lately" : "";
            list.Add(new(career.Id, site.Name, step.Title, step.Marks, career.ShiftStartSeconds / 60, career.ShiftEndSeconds / 60, crew.Main, chance, why));
        }
        return list.OrderByDescending((item) => item.Chance * item.Marks).ToList();
    }

    static double StartRung(World world, Agent agent, string careerId, int level) =>
        Math.Min(careerId == Police && PolicePostTaken(world, 4) ? 3 : Rungs(careerId) - 2, Math.Max(careerId != Police && level >= 3 ? 1 : 0, agent.Life?.Work?.Been is { } been && been.TryGetValue(careerId, out var best) ? best - 1 : 0));

    /// <summary>Ask for a job somewhere else. A yes is theirs from the next shift.</summary>
    public static (bool Ok, string Line) Apply(World world, Agent agent, string careerId)
    {
        if (Openings(world, agent).FirstOrDefault((item) => item.CareerId == careerId) is not { } opening) return (false, "They are not taking anybody on");
        if (opening.Why.Length > 0) return (false, opening.Why);
        var book = Book(world, agent);
        var today = Math.Floor(world.Clock.Day);
        book.Applied = today;
        if (Life.Hash(world, agent.Id, "apply-" + careerId, today) >= opening.Chance)
        {
            Life.AddMoodlet(world, agent, "refused", $"Turned down at the {opening.Place}", -4, "sad", 720);
            Life.Remember(world, agent, "turned_down", $"The {opening.Place} took somebody else", null, -0.3, 30);
            return (false, $"The {opening.Place} took somebody else");
        }
        TakeOn(world, agent, careerId);
        return (true, $"{opening.Title} at the {opening.Place}");
    }

    public static void TakeOn(World world, Agent agent, string careerId)
    {
        var life = agent.Life!;
        var book = Book(world, agent);
        if (careerId == Police)
        {
            if (LifeStages.Young(life.Stage) || Holders(world, Police) >= 4) return;
            PoliceDay.Register(world);
        }
        var site = SiteOf(careerId)!;
        var from = JobOf(world, agent.Id)?.CareerId;
        if (from != null && from != careerId && Rhythm.On(world) &&
            (Commute.WorkTrip(agent.Action) || agent.Action?.Next?.Type == "shift" ||
             agent.Action is { Type: "linger" or "shift", WorkplaceId: not null }))
        {
            Actions.CancelAction(world, agent);
            agent.Commute = null;
            agent.ThinkAt = Life.Now(world);
        }
        var rung = StartRung(world, agent, careerId, Skills.Level(agent, CrewOf(careerId)!.Main));
        var top = CareerOf(careerId)!.Steps.Count - 1;
        Life.SetEmployment(world, agent.Id, (_, home) => (new Employment
        {
            CharacterId = agent.Id, CareerId = careerId, WorkplacePlaceId = site.Id, StepIndex = Math.Min(rung, top), BlocksOnStep = 0, BankedSimSeconds = 0,
        }, true));
        Forget(agent);
        book.Above = Math.Max(0, rung - top);
        book.Since = Math.Floor(world.Clock.Day);
        book.Closed = book.Since;
        (life.LostCareer, life.Standing, life.Streak, life.PromotedAt) = (null, 1, 0, Life.Now(world));
        life.Step = Life.JobStep(world, agent.Id);
        if (rung > 0 || careerId == Police) WorkWear.On(agent, careerId, rung);
        var name = Life.WorkName(careerId);
        var title = StepAt(careerId, rung)!.Title;
        Life.Remember(world, agent, "hired", $"Taken on at the {name}", null, 0.6, 50);
        Life.AddMoodlet(world, agent, "hired", "New work", 6, "happy", 1440);
        Life.Tell(world, $"{Life.First(agent)} starts at the {name}", new List<string> { agent.Id }, true, "work", 60,
            from != null ? $"{Life.First(agent)} left the {Life.WorkName(from)} to be {Lower(title)} at the {name}" : $"{Life.First(agent)} was taken on as {Lower(title)} at the {name}");
    }

    /// <summary>Of a Sunday evening a resident badly placed looks for something that suits them better.</summary>
    static void LookAbout(World world, Agent agent)
    {
        var today = Math.Floor(world.Clock.Day);
        var job = JobOf(world, agent.Id);
        var life = agent.Life!;
        // (Someone without work is found some by the families' own rule, or taken back where they were.)
        if (job == null || Calendar.WeekdayIndex(today) != 6 || life.Work is not { } book || today - book.Since < 7) return;
        var unhappy = book.Boss <= -20 || book.Crew <= -35;
        var pays = StepAt(job.CareerId, Life.JobStep(world, agent.Id))?.Marks ?? 0;
        if (Life.Hash(world, agent.Id, "seek", today) > 0.5) return;
        var pick = Openings(world, agent).FirstOrDefault((item) => item.Why.Length == 0 && (unhappy ? item.Marks >= pays - 1 : item.Marks > pays + 1 && item.Chance >= 0.8));
        if (pick != null) Apply(world, agent, pick.CareerId);
    }

    // ---- the clock ---------------------------------------------------------------------------------

    /// <summary>Each half hour, for everyone: settle a day at work that is over, note a played person who stayed away, look for work.</summary>
    public static void Tick(World world, Agent agent)
    {
        if (!On(world) || agent.Life is not { } life || LifeStages.Young(life.Stage)) return;
        var minute = Commute.MinuteOfDay(world.Clock.Minute);
        var today = Math.Floor(world.Clock.Day);
        if (life.Work is { At: { } at } open && (open.Day != today || minute >= Closing(at) && agent.Action?.Type != "shift")) Settle(world, agent);
        if (agent.Role != "player" && minute is >= 1230 and < 1260) LookAbout(world, agent);
        if (JobOf(world, agent.Id) is not { } job) return;
        var book = Book(world, agent);
        if (agent.Role != "player")
        {
            if (job.CareerId == Police && minute is >= 480 and < 960 && !Investigation.Decide(world, agent) && minute is >= 600 and < 630)
                PoliceDay.Choose(world, agent, world.Life?.Police?.Priority == "desk" ? PoliceDuty.LostProperty : PoliceDuty.Patrol);
            if (book.At == null) book.Way = OwnWay(agent);
            return;
        }
        if (book.At != null || book.Closed >= today || minute < Closing(job.CareerId) || !Town.WorkDay(job.CareerId, today)) return;
        book.Closed = today;
        if (life.OffDay == today || today - book.Since < 2) return;
        life.Standing = Math.Max(-12, life.Standing + ABSENT);
        life.Streak = 0;
        book.Boss = Math.Max(-100, book.Boss - 6);
        Actions.Notify(world, $"{Life.First(agent)} did not go in to the {Life.WorkName(job.CareerId)} today");
        Reckon(world, agent, job.CareerId, "a day was missed");
    }

    /// <summary>Somewhere to stand for the second of two at one workplace, so they are not in each other's shoes.</summary>
    internal static void Beside(World world, Agent agent, WorkSite site)
    {
        if (!On(world)) return;
        if (WorkSpots.Take(world, agent, site)) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.Action?.Type != "shift" || other.Action.WorkplaceId != site.Id) continue;
            if (JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) > 0.6) continue;
            foreach (var side in new[] { 0.85, -0.85 })
            {
                if (Grid.BodyBlocked(other.X + side, other.Z)) continue;
                agent.X = other.X + side;
                return;
            }
        }
    }

    internal static void CleanRungs(World world)
    {
        foreach (var a in world.Agents)
            if (a.Life?.Work is { Above: > 0 } book)
                book.Above = JobOf(world, a.Id) is { } job && MORE.TryGetValue(job.CareerId, out var extra) ? Math.Min(book.Above, extra.Length) : 0;
    }

    internal static void Clean(AgentLife life)
    {
        if (life.Work is not { } book) return;
        double F(double value, double fallback = 0) => double.IsFinite(value) ? value : fallback;
        bool Real(string? id) => id != null && CREWS.ContainsKey(id);
        book.Since = F(book.Since);
        book.Day = F(book.Day);
        book.Minutes = Math.Clamp(F(book.Minutes), 0, 1440);
        book.Effort = Math.Clamp(F(book.Effort), 0, book.Minutes);
        book.Closed = F(book.Closed, -1);
        if (!Real(book.At)) book.At = null;
        book.Boss = Math.Clamp(F(book.Boss), -100, 100);
        book.Crew = Math.Clamp(F(book.Crew), -100, 100);
        book.Above = Math.Clamp(Math.Floor(F(book.Above)), 0, 4);
        if (book.Experience is double earned) book.Experience = Math.Clamp(F(earned), 0, 20);
        book.Warned = Math.Clamp(Math.Floor(F(book.Warned)), 0, 2);
        if (book.Way == "steady" || WAYS.All((item) => item.Id != book.Way)) book.Way = null;
        if (book.Asked is double asked && !double.IsFinite(asked)) book.Asked = null;
        if (book.DayOff is double off && !double.IsFinite(off)) book.DayOff = null;
        if (book.Applied is double applied && !double.IsFinite(applied)) book.Applied = null;
        if (book.Side is double side && !(side >= 0 && double.IsFinite(side))) book.Side = null;
        if (book.At == null || !WorkMoments.Known(book.Ask) || book.AskUntil is not double until || !double.IsFinite(until)) (book.Ask, book.AskUntil) = (null, null);
        if (book.Pace is double pace) book.Pace = book.At != null && double.IsFinite(pace) ? Math.Clamp(pace, 0, 1) : null;
        if (book.AskDay is double day && !double.IsFinite(day)) book.AskDay = null;
        if (book.Carded is double carded && !double.IsFinite(carded)) book.Carded = null;
        if (!WorkMoments.Known(book.LastAsk)) book.LastAsk = null;
        book.Asks = book.Asks?.Where(WorkMoments.Known).TakeLast(WorkMoments.REMEMBERED).ToList();
        if (book.Asks?.Count == 0) book.Asks = null;
        book.Shifts = (book.Shifts ?? new()).Where((s) => s != null && Real(s.Career) && double.IsFinite(s.Day) && double.IsFinite(s.Score)).TakeLast(10).ToList();
        foreach (var shift in book.Shifts) shift.Score = Math.Clamp(shift.Score, 0, 1);
        var been = new OrderedMap<double>();
        foreach (var (id, rung) in book.Been ?? new()) if (Real(id) && double.IsFinite(rung)) been[id] = Math.Clamp(Math.Floor(rung), 0, Rungs(id) - 1);
        book.Been = been;
    }
}
