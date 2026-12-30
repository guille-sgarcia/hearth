using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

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
        var back = frame.GetGlobalTransform().AffineInverse();
        var screen = new Rect2(Vector2.Zero, frame.Size);
        var panels = Panels(frame).Where(Seen).ToList();
        foreach (var panel in panels) Walk(panel, panel, screen, back, faults);
        for (var i = 0; i < panels.Count; i++)
            for (var j = i + 1; j < panels.Count; j++)
            {
                Control a = panels[i], b = panels[j];
                var shared = On(a, back).Intersection(On(b, back));
                if (shared.Size.X > Slack && shared.Size.Y > Slack) faults.Add($"{a.Name} and {b.Name} overlap by {shared.Size.X:0}×{shared.Size.Y:0}");
            }
        return faults;
    }

    /// <summary>Where it is on the frame, whatever the scale of the layer it is in.</summary>
    static Rect2 On(Control c, Transform2D back) => back * c.GetGlobalTransform() * new Rect2(Vector2.Zero, c.Size);

    /// <summary>What stands on the frame. (A plain layer over it is not a panel; what is in it is. Nor is the dimmer, nor what comes over anything for a moment: a notice, the name under the pointer.)</summary>
    static IEnumerable<Control> Panels(Control layer)
    {
        foreach (var c in layer.GetChildren().OfType<Control>())
        {
            if (c is ColorRect || !c.Visible || c.Name == "Toasts" || c.Name == "Held" || c.Name == "Warm" || c.Name == "Person") continue;
            if (c.GetType() == typeof(Control)) foreach (var inner in Panels(c)) yield return inner;
            else yield return c;
        }
    }

    /// <summary>Shown, and something is drawn there.</summary>
    static bool Seen(Control c) => c.IsVisibleInTree() && c.Modulate.A > 0.01f && c.Size.X > 1 && c.Size.Y > 1 && (c is not Container || c is PanelContainer || c.GetChildCount() > 0);

    static void Walk(Control c, Control panel, Rect2 bounds, Transform2D back, List<string> faults)
    {
        if (!c.IsVisibleInTree()) return;
        var at = On(c, back);
        var words = c switch { Label l => l.Text, Button b => b.Text, _ => "" };
        var name = $"{panel.Name}/{(words.Length > 0 ? $"\"{words}\"" : c.Name)}";
        var drawn = c is Label or BaseButton or PanelContainer or ProgressBar or Surface;
        if (drawn && c.Size.X > 0 && !bounds.Grow(Slack).Encloses(at))
            faults.Add($"{name} runs out of its space: {at.Position.X:0},{at.Position.Y:0} to {at.End.X:0},{at.End.Y:0} in {bounds.Position.X:0},{bounds.Position.Y:0} to {bounds.End.X:0},{bounds.End.Y:0}");
        // (Cut on purpose: the whole of it is in its hint.)
        if (c is Label { TooltipText: "" } and (Label { ClipText: true } or Label { TextOverrunBehavior: not TextServer.OverrunBehavior.NoTrimming }))
        {
            var l = (Label)c;
            var full = l.GetThemeFont("font").GetStringSize(l.Text, HorizontalAlignment.Left, -1, l.GetThemeFontSize("font_size")).X;
            if (l.AutowrapMode == TextServer.AutowrapMode.Off && full > l.Size.X + Slack) faults.Add($"{name} is cut short: {full:0} wide in {l.Size.X:0}");
        }
        // What scrolls may run on below, but not sideways; a panel, a sheet and a button keep their own inside them.
        if (c is ScrollContainer) bounds = new Rect2(at.Position.X, -1e5f, at.Size.X, 2e5f);
        else if (c is PanelContainer or Surface) bounds = at;
        // (Its face rises and sinks by two.)
        else if (c is KitButton) bounds = at.Grow(2);
        foreach (var child in c.GetChildren().OfType<Control>()) Walk(child, panel, bounds, back, faults);
    }
}
