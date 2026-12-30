using System;
using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// Who is under the pointer: their name on their own wool, what they are to the played person and what they are doing, under
/// their feet. It comes after a moment and is only read; a press still goes to the person.
/// </summary>
public sealed partial class PersonLabel : Control
{
    const double Look = 0.1, Wait = 0.25;
    readonly GameHud hud;
    readonly WovenLabel label = new WovenLabel("", Kit.Undyed, 20, 740) { Name = "PersonLabel", High = 40, Pad = 16 }.Plain();
    string id = "";
    double since, rested;
    /// <summary>Where the pointer is, on the screen (told by whoever sees the input).</summary>
    public Vector2 Pointer { private get; set; } = new(-1, -1);

    public PersonLabel(GameHud hud)
    {
        this.hud = hud;
        Name = "Person";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddChild(label);
    }

    public PersonLabel() : this(null!) { }

    /// <summary>Who it names now; empty for nobody.</summary>
    public string Shown => Visible ? id : "";

    /// <summary>Every frame; it looks for someone ten times a second, and only while the pointer is over the world.</summary>
    public void Tick(double delta)
    {
        since += delta;
        if (since >= Look)
        {
            var at = Pointer;
            var free = hud.PersonAt != null && !hud.CardOpen && !Input.IsMouseButtonPressed(MouseButton.Right) && !Input.IsMouseButtonPressed(MouseButton.Middle)
                && GetViewport().GetVisibleRect().HasPoint(at) && GetViewport().GuiGetHoveredControl() == null;
            var found = free ? hud.PersonAt!(at) ?? "" : "";
            if (found != id)
            {
                id = found;
                rested = 0;
                Show(false);
            }
            else if (id.Length > 0) rested += since;
            since = 0;
            if (id.Length > 0 && rested >= Wait && !Visible) Show(true);
        }
        if (Visible) Place();
    }

    void Show(bool on)
    {
        if (on && !Fill()) on = false;
        if (Visible == on) return;
        Visible = on;
        if (!on) return;
        label.Modulate = new Color(1, 1, 1, 0);
        label.CreateTween().TweenProperty(label, "modulate:a", 1f, 0.12);
        Place();
    }

    /// <summary>What it says, after each look at the world.</summary>
    public void Paint() { if (Visible && !Fill()) Visible = false; }

    bool Fill()
    {
        if (hud.State is not { } s || !s.People.TryGetValue(id, out var person)) return false;
        var bond = s.Bonds.FirstOrDefault((b) => b.AgentId == id);
        label.Ground = Kit.Wool(person.Wool);
        label.Text = person.First;
        label.Note = KitRules.About(bond?.Kin ?? "", bond?.Stage ?? "", bond?.Activity ?? "");
        label.Size = label.GetCombinedMinimumSize();
        return true;
    }

    void Place()
    {
        var feet = hud.Anchor?.Invoke(id) ?? hud.Spots?.Invoke(id);
        if (feet is not { } at || hud.Project?.Invoke(at) is not { } screen) { Visible = false; return; }
        var to = screen / hud.AppliedScale + new Vector2(-label.Size.X / 2, 14);
        var room = hud.FrameSize - label.Size - new Vector2(12, 12);
        to = to.Clamp(new Vector2(12, 12), room).Round();
        // (Their feet may be behind the corner blocks: then over the pointer.)
        if (hud.Covered(new Rect2(to, label.Size))) to = (Pointer / hud.AppliedScale + new Vector2(-label.Size.X / 2, -28 - label.Size.Y)).Clamp(new Vector2(12, 12), room).Round();
        if (to != Position) Position = to;
    }
}
