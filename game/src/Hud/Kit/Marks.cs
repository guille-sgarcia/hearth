using System;
using Godot;

namespace Hearth.Hud.Cloth;

/// <summary>
/// One need: its icon and a bar, or, when it is low, an orange block with the triangle and the number. Its place in the
/// row stays the same. Low is under 25, and it is a bar again only from 30 (<see cref="KitRules.IsLow"/>). Pressed, it asks
/// for the best thing for that need.
/// </summary>
public sealed partial class NeedMark : KitButton
{
    readonly string icon;
    readonly string label;
    double value = -1;
    float shown = -1;
    bool low;
    readonly TextureRect picture, sign;
    readonly Label number;
    Tween? motion;

    public NeedMark(string id, string label)
    {
        Name = id;
        this.label = label;
        icon = HudIcons.Need(id);
        Face.AddChild(sign = Kit.Icon("warning", 20, Kit.Ink));
        Face.AddChild(picture = Kit.Icon(icon, 22, Kit.Ink));
        Face.AddChild(number = Kit.Words("", 21, 780, Kit.Ink, figures: true));
        sign.Visible = number.Visible = false;
    }

    public NeedMark() : this("hunger", "Hunger") { }

    public bool Low => low;

    /// <summary>What pressing it has them do, as its hint says it.</summary>
    string Ask => Name.ToString() switch
    {
        "hunger" => "eat", "energy" => "rest", "fun" => "have some fun", "hygiene" => "wash",
        "social" => "find company", "comfort" => "get comfortable", "purpose" => "do something useful", _ => "",
    };

