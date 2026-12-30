using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Audio;
using Hearth.Core.Menu;
using Hearth.Hud;
using Hearth.View;
using static Hearth.Hud.HudParts;

namespace Hearth.Menu;

/// <summary>The settings, a page each: the picture, the sound, the interface, the keys and the camera, and the saving. Each is kept as it is changed.</summary>
public sealed partial class MenuLayer
{
    static readonly (string Id, string Label, string Icon)[] TABS = { ("picture", "Picture", "sun"), ("sound", "Sound", "music-notes"), ("interface", "Interface", "eye"), ("controls", "Controls", "game-controller"), ("game", "Saving", "floppy-disk") };

    HBoxContainer tabs = null!;
    string tab = "picture";
    readonly List<(Button Button, Func<bool> On)> marks = new();
    PictureSettings picture = new();
    string? capturing;
    readonly Dictionary<string, Button> keyButtons = new();

    void SettingsPage(string open)
    {
        Head("gear-six", "Settings");
        tab = TABS.Any((one) => one.Id == open) ? open : "picture";
        foreach (var (id, label, icon) in TABS)
        {
            var button = Button("SheetButton", label, () => { if (tab != id) Open($"settings:{id}"); else PaintTabs(); }, toggle: true).With(icon);
            button.Name = $"Tab-{id}";
            button.SetMeta("tab", id);
            tabs.AddChild(button);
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
        if (KeyboardNav) Callable.From(() => { if (IsInstanceValid(tabs)) tabs.GetChildren().OfType<Button>().FirstOrDefault((b) => b.ButtonPressed)?.GrabFocus(); }).CallDeferred();
    }

    void PaintTabs() { foreach (var button in tabs.GetChildren().OfType<Button>()) button.SetPressedNoSignal(button.GetMeta("tab").AsString() == tab); }
    void PaintMarks() { foreach (var (button, on) in marks) button.SetPressedNoSignal(on()); }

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
        body.AddChild(Button("SheetButton", "Test my graphics again", () =>
        {
            Say("Testing your graphics: a few seconds, with the window in sight…");
            host.TestPicture((line) =>
            {
                if (!IsInstanceValid(this) || !Active || page != "settings") return;
                if (tab == "picture") Open("settings:picture");
                Say(line);
            });
        }, "Time this machine on the street and choose the quality that suits it").With("test"));
    }

    static void Full(bool on)
    {
        Prefs.Now.FullScreen = on;
        Prefs.Save();
        ApplyWindow();
    }

