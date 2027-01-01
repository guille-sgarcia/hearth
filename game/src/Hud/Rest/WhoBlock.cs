using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// Bottom left: who is played. They stand on the panel, on a ground in the colour of what they feel, with its word beside them; then
/// the name, the household's marks and the others' heads. Over it the causes of the mood, a tile each. The portrait opens the mood, a
/// tile its cause, the marks the purse, a head plays that person.
/// </summary>
public sealed partial class WhoBlock : Control, Pane.IGround
{
    /// <summary>The panel's size, and how far they and the tiles rise over it.</summary>
    const float Wide = 476, High = 172, Rise = 72;
    const int Tiles = 4;

    readonly GlassPart panel = new(Glaze.Panel) { Ground = true };
    readonly Portrait portrait = new() { Name = "Portrait" };
    readonly Label person = Kit.Words("", 27, 760);
    readonly PurseTag purse = new() { Name = "Purse", Tip = "The purse: costs and wishes" };
    readonly List<MoodTile> tiles = new();
    readonly Housemates mates;
    string said = "";

    /// <param name="near">The portrait was pressed twice: go to them.</param>
    /// <param name="why">The tile of a cause was pressed.</param>
    public WhoBlock(Housemates mates, Action feelings, Action money, Action near, Action<HudCause> why)
    {
        this.mates = mates;
        Name = "Who";
        MouseFilter = MouseFilterEnum.Ignore;
        // (The panel itself is not to be clicked through.)
        panel.MouseFilter = MouseFilterEnum.Stop;
        foreach (var part in new Control[] { panel, person, portrait, purse }) part.MouseForcePassScrollEvents = false;
        AddChild(panel);
        AddChild(person);
        AddChild(purse);
        AddChild(mates);
        AddChild(portrait);
        for (var i = 0; i < Tiles; i++)
        {
            var tile = new MoodTile { Name = $"Cause{i + 1}", Visible = false, MouseForcePassScrollEvents = false };
            tile.Pressed += () => { if (tile.Cause is { } cause) why(cause); };
            tiles.Add(tile);
            AddChild(tile);
        }
        portrait.Pressed += feelings;
        portrait.Twice += near;
        purse.Pressed += money;
        purse.MinimumSizeChanged += Lay;
        mates.Resized += Lay;
        Size = new Vector2(Wide, Rise + High);
        Lay();
    }

    public WhoBlock() : this(new Housemates(), () => { }, () => { }, () => { }, (_) => { }) { }

    /// <summary>The parts Tab goes through, in order.</summary>
    public Control[] Stops => [.. tiles.Where((t) => t.Visible), portrait, purse, .. mates.Stops];
    public Control First => portrait;

    /// <summary>The mood panel is open.</summary>
    public bool Feeling { set => portrait.On = value; }

    public void Paint(HudState s)
    {
        var first = s.Name.Split(' ')[0];
        var emotion = s.Life?.Emotion ?? (s.Mood is "Content" or "Steady" ? "content" : "tense");
        portrait.Paint(s.AgentId, first, s.Life?.EmotionLabel ?? s.Mood, emotion);
        purse.Marks = s.Marks;
        mates.Paint(s);
        if (said != s.Name + s.JobLine)
        {
            said = s.Name + s.JobLine;
            person.Text = first;
            Kit.Trim(person, 128);
            person.TooltipText = s.JobLine.Length > 0 ? $"{s.Name} · {s.JobLine}" : s.Name;
            person.MouseFilter = MouseFilterEnum.Stop;
            Lay();
        }
        var causes = s.Life?.Causes ?? [];
        for (var i = 0; i < Tiles; i++) tiles[i].Paint(i < causes.Count ? causes[i] : null);
    }

    void Lay()
    {
        var wide = Mathf.Max(Wide, 248 + mates.Size.X + 10);
        (panel.Position, panel.Size) = (new Vector2(0, Rise), new Vector2(wide, High));
        if (Size.X != wide) Size = new Vector2(wide, Rise + High);
        (portrait.Position, portrait.Size) = (new Vector2(10, 0), new Vector2(220, Rise + High - 10));
        const float left = 248;
        person.Position = new Vector2(left, Rise + 20);
        person.Size = person.GetCombinedMinimumSize();
        purse.Size = purse.GetCombinedMinimumSize();
        purse.Position = new Vector2(wide - 10 - purse.Size.X, Rise + 18);
        mates.Position = new Vector2(left, Rise + High - 20 - Housemates.High);
        for (var i = 0; i < Tiles; i++) (tiles[i].Position, tiles[i].Size) = (new Vector2(left + i * 55, 14), new Vector2(46, 46));
    }

    /// <summary>The ground, the word up its side, and the bust standing on it and over it.</summary>
    sealed partial class Portrait : KitButton
    {
        readonly GlassPart ground = new();
        readonly Likeness bust = new(Cut.Bust);
        /// <summary>The space between the letters of the word.</summary>
        const int Apart = 2;
        readonly Label word = Kit.Words("", 23, 760, spacing: Apart);
        string emotion = "";

