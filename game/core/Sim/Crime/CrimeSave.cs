using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Reading crime and justice from a save: whatever is broken is dropped or put right, never trusted. A save without any stays without.</summary>
public static class CrimeSave
{
    static double Finite(double value, double fallback) => double.IsFinite(value) ? value : fallback;
    static double? Finite(double? value) => value is { } v && double.IsFinite(v) ? v : null;
    static bool Has(string[] list, string? word) => word != null && Array.IndexOf(list, word) >= 0;

    static readonly string[] CASES = { "hidden", "open", "cold", "charged", "solved", "closed" };
    static readonly string[] LEFT = { "there", "found", "faded", "cleaned" };
    static readonly string[] SUSPECTS = { "named", "held", "charged", "cleared", "guilty" };
    static readonly string[] CUSTODY = { "held", "jail", "parole", "over" };
    static readonly string[] SHOWS = { "motive", "chance", "means" };

    public static void Clean(World world, LifeState life)
    {
        if (life.Crime is not { } state) return;
        var here = world.Agents.Select((agent) => agent.Id).ToHashSet();
        // (The victim, a suspect or a witness may be gone since, and is still in the tree.)
        var known = (life.Family?.People.Select((person) => person.Id) ?? Enumerable.Empty<string>()).Concat(here).ToHashSet();
        bool Known(string? id) => id != null && known.Contains(id);
        var young = world.Agents.Where((agent) => !Grown.Is(agent)).Select((agent) => agent.Id).ToHashSet();
        bool Young(string? id) => id != null && young.Contains(id);
        bool Officer(string? id) => id == Crime.TOWN || id != null && here.Contains(id) && !young.Contains(id);

        if (!Has(Crime.DARK, state.Dark) || state.Dark == "mine") state.Dark = null;
        state.SmallAt = state.Petty == true ? Finite(state.SmallAt) : null;
        state.Cases = (state.Cases ?? new()).Where((item) => item != null && !string.IsNullOrEmpty(item.Id) && Has(Crime.KINDS, item.Kind) && Has(CASES, item.State) && !string.IsNullOrEmpty(item.Place)
            && double.IsFinite(item.At) && double.IsFinite(item.X) && double.IsFinite(item.Z) && (item.Victim == null || Known(item.Victim)) && (item.Doer == null || Known(item.Doer))
            && !(Crime.IsDark(item.Kind) && (state.Dark == "off" || Young(item.Victim) || Young(item.Doer)))).DistinctBy((item) => item.Id).ToList();
        foreach (var item in state.Cases) CleanCase(item, Known, Officer, Young);
        var cases = state.Cases.ToDictionary((item) => item.Id);
        bool Dark(string id) => !cases.TryGetValue(id, out var item) || Crime.IsDark(item.Kind);

        state.Clues = (state.Clues ?? new()).Where((clue) => clue != null && !string.IsNullOrEmpty(clue.Id) && Has(Crime.CLUES, clue.Kind) && Has(LEFT, clue.State) && double.IsFinite(clue.At) && double.IsFinite(clue.Strength)
            && double.IsFinite(clue.X) && double.IsFinite(clue.Z) && !string.IsNullOrEmpty(clue.Text) && !string.IsNullOrEmpty(clue.Source)
            && (string.IsNullOrEmpty(clue.CaseId) ? state.Dark != "off" && clue.PlanId != null : cases.ContainsKey(clue.CaseId))
            && (clue.Points == null || Known(clue.Points)) && !(Dark(clue.CaseId ?? "") && (Young(clue.Holder) || Young(clue.Points) || Young(clue.Maker)))).DistinctBy((clue) => clue.Id).ToList();
        foreach (var clue in state.Clues)
        {
            (clue.CaseId, clue.Place, clue.Spot, clue.Story) = (clue.CaseId ?? "", clue.Place ?? "", clue.Spot ?? "", Finite(clue.Story, 0));
            clue.Strength = Math.Clamp(clue.Strength, 0, 1);
            if (!Has(SHOWS, clue.Shows)) clue.Shows = "chance";
            clue.Fits = clue.Fits?.Where((id) => Known(id) && !Young(id)).Distinct().ToList() is { Count: > 0 } fits ? fits : null;
            clue.Fades = Finite(clue.Fades);
            clue.FoundAt = Finite(clue.FoundAt);
            // (What only somebody knew who is gone, nobody knows.)
            if (clue.Holder != null && clue.State == "there" && !here.Contains(clue.Holder)) clue.State = "faded";
            if (clue.State == "found") (clue.FoundBy, clue.FoundAt) = (clue.FoundBy ?? Crime.TOWN, clue.FoundAt ?? clue.At);
        }
        var clues = state.Clues.Select((clue) => clue.Id).ToHashSet();
        foreach (var said in state.Cases.SelectMany((item) => item.Statements)) said.Clues.RemoveAll((id) => !clues.Contains(id));

        state.Custody = (state.Custody ?? new()).Where((row) => row != null && !string.IsNullOrEmpty(row.Id) && Has(CUSTODY, row.State) && cases.ContainsKey(row.CaseId ?? "") && double.IsFinite(row.From) && double.IsFinite(row.Until)
            && (row.State == "over" ? Known(row.Who) : here.Contains(row.Who ?? "") && !Young(row.Who))).DistinctBy((row) => row.Id).ToList();
        var locked = new HashSet<string>();
        foreach (var row in state.Custody)
        {
            (row.Cell, row.Sent, row.Jailed, row.Wrote) = (Finite(row.Cell) is double cell && cell >= 0 && cell < 40 ? Math.Floor(cell) : null, Finite(row.Sent), Finite(row.Jailed), Finite(row.Wrote));
            if (row.Way != null && !Has(Jail.WAYS, row.Way)) row.Way = null;
            if (row.Visitor is { } visit && (!here.Contains(visit.Who ?? "") || !double.IsFinite(visit.Until) || !double.IsFinite(visit.Sent) || !double.IsFinite(visit.Stood))) row.Visitor = null;
            var seen = new Js.OrderedMap<double>();
            foreach (var (who, at) in row.Seen ?? new()) if (Known(who) && double.IsFinite(at)) seen[who] = at;
            row.Seen = seen;
            row.Children = (row.Children ?? new()).Where(Known).Distinct().ToList();
            (row.By, row.Days, row.Conduct) = (row.By ?? Crime.TOWN, Math.Max(0, Finite(row.Days, 0)), Math.Clamp(Finite(row.Conduct, 0), -100, 100));
            // One cell for one person; and nobody waits for a hearing that is not set.
            if (row.State != "over" && (!locked.Add(row.Who) || row.State == "held" && !(cases[row.CaseId] is { State: "charged" } item && item.Hearing!.Who == row.Who))) (row.State, row.Ended) = ("over", "released");
        }
        Before(world, state, here, known, young);
        // And nobody is charged who is not held.
        foreach (var item in state.Cases)
        {
            if (item.State != "charged" || state.Custody.Exists((row) => row.CaseId == item.Id && row.State == "held")) continue;
            (item.State, item.Hearing) = ("open", null);
            foreach (var row in item.Suspects) if (row.State is "charged" or "held") row.State = "named";
        }
        state.Events = (state.Events ?? new()).Where((item) => item != null && Has(Crime.EVENTS, item.Kind) && cases.ContainsKey(item.CaseId ?? "") && double.IsFinite(item.Serial) && double.IsFinite(item.At)).OrderBy((item) => item.Serial).TakeLast(Crime.KEEP_EVENTS).ToList();
        foreach (var item in state.Events) item.Text ??= "";
        state.NextEvent = Math.Max(Math.Floor(Finite(state.NextEvent, 1)), state.Events.Count > 0 ? state.Events[^1].Serial + 1 : 1);
        var highest = state.Cases.Select((item) => item.Id).Concat(state.Cases.SelectMany((item) => item.Statements).Select((said) => said.Id)).Concat(clues).Concat(state.Custody.Select((row) => row.Id)).Concat(state.Plans.Select((plan) => plan.Id)).Concat(state.Signs.Select((sign) => sign.Id))
            .Select((id) => double.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        state.NextId = Math.Max(highest + 1, Math.Floor(Finite(state.NextId, 1)));
    }

    static readonly string[] PLANS = { "planning", "ready", "moment", "away", "over" };

    /// <summary>Motives, plans, signs and whoever has not been found yet.</summary>
    static void Before(World world, CrimeState state, HashSet<string> here, HashSet<string> known, HashSet<string> young)
    {
        bool Grownup(string? id) => id != null && here.Contains(id) && !young.Contains(id);
        var off = state.Dark == "off";
        (state.Looked, state.Calm, state.Brooded) = (Finite(state.Looked, 0), Finite(state.Calm, 0), Finite(state.Brooded, 0));
        foreach (var bond in world.Life!.Bonds)
        {
            (bond.EnemiesSince, bond.Sworn) = (off ? null : Finite(bond.EnemiesSince), off ? null : Finite(bond.Sworn));
            if (bond.Sworn == null) bond.SwornOver = null;
        }
        state.Grudges = (state.Grudges ?? new()).Where((row) => row != null && !off && Grownup(row.Who) && Grownup(row.Target) && row.Who != row.Target && double.IsFinite(row.Heat)).DistinctBy((row) => (row.Who, row.Target)).ToList();
        foreach (var row in state.Grudges) (row.Heat, row.Since, row.Eased, row.Kind, row.Text) = (Math.Clamp(row.Heat, 0, 100), Finite(row.Since, 0), Finite(row.Eased, 0), row.Kind ?? "", row.Text ?? "");
        foreach (var row in state.Grudges)
        {
            row.Hot = Finite(row.Hot);
            row.Wounds = (row.Wounds ?? new()).Where((wound) => wound != null && !string.IsNullOrEmpty(wound.Kind) && double.IsFinite(wound.Force)).DistinctBy((wound) => wound.Kind).ToList();
            foreach (var wound in row.Wounds) (wound.Force, wound.Worst, wound.Text, wound.Counted) = (Math.Clamp(wound.Force, 0, 1), Finite(wound.Worst, 0), wound.Text ?? "", (wound.Counted ?? new()).Where((id) => id != null).ToList());
        }
        state.Plans = (state.Plans ?? new()).Where((plan) => plan != null && !off && !string.IsNullOrEmpty(plan.Id) && Has(PLANS, plan.State) && double.IsFinite(plan.Since)
            && (plan.State is "over" or "away" ? known.Contains(plan.Who ?? "") && known.Contains(plan.Target ?? "") && !young.Contains(plan.Who!) && !young.Contains(plan.Target!) : Grownup(plan.Who) && Grownup(plan.Target) && plan.Who != plan.Target)).DistinctBy((plan) => plan.Id).ToList();
        foreach (var plan in state.Plans)
        {
            (plan.Kind, plan.Text, plan.Doubt) = (plan.Kind ?? "", plan.Text ?? "", Math.Clamp(Finite(plan.Doubt, 0), 0, 100));
            (plan.Next, plan.Tries, plan.Postponed, plan.Hour, plan.MomentUntil) = (Finite(plan.Next, 0), Math.Max(0, Finite(plan.Tries, 0)), Math.Max(0, Finite(plan.Postponed, 0)), Finite(plan.Hour), Finite(plan.MomentUntil));
            if (plan.End != null && !Plots.Ended(plan.End)) plan.End = null;
            if (Way.Of(plan.Way) == null) plan.Way = null;
            if (plan.Place is not ("home" or "out")) plan.Place = Way.Of(plan.Way)?.Places[0];
            if (plan.Alibi != null && Layout.ChunkById(plan.Alibi) == null) plan.Alibi = null;
            var had = plan.Steps ?? new();
            plan.Steps = Plots.STEPS.Select((id) => had.Find((step) => step?.Id == id) ?? new PlanStep { Id = id }).ToList();
            if (plan.Errand is { } errand && (errand.For == null || !new[] { errand.X, errand.Z, errand.Story, errand.Need, errand.Stood, errand.Until, errand.Sent }.All(double.IsFinite) || errand.For is not ("deed" or "away") && !Has(Plots.STEPS, errand.For))) plan.Errand = null;
            // What has nothing left to go on goes back to where it can go on from.
            if (plan.State is "moment" && plan.MomentUntil == null) plan.State = "ready";
            if (plan.State == "ready" && (plan.Way == null || plan.Hour == null)) plan.State = "planning";
            if (plan.State == "planning" && plan.Way == null) foreach (var step in plan.Steps) if (step.Id is "way" or "thing") step.State = "todo";
            foreach (var step in plan.Steps)
            {
                step.At = Finite(step.At);
                if (step.State != "done" && step.State != "todo" && !(step.State == "doing" && plan.Errand?.For == step.Id)) step.State = "todo";
            }
            if (plan.Errand != null && Has(Plots.STEPS, plan.Errand.For) && plan.Steps.Find((step) => step.Id == plan.Errand.For)!.State != "doing") plan.Errand = null;
            if (plan.State == "planning" && plan.Steps.TrueForAll((step) => step.State == "done")) plan.State = plan.Hour == null ? "over" : "ready";
            plan.Notices = (plan.Notices ?? new()).Where((row) => row != null && known.Contains(row.Who ?? "") && double.IsFinite(row.At)).ToList();
            foreach (var row in plan.Notices) (row.Step, row.Talked) = (row.Step ?? "", Finite(row.Talked));
            plan.Seen = (plan.Seen ?? new()).Where((row) => row != null && known.Contains(row.Who ?? "") && (row.Of == null || known.Contains(row.Of)) && !string.IsNullOrEmpty(row.Place) && new[] { row.X, row.Z, row.Story, row.At }.All(double.IsFinite)).ToList();
        }
        state.Signs = (state.Signs ?? new()).Where((sign) => sign != null && !off && !string.IsNullOrEmpty(sign.Id) && Grownup(sign.Target) && !string.IsNullOrEmpty(sign.Text) && double.IsFinite(sign.At) && state.Plans.Exists((plan) => plan.Id == sign.PlanId)).DistinctBy((sign) => sign.Id).ToList();
        foreach (var sign in state.Signs) (sign.Kind, sign.About, sign.By) = (sign.Kind ?? "", known.Contains(sign.About ?? "") ? sign.About : null, known.Contains(sign.By ?? "") ? sign.By : null);
        var seen = new Js.OrderedMap<double>();
        foreach (var (who, at) in state.LastSeen ?? new()) if (!off && known.Contains(who) && double.IsFinite(at)) seen[who] = at;
        state.LastSeen = seen;
        var spots = new Js.OrderedMap<SeenSpot>();
        foreach (var (who, spot) in state.LastSpot ?? new()) if (seen.ContainsKey(who) && spot != null && new[] { spot.X, spot.Z, spot.Story }.All(double.IsFinite)) spots[who] = spot;
        state.LastSpot = spots;
        foreach (var item in state.Cases) item.Ashamed = item.Ashamed?.Where((id) => id != null && known.Contains(id)).Distinct().ToList() is { Count: > 0 } ashamed ? ashamed : null;
        state.Bodies = (state.Bodies ?? new()).Where((body) => body != null && !off && known.Contains(body.Who ?? "") && !here.Contains(body.Who!) && !string.IsNullOrEmpty(body.Name) && new[] { body.At, body.X, body.Z, body.Story }.All(double.IsFinite)).DistinctBy((body) => body.Who).ToList();
        foreach (var body in state.Bodies) (body.Heir, body.Marks) = body.Marks is > 0 and < 1e9 && here.Contains(body.Heir ?? "") ? (body.Heir, body.Marks) : (null, null);
        foreach (var body in state.Bodies)
        {
            (body.CaseId, body.HouseholdId, body.Place, body.Years) = (body.CaseId ?? "", body.HouseholdId ?? "", body.Place ?? "", Finite(body.Years, 0));
            body.Close = (body.Close ?? new()).Where((row) => row != null && known.Contains(row.Who ?? "") && double.IsFinite(row.How)).ToList();
            foreach (var row in body.Close) row.Relation ??= "";
            if (body.Left is { } left)
            {
                if (left.Who?.Id != body.Who) { body.Left = null; continue; }
                (left.At, left.Seat) = (Finite(left.At, 0), Finite(left.Seat, 0));
                left.Relationships = (left.Relationships ?? new()).Where((row) => row?.A != null && row.B != null).ToList();
                left.Feelings = (left.Feelings ?? new()).Where((row) => row?.From != null && row.To != null).ToList();
                left.Kin = (left.Kin ?? new()).Where((row) => row?.A != null && row.B != null).ToList();
                left.Bonds = (left.Bonds ?? new()).Where((row) => row?.A != null && row.B != null).ToList();
                left.Promises = (left.Promises ?? new()).Where((row) => row?.From != null && row.To != null).ToList();
                left.Wants = (left.Wants ?? new()).Where((row) => row?.Of != null && !string.IsNullOrEmpty(row.Want?.Id)).ToList();
                left.Events = (left.Events ?? new()).Where((row) => row?.Id != null).ToList();
            }
        }
        state.Trail = (state.Trail ?? new()).Where((stay) => stay != null && known.Contains(stay.Who ?? "") && !string.IsNullOrEmpty(stay.Place) && double.IsFinite(stay.From) && double.IsFinite(stay.Until)).ToList();
        var locks = new Js.OrderedMap<double>();
        foreach (var (home, until) in state.Locks ?? new()) if (!string.IsNullOrEmpty(home) && double.IsFinite(until)) locks[home] = until;
        state.Locks = locks;
    }

    static void CleanCase(Case item, Func<string?, bool> known, Func<string?, bool> officer, Func<string?, bool> young)
    {
        item.Story = Finite(item.Story, 0);
        (item.Reported, item.Closed, item.Stirred) = (Finite(item.Reported), Finite(item.Closed), Finite(item.Stirred, item.At));
        if (!officer(item.Lead)) item.Lead = null;
        if (!known(item.ReportedBy)) item.ReportedBy = null;
        item.Suspects = (item.Suspects ?? new()).Where((row) => row != null && known(row.Who) && !young(row.Who) && Has(SUSPECTS, row.State)).DistinctBy((row) => row.Who).ToList();
        foreach (var row in item.Suspects) (row.By, row.At, row.Acquitted, row.Denied, row.Cleared) = (row.By ?? Crime.TOWN, Finite(row.At, item.At), Finite(row.Acquitted), Finite(row.Denied), Finite(row.Cleared));
        // (Before 7a2ee557 was merged, a wrong once put right went on counting for whoever was found guilty after it.)
        if (item.PutRight == true && item.State == "solved" && item.Hearing is { Guilty: true } proved && item.Suspects.Exists((row) => row.Who == proved.Who && row.State == "guilty")) item.PutRight = null;
        item.Statements = (item.Statements ?? new()).Where((said) => said != null && !string.IsNullOrEmpty(said.Id) && known(said.Who) && !young(said.Who) && (Has(Detecting.TOPICS, said.Topic) || said.Topic == "confess") && Has(Detecting.WAYS, said.Way) && said.Text != null && double.IsFinite(said.At)).DistinctBy((said) => said.Id).ToList();
        foreach (var said in item.Statements) (said.Denies, said.Backs, said.Clues, said.TakenBy) = (known(said.Denies) ? said.Denies : null, known(said.Backs) ? said.Backs : null, (said.Clues ?? new()).Where((id) => id != null).ToList(), said.TakenBy ?? Crime.TOWN);
        var looked = new Js.OrderedMap<double>();
        foreach (var (spot, effort) in item.Looked ?? new()) if (!string.IsNullOrEmpty(spot) && double.IsFinite(effort) && effort > 0) looked[spot] = Math.Min(Detecting.THOROUGH, effort);
        item.Looked = looked;
        item.Stays = (item.Stays ?? new()).Where((stay) => stay != null && known(stay.Who) && !string.IsNullOrEmpty(stay.Place) && double.IsFinite(stay.From) && double.IsFinite(stay.Until)).ToList();
        (item.Guilt, item.Found) = (Finite(item.Guilt) is double guilt ? Math.Clamp(guilt, 0, 100) : null, Finite(item.Found));
        if (!known(item.Hush)) item.Hush = null;
        if (item.Secured != Crime.TOWN && !known(item.Secured)) item.Secured = null;
        item.Worded = Finite(item.Worded);
        item.Marks = Finite(item.Marks) is double marks ? Math.Clamp(marks, 0, 200) : null;
        if (item.Settled != "returned" && !Has(Settling.HOW, item.Settled)) item.Settled = null;
        item.Afraid = item.Afraid?.Where((id) => known(id)).Distinct().ToList() is { Count: > 0 } afraid ? afraid : null;
        item.Rows = item.Rows?.Where((id) => known(id)).Distinct().ToList() is { Count: > 0 } rows ? rows : null;
        if (item.Press is { } press && (!known(press.From) || !double.IsFinite(press.Until))) item.Press = null;
        if (item.Errand is { } errand && (!After.Goes(errand.For) || !new[] { errand.X, errand.Z, errand.Story, errand.Need, errand.Stood, errand.Until, errand.Sent }.All(double.IsFinite))) item.Errand = null;
        if (item.Errand == null || !known(item.ErrandTo)) item.ErrandTo = null;
        if (item.Done != null)
        {
            var done = new Js.OrderedMap<double>();
            foreach (var (id, times) in item.Done) if (!string.IsNullOrEmpty(id) && double.IsFinite(times) && times > 0) done[id] = times;
            item.Done = done.Count > 0 ? done : null;
        }
        if (item.House != null && Layout.ChunkById(item.House) == null) item.House = null;
        if (item.Hearing is { } hearing)
        {
            if (!known(hearing.Who) || young(hearing.Who) || !double.IsFinite(hearing.At)) item.Hearing = null;
            else (hearing.Proof, hearing.Days, hearing.Fine) = (Finite(hearing.Proof, 0), Math.Max(0, Finite(hearing.Days, 0)), Math.Max(0, Finite(hearing.Fine, 0)));
        }
        if (item.Hearing is { } heard)
        {
            heard.Goers = heard.Goers?.Where((goer) => goer != null && known(goer.Who) && double.IsFinite(goer.Until) && double.IsFinite(goer.Sent) && double.IsFinite(goer.Stood)).ToList();
            heard.Came = heard.Came?.Where((id) => known(id)).Distinct().ToList();
        }
        if (item.State == "charged" && item.Hearing is not { Guilty: null }) (item.State, item.Hearing) = ("open", null);
    }
}
