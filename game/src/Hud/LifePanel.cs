using System.Linq;
using Godot;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The played person's inner life (core/Sim/Life), opened from the portrait and standing over it: the emotion and its top causes, life
/// stage and age, the rolling wants (press one to pin it) and the fears.
/// </summary>
public sealed class LifePanel
{
    readonly GameHud hud;
    public PanelContainer Root { get; }
    readonly Label emotion, mood, meta, wantsHead, fearsHead, fears, goalHead;
    readonly TextureRect face;
    readonly VBoxContainer causes, wants, body, goal, known;
    readonly Button open;
    bool all;
    string stamp = "";

    public LifePanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Card", "Life");
        Root.Visible = false;
        var column = Column(6);
        Root.AddChild(column);

        var head = Row(8);
        emotion = Text("CardTitle");
        open = IconButton("NavButton", "caret-down", () =>
        {
            all = !all;
            stamp = "";
            if (hud.State != null) Paint(hud.State);
        }, "Everything behind this mood");
        emotion.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        mood = Text("FaintLabel");
        mood.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        mood.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        face = HudIcons.Icon("smiley", 26, HudTheme.Green);
        head.AddChild(face);
        head.AddChild(emotion);
        head.AddChild(mood);
        head.AddChild(open);
        column.AddChild(head);

        causes = Column(1);
        column.AddChild(causes);

