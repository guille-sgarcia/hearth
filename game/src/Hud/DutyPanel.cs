using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;
using static Hearth.Hud.Glass.Kit;
using static Hearth.Hud.LifePanel;

namespace Hearth.Hud;

/// <summary>
/// The workplace board (hud.ts paintDuty): a card with the place on its heading, how you attend (Follow, Step in, Alone, Watch), what the
/// place needs, who is there, the routine with its Skip, and the shift's choices at its foot. Shows while at a workplace or opened from
/// More -> Workplaces. Shut, a sign over the place opens it again.
/// </summary>
public sealed class DutyPanel
{
    internal static readonly (string Id, string Label, string Hint)[] Modes =
    {
        ("follow", "Follow", "Follow the shift"),
        ("assign", "Step in", "Assign an objective and step in"),
        ("alone", "Alone", "Let them work alone"),
        ("watch", "Watch", "Watch"),
    };

    /// <summary>As wide as the notices and questions are.</summary>
    const float Wide = 430;

    readonly GameHud hud;
    public GlassPanel Root { get; }
    public Pill Sign { get; } = new("", Kit.Clear) { Icon = "briefcase", Visible = false, High = 46 };
    readonly Label status, demand, who, routine;
    readonly HBoxContainer faces;
    readonly TextureRect mark;
    readonly HFlowContainer modes = Flow(8), choices = Flow(8);
    readonly Pill skip;

    bool? opened;
    bool needed;
    /// <summary>Asked for from More, wherever the player is.</summary>
    bool asked;
    string? pick;
    string here = "";
    string shown = "";
    string stamp = "";
    HudState? last;
    Vector2 foot;
    float most;

    public DutyPanel(GameHud hud)
    {
        this.hud = hud;
        Sign.Pressed += () =>
        {
            opened = true;
            if (last != null) Paint(last);
            hud.LayoutFixed();
            Glass.Nav.Into(Root);
        };
        Root = new GlassPanel("", Wide) { Name = "Duty", Visible = false };
        Root.Closed += Fold;

        var pages = Row(6);
        var (back, on) = (Turn("caret-left", -1, "Previous workplace"), Turn("caret-right", 1, "Next workplace"));
        status = Words("", 19, 560, Soft, wrap: true);
        status.HorizontalAlignment = HorizontalAlignment.Center;
        status.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        pages.AddChild(back);
        pages.AddChild(status);
        pages.AddChild(on);
        Glass.Nav.Along(back, on);
        Root.Top.AddChild(pages);
        foreach (var mode in Modes)
        {
            var id = mode.Id;
            var button = Button(mode.Label, "", () => Order(new DutyOrder("attend", shown, Attendance: id)));
            button.Tip = mode.Hint;
            button.SetMeta("mode", id);
            modes.AddChild(button);
        }
        Root.Top.AddChild(modes);

        demand = Words("", 20, 660, Ink, most: Root.Inner, wrap: true);
        Root.Body.AddChild(demand);
        faces = Row(10);
        faces.AddChild(Icon("users", 20, IconInk));
        who = Words("", 18, 560, Soft, wrap: true);
        who.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        faces.AddChild(who);
        Root.Body.AddChild(faces);
        var work = Row(10);
        work.AddChild(mark = Icon("clock", 20, IconInk));
        routine = Words("", 18, 560, Soft, wrap: true);
        routine.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        work.AddChild(routine);
        skip = Button("Skip", "skip-forward", () => Order(new DutyOrder("skip", shown)));
        work.AddChild(skip);
        Root.Body.AddChild(work);

        // (Its answers stay in sight while the rest scrolls.)
        Root.Foot.AddChild(choices);
        foreach (var part in new[] { Root.Top, Root.Body, Root.Foot }) part.MinimumSizeChanged += Fit;
    }

    MiniButton Turn(string glyph, int step, string tip)
    {
        var button = new MiniButton(glyph, IconInk) { Tip = tip };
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
        opened = true;
        stamp = "";
        Root.Rewind();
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

    public bool Expanded => Shown(Root) && Root.IsVisibleInTree();

    /// <summary>Puts it away; at the place itself the sign stays, and has the keyboard if the card had it.</summary>
    public void Fold()
    {
        var held = Root.IsInsideTree() ? Root.GetViewport().GuiGetFocusOwner() : null;
        var mine = held != null && Root.IsAncestorOf(held);
        asked = false;
        opened = false;
        if (last != null) Paint(last);
        hud.LayoutFixed();
        if (mine) Glass.Nav.Into(Sign);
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
            Sign.Visible = false;
            Show(Root, false);
            return;
        }
        var next = string.Join("|", view.WorkplaceId, view.Demand, view.Attendance, view.RoutineDone, view.Choice ?? "", view.Running, view.Open,
            string.Join(",", view.Faces.Select((f) => f.Name)), view.Laid ?? "", string.Join(",", view.Choices.Select((c) => c.Id + c.Label)));
        shown = view.WorkplaceId;
        var need = view.WorkplaceId == s.DutyHere && view.Open && (!view.RoutineDone || view.Attendance == "watch");
        if (need && !needed) opened = null;
        needed = need;
        var open = opened ?? need;
        Sign.Text = view.Name;
        Sign.Visible = !open;
        Show(Root, open, new Vector2(0, 12));
        if (next == stamp) return;
        stamp = next;

        Root.Title = view.Name;
        var stance = view.Attendance switch
        {
            "alone" => "running without you",
            "watch" => "you are watching",
            "assign" => "you stepped in",
            _ => "you are on the shift",
        };
        status.Text = $"{(view.Open ? "Open" : "Closed")} · {stance}";
        demand.Text = view.Demand;
        who.Text = string.Join(" · ", view.Faces.Select((f) => $"{f.Name}, {f.Role}"));
        faces.Visible = view.Faces.Count > 0;
        routine.Text = view.RoutineDone ? $"{view.Routine} is done" : view.Routine;
        mark.Texture = HudIcons.Get(view.RoutineDone ? "check-circle" : "clock");
        mark.SelfModulate = view.RoutineDone ? Plus : IconInk;
        skip.Visible = !view.RoutineDone;
        skip.Tip = $"Skip {view.Routine.ToLowerInvariant()}";
        foreach (var button in modes.GetChildren().OfType<Pill>()) button.On = button.GetMeta("mode").AsString() == view.Attendance;
        using (Glass.Nav.Keep(Root))
        {
            HudParts.Clear(choices);
            foreach (var choice in view.Choices)
            {
                var choiceId = choice.Id;
                var button = Button(choice.Label, "", () => Order(new DutyOrder("choose", shown, ChoiceId: choiceId)));
                button.On = view.Choice == choice.Id;
                choices.AddChild(button);
            }
        }
        Root.Foot.Visible = view.Choices.Count > 0;
        Callable.From(hud.LayoutFixed).CallDeferred();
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

    /// <summary>Its lower left corner goes there, and it is no higher than <paramref name="room"/>: then its middle scrolls.</summary>
    public void Place(Vector2 corner, float room)
    {
        (foot, most) = (corner, room);
        Fit();
    }

    void Fit()
    {
        if (most <= 0 || !Shown(Root)) return;
        Root.Fit(foot + new Vector2(Root.GetCombinedMinimumSize().X, 0), most);
    }
}
