using System;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>Grounds that hold other parts. Give them one child, a column or a row; they are as large as it needs.</summary>
public abstract partial class Surface : MarginContainer, Pane.IGround
{
    protected Surface(float x, float y)
    {
        // (What is on it is not to be clicked through.)
        MouseFilter = MouseFilterEnum.Stop;
        Material = Pane.Material;
        Pad(x, y);
    }

    /// <summary>The space inside its edges.</summary>
    public void Pad(float x, float y)
    {
        foreach (var (side, by) in new[] { ("margin_left", x), ("margin_right", x), ("margin_top", y), ("margin_bottom", y) }) AddThemeConstantOverride(side, (int)by);
    }

    protected abstract Glaze Look { get; }

    protected void Again()
    {
        Pane.Dress(this, Size, Look);
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationResized or (int)NotificationEnterTree) Again();
        // The wheel ends at the outermost glass: it is not for the camera behind it. (Glass in a list lets it through, or the list would not scroll.)
        if (what == NotificationEnterTree) MouseForcePassScrollEvents = Under(this);
    }

    internal static bool Under(Node part)
    {
        for (var over = part.GetParent(); over != null; over = over.GetParent()) if (over is Surface or ScrollContainer) return true;
        return false;
    }

    public override void _Draw() => Pane.Draw(this, Size, Look);
}

/// <summary>A piece of glass that holds what is read or pressed. For a panel with a heading there is <see cref="GlassPanel"/>.</summary>
public partial class GlassSheet : Surface
{
    /// <param name="padding">14 to 26.</param>
    public GlassSheet(float padding = 22) : base(padding, padding) { }
    public GlassSheet() : this(22) { }

    Glaze skin = Glaze.Panel;
    /// <summary>What it is made of; <see cref="Glaze.Panel"/> unless told.</summary>
    public Glaze Glaze { get => skin; set { if (skin == value) return; skin = value; Again(); } }
    protected override Glaze Look => skin;

    /// <summary>A line across it, between one kind of thing and the next.</summary>
    public static Control Divider() => new ColorRect { Color = Kit.Line, CustomMinimumSize = new Vector2(0, 1.5f), MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>A card on a panel that is only read, or holds buttons of its own. One that is pressed as a whole is a <see cref="GlassCard"/>.</summary>
    public static GlassSheet Card(Control inside, float x = 14, float y = 10)
    {
        var card = new GlassSheet { Glaze = Glaze.Card, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.Pad(x, y);
        card.AddChild(inside);
        return card;
    }
}

/// <summary>The green heading of whatever opens: an arrow back (hidden until it is wanted), an icon if it has one, the title, and an x.</summary>
public sealed partial class HeadingBar : Control
{
    /// <summary>What stands on it, side by side.</summary>
    public readonly HBoxContainer Row = Kit.Row(8);
    public readonly Label Title;
    public readonly MiniButton Back = new("caret-left", Kit.White) { Name = "Back", Tip = "Back", Visible = false };
    public readonly MiniButton Close = new("x", Kit.White) { Name = "Close", Tip = "Close" };

    /// <param name="large">The game's own name: higher, and in larger words.</param>
    public HeadingBar(string title, string icon = "", bool large = false)
    {
        CustomMinimumSize = new Vector2(0, large ? 60 : 46);
        MouseFilter = MouseFilterEnum.Ignore;
        var bar = new GlassPart(Glaze.Heading);
        bar.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bar);
        Row.SetAnchorsPreset(LayoutPreset.FullRect);
        Row.OffsetLeft = 18;
        AddChild(Row);
        Row.AddChild(Back);
        if (icon.Length > 0)
        {
            var picture = Kit.Icon(icon, large ? 30 : 24, Kit.White);
            Kit.Lit(picture, true);
            Row.AddChild(picture);
        }
        Title = large ? Kit.Words(title, 34, 760, Kit.White) : Kit.Words(title, 23, 710, Kit.White);
        Title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        Kit.Lit(Title, true);
        Row.AddChild(Title);
        Row.AddChild(Close);
    }

    public HeadingBar() : this("") { }
}

/// <summary>
/// The panel everything opens in: a coloured heading with an x, what is in it (it scrolls when there is more than room), and a row under
/// that which stays. <c>var p = new GlassPanel("Needs"); p.Body.AddChild(…); p.Closed += …</c>, and <see cref="Fit"/> when it is laid out.
/// </summary>
public sealed partial class GlassPanel : Surface
{
    /// <summary>As wide as all of them are.</summary>
    public const float Wide = 492;
    const float Edge = 14;
    readonly HBoxContainer heading;
    readonly Label title;
    readonly MiniButton back, close;
    readonly ScrollContainer scroll;
    /// <summary>What is in it: a column, <see cref="Inner"/> wide.</summary>
    public readonly VBoxContainer Body = Kit.Column(10);
    /// <summary>What stays under it while the rest scrolls; hidden while it is empty.</summary>
    public readonly VBoxContainer Foot = Kit.Column(10);
    /// <summary>What stays over it, under the heading (tabs, a search); hidden while it is empty.</summary>
    public readonly VBoxContainer Top = Kit.Column(10);
    readonly float wide;

