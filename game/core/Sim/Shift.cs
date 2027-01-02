using System;
using System.Linq;
using Hearth.Core.Economy;

namespace Hearth.Core.Sim;

/// <summary>shift.ts: banking shift time and paying hour-blocks.</summary>
public static class Shift
{
    public const double ECONOMY_SECONDS_PER_SIM_MINUTE = 60;

    /// <summary>Minutes of [start, start + elapsed) inside the half-open daily window.</summary>
    public static double MinutesInShift(double start, double elapsed, double open, double close)
    {
        if (!(elapsed > 0) || !(close > open)) return 0;
        double total = 0;
        var cursor = start;
        var left = elapsed;
        var guard = 0;
        while (left > 1e-6 && guard < 64)
        {
            guard += 1;
            var day = Math.Floor(cursor / 1440);
            var openAt = day * 1440 + open;
            var closeAt = day * 1440 + close;
            if (cursor >= closeAt)
            {
                var skip = Math.Min(left, openAt + 1440 - cursor);
                cursor += skip;
                left -= skip;
                continue;
            }
            if (cursor < openAt)
            {
                var skip = Math.Min(left, openAt - cursor);
                cursor += skip;
                left -= skip;
                continue;
            }
            var slice = Math.Min(left, closeAt - cursor);
            total += slice;
            cursor += slice;
            left -= slice;
        }
        return total;
    }

    public static bool CareerWindowOpen(double minuteOfDay, string careerId)
    {
        var career = Careers.CareerOf(careerId ?? "");
        if (career == null) return false;
        var minute = ((minuteOfDay % 1440) + 1440) % 1440;
        return minute >= career.ShiftStartSeconds / 60 && minute < career.ShiftEndSeconds / 60;
    }

    /// <summary>Hunger under which a resident on shift eats the lunch they brought.</summary>
    public const double LUNCH_BELOW = 18;
    /// <summary>What the lunch gives back: a meal, not a feast, so they still eat at home.</summary>
    public const double LUNCH_HUNGER = 42;

    /// <summary>
    /// A resident who is hungry on shift eats there instead of working to empty: a whole shift drains about
    /// 75 hunger, so anyone who started it below that used to finish it starving. Returns whether they ate.
    /// </summary>
    public static bool TakeLunch(Agent agent, double forJourney = 0)
    {
        if (!(agent.Needs.Hunger < LUNCH_BELOW + forJourney)) return false;
        agent.Needs.Hunger = Math.Min(100, agent.Needs.Hunger + LUNCH_HUNGER);
        return true;
    }

    /// <summary>Bank shift time and pay whole hour-blocks. Returns marks just paid.</summary>
    public static double AccrueShift(World world, Agent agent, double simMinutes)
    {
        var action = agent.Action;
        if (action?.Type != "shift") return 0;
        var site = Workplaces.WorkSiteById(action.WorkplaceId);
        var career = Careers.CareerOf(site?.CareerId ?? "");
        var step = Life.PaidStep(world, agent.Id, career);
        if (site?.Id == Station.Id && !Careers.HasPoliceRank(world, agent, PoliceDuty.Desk)) return 0;
        agent.Needs.Purpose = Math.Min(100, agent.Needs.Purpose + 2.4 * simMinutes);
        if (site == null || career == null || step == null) return 0;
        if (world.MoneyMode == "tracked" || PaidWhileRunning(world, agent.Id)) return 0;
        if (!Commute.WageAllowed(world, agent, action.WorkplaceId!)) return 0;
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        var late = Duties.DutyPostOf(world, action.WorkplaceId!)?.Late ?? false;
        var window = Duties.DutyWindow(action.WorkplaceId!, late);
        var open = window?.Open ?? career.ShiftStartSeconds / 60;
        var close = window?.Close ?? career.ShiftEndSeconds / 60;
        var worked = MinutesInShift(now - simMinutes, simMinutes, open, close);
        action.Banked = (action.Banked ?? 0) + worked * ECONOMY_SECONDS_PER_SIM_MINUTE;
        Careers.Worked(world, agent, career.Id, worked);
        double paid = 0;
        while (action.Banked + 1e-2 >= step.BlockSimSeconds)
        {
            action.Banked -= step.BlockSimSeconds;
            var wage = Life.WageOf(agent, step);
            Link.CreditWage(world, agent, wage, site.Id, step.Id, step.BlockSimSeconds);
            paid += wage;
        }
        if (paid > 0) Life.NoteWorked(world, agent, career.Id);
        return paid;
    }

    static bool PaidWhileRunning(World world, string agentId) =>
        (world.ShiftRun?.Contains(agentId) ?? false) && Careers.JobNow(world, agentId) != null;

    /// <summary>
    /// The player has them leave: until tomorrow, or until they are told to go in again, they do not go back by themselves (<see cref="Autonomy.OfferWork"/>).
    /// A turn at somebody else's workplace has nothing to do with their own job, and leaves that as it was.
    /// </summary>
    public static void Leave(World world, Agent agent, Action shift)
    {
        if (agent.Role != "player" || agent.Life is not { } life) return;
        var minutes = life.PartHourAt == shift.WorkplaceId ? Math.Floor((life.PartHour ?? 0) / ECONOMY_SECONDS_PER_SIM_MINUTE) : 0;
        var counts = minutes < 1 ? "" : FormattableString.Invariant($"{minutes:0} min count towards the next shift");
        if (OwnJob(world, agent, shift.WorkplaceId))
        {
            life.LeftWork = world.Clock.Day;
            Actions.Notify(world, $"{Life.First(agent)} is off work for today{(counts.Length > 0 ? ". " : "")}{counts}");
        }
        else if (counts.Length > 0) Actions.Notify(world, counts);
    }

