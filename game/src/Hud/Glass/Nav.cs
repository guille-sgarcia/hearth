using System;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>
/// Whether the player goes by the keyboard or a gamepad just now. The ring round what has the focus shows only then: it
/// comes with Tab, an arrow or the pad, and goes when the mouse moves.
/// </summary>
public static class Nav
{
    static bool on;

    public static bool On
    {
        get => on;
        set
        {
            if (on == value) return;
            on = value;
            Changed?.Invoke();
        }
    }

    public static event Action? Changed;

    /// <summary>
    /// Whose the keyboard is just now. This is the one place that says so: whoever takes keys asks here.
    /// A field that is typed in has every key. A sheet that stands alone over the game (<see cref="Alone"/>) has them after that. Then the
    /// part that has the focus, while the player goes by keys (<see cref="On"/>). Else they are the game's.
    /// </summary>
    public enum Holder { Game, Part, Sheet, Field }

    public static Holder Has(Viewport? view)
    {
        var part = view?.GuiGetFocusOwner();
        return part is LineEdit or TextEdit ? Holder.Field : Alone != null ? Holder.Sheet : part != null && on ? Holder.Part : Holder.Game;
    }

    /// <summary>Letters go into a field: none of them is a key of the game.</summary>
    public static bool Typing(Viewport? view) => view?.GuiGetFocusOwner() is LineEdit or TextEdit;

    static Node? alone;
    /// <summary>The sheet that has the keys to itself while it is up, whatever goes on behind it.</summary>
    public static Node? Alone
    {
        get => GodotObject.IsInstanceValid(alone) && alone!.IsInsideTree() && !alone.IsQueuedForDeletion() ? alone : null;
        set => alone = value;
    }

