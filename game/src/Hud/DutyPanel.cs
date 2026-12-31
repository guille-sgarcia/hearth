using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using Hearth.Hud.Cloth;
using static Hearth.Hud.Cloth.Kit;
using static Hearth.Hud.LifePanel;

namespace Hearth.Hud;

/// <summary>
/// The workplace board (hud.ts paintDuty): what the place needs, who is there, and how you attend —
/// follow the shift, step in, let them work alone, or watch — plus the shift's choices and Skip.
/// ‹ and › page through the workplaces. It is there while the player is at a workplace, or once More asks for it. It folds to its head by itself when nothing there waits for the player:
/// it stands open while the shift at their own place still wants doing, or once they open it.
/// </summary>
public sealed class DutyPanel
{
    static readonly (string Id, string Label, string Hint)[] Modes =
    {
        ("follow", "Follow", "Follow the shift"),
        ("assign", "Step in", "Assign an objective and step in"),
        ("alone", "Alone", "Let them work alone"),
        ("watch", "Watch", "Watch"),
    };

    readonly GameHud hud;
    public LinenSheet Root { get; }
    readonly Label title, demand, who, status;
    public WovenLabel Sign { get; } = new("", Kit.Town) { Icon = "briefcase", Visible = false, High = 46 };
    readonly HFlowContainer modes, choices;
    readonly ScrollContainer caseScroll;
    readonly WovenLabel skip;
    readonly MiniButton fold;
    readonly VBoxContainer body;
    readonly PanelFold standing = new();
    string? pick;
    string here = "";
    string shown = "";
    string stamp = "";
    HudState? last;
    /// <summary>The lines of the board as they stand, by what they are.</summary>
    System.Collections.Generic.Dictionary<string, Control> lines = new();