    static bool OwnJob(World world, Agent agent, string? workplaceId) => Careers.JobNow(world, agent.Id)?.WorkplaceId == workplaceId;

    /// <summary>
    /// What a played person's shift had banked towards the next hour's pay when it was broken off waits for their next one there. (There is
    /// room for one: what they have from their own job does not give way to a turn elsewhere.)
    /// </summary>
    internal static void KeepPart(World world, Agent agent, Action shift)
    {
        if (agent.Role != "player" || agent.Life is not { } life || !(shift.Banked > 0)) return;
        if (life.PartHour > 0 && life.PartHourAt != shift.WorkplaceId && !OwnJob(world, agent, shift.WorkplaceId)) return;
        (life.PartHour, life.PartHourAt) = (shift.Banked, shift.WorkplaceId);
    }

    /// <summary>`world`, when given, lets the person change for the shift.</summary>
    public static void BeginShift(Agent agent, string workplaceId, World? world = null)
    {
        var site = Workplaces.WorkSiteById(workplaceId);
        if (world != null && Law.Kept(world, agent.Id)) return;
        if (workplaceId == Station.Id && (world == null || !Careers.HasPoliceRank(world, agent, PoliceDuty.Desk))) return;
        // (Told to go on with the one they are on: its hour runs on.)
        var part = agent.Role == "player" && agent.Action is { Type: "shift" } on && on.WorkplaceId == workplaceId ? on.Banked ?? 0 : 0;
        if (agent.Life is { } life)
        {
            life.LeftWork = null;
            if (life.PartHourAt == workplaceId) (part, life.PartHour, life.PartHourAt) = (Math.Max(part, life.PartHour ?? 0), null, null);
        }
        Channels.Place(Channels.EnsureChannels(agent), new Action { Type = "shift", WorkplaceId = workplaceId, Banked = part }, true);
        Channels.Mirror(agent);
        if (world != null) Dress.Redress(world, agent);
        if (site == null) return;
        if (world != null) { WorkWear.PutOn(world, agent, site); Careers.Beside(world, agent, site); }
        agent.Yaw = Math.Atan2(site.FocusX - agent.X, site.FocusZ - agent.Z);
    }
}

/// <summary>jobs.ts: the lane jobs and simple money.</summary>
public static class Jobs
{
    public static LaneJob? JobFor(string characterId) => LaneJobs.LANE_JOBS.FirstOrDefault((job) => job.CharacterId == characterId);

    /// <summary>"simple" or "tracked".</summary>
    public static string MoneyModeOf(World world) => world.MoneyMode == "tracked" ? "tracked" : "simple";

    public static void SetMoneyMode(World world, string mode) => world.MoneyMode = mode;

    public static bool LettingShiftRun(World world, string characterId) => world.ShiftRun.Contains(characterId);

    public static void SetShiftRun(World world, string characterId, bool run)
    {
        var has = world.ShiftRun.Contains(characterId);
        if (run && !has) world.ShiftRun.Add(characterId);
        if (!run && has) world.ShiftRun = world.ShiftRun.FindAll((id) => id != characterId);
    }

    public static void SettleRunningShifts(World world, double simMinutes)
    {
        if (MoneyModeOf(world) != "simple" || !(simMinutes > 0)) return;
        foreach (var agent in world.Agents)
        {
            if (!LettingShiftRun(world, agent.Id) || Law.Kept(world, agent.Id)) continue;
            var job = Careers.JobNow(world, agent.Id);
            var site = job != null ? Workplaces.WorkSiteById(job.WorkplaceId) : null;
            var career = Careers.CareerOf(job?.CareerId ?? "");
            var step = Life.PaidStep(world, agent.Id, career);
            if (job == null || site == null || career == null || step == null) continue;
            if (site.Id == Station.Id && !Careers.HasPoliceRank(world, agent, PoliceDuty.Desk)) continue;
            var now = world.Clock.Day * 1440 + world.Clock.Minute;
            var worked = Shift.MinutesInShift(now - simMinutes, simMinutes, career.ShiftStartSeconds / 60, career.ShiftEndSeconds / 60);
            if (agent.Action?.Type != "shift" && worked > 0)
            {
                agent.Needs.Purpose = Math.Min(100, agent.Needs.Purpose + 1.2 * worked);
            }
            if (worked <= 0) continue;
            var banked = (world.ShiftBank.TryGetValue(agent.Id, out var held) ? held : 0) + worked * Shift.ECONOMY_SECONDS_PER_SIM_MINUTE;
            Careers.Worked(world, agent, career.Id, worked);
            double paid = 0;
            while (banked + 1e-2 >= step.BlockSimSeconds)
            {
                banked -= step.BlockSimSeconds;
                var wage = Life.WageOf(agent, step);
                paid += wage;
                Link.CreditWage(world, agent, wage, site.Id, step.Id, step.BlockSimSeconds);
            }
            world.ShiftBank[agent.Id] = Math.Max(0, banked);
            if (paid > 0)
            {
                agent.Memory.Add(new Memory { Minute = world.Clock.Minute, Day = world.Clock.Day, Text = $"Earned {Hearth.Core.Js.JsNumber.Format(paid)} marks from the {site.Name}" });
                if (agent.Memory.Count > 10) Family.Forget(agent);
            }
        }
    }
}
