using System;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The week, opened from the clock (or N): the date and the air, what is on now or next, the days ahead, and the news of
/// the lane, so what happens out of sight still reaches the player.
/// </summary>
public sealed partial class WeekSheet : GlassSheet
{
    const float Wide = 430;
    readonly GameHud hud;
    readonly VBoxContainer body = Kit.Column(6), news = Kit.Column(8);
    readonly ScrollContainer scroll;
    TownView? shown;
    string stamp = "";

    public WeekSheet(GameHud hud) : base(26)
    {
        this.hud = hud;
        Name = "Week";
        Visible = false;
        var column = Kit.Column(12);
        AddChild(column);
        column.AddChild(body);
        column.AddChild(Divider());
        column.AddChild(Kit.Words("From the lane", 21, 720));
        scroll = Fields.Scroll(news, 200);
        column.AddChild(scroll);
    }

    public WeekSheet() : this(null!) { }

    public bool Open => Kit.Shown(this);

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(this);
            stamp = "";
            Visible = false;
            if (hud.State != null) Fill(hud.State);
            hud.LayoutFixed();
        }
        Kit.Show(this, open);
    }

    public void Paint(HudState s) { if (Visible) Fill(s); }

    void Fill(HudState s)
    {
        var air = $"{(double.IsNaN(s.Celsius) ? "" : $"{Math.Round(s.Celsius):0}° · ")}{s.Sky}";
        var next = $"{air}|{s.PhaseLine}";
        if (next == stamp && ReferenceEquals(shown, s.Town)) return;
        (stamp, shown) = (next, s.Town);
        HudParts.Clear(body);
        var date = s.Town.Date;
        body.AddChild(Kit.Words(s.Weekday, 34, 760));
        var at = Kit.Row(8);
        at.AddChild(Kit.Icon(DayClock.SkyIcon(s.Sky, s.Minute), 22, Kit.Soft));
        at.AddChild(Kit.Words($"{date.Name}, day {date.DayOfSeason} · {air}", 19, 600, Kit.Soft));
        body.AddChild(at);
        body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });
        if (s.Town.Events.Count == 0) body.AddChild(Kit.Words("A quiet week ahead", 19, 560));
        foreach (var item in s.Town.Events.Take(7))
        {
            var on = item.State == "on";
            var row = Kit.Row(12);
            var when = Kit.Words(on ? "Now" : $"{Calendar.WeekdayName(item.Day)[..3]} {Core.Sim.Time.FormatClock(item.Start)}", 18, on ? 740 : 600, on ? Kit.Plus : Kit.Soft, figures: true);
            when.CustomMinimumSize = new Vector2(92, 0);
            row.AddChild(when);
            var what = Kit.Column(0);
            what.AddChild(Kit.Words(item.Title, 20, on ? 740 : 640, most: Wide - 120));
            what.AddChild(Kit.Words(Upper(item.Covered ? $"{item.Place}, under the pavilion" : item.Place), 18, 540, Kit.Soft, most: Wide - 120));
            row.AddChild(what);
            when.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            body.AddChild(row);
        }
        HudParts.Clear(news);
        foreach (var note in s.Town.Notes.Reverse().Take(12))
        {
            var row = Kit.Row(12);
            var when = Kit.Words(Core.Sim.Time.FormatClock(note.Minute), 18, 600, Kit.Soft, figures: true);
            when.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            when.CustomMinimumSize = new Vector2(56, 0);
            row.AddChild(when);
            row.AddChild(Kit.Words(note.Text, 19, 560, wrap: true, most: Wide - 96));
            news.AddChild(row);
        }
        if (s.Town.Notes.Count == 0) news.AddChild(Kit.Words("Nothing to tell yet", 19, 560, Kit.Soft));
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    static string Upper(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    /// <summary>Over the clock, no higher than there is room; the news scrolls.</summary>
    public void Place(Vector2 frame, float bottom)
    {
        var most = bottom - 24;
        scroll.CustomMinimumSize = Vector2.Zero;
        var around = GetCombinedMinimumSize().Y;
        scroll.CustomMinimumSize = new Vector2(Wide, Mathf.Min(news.GetCombinedMinimumSize().Y, Mathf.Clamp(most - around, 60, 300)));
        Size = GetCombinedMinimumSize();
        Position = new Vector2((frame.X - Size.X) / 2, bottom - Size.Y).Round();
    }
}
