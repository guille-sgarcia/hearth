using System;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Only the order is saved. The file is read afresh on arrival and completion.</summary>
public sealed class PoliceOrder : JsObject
{
    public string File { get; set; } = "";
    public string Task { get; set; } = "";
    public string Target { get; set; } = "";
    public string Topic { get; set; } = "saw";
    public string Way { get; set; } = "calm";
    public string? About { get; set; }
    public bool Phone { get; set; }
    public int Misses { get; set; }
    public string? Address { get; set; }
    public bool Riding { get; set; }
    public double Left { get; set; }
}

public static class Investigation
{
    // A half-hour decision on duty. Pick from the public board only, using the
    // same eligibility, travel, delays and evidence checks as a played officer.
    internal static bool Decide(World w, Agent a)
    {
        if (w.Life?.Crime == null || a.Action is not { Type: "shift", WorkplaceId: Station.Id } shift) return false;
        if (shift.PoliceOrder != null || shift.Waypoints != null) return true;
        if (!Careers.HasPoliceRank(w, a, PoliceDuty.Calls)) return false;
        var detective = Careers.HasPoliceRank(w, a, PoliceDuty.SearchScene);
        // (With nothing new to do, a detective goes once more through a grave one that has lain cold.)
        if (detective && !Crime.Files(w).Any(f => Crime.IsDark(f.Kind) && f.State == "open" && f.Lead == a.Id) &&
            Crime.Files(w).FirstOrDefault(f => Crime.SecondLookAt(w, f.Id) && Crime.MayLead(w, f.Id, a.Id) == null) is { } cold &&
            Start(w, a, cold.Id, "reopen") == null) return true;
        foreach (var file in Crime.Files(w).OrderBy(f => Crime.IsDark(f.Kind) ? 0 : 1))
        {
            if (file.State != "open" || file.Lead != null && file.Lead != a.Id && file.Lead != Crime.TOWN ||
                Crime.MayLead(w, file.Id, a.Id) != null) continue;
            if (!Crime.IsDark(file.Kind))
            {
                if (SmallWork.Decide(w, a, file)) return true;
                continue;
            }
            if (file.Kind is "attempt" or "killing")
            {
                if (PoliceRound.Next(w, a, file, false)) return true;
                continue;
            }
            bool Try(string task, string target = "", string topic = "saw") =>
                Start(w, a, file.Id, task, target, topic) == null;
            if (detective)
            {
                if (file.Lead != a.Id && Try("answer")) return true;
                foreach (var clue in file.Clues)
                    if (clue.NeedsLab && Try("lab", clue.Id)) return true;
                foreach (var statement in file.Statements)
                    if (statement.Topic == "confess" && statement.Who != a.Id &&
                        !file.Knows(statement.Who) && Try("name", statement.Who)) return true;
                foreach (var clue in file.Clues)
                    if (clue.Points is { } who && who != a.Id && who != file.Victim &&
                        !file.Knows(who) && Try("name", who)) return true;
                foreach (var lead in PoliceLeads.Places(w, file))
                    if (Try("search", lead.Spot.Id)) return true;
                foreach (var suspect in file.Suspects.OrderByDescending(s => s.Weight.Total))
                    if (suspect.State == "named" && suspect.Weight.Holds && Try("arrest", suspect.Who)) return true;
                foreach (var spot in Detecting.Spots(w, file.Id))
                    if (spot.Done < 1 && Try("search", spot.Id)) return true;
            }
            if (file.Kind == "threat")
                foreach (var clue in file.Clues)
                    if (clue.Points is { } warned && Try("word", warned)) return true;
            foreach (var witness in w.Agents)
                if (witness != a && Grown.Is(witness) && !file.Statements.Any(s => s.Who == witness.Id) &&
                    Try("statement", witness.Id)) return true;
        }
        return false;
    }

    static PoliceDuty? Required(string task, string kind) => task is "take" or "answer" ? Crime.LeadRank(kind) : !Crime.IsDark(kind) && task is "take" or "answer" or "statement" or "search" or "lab" or "ask" or "name" or "clear" or "settle" or "return" ? SmallWork.Rank(kind) : task switch
    {
        "take" or "answer" or "word" or "secure" => PoliceDuty.Calls, "statement" => PoliceDuty.Statements,
        "search" => PoliceDuty.SearchScene, "lab" => PoliceDuty.Lab, "ask" => PoliceDuty.Interview,
        "name" or "clear" or "reopen" => PoliceDuty.CompareSuspects,
        "arrest" or "release" => PoliceDuty.Arrest, "close" => PoliceDuty.RunCase,
        "assign" => PoliceDuty.AssignOfficer, _ => null
    };

