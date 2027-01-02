using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Audio;
using Hearth.Core.Menu;
using Hearth.Hud;
using Hearth.Hud.Glass;
using Hearth.View;
using Control = Godot.Control;

namespace Hearth.Menu;

/// <summary>
/// Settings pages in The Thread's kit: Picture (window, quality, sharpness, people's look 0/1/2),
/// Sound (Everything, Voices, Activities, Music, Street and weather, Steps and doors, Interface),
/// Interface (size, text, lines over people, reduced motion), Controls (edge pan, camera speed, keys),
/// and Saving (autosave).
/// </summary>
public sealed partial class MenuLayer
{
    static readonly (string Id, string Label, string Icon)[] TABS =
    {
        ("picture", "Picture", "sun"),
        ("sound", "Sound", "music-notes"),
        ("interface", "Interface", "eye"),
        ("controls", "Controls", "game-controller"),
        ("game", "Game", "floppy-disk"),
    };

    HBoxContainer tabs = null!;
    string tab = "picture";
    readonly List<(Pill Button, Func<bool> On)> marks = new();
    PictureSettings picture = new();
    string? capturing;
    readonly Dictionary<string, Pill> keyButtons = new();

    void SettingsPage(string open)
    {
        Head("Settings");
        tab = TABS.Any((one) => one.Id == open) ? open : "picture";
        foreach (var (id, label, icon) in TABS)
        {
            var tabId = id;
            var btn = new Pill(label, Kit.Clear, 19, 660) { Name = $"Tab-{id}", Icon = icon, High = 44, Pad = 14 };
            btn.SetMeta("tab", id);
            btn.Pressed += () => { if (tab != tabId) Open($"settings:{tabId}"); else PaintTabs(); };
            tabs.AddChild(btn);
        }
        PaintTabs();
        marks.Clear();
        keyButtons.Clear();
        switch (tab)
        {
            case "picture": PicturePage(); break;
            case "sound": SoundPage(); break;
            case "interface": InterfacePage(); break;
            case "controls": ControlsPage(); break;
            case "game": SavingPage(); break;
        }
        PaintMarks();
        if (Nav.On) Callable.From(() => { if (IsInstanceValid(tabs)) tabs.GetChildren().OfType<Pill>().FirstOrDefault((b) => b.GetMeta("tab").AsString() == tab)?.GrabFocus(); }).CallDeferred();
    }

    void PaintTabs()
    {
        foreach (var btn in tabs.GetChildren().OfType<Pill>())
            btn.On = btn.GetMeta("tab").AsString() == tab;
    }

    void PaintMarks() { foreach (var (btn, on) in marks) btn.On = on(); }

    void NextTab(int by)
    {
        var at = Array.FindIndex(TABS, (one) => one.Id == tab);
        Open($"settings:{TABS[(at + by + TABS.Length) % TABS.Length].Id}");
    }

    // ---- The pages