    public GlassPanel(string title, float wide = Wide) : base(Edge, Edge)
    {
        this.wide = wide;
        CustomMinimumSize = new Vector2(wide, 0);
        var column = Kit.Column(12);
        AddChild(column);
        var head = new HeadingBar(title);
        column.AddChild(head);
        (heading, this.title, back, close) = (head.Row, head.Title, head.Back, head.Close);
        back.Pressed += () => WentBack?.Invoke();
        close.Pressed += () => Closed?.Invoke();
        column.AddChild(Top);
        scroll = Fields.Scroll(Body, 0);
        column.AddChild(scroll);
        column.AddChild(Foot);
        foreach (var part in new[] { Top, Foot })
        {
            part.Visible = false;
            part.ChildOrderChanged += () => { if (IsInstanceValid(part)) part.Visible = part.GetChildCount() > 0; };
        }
    }

    public GlassPanel() : this("") { }

    protected override Glaze Look => Glaze.Panel;

    /// <summary>The x was pressed.</summary>
    public event Action? Closed;
    /// <summary>The arrow before the title was pressed (<see cref="Deep"/>).</summary>
    public event Action? WentBack;

    public string Title { get => title.Text; set { if (title.Text != value) title.Text = value; } }
    /// <summary>It shows something reached from its first page: an arrow back stands before the title.</summary>
    public bool Deep { get => back.Visible; set { back.Visible = value; heading.OffsetLeft = value ? 4 : 18; } }
    /// <summary>The room for what is in it, side to side.</summary>
    public float Inner => wide - Edge * 2 - 14;

    /// <summary>Puts something of its own on the heading, before the x: a count, a sum.</summary>
    public void OnHeading(Control part)
    {
        heading.AddChild(part);
        heading.MoveChild(part, close.GetIndex());
    }

    /// <summary>There is no x on the heading: it is not for closing.</summary>
    public bool Stays { get => !close.Visible; set => close.Visible = !value; }
    /// <summary>How far down it is scrolled.</summary>
    public int Down { get => scroll.ScrollVertical; set => scroll.ScrollVertical = value; }

    /// <summary>Back to the top of it.</summary>
    public void Rewind() => scroll.ScrollVertical = 0;

    /// <summary>As high as what is in it, and no higher than <paramref name="most"/>: then it scrolls. Its lower right corner goes to <paramref name="corner"/>.</summary>
    public void Fit(Vector2 corner, float most)
    {
        scroll.CustomMinimumSize = Vector2.Zero;
        var around = GetCombinedMinimumSize().Y;
        scroll.CustomMinimumSize = new Vector2(0, KitRules.ScrollHigh(Body.GetCombinedMinimumSize().Y, around, most));
        var size = GetCombinedMinimumSize();
        if (Size != size) Size = size;
        var at = (corner - size).Round();
        if (Position != at) Position = at;
    }
}

/// <summary>Words over the picture, on their own glass: a notice, a hint. It never takes the pointer.</summary>
public partial class Caption : Surface
{
    public Caption(float x = 20, float y = 12) : base(x, y) => MouseFilter = MouseFilterEnum.Ignore;
    public Caption() : this(20, 12) { }

    static readonly Glaze Made = Glaze.Panel with { Top = new Color(1, 1, 1, 0.95f), Foot = new Color(0.93f, 0.97f, 1, 0.9f), Radius = 18, Shadow = 0.8f, Reach = 14 };
    protected override Glaze Look => Made;

    /// <summary>A caption of a line of small words over a title and a line under it; empty ones are left out.</summary>
    public static Caption Of(string kicker, string title, string line = "", float most = 420)
    {
        var caption = new Caption();
        var column = Kit.Column(3);
        if (kicker.Length > 0) column.AddChild(Kit.Words(kicker, 18, 620, Kit.Soft));
        if (title.Length > 0) column.AddChild(Kit.Words(title, 24, 740, Kit.Ink, wrap: true, most: most));
        if (line.Length > 0) column.AddChild(Kit.Words(line, 19, 560, Kit.Ink, wrap: true, most: most));
        caption.AddChild(column);
        return caption;
    }
}
