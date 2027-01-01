using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>
/// What every pressable part has in common: a little larger and brighter under the pointer, a dip while pressed, a blue ring when
/// the keyboard is on it, and one look for "on" and for greyed out. A part says what glass it is made of in <see cref="Look"/> (or
/// draws itself in <see cref="Paint"/>), and puts what it holds into <see cref="Face"/>.
/// </summary>
// (A TextureButton without textures: a button that draws nothing of its own and takes the size it is told.)
public abstract partial class KitButton : TextureButton
{
    /// <summary>What moves with the pointer: the glass and all that is on it.</summary>
    protected readonly FaceOf Face;
    float large = 1, light = 1;
    Tween? motion;
    string reason = "", tip = "";

    protected KitButton()
    {
        FocusMode = FocusModeEnum.All;
        ButtonDown += () => (down, since) = (this, Time.GetTicksMsec());
        // (Else it takes the size of the textures it does not have.)
        IgnoreTextureSize = true;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Face = new FaceOf(this) { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(Face);
        ButtonUp += () => { if (!Nav.On && IsInsideTree()) ReleaseFocus(); };
    }

    static KitButton? down;
    static ulong since;
    /// <summary>
    /// A button is pressed and not let go of yet. Whoever makes its panel anew now takes the press away from the player, so the screen waits
    /// for the hand (<see cref="GameHud"/>), be it on the mouse, a key or the pad. Asked of the button itself: one that was hidden or freed
    /// meanwhile holds nothing up, nor does one whose window is no longer in use, or one held for longer than a press takes.
    /// </summary>
    public static bool Held => down is { } one && IsInstanceValid(one) && one.IsVisibleInTree() && one.ButtonPressed && Time.GetTicksMsec() - since < Longest;
    const ulong Longest = 3000;
    /// <summary>
    /// The press is given up, as the screen goes on without the hand: held for too long, or the window is no longer in use. Whatever stands
    /// there when the hand lets go is not pressed by it: some buttons stay and are filled with something else.
    /// </summary>
    public static void LetGo()
    {
        // (A button that is greyed out forgets that it was pressed: the engine has no other way to say so.)
        if (down is { } one && IsInstanceValid(one) && one.ButtonPressed && !one.Disabled) { one.Disabled = true; one.Disabled = false; }
        down = null;
    }

    static KitButton? down;
    static ulong since;
    /// <summary>
    /// A button is pressed and not let go of yet. Whoever makes its panel anew now takes the press away from the player, so the screen waits
    /// for the hand (<see cref="GameHud"/>), be it on the mouse, a key or the pad. Asked of the button itself: one that was hidden or freed
    /// meanwhile holds nothing up, nor does one whose window is no longer in use, or one held for longer than a press takes.
    /// </summary>
    public static bool Held => down is { } one && IsInstanceValid(one) && one.IsVisibleInTree() && one.ButtonPressed && Time.GetTicksMsec() - since < Longest;
    const ulong Longest = 3000;
    /// <summary>
    /// The press is given up, as the screen goes on without the hand: held for too long, or the window is no longer in use. Whatever stands
    /// there when the hand lets go is not pressed by it: some buttons stay and are filled with something else.
    /// </summary>
    public static void LetGo()
    {
        // (A button that is greyed out forgets that it was pressed: the engine has no other way to say so.)
        if (down is { } one && IsInstanceValid(one) && one.ButtonPressed && !one.Disabled) { one.Disabled = true; one.Disabled = false; }
        down = null;
    }

    /// <summary>The glass it is made of in the state it is in; null: none, and <see cref="Paint"/> draws what there is.</summary>
    protected virtual Glaze? Look() => null;
    /// <summary>Where its glass is, when not all of it.</summary>
    protected virtual Rect2 Pressed_ => new(Vector2.Zero, Size);
    /// <summary>Draws a part that is not glass.</summary>
    protected virtual void Paint(CanvasItem on) { }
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

    /// <summary>Green: chosen, open, running.</summary>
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
        Dress();
    }

    void Dress()
    {
        Face.Glass(Look(), Pressed_);
        Face.QueueRedraw();
    }

    public override void _Pressed() => Kit.Pressed(this);

    public override void _EnterTree() => Nav.Changed += Ringed;
    public override void _ExitTree() => Nav.Changed -= Ringed;
    void Ringed() { if (HasFocus()) QueueRedraw(); }

    // (A size given before it is in the tree is told to nobody.)
    public override void _Notification(int what)
    {
        // (The wheel over one that stands by itself is not for the camera behind it either; in a panel or a list it goes on to that.)
        if (what == NotificationEnterTree) MouseForcePassScrollEvents = Surface.Under(this);
        if (what is (int)NotificationResized or (int)NotificationReady && Face != null) Settle();
    }

    /// <summary>
    /// The least size of what is on the face. (The face is asked as well: the engine passes a change upwards only through parts whose size
    /// is known, and with the face left out the part kept the width of its last words.)
    /// </summary>
    protected Vector2 Least(Control inside)
    {
        Face.GetCombinedMinimumSize();
        return inside.GetCombinedMinimumSize();
    }