    void PicturePage()
    {
        picture = PictureSettings.Load();
        void Set(Action change) { change(); picture.Save(); host.PictureChanged(picture); }
        Options("Window", "", ("In a window", () => Full(false), () => !Prefs.Now.FullScreen), ("Full screen", () => Full(true), () => Prefs.Now.FullScreen));
        Options("Quality", "Low leaves out bounced light and fog, for slower machines. Medium has both. High adds reflections, finer edges and softer shadows, for about twice the work.",
            ("Low", () => Set(() => picture.Quality = PictureQuality.Low), () => picture.Quality == PictureQuality.Low),
            ("Medium", () => Set(() => picture.Quality = PictureQuality.Medium), () => picture.Quality == PictureQuality.Medium),
            ("High", () => Set(() => picture.Quality = PictureQuality.High), () => picture.Quality == PictureQuality.High));
        void Sharp(float? scale, bool auto) => Set(() => (picture.Scale, picture.Auto) = (scale, auto));
        Options("Sharpness", "How finely the street is drawn. Auto eases off only while the card cannot keep up.",
            ("Auto", () => Sharp(null, true), () => picture.Scale == null && picture.Auto),
            ("By quality", () => Sharp(null, false), () => picture.Scale == null && !picture.Auto),
            ("75%", () => Sharp(0.75f, false), () => picture.Scale == 0.75f),
            ("Full", () => Sharp(1f, false), () => picture.Scale == 1f));
        Options("People's look", "How true to life faces and bodies are. It shows when the game is next started.",
            ("Life-like", () => PicturePanel.WritePeopleLook(0), () => PicturePanel.ReadPeopleLook() == 0),
            ("Mild", () => PicturePanel.WritePeopleLook(1), () => PicturePanel.ReadPeopleLook() == 1),
            ("Stylised", () => PicturePanel.WritePeopleLook(2), () => PicturePanel.ReadPeopleLook() == 2));
        Options("Cab occupants", PicturePanel.CabNote,
            ("High only", () => Set(() => picture.AlwaysShowCabOccupants = false), () => !picture.AlwaysShowCabOccupants),
            ("All qualities", () => Set(() => picture.AlwaysShowCabOccupants = true), () => picture.AlwaysShowCabOccupants));
        void SetGlass(string mode)
        {
            Prefs.Now.Glass = mode;
            Prefs.Save();
            Pane.Follow();
        }
        Options("See-through panels", "Full shows the blurred world behind glass panels. Less keeps them nearly opaque. Off makes them solid (fastest).",
            ("Full", () => SetGlass(Pane.FULL), () => Pane.See == Pane.FULL),
            ("Less", () => SetGlass(Pane.LESS), () => Pane.See == Pane.LESS),
            ("Off", () => SetGlass(Pane.OFF), () => Pane.See == Pane.OFF));
        var again = new Pill("Test my graphics again", Kit.Clear, 19, 640) { Name = "TestGraphics", Icon = "sparkle", High = 44, Pad = 14, Tip = "Time this machine on the street and choose the quality that suits it", SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        again.Pressed += () =>
        {
            Say("Testing your graphics: a few seconds, with the window in sight…");
            host.TestPicture((line) =>
            {
                if (!IsInstanceValid(this) || !Active || page != "settings") return;
                if (tab == "picture") Open("settings:picture");
                Say(line);
            });
        };
        body.AddChild(GlassSheet.Card(again));
    }

    static void Full(bool on)
    {
        Prefs.Now.FullScreen = on;
        Prefs.Save();
        ApplyWindow();
    }

    public static void ApplyWindow()
    {
        if (DisplayServer.GetName() == "headless") return;
        var full = DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (full != Prefs.Now.FullScreen) DisplayServer.WindowSetMode(Prefs.Now.FullScreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
    }

    void SoundPage()
    {
        var s = Soundscape.Settings;
        Slider("Everything", s.Master, (v) => s.Master = v);
        Slider("Voices", s.Voice, (v) => s.Voice = v);
        Slider("Activities", s.Activity, (v) => s.Activity = v);
        Slider("Music", s.Music, (v) => s.Music = v);
        Slider("Street and weather", s.Ambience, (v) => s.Ambience = v);
        Slider("Steps and doors", s.Effects, (v) => s.Effects = v);
        Slider("Interface", s.Interface, (v) => s.Interface = v);
        void Slider(string label, float now, Action<float> set) =>
            Slide(label, now * 100, 0, 100, 5, (v) => $"{v:0}%", (v) => { set((float)v / 100); Soundscape.Save(); });
    }

    void InterfacePage()
    {
        void Set(Action<GameSettings> change) { change(Prefs.Now); Prefs.Save(); }
        Options("Size", "Of everything on the screen. Auto goes by the window's height.",
            GameSettings.SCALES.Select((scale) => (scale == 0 ? "Auto" : $"{scale * 100:0}%", (Action)(() => Set((g) => g.Interface = scale)), (Func<bool>)(() => Prefs.Now.Interface == scale))).ToArray());
        Options("Text", "Of the words in cards, panels and menus.",
            GameSettings.TEXT_SIZES.Select((size) => (size == 1 ? "Ordinary" : size < 1.2 ? "Larger" : "Largest", (Action)(() => Set((g) => g.TextSize = size)), (Func<bool>)(() => Prefs.Now.TextSize == size))).ToArray());
        Options("Lines over people", "Friendships, skills, goals, marks and moods, as they change. Few keeps goals, skills, wishes met and what goes wrong.",
            ("All", () => Set((g) => g.PopAmount = GameSettings.ALL), () => Prefs.Now.PopAmount == GameSettings.ALL),
            ("Few", () => Set((g) => g.PopAmount = GameSettings.FEW), () => Prefs.Now.PopAmount == GameSettings.FEW),
            ("None", () => Set((g) => g.PopAmount = GameSettings.NONE), () => Prefs.Now.PopAmount == GameSettings.NONE));
        Options("Motion", "Less: panels appear with short fades only, and the camera does not lean in or drift by itself.",
            ("Full", () => Set((g) => g.ReducedMotion = false), () => !Prefs.Now.ReducedMotion),
            ("Less", () => Set((g) => g.ReducedMotion = true), () => Prefs.Now.ReducedMotion));
    }

    void ControlsPage()
    {
        void Set(Action<GameSettings> change) { change(Prefs.Now); Prefs.Save(); }
        Options("Window edge", "The camera moves when the pointer rests on the edge of the window.",
            ("Off", () => Set((g) => g.EdgePan = false), () => !Prefs.Now.EdgePan),
            ("Moves the camera", () => Set((g) => g.EdgePan = true), () => Prefs.Now.EdgePan));
        Slide("Camera speed", Prefs.Now.PanSpeed * 100, 50, 200, 10, (v) => $"{v:0}%", (v) => Set((g) => g.PanSpeed = v / 100));

        var head = Kit.Row(12);
        var about = Kit.Words("Press a key's button, then the key you want. One that is taken trades places.", 18, 540, Kit.Soft, wrap: true, most: 480);
        about.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        about.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        head.AddChild(about);
        var reset = new Pill("Put back the first keys", Kit.Clear, 18, 640) { High = 44, Pad = 14 };
        reset.Pressed += () => { Prefs.Keys.Reset(); Prefs.Save(); PaintKeys(); Say("The keys are as they were at first."); };
        head.AddChild(reset);
        body.AddChild(GlassSheet.Card(head));

        foreach (var group in KeyBinds.ACTIONS.GroupBy((action) => action.Group))
        {
            var keys = Kit.Column(8);
            keys.AddChild(Kit.Words(group.Key, 21, 720, Kit.Ink));
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            grid.AddThemeConstantOverride("h_separation", 24);
            grid.AddThemeConstantOverride("v_separation", 8);
            foreach (var action in group)
            {
                var actionId = action.Id;
                var row = Kit.Row(10);
                row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var label = Kit.Words(action.Label, 19, 560, Kit.Ink);
                label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                row.AddChild(label);
                var btn = new Pill("", Kit.Clear, 18, 700) { Name = $"Key-{action.Id}", High = 44, Pad = 14 };
                btn.CustomMinimumSize = new Vector2(104, 44);
                btn.Pressed += () => Listen(actionId);
                keyButtons[action.Id] = btn;
                row.AddChild(btn);
                grid.AddChild(row);
            }
            if (group.Count() == 1) grid.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
            keys.AddChild(grid);
            body.AddChild(GlassSheet.Card(keys));
        }
        body.AddChild(GlassSheet.Card(Kit.Words("Always: Esc shuts what is open, then opens this menu. Drag with the right button to turn, wheel to come closer. On a gamepad, Start opens the menu and the right shoulder button (RB or R1) shows all there is to do with what is at hand or who is near; again for the next person.", 18, 540, Kit.Soft, wrap: true, most: 720)));
        PaintKeys();
    }

    void PaintKeys()
    {
        foreach (var (action, button) in keyButtons)
        {
            button.Text = capturing == action ? "Press a key" : Prefs.Keys.KeyOf(action);
            button.On = capturing == action;
        }
    }

    void Listen(string action)
    {
        capturing = action;
        PaintKeys();
        Say($"{KeyBinds.ACTIONS.First((one) => one.Id == action).Label}: press the key for it, or Esc to leave it.");
    }

    bool Capture(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })
        {
            capturing = null;
            PaintKeys();
            Say("");
            return e is InputEventJoypadButton;
        }
        if (e is not InputEventKey key) return false;
        if (!key.Pressed || key.Echo || key.Keycode is Key.Shift or Key.Ctrl or Key.Alt or Key.Meta) return true;
        var action = capturing!;
        capturing = null;
        if (key.Keycode == Key.Escape) Say("");
        else if (Prefs.Keys.Bind(action, Prefs.NameOf(key), out var traded))
        {
            Prefs.Save();
            Say(traded == null ? "" : $"{KeyBinds.ACTIONS.First((one) => one.Id == traded).Label} is now on {Prefs.Keys.KeyOf(traded)}.");
        }
        else Say("That key cannot be used.");
        PaintKeys();
        return true;
    }