    static string? Check(World w, Agent a, PoliceOrder order, out CaseFile? file)
    {
        file = Crime.File(w, order.File);
        if (file == null) return "There is no open file";
        if (Required(order.Task, file.Kind) is not { } duty || !Careers.HasPoliceRank(w, a, duty))
            return "That needs a higher rank";
        if (Crime.MayLead(w, file.Id, a.Id) is { } why) return why;
        if (order.Task == "reopen") return file.State == "cold" ? null : "That case is not cold";
        if (order.Task == "release" && file.State == "solved") return null;
        if (file.State is not ("open" or "charged")) return "The case is closed";
        if (order.Task == "take" && file.Lead == a.Id) return "Already assigned";
        if (order.Task is "ask" or "statement")
        {
            if (order.Topic == "both") return order.Task == "statement" && a.Id != order.Target
                ? Detecting.MayAsk(w, file.Id, order.Target, "saw", "calm") is { } no && Detecting.MayAsk(w, file.Id, order.Target, "heard", "calm") != null ? no : null : "Ask somebody else";
            if (file.Statements.Any(s => s.Who == order.Target && s.Topic == order.Topic && s.Way == order.Way && s.About == order.About))
                return "That question is already in the file";
            if (a.Id == order.Target) return "Ask somebody else";
            if (order.Task == "statement" && (order.Way != "calm" || order.Topic is not ("saw" or "heard")))
                return "Take a calm statement about what they saw or heard";
            return Detecting.MayAsk(w, file.Id, order.Target, order.Topic, order.Way, order.About);
        }
        if (order.Task == "word")
        {
            if (file.Kind != "threat" || file.State != "open" || order.Target == a.Id ||
                !file.Clues.Any(c => c.Points == order.Target) || Life.Find(w, order.Target) is not { } named || !Grown.Is(named))
                return "Take a statement identifying someone first";
            if (w.Life?.Police?.Warnings?.Contains(order.File + "|" + order.Target) == true) return "Already spoken to";
        }
        if (order.Task == "secure") return Crime.MaySecure(w, file.Id) ? null : "That has been seen to";
        if (order.Task == "settle") return Settling.May(w, file.Id, order.Target, order.Topic, a.Id);
        if (order.Task == "return") return order.Target == file.Victim ? Settling.MayReturn(w, file.Id, a.Id) : "It is not theirs";
        if (order.Task == "arrest") return Law.MayArrest(w, file.Id, order.Target, a.Id);
        if (order.Task == "lab" && !file.Clues.Any(c => c.Id == order.Target && c.NeedsLab))
            return "There is nothing to read";
        if (order.Task == "assign")
        {
            if (Life.Find(w, order.Target) is not { } officer || !Careers.HasPoliceRank(w, officer, PoliceDuty.SearchScene))
                return "Choose a detective or above";
            return Crime.MayLead(w, file.Id, officer.Id);
        }
        return null;
    }

    /// <summary>Returns a refusal or starts walking to the task. The shift clock keeps running.</summary>
    public static string? Start(World w, Agent a, string id, string task, string target = "",
        string topic = "saw", string way = "calm", string? about = null)
    {
        if (a.Action is not { Type: "shift", WorkplaceId: Station.Id } shift) return "Start your shift first";
        if (!Shift.CareerWindowOpen(w.Clock.Minute, Careers.Police)) return "The shift is over for today";
        if (shift.PoliceOrder is { } busy) return $"One thing at a time. First {Doing(w, busy)}";
        if (shift.Waypoints != null) return shift.Stage == "return" ? "Back at the desk first" : "The round comes first";
        var order = new PoliceOrder { File = id, Task = task, Target = target, Topic = topic, Way = way, About = about };
        if (Check(w, a, order, out var file) is { } why) return why;
        var goal = new Waypoint(a.X, a.Z, a.Story);
        if (shift.PoliceWait?.Contains(WaitKey(w, order, file!)) == true) return "That route is blocked. Follow another lead";
        order.Left = 5;
        switch (task)
        {
            case "search":
                var spot = PoliceLeads.Find(w, file!, target);
                if (spot == null || spot.Done >= 1) return "Choose an unfinished search spot";
                if (Detecting.MaySearch(w, id, spot.Place) is { } reason) return reason;
                goal = new(spot.X, spot.Z, spot.Story);
                order.Left = SearchMinutes(a, spot.Done);
                break;
            case "lab":
                goal = Station.Lab(w);
                order.Left = 30 - Skills.Level(a, "logic") * 3;
                break;
            case "word":
            case "ask":
            case "statement":
            case "settle":
            case "return":
            case "arrest":
                if (Life.Find(w, target) is not { } person) return "They have gone";
                order.Phone = task is "ask" or "statement" && ((person.Story ?? 0) != (a.Story ?? 0) ||
                    double.Hypot(person.X - a.X, person.Z - a.Z) > 2.4);
                order.Address = Address(person);
                if (!order.Phone) goal = new(person.X, person.Z, person.Story);
                order.Left = task == "ask" ? 15 : topic == "both" ? 8 : 5;
                break;
            case "secure":
            case "answer":
                goal = new(file!.X, file.Z, file.Story);
                break;
        }
        if ((goal.Story ?? 0) != (a.Story ?? 0) || double.Hypot(goal.X - a.X, goal.Z - a.Z) > 1.6)
        {
            var path = PoliceTravel.Route(a, goal);
            if (path == null) return "There is no clear way there";
            shift.Waypoints = path;
            if (shift.Waypoints.Count == 0) shift.Waypoints = null;
        }
        shift.Stuck = shift.Replans = 0;
        shift.PoliceOrder = order;
        shift.Label = order.Phone ? $"Calling {Family.NameOf(w, target)} · {topic}" : file!.Title;
        return null;
    }

