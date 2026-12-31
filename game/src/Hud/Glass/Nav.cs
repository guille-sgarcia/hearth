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

    /// <summary>Tells the kit of an event; whoever holds a layer of parts calls it from <c>_Input</c>.</summary>
    public static void See(InputEvent e)
    {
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
