using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The one line over the portrait: the first day's next step, afterwards the pinned want, and nothing when there is
/// neither. The caret folds it to its icon and count (remembered); pressing the step opens the whole list, with Skip.
/// </summary>
public sealed partial class GuideLine : Control
{
    readonly GameHud hud;
    readonly WovenLabel line = new("", Kit.Undyed, 20, 730) { Name = "GuideLine", High = 46, Pad = 20 };
    readonly Label count = Kit.Words("", 18, 700, Kit.Ink);
    readonly MiniButton fold;
    readonly LinenSheet sheet = new(26) { Name = "GuideSteps", Visible = false };
    readonly VBoxContainer steps = Kit.Column(6);
    string stamp = "";
    bool crowded;

    public GuideLine(GameHud hud)
    {
        this.hud = hud;
        Name = "Guide";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        line.Add(count);
        fold = line.Add("caret-down", "Fold or open", () =>
        {
            Menu.Prefs.Now.GuideFolded = !Menu.Prefs.Now.GuideFolded;
            Menu.Prefs.Save();
            Repaint();
        });
        fold.Name = "Fold";
        AddChild(line);
        AddChild(sheet);
        sheet.AddChild(steps);
        line.Pressed += () =>
        {
            if (hud.State?.Guide != null) Toggle(!Kit.Shown(sheet));
            else hud.ToggleFeelings();
        };
        line.MinimumSizeChanged += Lay;
    }

    public GuideLine() : this(null!) { }

    public Control Line => line;
    /// <summary>The list of steps.</summary>
    public Control Sheet => sheet;
    bool Folded => Menu.Prefs.Now.GuideFolded || crowded;

    /// <summary>The corner blocks have come too close: it folds until there is room.</summary>
    public bool Crowded { set { if (crowded == value) return; crowded = value; Repaint(); } }

    /// <summary>How far it reaches to the right when it is not folded.</summary>
    public float Full { get; private set; }

    void Repaint()
    {
        stamp = "";
        if (hud.State != null) Paint(hud.State);
    }

    public void Toggle(bool open)
    {
        if (open) hud.ClosePopups(sheet);
        Kit.Show(sheet, open);
        if (open) Nav.Into(sheet);
        else if (sheet.IsAncestorOf(GetViewport().GuiGetFocusOwner() ?? this)) line.GrabFocus();
    }

    public void Paint(HudState s)
    {
        var want = s.Life?.Wants.FirstOrDefault((w) => w.Pinned);
        var next = s.Guide is { } guide ? $"{Folded}|{string.Join(",", guide.Steps.Select((step) => step.Done))}" : want != null ? $"{Folded}|{want.Label}" : "-";
        if (next == stamp) return;
        stamp = next;
        Visible = next != "-";
        if (!Visible) { if (Kit.Shown(sheet)) Toggle(false); return; }
        fold.Icon = Folded ? "caret-up" : "caret-down";
        if (s.Guide is { } first)
        {
            var step = first.Steps.FirstOrDefault((t) => !t.Done).Step ?? first.Steps[^1].Step;
            line.Icon = "sun";
            line.Most = 0;
            line.Text = Folded ? "" : step.Title;
            line.Note = Folded ? "" : step.How;
            line.Tip = Folded ? $"{step.Title}: {step.How}" : "All of the first day's steps";
            count.Text = $"{Mathf.Max(0, first.Steps.FindIndex((t) => t.Step.Id == step.Id)) + 1} of {first.Steps.Count}";
            count.Visible = true;
            Fill(first);
        }
        else
        {
            if (Kit.Shown(sheet)) Toggle(false);
            line.Icon = "star";
            line.Most = 360;
            line.Text = Folded ? "" : want!.Label;
            line.Note = "";
            line.Tip = Folded ? want!.Label : "The want you keep: met, it counts for more";
            count.Visible = false;
        }
        Lay();
    }

    void Fill(HudGuide guide)
    {
        HudParts.Clear(steps);
        steps.AddChild(Kit.Words("The first day", 27, 760));
        var next = guide.Steps.FirstOrDefault((t) => !t.Done).Step?.Id;
        foreach (var (step, done) in guide.Steps)
        {
            var row = Kit.Row(12);
            var mark = Kit.Icon(done ? "check-circle" : "sun", 22, done ? Kit.Plus : step.Id == next ? Kit.Ink : new Color(Kit.Soft, 0.5f));
            mark.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(mark);
            var words = Kit.Column(0);
            words.AddChild(Kit.Words(step.Title, 20, step.Id == next ? 740 : 600, done ? Kit.Soft : Kit.Ink));
            if (!done) words.AddChild(Kit.Words(step.How, 18, 540, Kit.Soft));
            row.AddChild(words);
            steps.AddChild(row);
        }
        var skip = new WovenLabel("Skip the first day", Kit.Undyed) { Name = "Skip", Tip = "Put this away for good", SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        skip.Pressed += () => { Toggle(false); hud.Post(new HudCommand.EndGuide()); };
        steps.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4), MouseFilter = MouseFilterEnum.Ignore });
        steps.AddChild(skip);
        Callable.From(Lay).CallDeferred();
    }

    void Lay()
    {
        line.Size = line.GetCombinedMinimumSize();
        line.Position = Vector2.Zero;
        if (!Folded) Full = line.Size.X;
        sheet.Size = sheet.GetCombinedMinimumSize();
        sheet.Position = new Vector2(0, -12 - sheet.Size.Y);
        Size = line.Visible ? line.Size : Vector2.Zero;
    }
}
