using System;
using System.Collections.Generic;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

public sealed class LifePanel : InfoPanel
{
    readonly Picture head = new(72);
    readonly Heading emotion;
    readonly Label score = Kit.Words("", 28, 760, figures: true);
    readonly VBoxContainer mood = Kit.Column(8), extra = Kit.Column(10);
    readonly List<CauseRow> causes = new();
    readonly List<Label> lines = new();
    readonly List<(GlassCard Card, Label Text)> wants = new();
    readonly Pill more, goal, wishes, fears, work, purse, needs, life, journal;
    HudCause? why;
    Control? previous;
    bool fromGoals;
    string page = "";
    int lineCount, extraCount;
    double points = double.NaN;

    public LifePanel(GameHud hud) : base(hud, "Mood", "Life")
    {
        emotion = new Heading(head.Head, large: true);
        emotion.Row.AddChild(score);
        Root.Top.AddChild(emotion.Row);
        Root.Body.AddChild(mood);
        Root.Body.AddChild(extra);
        for (int i = 0; i < 12; i++) AddCause();
        more = Button("", "caret-down", () => Visit("All causes"));
        more.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        mood.AddChild(more);
        mood.AddChild(GlassSheet.Divider());
        var links = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        links.AddThemeConstantOverride("h_separation", 6);
        links.AddThemeConstantOverride("v_separation", 7);
        mood.AddChild(links);
        Pill Link(string label, string icon, Action go)
        {
            var link = Button(label, icon, go);
            link.Name = label;
            links.AddChild(link);
            return link;
        }
        goal = Link("Goal", "target", () => hud.goals.FromMood());
        needs = Link("Needs", "heart", () => hud.needs.FromMood());
        wishes = Link("Wants", "star", () => Visit("Wants"));
        fears = Link("Fears", "ghost", () => Visit("Fears"));
        life = Link("Life", "users", () => Visit("Life"));
        work = Link("Work", "briefcase", () => hud.work.Toggle(true));
        purse = Link("Purse", "coins", () => hud.purse.Toggle(true));
        journal = Button("Open journal", "book-open-text", () => hud.pages.Toggle(true, hud.State?.AgentId));
        Root.Body.AddChild(journal);
    }

    public Action<Hearth.Core.Sim.MemoryLink>? Trace { get; set; }
    protected override Control ButtonOnTray => hud.MoodButton;

    protected override void Reset()
    {
        hud.Post(new HudCommand.Tried("needs"));
        previous = null;
        fromGoals = false;
        Page("");
    }

    void Page(string name)
    {
        page = name;
        Root.Title = name == "" ? "Mood" : name;
        Root.Deep = name != "";
        mood.Visible = name is "" or "All causes";
        extra.Visible = !mood.Visible;
        journal.Visible = name == "Why";
        Root.Rewind();
    }

    void Visit(string name)
    {
        previous = hud.GetViewport().GuiGetFocusOwner();
        Page(name);
        if (hud.State is { } state) Fill(state);
        Fit();
        Nav.Into(Root.Body, Root);
    }

    public override bool Back()
    {
        if (!Root.Deep) return false;
        if (fromGoals) { hud.goals.Toggle(true); return true; }
        var from = previous;
        Visit("");
        Nav.Into(from, Root.Body, Root);
        return true;
    }

    internal void OpenWants()
    {
        Toggle(true);
        fromGoals = true;
        Visit("Wants");
    }

    internal void ReturnToNeeds()
    {
        Toggle(true);
        Nav.Into(needs);
    }

    internal void Explain(HudCause cause)
    {
        if (cause.Evidence != null && Trace != null) { Trace(cause.Evidence); return; }
        Toggle(true);
        if (cause.Memory.Length == 0) return;
        why = cause;
        Visit("Why");
    }

    void AddCause()
    {
        var row = new CauseRow(this);
        causes.Add(row);
        mood.AddChild(row.Row);
        mood.MoveChild(row.Row, causes.Count - 1);
    }

    protected override void Fill(HudState s)
    {
        var info = s.Life;
        head.Set(s, s.AgentId);
        head.Head.Feeling = info?.Emotion ?? s.Emotion;
        emotion.Set(info?.EmotionLabel ?? s.Mood, s.Name);
        if (info != null && points != info.Mood)
        {
            points = info.Mood;
            score.Text = $"{points:+0;−0;0}";
            score.AddThemeColorOverride("font_color", points < 0 ? Kit.Minus : points > 0 ? Kit.Plus : Kit.Ink);
        }
        score.Visible = info != null;
        if (!mood.Visible) { Details(s, info); return; }

        var all = info?.AllCauses is { Count: > 0 } full ? full : info?.Causes;
        var count = all?.Count ?? 0;
        var shown = page == "" ? Math.Min(6, count) : count;
        while (causes.Count < shown) AddCause();
        for (int i = 0; i < causes.Count; i++) causes[i].Set(i < shown ? all![i] : null);
        if (extraCount != count - shown)
        {
            extraCount = count - shown;
            more.Text = $"{extraCount} more";
        }
        more.Visible = extraCount > 0;
        goal.Visible = s.Aims.Count > 0;
        needs.Visible = s.Needs.Count > 0;
        wishes.Visible = info?.Wants.Count > 0;
        fears.Visible = info?.Fears.Count > 0;
        life.Visible = info != null;
        work.Visible = s.Work != null;
        purse.Visible = s.Purse != null;
    }

