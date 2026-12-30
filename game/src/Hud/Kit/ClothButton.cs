using System;
using Godot;

namespace Hearth.Hud.Cloth;

/// <summary>
/// The round button: an icon on a covered button, butter when on. 50 in the menu, 46 for the pace, 52 beside a main
/// action. With a <c>caption</c> its name stands under it and presses it too.
/// </summary>
public sealed partial class ClothButton : KitButton
{
    readonly TextureRect picture;
    readonly Label? caption;
    readonly float size;
    Label? number;
    Patch? patch;

    public ClothButton(string icon, float size, string tip, Action? pressed = null, string? caption = null)
    {
        this.size = size;
        Tip = tip;
        picture = Kit.Icon(icon, Mathf.Round(size * 0.48f), Kit.Ink);
        Face.AddChild(picture);
        if (caption != null)
        {
            this.caption = Kit.Words(caption, 18, 660);
            this.caption.HorizontalAlignment = HorizontalAlignment.Center;
            Face.AddChild(this.caption);
        }
        if (pressed != null) Pressed += pressed;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public ClothButton() : this("x", 46, "Close") { }

    public string Icon { set => picture.Texture = HudIcons.Get(value); }
    /// <summary>A small figure on a patch at its lower right (which floor); empty for none.</summary>
    public string Number
    {
        set
        {
            if (number == null)
            {
                if (value.Length == 0) return;
                Face.AddChild(patch = new Patch { MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(24, 24), Position = new Vector2(size - 19, size - 21) });
                patch.AddChild(number = Kit.Words("", 18, 700, Kit.Ink, figures: true));
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.VerticalAlignment = VerticalAlignment.Center;
                number.Size = new Vector2(24, 24);
            }
            number.Text = value;
            patch!.Visible = value.Length > 0;
        }
    }

    sealed partial class Patch : Control
    {
        public override void _Draw()
        {
            DrawCircle(Size / 2, 13, Kit.Ink, true, -1, true);
            DrawCircle(Size / 2, 11.5f, Kit.Linen, true, -1, true);
        }
    }

    public string Caption { get => caption?.Text ?? ""; set { if (caption != null) caption.Text = value; } }

    // (Named buttons stand in columns of 74, whatever their names' widths.)
    public override Vector2 _GetMinimumSize() => caption == null ? new Vector2(size, size) : new Vector2(Mathf.Max(74, caption.GetCombinedMinimumSize().X + 6), size + 28);

    Vector2 Middle => new(Size.X / 2, caption == null ? Size.Y / 2 : size / 2);

    protected override void Settle()
    {
        base.Settle();
        var side = picture.CustomMinimumSize.X;
        picture.Size = new Vector2(side, side);
        picture.Position = (Middle - picture.Size / 2).Round();
        if (caption == null) return;
        caption.Size = new Vector2(Size.X, 24);
        caption.Position = new Vector2(0, size + 1);
    }

    protected override void Restyle()
    {
        picture.SelfModulate = Disabled ? Kit.OffInk : Kit.Ink;
        caption?.AddThemeColorOverride("font_color", Disabled ? Kit.OffInk : Kit.Ink);
    }

    static void Round(CanvasItem on, string name, Vector2 middle, float across, Color? tint = null) =>
        on.DrawTextureRect(Kit.Picture(name), new Rect2(middle - new Vector2(across, across) / 2, across, across), false, tint);

    internal static void RoundRing(CanvasItem on, Vector2 middle, float size)
    {
        var across = size * 82 / 64;
        Round(on, "button/focus_round", middle + new Vector2(0, 1.5f), across, Kit.Ink);
        Round(on, "button/focus_round", middle, across, Kit.Butter);
    }

    protected override void Ring(CanvasItem on) => RoundRing(on, Middle, size);
    protected override void Shadow(CanvasItem on) => Round(on, "button/button_shadow", Middle, size * 84 / 64);
    protected override void Cloth(CanvasItem on) => Round(on, "button/button", Middle, size, Lit(Disabled ? Kit.Off : On ? Kit.Butter : Kit.ButtonCloth));

    /// <summary>The picture only darkens, so the light on the button's shoulder is in its colour.</summary>
    static Color Lit(Color cloth)
    {
        var light = cloth.Lerp(Colors.White, 0.15f) * 1.05f;
        return new Color(Mathf.Min(1, light.R), Mathf.Min(1, light.G), Mathf.Min(1, light.B), cloth.A);
    }
}

/// <summary>Named round buttons sewn onto a tape (the menu, build mode's tools).</summary>
public sealed partial class ButtonTape : Container
{
    /// <summary>How far down the buttons the tape begins.</summary>
    const float Top = 40;
    const float Ends = 6;

    public ButtonTape()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
    }

    public ClothButton Add(string icon, string caption, string tip, Action pressed, float size = 50)
    {
        var button = new ClothButton(icon, size, tip, pressed, caption) { Name = caption + "Button" };
        AddChild(button);
        return button;
    }

    public override Vector2 _GetMinimumSize()
    {
        float wide = Ends * 2, high = 0;
        foreach (var child in GetChildren())
            if (child is Control { Visible: true } c) (wide, high) = (wide + c.GetCombinedMinimumSize().X, Mathf.Max(high, c.GetCombinedMinimumSize().Y));
        return new Vector2(wide, high);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationSortChildren) return;
        var x = Ends;
        foreach (var child in GetChildren())
            if (child is Control { Visible: true } c)
            {
                var size = c.GetCombinedMinimumSize();
                FitChildInRect(c, new Rect2(x, 0, size));
                x += size.X;
            }
        QueueRedraw();
    }

    public override void _Draw() => Surface.Tape(this, new Rect2(0, Top, Size.X, Size.Y - Top));
}
