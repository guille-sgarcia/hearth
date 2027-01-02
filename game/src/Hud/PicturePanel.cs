using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Hearth.View;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Quick picture and sound sheet (opened from More -> Picture), a <see cref="GlassPanel"/> like the others.
/// Every change saves immediately and updates <see cref="GameHud.PictureChanged"/> or <see cref="Hearth.Audio.Soundscape"/>.
/// </summary>
public sealed class PicturePanel
{
    public const string CabNote = "Show drivers and passengers up close and people getting in and out. All qualities may slow the game on older machines.";
    const string PeopleLookPath = "user://people-style.txt";

    readonly GameHud hud;
    public GlassPanel Root { get; }
    PictureSettings settings = PictureSettings.Load();
    readonly List<(Pill Button, Func<bool> On)> marks = new();
    readonly List<(HSlider Slider, Func<float> Get, Label Value)> sliders = new();
    readonly Label qualityNote;
    readonly VBoxContainer body;

    static readonly (PictureQuality Quality, string Label, string Note)[] Qualities =
    {
        (PictureQuality.Low, "Low", "No bounced light, soft corners or fog. For slower machines."),
        (PictureQuality.Medium, "Medium", "Bounced light, soft corners and fog."),
        (PictureQuality.High, "High", "Everything on: reflections, grass blades, shadows that soften with distance, finer edges. About twice Medium's work."),
    };

    static readonly (float? Scale, bool Auto, string Label)[] Resolutions = { (null, true, "Auto"), (null, false, "By quality"), (0.75f, false, "75%"), (1f, false, "Full") };
    // (The names and the choices are those of Settings: MenuLayer.Settings.)
    static readonly (float Scale, string Label)[] Sizes = Core.Menu.GameSettings.SCALES.Select((scale) => ((float)scale, scale == 0 ? "Auto" : $"{scale * 100:0}%")).ToArray();
    static readonly (int Step, string Label)[] PeopleLooks = { (0, "Life-like"), (1, "Mild"), (2, "Stylised") };

    public PicturePanel(GameHud hud)
    {
        this.hud = hud;
        Root = new GlassPanel("Picture and sound") { Name = "Picture" };
        Kit.Show(Root, false);
        Root.Closed += () => Toggle(false);
        body = Root.Body;
        body.MinimumSizeChanged += Fit;

        var innerW = Root.Inner;
        qualityNote = Kit.Words("", 18, 540, Kit.Soft, wrap: true, most: innerW);
        Section("Quality", Qualities.Select((q) => (q.Label, (Action)(() => Commit(() => settings.Quality = q.Quality)), (Func<bool>)(() => settings.Quality == q.Quality))), qualityNote);
        Section("Sharpness", Resolutions.Select((r) => (r.Label, (Action)(() => Commit(() => { settings.Scale = r.Scale; settings.Auto = r.Auto; })), (Func<bool>)(() => settings.Scale == r.Scale && (r.Scale != null || settings.Auto == r.Auto)))),
            Kit.Words("How sharp the street is drawn. Auto eases off only while the card cannot keep up.", 18, 540, Kit.Soft, wrap: true, most: innerW));
        Section("People's look", PeopleLooks.Select((l) => (l.Label, (Action)(() => { WritePeopleLook(l.Step); Paint(); }), (Func<bool>)(() => ReadPeopleLook() == l.Step))),
            Kit.Words("How true to life faces and bodies are. It shows when the game is next started.", 18, 540, Kit.Soft, wrap: true, most: innerW));
        Section("Cab occupants", new (string, Action, Func<bool>)[]
        {
            ("High only", () => Commit(() => settings.AlwaysShowCabOccupants = false), () => !settings.AlwaysShowCabOccupants),
            ("All qualities", () => Commit(() => settings.AlwaysShowCabOccupants = true), () => settings.AlwaysShowCabOccupants),
        }, Kit.Words(CabNote, 18, 540, Kit.Soft, wrap: true, most: innerW));
        Section("Interface size", Sizes.Select((z) => (z.Label, (Action)(() => { hud.UiScale = z.Scale; Paint(); }), (Func<bool>)(() => Math.Abs(hud.UiScale - z.Scale) < 0.01f))),
            Kit.Words("Auto grows the HUD with the window, so it reads the same at 1080p and 4K.", 18, 540, Kit.Soft, wrap: true, most: innerW));
        Section("Lines over people", new (string, Action, Func<bool>)[]
        {
            ("All", () => { Menu.Prefs.Now.PopAmount = Core.Menu.GameSettings.ALL; Menu.Prefs.Save(); Paint(); }, () => Menu.Prefs.Now.PopAmount == Core.Menu.GameSettings.ALL),
            ("Few", () => { Menu.Prefs.Now.PopAmount = Core.Menu.GameSettings.FEW; Menu.Prefs.Save(); Paint(); }, () => Menu.Prefs.Now.PopAmount == Core.Menu.GameSettings.FEW),
            ("None", () => { Menu.Prefs.Now.PopAmount = Core.Menu.GameSettings.NONE; Menu.Prefs.Save(); hud.pops.Wipe(); Paint(); }, () => Menu.Prefs.Now.PopAmount == Core.Menu.GameSettings.NONE),
        }, Kit.Words("Friendships, skills, goals, marks and moods, as they change.", 18, 540, Kit.Soft, wrap: true, most: innerW));

        SoundSection(innerW);
        Paint();
    }

