using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Homes on the lane (<see cref="LinenSheet"/>): switch to any household on the street with each
/// resident's rendered portrait and name beside the address, or open "Move house or buy a plot"
/// (<see cref="HudCommand.Homes"/>).
/// </summary>
public sealed class HomesSheet
{
    const float Width = 460;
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
        var next = string.Join("|", s.Homes.Select((h) => $"{h.Id}:{h.Name}:{h.Played}:{string.Join(",", (h.Residents ?? new()).Select((r) => r.Id))}"));
        if (next == key) return;
        key = next;
        HudParts.Clear(list);
        list.AddChild(Kit.Words("Play a household", 19, 640, Kit.Soft));
        foreach (var home in s.Homes)
        {
            var id = home.Id;
            var residents = home.Residents ?? new();
            var face = Kit.Row(12);
            if (residents.Count > 0)
            {
                var portraits = Kit.Row(4);
                portraits.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                foreach (var r in residents.Take(3))
                {
                    var wool = s.People.TryGetValue(r.Id, out var p) ? p.Wool : "";
                    portraits.AddChild(new Hoop(40).Of(r.Id, r.Name, wool).Plain());
                }
                face.AddChild(portraits);
            }
            else face.AddChild(Kit.Icon("house-line", 24, Kit.Ink));

            var words = Kit.Column(2);
            words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            var top = Kit.Row(8);
            var houseName = Kit.Words(home.Name, 20, 720, Kit.Ink);
            houseName.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(houseName);
            if (home.Played) top.AddChild(Kit.Words("Playing", 18, 700, Kit.Plus));
            words.AddChild(top);

            if (residents.Count > 0)
            {
                var names = string.Join(", ", residents.Select((r) => r.Name));
                words.AddChild(Kit.Words(names, 18, 540, Kit.Soft, wrap: true, most: 260));
            }
            face.AddChild(words);

            var card = new ClothCard(face, () =>
            {
                Toggle(false);
                if (!home.Played) hud.Post(new HudCommand.SwitchHome(id));
            }, home.Played ? "You play this household" : $"Play {home.Name}")
            {
                Name = home.Name,
                On = home.Played,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            list.AddChild(card);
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
        var scrollH = Mathf.Min(list.GetCombinedMinimumSize().Y + 8, Mathf.Clamp(most - around, 110, 440));
        scroll.CustomMinimumSize = new Vector2(width - 52, scrollH);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(frame.X - 34 - Root.Size.X, bottom - Root.Size.Y).Round();
    }
}
