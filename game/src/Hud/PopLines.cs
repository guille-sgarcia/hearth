using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using Hearth.Hud.Glass;

namespace Hearth.Hud;

/// <summary>
/// Small lines that rise over a person when something changes for them: a friendship, a skill, a want, a step of
/// a goal, marks, a mood. The sim has already merged and paced them (<see cref="Feedback"/>); this draws them
/// over the drawn head, above any speech bubble, and lets them go. Turned off in Picture and sound.
/// </summary>
public sealed class PopLines
{
    readonly GameHud hud;
    public Control Root { get; }
    sealed record Line(Pill Panel, Pop Pop, double Life) { public double Age; public float Aside; }
    readonly List<Line> lines = new();

    /// <summary>A line to show, for the sounds (<c>Main</c> plays them).</summary>
    public event Action<string>? Sounded;

    public PopLines(GameHud hud)
    {
        this.hud = hud;
        Root = new Control { Name = "PopLines", MouseFilter = Control.MouseFilterEnum.Ignore };
        Root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
    }

    /// <summary>The mark before the line, so good and bad read without colour.</summary>
    static string Mark(Pop pop) => pop.Kind switch
    {
        "goal" => "trophy",
        "skill" => "arrow-up",
        "want" => "check-circle",
        "money" => "coins",
        _ => pop.Good ? "caret-up" : "caret-down",
    };

    /// <summary>What weighs on somebody and is said already: on the played person's tile and orange pill, or on an alert's card.</summary>
    bool Told(Pop pop) => pop.Kind == "mood" && !pop.Good && hud.State is { } s && (pop.AgentId == s.AgentId ||
        s.Alerts.Exists((a) => a.AgentId == pop.AgentId && (a.Id.StartsWith("hunger:") || a.Id.StartsWith("energy:"))));

    public void Add(Pop pop)
    {
        if (!Menu.Prefs.Now.Shows(pop.Kind, pop.Good)) return;
        if (Told(pop)) return;
        // One line a person: a new one takes the old one's place.
        foreach (var old in lines.Where((line) => line.Pop.AgentId == pop.AgentId).ToList()) Drop(old);
        var wool = hud.State?.People.GetValueOrDefault(pop.AgentId)?.Wool;
        // The memory already names the other person. Keep their name if the
        // explanation is absent or describes the event without naming anyone.
        var title = pop.Text;
        if (pop.Kind == "bond" && pop.Note.Length > 0)
        {
            var cut = Math.Max(title.LastIndexOf(" to ", StringComparison.Ordinal), title.LastIndexOf(" by ", StringComparison.Ordinal));
            if (cut > 0 && pop.Note.Contains(title[(cut + 4)..], StringComparison.Ordinal)) title = title[..cut];
        }
        var panel = new Pill(title, Kit.Wool(wool), 18, 660) { Icon = Mark(pop), Most = 335 }.Plain();
        if (pop.Note.Length > 0)
        {
            var note = Kit.Words(string.Join("\n", ActionCard.Broken(pop.Note, 305)), 18, 540, panel.Words);
            panel.High = Math.Max(panel.High, note.GetCombinedMinimumSize().Y + 14);
            panel.Add(note);
        }
        panel.Modulate = new Color(1, 1, 1, 0);
        Root.AddChild(panel);
        lines.Add(new Line(panel, pop, pop.Kind is "goal" ? 4.2 : 2.8));
        Sounded?.Invoke(pop.Sound);
    }

    /// <summary>What the line over this person says, when one is drawn in full view near their head (null: none).</summary>
    public string? Over(string agentId)
    {
        var line = lines.FirstOrDefault((l) => l.Pop.AgentId == agentId && l.Panel.Visible && l.Panel.Modulate.A > 0.3f);
        if (line == null || hud.HeadOf(agentId) * (hud.OldScale / hud.AppliedScale) is not { } head) return null;
        var box = new Rect2(line.Panel.Position, line.Panel.Size);
        return box.Position.X <= head.X && head.X <= box.End.X && box.End.Y <= head.Y + 4 && Root.GetRect().Encloses(box) ? line.Pop.Text : null;
    }

    /// <summary>Why no line shows over this person (scripts).</summary>
    internal string Missing(string agentId)
    {
        if (lines.FirstOrDefault((l) => l.Pop.AgentId == agentId) is not { } line) return "nothing over them";
        if (hud.HeadOf(agentId) == null) return $"\"{line.Pop.Text}\" waits, their head is out of view";
        return $"\"{line.Pop.Text}\" is hidden: at {line.Panel.Position} of {line.Panel.Size}, card open {hud.CardOpen}, over {string.Join(" ", hud.Standing())}";
    }

    void Drop(Line line)
    {
        lines.Remove(line);
        line.Panel.QueueFree();
    }

    public void Wipe()
    {
        foreach (var line in lines.ToList()) Drop(line);
    }

    bool Fits(Vector2 at, Vector2 size, Line line)
    {
        bool Free(float by)
        {
            var box = new Rect2(at + new Vector2(by, 0), size);
            return Root.GetRect().Encloses(box) && !hud.Covered(box);
        }
        if (Free(line.Aside)) return true;
        foreach (var share in new[] { 0, .15f, -.15f, .3f, -.3f, .42f, -.42f })
            if (Free(size.X * share)) { line.Aside = size.X * share; return true; }
        return false;
    }

    /// <summary>Every frame: keep each over its person, rising a little, then let it fade.</summary>
    public void Place(double delta)
    {
        if (lines.Count == 0) return;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            var line = lines[i];
            line.Age += delta;
            if (line.Age >= line.Life || Told(line.Pop)) { Drop(line); continue; }
            // A guest's reaction can otherwise land directly over the couple's vows.
            if (hud.HeadOf(line.Pop.AgentId) is { } head && hud.State?.Talks.Any(t =>
                t.Label is "Wedding vows" or "Wedding party" && hud.HeadOf(t.AgentId) is { } speaker &&
                Math.Abs(speaker.X - head.X) < 210 && Math.Abs(speaker.Y - head.Y) < 110) == true)
            {
                line.Panel.Visible = false;
                continue;
            }
            var spot = hud.HeadOf(line.Pop.AgentId) * (hud.OldScale / hud.AppliedScale);
            if (spot is not { } p) { line.Panel.Visible = false; continue; }
            line.Panel.Visible = true;
            var size = line.Panel.GetCombinedMinimumSize();
            line.Panel.Size = size;
            var rise = Kit.Still ? 10 : 10 * (float)(1 - Math.Pow(1 - Math.Clamp(line.Age / 0.35, 0, 1), 3)) + (float)line.Age * 3;
            var bubble = hud.talk.HeightOver(line.Pop.AgentId);
            // (Beside a panel or the window's edge it moves over a little, still above them; it stays there while it can.)
            var at = new Vector2(p.X - size.X / 2, p.Y - size.Y - rise - bubble);
            var fits = !hud.CardOpen && Fits(at, size, line);
            line.Panel.Position = at + new Vector2(line.Aside, 0);
            line.Panel.Visible = fits;
            var alpha = Math.Clamp(line.Age / 0.14, 0, 1) * Math.Clamp((line.Life - line.Age) / 0.5, 0, 1);
            line.Panel.Modulate = new Color(1, 1, 1, (float)alpha);
        }
    }
}
