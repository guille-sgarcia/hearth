using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// Bottom right, over the shelf: what needs the player's eye (press one to go there; × puts it away until it
/// happens again), and under it the first day's guide of a new game. Neither takes the keyboard or stops the day.
/// </summary>
public sealed class AsideColumn
{
    const float Width = 262;
    readonly GameHud hud;
    public VBoxContainer Root { get; }
    readonly VBoxContainer alerts, steps;
    readonly PanelContainer guide;
    readonly Label count;
    readonly Button fold;
    readonly HashSet<string> put = new();
    readonly HashSet<string> told = new();
    string alertStamp = "", guideStamp = "";
    bool folded;

    /// <summary>A new alert came up (for its sound).</summary>
    public event System.Action? Alerted;

    public AsideColumn(GameHud hud)
    {
        this.hud = hud;
        Root = Column(8);
        Root.Name = "Aside";
        alerts = Column(6);
        Root.AddChild(alerts);
        guide = Make<PanelContainer>("Card", "Guide");
        guide.Visible = false;
        Root.AddChild(guide);
        var column = Column(5);
        guide.AddChild(column);
        var head = Row(6);
        head.AddChild(HudIcons.Icon("sun", 22, HudTheme.Coin.Darkened(0.12f)));
        var title = Text("CardTitle", "First day");
        head.AddChild(title);
        count = Text("FaintLabel");
        count.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        count.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(count);
        fold = IconButton("NavButton", "minus", () => { folded = !folded; guideStamp = ""; if (hud.State != null) Paint(hud.State); }, "Fold or open");
        head.AddChild(fold);
        var skip = Button("PillButton", "Skip", () => hud.Post(new HudCommand.EndGuide()), "Put this away for good");
        skip.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        head.AddChild(skip);
        column.AddChild(head);
        steps = Column(4);
        column.AddChild(steps);
    }

    /// <summary>Something is in it.</summary>
    public bool Showing => guide.Visible || alerts.GetChildCount() > 0;

    public void Paint(HudState s)
    {
        PaintAlerts(s);
        PaintGuide(s);
    }

    void PaintAlerts(HudState s)
    {
        var ids = s.Alerts.Select((a) => a.Id).ToHashSet();
        put.RemoveWhere((id) => !ids.Contains(id));
        told.RemoveWhere((id) => !ids.Contains(id));
        var live = s.Alerts.Where((a) => !put.Contains(a.Id)).OrderByDescending((a) => a.Urgent).Take(3).ToList();
        var fresh = live.Where((a) => told.Add(a.Id)).ToList();
        if (fresh.Count > 0) Alerted?.Invoke();
        var stamp = string.Join("|", live.Select((a) => $"{a.Id}:{a.Text}"));
        if (stamp == alertStamp) return;
        alertStamp = stamp;
        Clear(alerts);
        foreach (var alert in live)
        {
            var row = Row(4);
            var go = Button("AlertPill", alert.Text, () => Go(alert.Id), "Go there").With(alert.Id == "rent" ? "coins" : alert.Id.StartsWith("guest:") ? "door-open" : alert.Urgent ? "warning" : "bell");
            go.Alignment = HorizontalAlignment.Left;
            go.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            go.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            go.FocusMode = Control.FocusModeEnum.None;
            go.AddThemeConstantOverride("icon_max_width", 20);
            go.AddThemeConstantOverride("h_separation", 9);
            go.AddThemeColorOverride("icon_normal_color", alert.Urgent ? HudTheme.Low : HudTheme.Green);
            if (alert.Urgent) go.AddThemeColorOverride("font_color", HudTheme.RentRed);
            var id = alert.Id;
            var close = IconButton("AlertPill", "x", () => { put.Add(id); alertStamp = "-"; if (hud.State != null) PaintAlerts(hud.State); }, "Put it away");
            close.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            close.FocusMode = Control.FocusModeEnum.None;
            row.AddChild(go);
            row.AddChild(close);
            if (fresh.Contains(alert))
            {
                row.Modulate = new Color(1, 1, 1, 0);
                row.TreeEntered += () => row.CreateTween().TweenProperty(row, "modulate:a", 1f, Ease);
            }
            alerts.AddChild(row);
        }
    }

