using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Hud.Cloth;

/// <summary>
/// The woven label: a strip of someone's wool, or undyed for a thing, with an icon, words, a second word and small buttons.
/// It is as wide as what it holds. <c>new WovenLabel("Talk", Kit.Wool("lake")) { Icon = "chats" }</c>, then <c>Pressed</c>;
/// <see cref="Plain"/> makes it a label that is only read.
/// </summary>
public partial class WovenLabel : KitButton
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

    /// <param name="cloth">Its colour: <c>Kit.Wool(name)</c>, <c>Kit.Undyed</c>, <c>Kit.Town</c>, or <c>Kit.Night</c> for "Not now".</param>
    /// <param name="size">20/640 on a row or an offer, 24/750 for a name, 25/760 for a low need.</param>
    public WovenLabel(string text, Color cloth, int size = 20, int weight = 640, bool figures = false)
    {
        this.cloth = cloth;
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

    public WovenLabel() : this("", Kit.Undyed) { }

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
            icon?.QueueFree();
            icon = null;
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

    /// <summary>The colour of its cloth.</summary>
    public Color Ground { get => cloth; set { if (cloth == value) return; cloth = value; Again(); } }

    /// <summary>The striped hem of something low or wrong. Use it with <c>Kit.Low</c>, the warning icon and a word.</summary>
    public bool Warn { get => warn; set { if (warn == value) return; warn = value; Again(); } }

    /// <summary>The space at its two ends; 0 is the usual 20 (22 from 52 high).</summary>
    public float Pad { get => bare; set { bare = value; UpdateMinimumSize(); Settle(); } }

    /// <summary>Only read, never pressed: the pointer goes through it.</summary>
    public WovenLabel Plain()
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
    public Color Words => Disabled ? Kit.OffInk : Kit.On(On ? Kit.Butter : cloth);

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
        if (icon != null) icon.SelfModulate = colour;
        foreach (var b in buttons) b.Colour = colour;
        // (These have colours of their own.)
        foreach (var part in extras) part.Modulate = new Color(1, 1, 1, Disabled ? 0.55f : 1);
    }

    protected override void Shadow(CanvasItem on)
    {
        var at = new Rect2(Vector2.Zero, Size);
        Kit.Draw(on, "cloth/shadow_label", new Rect2(at.Position + new Vector2(-10, -4), at.Size + new Vector2(20, 20)));
        on.DrawRect(new Rect2(at.Position + new Vector2(0, 2), at.Size), Kit.Under);
    }

    protected override void Cloth(CanvasItem on)
    {
        var ground = Disabled ? Kit.Off : On ? Kit.Butter : cloth;
        var at = new Rect2(Vector2.Zero, Size);
        if (ground == Kit.Night) { Caption.Night(on, at, 0.8f); return; }
        // (Why is a plain cut of red cloth: no weave, no hem.)
        if (ground == Kit.Why) { on.DrawRect(at, ground); return; }
        Kit.Draw(on, "cloth/label_weave", at, ground);
        if (warn && !Disabled) Kit.Draw(on, "cloth/label_warn_hem", at, Kit.Ink);
        else Kit.Draw(on, "cloth/label_hem", at, Kit.HemOn(ground));
    }
}

/// <summary>A button on a label or a sheet: an icon of 22 in 44 by 44, with a pale circle behind it under the pointer.</summary>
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
    }

    public MiniButton() : this("x", Kit.Ink) { }

    public Color Colour { set => picture.SelfModulate = value; }
    public string Icon { set => picture.Texture = HudIcons.Get(value); }
    public bool Flip { set => picture.FlipV = value; }

    protected override void Shadow(CanvasItem on) { }
    protected override void Settle()
    {
        base.Settle();
        picture.Position = (Size - new Vector2(22, 22)) / 2;
    }

    protected override void Ring(CanvasItem on) => ClothButton.RoundRing(on, Size / 2, 40);

    protected override void Cloth(CanvasItem on)
    {
        if (On) on.DrawCircle(Size / 2, 18, Kit.Butter, true, -1, true);
    }

    public override void _Draw()
    {
        if (IsHovered() && !Disabled) DrawCircle(Size / 2, 18, new Color(picture.SelfModulate == Kit.Ink ? Kit.Soft : Kit.Cream, 0.18f), true, -1, true);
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
        box.SetCornerRadiusAll(4);
        AddThemeStyleboxOverride("panel", box);
        key = Kit.Words(name, 18, 700, colour);
        key.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(key);
    }

    public KeyCap() : this("E", Kit.Ink) { }

    public string Key { get => key.Text; set => key.Text = value; }
}
