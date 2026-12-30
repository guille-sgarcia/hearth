using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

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
    sealed record Line(PanelContainer Panel, Pop Pop, double Life) { public double Age; }
    readonly List<Line> lines = new();

    /// <summary>A line to show, for the sounds (<c>Main</c> plays them).</summary>
    public event Action<string>? Sounded;

    public PopLines(GameHud hud)
    {
        this.hud = hud;
        Root = new Control { Name = "PopLines", MouseFilter = Control.MouseFilterEnum.Ignore };
        Root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
    }

    public static Color Tone(Pop pop) => pop.Kind switch
    {
        "goal" => Color.FromHtml("#9a6a12"),
        "money" => pop.Good ? Color.FromHtml("#8a6414") : HudTheme.RentRed,
        _ => pop.Good ? HudTheme.Green : HudTheme.RentRed,
    };

    /// <summary>The mark before the line, so good and bad read without colour.</summary>
    static string Mark(Pop pop) => pop.Kind switch
    {
        "goal" => "trophy",
        "skill" => "arrow-up",
        "want" => "check-circle",
        "money" => "coins",
        _ => pop.Good ? "caret-up" : "caret-down",
    };

    public void Add(Pop pop)
    {
        if (!Menu.Prefs.Now.Shows(pop.Kind, pop.Good)) return;
        // One line a person: a new one takes the old one's place.
        foreach (var old in lines.Where((line) => line.Pop.AgentId == pop.AgentId).ToList()) Drop(old);
        var panel = Make<PanelContainer>("PopLine");
        panel.MouseFilter = Control.MouseFilterEnum.Ignore;
        var column = Column(0);
        var text = Text("PopText", pop.Text);
        text.AddThemeColorOverride("font_color", Tone(pop));
        text.HorizontalAlignment = HorizontalAlignment.Center;
        var said = Row(5);
        said.Alignment = BoxContainer.AlignmentMode.Center;
        said.AddChild(HudIcons.Icon(Mark(pop), 16, Tone(pop)));
        said.AddChild(text);
        column.AddChild(said);
        if (pop.Note.Length > 0)
        {
            var note = Text("PopNote", pop.Note.Length > 46 ? pop.Note[..45] + "…" : pop.Note);
            note.HorizontalAlignment = HorizontalAlignment.Center;
            column.AddChild(note);
        }
        panel.AddChild(column);
        panel.Modulate = new Color(1, 1, 1, 0);
        Root.AddChild(panel);
        lines.Add(new Line(panel, pop, pop.Kind is "goal" ? 4.2 : 2.8));
        Sounded?.Invoke(pop.Sound);
    }

    /// <summary>What the line over this person says, when one is drawn in full view near their head (null: none).</summary>
    public string? Over(string agentId)
    {
        var line = lines.FirstOrDefault((l) => l.Pop.AgentId == agentId && l.Panel.Visible && l.Panel.Modulate.A > 0.3f);
        if (line == null || hud.HeadOf(agentId) is not { } head) return null;
        var box = new Rect2(line.Panel.Position, line.Panel.Size);
        return Math.Abs(box.GetCenter().X - head.X) < 20 && box.End.Y <= head.Y + 4 && Root.GetRect().Encloses(box) ? line.Pop.Text : null;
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

    /// <summary>Every frame: keep each over its person, rising a little, then let it fade.</summary>
    public void Place(double delta)
    {
        if (lines.Count == 0) return;
        foreach (var line in lines.ToList())
        {
            // A guest's reaction can otherwise land directly over the couple's vows.
            if (hud.HeadOf(line.Pop.AgentId) is { } head && hud.State?.Talks.Any(t =>
                t.Label is "Wedding vows" or "Wedding party" && hud.HeadOf(t.AgentId) is { } speaker &&
                Math.Abs(speaker.X - head.X) < 210 && Math.Abs(speaker.Y - head.Y) < 110) == true)
            {
                line.Panel.Visible = false;
                continue;
            }
            line.Age += delta;
            if (line.Age >= line.Life) { Drop(line); continue; }
            var spot = hud.HeadOf(line.Pop.AgentId);
            if (spot is not { } p) { line.Panel.Visible = false; continue; }
            line.Panel.Visible = true;
            var size = line.Panel.GetCombinedMinimumSize();
            line.Panel.Size = size;
            var rise = 10 * (float)(1 - Math.Pow(1 - Math.Clamp(line.Age / 0.35, 0, 1), 3)) + (float)line.Age * 3;
            var bubble = hud.talk.HeightOver(line.Pop.AgentId);
            line.Panel.Position = hud.OffBoard(new Vector2(p.X - size.X / 2, p.Y - size.Y - rise - bubble), size);
            var alpha = Math.Clamp(line.Age / 0.14, 0, 1) * Math.Clamp((line.Life - line.Age) / 0.5, 0, 1);
            line.Panel.Modulate = new Color(1, 1, 1, (float)alpha);
        }
    }
}
