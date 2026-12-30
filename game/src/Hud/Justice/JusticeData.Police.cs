#if HEARTH_POLICE
using System;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Hud;

public static partial class JusticeData
{
    static string Question(string topic) => topic switch
    {
        "where" => "Where were you?", "saw" => "What did you see?",
        "heard" => "What did you hear?", _ => "A question about someone"
    };

    // NextNeeds exposes the target in its label only. Don't copy the promotion table:
    // keep the original condition if it isn't a known skill or already reports progress.
    static string Progress(Agent a, WorkNeed need)
    {
        if (need.Done) return need.Label;
        var parts = need.Label.Split(" level ", StringSplitOptions.None);
        if (parts.Length == 2 && int.TryParse(parts[1], out var goal))
        {
            var skill = Skills.IDS.FirstOrDefault(id => id.Equals(parts[0], StringComparison.OrdinalIgnoreCase)
                || Skills.Label(id) == parts[0]);
            if (skill != null) return $"{parts[0]} {Skills.Level(a, skill)} of {goal}";
        }
        // These targets are private to Careers. Show the actual score, not a guessed goal.
        if (need.Label == "Good standing") return $"{need.Label} · {Math.Floor(a.Life!.Standing)}";
        if (need.Label == $"{Careers.CrewOf(Careers.Police)?.Boss} thinks well of them")
            return $"{need.Label} · {Math.Floor(a.Life!.Work?.Boss ?? 0)}";
        return need.Label;
    }

    static string HearingAdvice(World w, JusticeRoute route, Weight weight)
    {
        // The police order carries the hearing advice for named suspects. On a short
        // card keep just the first gap; Lacks also covers people not yet named.
        var order = $"arrest|{route.File}|{route.Person}";
        var advice = Duties.DutyViewOf(w, Station.Id)?.Choices.FirstOrDefault(c => c.Id == order)?.Detail;
        if (advice != null)
        {
            if (weight.Lacks.Count > 1 && advice.IndexOf(weight.Lacks[0], StringComparison.Ordinal) is var at && at >= 0)
                return advice[..(at + weight.Lacks[0].Length)];
            return advice;
        }
        if (weight.Holds) return "Enough for court";
        return weight.Lacks.FirstOrDefault() is { } why ? $"Too thin for court: {why}" : "Too thin for court";
    }

