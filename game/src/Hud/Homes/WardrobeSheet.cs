using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Make-over and dress sheet (<see cref="LinenSheet"/>): explicit person tabs at the top (so you never
/// dress the wrong household member), a large rendered portrait hoop showing the chosen person and what
/// they are wearing, one-click outfit buttons that dress them live on screen, and "Make over".
/// </summary>
public sealed class WardrobeSheet
{
    const float Width = 500;
    readonly GameHud hud;
    public LinenSheet Root { get; }
    readonly HFlowContainer tabs;
    readonly ScrollContainer stageScroll;
    readonly VBoxContainer stage;
    string? pickedId;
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

        tabs = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        tabs.AddThemeConstantOverride("h_separation", 8);
        tabs.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(tabs);

        stage = Kit.Column(12);
        stageScroll = Fields.Scroll(stage, 160);
        stageScroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        column.AddChild(stageScroll);
    }

    public bool Open => Kit.Shown(Root);

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            key = "";
            if (hud.State != null)
            {
                pickedId = hud.State.AgentId;
                Paint(hud.State, force: true);
            }
            hud.LayoutFixed();
        }
        Kit.Show(Root, open);
        if (open) Nav.Into(Root);
    }

    public void Paint(HudState s, bool force = false)
    {
        if (!force && !Open) return;
        if (s.Members.Count == 0) return;
        var chosen = s.Members.FirstOrDefault((m) => m.Id == pickedId)
            ?? s.Members.FirstOrDefault((m) => m.Id == s.AgentId)
            ?? s.Members[0];
        pickedId = chosen.Id;

        var next = $"{chosen.Id}|{string.Join(",", s.Members.Select((m) => $"{m.Id}:{m.Name}:{m.Occasion}"))}";
        if (next == key) return;
        key = next;

        HudParts.Clear(tabs);
        tabs.Visible = s.Members.Count > 1;
        if (s.Members.Count > 1)
        {
            foreach (var member in s.Members)
            {
                var mid = member.Id;
                var wool = s.People.TryGetValue(mid, out var mp) ? mp.Wool : "";
                var tab = new WovenLabel(member.Name, mid == chosen.Id ? Kit.Plum : Kit.Undyed, 19, 660)
                {
                    High = 44,
                    Pad = 12,
                    Tip = $"Choose {member.Name}",
                };
                tab.Add(new Hoop(28).Of(mid, member.Name, wool).Plain(), first: true);
                tab.Pressed += () => { pickedId = mid; key = ""; Paint(s, force: true); };
                tabs.AddChild(tab);
            }
        }

        HudParts.Clear(stage);
        var id = chosen.Id;
        var chosenWool = s.People.TryGetValue(id, out var cp) ? cp.Wool : "";

        // Hero preview card: large rendered portrait + current outfit + live dressing note
        var hero = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var box = new StyleBoxFlat
        {
            BgColor = Kit.BarPaper, BorderColor = new Color(Kit.Seam, 0.85f),
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 14, ContentMarginBottom = 14,
            AntiAliasingSize = 0.7f,
        };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(5);
        hero.AddThemeStyleboxOverride("panel", box);

        var heroRow = Kit.Row(16);
        heroRow.AddChild(new Hoop(104).Of(id, chosen.Name, chosenWool).Plain());
        var info = Kit.Column(4);
        info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        info.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        info.AddChild(Kit.Words(chosen.Name, 24, 760, Kit.Ink));
        var wearing = chosen.Occasion != null ? HudCapture.OccasionLabel(chosen.Occasion) : "Everyday";
        info.AddChild(Kit.Words($"Wearing {wearing.ToLowerInvariant()}", 19, 640, Kit.Plus));
        info.AddChild(Kit.Words("Picking an outfit dresses them right away in the room.", 18, 540, Kit.Soft, wrap: true, most: 260));
        heroRow.AddChild(info);
        hero.AddChild(heroRow);
        stage.AddChild(hero);

        stage.AddChild(Kit.Words($"Outfits for {chosen.Name}", 20, 720, Kit.Ink));
        var outfits = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        outfits.AddThemeConstantOverride("h_separation", 8);
        outfits.AddThemeConstantOverride("v_separation", 8);
        foreach (var occasion in LookSlots.OCCASIONS)
        {
            var o = occasion;
            var label = HudCapture.OccasionLabel(o);
            var pill = new WovenLabel(label, Kit.Undyed, 19, 660)
            {
                High = 44,
                Pad = 16,
                On = chosen.Occasion == o,
                Tip = $"Dress {chosen.Name} in {label.ToLowerInvariant()}",
            };
            pill.Pressed += () => hud.Post(new HudCommand.Dress(id, o));
            outfits.AddChild(pill);
        }
        stage.AddChild(outfits);

        stage.AddChild(LinenSheet.Divider());
        var makeOver = new WovenLabel($"Make over {chosen.Name}", Kit.Butter, 20, 700)
        {
            Icon = "palette",
            High = 46,
            Tip = $"Change {chosen.Name}'s face, hair and clothes in the creator",
        };
        makeOver.Pressed += () => { Toggle(false); hud.Post(new HudCommand.MakeOver(id)); };
        stage.AddChild(makeOver);

        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    public void ClickedAt(Vector2 at)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(at)) Toggle(false);
    }

    public void Place(Vector2 frame, float bottom)
    {
        var width = Mathf.Min(Width, frame.X - 68);
        var maxH = Mathf.Max(220, bottom - 24);
        stageScroll.CustomMinimumSize = Vector2.Zero;
        Root.Size = new Vector2(width, 0);
        var chromeH = Root.GetCombinedMinimumSize().Y;
        var contentH = stage.GetCombinedMinimumSize().Y + 8;
        var scrollH = Mathf.Clamp(contentH, 100, Mathf.Max(100, maxH - chromeH));
        stageScroll.CustomMinimumSize = new Vector2(width - 52, scrollH);
        Root.Size = new Vector2(width, Mathf.Min(maxH, Root.GetCombinedMinimumSize().Y));
        Root.Position = new Vector2(frame.X - 34 - Root.Size.X, Mathf.Max(24, bottom - Root.Size.Y)).Round();
    }
}
