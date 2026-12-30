using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Make-over and dress entry points (<see cref="LinenSheet"/>): every member of the played household
/// with their portrait hoop, "Make over" (opens the person creator on them) and "Change into" outfit
/// pills for every occasion (<see cref="LookSlots.OCCASIONS"/>).
/// </summary>
public sealed class WardrobeSheet
{
    const float Width = 480;
    readonly GameHud hud;
    public LinenSheet Root { get; }
    readonly VBoxContainer list;
    readonly ScrollContainer scroll;
    string key = "";

    public WardrobeSheet(GameHud hud)
    {
        this.hud = hud;
        Root = new LinenSheet(26) { Name = "Wardrobe", Visible = false };
        var column = Kit.Column(10);
        Root.AddChild(column);

        var head = Kit.Row(10);
        head.AddChild(Kit.Icon("t-shirt", 24, Kit.Ink));
        var title = Kit.Words("Dress and make over", 27, 760, Kit.Ink);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var close = new MiniButton("x", Kit.Ink) { Name = "Close", Tip = "Close" };
        close.Pressed += () => Toggle(false);
        head.AddChild(close);
        column.AddChild(head);
        column.AddChild(LinenSheet.Divider());

        list = Kit.Column(14);
        scroll = Fields.Scroll(list, 260);
        column.AddChild(scroll);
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
        var next = string.Join("|", s.Members.Select((m) => $"{m.Id}:{m.Name}:{m.Occasion}"));
        if (next == key) return;
        key = next;
        HudParts.Clear(list);

        foreach (var member in s.Members)
        {
            var id = member.Id;
            var wool = s.People.TryGetValue(id, out var p) ? p.Wool : "";
            var section = Kit.Column(8);

            var top = Kit.Row(12);
            var hoop = new Hoop(52).Of(id, member.Name, wool).Plain();
            top.AddChild(hoop);
            var info = Kit.Column(2);
            info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            info.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            info.AddChild(Kit.Words(member.Name, 21, 740, Kit.Ink));
            if (member.Occasion != null)
                info.AddChild(Kit.Words($"Wearing {HudCapture.OccasionLabel(member.Occasion).ToLowerInvariant()}", 18, 540, Kit.Soft));
            top.AddChild(info);

            var makeOver = new WovenLabel("Make over", Kit.Butter, 19, 680)
            {
                Icon = "palette",
                High = 44,
                Pad = 14,
                Tip = $"Change how {member.Name} looks",
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            makeOver.Pressed += () => { Toggle(false); hud.Post(new HudCommand.MakeOver(id)); };
            top.AddChild(makeOver);
            section.AddChild(top);

            var outfits = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            outfits.AddThemeConstantOverride("h_separation", 8);
            outfits.AddThemeConstantOverride("v_separation", 8);
            foreach (var occasion in LookSlots.OCCASIONS)
            {
                var o = occasion;
                var pill = new WovenLabel(HudCapture.OccasionLabel(o), Kit.Undyed, 18, 640)
                {
                    High = 44,
                    Pad = 14,
                    On = member.Occasion == o,
                    Tip = $"Change {member.Name} into {HudCapture.OccasionLabel(o).ToLowerInvariant()}",
                };
                pill.Pressed += () => hud.Post(new HudCommand.Dress(id, o));
                outfits.AddChild(pill);
            }
            section.AddChild(outfits);
            list.AddChild(section);
        }
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    public void ClickedAt(Vector2 at)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(at)) Toggle(false);
    }

    public void Place(Vector2 frame, float bottom)
    {
        var width = Mathf.Min(Width, frame.X - 68);
        var most = bottom - 24;
        scroll.CustomMinimumSize = Vector2.Zero;
        Root.Size = new Vector2(width, 0);
        var around = Root.GetCombinedMinimumSize().Y;
        var scrollH = Mathf.Min(list.GetCombinedMinimumSize().Y + 8, Mathf.Clamp(most - around, 120, 520));
        scroll.CustomMinimumSize = new Vector2(width - 52, scrollH);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(frame.X - 34 - Root.Size.X, bottom - Root.Size.Y).Round();
    }
}