    sealed class CauseRow
    {
        public readonly HBoxContainer Row = Kit.Row(12);
        readonly TextureRect icon = Kit.Icon("smiley", 24, Kit.IconInk);
        readonly Label amount = Kit.Words("", 21, 740, figures: true);
        readonly Label label = Kit.Words("", 20, 600, wrap: true);
        readonly Pill why;
        HudCause? cause;

        public CauseRow(LifePanel panel)
        {
            Row.Visible = false;
            Row.CustomMinimumSize = new Vector2(0, 38);
            Row.AddChild(icon);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            Row.AddChild(label);
            why = Button("Why", "arrow-u-up-left", () => panel.Explain(cause!));
            Row.AddChild(why);
            amount.HorizontalAlignment = HorizontalAlignment.Right;
            amount.CustomMinimumSize = new Vector2(48, 0);
            Row.AddChild(amount);
        }

        public void Set(HudCause? next)
        {
            if (cause == next) return;
            var prior = cause;
            cause = next;
            Row.Visible = next != null;
            if (next == null) return;
            why.Visible = next.Memory.Length > 0;
            if (prior?.Label == next.Label && prior.Source == next.Source) return;
            // Moods.Line supplies both the signed points and their wording.
            int split = next.Label.IndexOf(' ');
            label.Text = next.Label[(split + 1)..];
            amount.Text = split > 0 ? next.Label[..split] : "";
            amount.AddThemeColorOverride("font_color", next.Value < 0 ? Kit.Minus : Kit.Plus);
            icon.Texture = HudIcons.Get(HudIcons.Cause(next));
        }
    }

    void Line(string text)
    {
        if (lineCount == lines.Count)
        {
            var label = Kit.Words("", wrap: true);
            lines.Add(label);
            extra.AddChild(label);
            extra.MoveChild(label, lineCount);
        }
        Say(lines[lineCount++], text);
    }

    void Details(HudState state, HudLife? info)
    {
        lineCount = 0;
        int count = 0;
        switch (page)
        {
            case "Wants" when info != null:
                Line($"{info.Met} wants met · Pin one to keep it and earn twice as much.");
                foreach (var want in info.Wants)
                {
                    if (wants.Count == count) AddWant(count);
                    var (card, text) = wants[count++];
                    card.Visible = true;
                    card.On = want.Pinned;
                    Say(text, want.Label);
                }
                break;
            case "Fears" when info != null:
                foreach (var fear in info.Fears) Line(fear);
                break;
            case "Life" when info != null:
                Line($"{info.Stage} · {info.Age}");
                if (info.NamedTraits.Count > 0) Line(string.Join(" · ", info.NamedTraits));
                foreach (var standing in info.Standing) Line($"{standing.Label} · {standing.Reason}");
                break;
            case "Why" when why != null:
                Line(why.Memory);
                for (var link = why.Evidence; link != null; link = link.From)
                {
                    if (link.Heard is { } teller)
                        Line(state.PersonNames.TryGetValue(teller, out var name) ? $"Heard from {name}" : "Heard from someone who has left the lane");
                    if (link.From is { Text: { } text }) Line(text);
                    if (link.Journal is { } entry && entry.Text != link.Text) Line(entry.Text);
                }
                break;
        }
        for (int i = count; i < wants.Count; i++) wants[i].Card.Visible = false;
        for (int i = lineCount; i < lines.Count; i++) lines[i].Visible = false;
    }

    void AddWant(int index)
    {
        var row = Kit.Row(10);
        row.AddChild(Kit.Icon("push-pin", 22, Kit.IconInk));
        var text = Kit.Words("", 20, 640, wrap: true);
        text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(text);
        var card = new GlassCard(row, () =>
        {
            if (hud.State is { Life: { } info } s && index < info.Wants.Count)
                hud.Post(new HudCommand.PinWant(s.AgentId, info.Wants[index].Id));
        });
        wants.Add((card, text));
        extra.AddChild(card);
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

    internal static Pill Button(string text, string icon, Action press, Color? color = null)
    {
        var b = new Pill(text, color ?? Kit.Clear, 18, 660) { Icon = icon, IconSize = 20, Pad = 12 };
        b.Pressed += press;
        return b;
    }
}
