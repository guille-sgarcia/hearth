using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Homes on the lane (<see cref="LinenSheet"/>): switch to any household on the street, or open
/// "Move house or buy a plot" (<see cref="HudCommand.Homes"/>). Replaces the old Homes popup.
/// </summary>
public sealed class HomesSheet
{
    const float Width = 380;
    readonly GameHud hud;
    public LinenSheet Root { get; }
    readonly VBoxContainer list;
    readonly ScrollContainer scroll;
    string key = "";

    public HomesSheet(GameHud hud)
    {
        this.hud = hud;
        Root = new LinenSheet(26) { Name = "HomesMenu", Visible = false };
        var column = Kit.Column(10);
        Root.AddChild(column);

        var head = Kit.Row(10);
        head.AddChild(Kit.Icon("house-line", 24, Kit.Ink));
        var title = Kit.Words("Homes", 27, 760, Kit.Ink);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var close = new MiniButton("x", Kit.Ink) { Name = "Close", Tip = "Close" };
        close.Pressed += () => Toggle(false);
        head.AddChild(close);
        column.AddChild(head);
        column.AddChild(LinenSheet.Divider());

        list = Kit.Column(8);
        scroll = Fields.Scroll(list, 180);
        column.AddChild(scroll);

        column.AddChild(LinenSheet.Divider());
        var move = new WovenLabel("Move house or buy a plot", Kit.Butter, 19, 700)
        {
            Name = "MoveHouse",
            Icon = "house-line",
            High = 46,
            Tip = "See every house and empty plot on Cinder Lane",
        };
        move.Pressed += () => { Toggle(false); hud.Post(new HudCommand.Homes()); };
        column.AddChild(move);
    }

    public bool Open => Kit.Shown(Root);

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            key = "";
            if (hud.State != null) Paint(hud.State, force: true);
            hud.LayoutFixed();
        }
        Kit.Show(Root, open);
        if (open) Nav.Into(Root);
    }

    public void Paint(HudState s, bool force = false)
    {
        if (!force && !Open) return;
        var next = string.Join("|", s.Homes.Select((h) => $"{h.Id}:{h.Name}:{h.Played}"));
        if (next == key) return;
        key = next;
        HudParts.Clear(list);
        list.AddChild(Kit.Words("Play a household", 19, 640, Kit.Soft));
        foreach (var home in s.Homes)
        {
            var id = home.Id;
            var btn = new WovenLabel(home.Name, Kit.Undyed, 20, 660)
            {
                Icon = "house-line",
                High = 46,
                On = home.Played,
                Note = home.Played ? "Playing" : "",
                Tip = home.Played ? "You play this household" : $"Play {home.Name}",
            };
            btn.Pressed += () =>
            {
                Toggle(false);
                if (!home.Played) hud.Post(new HudCommand.SwitchHome(id));
            };
            list.AddChild(btn);
        }
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    public void ClickedAt(Vector2 at)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(at) && !hud.HomesButton.GetGlobalRect().HasPoint(at)) Toggle(false);
    }

    public void Place(Vector2 frame, float bottom)
    {
        var width = Mathf.Min(Width, frame.X - 68);
        var most = bottom - 24;
        scroll.CustomMinimumSize = Vector2.Zero;
        Root.Size = new Vector2(width, 0);
        var around = Root.GetCombinedMinimumSize().Y;
        var scrollH = Mathf.Min(list.GetCombinedMinimumSize().Y + 8, Mathf.Clamp(most - around, 90, 420));
        scroll.CustomMinimumSize = new Vector2(width - 52, scrollH);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(frame.X - 34 - Root.Size.X, bottom - Root.Size.Y).Round();
    }
}
