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
        if (player != null)
            foreach (var option in Options)
                if (Careers.HasPoliceRank(w, player, option.Duty)) choices.Add(new(option.Duty.ToString(), option.Label));
        if (player != null && Careers.HasPoliceRank(w, player, PoliceDuty.Desk))
        {
            var titles = Crime.Files(w).ToDictionary(file => file.Id, file => file.Title);
            // Within a case: what decides it, then whom to ask and where to look, then what has been said.
            static int Rank(DutyChoice c) => c.NoteOnly ? c.Id.StartsWith("note|") || c.Id.StartsWith("clue|") ? 4 : 0 : c.Id.Split('|')[0] switch { "take" => 0, "arrest" or "settle" or "return" or "word" or "name" or "lab" => 1, "search" or "follow" => 3, _ => 2 };
            choices.AddRange(CaseChoices(w, player).GroupBy(c => c.File).SelectMany(g => g.Select(c => c.Choice with { Group = titles.GetValueOrDefault(c.File) }).OrderBy(Rank)));
        }
        return new(Station.Id, Station.Site.Name, "desk", post?.Attendance ?? "watch",
            "Read the notice board", true, $"{desk.Name} has the {(desk.Night ? "night" : "day")} desk. Today’s priority is {desk.Priority}.",
            new() { new(desk.Name, "officer", 76, -16.5) }, choices, post?.Choice, !desk.Night, true, null);
    }

    internal static string ArrestAdvice(World w, Agent a, CaseFile file, SuspectView suspect)
    {
        var weight = suspect.Weight;
        var refusal = Law.MayArrest(w, file.Id, suspect.Who, a.Id);
        if (weight.Holds) return refusal ?? "Enough for a hearing as it stands";
        var decision = refusal ?? "You can arrest now, but the evidence won’t hold at a hearing";
        // (What nobody has checked comes first: it is where wrong arrests come from.)
        var unchecked_ = refusal == null && suspect.Risks.Count > 0 && suspect.Risks[0].StartsWith("Only one witness", System.StringComparison.Ordinal) ? suspect.Risks[0] + ". " : "";
        return $"{unchecked_}{decision}. A hearing needs {Law.PROVED}. {string.Join(". ", weight.Lacks)}";
    }

    static IEnumerable<(DutyChoice Choice, string File, string Task, string Target)> CaseChoices(World w, Agent a)
    {
        // The gravest first, then the newest.
        foreach (var file in Crime.Files(w).OrderBy(f => Crime.IsDark(f.Kind) ? 0 : 1))
        {
            if (file.State is not ("open" or "charged") || !Careers.HasPoliceRank(w, a, SmallWork.Rank(file.Kind))) continue;
            if (file.Suspects.Any(s => s.Who == a.Id && s.State != "cleared"))
            {
                yield return (new($"recused|{file.Id}", "Another officer is handling this file. You are named in it.") { NoteOnly = true }, file.Id, "", "");
                continue;
            }
            if (Crime.MayLead(w, file.Id, a.Id) != null) continue;
            foreach (var suspect in file.Suspects.Where(s => s.State != "cleared"))
            {
                string? tie = Family.Relation(w, a.Id, suspect.Who) != "" ? "family" :
                    Life.FeudOf(w, a.Id, suspect.Who) != "" ? "a personal feud" : null;
                if (tie != null)
                    yield return (new($"tie|{file.Id}|{suspect.Who}", $"Conflict of interest · {Family.NameOf(w, suspect.Who)} · {tie}") { NoteOnly = true }, file.Id, "", "");
            }
            foreach (var own in file.Statements.Where(s => s.Who == a.Id && s.TakenBy == a.Id && s.Topic == "saw"))
                yield return (new($"own|{file.Id}|{own.Id}", $"I saw this myself — {own.Text}") { NoteOnly = true }, file.Id, "", "");
            if (!Crime.IsDark(file.Kind))
            {
                foreach (var choice in SmallWork.Choices(w, a, file)) yield return choice;
                continue;
            }
            if (file.Kind == "threat")
                foreach (string who in file.Clues.Select(c => c.Points).OfType<string>().Distinct())
                    if (who != a.Id && w.Life?.Police?.Warnings?.Contains(file.Id + "|" + who) != true)
                        yield return (new($"word|{file.Id}|{who}", $"Have a word with {Family.NameOf(w, who)}"), file.Id, "word", who);
            if (file.Kind is "killing" or "attempt" && file.State == "open")
            {
                if (file.Lead != a.Id)
                    yield return (new($"take|{file.Id}", $"Take case · {file.Title}"), file.Id, "take", "");
                var contacts = PoliceRound.Contacts(w, a, file).ToArray();
                foreach (var witness in file.Statements.Where(s => s.Who != a.Id))
                {
                    var conflict = file.Clashes.FirstOrDefault(c => c.StatementId == witness.Id);
                    var note = $"{Family.NameOf(w, witness.Who)} · “{witness.Text}”";
                    if (conflict != null) note += $" Conflict · {conflict.Text}";
                    yield return (new($"note|{file.Id}|{witness.Id}", note) { NoteOnly = true }, file.Id, "", "");
                }
                foreach (var contact in contacts)
                    foreach (var topic in new[] { "saw", "heard" })
                    {
                        if (file.Statements.Any(s => s.Who == contact.Who && s.Topic == topic)) continue;
                        var verb = contact.Phone ? "Call" : "Ask";
                        yield return (new($"statement|{file.Id}|{contact.Who}|{topic}",
                            $"{verb} {Family.NameOf(w, contact.Who)} · {contact.Reason} · What they {topic}"), file.Id, "statement", contact.Who);
                    }
                if (Careers.HasPoliceRank(w, a, PoliceDuty.Arrest))
                {
                    foreach (var q in PoliceRound.Compare(file, contacts))
                    {
                        var subject = q.About == null ? "where they were" : $"again about {Life.NameOf(w, q.About)}";
                        foreach (var manner in Detecting.WAYS)
                            yield return (new($"compare|{file.Id}|{q.Who}|{q.Topic}|{manner}|{q.About}",
                                $"Ask {Life.NameOf(w, q.Who)} {subject} · {manner}")
                                { Detail = manner == Detecting.WAYS[0] ? q.Reason : null }, file.Id, "ask", q.Who);
                    }
                    foreach (var who in file.Clues.Select(c => c.Points).OfType<string>()
                                 .Concat(file.Statements.Where(s => s.Topic == "confess").Select(s => s.Who)).Distinct())
                        if (who != a.Id && who != file.Victim && !file.Suspects.Any(s => s.Who == who))
                            yield return (new($"name|{file.Id}|{who}", $"Name {Family.NameOf(w, who)} · {file.Title}"), file.Id, "name", who);
                    foreach (var suspect in file.Suspects.Where(s => s.State == "named"))
                        yield return (new($"arrest|{file.Id}|{suspect.Who}",
                            $"Arrest {Family.NameOf(w, suspect.Who)} · {suspect.Weight.Total}/100 · Weakest: {PoliceRound.Thin(suspect.Weight)}")
                            { Detail = ArrestAdvice(w, a, file, suspect) },
                            file.Id, "arrest", suspect.Who);
                }
            }
            if (!Careers.HasPoliceRank(w, a, PoliceDuty.SearchScene)) continue;
            foreach (var spot in Detecting.Spots(w, file.Id).Where(s => s.Done < 1))
                yield return (new($"search|{file.Id}|{spot.Id}", $"Search · {spot.Label}{SmallWork.Looked(spot)}"), file.Id, "search", spot.Id);
            foreach (var clue in file.Clues.Where(c => c.NeedsLab))
                yield return (new($"lab|{file.Id}|{clue.Id}", "Read the sample in the lab") { Detail = clue.Text }, file.Id, "lab", clue.Id);
            foreach (var lead in PoliceLeads.Places(w, file))
                yield return (new(lead.Choice, $"{file.Title} · {lead.Reason}"), file.Id, "search", lead.Spot.Id);
        }
    }

    internal static void Order(World w, string id)
    {
        var player = w.Agents.FirstOrDefault(a => a.Role == "player");
        if (player != null && id.Contains('|'))
        {
            foreach (var pick in CaseChoices(w, player))
                if (!pick.Choice.NoteOnly && pick.Choice.Id == id)
                {
                    var parts = id.Split('|');
                    var topic = pick.Task is "statement" or "ask" or "settle" ? parts[3] : "saw";
                    var way = pick.Task == "ask" ? parts[4] : "calm";
                    var about = pick.Task == "ask" && parts[5].Length > 0 ? parts[5] : null;
                    if (Investigation.Start(w, player, pick.File, pick.Task, pick.Target, topic, way, about) is { } why)
                        Actions.Notify(w, why);
                    return;
                }
            return;
        }
        foreach (var option in Options)
            if (player != null && option.Duty.ToString() == id && Choose(w, player, option.Duty))
                w.Life!.Police!.Post.Choice = id;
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
                Careers.JobOf(w, a.Id) != null || Family.InfantsAt(w, a.HouseholdId).Any()) continue;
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
            Crime.SetPetty(w, true);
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
                    var pathHome = Grid.FindPath(a.X, a.Z, Station.Site.UseX, Station.Site.UseZ, lived: true);
                    if (pathHome is not { Count: > 0 }) return false;
                    shift.Waypoints = pathHome.Select(p => new Waypoint(p.X, p.Z)).ToList();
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
        if (PoliceTravel.Drive(w, a, shift, p, seconds)) return;
        if (shift.PoliceOrder is { } order && double.Hypot(path[^1].X - a.X, path[^1].Z - a.Z) <= 1.45 &&
            PoliceTravel.Clear(a, path[^1]))
        {
            shift.Waypoints = null;
            shift.Stuck = 0;
            return;
        }
        double x = p.X - a.X, z = p.Z - a.Z;
        var distance = Math.Sqrt(x * x + z * z);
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
