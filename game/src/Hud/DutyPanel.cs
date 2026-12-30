using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// The workplace board (hud.ts paintDuty), built from The Thread's kit (<see cref="LinenSheet"/>):
/// what the place needs, who is there, how you attend (Follow, Step in, Alone, Watch), shift choices,
/// and Skip. Shows while at a workplace or opened from More -> Workplaces.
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
    readonly HFlowContainer modes, choices;
    readonly Dictionary<string, WovenLabel> modeButtons = new();
    readonly WovenLabel skip;
    readonly MiniButton fold;
    readonly VBoxContainer body;

    bool? opened;
    bool needed;
    bool asked;
    string? pick;
    string here = "";
    string shown = "";
    string stamp = "";
    HudState? last;

    public DutyPanel(GameHud hud)
    {
        this.hud = hud;
        Root = new LinenSheet(24) { Name = "Duty", Visible = false };
        var column = Kit.Column(10);
        Root.AddChild(column);

        var nav = Kit.Row(6);
        var prev = new MiniButton("caret-left", Kit.Ink) { Tip = "Previous workplace" };
        prev.Pressed += () => Page(-1);
        nav.AddChild(prev);

        title = Kit.Words("", 22, 740, Kit.Ink);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        nav.AddChild(title);

        var next = new MiniButton("caret-right", Kit.Ink) { Tip = "Next workplace" };
        next.Pressed += () => Page(1);
        nav.AddChild(next);

        fold = new MiniButton("minus", Kit.Ink) { Tip = "Fold or open the workplace" };
        fold.Pressed += () =>
        {
            opened = !body!.Visible;
            if (opened == false) asked = false;
            if (last != null) Paint(last);
            hud.LayoutFixed();
        };
        nav.AddChild(fold);
        column.AddChild(nav);

        body = Kit.Column(10);
        column.AddChild(body);

        demand = Kit.Words("", 19, 600, Kit.Ink, wrap: true, most: 380);
        who = Kit.Words("", 18, 540, Kit.Soft, wrap: true, most: 380);
        status = Kit.Words("", 18, 560, Kit.Soft, wrap: true, most: 380);
        body.AddChild(demand);
        body.AddChild(who);
        body.AddChild(status);

        modes = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        modes.AddThemeConstantOverride("h_separation", 8);
        modes.AddThemeConstantOverride("v_separation", 8);
        foreach (var mode in Modes)
        {
            var id = mode.Id;
            var btn = new WovenLabel(mode.Label, Kit.Undyed, 19, 640) { Name = mode.Label, High = 44, Pad = 14, Tip = mode.Hint };
            btn.Pressed += () => Order(new DutyOrder("attend", shown, Attendance: id));
            modeButtons[id] = btn;
            modes.AddChild(btn);
        }
        body.AddChild(modes);

        choices = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        choices.AddThemeConstantOverride("h_separation", 8);
        choices.AddThemeConstantOverride("v_separation", 8);
        body.AddChild(choices);

        skip = new WovenLabel("Skip", Kit.Undyed, 19, 640) { High = 44, Pad = 16, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        skip.Pressed += () => Order(new DutyOrder("skip", shown));
        body.AddChild(skip);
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
        opened = true;
        stamp = "";
        Paint(last);
    }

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

    public void Toggle()
    {
        asked = !asked;
        opened = asked;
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
            Kit.Show(Root, false);
            return;
        }
        var next = string.Join("|", view.WorkplaceId, view.Demand, view.Attendance, view.RoutineDone, view.Choice ?? "", view.Running, view.Open,
            string.Join(",", view.Faces.Select((f) => f.Name)), view.Laid ?? "", string.Join(",", view.Choices.Select((c) => c.Id)));
        shown = view.WorkplaceId;
        var need = view.WorkplaceId == s.DutyHere && view.Open && (!view.RoutineDone || view.Attendance == "watch");
        if (need && !needed) opened = null;
        needed = need;
        var open = opened ?? need;
        if (open != body.Visible || stamp == "")
        {
            body.Visible = open;
            fold.Icon = open ? "minus" : "plus";
        }
        if (!Kit.Shown(Root)) Kit.Show(Root, true);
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
        foreach (var (modeId, btn) in modeButtons) btn.On = modeId == view.Attendance;

        HudParts.Clear(choices);
        foreach (var choice in view.Choices)
        {
            var choiceId = choice.Id;
            var btn = new WovenLabel(choice.Label, Kit.Undyed, 19, 640) { Name = choice.Label, High = 44, Pad = 14, On = view.Choice == choice.Id };
            btn.Pressed += () => Order(new DutyOrder("choose", shown, ChoiceId: choiceId));
            choices.AddChild(btn);
        }
        choices.Visible = view.Choices.Count > 0;
        skip.Visible = !view.RoutineDone;
        skip.Text = $"Skip {view.Routine.ToLowerInvariant()}";
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    public void Place(Vector2 frame, float bottom)
    {
        var width = Mathf.Min(body.Visible ? 430 : 300, frame.X - 68);
        Root.Size = new Vector2(width, 0);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(34, bottom - Root.Size.Y).Round();
    }
}
