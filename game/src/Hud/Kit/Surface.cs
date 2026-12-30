using Godot;

namespace Hearth.Hud.Cloth;

/// <summary>Grounds that hold other parts. Give them one child, a column or a row; they are as large as it needs.</summary>
public abstract partial class Surface : MarginContainer
{
    protected Surface(float x, float y)
    {
        TextureFilter = TextureFilterEnum.Linear;
        // (What is on it is not to be clicked through.)
        MouseFilter = MouseFilterEnum.Stop;
        Pad(x, y);
    }

    /// <summary>The space inside its edges.</summary>
    public void Pad(float x, float y)
    {
        foreach (var (side, by) in new[] { ("margin_left", x), ("margin_right", x), ("margin_top", y), ("margin_bottom", y) }) AddThemeConstantOverride(side, (int)by);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized) QueueRedraw();
    }

    /// <summary>A strip of undyed tape, 28 to 44 high, as the needs and the menu are sewn on.</summary>
    public static void Tape(CanvasItem on, Rect2 at, bool ticks = false, bool shadow = true)
    {
        if (shadow)
        {
            Kit.Draw(on, "cloth/shadow_label", new Rect2(at.Position + new Vector2(-10, -4), at.Size + new Vector2(20, 20)));
            on.DrawRect(new Rect2(at.Position + new Vector2(8, 2), at.Size - new Vector2(16, 0)), Kit.Under);
        }
        Kit.Draw(on, "cloth/tape", at, Kit.Undyed);
        if (ticks) Kit.Draw(on, "cloth/tape_ticks", at, new Color(Kit.UndyedHem, 0.33f));
    }
}

/// <summary>A linen sheet with a pinked edge and a seam: mood, offers, the week. <c>new LinenSheet { Tint = Kit.Board }</c> for the board.</summary>
public partial class LinenSheet : Surface
{
    /// <param name="padding">24 to 28; the seam runs at 12, and nothing belongs inside 20.</param>
    public LinenSheet(float padding = 26) : base(padding, padding) { }
    public LinenSheet() : this(26) { }

    public Color Tint { get => tint; set { tint = value; QueueRedraw(); } }
    Color tint = Kit.Linen;

    public override void _Draw()
    {
        var at = new Rect2(Vector2.Zero, Size);
        Kit.Draw(this, "cloth/shadow_sheet", new Rect2(at.Position + new Vector2(-20, -8), at.Size + new Vector2(40, 40)));
        Kit.Draw(this, "cloth/linen", at, tint);
        Kit.Draw(this, "cloth/linen_seam", at, Kit.Seam);
    }

    /// <summary>A line across it, as between the causes and the wants.</summary>
    public static Control Divider() => new ColorRect { Color = new Color(Kit.Seam, 0.7f), CustomMinimumSize = new Vector2(0, 1.5f), MouseFilter = MouseFilterEnum.Ignore };
}

/// <summary>Words over the world: cream on night, with a cut edge. All text over the world is on one of these or on a label.</summary>
public partial class Caption : Surface
{
    public Caption(float x = 22, float y = 16) : base(x, y) => MouseFilter = MouseFilterEnum.Ignore;
    public Caption() : this(22, 16) { }

    /// <summary>A caption of a line of small words over a title and a line under it; empty ones are left out.</summary>
    public static Caption Of(string kicker, string title, string line = "", float most = 420)
    {
        var caption = new Caption();
        var column = Kit.Column(3);
        if (kicker.Length > 0) column.AddChild(Kit.Words(kicker, 18, 620, Kit.Kicker));
        if (title.Length > 0) column.AddChild(Kit.Words(title, 27, 760, Kit.Cream, wrap: true, most: most));
        if (line.Length > 0) column.AddChild(Kit.Words(line, 19, 560, Kit.Cream, wrap: true, most: most));
        caption.AddChild(column);
        return caption;
    }

    public override void _Draw() => Night(this, new Rect2(Vector2.Zero, Size));

    internal static void Night(CanvasItem on, Rect2 at, float stitch = 0.4f)
    {
        on.DrawRect(at, Kit.Night);
        Kit.Draw(on, "cloth/cut_edge", at, new Color(Color.FromHtml("#cbb39b"), stitch));
    }
}