    /// <summary>What an order is, in the middle of a sentence.</summary>
    static string Doing(World w, PoliceOrder order)
    {
        var name = Family.NameOf(w, order.Target);
        return order.Task switch
        {
            "statement" or "ask" => order.Phone ? $"the call to {name}" : $"the talk with {name}",
            "search" => "the search", "lab" => "the sample in the lab", "secure" or "answer" => "the scene", "arrest" => $"the arrest of {name}",
            "word" or "settle" => $"the word with {name}", "return" => $"the way to {name} with it", _ => "the file",
        };
    }

    static double Skill(Agent a) => (Skills.Level(a, "logic") * 2 + Skills.Level(a, "charisma")) / 15.0;

    /// <summary>What it takes to go through a spot well, in one go: twenty-odd minutes for a good eye, most of an hour for a new one.</summary>
    static double SearchMinutes(Agent a, double done) => Math.Max(5, Math.Ceiling((1 - done) * Detecting.THOROUGH / (0.6 + 0.8 * Math.Clamp(Skill(a), 0, 1))));

    static string WaitKey(World w, PoliceOrder o, CaseFile file) =>
        o.Task is "arrest" or "word" or "settle" or "return" && Life.Find(w, o.Target) is { } person
            ? $"{o.File}|{o.Task}|{o.Target}|{Address(person)}" :
        $"{o.File}|{o.Task}|{o.Target}|{file.Clues.Count}|{file.Statements.Count}";

    internal static void Blocked(World w, Action shift)
    {
        if (shift.PoliceOrder is { } order && Crime.File(w, order.File) is { } file)
            (shift.PoliceWait ??= new()).Add(WaitKey(w, order, file));
    }

    static string Address(Agent person) => Workplaces.InsideWorkplace(person.X, person.Z)?.Name ??
        Layout.ChunkContaining(person.X, person.Z)?.Name ?? "Cinder Street";

    internal static void Advance(World w, Agent a, Action shift, double minutes)
    {
        if (shift.PoliceOrder is not { } o || shift.Waypoints != null || !(minutes > 0)) return;
        if ((o.Left -= minutes) > 0) return;
        var why = Check(w, a, o, out var file);
        if (why == null && !o.Phone && o.Task is ("arrest" or "word" or "ask" or "statement" or "settle" or "return") &&
            Life.Find(w, o.Target) is { } person && ((person.Story ?? 0) != (a.Story ?? 0) ||
                double.Hypot(a.X - person.X, a.Z - person.Z) > 2.4 || !PoliceTravel.Clear(a, new(person.X, person.Z))))
        {
            var here = Address(person);
            var news = here == o.Address ? $"Moved within {here}" : $"Left {o.Address}. Seen at {here}";
            o.Address = here;
            if (++o.Misses < 2 &&
                PoliceTravel.Route(a, new(person.X, person.Z, person.Story)) is { Count: > 0 } path)
            {
                shift.Label = news;
                shift.Waypoints = path;
                shift.Stuck = shift.Replans = 0;
                o.Left = o.Task == "ask" ? 15 : 5;
                if (a.Role == "player") Actions.Notify(w, news);
                return;
            }
            Blocked(w, shift);
            why = $"Could not reach {Family.NameOf(w, o.Target)}. {news}";
        }
        shift.PoliceOrder = null;
        if (why == null) why = Complete(w, a, o, file!);
        shift.Label = why ?? "Filed the notes";
        if (a.Role == "player" && (why ?? Outcome(w, a, o, file!)) is { } told) Actions.Notify(w, told);
    }

