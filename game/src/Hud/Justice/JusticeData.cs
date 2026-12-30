using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Sim;

namespace Hearth.Hud;

// Only plain values cross the simulation boundary. No case, plan, agent or mutable world references.
public sealed record JusticeRoute(string Page, string File = "", string Person = "", string Detail = "");
public sealed record JusticeAction(string Verb, string Target = "", string Way = "", string Topic = "");
public sealed record JusticeLine(string Text, string Note = "", string Icon = "book", string? Person = null,
    JusticeRoute? Open = null, JusticeAction? Send = null, string? Refused = null);
public sealed record JusticePage(JusticeRoute Route, string Title, string Head, string Note, string Icon,
    string? Person = null, string Meter = "", double? Share = null)
{
    public List<JusticeLine> Lines { get; init; } = new();
    public List<JusticeLine> Foot { get; init; } = new();
    public JusticeLine? Assignment { get; init; }
    public double? CourtMark { get; init; }
    public string Advice { get; init; } = "";
    public string? Message { get; set; }
}

public sealed record StoryOptions(string Dark, bool Petty);
public sealed record JusticeView(StoryOptions Options, bool Plan, bool Warning, bool Custody, bool Police, JusticePage? Page);

/// <summary>Sim thread only. File details are read on demand, never for a closed board.</summary>
public static partial class JusticeData
{
    public const string Own = "My own duties", Help = "Help the crew";

    sealed class Selection
    {
        public JusticeRoute? Route;
        public string? Message;
        public double Minute = -1;
        public JusticeView? View;
    }

    static readonly ConditionalWeakTable<Agent, Selection> selections = new();

    public static JusticeView? Read(World world, Agent player)
    {
#if HEARTH_CASES
        if (world.LifeOff || player.Life == null) return null;
        var selected = selections.GetOrCreateValue(player);
        var now = Math.Floor(Life.Now(world));
        var dark = Crime.DarkOf(world);
        bool petty = Crime.Petty(world);
        if (selected.View is { } same && selected.Minute == now && same.Options.Dark == dark && same.Options.Petty == petty)
            return same;
        selected.Minute = now;
        bool adult = Grown.Is(player);
        bool police = false;
#if HEARTH_POLICE
        police = adult && Careers.HasPoliceRank(world, player, PoliceDuty.Desk);
#endif
        bool plan = false, warning = false;
#if HEARTH_PLOTS
        if (adult && dark != "off")
        {
            plan = PlotCards.Of(world, player) != null || PlotCards.Thoughts(world, player).Count != 0;
            warning = Danger.Cards(world).Any(c => c.Target == player.Id);
        }
#endif
        JusticePage? page = null;
        if (adult && selected.Route is { } route)
        {
            page = Build(world, player, route) ?? new(route, "Journal", "No longer available", "", "book");
            page.Message = selected.Message;
        }
        bool custody = adult && Law.CustodyOf(world, player.Id) != null;
#if HEARTH_POLICE
        custody |= adult && Interview(world, player) != null;
#endif
        return selected.View = new(new(dark, petty), plan, warning, custody, police, page);
#else
        return null;
#endif
    }

    public static string? Apply(World world, Agent player, JusticeRoute? route, JusticeAction? action)
    {
        var selection = selections.GetOrCreateValue(player);
        selection.View = null;
        selection.Message = null;
        selection.Route = route;
#if HEARTH_CASES
        if (world.LifeOff) return null;
        if (action is { Verb: "dark" }) { Crime.SetDark(world, action.Target); return null; }
        if (action is { Verb: "petty" }) { Crime.SetPetty(world, action.Target == "on"); return null; }
        if (route == null || action == null || !Grown.Is(player)) return null;
        var page = Build(world, player, route);
        var chosen = page?.Assignment?.Send == action ? page.Assignment :
            page?.Lines.Concat(page.Foot).FirstOrDefault(line => line.Send == action);
        if (chosen == null) return selection.Message = "That choice is no longer available.";
        if (chosen.Refused != null) return selection.Message = chosen.Refused;
        return selection.Message = Send(world, player, route, action);
#else
        return null;
#endif
    }

#if HEARTH_CASES
    static string When(double minute) => $"{Calendar.WeekdayName(Math.Floor(minute / 1440))} · {Time.FormatClock(minute % 1440)}";
    static string Where(string place) => Layout.ChunkById(place)?.Name ?? place;
    static string Who(World w, string? id) => id == Crime.TOWN ? "Town police" : Family.NameOf(w, id);

#if HEARTH_POLICE
    static PoliceOrder? Interview(World world, Agent player)
    {
        foreach (var officer in world.Agents)
            if (officer.Action is { Type: "shift", Waypoints: null, PoliceOrder: { Task: "ask" or "statement" } order }
                && order.Target == player.Id) return order;
        return null;
    }
#endif