    /// <summary>The camera goes to whoever it is about, as they stand now; a guest's card opens too.</summary>
    void Go(string id)
    {
        if (hud.State?.Alerts.FirstOrDefault((a) => a.Id == id) is not { } alert) return;
        hud.Post(new HudCommand.Look(alert.X, alert.Z, alert.Story));
        if (id == "rent") hud.PulseTenure();
        else hud.OpenCard(id.StartsWith("guest:") || alert.AgentId != hud.State.AgentId ? $"{SocialOffers.PERSON_TARGET}{alert.AgentId}" : "");
        if (id.StartsWith("guest:")) put.Add(id);
    }

    void PaintGuide(HudState s)
    {
        if (s.Guide is not { } view)
        {
            if (guide.Visible) guide.Visible = false;
            return;
        }
        var stamp = folded + string.Join("|", view.Steps.Select((step) => $"{step.Step.Id}:{step.Done}"));
        guide.Visible = true;
        if (stamp == guideStamp) return;
        guideStamp = stamp;
        fold.With(folded ? "plus" : "minus");
        count.Text = $"{view.Steps.Count((step) => step.Done)} of {view.Steps.Count}";
        Clear(steps);
        var next = view.Steps.FirstOrDefault((step) => !step.Done).Step?.Id;
        steps.Visible = !folded;
        if (folded) return;
        foreach (var (step, done) in view.Steps)
        {
            var line = Column(0);
            var label = Text("BodyLabel", step.Title);
            if (done) label.AddThemeColorOverride("font_color", HudTheme.InkA(0.45f));
            line.AddChild(JournalPanel.Marked(done, label));
            // How, for the next one; the rest keep theirs in the tooltip.
            if (step.Id == next)
            {
                var how = Text("NoteLabel", step.How, wrap: true);
                how.CustomMinimumSize = new Vector2(Width - 56, 0);
                var inset = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                inset.AddThemeConstantOverride("margin_left", 24);
                inset.AddChild(how);
                line.AddChild(inset);
            }
            else if (!done)
            {
                line.MouseFilter = Control.MouseFilterEnum.Pass;
                line.TooltipText = step.How;
            }
            steps.AddChild(line);
        }
    }

    /// <summary>Where the town board above it ends, in screen pixels (null: no board, as in a preview).</summary>
    public System.Func<float>? Under { get; set; }

    (float Recap, float Under) fitted;

    /// <summary>Every frame: only does something when the evening's card or the town board came, went or grew.</summary>
    public void Fit(Vector2 size, float shelf)
    {
        var now = (hud.pages.RecapTaken, Under?.Invoke() ?? 0);
        if (now != fitted) hud.LayoutFixed();
    }

    /// <summary>
    /// The corner is shared: the evening's card has the bottom of it and this column stands on top. When the town
    /// board comes down to meet it, the guide shows only its head, and then the less pressing alerts wait.
    /// </summary>
    public void Layout(Vector2 size, float shelf)
    {
        fitted = (hud.pages.RecapTaken, Under?.Invoke() ?? 0);
        var bottom = size.Y - shelf - 16 - fitted.Recap;
        var room = bottom - fitted.Under / hud.AppliedScale - 8;
        steps.Visible = !folded;
        foreach (var row in alerts.GetChildren().OfType<Control>()) row.Visible = true;
        Root.Size = new Vector2(Width, 0);
        if (Root.GetCombinedMinimumSize().Y > room) steps.Visible = false;
        for (var i = alerts.GetChildCount() - 1; i > 0 && Root.GetCombinedMinimumSize().Y > room; i--) ((Control)alerts.GetChild(i)).Visible = false;
        var height = Root.GetCombinedMinimumSize().Y;
        // (Larger words may want more than its width.)
        var width = Mathf.Max(Width, Root.GetCombinedMinimumSize().X);
        Root.Size = new Vector2(width, height);
        Root.Position = new Vector2(size.X - 16 - width, bottom - height);
    }
}