    /// <summary>What came of it, for the one who asked, searched or read. (An arrest, a word or a thing handed back tells itself.)</summary>
    static string? Outcome(World w, Agent a, PoliceOrder o, CaseFile before)
    {
        if (Crime.File(w, o.File) is not { } file) return null;
        switch (o.Task)
        {
            case "take":
            case "answer": return $"The case is yours: {file.Title}";
            case "secure": return "Nobody walks through it now. A detective takes it from here";
            case "name": return $"{Family.NameOf(w, o.Target)} is on the board: {file.Title}";
            case "ask":
            case "statement":
                var answers = file.Statements.Where(s => s.Who == o.Target && s.TakenBy == a.Id && !before.Statements.Any(had => had.Id == s.Id)).ToList();
                if (answers.Count == 0) return null;
                var telling = answers.Where(s => s.Clues.Count > 0 || s.Topic is not ("saw" or "heard")).Select(s => s.Text).Distinct().ToList();
                return $"{Family.NameOf(w, o.Target)}: “{(telling.Count > 0 ? string.Join(". ", telling) : answers.Count > 1 ? "I saw nothing, and heard nothing either" : answers[0].Text)}”";
            case "search":
                var fresh = file.Clues.Where(c => before.Clues.All(had => had.Id != c.Id)).Select(c => c.Text).ToList();
                if (fresh.Count > 0) return $"Found: {string.Join("; ", fresh)}";
                return PoliceLeads.Find(w, file, o.Target) is { Done: < 1 } ? "Nothing so far" : "There is nothing there";
            case "lab": return file.Clues.FirstOrDefault(c => c.Id == o.Target)?.Text;
            case "settle" or "return" or "arrest": return null;
            default: return "Filed the notes";
        }
    }

    static string? Complete(World w, Agent a, PoliceOrder o, CaseFile file)
    {
        var id = file.Id;
        var who = o.Target;
        var skill = Skill(a);
        if (!o.Phone && o.Task is ("ask" or "statement" or "arrest" or "word" or "settle" or "return") &&
            (Life.Find(w, who) is not { } person || (a.Story ?? 0) != (person.Story ?? 0) || double.Hypot(a.X - person.X, a.Z - person.Z) > 2.4))
            return "They moved away";
        switch (o.Task)
        {
            case "word":
                var book = w.Life!.Police ??= new();
                (book.Warnings ??= new()).Add(id + "|" + who);
                Danger.Word(w, id, who, a.Id);
                return null;
            case "secure": return Crime.Secure(w, id, a.Id) ? null : "That has been seen to";
            case "settle": return Settling.Do(w, id, who, o.Topic, a.Id);
            case "return": return Settling.Return(w, id, a.Id);
            case "take":
            case "answer": return Crime.Lead(w, id, a.Id) ? null : "Someone else must take this call";
            case "search":
                var spot = PoliceLeads.Find(w, file, who);
                if (spot == null || (a.Story ?? 0) != spot.Story || double.Hypot(a.X - spot.X, a.Z - spot.Z) > 2) return "Move closer to the spot";
                return Detecting.Search(w, id, who, a.Id, SearchMinutes(a, spot.Done), skill).Refused;
            case "lab":
                var lab = Station.Lab(w);
                return double.Hypot(a.X - lab.X, a.Z - lab.Z) <= 1.6 && Detecting.ReadInLab(w, who, a.Id) != null ? null : "Use the lab table";
            case "statement" when o.Topic == "both":
                var heard = new[] { "saw", "heard" }.Where(topic => file.Kind != "lost" || topic == "saw").Select(topic => Detecting.Ask(w, id, who, a.Id, topic, o.Way, skill)).ToList();
                return heard.Any(answer => answer.Statement != null) ? null : heard[0].Refused;
            case "ask":
            case "statement": return Detecting.Ask(w, id, who, a.Id, o.Topic, o.Way, skill, o.About).Refused;
            case "name": return Detecting.Name(w, id, who, a.Id);
            case "clear": return Detecting.Clear(w, id, who, a.Id);
            case "assign": return Crime.Lead(w, id, who) ? null : "Choose another officer";
            case "close": return Crime.Close(w, id, a.Id) ? null : "Cannot close this case";
            case "reopen": return Crime.TakeUp(w, id, a.Id) ? null : "Cannot reopen this case";
            case "arrest": return Law.Arrest(w, id, who, a.Id).Refused;
            case "release": return Law.CustodyOf(w, who) is { } c && c.CaseId == id && Law.Release(w, c.Id, a.Id, true)
                ? null : "Nobody is held here for that";
            default: return "Choose a duty";
        }
    }
}