    /// <summary>
    /// Tells the kit of an event; whoever holds a layer of parts calls it from <c>_Input</c>, before anything else looks at the event.
    /// What the mouse left the focus on does not get the next key: Space there would press what nobody sees marked. Only an arrow, F6, and
    /// Tab while a panel is open (<paramref name="open"/>) go on from it. A press anywhere else ends the typing in a field.
    /// </summary>
    public static void See(InputEvent e, Viewport? view = null, bool open = false)
    {
        if (view?.GuiGetFocusOwner() is { } left)
        {
            var field = left is LineEdit or TextEdit;
            if (field && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } press &&
                !new Rect2(Vector2.Zero, left.Size).HasPoint(left.GetGlobalTransformWithCanvas().AffineInverse() * press.Position)) left.ReleaseFocus();
            if (!field && !On && e is InputEventKey { Pressed: true, Keycode: not (Key.Up or Key.Down or Key.Left or Key.Right or Key.F6 or Key.Shift or Key.Ctrl or Key.Alt or Key.Meta) } key)
            {
                if (key.Keycode == Key.Tab && open) On = true;
                else left.ReleaseFocus();
            }
            // (The pad's own Space: with the ring round it gone, A does not press it. The cross goes on from it, as the arrows do.)
            if (!field && !On && e is InputEventJoypadButton { Pressed: true, ButtonIndex: not (JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight) }) left.ReleaseFocus();
            // (Tab out of a field: from here on they go by keys, and the ring shows where.)
            if (field && e is InputEventKey { Pressed: true, Keycode: Key.Tab }) On = true;
        }
        switch (e)
        {
            // (Tab goes on from where the keyboard is; at rest it is the player's key for the next person.)
            case InputEventKey { Pressed: true, Keycode: Key.Up or Key.Down or Key.Left or Key.Right or Key.F6 }:
            case InputEventJoypadButton { Pressed: true }:
            case InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f }:
                On = true;
                break;
            case InputEventMouseMotion move when move.Relative.LengthSquared() > 1:
            case InputEventMouseButton { Pressed: true }:
                On = false;
                break;
        }
    }

    /// <summary>The first of these that can take the focus does; nothing happens while the mouse is in use.</summary>
    public static void Into(params Control?[] parts)
    {
        if (!On) return;
        foreach (var part in parts)
            if (part != null && Take(part)) return;
    }

    /// <summary>
    /// Around the rebuilding of a panel: <c>using (Nav.Keep(panel)) { clear it; fill it; }</c>. The focus was on a part that is freed; it goes to
    /// the part that says the same, the nearest if there are several, else to what stands in its place now, else to the first of
    /// <paramref name="or"/> that can take it. Nothing while the mouse is in use or the focus is elsewhere.
    /// </summary>
    public static Kept Keep(Control panel, params Control?[] or)
    {
        if (!On || !panel.IsInsideTree() || panel.GetViewport().GuiGetFocusOwner() is not { } held || !panel.IsAncestorOf(held)) return default;
        var parts = Stops(panel);
        return new Kept(panel, or, held, Says(held), parts.IndexOf(held));
    }

    public readonly struct Kept(Control panel, Control?[] or, Control held, string said, int place) : IDisposable
    {
        /// <summary>The focus was in there.</summary>
        public bool Had => panel != null;

        public void Dispose()
        {
            if (panel == null || !On) return;
            if (GodotObject.IsInstanceValid(held) && held.IsInsideTree() && held.HasFocus()) return;
            var parts = Kit.Shown(panel) ? Stops(panel) : [];
            var at = KitRules.StillThere(parts.ConvertAll(Says), said, place);
            if (at >= 0) parts[at].GrabFocus();
            else Into([.. or, Kit.Shown(panel) ? panel : null]);
        }
    }

    static System.Collections.Generic.List<Control> Stops(Control panel)
    {
        var all = new System.Collections.Generic.List<Control>();
        void Look(Control part)
        {
            if (!part.Visible) return;
            if (part.FocusMode == Control.FocusModeEnum.All && part is not BaseButton { Disabled: true }) all.Add(part);
            foreach (var child in part.GetChildren()) if (child is Control c) Look(c);
        }
        Look(panel);
        return all;
    }

    /// <summary>What a part says, for finding it again when it is made anew: its own name where it was given one, its hint, its first words.</summary>
    static string Says(Control part)
    {
        static string Words(Node of)
        {
            foreach (var child in of.GetChildren())
            {
                if (child is Label { Visible: true, Text.Length: > 0 } label) return label.Text;
                if (Words(child) is { Length: > 0 } deeper) return deeper;
            }
            return "";
        }
        var name = part.Name.ToString();
        // (A second part of the same name is called "@Drop@12".)
        return $"{(name.StartsWith('@') ? name.Split('@')[1] : name)}|{(part as KitButton)?.Tip}|{Words(part)}";
    }

    static bool Take(Control part)
    {
        if (!part.IsVisibleInTree()) return false;
        if (part.FocusMode == Control.FocusModeEnum.All && part is not BaseButton { Disabled: true }) { part.GrabFocus(); return true; }
        foreach (var child in part.GetChildren())
            if (child is Control c && Take(c)) return true;
        return false;
    }

    /// <summary>Parts that stand in a row: left and right go along it, whatever stands round them.</summary>
    public static void Along(params Control[] row)
    {
        for (var i = 0; i + 1 < row.Length; i++)
        {
            row[i].FocusNeighborRight = row[i].GetPathTo(row[i + 1]);
            row[i + 1].FocusNeighborLeft = row[i + 1].GetPathTo(row[i]);
        }
    }

    /// <summary>
    /// Ties parts into the order Tab goes round (design section 5): opened thing, queue, name block, guide line, menu, pace. Give the
    /// parts of one screen in that order; those not on show are passed over, so call it again when one comes or goes.
    /// </summary>
    public static void Order(params Control[] parts)
    {
        var seen = Array.FindAll(parts, (p) => p.IsVisibleInTree());
        for (var i = 0; i < seen.Length; i++)
        {
            var next = seen[(i + 1) % seen.Length];
            seen[i].FocusNext = seen[i].GetPathTo(next);
            next.FocusPrevious = next.GetPathTo(seen[i]);
        }
    }
}