        public Portrait()
        {
            Face.AddChild(ground);
            word.HorizontalAlignment = HorizontalAlignment.Center;
            word.RotationDegrees = -90;
            Face.AddChild(word);
            Face.AddChild(bust);
        }

        public event Action? Twice;
        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, DoubleClick: true }) Twice?.Invoke();
        }

        public void Paint(string id, string name, string feeling, string emotion)
        {
            bust.Of = id;
            bust.Ask();
            if (word.Text != feeling.ToUpperInvariant())
            {
                word.Text = feeling.ToUpperInvariant();
                Tip = $"{name} feels {feeling.ToLowerInvariant()}: why · twice: go to them";
                Settle();
            }
            if (this.emotion == emotion) return;
            this.emotion = emotion;
            Restyle();
        }

        // (Other letters, from the settings: the word is fitted again.)
        public override void _Notification(int what)
        {
            base._Notification(what);
            if (what == NotificationThemeChanged && word != null) Settle();
        }

        protected override Rect2 Pressed_ => new(0, Size.Y - 152, Size.X, 152);

        protected override void Restyle()
        {
            var (top, foot) = Kit.Feeling(emotion);
            // (On the green of a good mood the line that all white words on green have; on the other colours a thin one of no colour.)
            Kit.Lit(word, true);
            if (!Kit.Good(emotion))
            {
                word.AddThemeColorOverride("font_outline_color", new Color(Kit.Ink, 0.16f));
                word.AddThemeConstantOverride("outline_size", 2);
                word.AddThemeColorOverride("font_shadow_color", new Color(Kit.Ink, 0.2f));
                word.AddThemeConstantOverride("shadow_outline_size", 8);
            }
            ground.Glaze = new Glaze(top, foot, Radius: 20, Shadow: On ? 0.6f : 0, Rim: On ? 1 : 0.7f, Reach: 6);
        }

        protected override void Settle()
        {
            base.Settle();
            if (word == null) return;
            var at = Pressed_;
            (ground.Position, ground.Size) = (at.Position, at.Size);
            // (A long word gets smaller letters, never fewer.)
            // (Ten clear at both ends, where the ground's corners are round. The size is always given: the label then knows its height at once.)
            const float clear = 10, middle = 21;
            var room = at.Size.Y - 2 * clear;
            word.AddThemeFontSizeOverride("font_size", KitRules.Letters(Kit.SizeOf(23), Kit.WidthOf(word), Apart * word.Text.Length, room));
            word.Size = new Vector2(room, 32);
            word.Position = new Vector2(middle - word.Size.Y / 2, at.End.Y - clear);
            (bust.Position, bust.Size) = (new Vector2(20, Size.Y - 232), new Vector2(200, 232));
        }
    }
}

/// <summary>One cause of the mood: a small tile in the colour of what it makes them feel, with an arrow up or down. The words are in its hint.</summary>
public sealed partial class MoodTile : KitButton
{
    readonly TextureRect icon = Kit.Icon("smiley", 26, Kit.White);
    public HudCause? Cause { get; private set; }

    public MoodTile()
    {
        Face.AddChild(icon);
        (icon.Position, icon.Size) = (new Vector2(8, 8), new Vector2(26, 26));
    }

    public void Paint(HudCause? cause)
    {
        if (Visible != (cause != null)) Visible = cause != null;
        // (How much it weighs changes by the minute and is not on the tile.)
        var same = cause != null && Cause is { } had && had.Label == cause.Label && had.Memory == cause.Memory && had.Value < 0 == cause.Value < 0;
        Cause = cause;
        if (cause == null || same) return;
        icon.Texture = HudIcons.Get(HudIcons.Cause(cause));
        Kit.Lit(icon, cause.Value >= 0);
        Tip = $"{cause.Label}{(cause.Evidence?.Text is { Length: > 0 } behind && behind != cause.Memory ? $" · {behind}" : "")}{(cause.Memory.Length > 0 ? " · press for why" : "")}";
        Again();
    }

    static Color C(string hex) => Color.FromHtml(hex);
    static readonly Glaze Good = new(C("#7fd45f"), C("#37993a"), Radius: 14, Shadow: 0.8f, Rim: 0.9f, Reach: 10),
        Bad = new(C("#83afe3"), C("#3f72b8"), Radius: 14, Shadow: 0.8f, Rim: 0.9f, Reach: 10);
    protected override Glaze? Look() => Cause is { Value: < 0 } ? Bad : Good;

    protected override void Paint(CanvasItem on) { }

    /// <summary>The arrow at its corner, so that good and bad are told apart without the colour.</summary>
    protected override void Restyle()
    {
        if (arrow == null)
        {
            Face.AddChild(arrow = new Control { MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(30, 30), Size = new Vector2(14, 14) });
            arrow.Draw += () =>
            {
                var up = Cause is not { Value: < 0 };
                Vector2[] shape = up ? [new(7, 1), new(13, 10), new(1, 10)] : [new(7, 13), new(13, 4), new(1, 4)];
                arrow.DrawColoredPolygon(shape, Kit.White);
            };
        }
        arrow.QueueRedraw();
    }
    Control? arrow;
}
