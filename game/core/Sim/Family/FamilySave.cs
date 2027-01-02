using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Reading the families from a save: whatever is broken is dropped or put right, never trusted. A save without them gets them on its first life tick.</summary>
public static class FamilySave
{
    static double Finite(double value, double fallback) => double.IsFinite(value) ? value : fallback;

    static double Level(double value) => Math.Max(0, Math.Min(100, Finite(value, 60)));

    static OrderedMap<double> Numbers(OrderedMap<double>? map)
    {
        var clean = new OrderedMap<double>();
        foreach (var (key, value) in map ?? new()) if (!string.IsNullOrEmpty(key) && double.IsFinite(value)) clean[key] = value;
        return clean;
    }

    public static void CleanAgent(Agent agent, AgentLife life)
    {
        if (life.Expecting is double expecting && !double.IsFinite(expecting)) life.Expecting = null;
        if (life.OffDay is double off && !double.IsFinite(off)) life.OffDay = null;
        if (life.Tend is double tend && !double.IsFinite(tend)) life.Tend = null;
        if (life.Youth is not { } youth) return;
        if (Aging.YearsOf(agent) >= Grown.YEARS)
        {
            life.Youth = null;
            return;
        }
        youth.Grade = Level(youth.Grade);
        youth.SchoolDays = Math.Max(0, Finite(youth.SchoolDays, 0));
        youth.Schooled = Finite(youth.Schooled, -1);
        youth.Homework = Finite(youth.Homework, -1);
        youth.HomeworkDays = Math.Max(0, Finite(youth.HomeworkDays, 0));
        youth.Helped = Math.Max(0, Finite(youth.Helped, 0));
        youth.Warm = Math.Max(0, Finite(youth.Warm, 0));
        youth.Hard = Math.Max(0, Finite(youth.Hard, 0));
        youth.Played = Math.Max(0, Finite(youth.Played, 0));
        youth.Beside = Numbers(youth.Beside);
    }

