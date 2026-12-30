using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Hearth.View;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Quick picture and sound sheet (opened from More -> Picture), built from The Thread's kit (<see cref="LinenSheet"/>).
/// Every change saves immediately and updates <see cref="GameHud.PictureChanged"/> or <see cref="Hearth.Audio.Soundscape"/>.
/// </summary>
public sealed class PicturePanel
{
    const float Width = 440;
    const string PeopleLookPath = "user://people-style.txt";

    readonly GameHud hud;
    public LinenSheet Root { get; }
    PictureSettings settings = PictureSettings.Load();
    readonly List<(WovenLabel Button, Func<bool> On)> marks = new();
    readonly List<(HSlider Slider, Func<float> Get, Label Value)> sliders = new();
    readonly Label qualityNote;
    readonly ScrollContainer scroll;
    readonly VBoxContainer body;

    static readonly (PictureQuality Quality, string Label, string Note)[] Qualities =
    {
        (PictureQuality.Low, "Low", "No global light or fog; FXAA and a 75% render. For slower machines."),
        (PictureQuality.Medium, "Medium", "Global light, soft corners and fog; 2× MSAA."),
        (PictureQuality.High, "High", "Everything on: reflections, indirect light, 4× MSAA and sharper shadows."),
    };

    static readonly (float? Scale, bool Auto, string Label)[] Resolutions = { (null, true, "Auto"), (null, false, "Preset"), (0.75f, false, "75%"), (1f, false, "Full") };
    static readonly (float Scale, string Label)[] Sizes = { (0, "Auto"), (1f, "100%"), (1.25f, "125%"), (1.5f, "150%"), (2f, "200%") };
    static readonly (int Step, string Label)[] PeopleLooks = { (0, "Life-like"), (1, "Mild"), (2, "Stylised") };

    public PicturePanel(GameHud hud)
    {
        this.hud = hud;
        Root = new LinenSheet(26) { Name = "Picture", Visible = false };
        var column = Kit.Column(10);
        Root.AddChild(column);

        var head = Kit.Row(10);
        head.AddChild(Kit.Icon("palette", 24, Kit.Ink));
        var title = Kit.Words("Picture and sound", 27, 760, Kit.Ink);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        var close = new MiniButton("x", Kit.Ink) { Name = "Close", Tip = "Close" };
        close.Pressed += () => Toggle(false);
        head.AddChild(close);
        column.AddChild(head);
        column.AddChild(LinenSheet.Divider());

        body = Kit.Column(10);
        scroll = Fields.Scroll(body, 320);
        column.AddChild(scroll);

        var innerW = Width - 68;
        qualityNote = Kit.Words("", 18, 540, Kit.Soft, wrap: true, most: innerW);
        Section("Quality", Qualities.Select((q) => (q.Label, (Action)(() => Commit(() => settings.Quality = q.Quality)), (Func<bool>)(() => settings.Quality == q.Quality))), qualityNote);
        Section("Resolution", Resolutions.Select((r) => (r.Label, (Action)(() => Commit(() => { settings.Scale = r.Scale; settings.Auto = r.Auto; })), (Func<bool>)(() => settings.Scale == r.Scale && (r.Scale != null || settings.Auto == r.Auto)))),
            Kit.Words("How sharp the street is drawn. Auto eases off only while the card cannot keep up.", 18, 540, Kit.Soft, wrap: true, most: innerW));
        Section("People's look", PeopleLooks.Select((l) => (l.Label, (Action)(() => { WritePeopleLook(l.Step); Paint(); }), (Func<bool>)(() => ReadPeopleLook() == l.Step))),
            Kit.Words("0 Life-like, 1 Mild, 2 Stylised. Applied when figures are next cut.", 18, 540, Kit.Soft, wrap: true, most: innerW));
        Section("Interface size", Sizes.Select((z) => (z.Label, (Action)(() => { hud.UiScale = z.Scale; Paint(); }), (Func<bool>)(() => Math.Abs(hud.UiScale - z.Scale) < 0.01f))),
            Kit.Words("Auto grows the HUD with the window, so it reads the same at 1080p and 4K.", 18, 540, Kit.Soft, wrap: true, most: innerW));
        Section("Lines over people", new (string, Action, Func<bool>)[]
        {
            ("Show", () => { Menu.Prefs.Now.PopAmount = Core.Menu.GameSettings.ALL; Menu.Prefs.Save(); Paint(); }, () => Menu.Prefs.Now.PopAmount != Core.Menu.GameSettings.NONE),
            ("Hide", () => { Menu.Prefs.Now.PopAmount = Core.Menu.GameSettings.NONE; Menu.Prefs.Save(); hud.pops.Wipe(); Paint(); }, () => Menu.Prefs.Now.PopAmount == Core.Menu.GameSettings.NONE),
        }, Kit.Words("Friendships, skills, goals, marks and moods, as they change.", 18, 540, Kit.Soft, wrap: true, most: innerW));

        SoundSection(innerW);
        Paint();
    }

