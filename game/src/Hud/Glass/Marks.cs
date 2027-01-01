using System;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>How far along something is, or how much there is of it: a rounded bar, 17 high. <see cref="Need"/> colours it as a need is.</summary>
public sealed partial class Bar : Control
{
    static Color C(string hex) => Color.FromHtml(hex);
    static readonly Glaze Track = new(new Color(C("#17324d"), 1).Lerp(Colors.White, 0.74f), C("#17324d").Lerp(Colors.White, 0.82f), Radius: 9, Shadow: 0, Rim: 0, Reach: 0);
    static Glaze Fill(string top, string foot) => new(C(top), C(foot), Radius: 9, Shadow: 0, Rim: 0.35f, Reach: 0);
    static readonly Glaze Green = Fill("#8fe070", "#4db845"), Yellow = Fill("#ffe071", "#efb52a"), Orange = Fill("#ffb469", "#f07a24"), Blue = Fill("#8fb9e8", "#4a7fc4");

    readonly GlassPart track = new(Track), fill = new(Green);
    float share = -1, shown;
    Tween? motion;

    public Bar(float high = 17)
    {
        CustomMinimumSize = new Vector2(40, high);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(track);
        AddChild(fill);
    }

    public Bar() : this(17) { }

    /// <summary>0..1; it slides there.</summary>
    public float Share
    {
        get => share;
        set
        {
            value = Mathf.Clamp(value, 0, 1);
            if (Mathf.Abs(value - share) < 0.002f) return;
            var first = share < 0;
            share = value;
            motion?.Kill();
            if (first || Kit.Still || !IsInsideTree() || !IsVisibleInTree()) { Lay(value); return; }
            motion = CreateTween();
            motion.TweenMethod(Callable.From<float>(Lay), shown, value, 0.45).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>Green while a need is well, yellow in the middle, orange when it is low.</summary>
    public void Need(bool middling, bool low) => fill.Glaze = low ? Orange : middling ? Yellow : Green;

    /// <summary>Blue: for what is neither good nor bad, a skill, a step.</summary>
    public Bar Plain() { fill.Glaze = Blue; return this; }

    void Lay(float to)
    {
        shown = to;
        track.Size = Size;
        // (Never narrower than its own round ends, unless there is nothing.)
        fill.Visible = to > 0;
        var wide = new Vector2(Mathf.Round(Mathf.Max(Size.Y, Size.X * to)), Size.Y);
        if (fill.Size != wide) fill.Size = wide;
    }

    public override void _Notification(int what) { if (what == NotificationResized && track != null) Lay(shown); }
}

/// <summary>Steps of a few, the next one filled as far as it has come: the level of a skill, a post on its ladder.</summary>
public sealed partial class Pips : Control
{
    const float One = 16, High = 12, Gap = 4;
    static readonly StyleBoxFlat Empty = Fields.Rounded(new Color(Kit.Ink, 0.22f), 4), Full = Fields.Rounded(Color.FromHtml("#3f74bb"), 4);
    readonly int of;
    double share;

    public Pips(int of)
    {
        this.of = of;
        CustomMinimumSize = new Vector2(of * (One + Gap) - Gap, High);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public Pips() : this(5) { }

    /// <summary>How many are done: 2.5 is two, and half of the third.</summary>
    public double Share { get => share; set { if (share == value) return; share = value; QueueRedraw(); } }

    public override void _Draw()
    {
        for (var i = 0; i < of; i++)
        {
            var at = new Rect2(i * (One + Gap), (Size.Y - High) / 2, One, High);
            DrawStyleBox(Empty, at);
            var part = (float)KitRules.Pip(share, i);
            if (part > 0) DrawStyleBox(Full, at with { Size = new Vector2(Mathf.Max(4, One * part), High) });
        }
    }
}

/// <summary>
/// One need: its icon, its name and its bar; when it is low the bar is orange, the name stands beside a warning and the number shows.
/// Low is under 25, and it is well again only from 30 (<see cref="KitRules.IsLow"/>). Pressed, it asks for the best thing for that need.
/// </summary>
public sealed partial class NeedBar : KitButton
{
    readonly string label;
    double value = -1;
    bool low, middling;
    string bound = "", seen = "";
    readonly TextureRect picture, sign;
    readonly Label words, number;
    readonly Bar bar = new();

    public NeedBar(string id, string label)
    {
        Name = id;
        this.label = label;
        Face.AddChild(picture = Kit.Icon(HudIcons.Need(id), 26, Kit.IconInk));
        Face.AddChild(words = Kit.Words(label, 20, 640));
        Face.AddChild(number = Kit.Words("", 19, 680, Kit.LowInk, figures: true));
        Face.AddChild(sign = Kit.Icon("warning", 20, Kit.LowInk));
        Face.AddChild(bar);
        number.HorizontalAlignment = HorizontalAlignment.Right;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    public NeedBar() : this("hunger", "Hunger") { }

    public bool Low => low;

    void Say()
    {
        var tip = KitRules.NeedTip(Name, label, value, bound, seen);
        if (tip != Tip) Tip = tip;
    }

    /// <summary>What the person is at (<c>HudState.Bound</c>), and whether this need is seen to already: its hint says so.</summary>
    public void At(string bound, string seen)
    {
        if (bound == this.bound && seen == this.seen) return;
        (this.bound, this.seen) = (bound, seen);
        Say();
    }

    /// <summary>0..100.</summary>
    public double Value
    {
        get => value;
        set
        {
            value = Math.Clamp(Math.Round(value), 0, 100);
            if (value == this.value) return;
            this.value = value;
            Say();
            number.Text = $"{value:0}";
            low = KitRules.IsLow(value, low);
            middling = KitRules.IsMiddling(value, middling);
            sign.Visible = number.Visible = low;
            words.AddThemeColorOverride("font_color", low ? Kit.LowInk : Kit.Ink);
            bar.Need(middling, low);
            bar.Share = (float)value / 100;
        }
    }

    public override Vector2 _GetMinimumSize() => new(190, 58);

    protected override void Settle()
    {
        base.Settle();
        if (bar == null) return;
        (picture.Position, picture.Size) = (new Vector2(6, Size.Y / 2 - 13), new Vector2(26, 26));
        var left = 42f;
        (words.Position, words.Size) = (new Vector2(left, 3), new Vector2(Size.X - left - 70, 28));
        (number.Position, number.Size) = (new Vector2(Size.X - 46, 3), new Vector2(40, 28));
        (sign.Position, sign.Size) = (new Vector2(Size.X - 68, 7), new Vector2(20, 20));
        (bar.Position, bar.Size) = (new Vector2(left, 34), new Vector2(Size.X - left - 6, 17));
    }

    static readonly StyleBoxFlat Under = Fields.Rounded(new Color(Kit.IconInk, 0.09f), 14);

    public override void _Draw()
    {
        if (IsHovered() || Posed == "hover") DrawStyleBox(Under, new Rect2(Vector2.Zero, Size));
        base._Draw();
    }
}

/// <summary>A household's marks: a coin and the sum, which counts to its new value. Press it for the purse.</summary>
public sealed partial class PurseTag : KitButton
{
    readonly Label words;
    readonly TextureRect coin = Kit.Icon("coins", 24, Kit.Plus);
    double shown = double.NaN;
    Tween? count;

    public PurseTag()
    {
        words = Kit.Words("0", 23, 720, Kit.Plus, figures: true);
        Face.AddChild(coin);
        Face.AddChild(words);
        words.MinimumSizeChanged += () => { UpdateMinimumSize(); Settle(); };
    }

    public double Marks
    {
        set
        {
            if (value == shown) return;
            var from = shown;
            shown = value;
            count?.Kill();
            if (double.IsNaN(from) || Math.Abs(value - from) > 5000 || Kit.Still || !IsVisibleInTree()) { words.Text = Sum(value); return; }
            count = CreateTween();
            count.TweenMethod(Callable.From<double>((v) => words.Text = Sum(v)), from, value, 0.6).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    static string Sum(double marks) => Math.Round(marks).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    public override Vector2 _GetMinimumSize() => new(Mathf.Ceil(words.GetCombinedMinimumSize().X) + 46, 38);

    protected override void Settle()
    {
        base.Settle();
        (coin.Position, coin.Size) = (new Vector2(8, Size.Y / 2 - 12), new Vector2(24, 24));
        words.Position = new Vector2(36, 0);
        words.Size = new Vector2(Size.X - 44, Size.Y);
    }

    static readonly StyleBoxFlat Under = Fields.Rounded(new Color(Kit.IconInk, 0.09f), 19);

    public override void _Draw()
    {
        if (On || IsHovered() || Posed == "hover") DrawStyleBox(Under, new Rect2(Vector2.Zero, Size));
        base._Draw();
    }
}
