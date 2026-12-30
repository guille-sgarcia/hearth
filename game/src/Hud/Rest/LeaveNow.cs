using System;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The second choice when a critical need is pressed during work, school or the like: pressing the need has put it on the list for
/// afterwards; this label, hung over it, breaks off what they are at. It goes when it is pressed, when the need is pressed again,
/// and when there is nothing left to leave.
/// </summary>
public sealed partial class LeaveNow : Control
{
    readonly GameHud hud;
    readonly WhoBlock who;
    readonly WovenLabel label = new("", Kit.Butter, 20, 720) { Name = "LeaveNowLabel", Icon = "sign-out" };
    /// <summary>What it hangs on: a sibling, under the labels it passes.</summary>
    public readonly Yarn Thread = new(Kit.UndyedYarn) { Visible = false };
    string need = "";

    public LeaveNow(GameHud hud, WhoBlock who)
    {
        (this.hud, this.who) = (hud, who);
        Name = "LeaveNow";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddChild(label);
        label.Pressed += () =>
        {
            if (hud.State is { } s) hud.Post(new HudCommand.SeeTo(s.AgentId, need, Now: true));
            Toggle(false);
        };
    }

    public LeaveNow() : this(null!, null!) { }

    static bool Offered(HudState s, string need) => s.Bound.Length > 0 && s.Needs.Find((n) => n.Id == need) is { } n && n.Value <= NeedOrder.CRITICAL;

    /// <summary>A need was pressed: offer it, or put it away again.</summary>
    public void Ask(HudState s, string need)
    {
        var again = Kit.Shown(this) && this.need == need;
        this.need = need;
        if (again || !Offered(s, need)) { Toggle(false); return; }
        hud.ClosePopups(this);
        label.Text = KitRules.LeaveNow(need, s.Bound);
        label.Tip = s.Bound == "work" ? "The rest of today's pay is lost" : s.Bound == "school" ? "The rest of the school day is lost" : "";
        Toggle(true);
        Thread.DrawOn();
    }

    public void Paint(HudState s) { if (Kit.Shown(this) && !Offered(s, need)) Toggle(false); }

    public void Toggle(bool open)
    {
        Kit.Show(this, open);
        Thread.Visible = open;
    }

    /// <summary>Over the whole block, whose top is at <paramref name="top"/>, on a thread to its need.</summary>
    public void Place(float top)
    {
        if (!Visible || who.Mark(need) is not { } mark) return;
        var on = mark.GetGlobalRect();
        var middle = on.GetCenter().X;
        label.Size = label.GetCombinedMinimumSize();
        Size = new Vector2(label.Size.X, label.Size.Y);
        Position = new Vector2(Mathf.Max(34, middle - 60), top - 16 - label.Size.Y).Round();
        Thread.Drop(new Vector2(middle, Position.Y + label.Size.Y - 2), new Vector2(middle, on.Position.Y + 2));
    }
}