    public static int ReadPeopleLook()
    {
        if (FileAccess.FileExists(PeopleLookPath) && int.TryParse(FileAccess.GetFileAsString(PeopleLookPath).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            return Math.Clamp(n, 0, 2);
        return 1;
    }

    public static void WritePeopleLook(int step)
    {
        step = Math.Clamp(step, 0, 2);
        using var file = FileAccess.Open(PeopleLookPath, FileAccess.ModeFlags.Write);
        file?.StoreString(step.ToString(CultureInfo.InvariantCulture));
    }

    void SoundSection(float innerW)
    {
        body.AddChild(LinenSheet.Divider());
        body.AddChild(Kit.Words("Sound", 21, 720, Kit.Ink));
        var s = Hearth.Audio.Soundscape.Settings;
        (string Label, Func<float> Get, Action<float> Set)[] rows =
        {
            ("All", () => s.Master, (v) => s.Master = v),
            ("Voices", () => s.Voice, (v) => s.Voice = v),
            ("Activities", () => s.Activity, (v) => s.Activity = v),
            ("Music", () => s.Music, (v) => s.Music = v),
            ("Ambience", () => s.Ambience, (v) => s.Ambience = v),
            ("Steps, doors", () => s.Effects, (v) => s.Effects = v),
            ("Interface", () => s.Interface, (v) => s.Interface = v),
        };
        foreach (var (label, get, set) in rows)
        {
            var row = Kit.Row(10);
            var name = Kit.Words(label, 18, 600, Kit.Ink);
            name.CustomMinimumSize = new Vector2(114, 0);
            row.AddChild(name);
            var slider = new HSlider
            {
                Name = label, MinValue = 0, MaxValue = 1, Step = 0.05, Value = get(),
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
        if (body.GetChildCount() > 0) body.AddChild(LinenSheet.Divider());
        body.AddChild(Kit.Words(heading, 21, 720, Kit.Ink));
        var group = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        group.AddThemeConstantOverride("h_separation", 8);
        group.AddThemeConstantOverride("v_separation", 8);
        foreach (var (label, press, on) in options)
        {
            var btn = new WovenLabel(label, Kit.Undyed, 19, 640) { High = 44, Pad = 14 };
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

    public void Place(Vector2 frame, float bottom)
    {
        var w = Mathf.Min(Width, frame.X - 68);
        var most = bottom - 24;
        scroll.CustomMinimumSize = Vector2.Zero;
        Root.Size = new Vector2(w, 0);
        var around = Root.GetCombinedMinimumSize().Y;
        var scrollH = Mathf.Min(body.GetCombinedMinimumSize().Y + 8, Mathf.Max(140, most - around));
        scroll.CustomMinimumSize = new Vector2(w - 52, scrollH);
        Root.Size = new Vector2(w, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(frame.X - 34 - Root.Size.X, bottom - Root.Size.Y).Round();
    }
}
