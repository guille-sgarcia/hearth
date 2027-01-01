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

    static bool pad;
    /// <summary>The last press was the pad's: what names a key names its button then.</summary>
    public static bool Pad
    {
        get => pad;
        private set
        {
            if (pad == value) return;
            pad = value;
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

    static readonly System.Collections.Generic.List<Node> alone = [];
    /// <summary>
    /// The sheet that has the keys to itself while it is up, whatever goes on behind it: the last one set. Null puts that one away, and one
    /// that stood under it (the homes under the way out's question) has them again.
    /// </summary>
    public static Node? Alone
    {
        get
        {
            while (alone.Count > 0 && !(GodotObject.IsInstanceValid(alone[^1]) && alone[^1].IsInsideTree() && !alone[^1].IsQueuedForDeletion())) alone.RemoveAt(alone.Count - 1);
            return alone.Count > 0 ? alone[^1] : null;
        }
        set
        {
            if (value != null) { alone.Remove(value); alone.Add(value); }
            else if (Alone != null) alone.RemoveAt(alone.Count - 1);
        }
    }

    /// <summary>This one no longer has the keys to itself, wherever it stands among those that do.</summary>
    public static void Leave(Node sheet) => alone.Remove(sheet);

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
        if (e is InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f }) Pad = true;
        else if (e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }) Pad = false;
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
        return Place(panel, held, or);
    }

    static Kept Place(Control panel, Control held, Control?[] or) => new(panel, or, held, Says(held), Stops(panel).IndexOf(held));

    /// <summary>
    /// The one place that sees to it that the keyboard is not lost in a screen: whoever holds it calls <see cref="Step"/> each frame. When
    /// what had the focus is gone (its panel shut, its row was made anew, its card was answered), the focus goes to what says the same in
    /// that part of the screen, or stands in its place; else back the way it came into that part. A part that always stands there falls back
    /// on the first of <paramref name="or"/> that can take it; a pop-up opened from the street leaves the keys to the game again. Nothing
    /// happens where the focus was let go on purpose, or while the mouse is in use.
    /// </summary>
    /// <param name="part">The part of the screen something belongs to, and whether it is one that opens and shuts; null: none of this screen's.</param>
    public sealed class Trail(Func<Control, (Control? Root, bool Opens)> part, params Control[] or)
    {
        readonly System.Collections.Generic.List<(Control At, Control Part)> way = [];
        Control? last, home;
        bool opens;
        Kept kept;

        public void Step(Viewport view)
        {
            var now = view.GuiGetFocusOwner();
            if (now != null)
            {
                if (ReferenceEquals(now, last)) return;
                var (to, shuts) = part(now);
                if (to != home && last != null && home != null) way.Add((last, home));
                if (way.FindIndex((step) => step.Part == to) is >= 0 and var been) way.RemoveRange(been, way.Count - been);
                (last, home, opens) = (now, to, shuts);
                kept = to == null || !On ? default : Place(to, now, []);
                return;
            }
            if (last == null) return;
            var (was, whose) = (last, home);
            (last, home) = (null, null);
            var gone = !GodotObject.IsInstanceValid(was) || !was.IsInsideTree() || was.IsQueuedForDeletion() || !was.IsVisibleInTree();
            // (With the whole screen away, behind a menu or for the building tools, there is nothing to give it to.)
            if (On && gone && whose != null && Array.Exists(or, (one) => one.IsVisibleInTree()))
            {
                if (GodotObject.IsInstanceValid(whose) && whose.IsVisibleInTree()) kept.Dispose();
                for (var i = way.Count - 1; i >= 0 && view.GuiGetFocusOwner() == null; i--)
                    if (GodotObject.IsInstanceValid(way[i].At) && way[i].At.IsInsideTree()) Into(way[i].At);
                if ((!opens || way.Count > 0) && view.GuiGetFocusOwner() == null) Into(or);
            }
            if (view.GuiGetFocusOwner() == null) way.Clear();
        }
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