    public static event Action<int>? PeopleLookChanged;

    public static int ReadPeopleLook() => Hearth.People.Style.Step;

    public static void WritePeopleLook(int step)
    {
        step = Math.Clamp(step, 0, 2);
        Hearth.People.Style.Step = step;
        using var file = FileAccess.Open(PeopleLookPath, FileAccess.ModeFlags.Write);
        file?.StoreString(step.ToString(CultureInfo.InvariantCulture));
        PeopleLookChanged?.Invoke(step);
    }

    void SoundSection(float innerW)
    {
        body.AddChild(GlassSheet.Divider());
        body.AddChild(Kit.Words("Sound", 21, 720, Kit.Ink));
        var s = Hearth.Audio.Soundscape.Settings;
        (string Label, Func<float> Get, Action<float> Set)[] rows =
        {
            ("Everything", () => s.Master, (v) => s.Master = v),
            ("Voices", () => s.Voice, (v) => s.Voice = v),
            ("Activities", () => s.Activity, (v) => s.Activity = v),
            ("Music", () => s.Music, (v) => s.Music = v),
            ("Street and weather", () => s.Ambience, (v) => s.Ambience = v),
            ("Steps and doors", () => s.Effects, (v) => s.Effects = v),
            ("Interface", () => s.Interface, (v) => s.Interface = v),
        };
        foreach (var (label, get, set) in rows)
        {
            var row = Kit.Row(10);
            var name = Kit.Words(label, 18, 600, Kit.Ink);
            name.CustomMinimumSize = new Vector2(164 * Mathf.Max(1, (float)Menu.Prefs.Now.TextSize), 0);
            row.AddChild(name);
            var slider = new HSlider
            {
                Name = label, MinValue = 0, MaxValue = 1, Step = 0.05, Value = get(), Scrollable = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                CustomMinimumSize = new Vector2(120, 28), TooltipText = $"{label} volume",
            };
            var pct = Kit.Words($"{get() * 100:0}%", 18, 640, Kit.Soft, figures: true);
            pct.CustomMinimumSize = new Vector2(50, 0);
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            slider.ValueChanged += (v) => { set((float)v); pct.Text = $"{v * 100:0}%"; Hearth.Audio.Soundscape.Save(); };
            row.AddChild(slider);
            row.AddChild(pct);
            body.AddChild(row);
            sliders.Add((slider, get, pct));
        }
        body.AddChild(Kit.Words("Quiet by default. The street sounds follow the hour and the weather.", 18, 540, Kit.Soft, wrap: true, most: innerW));
    }

    void Section(string heading, IEnumerable<(string Label, Action Press, Func<bool> On)> options, Label? note)
    {
        if (body.GetChildCount() > 0) body.AddChild(GlassSheet.Divider());
        body.AddChild(Kit.Words(heading, 21, 720, Kit.Ink));
        var group = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        group.AddThemeConstantOverride("h_separation", 8);
        group.AddThemeConstantOverride("v_separation", 8);
        foreach (var (label, press, on) in options)
        {
            var btn = new Pill(label, Kit.Clear, 19, 640) { High = 44, Pad = 14 };
            btn.Pressed += press;
            group.AddChild(btn);
            marks.Add((btn, on));
        }
        body.AddChild(group);
        if (note != null) body.AddChild(note);
    }

    void Commit(Action change)
    {
        change();
        settings.Save();
        Paint();
        hud.EmitPicture(settings);
    }

    void Paint()
    {
        foreach (var (button, on) in marks) button.On = on();
        foreach (var (slider, get, pct) in sliders) { slider.SetValueNoSignal(get()); pct.Text = $"{get() * 100:0}%"; }
        qualityNote.Text = Qualities.First((q) => q.Quality == settings.Quality).Note;
    }

    public bool Open => Kit.Shown(Root);

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            settings = PictureSettings.Load();
            Paint();
            hud.LayoutFixed();
        }
        Kit.Show(Root, open);
        if (open) Nav.Into(Root);
    }

    void Fit() { if (Root.IsInsideTree()) Root.Fit(hud.PanelCorner, hud.PanelRoom); }

    public void Place(Vector2 frame, float bottom) => Fit();
}
