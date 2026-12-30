using System;
using Godot;

namespace Hearth.Hud.Cloth;

/// <summary>
/// What every pressable part has in common: 2 up and brighter under the pointer, 2 down and darker while pressed, a ring
/// when the keyboard is on it, and one look for "on" and for greyed out. A part draws its cloth in <see cref="Cloth"/> and
/// its shadow in <see cref="Shadow"/>, and puts what it holds into <see cref="Face"/>.
/// </summary>
// (A TextureButton without textures: a button that draws nothing of its own and takes the size it is told.)
public abstract partial class KitButton : TextureButton
{
    /// <summary>What moves with the pointer: cloth and all that is on it.</summary>
    protected readonly FaceOf Face;
    float lift, light = 1;
    bool casts = true;
    Tween? motion;
    string reason = "", tip = "";

    protected KitButton()
    {
        FocusMode = FocusModeEnum.All;
        // (Else it takes the size of the textures it does not have.)
        IgnoreTextureSize = true;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        // (Cloth is drawn at half its pixels; smaller copies of a picture that tiles would leave seams.)
        TextureFilter = TextureFilterEnum.Linear;
        Face = new FaceOf(this) { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(Face);
        ButtonUp += () => { if (!Nav.On) ReleaseFocus(); };
    }

    /// <summary>Its cloth under the state it is in, drawn on <paramref name="on"/>.</summary>
    protected abstract void Cloth(CanvasItem on);
    /// <summary>What lies on the world under it; left out while it is pressed or greyed out.</summary>
    protected abstract void Shadow(CanvasItem on);
    /// <summary>The ring of the keyboard.</summary>
    protected virtual void Ring(CanvasItem on)
    {
        var at = new Rect2(Vector2.Zero, Size).Grow(8);
        Kit.Draw(on, "cloth/focus", new Rect2(at.Position + new Vector2(0, 1.5f), at.Size), Kit.Ink);
        Kit.Draw(on, "cloth/focus", at, Kit.Butter);
    }
    /// <summary>On, off or greyed out changed: colour what is on the face again.</summary>
    protected virtual void Restyle() { }

    /// <summary>What it says after a moment under the pointer.</summary>
    public string Tip
    {
        get => tip;
        set { tip = value; TooltipText = Disabled && reason.Length > 0 ? reason : tip; }
    }

    /// <summary>Greyed out, for this reason (which the pointer then reads); null: it can be pressed.</summary>
    public void Refuse(string? why)
    {
        reason = why ?? "";
        Disabled = why != null;
        MouseDefaultCursorShape = Disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        Tip = tip;
        Again();
    }

    /// <summary>Butter: chosen, running, or the one main thing to do.</summary>
    public bool On
    {
        get => on;
        set
        {
            if (on == value) return;
            on = value;
            Again();
        }
    }
    bool on;

    /// <summary>Held in a state for the gallery: "hover", "pressed" or "focused".</summary>
    internal string? Posed { get; init; }

    /// <summary>Draws it anew after a change.</summary>
    protected void Again()
    {
        Restyle();
        QueueRedraw();
        Face.QueueRedraw();
    }

    public override void _EnterTree() => Nav.Changed += Ringed;
    public override void _ExitTree() => Nav.Changed -= Ringed;
    void Ringed() { if (HasFocus()) QueueRedraw(); }

    // (A size given before it is in the tree is told to nobody.)
    public override void _Notification(int what)
    {
        if (what is (int)NotificationResized or (int)NotificationReady && Face != null) Settle();
    }

    /// <summary>The face takes the size of the part.</summary>
    protected virtual void Settle()
    {
        Face.Size = Size;
        QueueRedraw();
        Face.QueueRedraw();
    }

    /// <summary>(The engine asks for this whenever the pointer comes, goes or presses.)</summary>
    public override void _Draw()
    {
        var mode = GetDrawMode();
        var pressed = mode is DrawMode.Pressed or DrawMode.HoverPressed || Posed == "pressed";
        if (casts != (!pressed && !Disabled)) { casts = !casts; Face.QueueRedraw(); }
        if (Nav.On && HasFocus() || Posed == "focused") Ring(this);
        var (to, glow) = Disabled ? (0f, 1f) : pressed ? (2f, 0.88f) : IsHovered() || Posed == "hover" ? (-2f, 1.10f) : (0f, 1f);
        if (Kit.Still) to = 0;
        if (to == lift && glow == light) return;
        var time = light < 1 ? 0.12f : 0.09f;
        (lift, light) = (to, glow);
        motion?.Kill();
        if (pressed || !IsInsideTree())
        {
            Face.Position = new Vector2(0, to);
            Face.Modulate = new Color(glow, glow, glow);
            return;
        }
        motion = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        motion.TweenProperty(Face, "position", new Vector2(0, to), time);
        motion.TweenProperty(Face, "modulate", new Color(glow, glow, glow), time);
    }

    /// <summary>The moving part of a button: its cloth, under whatever it holds.</summary>
    public sealed partial class FaceOf(KitButton of) : Control
    {
        public override void _Draw()
        {
            if (of.casts) of.Shadow(this);
            of.Cloth(this);
        }
    }
}
