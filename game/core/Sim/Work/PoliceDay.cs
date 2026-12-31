using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

public sealed class PoliceBook : JsObject
{
    public bool Staffed { get; set; }
    public string Priority { get; set; } = "patrol";
    public double Standing { get; set; }
    public double LastRound { get; set; } = -1;
    public double LastInventory { get; set; } = -1;
    public DutyPost Post { get; set; } = Duties.BlankPost(Station.Id);
    public string? Partner { get; set; }
    public List<string>? Warnings { get; set; }
    /// <summary>What is opened out on the duty board: a case's neighbours further off, and a question's tones.</summary>
    public string? More { get; set; }
    public string? Asking { get; set; }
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
        var at = night ? null : staff.FirstOrDefault(a => a.Action is { Type: "shift", WorkplaceId: Station.Id, Waypoints: null } &&
            double.Hypot(a.X - Station.Site.UseX, a.Z - Station.Site.UseZ) < 1.4);
        var book = w.Life?.Police;
        return new(at?.Name ?? (night ? "Kit" : "Nell"), night, book?.Priority ?? "patrol",
            book?.Standing ?? 0, staff.Count);
    }

    static readonly (PoliceDuty Duty, string Label)[] Options =
    {
        (PoliceDuty.Desk, "Take the desk"), (PoliceDuty.Patrol, "Walk the lane"),
        (PoliceDuty.LostProperty, "Check lost property"), (PoliceDuty.LeadPair, "Lead a pair"),
        (PoliceDuty.PlanShift, "Switch between steady work and helping"),
        (PoliceDuty.SetPriorities, "Switch between patrol and desk"),
        (PoliceDuty.ReviewStanding, "Review station standing")
    };

    internal static DutyView? View(World w)
    {
        if (!Careers.On(w)) return null;
        var player = w.Agents.FirstOrDefault(a => a.Role == "player");
        var desk = Board(w);
        var post = w.Life?.Police?.Post;
        var choices = new List<DutyChoice>();
        // (A case comes before the ordinary duties of the day.)
        var lines = player != null && Careers.HasPoliceRank(w, player, PoliceDuty.Desk) ? CaseChoices(w, player).ToList() : new();
        choices.AddRange(lines.Select(line => line.Choice));
        if (player != null)
            foreach (var option in Options)
                if (Careers.HasPoliceRank(w, player, option.Duty)) choices.Add(new(option.Duty.ToString(), option.Label));
        return new(Station.Id, Station.Site.Name, "desk", post?.Attendance ?? "watch",
            "Read the notice board", true, $"{desk.Name} has the {(desk.Night ? "night" : "day")} desk. Today’s priority is {desk.Priority}.",
            new() { new(desk.Name, "officer", 76, -16.5) }, choices, post?.Choice, !desk.Night, true, null)
            { Waiting = lines.Where(line => !line.Choice.NoteOnly && line.Task != "reopen").Select(line => $"{w.Game}/{line.File}").Distinct().ToList() };
    }

    internal static string ArrestAdvice(World w, Agent a, CaseFile file, SuspectView suspect)
    {
        var weight = suspect.Weight;
        var refusal = Law.MayArrest(w, file.Id, suspect.Who, a.Id);
        if (weight.Holds) return refusal ?? "Enough for a hearing as it stands";
        var decision = refusal ?? "You can arrest now, but the evidence won’t hold at a hearing";
        // (What nobody has checked comes first: it is where wrong arrests come from.)
        var unchecked_ = refusal == null && suspect.Risks.Count > 0 && suspect.Risks[0].StartsWith("Only one witness", System.StringComparison.Ordinal) ? suspect.Risks[0] + ". " : "";
        // (What is missing, and not twice what has just been said.)
        var needs = weight.Ahead || weight.Lacks.Count > 0 && weight.Lacks[0].Contains(" says that it was ", System.StringComparison.Ordinal) ? System.FormattableString.Invariant($"A hearing needs {Law.PROVED}") : System.FormattableString.Invariant($"A hearing needs {Law.PROVED}, and {Law.LEAD} more than there is against anybody else");
        return $"{unchecked_}{decision}. {string.Join(". ", weight.Lacks.Where(lack => lack != refusal).Prepend(needs))}";
    }

    // The gravest first, then what they lead, then the newest.
    static IEnumerable<PoliceBoard.Line> CaseChoices(World w, Agent a) => Crime.Files(w).OrderBy(f => Crime.IsDark(f.Kind) ? 0 : 1).ThenBy(f => f.Lead == a.Id ? 0 : 1)
        .SelectMany(file => PoliceBoard.For(w, a, file).Select(line => line with { Choice = line.Choice with { Group = file.Title } }));

    internal static void Order(World w, string id)
    {
        var player = w.Agents.FirstOrDefault(a => a.Role == "player");
        if (player != null && id.Contains('|'))
        {
            var pick = CaseChoices(w, player).FirstOrDefault(line => !line.Choice.NoteOnly && line.Choice.Id == id);
            if (pick == null) return;
            var parts = id.Split('|');
            var book = w.Life!.Police ??= new();
            // Two that only open or close a part of the board.
            if (pick.Task == "more") { book.More = book.More == pick.File ? null : pick.File; return; }
            if (pick.Task == "tone") { var key = id[5..]; book.Asking = book.Asking == key ? null : key; return; }
            var topic = pick.Task is "statement" or "ask" or "settle" ? parts[3] : "saw";
            var way = pick.Task == "ask" ? parts[4] : "calm";
            var about = pick.Task == "ask" && parts[5].Length > 0 ? parts[5] : null;
            if (Investigation.Start(w, player, pick.File, pick.Task, pick.Target, topic, way, about) is { } why) Actions.Notify(w, why);
            else book.Asking = null;
            return;
        }
        foreach (var option in Options)
            if (player != null && option.Duty.ToString() == id && Choose(w, player, option.Duty))
                w.Life!.Police!.Post.Choice = id;
    }

    /// <summary>A station's book from a damaged save: whatever is broken is put right.</summary>
    internal static void Clean(World w)
    {
        if (w.Life?.Police is not { } book) return;
        book.Post ??= Duties.BlankPost(Station.Id);
        book.Priority = book.Priority is "desk" ? "desk" : "patrol";
        book.Standing = double.IsFinite(book.Standing) ? Math.Clamp(book.Standing, 0, 100) : 0;
        if (!double.IsFinite(book.LastRound)) book.LastRound = -1;
        if (!double.IsFinite(book.LastInventory)) book.LastInventory = -1;
        if (Life.Find(w, book.Partner ?? "") == null) book.Partner = null;
        book.Warnings = book.Warnings?.Where(row => !string.IsNullOrEmpty(row)).Distinct().ToList() is { Count: > 0 } warned ? warned : null;
        foreach (var agent in w.Agents)
        {
            // (An order nobody can make sense of is dropped; the shift goes on.)
            foreach (var shift in new[] { agent.Action, agent.Channels?.Posture })
                if (shift?.PoliceOrder is { } order && (string.IsNullOrEmpty(order.File) || string.IsNullOrEmpty(order.Task) || order.Target == null || order.Topic == null || order.Way == null || !double.IsFinite(order.Left)))
                    (shift.PoliceOrder, shift.Waypoints, shift.Label) = (null, null, null);
        }
    }

    internal static void Recruit(World w)
    {
        if (!Careers.On(w) || w.Life == null || !Crime.Petty(w) && w.Life.Police == null) return;
        if (w.Life.Police is { } police) police.Post.Choice = null;
        int count = Officers(w).Count();
        if (count >= 2) return;
        Register(w);
        foreach (var a in w.Agents)
        {
            if (a.Role != "resident" || a.Life is not { Stage: "young" or "adult", LostCareer: null } ||
                Careers.JobOf(w, a.Id) != null || Law.CustodyOf(w, a.Id) != null || Crime.Convicted(w, a.Id) || Family.InfantsAt(w, a.HouseholdId).Any()) continue;
            Careers.TakeOn(w, a, Careers.Police);
            if (++count >= 2) return;
        }
        // Only at opening. Later vacancies wait for local applicants. Use a
        // spare bed in an unplayed adult household, never displace a resident.
        var book = w.Life.Police!;
        if (book.Staffed) return;
        book.Staffed = true;
        foreach (var home in w.Households)
        {
            if (Family.Played(w, home.Id) || home.MemberIds.Count != 1 || Family.GrownAt(w, home.Id).Count != 1 ||
                Lodging.BedRoom(w, home.HomeChunkId) < 1 || Family.InfantsAt(w, home.Id).Any()) continue;
            var next = new RngStream((uint)(Life.Hash(w, home.Id, "station") * uint.MaxValue)).Next;
            var frame = next() < .5 ? "masculine" : "feminine";
            var first = Family.FreshName(w, frame, "police-" + home.Id);
            var family = Family.SURNAMES[(int)(next() * Family.SURNAMES.Length)];
            var look = LookRandom.RandomLook(LookData.CATALOGUE, next, frame);
            var agent = Lodging.NewPerson(w, home, Family.FreshId(w, first), first + " " + family, look,
                count == 0 ? 35 : 23, new Traits { Diligence = .7, Sociability = .65, Neatness = .6, Playfulness = .4 });
            Family.Ensure(w);
            Life.EnsureAgent(w, agent);
            Family.Count(w, "came");
            Careers.TakeOn(w, agent, Careers.Police);
            if (count == 0)
            {
                // A transfer brings experience. The second hire starts as a cadet.
                Skills.Practice(agent, "logic", 60);
                Skills.Practice(agent, "charisma", 45);
                Skills.Practice(agent, "fitness", 30);
                for (int i = 0; i < 3; i++) Careers.StepUp(w, agent);
                agent.Life!.Step = Life.JobStep(w, agent.Id);
            }
            if (++count >= 2) break;
        }
    }

    internal static void Register(World w)
    {
        if (w.Life != null && w.Life.Police == null)
        {
            w.Life.Police = new();
            // (The station brings its small work with it, unless somebody has said no to that.)
            if (Crime.PettyAsked(w) == null) Crime.SetPetty(w, true);
        }
        var e = w.Economy;
        if (!e.Careers.Any(c => c.Id == Careers.Police)) e.Careers = e.Careers.Append(Careers.PoliceCareer).ToList();
        if (!e.City.Places.Any(p => p.Id == Station.Id)) e.City.Places = e.City.Places.Append(LaneJobs.WorkplacePlace(Station.Site)).ToList();
    }

    public static bool Choose(World w, Agent a, PoliceDuty duty)
    {
        if (a.Action is not { Type: "shift", WorkplaceId: Station.Id, Waypoints: null, PoliceOrder: null } shift ||
            !Careers.HasPoliceRank(w, a, duty) || !Shift.CareerWindowOpen(w.Clock.Minute, Careers.Police)) return false;
        var book = w.Life!.Police ??= new();
        switch (duty)
        {
            case PoliceDuty.Desk:
                if (double.Hypot(a.X - Station.Site.UseX, a.Z - Station.Site.UseZ) > 1.4)
                {
                    var pathHome = PoliceTravel.Route(a, new(Station.Site.UseX, Station.Site.UseZ, 0));
                    if (pathHome is not { Count: > 0 }) return false;
                    shift.Waypoints = pathHome;
                    shift.Label = "Returning to the desk";
                    shift.Stage = "return";
                    return true;
                }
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
                Actions.Notify(w, FormattableString.Invariant($"Station standing {book.Standing:0} out of 100"));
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
        if (PoliceTravel.Drive(w, a, shift, p, seconds)) return;
        if (shift.PoliceOrder is { } order && (path[^1].Story ?? 0) == (a.Story ?? 0) && double.Hypot(path[^1].X - a.X, path[^1].Z - a.Z) <= 1.45 &&
            PoliceTravel.Clear(a, path[^1]))
        {
            shift.Waypoints = null;
            shift.Stuck = 0;
            return;
        }
        double x = p.X - a.X, z = p.Z - a.Z;
        var distance = Math.Sqrt(x * x + z * z);
        // A flight of stairs is climbed when they stand on the floor it leads to, not when they are under it.
        if ((p.Story ?? 0) != (a.Story ?? 0) && distance <= .3) distance = .3;
        // Stop beside a person rather than trying to occupy their feet.
        const double reach = .15;
        if (distance > reach)
        {
            Actions.DutyStep(w, a, shift, p, distance, seconds);
            if (shift.Stuck >= 8)
            {
                shift.Waypoints = null;
                Investigation.Blocked(w, shift);
                shift.PoliceOrder = null;
                shift.Label = "The way is blocked";
                shift.Stuck = 0;
                if (a.Role == "player") Actions.Notify(w, shift.Label);
            }
            return;
        }
        shift.Stuck = 0;
        path.RemoveAt(0);
        if (path.Count > 0) return;
        shift.Waypoints = null;
        if (shift.PoliceOrder != null) return;
        shift.Label = "Back at the desk";
        if (shift.Stage == "return") { shift.Stage = null; return; }
        Skills.Practice(a, "fitness", 2);
        var book = w.Life!.Police!;
        book.Standing = Math.Min(100, book.Standing + (book.Priority == "patrol" ? 2 : 1));
    }
}
