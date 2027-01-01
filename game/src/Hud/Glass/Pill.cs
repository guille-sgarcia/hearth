using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>
/// The pill: glass with an icon, words, a second word and small buttons, as wide as what it holds. <c>new Pill("Talk") { Icon = "chats" }</c>,
/// then <c>Pressed</c>. <c>Kit.Green</c> as its ground makes it the main answer, <c>Kit.Low</c> a warning. <see cref="Plain"/>: only read.
/// </summary>
public partial class Pill : KitButton
{
    readonly HBoxContainer row;
    readonly Label words, note;
    readonly List<MiniButton> buttons = new();
    readonly List<Control> extras = new();
    TextureRect? icon;
    Color cloth;
    string iconName = "";
    float high = 44, iconSize = 24, most, bare;
    bool warn;

    /// <param name="ground"><c>Kit.Clear</c>, <c>Kit.Green</c>, <c>Kit.Low</c> or <c>Kit.Off</c>.</param>
    /// <param name="size">20/640 on a row or an offer, 24/750 for a name, 25/760 for a low need.</param>
    public Pill(string text, Color ground, int size = 20, int weight = 640, bool figures = false)
    {
        cloth = ground;
        row = Kit.Row(10);
        row.Alignment = BoxContainer.AlignmentMode.Begin;
        words = Kit.Words(text, size, weight, figures: figures);
        note = Kit.Words("", 18, 540);
        note.Visible = false;
        words.Visible = text.Length > 0;
        row.AddChild(words);
        row.AddChild(note);
        Face.AddChild(row);
        row.MinimumSizeChanged += () => { UpdateMinimumSize(); Settle(); };
        Restyle();
    }

    public Pill(string text) : this(text, Kit.Clear) { }
    public Pill() : this("", Kit.Clear) { }

    /// <summary>What it says. One line; see <see cref="Most"/>.</summary>
    public string Text
    {
        get => words.Text;
        set
        {
            if (words.Text == value) return;
            words.Text = value;
            words.Visible = value.Length > 0;
            Fit();
        }
    }

    /// <summary>A second, smaller word after it: a place, a price, "1 of 7".</summary>
    public string Note
    {
        get => note.Text;
        set
        {
            if (note.Text == value) return;
            note.Text = value;
            note.Visible = value.Length > 0;
            Fit();
        }
    }

    /// <summary>The first word is never wider than this; what is cut stands in the tooltip.</summary>
    public float Most { get => most; set { most = value; Fit(); } }

    void Fit()
    {
        if (most > 0) Kit.Trim(words, most);
    }

    /// <summary>An icon of game/ui/icons before the words; empty for none.</summary>
    public string Icon
    {
        get => iconName;
        set
        {
            if (iconName == value) return;
            iconName = value;
            // (Out of the row at once: one that is changed twice in a frame would show both till its end.)
            if (icon != null)
            {
                row.RemoveChild(icon);
                icon.QueueFree();
                icon = null;
            }
            if (value.Length > 0)
            {
                row.AddChild(icon = Kit.Icon(value, iconSize, Words));
                row.MoveChild(icon, 0);
            }
        }
    }

    public float IconSize { get => iconSize; set { iconSize = value; if (icon != null) icon.CustomMinimumSize = new Vector2(value, value); } }

    /// <summary>44 for rows and offers, 46 in toolbars, 52 to 54 for a name, the main action and a low need.</summary>
    public float High { get => high; set { high = value; UpdateMinimumSize(); } }

    /// <summary>What it is made of: <c>Kit.Clear</c>, <c>Kit.Green</c>, <c>Kit.Low</c>, <c>Kit.Off</c>.</summary>
    public Color Ground { get => cloth; set { if (cloth == value) return; cloth = value; Again(); } }

    /// <summary>Something low or wrong: orange whatever its ground. Put the warning icon and a word on it as well.</summary>
    public bool Warn { get => warn; set { if (warn == value) return; warn = value; Again(); } }

    /// <summary>The space at its two ends; 0 is the usual 20 (22 from 52 high).</summary>
    public float Pad { get => bare; set { bare = value; UpdateMinimumSize(); Settle(); } }

    /// <summary>Without glass of its own, on something that is glass already; under the pointer a pale ground shows.</summary>
    public bool Bare { get; init; }

