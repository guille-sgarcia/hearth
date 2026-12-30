using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The needs of whoever is played, two and two, always in the same places. Pressing one sees to it, now or after what they are at; when it
/// is critical and they are at work or the like, a second button under them breaks that off.
/// </summary>
public sealed class NeedsPanel
{
    readonly GameHud hud;
    public GlassPanel Root { get; } = new("Needs") { Name = "NeedsPanel", Visible = false };
    readonly GridContainer grid = new() { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly Dictionary<string, NeedBar> bars = new();
    readonly Pill now = new("", Kit.Low, 20, 720) { Name = "LeaveNowLabel", Icon = "sign-out" };
    string asked = "", order = "";

    public NeedsPanel(GameHud hud)
    {
        this.hud = hud;
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 6);
        Root.Body.AddChild(grid);
        Root.Closed += () => Toggle(false);
        now.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        now.Pressed += () =>
        {
            if (hud.State is { } s) hud.Post(new HudCommand.SeeTo(s.AgentId, asked, Now: true));
            Offer("");
        };
    }

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            hud.Post(new HudCommand.Tried("needs"));
            Offer("");
            if (hud.State is { } s) Fill(s);
            hud.LayoutFixed();
        }
        Kit.Show(Root, open);
        if (open) Nav.Into(grid);
    }

    public void Paint(HudState s)
    {
        if (!Root.Visible) return;
        Fill(s);
        if (asked.Length > 0 && !Critical(s, asked)) Offer("");
    }

    /// <summary>The bar of a need, for the scripted player.</summary>
    public NeedBar? Of(string id) => bars.GetValueOrDefault(id);

    static bool Critical(HudState s, string need) => s.Bound.Length > 0 && s.Needs.Find((n) => n.Id == need) is { } n && n.Value <= NeedOrder.CRITICAL;

    void Fill(HudState s)
    {
        Root.Title = $"{s.Name.Split(' ')[0]}’s needs";
        var next = string.Join(",", s.Needs.Select((n) => n.Id));
        if (next != order)
        {
            order = next;
            HudParts.Clear(grid);
            bars.Clear();
            foreach (var need in s.Needs)
            {
                var id = need.Id;
                var bar = bars[id] = new NeedBar(id, need.Label);
                bar.Pressed += () => Ask(id);
                grid.AddChild(bar);
            }
        }
        foreach (var need in s.Needs)
        {
            bars[need.Id].Value = need.Value;
            bars[need.Id].At(s.Bound, need.Seen);
        }
    }

    void Ask(string need)
    {
        if (hud.State is not { } s) return;
        hud.Post(new HudCommand.SeeTo(s.AgentId, need));
        Offer(asked != need && Critical(s, need) ? need : "");
    }

    void Offer(string need)
    {
        asked = need;
        if (need.Length == 0)
        {
            if (now.GetParent() != null) Root.Foot.RemoveChild(now);
        }
        else if (hud.State is { } s)
        {
            now.Text = KitRules.LeaveNow(need, s.Bound);
            now.Tip = s.Bound == "work" ? "The rest of today's pay is lost" : s.Bound == "school" ? "The rest of the school day is lost" : "";
            if (now.GetParent() == null) Root.Foot.AddChild(now);
        }
        hud.LayoutFixed();
    }
}
