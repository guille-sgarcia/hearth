using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Homes on the lane (<see cref="GlassPanel"/>): switch to any household on the street with each
/// resident's rendered portrait and name beside the address, or open "Move house or buy a plot"
/// (<see cref="HudCommand.Homes"/>).
/// </summary>
public sealed class HomesSheet
{
    const float Width = 460;
    readonly GameHud hud;
    public GlassPanel Root { get; }
    string key = "";

    public HomesSheet(GameHud hud)
    {
        this.hud = hud;
        Root = new GlassPanel("Homes", Width) { Name = "HomesMenu", Visible = false };
        Root.Closed += () => Toggle(false);

        var move = new Pill("Move house or buy a plot", Kit.Green, 19, 700)
        {
            Name = "MoveHouse",
            Icon = "house-line",
            High = 46,
            Tip = "See every house and empty plot on Cinder Lane",
        };
        move.Pressed += () => { Toggle(false); hud.Post(new HudCommand.Homes()); };
        Root.Foot.AddChild(move);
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
        using var kept = Nav.Keep(Root);
        HudParts.Clear(Root.Body);
        Root.Body.AddChild(Kit.Words("Play a household", 19, 640, Kit.Soft));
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
                    portraits.AddChild(new HeadRound(40).Of(r.Id, r.Name, wool).Plain());
                }
                face.AddChild(portraits);
            }
            else face.AddChild(Kit.Icon("house-line", 24, Kit.IconInk));

            var words = Kit.Column(2);
            words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            var top = Kit.Row(8);
            var houseName = Kit.Words(home.Name, 20, 720, Kit.Ink);
            houseName.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(houseName);
            if (home.Played) top.AddChild(Kit.Words("Playing", 18, 700, Kit.Ink));
            words.AddChild(top);

            if (residents.Count > 0)
            {
                var names = string.Join(", ", residents.Select((r) => r.Name));
                words.AddChild(Kit.Words(names, 18, 540, home.Played ? Kit.Ink : Kit.Soft, wrap: true, most: 240));
            }
            face.AddChild(words);

            var card = new GlassCard(face, () =>
            {
                Toggle(false);
                if (!home.Played) hud.Post(new HudCommand.SwitchHome(id));
            }, home.Played ? "You play this household" : $"Play {home.Name}")
            {
                Name = home.Name,
                On = home.Played,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            Root.Body.AddChild(card);
        }
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    public void ClickedAt(Vector2 at)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(at) && !hud.HomesButton.GetGlobalRect().HasPoint(at)) Toggle(false);
    }

    public void Place(Vector2 frame, float bottom)
    {
        Root.Fit(new Vector2(frame.X - 22, bottom), Mathf.Max(260, hud.PanelRoom));
    }
}