    /// <summary>Only read, never pressed: the pointer goes through it.</summary>
    public Pill Plain()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        return this;
    }

    /// <summary>A small button at its end: 44 by 44, no ground.</summary>
    public MiniButton Add(string icon, string tip, Action pressed)
    {
        var button = new MiniButton(icon, Words) { Tip = tip, Name = tip.Split(' ')[0] };
        button.Pressed += pressed;
        buttons.Add(button);
        row.AddChild(button);
        Settle();
        UpdateMinimumSize();
        return button;
    }

    /// <summary>Anything else on the label, after its words: a key cap, a second icon.</summary>
    public void Add(Control part, bool first = false)
    {
        part.MouseFilter = MouseFilterEnum.Ignore;
        extras.Add(part);
        row.AddChild(part);
        if (first) row.MoveChild(part, 0);
        else foreach (var b in buttons) row.MoveChild(b, -1);
    }

    /// <summary>The colour words and icons have on it now.</summary>
    public Color Words => Disabled ? Kit.OffInk : Bright ? Kit.White : Kit.Ink;
    bool Bright => !Disabled && !Bare && (On || cloth == Kit.Green) && !(warn && !On);

    float Ends => bare > 0 ? bare : high >= 52 ? 22 : 20;
    // (A small button has air of its own round its icon.)
    float End => buttons.Any((b) => b.Visible) ? 4 : Ends;

    public override Vector2 _GetMinimumSize() => new(Mathf.Ceil(row.GetCombinedMinimumSize().X + Ends + End), high);

    protected override void Settle()
    {
        base.Settle();
        // (Its words stand by the middle of the cloth. A row in a column is as wide as the widest: they stay at the start.)
        row.Position = new Vector2(Ends, 0);
        row.Size = new Vector2(Size.X - Ends - End, Size.Y);
    }

    protected override void Restyle()
    {
        var colour = Words;
        words.AddThemeColorOverride("font_color", colour);
        note.AddThemeColorOverride("font_color", new Color(colour, 0.86f));
        Kit.Lit(words, Bright);
        Kit.Lit(note, Bright);
        if (icon != null)
        {
            icon.SelfModulate = colour;
            Kit.Lit(icon, Bright);
        }
        foreach (var b in buttons) b.Colour = colour;
        // (These have colours of their own.)
        foreach (var part in extras) part.Modulate = new Color(1, 1, 1, Disabled ? 0.55f : 1);
    }

    static readonly StyleBoxFlat Under = Fields.Rounded(new Color(Kit.IconInk, 0.09f), 20);

    public override void _Draw()
    {
        if (Bare && (IsHovered() || On)) DrawStyleBox(Under, new Rect2(Vector2.Zero, Size));
        base._Draw();
    }

    protected override Glaze? Look()
    {
        if (Bare) return null;
        var skin = Kit.GlazeOf(Disabled ? Kit.Off : On ? Kit.Green : warn ? Kit.Low : cloth);
        // (Two lines of words want corners, not ends.)
        return high > 60 ? skin with { Radius = 26 } : skin;
    }
}

/// <summary>A button on a label or a sheet: an icon of 22 in 44 by 44, with a pale disc behind it under the pointer.</summary>
public sealed partial class MiniButton : KitButton
{
    readonly TextureRect picture;

    public MiniButton(string icon, Color colour)
    {
        CustomMinimumSize = new Vector2(44, 44);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        picture = Kit.Icon(icon, 22, colour);
        picture.Position = new Vector2(11, 11);
        picture.Size = new Vector2(22, 22);
        Face.AddChild(picture);
        Kit.Lit(picture, colour == Kit.White);
    }

    public MiniButton() : this("x", Kit.Ink) { }

    public Color Colour { set { picture.SelfModulate = value; Kit.Lit(picture, value == Kit.White); } }
    public string Icon { set => picture.Texture = HudIcons.Get(value); }
    public bool Flip { set => picture.FlipV = value; }

    protected override void Settle()
    {
        base.Settle();
        picture.Position = (Size - new Vector2(22, 22)) / 2;
    }

    protected override Rect2 Pressed_ => new(Size / 2 - new Vector2(18, 18), 36, 36);

    static readonly Glaze Chosen = Glaze.On with { Shadow = 0.3f, Reach = 5 };
    protected override Glaze? Look() => On ? Chosen : null;

    public override void _Draw()
    {
        if (IsHovered() && !Disabled && !On) DrawCircle(Size / 2, 18, new Color(picture.SelfModulate == Kit.White ? Kit.White : Kit.IconInk, 0.16f), true, -1, true);
        base._Draw();
    }
}

/// <summary>A key as it stands on the keyboard: "E".</summary>
public sealed partial class KeyCap : PanelContainer
{
    readonly Label key;

    public KeyCap(string name, Color colour)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        CustomMinimumSize = new Vector2(26, 26);
        var box = new StyleBoxFlat { DrawCenter = false, BorderColor = colour, ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 0, ContentMarginBottom = 0, AntiAliasingSize = 0.7f };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(6);
        AddThemeStyleboxOverride("panel", box);
        key = Kit.Words(name, 18, 700, colour);
        key.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(key);
    }

    public KeyCap() : this("E", Kit.Ink) { }

    public string Key { get => key.Text; set => key.Text = value; }
}
