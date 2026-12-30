using System;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

public sealed class LifePanel(GameHud hud)
{
    public GlassSheet Root { get; } = new() { Name = "Life", Visible = false, CustomMinimumSize = new Vector2(634, 0) };
    string page = "", stamp = "";
    HudCause? why;

    /// <summary>The journal can take over the memory path when its full Why view is installed.</summary>
    public Action<Hearth.Core.Sim.MemoryLink>? Trace { get; set; }

    public void Toggle(bool on)
    {
        if (on)
        {
            hud.ClosePopups(Root);
            hud.Post(new HudCommand.Tried("needs"));
            page = stamp = "";
        }
        Root.Visible = on;
        if (on && hud.State is { } s) Paint(s);
        hud.LayoutFixed();
        if (on) Nav.Into(Root);
    }

    public bool Back()
    {
        if (!Root.Visible || page == "") return false;
        Open("");
        return true;
    }

    void Open(string name)
    {
        page = name;
        if (hud.State is { } s) Paint(s);
        Nav.Into(Root);
    }

    internal static Control Sign(bool positive)
    {
        var badge = new Control { CustomMinimumSize = new Vector2(26, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        badge.Draw += () =>
        {
            if (positive) badge.DrawCircle(new Vector2(13, 13), 13, Kit.Plus, true, -1, true);
            else badge.DrawRect(new Rect2(1, 1, 24, 24), Kit.Minus);
            badge.DrawLine(new Vector2(6, 13), new Vector2(20, 13), Kit.White, 3);
            if (positive) badge.DrawLine(new Vector2(13, 6), new Vector2(13, 20), Kit.White, 3);
        };
        return badge;
    }

    /// <summary>Opens on what lies behind this cause; one without a memory shows them all.</summary>
    internal void Explain(HudCause cause)
    {
        Toggle(true);
        if (cause.Memory.Length == 0) return;
        if (cause.Evidence != null && Trace != null) { Trace(cause.Evidence); return; }
        why = cause;
        Open("Why");
    }

    static Button Link(string title, string icon, Action press)
    {
        var link = new Button { Flat = true, Text = title, Icon = HudIcons.Get(icon), ExpandIcon = true,
            CustomMinimumSize = new Vector2(88, 44), IconAlignment = HorizontalAlignment.Left };
        link.AddThemeConstantOverride("icon_max_width", 18);
        link.AddThemeFontSizeOverride("font_size", 18);
        foreach (var state in new[] { "font_color", "font_focus_color", "font_hover_color", "font_pressed_color", "icon_normal_color" })
            link.AddThemeColorOverride(state, Kit.Ink);
        link.Pressed += press;
        return link;
    }

    internal static Pill Button(string text, string icon, Action press, Color? color = null)
    {
        var b = new Pill(text, color ?? Kit.Clear, 18, 660) { Icon = icon, IconSize = 20, Pad = 12 };
        b.Pressed += press;
        return b;
    }

    public void Paint(HudState s)
    {
        if (!Root.Visible) return;
        var life = s.Life ?? new HudLife { EmotionLabel = s.Mood };
        var causes = life.AllCauses.Count > 0 ? life.AllCauses : life.Causes;
        var next = $"{page}|{s.AgentId}|{life.EmotionLabel}|{life.Mood}|{life.Age}|{life.Met}|{string.Join("/", causes.Select(c => $"{c.Label}:{Math.Round(c.Value)}:{c.Memory}"))}|{string.Join("/", life.Wants)}|{string.Join("/", life.Fears)}|{string.Join("/", life.Standing)}|{string.Join("/", life.NamedTraits)}";
        if (page == "Needs") next += string.Join("/", s.Needs.Select(n => Math.Round(n.Value)));
        if (stamp == next) return;
        stamp = next;
        foreach (Node child in Root.GetChildren()) { Root.RemoveChild(child); child.QueueFree(); }
        var rows = Kit.Column(7);
        var head = Kit.Row(12);
        if (page != "") head.AddChild(Button("Back", "caret-left", () => Open("")));
        var title = Kit.Words(page == "" ? life.EmotionLabel : page, 34, 760, Kit.Ink, most: 314);
        head.AddChild(title);
        var mood = Kit.Words($"mood {life.Mood:+0;−0;0}", 20, 660, Kit.Ink);
        mood.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(mood);
        var close = new MiniButton("x", Kit.Ink) { Name = "Close", Tip = "Close" };
        close.Pressed += () => Toggle(false);
        head.AddChild(close);
        rows.AddChild(head);
        void Line(string text) => rows.AddChild(Kit.Words(text, 19, 560, Kit.Ink, most: 548, wrap: true));
        switch (page)
        {
            case "Wants":
                Line($"{life.Met} wants met · Pin one to keep it and earn twice as much.");
                foreach (var w in life.Wants)
                    rows.AddChild(Button(w.Label, "star", () => hud.Post(new HudCommand.PinWant(s.AgentId, w.Id)), w.Pinned ? Kit.Green : Kit.Clear));
                break;
            case "Fears":
                foreach (var fear in life.Fears) Line(fear);
                break;
            case "Needs":
                foreach (var n in s.Needs.OrderBy(n => n.Value)) Line($"{n.Label}   {n.Value:0}");
                break;
            case "Why":
                Line(why!.Memory);
                for (var link = why.Evidence; link != null; link = link.From)
                {
                    if (link.Heard is { } teller)
                        Line(s.PersonNames.TryGetValue(teller, out var name) ? $"Heard from {name}" : "Heard from someone who has left the lane");
                    if (link.From is { Text: { } text }) Line(text);
                    if (link.Journal is { } entry && entry.Text != link.Text) Line(entry.Text);
                }
                rows.AddChild(Button("Open journal", "book-open-text", () => hud.pages.Toggle(true, s.AgentId)));
                break;
            default:
                foreach (var cause in causes.OrderByDescending(c => Math.Abs(c.Value)).Take(page == "" ? 6 : causes.Count))
                {
                    var row = Kit.Row(10);
                    row.CustomMinimumSize = new Vector2(0, 30);
                    var color = cause.Value < 0 ? Kit.Minus : Kit.Plus;
                    row.AddChild(Sign(cause.Value >= 0));
                    var number = Kit.Words($"{Math.Abs(cause.Value):0}", 20, 740, Kit.Ink);
                    number.CustomMinimumSize = new Vector2(26, 0);
                    row.AddChild(number);
                    var length = Math.Min(92, (float)Math.Abs(cause.Value) * 5.6f);
                    row.AddChild(new ColorRect { Color = color, CustomMinimumSize = new Vector2(length, 8), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore });
                    var label = Kit.Words(cause.Label.Split(' ', 2).Last(), 19, 600, Kit.Ink, most: 278);
                    label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    row.AddChild(label);
                    if (cause.Memory.Length > 0)
                        row.AddChild(Button("Why", "arrow-u-up-left", () =>
                        {
                            if (cause.Evidence != null && Trace != null) Trace(cause.Evidence);
                            else { why = cause; Open("Why"); }
                        }, Kit.Clear));
                    rows.AddChild(row);
                }
                if (page == "" && causes.Count > 6) rows.AddChild(Button($"{causes.Count - 6} more", "caret-down", () => Open("Mood")));
                rows.AddChild(GlassSheet.Divider());
                var links = Kit.Row(5);
                if (s.Aims.Count > 0) links.AddChild(Link("Goal", "target", () => hud.goals.FromMood()));
                if (life.Wants.Count > 0) links.AddChild(Link("Wants", "star", () => Open("Wants")));
                if (life.Fears.Count > 0) links.AddChild(Link("Fears", "ghost", () => Open("Fears")));
                if (s.Work != null) links.AddChild(Link("Work", "briefcase", () => hud.work.Toggle(true)));
                if (s.Purse != null) links.AddChild(Link("Purse", "coins", () => hud.purse.Toggle(true)));
                rows.AddChild(links);
                var meta = Kit.Row(12);
                links.AddChild(Link("Needs", "lightning", () => Open("Needs")));
                meta.AddChild(Kit.Words($"{life.Stage} · {life.Age}", 18, 560, Kit.Soft, most: 420));
                rows.AddChild(meta);
                if (life.NamedTraits.Count > 0) Line(string.Join(" · ", life.NamedTraits));
                foreach (var standing in life.Standing) Line($"{standing.Label} · {standing.Reason}");
                break;
        }
        var high = hud.FrameSize.Y - 265;
        Root.AddChild(rows.GetCombinedMinimumSize().Y > high ? Fields.Scroll(rows, high) : rows);
        Layout(hud.FrameSize, 148);
    }

    public void Layout(Vector2 size, float shelf)
    {
        if (!Root.Visible) return;
        Root.Size = Root.GetCombinedMinimumSize();
        Root.Position = new Vector2(size.X - 22 - Root.Size.X, size.Y - shelf - Root.Size.Y);
    }
}