        body = Column(6);
        column.AddChild(body);
        meta = Text("MetaLabel");
        body.AddChild(meta);
        known = Column(0);
        body.AddChild(known);
        goalHead = Text("SectionLabel", "Goal");
        body.AddChild(goalHead);
        goal = Column(3);
        body.AddChild(goal);
        wantsHead = Text("SectionLabel", "Wants");
        body.AddChild(wantsHead);
        wants = Column(4);
        body.AddChild(wants);
        fearsHead = Text("SectionLabel", "Fears");
        body.AddChild(fearsHead);
        fears = Text("NoteLabel", "", wrap: true);
        body.AddChild(fears);
    }

    /// <summary>The emotion's tint: warm greens for the good ones, the need tones for a need, red for the hard ones.</summary>
    public static Color Tone(string emotion) => emotion switch
    {
        "happy" or "cheerful" => HudTheme.Green,
        "content" => Color.FromHtml("#2f8a52"),
        "flirty" => HudTheme.NeedTone("fun"),
        "angry" => HudTheme.Low,
        "sad" => HudTheme.NeedTone("hygiene").Darkened(0.2f),
        "tense" or "uneasy" => HudTheme.NeedTone("social").Darkened(0.15f),
        "hungry" => HudTheme.NeedTone("hunger"),
        "tired" => HudTheme.NeedTone("energy").Darkened(0.15f),
        "lonely" => HudTheme.NeedTone("social"),
        "bored" => HudTheme.NeedTone("fun"),
        "grubby" => HudTheme.NeedTone("hygiene"),
        "restless" => HudTheme.NeedTone("comfort"),
        _ => HudTheme.Ink,
    };

    string goalStamp = "-", wantStamp = "-";

    /// <summary>Opened from the portrait, the name or the mood; for the first day's guide, that is seeing how they feel.</summary>
    public void Toggle(bool on)
    {
        if (on && hud.State?.Life == null) return;
        if (on)
        {
            hud.ClosePopups(Root);
            hud.Post(new HudCommand.Tried("needs"));
        }
        Show(Root, on, new Vector2(0, Root.Size.Y));
        if (!on) return;
        stamp = "";
        Paint(hud.State!);
        if (KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
    }

    public void Paint(HudState s)
    {
        var life = s.Life;
        if (life == null)
        {
            stamp = "";
            Show(Root, false);
            return;
        }
        var aim = s.Aims.FirstOrDefault((a) => a.AgentId == s.AgentId);
        var step = aim?.Steps.FirstOrDefault((t) => !t.Done);
        var next = string.Join("|", all, aim?.Key, aim?.Steps.Count((t) => t.Done), step?.Label, step != null ? System.Math.Floor(step.Have) : 0, life.Emotion, life.Mood, life.Stage, life.Age,
            string.Join(",", (all ? life.AllCauses : life.Causes).Select((c) => c.Label)), string.Join(",", life.Wants.Select((w) => $"{w.Id}:{w.Label}:{w.Pinned}")),
            string.Join(",", life.Fears), string.Join(",", life.Standing.Select((r) => r.Label + r.Reason)));
        if (!Root.Visible) return;
        if (next == stamp) return;
        stamp = next;

        var strength = life.Strength >= 0.66 ? "Very " : "";
        emotion.Text = strength.Length > 0 && life.Emotion is not "content" ? $"{strength}{life.Emotion}" : life.EmotionLabel;
        emotion.AddThemeColorOverride("font_color", Tone(life.Emotion));
        mood.Text = $"mood {(life.Mood >= 0 ? "+" : "−")}{System.Math.Abs(life.Mood)}";
        (face.Texture, face.SelfModulate) = (HudIcons.Get(HudIcons.Emotion(life.Emotion)), Tone(life.Emotion));

        Clear(causes);
        foreach (var cause in (all ? life.AllCauses : life.Causes).Take(all ? 12 : 3))
        {
            var line = Text("NoteLabel", cause.Label);
            line.AddThemeColorOverride("font_color", cause.Value >= 0 ? HudTheme.DutyGreen : HudTheme.RentRed);
            line.TooltipText = cause.Source switch
            {
                "need" => "From a need",
                "memory" => "From a memory",
                "place" => "From the surroundings",
                "fear" => "A fear touched",
                _ => "Something that happened",
            };
            line.MouseFilter = Control.MouseFilterEnum.Pass;
            causes.AddChild(line);
        }
        causes.Visible = life.Causes.Count > 0;

        meta.Text = $"{life.Stage} · {life.Age}" + (life.Met > 0 ? $" · {life.Met} wants met" : "");
        Clear(known);
        known.Visible = life.Standing.Count > 0;
        if (known.Visible) known.AddChild(JournalPanel.StandingList(life.Standing.Take(2).ToList()));
        PaintGoal(aim, step);
        open.With(all ? "caret-up" : "caret-down");
        // (The buttons are made anew only when they change: a mood that moves under the pointer must not eat the press.)
        var asked = s.AgentId + string.Join(",", life.Wants.Select((w) => $"{w.Id}:{w.Label}:{w.Pinned}"));
        var same = asked == wantStamp;
        wantStamp = asked;
        if (!same) Clear(wants);
        foreach (var want in same ? new System.Collections.Generic.List<HudWant>() : life.Wants)
        {
            var id = want.Id;
            var agent = s.AgentId;
            var button = Button("DutyButton", want.Label, () => hud.Post(new HudCommand.PinWant(agent, id)),
                want.Pinned ? "Pinned: it stays until met, and counts for more. Press to unpin" : "Press to pin it", toggle: true);
            button.With(want.Pinned ? "push-pin" : "star");
            button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            button.SetPressedNoSignal(want.Pinned);
            button.Alignment = HorizontalAlignment.Left;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            wants.AddChild(button);
        }
        wantsHead.Visible = wants.Visible = life.Wants.Count > 0;
        fears.Text = string.Join(" · ", life.Fears);
        fearsHead.Visible = fears.Visible = life.Fears.Count > 0;
        Callable.From(() => Layout(Root.GetParent<Control>().Size, hud.LeftShelf)).CallDeferred();
    }

    /// <summary>
    /// How tall a part is at a width. A wrapped label only knows its own height once it has been laid out,
    /// which one that is hidden never is, so its lines are measured from the font.
    /// </summary>
    static float HeightAt(Control part, float width)
    {
        if (part is Label { AutowrapMode: not TextServer.AutowrapMode.Off } label)
            return label.GetThemeFont("font").GetMultilineStringSize(label.Text, HorizontalAlignment.Left, width, label.GetThemeFontSize("font_size")).Y;
        var children = part is BoxContainer ? part.GetChildren().OfType<Control>().ToList() : new();
        if (children.Count == 0) return part.GetCombinedMinimumSize().Y;
        if (part is VBoxContainer) return children.Sum((child) => HeightAt(child, width)) + part.GetThemeConstant("separation") * (children.Count - 1);
        // (In a row, a wrapped label has what the others leave.)
        var others = children.Where((child) => child is not Label { AutowrapMode: not TextServer.AutowrapMode.Off }).Sum((child) => child.GetCombinedMinimumSize().X + 6);
        return children.Max((child) => HeightAt(child, width - others));
    }

    /// <summary>The goal in two lines (what, and the step it waits on), or a way to pick one.</summary>
    void PaintGoal(HudAim? aim, Hearth.Core.Sim.StepStand? step)
    {
        var next = string.Join("|", aim?.AgentId, aim?.Key, aim?.Title, aim?.Finished, step?.Label, step != null ? System.Math.Floor(step.Have) : 0);
        if (next == goalStamp) return;
        goalStamp = next;
        Clear(goal);
        if (aim == null) return;
        if (aim.Key.Length == 0)
        {
            var pick = Button("DutyButton", aim.Finished > 0 ? "Pick the next goal" : "Pick a goal", () => hud.goals.Toggle(!hud.goals.Root.Visible), "Something to live toward over the coming weeks");
            pick.With("target").Alignment = HorizontalAlignment.Left;
            goal.AddChild(pick);
            return;
        }
        var title = Button("DutyButton", aim.Title, () => hud.goals.Toggle(!hud.goals.Root.Visible), $"{aim.Title}: the steps, and other goals");
        title.With("target").Alignment = HorizontalAlignment.Left;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        goal.AddChild(title);
        if (step == null) return;
        var line = Row(6);
        var label = Text("NoteLabel", step.Label, wrap: true);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        line.AddChild(label);
        if (step.Need > 1) line.AddChild(Text("MetaLabel", $"{System.Math.Floor(step.Have)}/{System.Math.Ceiling(step.Need)}"));
        goal.AddChild(line);
        var bar = Make<ProgressBar>("NeedBar");
        bar.ShowPercentage = false;
        bar.MaxValue = 1;
        bar.Step = 0.001;
        bar.Value = step.Need > 0 ? step.Have / step.Need : 0;
        bar.CustomMinimumSize = new Vector2(0, 4);
        bar.MouseFilter = Control.MouseFilterEnum.Ignore;
        goal.AddChild(bar);
    }

    public void Layout(Vector2 size, float shelf)
    {
        var width = Mathf.Min(268, size.X - 32);
        Root.Size = new Vector2(width, 0);
        // It ends over the portrait: what matters least goes first when there is no room.
        // (Added up here: a container's own minimum follows a hidden child a frame late, which would flicker.)
        var room = size.Y - shelf - 12 - 16;
        var frame = Root.GetThemeStylebox("panel").GetMinimumSize().Y;
        float Tall(params Control[] parts) => parts.Sum((part) => HeightAt(part, width - 22) + 6);
        var need = frame + Tall((Control)emotion.GetParent(), causes);
        void Part(bool has, params Control[] parts)
        {
            var tall = has ? Tall(parts) : 0;
            foreach (var part in parts) part.Visible = has && need + tall - 6 <= room;
            if (has && need + tall - 6 <= room) need += tall;
        }
        Part(goal.GetChildCount() > 0, goalHead, goal);
        Part(wants.GetChildCount() > 0, wantsHead, wants);
        Part(true, meta);
        Part(fears.Text.Length > 0, fearsHead, fears);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(16, size.Y - shelf - 12 - Root.Size.Y);
    }
}
