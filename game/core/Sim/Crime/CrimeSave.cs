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
        bool Officer(string? id) => id == Crime.TOWN || Known(id);
        var young = world.Agents.Where((agent) => !Grown.Is(agent)).Select((agent) => agent.Id).ToHashSet();
        bool Young(string? id) => id != null && young.Contains(id);

        if (!Has(Crime.DARK, state.Dark) || state.Dark == "mine") state.Dark = null;
        if (state.Petty != true) state.Petty = null;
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
            (row.By, row.Days, row.Conduct) = (row.By ?? Crime.TOWN, Math.Max(0, Finite(row.Days, 0)), Math.Clamp(Finite(row.Conduct, 0), -100, 100));
            // One cell for one person; and nobody waits for a hearing that is not set.
            if (row.State != "over" && (!locked.Add(row.Who) || row.State == "held" && !(cases[row.CaseId] is { State: "charged" } item && item.Hearing!.Who == row.Who))) (row.State, row.Ended) = ("over", "released");
        }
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
        var highest = state.Cases.Select((item) => item.Id).Concat(state.Cases.SelectMany((item) => item.Statements).Select((said) => said.Id)).Concat(clues).Concat(state.Custody.Select((row) => row.Id))
            .Select((id) => double.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        state.NextId = Math.Max(highest + 1, Math.Floor(Finite(state.NextId, 1)));
    }

    static void CleanCase(Case item, Func<string?, bool> known, Func<string?, bool> officer, Func<string?, bool> young)
    {
        item.Story = Finite(item.Story, 0);
        (item.Reported, item.Closed, item.Stirred) = (Finite(item.Reported), Finite(item.Closed), Finite(item.Stirred, item.At));
        if (!officer(item.Lead)) item.Lead = null;
        if (!known(item.ReportedBy)) item.ReportedBy = null;
        item.Suspects = (item.Suspects ?? new()).Where((row) => row != null && known(row.Who) && !young(row.Who) && Has(SUSPECTS, row.State)).DistinctBy((row) => row.Who).ToList();
        foreach (var row in item.Suspects) (row.By, row.At) = (row.By ?? Crime.TOWN, Finite(row.At, item.At));
        item.Statements = (item.Statements ?? new()).Where((said) => said != null && !string.IsNullOrEmpty(said.Id) && known(said.Who) && Has(Detecting.TOPICS, said.Topic) && Has(Detecting.WAYS, said.Way) && said.Text != null && double.IsFinite(said.At)).DistinctBy((said) => said.Id).ToList();
        foreach (var said in item.Statements) (said.Clues, said.TakenBy) = ((said.Clues ?? new()).Where((id) => id != null).ToList(), said.TakenBy ?? Crime.TOWN);
        var looked = new Js.OrderedMap<double>();
        foreach (var (spot, effort) in item.Looked ?? new()) if (!string.IsNullOrEmpty(spot) && double.IsFinite(effort) && effort > 0) looked[spot] = Math.Min(Detecting.THOROUGH, effort);
        item.Looked = looked;
        item.Stays = (item.Stays ?? new()).Where((stay) => stay != null && known(stay.Who) && !string.IsNullOrEmpty(stay.Place) && double.IsFinite(stay.From) && double.IsFinite(stay.Until)).ToList();
        if (item.Hearing is { } hearing)
        {
            if (!known(hearing.Who) || !double.IsFinite(hearing.At)) item.Hearing = null;
            else (hearing.Proof, hearing.Days, hearing.Fine) = (Finite(hearing.Proof, 0), Math.Max(0, Finite(hearing.Days, 0)), Math.Max(0, Finite(hearing.Fine, 0)));
        }
        if (item.State == "charged" && item.Hearing is not { Guilty: null }) (item.State, item.Hearing) = ("open", null);
    }
}
