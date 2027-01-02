using System;
using System.Collections.Generic;
using System.Linq;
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
    readonly List<StoryRow> lines = new();
    readonly List<(GlassCard Card, Label Text, Label State)> wants = new();
    readonly Pill more, goal, wishes, fears, needs, help, journal;
    readonly Segments tabs;
    readonly Label hint = Kit.Words("", wrap: true);
    readonly Stack<(string Page, Control? Focus)> history = new();
    HudCause? why;
    HudMemory? memory;
    string page = "", returnTo = "", requested = "", need = "";
    string? owner;
    bool dirty;
    HudLife? prior;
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
            link.Name = label.Length == 0 ? "MoodHelp" : label;
            links.AddChild(link);
            return link;
        }
        help = Link("", "heart", () =>
        {
            if (hud.State is not { } state || need == "") return;
            hud.Post(new HudCommand.SeeTo(state.AgentId, need));
        });
        goal = Link("Goal", "target", () => hud.goals.FromMood());
        needs = Link("Needs", "heart", () => hud.needs.FromMood());
        wishes = Link("Wants", "star", () => Visit("Wants"));
        fears = Link("Fears", "ghost", () => Visit("Fears"));
        tabs = new Segments(["Wants", "Fears"], "Wants", Switch);
        Root.Top.AddChild(tabs);
        extra.AddChild(hint);
        for (int i = 0; i < 3; i++) AddWant(i);
        for (int i = 0; i < 6; i++) AddLine();
        journal = Button("Open journal", "book-open-text", () => hud.pages.Toggle(true, hud.State?.AgentId));
        journal.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        Root.Foot.AddChild(journal);
        Page("");
    }

    public Action<Hearth.Core.Sim.MemoryLink>? Trace { get; set; }
    protected override Control ButtonOnTray => hud.MoodButton;

    protected override void Reset()
    {
        if (requested == "") hud.Post(new HudCommand.Tried("needs"));
        history.Clear();
        returnTo = requested switch { "Wants" => "Goals", "Life story" or "Memories" => "Journal", _ => "" };
        owner = hud.State?.AgentId;
        Page(requested);
        requested = "";
    }

    void Page(string name)
    {
        page = name;
        dirty = true;
        Root.Title = name == "" ? "Mood" : name;
        Root.Deep = name != "";
        mood.Visible = name is "" or "All causes";
        extra.Visible = !mood.Visible;
        Root.Foot.Visible = name == "Why";
        tabs.Visible = name is "Wants" or "Fears";
        if (tabs.Visible) tabs.Chosen = name;
        Root.Rewind();
    }

    void Visit(string name)
    {
        history.Push((page, hud.GetViewport().GuiGetFocusOwner()));
        Switch(name);
        Nav.Into(Root.Body, Root);
    }

    void Switch(string name)
    {
        Page(name);
        if (hud.State is { } state) Fill(state);
        Fit();
    }

    public override bool Back()
    {
        if (!Root.Deep) return false;
        if (history.TryPop(out var from))
        {
            Switch(from.Page);
            Nav.Into(from.Focus, Root.Body, Root);
        }
        else if (returnTo == "Goals") hud.goals.ReturnToWants();
        else if (returnTo == "Journal") hud.pages.Return(page == "Memories");
        else Switch("");
        return true;
    }

    internal void OpenWants()
    {
        requested = "Wants";
        Toggle(true);
        Nav.Into(Root.Body, tabs);
    }

    internal void FromJournal(string name)
    {
        requested = name;
        Toggle(true);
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
        memory = null;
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
        if (owner != s.AgentId && Open && Root.Deep)
        {
            history.Clear();
            returnTo = "";
            Page("");
        }
        owner = s.AgentId;
        emotion.Set(mood.Visible ? info?.EmotionLabel ?? s.Mood : s.Name,
            mood.Visible ? s.Name : page == "Life story" ? info?.Stage ?? "" : info?.EmotionLabel ?? "");
        if (info != null && points != info.Mood)
        {
            points = info.Mood;
            score.Text = $"{points:+0;−0;0}";
            score.AddThemeColorOverride("font_color", points < 0 ? Kit.Minus : points > 0 ? Kit.Plus : Kit.Ink);
        }
        score.Visible = mood.Visible && info != null;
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
        string best = "";
        bool afraid = false;
        if (all != null)
            foreach (var cause in all)
            {
                if (cause.Source == "fear" && cause.Value < 0) afraid = true;
                if (cause.Source == "need" && cause.Value < 0 && (best == "" || cause.Id == info?.Emotion))
                    best = NeedFor(cause.Id);
            }
        if (need != best)
        {
            need = best;
            help.Text = need switch
            {
                "energy" => "Go to bed", "fun" => "Have fun", "hunger" => "Eat something",
                "hygiene" => "Wash", "social" => "Find company", "purpose" => "Do something useful",
                "comfort" => "Get comfortable", _ => ""
            };
            help.Icon = HudIcons.Need(need);
            lastHelp = default;
        }
        help.Visible = best.Length > 0;
        if (help.Visible)
            foreach (var n in s.Needs)
                if (n.Id == best)
                {
                    var key = (n.Id, Math.Round(n.Value), s.Bound, n.Seen);
                    if (key != lastHelp)
                    {
                        help.Tip = KitRules.NeedTip(n.Id, n.Label, n.Value, s.Bound, n.Seen);
                        lastHelp = key;
                    }
                    help.On = n.Seen.Length > 0;
                    break;
                }
        needs.Visible = s.Needs.Count > 0;
        fears.Visible = afraid && info?.Fears.Count > 0;
        wishes.Visible = !help.Visible && !fears.Visible && info?.Wants.Count > 0;
        goal.Visible = !fears.Visible && s.Aims.Count > 0 && (best == "purpose" ||
            best.Length == 0 && s.Guide?.Steps.Exists(step => step.Step.Id == "goal" && !step.Done) == true);
    }

    (string Id, double Value, string Bound, string Seen) lastHelp;

    static string NeedFor(string cause) => cause switch
    {
        "hungry" => "hunger", "tired" => "energy", "bored" => "fun", "grubby" => "hygiene",
        "lonely" => "social", "restless" => "purpose", "uneasy" => "comfort", _ => ""
    };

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

    void AddLine()
    {
        int slot = lines.Count;
        var line = new StoryRow();
        line.Card.Pressed += () =>
        {
            if (page != "Memories" || prior == null || slot >= prior.Memories.Count) return;
            why = null;
            memory = prior.Memories[slot];
            Visit("Why");
        };
        lines.Add(line);
        extra.AddChild(line.Card);
    }

    void Details(HudState state, HudLife? info)
    {
        if (!dirty && prior != null && info != null && page switch
        {
            "Memories" => ReferenceEquals(prior.Memories, info.Memories),
            "Wants" => prior.Wants.SequenceEqual(info.Wants),
            "Why" => ReferenceEquals(prior.Memories, info.Memories) && prior.AllCauses.SequenceEqual(info.AllCauses),
            "Fears" => prior.Fears.SequenceEqual(info.Fears),
            "Life story" => prior.Age == info.Age && ReferenceEquals(prior.Memories, info.Memories)
                && prior.NamedTraits.SequenceEqual(info.NamedTraits) && prior.Standing.SequenceEqual(info.Standing),
            _ => true
        }) return;
        dirty = false;
        prior = info;
        lineCount = 0;
        int count = 0;
        hint.Visible = false;
        void Line(string text, string detail, string icon, string? who = null, string tip = "")
        {
            if (lineCount == lines.Count) AddLine();
            lines[lineCount++].Set(state, who, text, detail, icon, tip);
        }

        switch (page)
        {
            case "Wants" when info != null:
                Say(hint, info.Wants.Count == 0 ? "No wants right now." : "Pin one to keep it and earn twice as much.");
                foreach (var want in info.Wants)
                {
                    if (wants.Count == count) AddWant(count);
                    var (card, text, pinned) = wants[count++];
                    card.Visible = true;
                    card.On = want.Pinned;
                    card.Tip = want.Pinned ? "Unpin" : "Pin this want";
                    Say(pinned, want.Pinned ? "Pinned" : "Pin");
                    Say(text, want.Label);
                }
                break;
            case "Fears" when info != null:
                if (info.Fears.Count == 0) Say(hint, "No fears right now.");
                foreach (var fear in info.Fears) Line(fear, "", "ghost");
                break;
            case "Life story" when info != null:
                Line($"Age {info.Age}", string.Join(" · ", info.NamedTraits), "calendar-heart");
                foreach (var standing in info.Standing) Line(standing.Label, standing.Reason, standing.Good ? "star" : "heart-break");
                foreach (var item in info.Memories)
                    if (item.Kind is "child" or "birthday" or "friends" or "moved_in" or "moved_out" or "together" or "first_kiss"
                        or "promoted" or "lost_job" or "breakup" or "married")
                        Line(item.Text, item.When, item.Kind == "child" ? "baby" : "calendar-heart", item.About);
                break;
            case "Memories" when info != null:
                if (info.Memories.Count == 0) Say(hint, "Nothing remembered yet.");
                foreach (var item in info.Memories)
                    Line(item.Text, item.When, item.Kind == "child" ? "baby" : "book", item.About, "Why");
                break;
            case "Why":
                var id = memory?.Evidence?.Id ?? why?.Id;
                var current = info?.Memories.FirstOrDefault(m => id != null && m.Evidence?.Id == id);
                var first = current?.Evidence ?? memory?.Evidence ?? why?.Evidence;
                var effect = info?.AllCauses.FirstOrDefault(c => c.Source == "memory" && c.Id == id);
                if (effect != null)
                    Line($"{effect.Value:+0.#;−0.#;0} mood", current?.MoodFades is { } dayName
                        ? $"Fading · likely to wear off {dayName}" : "", "smiley");
                else if (current != null)
                    Line("No effect on mood right now", "", "smiley");
                if (current?.Mend is { } repair) Line(repair, "", "chats", current.About);
                if (current?.Reason is { } reaction)
                {
                    if (reaction.Note.Length > 0) Line(reaction.Note, "", "chats", reaction.ActorId);
                    foreach (var cause in reaction.Causes)
                        if (cause.Text != null && cause.Id != id)
                            Line(cause.Text, state.PersonNames.GetValueOrDefault(cause.HolderId) ?? "", "book", cause.HolderId);
                }
                if (first == null) Line(memory?.Text ?? why?.Memory ?? "", memory?.When ?? "", "book", memory?.About ?? why?.About);
                for (var link = first; link != null; link = link.From)
                {
                    var when = link.Day is { } day ? $"Day {day}" : "";
                    if (link.Minute is { } minute) when += $" · {Hearth.Core.Sim.Time.FormatClock(minute)}";
                    var about = link == first ? memory?.About ?? why?.About : link.HolderId;
                    if (about != null && state.PersonNames.TryGetValue(about, out var person))
                        when = when.Length == 0 ? person : $"{person} · {when}";
                    Line(link.Text ?? "No longer remembered", when, "book", about);
                    if (link.Heard is { } teller)
                        Line(state.PersonNames.TryGetValue(teller, out var name) ? $"Heard from {name}" : "Heard from someone who has left the lane", "", "chats", teller);
                    if (link.Journal is { } entry && entry.Text != link.Text)
                        Line(entry.Text, $"Journal · Day {entry.Day} · {Hearth.Core.Sim.Time.FormatClock(entry.Minute)}", "book-open-text");
                }
                break;
        }
        for (int i = count; i < wants.Count; i++) wants[i].Card.Visible = false;
        for (int i = lineCount; i < lines.Count; i++) lines[i].Card.Visible = false;
    }

    protected override float Limit(float available)
    {
        if (page is not ("Memories" or "Life story")) return available;
        var height = Chrome;
        for (int i = 0; i < lineCount; i++)
        {
            float next = height + (i > 0 ? 10 : 0) + lines[i].Card.GetCombinedMinimumSize().Y;
            if (next > available) return i == 0 ? available : height;
            height = next;
        }
        return available;
    }

    void AddWant(int index)
    {
        var row = Kit.Row(10);
        row.AddChild(Kit.Icon("push-pin", 22, Kit.IconInk));
        var text = Kit.Words("", 20, 640, wrap: true);
        text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(text);
        var state = Kit.Words("", 19, 720);
        row.AddChild(state);
        var card = new GlassCard(row, () =>
        {
            if (hud.State is { Life: { } info } s && index < info.Wants.Count)
                hud.Post(new HudCommand.PinWant(s.AgentId, info.Wants[index].Id));
        });
        card.Name = $"Want_{index}";
        wants.Add((card, text, state));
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
