using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud;
using Control = Godot.Control;
using Time = Hearth.Core.Sim.Time;
using Calendar = Hearth.Core.Sim.Calendar;

namespace Hearth.Play;

/// <summary>
/// The neighbourhood board, top right: the date and the air, what's on now (or next), and the latest
/// notices from the lane, so the stories that happen off camera reach the player ("Maren and Soren
/// are at the bonfire", "Hugo got promoted", "First snow on Cinder Lane"). N opens it out into the
/// week's calendar and the longer feed. It reads the snapshot's <see cref="TownView"/> and only
/// redraws when that changes.
/// </summary>
public partial class TownBoard : CanvasLayer
{
    const float Width = 318;
    const int ShortFeed = 3;
    const int LongFeed = 12;

    readonly Func<SimSnapshot> _snapshot;
    PanelContainer _panel = null!;
    TextureRect _sky = null!;
    Label _date = null!, _air = null!, _on = null!;
    VBoxContainer _calendar = null!, _feed = null!;
    Control _calendarBlock = null!;
    TownView? _shown;
    string _airText = "";
    bool _open;
    /// <summary>The newest notice's time when last drawn, to flash a fresh one.</summary>
    double _newest = -1;
    float _flash;

    public TownBoard(Func<SimSnapshot> snapshot)
    {
        _snapshot = snapshot;
        Name = "TownBoard";
        Layer = 9;
    }

