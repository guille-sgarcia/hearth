using System;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The label on the thing in reach: its key, what it does and what it is, just under it.
/// Pressing it does the same as the key.
/// </summary>
public sealed partial class ReachLabel : Control
{
    const float Rope = 18;
    readonly GameHud hud;
    readonly Pill label = new("", Kit.Clear, 20, 720) { Name = "ReachLabel" };
    readonly KeyCap key = new("E", Kit.Ink);
    HudReach? reach;
    Vector2 at = new(float.NaN, 0);
    /// <summary>How far to the side of its thing it hangs.</summary>
    float by;

    public ReachLabel(GameHud hud)
    {
        this.hud = hud;
        Name = "Reach";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddChild(label);
        label.Add(key, first: true);
        label.Pressed += () => hud.UseReach?.Invoke();
        // (It stands in no container: nothing else makes it narrower again.)
        label.MinimumSizeChanged += () =>
        {
            label.Size = label.GetCombinedMinimumSize();
            (at, layout, previous) = (new Vector2(float.NaN, 0), -1, null);
        };
        // (Tab goes through what is on the screen to stay; this comes and goes as they walk, and has its key.)
        label.FocusMode = FocusModeEnum.None;
    }

    public ReachLabel() : this(null!) { }

    public override void _EnterTree() => Nav.Changed += Renamed;
    public override void _ExitTree() => Nav.Changed -= Renamed;

    /// <summary>From the keys to the pad or back: the other name on its cap.</summary>
    void Renamed()
    {
        if (reach == null || key.Key == KitRules.ReachCap(Nav.Pad, Menu.Prefs.Keys.KeyOf("use"))) return;
        var now = reach;
        reach = null;
        if (hud.State is { Reach: { } there } s && there == now) Paint(s);
        else reach = now;
    }

    public void Paint(HudState s)
    {
        if (s.Reach == reach) return;
        previous = null;
        layout = -1;
        var fresh = reach == null || s.Reach == null || s.Reach.Id != reach.Id;
        reach = s.Reach;
        if (reach == null) { Visible = false; return; }
        key.Key = KitRules.ReachCap(Nav.Pad, Menu.Prefs.Keys.KeyOf("use"));
        key.Visible = reach.Verb.Length > 0;
        label.Tip = $"All there is to do here ({(Nav.Pad ? "RB" : Menu.Prefs.Keys.KeyOf("ring"))})";
        label.Text = reach.Verb;
        label.Note = reach.Name;
        label.MouseFilter = reach.Verb.Length > 0 && hud.UseReach != null ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        label.Size = label.GetCombinedMinimumSize();
        // (Of another width it hangs from another place, also on the same thing.)
        at = new Vector2(float.NaN, 0);
        if (!fresh) return;
        label.Modulate = new Color(1, 1, 1, 0);
        label.CreateTween().TweenProperty(label, "modulate:a", 1f, 0.12);
    }

    /// <summary>Close to people it would lie across a face: theirs, or that of whoever is played.</summary>
    bool OverFace(Rect2 box)
    {
        foreach (var id in new[] { hud.State?.AgentId, reach!.Kind == "person" ? reach.Id : null })
            if (id != null && hud.Heads().TryGetValue(id, out var head) && box.Intersects(head)) return true;
        return false;
    }

    /// <summary>Every frame: it stays on its thing as the camera moves. Away while that is out of the picture or under something else.</summary>
    int layout;
    Vector2? previous;
    public void Place()
    {
        if (reach == null) return;
        var spot = (reach.Kind == "object" ? hud.TopOf?.Invoke(reach.Id) : reach.Kind == "person" && hud.Anchor?.Invoke(reach.Id) is { } feet ? feet + new Vector3(0, 1.35f, 0) : null)
            ?? new Vector3((float)reach.X, (float)reach.Y, (float)reach.Z);
        Vector2? shown = hud.CardOpen ? null : hud.Project?.Invoke(spot) / hud.AppliedScale;
        var signature = hud.LayoutKey;
        if (layout == signature && previous == shown?.Round()) return;
        (layout, previous) = (signature, shown?.Round());
        var size = label.Size;
        // A person is pressed for all there is to do with them: the label hangs beside, clear of them, on the side with room.
        float aside = 0;
        if (reach.Kind == "person" && shown is { } chest && hud.Project?.Invoke(spot - new Vector3(0, 1.35f, 0)) / hud.AppliedScale is { } ground)
            aside = Mathf.Max(24, chest.DistanceTo(ground) * 0.3f) + size.X / 2;
        var box = new Rect2();
        bool Fits(float by)
        {
            box = new Rect2(shown!.Value.X + by - size.X / 2, shown.Value.Y + Rope, size);
            return new Rect2(12, 12, hud.FrameSize.X - 24, hud.FrameSize.Y - 24).Encloses(box) && !hud.Covered(box) && !hud.aside.Covers(box) && !OverFace(box);
        }
        var seen = shown != null && (Fits(aside) || aside > 0 && Fits(aside = -aside));
        if (Visible != seen) Visible = seen;
        if (!seen || shown is not { } to) return;
        // (Less than half a unit is not worth drawing again.)
        if (!float.IsNaN(at.X) && at.DistanceTo(to) < 0.5f && Mathf.Abs(by - aside) < 0.5f) return;
        (at, by) = (to, aside);
        Position = at.Round();
        label.Position = new Vector2(Mathf.Round(aside - size.X / 2), Rope);
    }
}