    public DutyPanel(GameHud hud)
    {
        this.hud = hud;
        Sign.Pressed += () =>
        {
            standing.Say(true);
            if (last != null) Paint(last);
            hud.LayoutFixed();
            Cloth.Nav.Into(Root);
        };
        Root = new LinenSheet { Name = "Duty" };
        Root.Visible = false;
        var column = Column(8);
        Root.AddChild(column);
        var nav = Row(6);
        nav.AddChild(Nav("caret-left", -1, "Previous workplace"));
        title = Words("", 24, 740, Ink);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        nav.AddChild(title);
        nav.AddChild(Nav("caret-right", 1, "Next workplace"));
        fold = new MiniButton("minus", Ink) { Tip = "Fold or open the workplace" };
        fold.Pressed += () => { standing.Say(!body!.Visible); if (body.Visible) asked = false; if (last != null) Paint(last); hud.LayoutFixed(); };
        nav.AddChild(fold);
        column.AddChild(nav);
        body = Column(8);
        column.AddChild(body);
        column = body;
        demand = Words("", 19, 620, Ink, most: 430, wrap: true);
        who = Words("", 18, 560, Soft, most: 430, wrap: true);
        status = Words("", 18, 560, Soft, most: 430, wrap: true);
        column.AddChild(demand);
        column.AddChild(who);
        column.AddChild(status);
        modes = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        modes.AddThemeConstantOverride("h_separation", 6);
        modes.AddThemeConstantOverride("v_separation", 6);
        foreach (var mode in Modes)
        {
            var id = mode.Id;
            var button = Button(mode.Label, "", () => Order(new DutyOrder("attend", shown, Attendance: id)));
            button.Tip = mode.Hint;
            button.SetMeta("mode", id);
            modes.AddChild(button);
        }
        column.AddChild(modes);
        choices = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        choices.AddThemeConstantOverride("h_separation", 6);
        choices.AddThemeConstantOverride("v_separation", 6);
        column.AddChild(choices);
        caseScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 190), Visible = false };
        column.AddChild(caseScroll);
        skip = Button("Skip", "skip-forward", () => Order(new DutyOrder("skip", shown)));
        skip.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        column.AddChild(skip);
    }

    MiniButton Nav(string glyph, int step, string tip)
    {
        var button = new MiniButton(glyph, Ink) { Tip = tip };
        button.Pressed += () => Page(step);
        return button;
    }

    void Order(DutyOrder order)
    {
        if (order.WorkplaceId.Length == 0) return;
        hud.Post(new HudCommand.Duty(order));
    }

    void Page(int step)
    {
        if (last == null || last.Duties.Count == 0) return;
        var ids = last.Duties.Select((d) => d.WorkplaceId).ToList();
        var index = System.Math.Max(0, ids.IndexOf(shown));
        pick = ids[(index + step + ids.Count) % ids.Count];
        standing.Say(true);
        stamp = "";
        Paint(last);
    }

    /// <summary>hud.ts shownDutyId: the place you work or stand in, the one you paged to, or the first.</summary>
    string? ShownId(HudState s)
    {
        if (s.DutyHere != here)
        {
            here = s.DutyHere;
            if (here.Length > 0) pick = here;
        }
        if (pick != null && s.Duties.Any((d) => d.WorkplaceId == pick)) return pick;
        return here.Length > 0 ? here : s.Duties.FirstOrDefault()?.WorkplaceId;
    }

    /// <summary>Asked for from More, wherever the player is.</summary>
    bool asked;

    public bool Expanded => Root.IsVisibleInTree() && body.Visible;
    public void Fold()
    {
        asked = false;
        standing.Say(false);
        if (last != null) Paint(last);
        hud.LayoutFixed();
    }

    public void Toggle()
    {
        asked = !asked;
        standing.Say(asked);
        stamp = "";
        if (last != null) Paint(last);
        hud.LayoutFixed();
    }

    public void Paint(HudState s)
    {
        last = s;
        var id = s.DutyHere.Length > 0 || asked ? ShownId(s) : null;
        var view = id != null ? s.Duties.FirstOrDefault((d) => d.WorkplaceId == id) : null;
        if (view == null)
        {
            stamp = "";
            shown = "";
            Sign.Visible = false;
            Show(Root, false);
            return;
        }
        // (A line that is being pressed stays under the hand until it is let go: the next look has the news.)
        if (stamp.Length > 0 && view.WorkplaceId == shown && lines.Values.Any((line) => line is BaseButton button && button.GetDrawMode() == BaseButton.DrawMode.Pressed)) return;
        var next = string.Join("|", view.WorkplaceId, view.Demand, view.Attendance, view.RoutineDone, view.Choice ?? "", view.Running, view.Open,
            string.Join(",", view.Faces.Select((f) => f.Name)), view.Laid ?? "", string.Join(",", view.Choices.Select((c) => view.WorkplaceId == Station.Id ? c.Id + c.Label + c.Detail : c.Id)));
        shown = view.WorkplaceId;
        // (There and only looking on: how to join in is on the card, whether or not the morning's round is done.)
        var need = view.WorkplaceId == s.DutyHere && view.Open && (!view.RoutineDone || view.Attendance == "watch");
        var open = standing.Open(need, view.WorkplaceId == s.DutyHere && view.Open ? view.Waiting : System.Array.Empty<string>());
        if (open != body.Visible || stamp == "")
        {
            body.Visible = open;
            fold.Icon = open ? "minus" : "plus";
        }
        Sign.Text = view.Name;
        Sign.Visible = !open;
        Show(Root, open, new Vector2(0, 12));
        if (next == stamp) return;
        stamp = next;
        title.Text = view.Name;
        demand.Text = view.Demand;
        who.Text = string.Join(" · ", view.Faces.Select((f) => $"{f.Name}, {f.Role}"));
        who.Visible = view.Faces.Count > 0;
        var stance = view.Attendance switch
        {
            "alone" => "running without you",
            "watch" => "you are watching",
            "assign" => "you stepped in",
            _ => "you are on the shift",
        };
        status.Text = string.Join(" · ", view.Open ? "Open" : "Closed", stance, view.RoutineDone ? $"{view.Routine} is done" : view.Routine);
        foreach (var button in modes.GetChildren().OfType<WovenLabel>())
        {
            button.On = button.GetMeta("mode").AsString() == view.Attendance;
        }
        bool scrolling = shown == Station.Id && view.Choices.Count > 4;
        if (scrolling != caseScroll.Visible)
        {
            choices.Reparent(scrolling ? caseScroll : body, false);
            if (!scrolling) body.MoveChild(choices, caseScroll.GetIndex());
            choices.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            caseScroll.Visible = scrolling;
        }
        // Only what has changed is made anew. A button that is still there is the same button, with the focus it had.
        var kept = new System.Collections.Generic.Dictionary<string, Control>();
        void Line(string key, System.Func<Control> make)
        {
            if (kept.ContainsKey(key)) return;
            if (!lines.Remove(key, out var line)) choices.AddChild(line = make());
            if (line.GetIndex() != kept.Count) choices.MoveChild(line, kept.Count);
            kept[key] = line;
        }
        string? group = null;
        foreach (var choice in view.Choices)
        {
            if (choice.Group != group)
            {
                group = choice.Group;
                Line($"group|{group}", () => Words(group ?? "Ordinary duties", 19, 640, Ink, most: 398, wrap: true));
            }
            if (choice.NoteOnly || choice.Detail != null)
                Line($"words|{choice.Id}|{(choice.NoteOnly ? choice.Label : choice.Detail)}", () => Words(choice.NoteOnly ? choice.Label : choice.Detail!, 17, 540, Ink, most: 398, wrap: true));
            if (choice.NoteOnly) continue;
            var choiceId = choice.Id;
            Line($"button|{choiceId}", () => Button(choice.Label, "", () => Order(new DutyOrder("choose", shown, ChoiceId: choiceId))));
            var button = (WovenLabel)kept[$"button|{choiceId}"];
            if (button.Text != choice.Label) button.Text = choice.Label;
            button.On = view.Choice == choice.Id;
        }
        foreach (var gone in lines.Values) { choices.RemoveChild(gone); gone.QueueFree(); }
        lines = kept;
        choices.Visible = view.Choices.Count > 0;
        skip.Visible = !view.RoutineDone;
        skip.Text = $"Skip {view.Routine.ToLowerInvariant()}";
    }

    Vector2? previous;
    Vector2 previousSize;
    string previousText = "";
    public void Follow()
    {
        if (!Sign.Visible || Workplaces.WorkSiteById(shown) is not { } site) return;
        var size = hud.FrameSize;
        var spot = hud.Project?.Invoke(new Vector3((float)site.FocusX, 2, (float)site.FocusZ)) / hud.AppliedScale;
        if (previous == spot?.Round() && previousSize == size && previousText == Sign.Text) return;
        (previous, previousSize, previousText) = (spot?.Round(), size, Sign.Text);
        Sign.Size = Sign.GetCombinedMinimumSize();
        var at = spot is { } p ? p - new Vector2(Sign.Size.X / 2, 58) : new Vector2(34, 24);
        at = at.Clamp(new Vector2(34, 24), size - Sign.Size - new Vector2(34, 220));
        if (Sign.Position.DistanceSquaredTo(at) > .25f) Sign.Position = at;
    }

    public void Layout(Vector2 size, float shelf)
    {
        var width = Mathf.Min(body.Visible ? 510 : 365, size.X - 32);
        Root.Size = new Vector2(width, 0);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(34, size.Y - shelf - 12 - Root.Size.Y);
    }
}
