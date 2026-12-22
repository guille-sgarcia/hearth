using System.Linq;
using Godot;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The played person's inner life (core/Sim/Life), top left: the emotion and its top causes, life
/// stage and age, the rolling wants (press one to pin it) and the fears. The header folds it to one line.
/// </summary>
public sealed class LifePanel
{
    readonly GameHud hud;
    public PanelContainer Root { get; }
    readonly Label emotion, mood, meta, wantsHead, fearsHead, fears;
    readonly Button fold;
    readonly VBoxContainer causes, wants, body, known;
    string stamp = "";
    bool folded;

    public LifePanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Card", "Life");
        Root.Visible = false;
        var column = Column(6);
        Root.AddChild(column);

        var head = Row(8);
        emotion = Text("CardTitle");
        emotion.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        mood = Text("FaintLabel");
        mood.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        mood.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        fold = Button("NavButton", "−", () => { folded = !folded; stamp = ""; if (hud.State != null) Paint(hud.State); }, "Fold or open");
        fold.CustomMinimumSize = new Vector2(24, 24);
        head.AddChild(emotion);
        head.AddChild(mood);
        head.AddChild(fold);
        column.AddChild(head);

        causes = Column(1);
        column.AddChild(causes);

        body = Column(6);
        column.AddChild(body);
        meta = Text("MetaLabel");
        body.AddChild(meta);
        known = Column(0);
        body.AddChild(known);
        wantsHead = Text("SectionLabel", "WANTS");
        body.AddChild(wantsHead);
        wants = Column(4);
        body.AddChild(wants);
        fearsHead = Text("SectionLabel", "FEARS");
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

    public void Paint(HudState s)
    {
        var life = s.Life;
        if (life == null)
        {
            stamp = "";
            Show(Root, false);
            return;
        }
        var next = string.Join("|", folded, life.Emotion, life.Mood, life.Stage, life.Age,
            string.Join(",", life.Causes.Select((c) => c.Label)), string.Join(",", life.Wants.Select((w) => $"{w.Id}:{w.Label}:{w.Pinned}")),
            string.Join(",", life.Fears), string.Join(",", life.Standing.Select((r) => r.Label + r.Reason)));
        if (!Root.Visible) Show(Root, true, Vector2.Zero);
        if (next == stamp) return;
        stamp = next;

        var strength = life.Strength >= 0.66 ? "Very " : "";
        emotion.Text = strength.Length > 0 && life.Emotion is not "content" ? $"{strength}{life.Emotion}" : life.EmotionLabel;
        emotion.AddThemeColorOverride("font_color", Tone(life.Emotion));
        mood.Text = $"mood {(life.Mood >= 0 ? "+" : "−")}{System.Math.Abs(life.Mood)}";
        fold.Text = folded ? "+" : "−";

        Clear(causes);
        foreach (var cause in life.Causes.Take(folded ? 1 : 4))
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

        body.Visible = !folded;
        meta.Text = $"{life.Stage} · {life.Age}" + (life.Met > 0 ? $" · {life.Met} wants met" : "");
        Clear(known);
        known.Visible = life.Standing.Count > 0;
        if (known.Visible) known.AddChild(JournalPanel.StandingList(life.Standing.Take(2).ToList()));
        Clear(wants);
        foreach (var want in life.Wants)
        {
            var id = want.Id;
            var agent = s.AgentId;
            var button = Button("DutyButton", (want.Pinned ? "◆ " : "◇ ") + want.Label, () => hud.Post(new HudCommand.PinWant(agent, id)),
                want.Pinned ? "Pinned: it stays until met, and counts for more. Press to unpin" : "Press to pin it", toggle: true);
            button.SetPressedNoSignal(want.Pinned);
            button.Alignment = HorizontalAlignment.Left;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            wants.AddChild(button);
        }
        wantsHead.Visible = wants.Visible = life.Wants.Count > 0;
        fears.Text = string.Join(" · ", life.Fears);
        fearsHead.Visible = fears.Visible = life.Fears.Count > 0;
        Callable.From(() => Layout(Root.GetParent<Control>().Size)).CallDeferred();
    }

    public void Layout(Vector2 size)
    {
        var width = Mathf.Min(268, size.X - 32);
        Root.Size = new Vector2(width, 0);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(16, 16);
    }
}
