using Godot;
using Hearth.Hud;
using Hearth.Hud.Cloth;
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
            (over, text, waited) = (at, said, 0);
            panel.Visible = false;
        }
        if (at == null || said.Length == 0 || panel.Visible && waited >= Delay) return;
        waited += delta;
        panel.Visible = waited >= Delay;
        if (panel.Visible) Place(view.GetVisibleRect().Size, focus != null);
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
        // Under the pointer or the control, or over it where there is no room below.
        var to = byKeys ? new Vector2(box.Position.X, box.End.Y + 8 * scale) : mouse + new Vector2(10, 20) * scale;
        // (Low on the screen it goes over it: what stands there is read on.)
        if (mouse.Y > window.Y * 0.7f && !byKeys || to.Y + size.Y > window.Y - 6) to.Y = Mathf.Min(box.Position.Y, byKeys ? box.Position.Y : mouse.Y) - size.Y - 10 * scale;
        panel.Position = new Vector2(Mathf.Clamp(to.X, 6, Mathf.Max(6, window.X - size.X - 6)), Mathf.Max(6, to.Y));
    }
}
