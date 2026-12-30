using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public sealed class PoliceBook : JsObject
{
    public string Priority { get; set; } = "patrol";
    public double Standing { get; set; }
    public double LastRound { get; set; } = -1;
    public double LastInventory { get; set; } = -1;
    public string? Partner { get; set; }
}

public sealed record DeskWatch(string Name, bool Night, string Priority, double Standing, int Officers);

public static class PoliceDay
{
    static IEnumerable<Agent> Officers(World w) => w.Agents.Where(a => Careers.HasPoliceRank(w, a, PoliceDuty.Desk));

    // Relief staff commute from outside the lane, like the other workplace crews.
    public static DeskWatch Board(World w)
    {
        var night = w.Clock.Minute is < 480 or >= 960;
        var staff = Officers(w).ToList();
        var at = staff.FirstOrDefault(a => a.Action is { Type: "shift", WorkplaceId: Station.Id, Waypoints: null } &&
            Commute.AtWorkplace(a, Station.Site));
        var book = w.Life?.Police;
        return new(at?.Name ?? (night ? "Kit" : "Nell"), night, book?.Priority ?? "patrol",
            book?.Standing ?? 0, Math.Max(2, staff.Count));
    }

    internal static void Recruit(World w)
    {
        if (!Careers.On(w) || w.Life == null) return;
        int count = Officers(w).Count();
        if (count >= 2) return;
        foreach (var a in w.Agents)
        {
            if (a.Role != "resident" || a.Life is not { Stage: "young" or "adult", LostCareer: null } ||
                Careers.JobOf(w, a.Id) != null || Family.InfantsAt(w, a.HouseholdId).Any()) continue;
            Careers.TakeOn(w, a, Careers.Police);
            if (++count >= 2) break;
        }
    }

    internal static void Register(World w)
    {
        var e = w.Economy;
        if (!e.Careers.Any(c => c.Id == Careers.Police)) e.Careers = e.Careers.Append(Careers.PoliceCareer).ToList();
        if (!e.City.Places.Any(p => p.Id == Station.Id)) e.City.Places = e.City.Places.Append(LaneJobs.WorkplacePlace(Station.Site)).ToList();
    }

    public static bool Choose(World w, Agent a, PoliceDuty duty)
    {
        if (a.Action is not { Type: "shift", WorkplaceId: Station.Id, Waypoints: null } shift ||
            !Careers.HasPoliceRank(w, a, duty) || !Shift.CareerWindowOpen(w.Clock.Minute, Careers.Police)) return false;
        var book = w.Life!.Police ??= new();
        switch (duty)
        {
            case PoliceDuty.Desk:
                shift.Label = "At the front desk";
                return true;
            case PoliceDuty.LostProperty:
                if (book.LastInventory == w.Clock.Day) return false;
                book.LastInventory = w.Clock.Day;
                shift.Label = "Checked the lost property register";
                Skills.Practice(a, "logic", 1);
                book.Standing = Math.Min(100, book.Standing + 1);
                return true;
            case PoliceDuty.PlanShift:
                Careers.SetWay(w, a, a.Life!.Work?.Way == "help" ? "steady" : "help");
                return true;
            case PoliceDuty.SetPriorities:
                book.Priority = book.Priority == "patrol" ? "desk" : "patrol";
                return true;
            case PoliceDuty.ReviewStanding:
                Actions.Notify(w, $"Station standing {book.Standing:0} out of 100");
                return true;
            case PoliceDuty.LeadPair:
            case PoliceDuty.Patrol:
                if (book.LastRound == w.Clock.Day) return false;
                var mate = duty == PoliceDuty.LeadPair ? Officers(w).FirstOrDefault(b => b != a &&
                    b.Action is { Type: "shift", WorkplaceId: Station.Id, Waypoints: null }) : null;
                if (duty == PoliceDuty.LeadPair && mate == null) return false;
                var path = Round(a, 0);
                var second = mate == null ? null : Round(mate, .7);
                if (path == null || mate != null && second == null) return false;
                book.LastRound = w.Clock.Day;
                book.Partner = mate?.Id;
                shift.Waypoints = path;
                shift.Label = "Walking the lane";
                if (mate != null) mate.Action!.Waypoints = second;
                return true;
            default: return false;
        }
    }

    static List<Waypoint>? Round(Agent a, double offset)
    {
        var points = new List<Waypoint>();
        var previous = new Spot(a.X, a.Z);
        foreach (var stop in new[] { new Spot(76 + offset, -10.4 + offset), new Spot(55, -10.4 + offset),
                     new Spot(88, -10.4 + offset), new Spot(76 + offset, -10.4 + offset), new Spot(76 + offset, -16.5) })
        {
            var leg = Grid.FindPath(previous.X, previous.Z, stop.X, stop.Z, lived: true);
            if (leg == null) return null;
            foreach (var p in leg) points.Add(new(p.X, p.Z));
            previous = stop;
        }
        return points;
    }

    internal static void Walk(World w, Agent a, Action shift, double seconds)
    {
        if (shift.Waypoints is not { Count: > 0 } path) return;
        var p = path[0];
        double x = p.X - a.X, z = p.Z - a.Z;
        var distance = Math.Sqrt(x * x + z * z);
        if (distance > .15)
        {
            Actions.MoveAgent(w, a, x, z, Math.Min(seconds, distance / Actions.WALK_SPEED));
            return;
        }
        path.RemoveAt(0);
        if (path.Count > 0) return;
        shift.Waypoints = null;
        shift.Label = "Back at the desk";
        Skills.Practice(a, "fitness", 2);
        var book = w.Life!.Police!;
        book.Standing = Math.Min(100, book.Standing + (book.Priority == "patrol" ? 2 : 1));
    }
}