    public static void Clean(World world, LifeState life)
    {
        Grown.Guard(world);
        if (life.Family is not { } state) return;
        var agents = new HashSet<string>(world.Agents.Select((agent) => agent.Id));
        var homes = new HashSet<string>(world.Households.Select((home) => home.Id));
        state.People = (state.People ?? new()).Where((person) => person != null && !string.IsNullOrEmpty(person.Id)).GroupBy((person) => person.Id).Select((group) => group.First()).ToList();
        var tree = new HashSet<string>(state.People.Select((person) => person.Id));
        foreach (var person in state.People)
        {
            if (string.IsNullOrEmpty(person.Name)) person.Name = "Someone";
            person.Frame ??= "";
            person.Parents = (person.Parents ?? new()).Where((id) => id != null && id != person.Id && tree.Contains(id)).Distinct().Take(2).ToList();
            (person.Siblings, person.Kin) = (Known(person.Siblings), Known(person.Kin));
            List<string>? Known(List<string>? ids) => ids?.Where((id) => id != null && id != person.Id && tree.Contains(id)).Distinct().ToList() is { Count: > 0 } kept ? kept : null;
            person.Partners = person.Partners?.Where((id) => id != null && id != person.Id && tree.Contains(id)).Distinct().ToList();
            if (person.Partners?.Count == 0) person.Partners = null;
            if (person.Born is double born && !double.IsFinite(born)) person.Born = null;
            if (person.Grew is double grew && !double.IsFinite(grew)) person.Grew = null;
            if (person.Came is double came && !double.IsFinite(came)) person.Came = null;
            if (person.Until is double until && !double.IsFinite(until)) person.Until = null;
            if (person.Aged is double aged && !double.IsFinite(aged)) person.Aged = null;
            if (agents.Contains(person.Id) || person.Left is double left && !double.IsFinite(left)) person.Left = null;
            // Nobody who lives here is dead.
            if (agents.Contains(person.Id) || person.Died is double died && !double.IsFinite(died)) (person.Died, person.Aged) = (null, null);
        }
        Untangle(state);
        state.Expecting = (state.Expecting ?? new()).Where((row) => row != null && agents.Contains(row.A ?? "") && row.B != null && double.IsFinite(row.Since) && double.IsFinite(row.Due) && Adult(world, row.A) && (Adult(world, row.B) || !agents.Contains(row.B)))
            .Select((row) => { row.Kind = row.Kind == "adoption" ? "adoption" : "pregnancy"; row.Told = (row.Told ?? new()).Where((id) => id != null).Distinct().ToList(); return row; })
            .GroupBy((row) => row.A).Select((group) => group.First()).ToList();
        state.Infants = (state.Infants ?? new()).Where((infant) => infant != null && !string.IsNullOrEmpty(infant.Id) && !agents.Contains(infant.Id) && double.IsFinite(infant.Years)).GroupBy((infant) => infant.Id).Select((group) => group.First()).ToList();
        foreach (var infant in state.Infants)
        {
            if (string.IsNullOrEmpty(infant.Name)) infant.Name = "Little one";
            infant.Years = Math.Max(0, Math.Min(4.999, infant.Years));
            (infant.Fed, infant.Comfort, infant.Clean, infant.Rest) = (Level(infant.Fed), Level(infant.Comfort), Level(infant.Clean), Level(infant.Rest));
            if (infant.Crying is double crying && !double.IsFinite(crying)) infant.Crying = null;
            if (infant.Low is double low && !double.IsFinite(low)) infant.Low = null;
            infant.CaredAt = Finite(infant.CaredAt, 0);
            infant.Missed = Math.Max(0, Finite(infant.Missed, 0));
            if (infant.Held != null && world.Agents.FirstOrDefault((agent) => agent.Id == infant.Held)?.Life?.Carry != "baby") infant.Held = null;
            if (infant.StaysWith != null && (!agents.Contains(infant.StaysWith) && infant.StaysWith != Care.MINDER || infant.StaysUntil is not double until || !double.IsFinite(until))) infant.StaysWith = null;
            if (infant.StaysWith == null) (infant.StaysUntil, infant.Day) = (null, null);
            infant.Dear = Numbers(infant.Dear);
            infant.Traits ??= new Traits { Sociability = 0.5, Diligence = 0.5 };
            // (A home that is gone from the save is found again by Care, which asks the parents first.)
            infant.HouseholdId ??= "";
            if (!tree.Contains(infant.Id)) state.People.Add(new TreePerson { Id = infant.Id, Name = infant.Name, Frame = infant.Look?.Person.Frame ?? "" });
        }
        foreach (var agent in world.Agents)
            if (agent.Life is { Carry: "baby" } carrying && state.Infants.All((infant) => infant.Held != agent.Id)) (carrying.Carry, carrying.CarryUntil) = (null, null);
        if (state.Ask is { } ask && (!Adult(world, ask.From) || !Adult(world, ask.To) || !double.IsFinite(ask.Since))) state.Ask = null;
        else if (state.Ask != null) state.Ask.Kind = state.Ask.Kind == "adoption" ? "adoption" : "pregnancy";
        state.Wait = Numbers(state.Wait);
        if (state.Span != null && (state.Span == "normal" || Array.IndexOf(Lifespan.SPANS, state.Span) < 0)) state.Span = null;
        state.Keepsakes = (state.Keepsakes ?? new()).Where((item) => item != null && tree.Contains(item.From ?? "") && !string.IsNullOrEmpty(item.What) && item.Holder != null).ToList();
        state.Occasions = (state.Occasions ?? new()).Where((item) => item != null && item.EventId != null && item.Kind is "birthday" or "farewell" && world.Town?.Events.Any((row) => row.Id == item.EventId) == true).ToList();
        state.Minding = state.Minding?.Where((row) => row.Value != null && homes.Contains(row.Key) && row.Value.Kind is "" or "home" or "kin" or "paid" && double.IsFinite(row.Value.At) && double.IsFinite(row.Value.Days) && double.IsFinite(row.Value.Paid ?? 0) && double.IsFinite(row.Value.On ?? 0) && double.IsFinite(row.Value.Stayed) && double.IsFinite(row.Value.Minded)).ToDictionary((row) => row.Key, (row) => row.Value);
        if (state.Minding?.Count == 0) state.Minding = null;
        state.Neglect = state.Neglect?.Where((row) => row.Value != null && homes.Contains(row.Key) && double.IsFinite(row.Value.At) && double.IsFinite(row.Value.Stage) && double.IsFinite(row.Value.Shown) && double.IsFinite(row.Value.Due ?? 0)).ToDictionary((row) => row.Key, (row) => row.Value);
        foreach (var row in state.Neglect?.Values.ToList() ?? new()) row.Who ??= "";
        if (state.Neglect?.Count == 0) state.Neglect = null;
        if (state.MindedDay is double minded && !double.IsFinite(minded)) state.MindedDay = null;
        state.Empty = Numbers(state.Empty);
        state.Counts = Numbers(state.Counts);
    }

    static bool Adult(World world, string? id) => world.Agents.FirstOrDefault((agent) => agent.Id == id) is { } agent && Aging.YearsOf(agent) >= Grown.YEARS;

    /// <summary>Nobody is their own ancestor: a loop in a broken save is cut where it is found.</summary>
    static void Untangle(FamilyState state)
    {
        var by = state.People.ToDictionary((person) => person.Id);
        foreach (var person in state.People)
        {
            var seen = new HashSet<string>();
            var todo = new Stack<string>(person.Parents);
            while (todo.Count > 0)
            {
                var id = todo.Pop();
                if (id == person.Id)
                {
                    person.Parents.Clear();
                    break;
                }
                if (seen.Add(id) && by.TryGetValue(id, out var parent)) foreach (var up in parent.Parents) todo.Push(up);
            }
        }
    }
}