    static Label Text(int size, Color color, bool serif = false, int weight = 450)
    {
        var label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 28, 0) };
        label.AddThemeFontOverride("font", HudTheme.Face(serif, weight));
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    public override void _Ready()
    {
        _panel = new PanelContainer { Name = "Board", MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = "The lane's week and news (N)" };
        _panel.ThemeTypeVariation = "Card";
        _panel.Theme = HudTheme.Get();
        AddChild(_panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        _panel.AddChild(column);

        var top = new HBoxContainer();
        _date = Text(16, HudTheme.InkDeep, serif: true, weight: 700);
        _date.CustomMinimumSize = Vector2.Zero;
        _date.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _air = Text(13, HudTheme.InkA(0.7f));
        _air.CustomMinimumSize = Vector2.Zero;
        _air.AutowrapMode = TextServer.AutowrapMode.Off;
        top.AddChild(_date);
        _sky = HudIcons.Icon("sun", 18, HudTheme.Coin.Darkened(0.12f));
        top.AddChild(_sky);
        top.AddChild(_air);
        column.AddChild(top);

        _on = Text(13, HudTheme.Green, weight: 560);
        column.AddChild(_on);

        _calendarBlock = new VBoxContainer();
        var heading = Text(12, HudTheme.InkA(0.55f), weight: 600);
        heading.Text = "This week";
        _calendarBlock.AddChild(heading);
        _calendar = new VBoxContainer();
        _calendar.AddThemeConstantOverride("separation", 1);
        _calendarBlock.AddChild(_calendar);
        column.AddChild(_calendarBlock);

        var rule = new ColorRect { Color = HudTheme.InkA(0.12f), CustomMinimumSize = new Vector2(0, 1) };
        column.AddChild(rule);
        _feed = new VBoxContainer();
        _feed.AddThemeConstantOverride("separation", 2);
        column.AddChild(_feed);

        _panel.GuiInput += (e) =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Toggle();
        };
        Draw(TownView.Empty, force: true);
    }

    /// <summary>Where it ends, in pixels from the top.</summary>
    public float Bottom => _panel is { Visible: true } ? _panel.Position.Y + _panel.GetCombinedMinimumSize().Y * _panel.Scale.Y : 0;

    void Toggle()
    {
        _open = !_open;
        if (_shown != null) Draw(_shown, force: true);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.N } key && !key.CtrlPressed && !key.AltPressed)
        {
            Toggle();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        var snap = _snapshot();
        var size = GetViewport().GetVisibleRect().Size;
        var scale = Mathf.Max(0.85f, size.Y / 900f);
        _panel.Scale = new Vector2(scale, scale);
        // Top right: the life panel holds the top left.
        _panel.Position = new Vector2(size.X - 16 - Width * scale, 16);
        _panel.Size = new Vector2(Width, 0);
        var air = $"{Math.Round(snap.Celsius).ToString(CultureInfo.InvariantCulture)}° · {Weathers.LabelOf(snap.Sky)}";
        if (!ReferenceEquals(snap.Town, _shown) || air != _airText)
        {
            _airText = air;
            var word = Weathers.LabelOf(snap.Sky).ToLowerInvariant();
            _sky.Texture = HudIcons.Get(word.Contains("storm") ? "cloud-lightning" : word.Contains("rain") || word.Contains("shower") || word.Contains("drizzle") ? "cloud-rain"
                : word.Contains("snow") ? "snowflake" : word.Contains("fog") || word.Contains("mist") ? "cloud-fog" : word.Contains("cloud") || word.Contains("overcast") || word.Contains("grey") ? "cloud" : "sun");
            Draw(snap.Town, force: false);
        }
        if (_flash > 0)
        {
            _flash = Mathf.Max(0, _flash - (float)delta);
            if (_feed.GetChildCount() > 0 && _feed.GetChild(_feed.GetChildCount() - 1) is Label fresh)
                fresh.AddThemeColorOverride("font_color", HudTheme.Ink.Lerp(HudTheme.Green, Mathf.Clamp(_flash, 0, 1)));
        }
    }

    static string Clock(double minute) => Time.FormatClock(minute);

    void Draw(TownView town, bool force)
    {
        _shown = town;
        var date = town.Date;
        _date.Text = $"{date.Name} · day {date.DayOfSeason} · {date.Weekday}";
        _air.Text = _airText;

        TownEventView? now = null, next = null;
        foreach (var item in town.Events)
        {
            if (item.State == "on" && now == null) now = item;
            else if (item.State == "planned" && next == null) next = item;
        }
        _on.Text = now != null
            ? $"On now: {Where(now)}{(now.Covered ? " (under the pavilion)" : "")}"
            : next != null ? $"Next: {next.Title} · {next.When}" : "Nothing on today";
        _on.AddThemeColorOverride("font_color", now != null ? HudTheme.Green : HudTheme.InkA(0.7f));

        _calendarBlock.Visible = _open;
        foreach (var child in _calendar.GetChildren()) child.QueueFree();
        if (_open)
        {
            var shown = 0;
            foreach (var item in town.Events)
            {
                if (shown++ >= 8) break;
                var line = Text(13, HudTheme.InkA(item.State == "on" ? 1f : 0.78f), weight: item.State == "on" ? 560 : 420);
                var when = item.State == "on" ? "now" : $"{Calendar.WeekdayName(item.Day)[..3]} {Clock(item.Start)}";
                line.Text = $"{when}  {item.Title} · {item.Place}";
                _calendar.AddChild(line);
            }
            if (shown == 0)
            {
                var none = Text(13, HudTheme.InkA(0.6f));
                none.Text = "A quiet week ahead";
                _calendar.AddChild(none);
            }
        }

        foreach (var child in _feed.GetChildren()) child.QueueFree();
        var notes = town.Notes;
        var count = Math.Min(notes.Count, _open ? LongFeed : ShortFeed);
        for (var i = notes.Count - count; i < notes.Count; i++)
        {
            var note = notes[i];
            var age = notes.Count - 1 - i;
            var line = Text(13, HudTheme.InkA(age == 0 ? 0.95f : Mathf.Max(0.5f, 0.85f - age * 0.08f)));
            line.Text = $"{Clock(note.Minute)}  {note.Text}";
            _feed.AddChild(line);
        }
        if (count == 0)
        {
            var quiet = Text(13, HudTheme.InkA(0.55f));
            quiet.Text = "News from the lane will show here";
            _feed.AddChild(quiet);
        }
        if (notes.Count > 0)
        {
            var stamp = notes[^1].Day * 1440 + notes[^1].Minute;
            if (_newest >= 0 && stamp != _newest && !force) _flash = 1.6f;
            _newest = stamp;
        }
        static string Where(TownEventView e) => $"{e.Title} at {e.Place}";
    }
}
