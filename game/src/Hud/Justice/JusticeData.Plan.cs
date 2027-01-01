#if HEARTH_PLOTS
using System;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Hud;

public static partial class JusticeData
{
    static JusticePage? PlanPage(World w, Agent a, JusticeRoute r)
    {
        if (r.Page == "warning")
        {
            var danger = Danger.Cards(w).FirstOrDefault(d => d.Target == a.Id);
            if (danger == null) return null;
            var warning = new JusticePage(r, "A warning", a.Name, "What you know", "warning", a.Id);
            foreach (var sign in danger.Signs.OrderByDescending(s => s.At))
                warning.Lines.Add(new(sign.Text, When(sign.At), "eye", sign.By));
            foreach (var choice in danger.Out)
                if (choice.Id is "lock" or "police")
                    warning.Foot.Add(new(choice.Label, choice.Note, choice.Id == "lock" ? "house" : "chats", Send: new(choice.Id)));
                else warning.Lines.Add(new(choice.Label, choice.Note, "users"));
            return warning;
        }
        var plan = PlotCards.Of(w, a);
        if (plan == null)
        {
            if (r.Page != "plan") return null;
            var thoughts = new JusticePage(r, "Dark thoughts", a.Name, "Think dark thoughts", "book", a.Id);
            foreach (var (target, cause) in PlotCards.Thoughts(w, a))
                thoughts.Lines.Add(new(Who(w, target), cause, Person: target, Send: new("begin", target)));
            return thoughts.Lines.Count == 0 ? null : thoughts;
        }
        if (w.Agents.Find(p => p.Id == plan.Target) is not { } other || !Grown.Is(other) ||
            plan.State is not ("planning" or "ready")) return null;

        var page = new JusticePage(r, r.Page == "risk" ? "Risk" : "The plan", other.Name, plan.Over,
            "users", other.Id, $"Risk of discovery · {plan.Risk * 100:0}%", plan.Risk);
        page.Foot.Add(new("Give it up", Icon: "x", Send: new("drop")));
        if (r.Page == "risk")
        {
            // Show both directions above the fold when the sim has both.
            var first = plan.Why.DistinctBy(x => x.Worse).ToList();
            foreach (var risk in first.Concat(plan.Why.Except(first)))
                page.Lines.Add(new(risk.Text, risk.Worse ? "Raises the risk" : "Lowers the risk", risk.Worse ? "warning" : "minus"));
        }
        else if (r.Page == "step")
        {
            foreach (var choice in plan.Choices.Where(c => c.Step == r.Detail))
                page.Lines.Add(new(choice.Label, choice.Not ?? (choice.Step == "way" ? "" : choice.Note), "clock",
                    Send: new("step", choice.Step, choice.Way ?? ""), Refused: choice.Not));
            if (page.Lines.Count == 0) page.Lines.Add(new("This step is no longer available."));
        }
        else
        {
            foreach (var step in plan.Steps)
            {
                var choice = plan.Choices.FirstOrDefault(c => c.Step == step.Id);
                string status = step.State switch { "doing" => "Under way", "done" => "Done", _ => "Not started" };
                page.Lines.Add(new(Plots.StepName(step.Id), status, step.State == "done" ? "check-circle" : "clock",
                    Open: choice == null ? null : new("step", Detail: step.Id)));
            }
            page.Foot.Insert(0, new("What affects risk", Icon: "eye", Open: new("risk")));
        }
        return page;
    }
}
#endif
