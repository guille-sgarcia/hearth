using Godot;
using Hearth.Hud;
using Hearth.Hud.Cloth;
using Hearth.Hud.Rest;
using Caption = Hearth.Hud.Cloth.Caption;
using Control = Godot.Control;

namespace Hearth.Menu;

/// <summary>
/// The hints of whatever is under the pointer, or has the keyboard: its <c>TooltipText</c>, at the interface's own size
/// (the engine's own hint takes no scale, so on a large screen it is tiny; its delay is set out of reach in project.godot).
/// </summary>
public sealed partial class Hints : CanvasLayer
{
    const double Delay = 0.4;
    const float Widest = 360;
    Caption panel = null!;
    Label words = null!;
    Yarn thread = null!;
    bool fresh;
    Control? over;
    string text = "";
    double waited;
    Vector2 mouse;

    public Hints()
    {
        Name = "Hints";
        Layer = 40;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        panel = new Caption(14, 9) { Name = "Hint", Theme = Kit.Theme() };
        words = Kit.Words("", 18, 560, Kit.Cream);
        panel.AddChild(words);
        panel.Visible = false;
        // (On a layer under the HUD's: a thread over the labels would strike out their words.)
        var under = new CanvasLayer { Name = "Threads", Layer = 9 };
        AddChild(under);
        under.AddChild(thread = new Yarn(Kit.UndyedYarn, 3.5f) { Visible = false });
        AddChild(panel);
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion move) mouse = move.Position;
        // (Pressed: it has been read.)
        else if (e is InputEventMouseButton { Pressed: true }) waited = double.NegativeInfinity;
    }

    public override void _Process(double delta)
    {
        var view = GetViewport();
        var focus = Nav.On ? view.GuiGetFocusOwner() : null;
        var (at, said) = Said(focus ?? view.GuiGetHoveredControl());
        if (at != over || said != text)
        {
            // (Only its words are new, a need that fell by one, say: it stays, and says so.)
            var same = at == over && at != null && said.Length > 0 && panel.Visible;
            (over, text) = (at, said);
            if (same) { Place(view.GetVisibleRect().Size, focus != null); return; }
            waited = 0;
            panel.Visible = thread.Visible = false;
        }
        if (at == null || said.Length == 0 || panel.Visible && waited >= Delay) return;
        waited += delta;
        panel.Visible = waited >= Delay;
        if (!panel.Visible) { thread.Visible = false; return; }
        fresh = true;
        Place(view.GetVisibleRect().Size, focus != null);
    }

    static (Control? At, string Text) Said(Control? control)
    {
        for (var c = control; c != null; c = c.GetParent() as Control)
        {
            if (c.TooltipText.Length > 0) return (c, c.TooltipText);
            if (c.MouseFilter == Control.MouseFilterEnum.Stop) break;
        }
        return (null, "");
    }

    static Rect2 On(Control c) => c.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, c.Size);

    /// <summary>The block that what is pointed at stands in (<see cref="Kit.Block"/>): the whole of it on the screen, and whether a hint goes beside it (a list) or over it.</summary>
    (Rect2 At, bool Beside)? Block()
    {
        for (var c = over; c != null; c = c.GetParent() as Control)
        {
            if (c is LabelColumn) return (On(c), true);
            foreach (var side in new[] { Kit.BlockOf + "left", Kit.BlockOf + "right" })
            {
                if (!c.IsInGroup(side)) continue;
                var whole = On(c);
                foreach (var node in GetTree().GetNodesInGroup(side))
                    if (node is Control { Size: { X: > 1, Y: > 1 } } part && part.IsVisibleInTree()) whole = whole.Merge(On(part));
                return (whole, false);
            }
        }
        return null;
    }

    void Place(Vector2 window, bool byKeys)
    {
        var scale = Kit.ScaleFor(window);
        Kit.Theme();
        panel.Scale = new Vector2(scale, scale);
        words.AutowrapMode = TextServer.AutowrapMode.Off;
        words.CustomMinimumSize = Vector2.Zero;
        words.Text = text;
        words.Size = Vector2.Zero;
        if (words.GetMinimumSize().X > Widest)
        {
            words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            words.CustomMinimumSize = new Vector2(Widest, 0);
            // (A wrapped line's height goes by the width it has.)
            words.Size = new Vector2(Widest, 0);
        }
        panel.Size = Vector2.Zero;
        panel.Size = panel.GetCombinedMinimumSize();
        var size = panel.Size * scale;
        var box = over!.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, over.Size);
        if (Block() is { } block)
        {
            // Clear of the whole block, over it or beside it, on a thread to what it speaks of.
            var middle = box.GetCenter();
            var spot = block.Beside && block.At.Position.X - size.X - 24 * scale > 6 ? new Vector2(block.At.Position.X - 24 * scale - size.X, middle.Y - size.Y / 2)
                : new Vector2(middle.X - Mathf.Min(size.X / 2, 70 * scale), block.At.Position.Y - 16 * scale - size.Y);
            foreach (var node in GetTree().GetNodesInGroup(Kit.KeepOff))
                if (node is Control stands && stands.IsVisibleInTree() && On(stands) is var there && there.Intersects(new Rect2(spot, size))) spot.X = there.End.X + 10 * scale;
            panel.Position = new Vector2(Mathf.Clamp(spot.X, 6, Mathf.Max(6, window.X - size.X - 6)), Mathf.Clamp(spot.Y, 6, Mathf.Max(6, window.Y - size.Y - 6))).Round();
            var held = new Rect2(panel.Position, size);
            thread.Scale = panel.Scale;
            if (spot.X + size.X <= block.At.Position.X) thread.Drop(new Vector2(held.End.X - 2, middle.Y) / scale, new Vector2(box.Position.X + 4 * scale, middle.Y) / scale);
            else thread.Drop(new Vector2(Mathf.Clamp(middle.X, held.Position.X + 12 * scale, held.End.X - 12 * scale), held.End.Y - 2) / scale, new Vector2(middle.X, box.Position.Y + 3 * scale) / scale);
            thread.Visible = true;
            if (fresh) thread.DrawOn(0.12f);
            fresh = false;
            return;
        }
        thread.Visible = false;
        // Under the pointer or the control, or over it where there is no room below.
        var to = byKeys ? new Vector2(box.Position.X, box.End.Y + 8 * scale) : mouse + new Vector2(10, 20) * scale;
        // (Low on the screen it goes over it: what stands there is read on.)
        if (mouse.Y > window.Y * 0.7f && !byKeys || to.Y + size.Y > window.Y - 6) to.Y = Mathf.Min(box.Position.Y, byKeys ? box.Position.Y : mouse.Y) - size.Y - 10 * scale;
        panel.Position = new Vector2(Mathf.Clamp(to.X, 6, Mathf.Max(6, window.X - size.X - 6)), Mathf.Max(6, to.Y));
    }
}