    static JusticePage? Build(World w, Agent a, JusticeRoute r)
    {
#if HEARTH_POLICE
        if (r.Page == "custody" && Interview(w, a) is { } question)
        {
            var page = new JusticePage(r, "Being questioned", a.Name, Crime.File(w, question.File)?.Title ?? "", "chats", a.Id);
            page.Lines.Add(new(Question(question.Topic), $"{question.Way} · {Math.Ceiling(question.Left)} min left", "clock"));
            if (!Law.Kept(w, a.Id) && Family.GrownAt(w, a.HouseholdId).Any(p => p != a && !Law.Kept(w, p.Id)))
                page.Lines.Add(new("You can still switch to a housemate.", Icon: "users"));
            return page;
        }
#endif
        if (r.Page == "custody" && Law.CustodyOf(w, a.Id) is { } record)
        {
            var file = Crime.File(w, record.CaseId);
            var held = record.State == "held";
            var title = held ? "Under arrest" : record.State == "jail" ? "In jail" : "On parole";
            var page = new JusticePage(r, title, a.Name, file?.Title ?? "", "clock", a.Id);
            var left = Math.Max(0, Math.Ceiling(record.Until - Life.Now(w)));
            var time = left >= 1440 ? $"{Math.Floor(left / 1440)}d {Math.Floor(left % 1440 / 60)}h" :
                left >= 60 ? $"{Math.Floor(left / 60)}h {left % 60}m" : $"{left} min";
            page.Lines.Add(new(held ? "Hearing" : record.State == "jail" ? "Sentence ends" : "Parole ends",
                $"{When(record.Until)} · {time} left", "calendar-dots"));
            if (held) page.Lines.Add(new("No verdict yet", "The hearing weighs the evidence found by then."));
#if HEARTH_JAIL
            if (Jail.Card(w, a.Id) is { } card)
            {
                foreach (var choice in card.Choices)
                {
                    if (choice.Id is not ("letter" or "quiet" or "work" or "trouble")) continue;
                    page.Lines.Add(new(choice.Label, choice.Not ?? (choice.Id == card.Way ? "Current choice" : ""),
                        choice.Id == card.Way ? "check-circle" : "book", choice.To,
                        Send: new("jail", choice.Id, choice.To ?? ""), Refused: choice.Not));
                }
                if (card.MayGoOn) page.Foot.Add(new("Switch to a housemate", Icon: "users", Send: new("switch")));
            }
#endif
            return page;
        }
#if HEARTH_PLOTS
        if (Crime.DarkOf(w) != "off" && r.Page is "plan" or "risk" or "step" or "warning")
            return PlanPage(w, a, r);
#endif
#if HEARTH_POLICE
        if (Careers.HasPoliceRank(w, a, PoliceDuty.Desk)) return PolicePage(w, a, r);
#endif
        return null;
    }

    static string? Send(World w, Agent a, JusticeRoute r, JusticeAction action)
    {
#if HEARTH_JAIL
        if (action.Verb == "jail") return Jail.Do(w, a, action.Target, action.Way == "" ? null : action.Way);
        if (action.Verb == "switch") return Jail.GoOn(w) ? null : "Nobody else is available.";
#endif
#if HEARTH_PLOTS
        switch (action.Verb)
        {
            case "begin" when w.Agents.Find(p => p.Id == action.Target) is { } target:
                return Plots.Begin(w, a, target).Refused;
            case "step": return PlotCards.Do(w, a, action.Target, action.Way == "" ? null : action.Way);
            case "drop": return Plots.Drop(w, a) ? null : "There is no plan to give up.";
            case "lock": Danger.Lock(w, a.HouseholdId); return "The door is locked.";
            case "police": return Danger.TellPolice(w, a) == null ? "There is nothing to report." : "The police have the report.";
        }
#endif
#if HEARTH_POLICE
        if (action.Verb == "duty")
        {
            Actions.PerformDuty(w, a, new DutyOrder("choose", Station.Id, ChoiceId: action.Target));
            return null;
        }
        return Investigation.Start(w, a, r.File, action.Verb, action.Target,
            action.Topic == "" ? "saw" : action.Topic, action.Way == "" ? "calm" : action.Way);
#else
        return null;
#endif
    }
#endif
}