    /// <summary>Put the window as the settings say (at the start, and when they change).</summary>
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
        void Slider(string label, float now, Action<float> set) => Slide(label, now * 100, 0, 100, 5, (v) => $"{v:0}%", (v) => { set((float)v / 100); Soundscape.Save(); });
    }

    void InterfacePage()
    {
        void Set(Action<GameSettings> change) { change(Prefs.Now); Prefs.Save(); }
        Options("Size", "Of everything on the screen. Auto goes by the window's height.",
            GameSettings.SCALES.Select((scale) => (scale == 0 ? "Auto" : $"{scale * 100:0}%", (Action)(() => Set((g) => g.Interface = scale)), (Func<bool>)(() => Prefs.Now.Interface == scale))).ToArray());
        Options("Text", "Of the words in cards, panels and menus. The strip along the bottom goes by Size alone.",
            GameSettings.TEXT_SIZES.Select((size) => (size == 1 ? "Ordinary" : size < 1.2 ? "Larger" : "Largest", (Action)(() => Set((g) => g.TextSize = size)), (Func<bool>)(() => Prefs.Now.TextSize == size))).ToArray());
        Options("Lines over people", "Friendships, skills, goals, marks and moods, as they change. Few keeps goals, skills, wishes met and what goes wrong.",
            ("All", () => Set((g) => g.PopAmount = GameSettings.ALL), () => Prefs.Now.PopAmount == GameSettings.ALL),
            ("Few", () => Set((g) => g.PopAmount = GameSettings.FEW), () => Prefs.Now.PopAmount == GameSettings.FEW),
            ("None", () => Set((g) => g.PopAmount = GameSettings.NONE), () => Prefs.Now.PopAmount == GameSettings.NONE));
        Options("Motion", "Less: panels appear at once, and the camera does not lean in or drift by itself.",
            ("Full", () => Set((g) => g.ReducedMotion = false), () => !Prefs.Now.ReducedMotion), ("Less", () => Set((g) => g.ReducedMotion = true), () => Prefs.Now.ReducedMotion));
    }

    void ControlsPage()
    {
        void Set(Action<GameSettings> change) { change(Prefs.Now); Prefs.Save(); }
        Options("Window edge", "The camera moves when the pointer rests on the edge of the window.",
            ("Off", () => Set((g) => g.EdgePan = false), () => !Prefs.Now.EdgePan), ("Moves the camera", () => Set((g) => g.EdgePan = true), () => Prefs.Now.EdgePan));
        Slide("Camera speed", Prefs.Now.PanSpeed * 100, 50, 200, 10, (v) => $"{v:0}%", (v) => Set((g) => g.PanSpeed = v / 100));
        body.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        var head = Row(8);
        var about = Text("NoteLabel", "Press a key's button, then the key you want. One that is taken trades places.", wrap: true);
        about.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        about.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        head.AddChild(about);
        head.AddChild(Button("SheetButton", "Put back the first keys", () => { Prefs.Keys.Reset(); Prefs.Save(); PaintKeys(); Say("The keys are as they were at first."); }));
        body.AddChild(head);
        foreach (var group in KeyBinds.ACTIONS.GroupBy((action) => action.Group))
        {
            body.AddChild(Text("SectionLabel", group.Key));
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            grid.AddThemeConstantOverride("h_separation", 24);
            grid.AddThemeConstantOverride("v_separation", 6);
            foreach (var action in group)
            {
                var row = Row(8);
                row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var label = Text("BodyLabel", action.Label, wrap: true);
                label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                row.AddChild(label);
                var button = Button("SheetButton", "", () => Listen(action.Id), toggle: true);
                button.Name = $"Key-{action.Id}";
                button.CustomMinimumSize = new Vector2(92, 0);
                keyButtons[action.Id] = button;
                row.AddChild(button);
                grid.AddChild(row);
            }
            if (group.Count() == 1) grid.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
            body.AddChild(grid);
        }
        body.AddChild(Text("FaintLabel", "Always: Esc shuts what is open, then opens this menu. Drag with the right button to turn, wheel to come closer. On a gamepad, Start opens the menu.", wrap: true));
        PaintKeys();
    }

    void PaintKeys()
    {
        foreach (var (action, button) in keyButtons)
        {
            button.Text = capturing == action ? "Press a key" : Prefs.Keys.KeyOf(action);
            button.SetPressedNoSignal(capturing == action);
        }
    }

    void Listen(string action)
    {
        capturing = action;
        PaintKeys();
        Say($"{KeyBinds.ACTIONS.First((one) => one.Id == action).Label}: press the key for it, or Esc to leave it.");
    }

    /// <summary>The next key is the one wanted; Escape, a click or a pad button leaves things as they are. True: it was for us.</summary>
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
        Options("Autosave", $"After so much play, and whenever you leave. Each game keeps its last {SaveSlots.AUTOSAVES}, apart from your own saves.",
            GameSettings.AUTOSAVES.Select((minutes) => (minutes == 0 ? "Off" : $"{minutes:0} minutes", (Action)(() => { Prefs.Now.AutosaveMinutes = minutes; Prefs.Save(); }), (Func<bool>)(() => Prefs.Now.AutosaveMinutes == minutes))).ToArray());
        body.AddChild(Text("NoteLabel", $"{Prefs.Keys.KeyOf("save")} makes this game's quick save and {Prefs.Keys.KeyOf("load")} opens it. Saves are in {ProjectSettings.GlobalizePath("user://")}", wrap: true));
    }

    // ---- The rows

    /// <summary>A setting with a few answers side by side, and a line on what it does.</summary>
    void Options(string label, string note, params (string Label, Action Press, Func<bool> On)[] options)
    {
        var row = Setting(label);
        var words = Column(6);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var flow = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        foreach (var (text, press, on) in options)
        {
            var button = Button("SheetButton", text, () => { press(); PaintMarks(); }, toggle: true);
            flow.AddChild(button);
            marks.Add((button, on));
        }
        words.AddChild(flow);
        if (note.Length > 0) words.AddChild(Text("NoteLabel", note, wrap: true));
        row.AddChild(words);
    }

    void Slide(string label, double now, double least, double most, double step, Func<double, string> say, Action<double> set)
    {
        var row = Setting(label);
        var slider = new HSlider
        {
            Name = label.Replace(" ", ""), MinValue = least, MaxValue = most, Step = step, Value = now, FocusMode = Control.FocusModeEnum.All,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(160, 26),
        };
        var value = Text("BodyLabel", say(now));
        value.CustomMinimumSize = new Vector2(56, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        slider.ValueChanged += (v) => { value.Text = say(v); set(v); };
        ((Control)row.GetChild(0)).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(slider);
        row.AddChild(value);
    }

    HBoxContainer Setting(string label)
    {
        if (body.GetChildCount() > 0) body.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        var row = Row(16);
        var name = Text("GoalTitle", label, wrap: true);
        name.CustomMinimumSize = new Vector2(150, 0);
        name.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        row.AddChild(name);
        body.AddChild(row);
        return row;
    }
}