    /// <summary>0..100. The bar slides there; going low swells once.</summary>
    public double Value
    {
        get => value;
        set
        {
            value = Math.Clamp(Math.Round(value), 0, 100);
            if (value == this.value) return;
            var first = this.value < 0;
            this.value = value;
            Tip = Ask.Length > 0 ? $"{label} {value:0} · press to {Ask}" : $"{label} {value:0}";
            number.Text = $"{value:0}";
            var now = KitRules.IsLow(value, low);
            if (now != low || first) Turn(now, first);
            motion?.Kill();
            if (first || Kit.Still || !IsVisibleInTree()) { Fill((float)value); return; }
            motion = CreateTween();
            motion.TweenMethod(Callable.From<float>(Fill), shown, (float)value, 0.45).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    void Fill(float to)
    {
        // (Under half a unit of the bar nobody sees, so it is not drawn again.)
        var moved = Mathf.Round(to * 0.78f) != Mathf.Round(shown * 0.78f);
        shown = to;
        if (moved) Face.QueueRedraw();
    }

    void Turn(bool to, bool first)
    {
        low = to;
        sign.Visible = number.Visible = low;
        UpdateMinimumSize();
        Settle();
        if (!low || first || Kit.Still || !IsInsideTree()) return;
        OffsetTransformEnabled = true;
        OffsetTransformPivotRatio = new Vector2(0.5f, 0.5f);
        var swell = CreateTween().SetTrans(Tween.TransitionType.Sine);
        swell.TweenProperty(this, "offset_transform_scale", new Vector2(1.12f, 1.12f), 0.2);
        swell.TweenProperty(this, "offset_transform_scale", Vector2.One, 0.2);
    }

    // The icon, 7 and the bar of 46 by 14; low: a block as high as the tape.
    public override Vector2 _GetMinimumSize() => low ? new Vector2(74 + number.GetCombinedMinimumSize().X, 32) : new Vector2(75, 32);

    protected override void Settle()
    {
        base.Settle();
        if (number == null) return;
        var middle = Size.Y / 2;
        sign.Position = new Vector2(9, middle - 10);
        sign.Size = new Vector2(20, 20);
        picture.Position = new Vector2(low ? 34 : 0, middle - 11);
        picture.Size = new Vector2(22, 22);
        number.Position = new Vector2(62, 0);
        number.Size = new Vector2(number.GetCombinedMinimumSize().X, Size.Y);
    }

    protected override void Shadow(CanvasItem on) { }

    /// <summary>(A pale ground says it can be pressed; the low one is cloth already.)</summary>
    public override void _Draw()
    {
        if (!low && (IsHovered() || Posed == "hover")) DrawStyleBox(Under, new Rect2(-6, 3, Size.X + 12, Size.Y - 6));
        base._Draw();
    }

    static readonly StyleBoxFlat Under = Flat(new Color(Kit.Soft, 0.2f), 5);

    protected override void Cloth(CanvasItem on)
    {
        if (low)
        {
            // (As high as the tape it stands on.)
            on.DrawRect(new Rect2(0, 0, Size.X, Size.Y), Kit.Low);
            return;
        }
        var bar = new Rect2(29, (Size.Y - 14) / 2, 46, 14);
        on.DrawStyleBox(Bar, bar);
        var full = Mathf.Round(Mathf.Clamp(shown, 0, 100) * 0.78f) / 2;
        if (full <= 0.5f) return;
        on.DrawRect(new Rect2(bar.Position + new Vector2(3.5f, 3.5f), full, 7), Kit.BarLine);
        // (Sewn down along its middle.)
        for (var x = 2f; x + 3 < full; x += 6) on.DrawRect(new Rect2(bar.Position + new Vector2(3.5f + x, 6.2f), 3, 1.6f), new Color(Kit.UndyedYarn, 0.8f));
    }

    static readonly StyleBoxFlat Bar = Lined();

    static StyleBoxFlat Flat(Color colour, int round)
    {
        var box = new StyleBoxFlat { BgColor = colour, AntiAliasingSize = 0.7f };
        box.SetCornerRadiusAll(round);
        return box;
    }

    static StyleBoxFlat Lined()
    {
        var box = Flat(Kit.BarPaper, 3);
        box.BorderColor = Kit.BarLine;
        box.SetBorderWidthAll(2);
        return box;
    }
}

/// <summary>Up to four needs on a tape, as under the player's name.</summary>
public sealed partial class NeedsTape : Surface
{
    readonly HBoxContainer row = Kit.Row(12);
    readonly System.Collections.Generic.Dictionary<string, NeedMark> marks = new();

    public NeedsTape() : base(14, 0)
    {
        CustomMinimumSize = new Vector2(0, 40);
        AddChild(row);
        MouseFilter = MouseFilterEnum.Pass;
    }

    /// <summary>A need was pressed (its id).</summary>
    public event Action<string>? Pressed;

    /// <summary>The marks on show, in their order.</summary>
    public System.Collections.Generic.IEnumerable<Control> Stops
    {
        get { foreach (var child in row.GetChildren()) if (child is NeedMark { Visible: true } mark) yield return mark; }
    }

    /// <summary>The needs to show, in their order: id, name, 0..100.</summary>
    public void Paint(System.Collections.Generic.IReadOnlyList<(string Id, string Label, double Value)> needs)
    {
        // (Hidden and shown again, each would be laid out and drawn anew at every look at the world.)
        foreach (var (id, had) in marks)
        {
            var stays = false;
            for (var i = 0; i < needs.Count; i++) stays |= needs[i].Id == id;
            if (had.Visible != stays) had.Visible = stays;
        }
        for (var i = 0; i < needs.Count; i++)
        {
            var (id, label, value) = needs[i];
            if (!marks.TryGetValue(id, out var mark))
            {
                marks[id] = mark = new NeedMark(id, label);
                mark.Pressed += () => Pressed?.Invoke(id);
                row.AddChild(mark);
            }
            if (mark.GetIndex() != i) row.MoveChild(mark, i);
            mark.Value = value;
        }
    }

    public override void _Draw() => Tape(this, new Rect2(Vector2.Zero, Size), ticks: true);
}

/// <summary>A household's marks on a little tag with a coin; press it for the purse.</summary>
public sealed partial class PurseTag : KitButton
{
    readonly Label words;
    double shown = double.NaN;
    Tween? count;

    public PurseTag()
    {
        words = Kit.Words("0", 21, 740, Kit.Ink, figures: true);
        Face.AddChild(words);
        words.MinimumSizeChanged += () => { UpdateMinimumSize(); Settle(); };
    }

    /// <summary>The purse counts to its new value.</summary>
    public double Marks
    {
        set
        {
            if (value == shown) return;
            var from = shown;
            shown = value;
            count?.Kill();
            if (double.IsNaN(from) || Math.Abs(value - from) > 5000 || Kit.Still || !IsVisibleInTree()) { words.Text = $"{value:0}"; return; }
            count = CreateTween();
            count.TweenMethod(Callable.From<double>((v) => words.Text = $"{Math.Round(v):0}"), from, value, 0.6).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    public override Vector2 _GetMinimumSize() => new(Mathf.Ceil(words.GetCombinedMinimumSize().X) + 46, 38);

    protected override void Settle()
    {
        base.Settle();
        words.Position = new Vector2(34, 0);
        words.Size = new Vector2(Size.X - 44, Size.Y);
    }

    protected override void Shadow(CanvasItem on)
    {
        Kit.Draw(on, "cloth/shadow_label", new Rect2(new Vector2(-6, -3), Size + new Vector2(14, 16)));
    }

    protected override void Cloth(CanvasItem on) => Kit.Draw(on, "paper/purse", new Rect2(Vector2.Zero, Size), Disabled ? Kit.Off : On ? Kit.Butter : null);
}
