using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The needs of whoever is played, two and two, always in the same places. Pressing one sees to it, now or after what they are at; when it
/// is critical and they are at work or the like, a second button under them breaks that off.
/// </summary>
public sealed class NeedsPanel : InfoPanel
{
    readonly GridContainer grid = new() { Name = "Needs", Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly Dictionary<string, NeedBar> bars = new();
    readonly List<string> order = new();
    readonly Label leave = Kit.Words("", 20, 720, Kit.LowInk, wrap: true);
    readonly GlassCard now;
    string asked = "", player = "", bound = "";
    bool fromMood;

    public NeedsPanel(GameHud hud) : base(hud, "Needs", "NeedsPanel")
    {
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 6);
        Root.Body.AddChild(grid);
        foreach (var id in new[] { "hunger", "energy", "fun", "hygiene", "social", "purpose", "comfort" })
            Add(id, HudCapture.NeedLabel(id));
        var row = Kit.Row(10);
        row.AddChild(Kit.Icon("sign-out", 24, Kit.LowInk));
        leave.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(leave);
        now = new GlassCard(row) { Name = "LeaveNowLabel" };
        Root.Foot.AddChild(now);
        now.Pressed += () =>
        {
            if (hud.State is { } s) hud.Post(new HudCommand.SeeTo(s.AgentId, asked, Now: true));
            Offer("");
        };
    }

    protected override Control ButtonOnTray => hud.NeedsButton;

    public void FromMood()
    {
        fromMood = true;
        Toggle(true);
    }

    public override bool Back()
    {
        if (!Root.Deep) return false;
        hud.life.ReturnToNeeds();
        return true;
    }

    protected override void Reset()
    {
        Root.Deep = fromMood;
        fromMood = false;
        hud.Post(new HudCommand.Tried("needs"));
        Offer("");
    }

    /// <summary>The bar of a need, for the scripted player.</summary>
    public NeedBar? Of(string id) => bars.GetValueOrDefault(id);

    static bool Critical(HudState s, string need)
    {
        if (s.Bound.Length > 0)
            foreach (var n in s.Needs) if (n.Id == need) return n.Value <= NeedOrder.CRITICAL;
        return false;
    }

    NeedBar Add(string id, string label)
    {
        var bar = bars[id] = new NeedBar(id, label) { Visible = false };
        bar.Pressed += () => Ask(id);
        grid.AddChild(bar);
        return bar;
    }

    protected override void Fill(HudState s)
    {
        if (player != s.AgentId)
        {
            player = s.AgentId;
            Offer("");
        }
        bool changed = order.Count != s.Needs.Count;
        for (int i = 0; !changed && i < order.Count; i++) changed = order[i] != s.Needs[i].Id;
        if (changed)
        {
            order.Clear();
            foreach (var need in s.Needs)
            {
                if (!bars.TryGetValue(need.Id, out var bar)) bar = Add(need.Id, need.Label);
                if (bar.GetIndex() != order.Count) grid.MoveChild(bar, order.Count);
                order.Add(need.Id);
            }
            foreach (var (id, bar) in bars) bar.Visible = order.Contains(id);
        }
        foreach (var need in s.Needs)
        {
            var bar = bars[need.Id];
            bar.Value = need.Value;
            bar.At(s.Bound, need.Seen);
        }
        if (asked.Length > 0 && (bound != s.Bound || !Critical(s, asked))) Offer("");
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
        Root.Foot.Visible = need.Length > 0;
        if (need.Length == 0)
        {
            if (now.HasFocus()) Nav.Into(grid);
        }
        else if (hud.State is { } s)
        {
            bound = s.Bound;
            leave.Text = KitRules.LeaveNow(need, s.Bound);
            now.Tip = s.Bound == "work" ? "The rest of today's pay is lost" : s.Bound == "school" ? "The rest of the school day is lost" : "";
        }
        Fit();
    }
}