    static JusticePage? PolicePage(World w, Agent a, JusticeRoute r)
    {
        bool Can(PoliceDuty duty) => Careers.HasPoliceRank(w, a, duty);
        var shift = a.Action is { Type: "shift", WorkplaceId: Station.Id } on ? on : null;
        var busy = shift?.PoliceOrder;
        string? progress = busy == null ? null :
            $"{(shift!.Waypoints != null ? "Walking" : "On duty")} · {busy.Task} · {Math.Ceiling(busy.Left)} min";
        if (r.Page is "career" or "desk" or "files")
        {
            int rank = (int)Life.JobStep(w, a.Id), count = Careers.Rungs(Careers.Police);
            var job = Careers.StepAt(Careers.Police, rank)!;
            var end = Careers.CareerOf(Careers.Police)!.ShiftEndSeconds / 60;
            string work = shift == null ? "Off duty" : $"{Math.Max(0, Math.Ceiling(end - w.Clock.Minute))} min left";
            var desk = new JusticePage(r, r.Page == "files" ? "Case board" : "Police", job.Title,
                $"{a.Name} · {work}", "briefcase", a.Id, $"Rank {rank + 1} of {count}", (rank + 1d) / count);
            if (progress != null) desk.Lines.Add(new(progress, Icon: "clock"));
            if (r.Page == "files")
            {
                foreach (var item in Crime.Files(w).OrderBy(f => f.State != "open").ThenByDescending(f => f.Reported))
                    desk.Lines.Add(new(item.Title, $"{item.State} · {Where(item.Place)} · {When(item.Reported ?? item.At)}",
                        "book-open-text", Open: new("case", item.Id), Refused: Crime.MayLead(w, item.Id, a.Id)));
                if (desk.Lines.Count == 0) desk.Lines.Add(new("No reports yet"));
            }
            else if (r.Page == "career")
            {
                if (rank + 1 < count)
                    desk.Lines.Add(new($"Next · {Careers.StepAt(Careers.Police, rank + 1)!.Title}", Icon: "star"));
                foreach (var need in Careers.NextNeeds(w, a).OrderBy(n => n.Done))
                    desk.Lines.Add(new(Progress(a, need), Icon: need.Done ? "check-circle" : "clock"));
            }
            else
            {
                if (Duties.DutyViewOf(w, Station.Id) is { } duty && a.Role == "player")
                    foreach (var task in duty.Choices)
                    {
                        if (task.Id == nameof(PoliceDuty.PlanShift))
                        {
                            // The rule toggles. Bind the requested destination so a delayed
                            // second press cannot toggle the simulation back.
                            bool help = a.Life?.Work?.Way == "help";
                            desk = desk with { Assignment = new(help ? Help : Own,
                                Send: new("duty", task.Id, help ? "steady" : "help")) };
                        }
                        else if (!task.Id.StartsWith("arrest|", StringComparison.Ordinal)) // Charge only after review.
                            desk.Lines.Add(new(task.Label, task.Id == "Desk" ? duty.Demand : task.Detail ?? "", "briefcase",
                                Send: task.NoteOnly ? null : new("duty", task.Id)));
                    }
                desk.Foot.Add(new("Case board", Icon: "book", Open: new("files")));
                if (rank + 1 < count) desk.Foot.Add(new("Next rank", Icon: "star", Open: new("career")));
            }
            return desk;
        }

        // File is already redacted by the sim. Never inspect the underlying case, clues or witnesses.
        if (Crime.File(w, r.File) is not { } file || Crime.MayLead(w, r.File, a.Id) != null) return null;
        var note = $"{Where(file.Place)} · {When(file.At)}";
        var title = r.Page switch
        {
            "clues" => "Clues", "people" => "People of interest", "person" => "The evidence",
            "search" => "Look for clues", "ask" or "topic" or "way" => "Ask someone",
            "charge" => "Before an arrest", "statements" => "Statements", _ => "Case board"
        };
        var page = new JusticePage(r, title, file.Title, note, "book-open-text");
        if (progress != null) page.Lines.Add(new(progress, Icon: "clock"));
        void Order(string text, string verb, string target = "", string detail = "", string? reason = null,
            string icon = "book", string way = "", string topic = "")
        {
            reason ??= busy != null ? progress : null;
            page.Lines.Add(new(text, reason ?? detail, icon, Send: new(verb, target, way, topic), Refused: reason));
        }
        var working = file.State is "open" or "charged";
        var compare = Can(PoliceDuty.CompareSuspects);
        bool CanAsk() => working && Can(PoliceDuty.Statements);
        switch (r.Page)
        {
            case "case":
                var lead = file.Lead == null ? "No lead yet" : $"Lead · {Who(w, file.Lead)}";
                page.Lines.Add(new(file.Victim == null ? file.State : $"{Who(w, file.Victim)} · {file.State}", lead, "users", file.Victim));
                page.Lines.Add(new($"Clues · {file.Clues.Count}", Icon: "eye", Open: new("clues", r.File)));
                page.Lines.Add(new($"Statements · {file.Statements.Count}", Icon: "chats", Open: new("statements", r.File)));
                if (compare) page.Lines.Add(new("People of interest", Icon: "users", Open: new("people", r.File)));
                if (file.Hearing is { } hearing)
                    page.Lines.Add(new($"Hearing · {Who(w, hearing.Who)}", When(hearing.At), "calendar-dots"));
                if (working && Can(PoliceDuty.Calls) && file.Lead == null) Order("Answer call", "answer");
                if (file.State == "cold" && compare) Order("Reopen case", "reopen");
                if (working && Can(PoliceDuty.SearchScene)) page.Foot.Add(new("Look for clues", Icon: "eye", Open: new("search", r.File)));
                if (CanAsk()) page.Foot.Add(new("Ask someone", Icon: "chats", Open: new("ask", r.File)));
                break;
            case "search" when working && Can(PoliceDuty.SearchScene):
                foreach (var spot in Detecting.Spots(w, r.File))
                    Order(spot.Label, "search", spot.Id, spot.Done >= 1 ? "Searched" : spot.Done > 0 ? "Partly searched" : "Not searched",
                        Detecting.MaySearch(w, r.File, spot.Place), "eye");
#if HEARTH_LEADS
                foreach (var leadSpot in PoliceLeads.Places(w, file))
                    Order(leadSpot.Spot.Label, "search", leadSpot.Spot.Id, leadSpot.Reason, icon: "eye");
#endif
                break;
            case "clues":
                foreach (var clue in file.Clues.OrderByDescending(c => c.FoundAt))
                {
                    var found = $"{Where(clue.Place)} · {When(clue.FoundAt)} · {Who(w, clue.FoundBy)}";
                    var points = clue.NeedsLab ? "Needs the lab" : clue.Points == null ? "" : $"{Who(w, clue.Points)} · {clue.Shows}";
                    page.Lines.Add(new(clue.Text, points == "" ? found : $"{found}\n{points}", "eye"));
                    if (working && clue.NeedsLab && Can(PoliceDuty.Lab)) Order("Read at the lab", "lab", clue.Id);
                }
                if (file.Clues.Count == 0) page.Lines.Add(new("Nothing found yet"));
                break;
            case "statements":
                foreach (var said in file.Statements)
                {
                    page.Lines.Add(new(said.Text, $"{Who(w, said.Who)} · {When(said.At)}", "chats", said.Who));
                    foreach (var clash in file.Clashes.Where(c => c.StatementId == said.Id))
                        page.Lines.Add(new(clash.Text, file.Clues.FirstOrDefault(c => c.Id == clash.ClueId)?.Text ?? "", "warning"));
                }
                if (file.Statements.Count == 0) page.Lines.Add(new("Nobody asked yet"));
                break;
            case "people" when compare:
            case "ask" when CanAsk():
                foreach (var p in w.Agents.Where(p => p != a && Grown.Is(p) && (r.Page == "ask" || p.Id != file.Victim))
                    .OrderByDescending(p => file.Suspects.Any(s => s.Who == p.Id)))
                {
                    var suspect = file.Suspects.FirstOrDefault(s => s.Who == p.Id);
                    page.Lines.Add(new(p.Name, r.Page == "ask" || suspect == null ? "" : $"{suspect.State} · {suspect.Weight.Total:0}/100",
                        "users", p.Id, new(r.Page == "ask" ? "topic" : "person", r.File, p.Id)));
                }
                break;
            case "topic" when CanAsk():
                foreach (var topic in Detecting.TOPICS)
                {
                    if (topic == "about" || topic == "where" && !Can(PoliceDuty.Interview)) continue;
                    page.Lines.Add(new(Question(topic), Who(w, r.Person), "chats", r.Person, new("way", r.File, r.Person, topic)));
                }
                break;
            case "way" when CanAsk():
                bool interview = Can(PoliceDuty.Interview);
                foreach (var way in Detecting.WAYS)
                    if (interview || way == "calm")
                        Order($"Ask {Who(w, r.Person)} · {way}", interview ? "ask" : "statement", r.Person, "",
                            Detecting.MayAsk(w, r.File, r.Person, r.Detail, way), "chats", way, r.Detail);
                break;
            case "person" or "charge" when compare:
                if (w.Agents.Find(p => p.Id == r.Person) is not { } person || !Grown.Is(person) || person == a) return null;
                var weight = Law.Weigh(w, r.File, person.Id);
                page = page with { Head = person.Name, Person = person.Id, Note = file.Title,
                    Meter = $"Evidence · {weight.Total:0}/100", Share = weight.Total / 100,
                    CourtMark = Law.PROVED / 100, Advice = HearingAdvice(w, r, weight) };
                var blocked = Law.MayArrest(w, r.File, person.Id, a.Id);
                if (r.Page == "charge")
                {
                    page.Lines.Add(new("Held until the hearing", "The court weighs the evidence then.", "clock"));
                    var cost = "An innocent person loses their freedom. Release them to reopen the case.";
#if HEARTH_JAIL
                    cost = $"The town pays {Jail.AMENDS:0} marks. Release reopens the case but the hurt remains.";
#endif
                    page.Lines.Add(new("If you’re wrong", cost, "warning"));
                    if (Can(PoliceDuty.Arrest)) Order("Charge and arrest", "arrest", person.Id, reason: blocked, icon: "warning");
                    break;
                }
                page.Lines.Add(new("Against", $"Motive {weight.Motive:P0} · Chance {weight.Chance:P0} · Means {weight.Means:P0}", "eye"));
                page.Lines.Add(new("In their favour", weight.Vouched ? "Someone backs their account." : "No corroborated alibi on file.", "chats"));
                foreach (var clue in file.Clues.Where(c => !c.NeedsLab && weight.Clues.Contains(c.Id)))
                    page.Lines.Add(new(clue.Text, clue.Shows ?? "", "book"));
                foreach (var clash in file.Clashes.Where(c => file.Statements.Any(s => s.Id == c.StatementId && s.Who == person.Id)))
                    page.Lines.Add(new(clash.Text, "Contradiction", "warning"));
                var named = file.Suspects.FirstOrDefault(s => s.Who == person.Id);
                if (working && named is null or { State: "cleared" }) Order("Name as suspect", "name", person.Id);
                if (working && named is { State: "named" })
                {
                    Order("Clear name", "clear", person.Id);
                    if (Can(PoliceDuty.Arrest)) page.Foot.Add(new("Consider charge", blocked ?? "", "warning", Open: new("charge", r.File, person.Id)));
                }
                if (Can(PoliceDuty.Arrest) && Law.CustodyOf(w, person.Id)?.CaseId == r.File) Order("Release", "release", person.Id);
                break;
            default: return null;
        }
        return page;
    }
}
#endif