    void SavingPage()
    {
        if (host.Stories is { } stories)
            body.AddChild(GlassSheet.Card(new StoryOptionsRow(stories, host.ChangeStories).Row));
        Options("Autosave", $"After so much play, and whenever you leave. Each game keeps its last {SaveSlots.AUTOSAVES}, apart from your own saves.",
            GameSettings.AUTOSAVES.Select((minutes) => (minutes == 0 ? "Off" : $"{minutes:0} minutes", (Action)(() => { Prefs.Now.AutosaveMinutes = minutes; Prefs.Save(); }), (Func<bool>)(() => Prefs.Now.AutosaveMinutes == minutes))).ToArray());
        body.AddChild(GlassSheet.Card(Kit.Words($"{Prefs.Keys.KeyOf("save")} makes this game's quick save and {Prefs.Keys.KeyOf("load")} opens it. Saves are in {ProjectSettings.GlobalizePath("user://")}", 18, 540, Kit.Soft, wrap: true, most: 720)));
    }

    // ---- Shared row builders

    void Options(string label, string note, params (string Label, Action Press, Func<bool> On)[] options)
    {
        var row = Setting(label);
        var words = Kit.Column(6);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var flow = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        flow.AddThemeConstantOverride("h_separation", 8);
        flow.AddThemeConstantOverride("v_separation", 8);
        foreach (var (text, press, on) in options)
        {
            var btn = new Pill(text, Kit.Clear, 19, 640) { Name = text.Replace(" ", ""), High = 44, Pad = 14 };
            btn.Pressed += () => { press(); PaintMarks(); };
            flow.AddChild(btn);
            marks.Add((btn, on));
        }
        words.AddChild(flow);
        if (note.Length > 0) words.AddChild(Kit.Words(note, 18, 540, Kit.Soft, wrap: true, most: 520));
        row.AddChild(words);
    }

    void Slide(string label, double now, double least, double most, double step, Func<double, string> say, Action<double> set)
    {
        var row = Setting(label);
        var slider = new HSlider
        {
            Name = label.Replace(" ", ""), MinValue = least, MaxValue = most, Step = step, Value = now, Scrollable = false, FocusMode = Control.FocusModeEnum.All,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(180, 32),
        };
        var value = Kit.Words(say(now), 19, 680, Kit.Ink, figures: true);
        value.CustomMinimumSize = new Vector2(64, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        slider.ValueChanged += (v) => { value.Text = say(v); set(v); };
        ((Control)row.GetChild(0)).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(slider);
        row.AddChild(value);
    }

    HBoxContainer Setting(string label)
    {
        var row = Kit.Row(18);
        var name = Kit.Words(label, 20, 700, Kit.Ink);
        // (As high as the buttons beside it: the two stand on one line.)
        name.CustomMinimumSize = new Vector2(9.6f * Kit.SizeOf(20), 44);
        name.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        row.AddChild(name);
        body.AddChild(GlassSheet.Card(row));
        return row;
    }
}
