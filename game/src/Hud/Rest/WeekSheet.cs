using System;
using System.Collections.Generic;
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
public sealed class WeekSheet : InfoPanel
{
    readonly TextureRect sky = Kit.Icon("sun", 32, Kit.IconInk);
    readonly Heading date;
    readonly Label quiet = Kit.Words("A quiet week ahead", 19, 560), nothing = Kit.Words("Nothing to tell yet", 19, 560, Kit.Soft);
    readonly VBoxContainer ahead = Kit.Column(8), news = Kit.Column(8);
    readonly List<StoryRow> events = new(), notes = new();
    TownView? shown;
    string stamp = "";

    public WeekSheet(GameHud hud) : base(hud, "The week", "Week")
    {
        date = new Heading(sky, large: true);
        Root.Top.AddChild(date.Row);
        foreach (var part in new Control[] { quiet, ahead, GlassSheet.Divider(), Kit.Words("From the lane", 21, 720), nothing, news })
            Root.Body.AddChild(part);
    }

    protected override Control ButtonOnTray => hud.WeekButton;

    protected override void Fill(HudState s)
    {
        var air = $"{(double.IsNaN(s.Celsius) ? "" : $"{Math.Round(s.Celsius):0}° · ")}{s.Sky}";
        var next = $"{air}|{s.PhaseLine}";
        if (next == stamp && ReferenceEquals(shown, s.Town)) return;
        (stamp, shown) = (next, s.Town);
        sky.Texture = HudIcons.Get(DayClock.SkyIcon(s.Sky, s.Minute));
        date.Set(s.Weekday, $"{s.Town.Date.Name}, day {s.Town.Date.DayOfSeason} · {air}");

        var used = 0;
        foreach (var item in s.Town.Events.Take(7))
        {
            var when = item.State == "on" ? "Now" : $"{Calendar.WeekdayName(item.Day)[..3]} {Core.Sim.Time.FormatClock(item.Start)}";
            var place = item.Covered ? $"{item.Place}, under the pavilion" : item.Place;
            Row(events, ahead, used++).Set(s, null, item.Title, place.Length > 0 ? $"{when} · {Upper(place)}" : when, item.State == "on" ? "music-notes" : "calendar-dots", "");
        }
        Rest(events, used);
        quiet.Visible = used == 0;

        used = 0;
        foreach (var note in s.Town.Notes.Reverse().Take(12))
            Row(notes, news, used++).Set(s, null, note.Text, Core.Sim.Time.FormatClock(note.Minute), "newspaper", "");
        Rest(notes, used);
        nothing.Visible = used == 0;
    }

    /// <summary>The rows are kept and filled anew: the keyboard stays where it is.</summary>
    static StoryRow Row(List<StoryRow> rows, Control into, int at)
    {
        if (at == rows.Count)
        {
            rows.Add(new StoryRow());
            into.AddChild(rows[at].Card);
        }
        return rows[at];
    }

    static void Rest(List<StoryRow> rows, int from)
    {
        for (var i = from; i < rows.Count; i++) rows[i].Card.Visible = false;
    }

    static string Upper(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
}