    /// <summary>The face takes the size of the part.</summary>
    protected virtual void Settle()
    {
        Face.Size = Size;
        Face.PivotOffset = Size / 2;
        QueueRedraw();
        Dress();
    }

    /// <summary>How far the ring stands out round its part.</summary>
    public const int Out = 6;

    /// <summary>The ring of the keyboard, round a rectangle.</summary>
    public static void Ring(CanvasItem on, Rect2 at, float radius)
    {
        on.DrawStyleBox(Line(Kit.White, Out, radius + Out), at.Grow(Out));
        on.DrawStyleBox(Line(Kit.Focus, 3, radius + 5), at.Grow(5));
    }

    static readonly Dictionary<(Color, int, int), StyleBoxFlat> lines = new();
    static StyleBoxFlat Line(Color colour, int wide, float radius)
    {
        var key = (colour, wide, (int)radius);
        if (lines.TryGetValue(key, out var had)) return had;
        var box = new StyleBoxFlat { DrawCenter = false, BorderColor = colour, CornerDetail = 12, AntiAliasingSize = 0.8f };
        box.SetBorderWidthAll(wide);
        box.SetCornerRadiusAll((int)radius);
        return lines[key] = box;
    }

    /// <summary>(The engine asks for this whenever the pointer comes, goes or presses.)</summary>
    public override void _Draw()
    {
        var mode = GetDrawMode();
        var pressed = mode is DrawMode.Pressed or DrawMode.HoverPressed || Posed == "pressed";
        if (Nav.On && HasFocus() || Posed == "focused")
        {
            var at = Pressed_;
            Ring(this, at, Mathf.Min(Look()?.Radius ?? 12, Mathf.Min(at.Size.X, at.Size.Y) / 2));
        }
        // (A wide one grows by as much as a small one, not by as much of itself.)
        var by = 3 / Mathf.Max(40, Size.X) ;
        var (to, glow) = Disabled ? (1f, 1f) : pressed ? (1 - by * 1.3f, 0.93f) : IsHovered() || Posed == "hover" ? (1 + by, 1.06f) : (1f, 1f);
        if (Kit.Still) to = 1;
        if (to == large && glow == light) return;
        (large, light) = (to, glow);
        motion?.Kill();
        if (pressed || !IsInsideTree() || Posed != null)
        {
            Face.Scale = Vector2.One * to;
            Face.Modulate = new Color(glow, glow, glow);
            return;
        }
        motion = CreateTween().SetParallel().SetTrans(Kit.Still ? Tween.TransitionType.Linear : Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        motion.SetIgnoreTimeScale();
        motion.TweenProperty(Face, "scale", Vector2.One * to, 0.14f);
        motion.TweenProperty(Face, "modulate", new Color(glow, glow, glow), 0.1f).SetTrans(Tween.TransitionType.Linear);
    }

    /// <summary>The moving part of a button: its glass, under whatever it holds.</summary>
    public sealed partial class FaceOf : Control
    {
        readonly KitButton of;
        /// <summary>(A child, so that what a part draws itself keeps the ordinary material.)</summary>
        GlassPart? glass;

        public FaceOf(KitButton of) => this.of = of;
        public FaceOf() : this(null!) { }

        internal void Glass(Glaze? skin, Rect2 at)
        {
            if (skin is not { } made) { if (glass != null) glass.Visible = false; return; }
            if (glass == null)
            {
                AddChild(glass = new GlassPart());
                MoveChild(glass, 0);
            }
            glass.Visible = true;
            (glass.Position, glass.Size, glass.Glaze) = (at.Position, at.Size, made);
        }

        public override void _Draw() => of.Paint(this);
    }
}

/// <summary>A bare piece of glass, as large as it is told, for a part to stand on.</summary>
public sealed partial class GlassPart : Control
{
    Glaze skin = Glaze.Panel;

    public GlassPart(Glaze skin)
    {
        this.skin = skin;
        MouseFilter = MouseFilterEnum.Ignore;
        Material = Pane.Material;
        Pane.Dress(this, Size, skin);
    }

    public GlassPart() : this(Glaze.Panel) { }

    /// <summary>It is what the rest of its part lies on (<see cref="Pane.IGround"/>), not a piece that lies there.</summary>
    public bool Ground { get; init; }

    public Glaze Glaze
    {
        get => skin;
        set
        {
            if (skin == value) return;
            skin = value;
            Pane.Dress(this, Size, skin);
            QueueRedraw();
        }
    }

    public override void _Notification(int what)
    {
        // (A size given before it is in the tree is told to nobody.)
        if (what is not ((int)NotificationResized or (int)NotificationEnterTree)) return;
        Pane.Dress(this, Size, skin);
        QueueRedraw();
    }

    public override void _Draw() => Pane.Draw(this, Size, skin);
}
