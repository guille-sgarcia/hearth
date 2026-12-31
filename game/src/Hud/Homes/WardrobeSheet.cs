using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Make-over and dress panel (<see cref="GlassPanel"/>): explicit person tabs at the top (so you never
/// dress the wrong household member), a large rendered portrait hoop showing the chosen person and what
/// they are wearing, one-click outfit buttons that dress them live on screen, and "Make over".
/// </summary>
public sealed class WardrobeSheet
{
    readonly GameHud hud;
    public GlassPanel Root { get; }
    readonly HFlowContainer tabs;
    readonly VBoxContainer stage;
    string? pickedId;
    string key = "";

    public WardrobeSheet(GameHud hud)
    {
        this.hud = hud;
        Root = new GlassPanel("Dress and make over") { Name = "Wardrobe" };
        Kit.Show(Root, false);
        Root.Closed += () => Toggle(false);

        tabs = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        tabs.AddThemeConstantOverride("h_separation", 8);
        tabs.AddThemeConstantOverride("v_separation", 8);
        Root.Top.AddChild(tabs);

        stage = Root.Body;
        Root.Body.MinimumSizeChanged += Fit;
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

        using var kept = Nav.Keep(Root);
        HudParts.Clear(tabs);
        Root.Top.Visible = s.Members.Count > 1;
        if (s.Members.Count > 1)
        {
            foreach (var member in s.Members)
            {
                var mid = member.Id;
                var wool = s.People.TryGetValue(mid, out var mp) ? mp.Wool : "";
                var tab = new Pill(member.Name, mid == chosen.Id ? Kit.Green : Kit.Clear, 19, 660)
                {
                    High = 44,
                    Pad = 12,
                    Tip = $"Choose {member.Name}",
                };
                tab.Add(new HeadRound(28).Of(mid, member.Name, wool).Plain(), first: true);
                tab.Pressed += () => { pickedId = mid; key = ""; Paint(s, force: true); };
                tabs.AddChild(tab);
            }
        }

        HudParts.Clear(stage);
        var id = chosen.Id;
        var chosenWool = s.People.TryGetValue(id, out var cp) ? cp.Wool : "";

        // Hero preview card: large rendered portrait + current outfit + live dressing note
        var hero = new GlassSheet(14) { Glaze = Glaze.Card, MouseFilter = Control.MouseFilterEnum.Ignore };
        var heroRow = Kit.Row(16);
        heroRow.AddChild(new HeadRound(104).Of(id, chosen.Name, chosenWool).Plain());
        var info = Kit.Column(4);
        info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        info.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        info.AddChild(Kit.Words(chosen.Name, 24, 740, Kit.Ink));
        var wearing = chosen.Occasion != null ? HudCapture.OccasionLabel(chosen.Occasion) : "Everyday";
        info.AddChild(Kit.Words(KitRules.Wearing(wearing), 19, 640, Kit.Plus));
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
            var pill = new Pill(label, Kit.Clear, 19, 660)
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

        HudParts.Clear(Root.Foot);
        var makeOver = new Pill($"Make over {chosen.Name}", Kit.Green, 20, 700)
        {
            Icon = "palette",
            High = 48,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            Tip = $"Change {chosen.Name}'s face, hair and clothes in the creator",
        };
        makeOver.Pressed += () => { Toggle(false); hud.Post(new HudCommand.MakeOver(id)); };
        Root.Foot.AddChild(makeOver);
        Fit();
    }

    public void ClickedAt(Vector2 at)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(at)) Toggle(false);
    }

    void Fit() { if (Root.IsInsideTree()) Root.Fit(hud.PanelCorner, hud.PanelRoom); }

    public void Place(Vector2 frame, float bottom) => Fit();
}
