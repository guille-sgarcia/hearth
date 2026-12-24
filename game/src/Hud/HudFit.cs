using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Hud;

/// <summary>
/// Finds what does not fit: parts past the edge of the frame or of their own panel, words cut short, and panels
/// lying over each other. The preview's <c>--fit</c> prints them, so a crowded layout is checked and not eyed.
/// </summary>
public static class HudFit
{
    const float Slack = 1.5f;

    public static List<string> Check(Control frame)
    {
        var faults = new List<string>();
        var screen = new Rect2(Vector2.Zero, frame.Size);
        var panels = frame.GetChildren().OfType<Control>().SelectMany((c) => c.GetType() == typeof(Control) ? c.GetChildren().OfType<Control>() : new[] { c }).Where(Seen).ToList();
        foreach (var panel in panels) Walk(panel, panel, screen, faults);
        for (var i = 0; i < panels.Count; i++)
            for (var j = i + 1; j < panels.Count; j++)
            {
                Control a = panels[i], b = panels[j];
                var shared = a.GetRect().Intersection(b.GetRect());
                if (shared.Size.X > Slack && shared.Size.Y > Slack) faults.Add($"{a.Name} and {b.Name} overlap by {shared.Size.X:0}×{shared.Size.Y:0}");
            }
        return faults;
    }

    /// <summary>Shown, and something is drawn there. (A plain layer over the frame is not a panel; what is in it is.)</summary>
    static bool Seen(Control c) => c.IsVisibleInTree() && c.Modulate.A > 0.01f && c.Size.X > 1 && c.Size.Y > 1 && (c is not Container || c is PanelContainer || c.GetChildCount() > 0);

    static void Walk(Control c, Control panel, Rect2 bounds, List<string> faults)
    {
        if (!c.IsVisibleInTree()) return;
        var at = c.GetGlobalTransform() * new Rect2(Vector2.Zero, c.Size);
        var words = c switch { Label l => l.Text, Button b => b.Text, _ => "" };
        var name = $"{panel.Name}/{(words.Length > 0 ? $"\"{words}\"" : c.Name)}";
        var drawn = c is Label or BaseButton or PanelContainer or ProgressBar;
        if (drawn && c.Size.X > 0 && !bounds.Grow(Slack).Encloses(at))
            faults.Add($"{name} runs out of its space: {at.Position.X:0},{at.Position.Y:0} to {at.End.X:0},{at.End.Y:0} in {bounds.Position.X:0},{bounds.Position.Y:0} to {bounds.End.X:0},{bounds.End.Y:0}");
        if (c is Label { ClipText: true } or Label { TextOverrunBehavior: not TextServer.OverrunBehavior.NoTrimming })
        {
            var l = (Label)c;
            var full = l.GetThemeFont("font").GetStringSize(l.Text, HorizontalAlignment.Left, -1, l.GetThemeFontSize("font_size")).X;
            if (l.AutowrapMode == TextServer.AutowrapMode.Off && full > l.Size.X + Slack) faults.Add($"{name} is cut short: {full:0} wide in {l.Size.X:0}");
        }
        // What scrolls may run on below, but not sideways; a panel keeps its own inside it.
        if (c is ScrollContainer) bounds = new Rect2(at.Position.X, -1e5f, at.Size.X, 2e5f);
        else if (c is PanelContainer && c != panel || c == panel && c is PanelContainer && c.Name != "Shelf") bounds = at;
        foreach (var child in c.GetChildren().OfType<Control>()) Walk(child, panel, bounds, faults);
    }
}
