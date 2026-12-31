using System;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>
/// The round button: an icon on a disc of glass, green and its icon white when on. 58 in the bars, 46 in panels. With a
/// <c>caption</c> its name stands under it and presses it too. <see cref="Marked"/> puts an orange dot on it: something new.
/// </summary>
public sealed partial class RoundButton : KitButton
{
    readonly TextureRect picture;
    readonly Label? caption;
    readonly float size;
    Label? number;
    Control? patch, dot;

    public RoundButton(string icon, float size, string tip, Action? pressed = null, string? caption = null)
    {
        this.size = size;
        Tip = tip;
        picture = Kit.Icon(icon, Mathf.Round(size * 0.5f), Kit.IconInk);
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

    public RoundButton() : this("x", 46, "Close") { }

    public string Icon { set => picture.Texture = HudIcons.Get(value); }

    /// <summary>Something new waits behind it. Say what in the <see cref="KitButton.Tip"/>.</summary>
    public bool Marked
    {
        get => dot is { Visible: true };
        set
        {
            if (Marked == value) return;
            if (dot == null)
            {
                Face.AddChild(dot = new Control { MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(18, 18), Position = new Vector2(Middle.X + size * 0.5f - 17, 0) });
                dot.Draw += () =>
                {
                    dot.DrawCircle(new Vector2(9, 9), 9, Kit.White, true, -1, true);
                    dot.DrawCircle(new Vector2(9, 9), 6.5f, Kit.News, true, -1, true);
                };
            }
            dot.Visible = value;
        }
    }

    void FitNumber()
    {
        if (patch == null) return;
        (patch.Size, patch.Position, number!.Size) = (Disc, new Vector2(size + 3, size + 2) - Disc, Disc);
        patch.QueueRedraw();
    }

    // (As large as its figure needs when the letters are larger.)
    static Vector2 Disc => Vector2.One * Mathf.Round(24 * Mathf.Max(1, (float)Menu.Prefs.Now.TextSize));

    /// <summary>A small figure at its lower right (which floor); empty for none.</summary>
    public string Number
    {
        set
        {
            if (number == null)
            {
                if (value.Length == 0) return;
                Face.AddChild(patch = new Control { MouseFilter = MouseFilterEnum.Ignore });
                patch.Draw += () =>
                {
                    patch!.DrawCircle(Disc / 2, Disc.X / 2, Kit.White, true, -1, true);
                    patch.DrawCircle(Disc / 2, Disc.X / 2 - 2, Kit.IconInk, true, -1, true);
                };
                patch.AddChild(number = Kit.Words("", 18, 700, Kit.White, figures: true));
                // (Larger letters come after the figure.)
                number.MinimumSizeChanged += FitNumber;
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.VerticalAlignment = VerticalAlignment.Center;
            }
            number.Text = value;
            FitNumber();
            patch!.Visible = value.Length > 0;
        }
    }

    public string Caption { get => caption?.Text ?? ""; set { if (caption != null) caption.Text = value; } }

    // (Named buttons stand in columns of 74, whatever their names' widths.)
    public override Vector2 _GetMinimumSize() => caption == null ? new Vector2(size, size) : new Vector2(Mathf.Max(74, caption.GetCombinedMinimumSize().X + 6), size + 28);

    Vector2 Middle => new(Mathf.Max(Size.X, size) / 2, caption == null ? Mathf.Max(Size.Y, size) / 2 : size / 2);
    protected override Rect2 Pressed_ => new(Middle - new Vector2(size, size) / 2, size, size);
    protected override Glaze? Look() => Disabled ? Glaze.Off : On ? Glaze.On : Glaze.Button;

    protected override void Settle()
    {
        base.Settle();
        FitNumber();
        var side = picture.CustomMinimumSize.X;
        picture.Size = new Vector2(side, side);
        picture.Position = (Middle - picture.Size / 2).Round();
        if (caption == null) return;
        caption.Size = new Vector2(Size.X, 24);
        caption.Position = new Vector2(0, size + 1);
    }

    protected override void Restyle()
    {
        picture.SelfModulate = Disabled ? new Color(Kit.OffInk, 0.6f) : On ? Kit.White : Kit.IconInk;
        Kit.Lit(picture, On && !Disabled);
        caption?.AddThemeColorOverride("font_color", Disabled ? Kit.OffInk : Kit.Ink);
    }
}

/// <summary>
/// The rounded bar that round buttons stand on, as at the lower and the upper right. <c>tray.Add("heart", "Needs (N)", open)</c>;
/// <see cref="Part"/> puts a thin line between two groups.
/// </summary>
public sealed partial class Tray : Surface
{
    readonly HBoxContainer row = Kit.Row(9);
    static readonly Glaze Made = Glaze.Panel with { Radius = 39 };

    public Tray() : base(11, 10) => AddChild(row);

    protected override Glaze Look => Made;

    public RoundButton Add(string icon, string name, string tip, Action pressed, float size = 58)
    {
        var button = new RoundButton(icon, size, tip, pressed) { Name = name + "Button" };
        row.AddChild(button);
        return button;
    }

    public void Part() => row.AddChild(new ColorRect { Color = Kit.Line, CustomMinimumSize = new Vector2(2, 36), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
}
