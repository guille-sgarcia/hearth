using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// What needs the player's eye, over the town block: a label each in the wool of whoever it is about, orange when it
/// cannot wait. Press one to go there; × puts it away until it happens again. Three at most, the pressing ones first.
/// </summary>
public sealed partial class AsideColumn : VBoxContainer
{
    readonly GameHud hud;
    readonly HashSet<string> put = new(), told = new();
    string stamp = "";

    /// <summary>A new alert came up (for its sound).</summary>
    public event System.Action? Alerted;

    public AsideColumn(GameHud hud)
    {
        this.hud = hud;
        Name = "Aside";
        MouseFilter = MouseFilterEnum.Ignore;
        Alignment = AlignmentMode.End;
        AddThemeConstantOverride("separation", 10);
    }

    public AsideColumn() : this(null!) { }

    public bool Showing => GetChildCount() > 0;

    public void Paint(HudState s)
    {
        var ids = s.Alerts.Select((a) => a.Id).ToHashSet();
        put.RemoveWhere((id) => !ids.Contains(id));
        told.RemoveWhere((id) => !ids.Contains(id));
        var live = s.Alerts.Where((a) => !put.Contains(a.Id)).OrderByDescending((a) => a.Urgent).Take(3).ToList();
        var fresh = live.Where((a) => told.Add(a.Id)).ToList();
        if (fresh.Count > 0) Alerted?.Invoke();
        var next = string.Join("|", live.Select((a) => $"{a.Id}:{a.Text}"));
        if (next == stamp) return;
        stamp = next;
        HudParts.Clear(this);
        foreach (var alert in live)
        {
            var id = alert.Id;
            var rent = id == "rent";
            // (An empty purse is the town's to ask for; a need that cannot wait is low; the rest is somebody's.)
            var cloth = rent ? Kit.Town : alert.Urgent ? Kit.Low : Kit.Wool(alert.AgentId is { } who && s.People.TryGetValue(who, out var person) ? person.Wool : null);
            var label = new WovenLabel(alert.Text, cloth, 20, 680) { Icon = rent ? "coins" : alert.Urgent ? "warning" : id.StartsWith("guest:") ? "door-open" : "bell", High = 46, Warn = alert.Urgent && !rent, Pad = alert.Urgent && !rent ? 24 : 20, Most = 420, Tip = "Go there", SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
            label.Pressed += () => Go(id);
            label.Add("x", "Put it away", () => { put.Add(id); stamp = "-"; if (hud.State != null) Paint(hud.State); });
            AddChild(label);
            if (!fresh.Contains(alert)) continue;
            label.Visible = false;
            Kit.Show(label, true, new Vector2(24, 0), 0.24f);
        }
        hud.LayoutFixed();
    }

    /// <summary>The camera goes to whoever it is about, as they stand now; a guest's card opens too, and the rent's is the purse.</summary>
    void Go(string id)
    {
        if (hud.State?.Alerts.FirstOrDefault((a) => a.Id == id) is not { } alert) return;
        if (id == "rent") { hud.purse.Toggle(true); return; }
        hud.Post(new HudCommand.Look(alert.X, alert.Z, alert.Story));
        hud.OpenCard(id.StartsWith("guest:") || alert.AgentId != hud.State.AgentId ? $"{SocialOffers.PERSON_TARGET}{alert.AgentId}" : "");
        if (id.StartsWith("guest:")) { put.Add(id); stamp = "-"; Paint(hud.State); }
    }

    /// <summary>Its foot stands at this place, its right edge too.</summary>
    public void Place(Vector2 corner)
    {
        Size = GetCombinedMinimumSize();
        Position = corner - Size;
    }
}
