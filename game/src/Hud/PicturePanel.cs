using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Hearth.View;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>The HUD's own setting: its scale (0 follows the window). Kept in <c>user://hud.json</c>.</summary>
public sealed class HudPrefs
{
    public const string Path = "user://hud.json";
    public float Scale { get; set; }
    /// <summary>The small lines over people when something changes (<see cref="PopLines"/>).</summary>
    public bool Pops { get; set; } = true;

    public static HudPrefs Load()
    {
        try
        {
            if (!FileAccess.FileExists(Path)) return new HudPrefs();
            using var file = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
            var read = JsonSerializer.Deserialize<HudPrefs>(file.GetAsText(), Json) ?? new HudPrefs();
            if (!(read.Scale is 0 or (>= 0.75f and <= 3f))) read.Scale = 0;
            return read;
        }
        catch (Exception)
        {
            return new HudPrefs();
        }
    }

    public void Save()
    {
        using var file = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
        file?.StoreString(JsonSerializer.Serialize(this, Json));
    }

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
}

/// <summary>
/// The Picture panel (src/hud/picture.ts), bound to <see cref="PictureSettings"/>: the quality preset,
/// the 3D render scale, and the interface size. Every change is saved and handed to
/// <see cref="GameHud.PictureChanged"/> for the game to apply.
/// </summary>
public sealed class PicturePanel
{
    readonly GameHud hud;
    public PanelContainer Root { get; }
    PictureSettings settings = PictureSettings.Load();
    readonly List<(Button Button, Func<bool> On)> marks = new();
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

    public PicturePanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Sheet", "Picture");
        Root.Visible = false;
        var column = Column(0);
        Root.AddChild(column);

        var header = Row(8);
        var title = Text("PanelTitle", "Picture and sound");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(title);
        var close = Button("CloseButton", "Close", () => Toggle(false), "Close (Esc)");
        close.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        header.AddChild(close);
        column.AddChild(header);
        // Under its title it scrolls when the window is short.
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        column.AddChild(scroll);
        body = Column(0);
        body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var inset = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        inset.AddThemeConstantOverride("margin_right", 10);
        inset.AddChild(body);
        scroll.AddChild(inset);
        column = body;

        qualityNote = Text("NoteLabel", "", wrap: true);
        Section(column, "Quality", Qualities.Select((q) => (q.Label, (Action)(() => Commit(() => settings.Quality = q.Quality)), (Func<bool>)(() => settings.Quality == q.Quality))), qualityNote);
        Section(column, "Resolution", Resolutions.Select((r) => (r.Label, (Action)(() => Commit(() => { settings.Scale = r.Scale; settings.Auto = r.Auto; })), (Func<bool>)(() => settings.Scale == r.Scale && (r.Scale != null || settings.Auto == r.Auto)))),
            Text("NoteLabel", "How sharp the street is drawn. Auto starts from the quality and eases off only while the card cannot keep up.", wrap: true));
        Section(column, "Interface size", Sizes.Select((z) => (z.Label, (Action)(() => { hud.UiScale = z.Scale; Paint(); }), (Func<bool>)(() => Math.Abs(hud.prefs.Scale - z.Scale) < 0.01f))),
            Text("NoteLabel", "Auto grows the HUD with the window, so it reads the same at 1080p and 4K.", wrap: true));
        Section(column, "Lines over people", new (string, Action, Func<bool>)[]
        {
            ("Show", () => { hud.prefs.Pops = true; hud.prefs.Save(); Paint(); }, () => hud.prefs.Pops),
            ("Hide", () => { hud.prefs.Pops = false; hud.prefs.Save(); hud.pops.Wipe(); Paint(); }, () => !hud.prefs.Pops),
        }, Text("NoteLabel", "Friendships, skills, goals, marks and moods, as they change.", wrap: true));
        SoundSection(column);
        Paint();
    }

    readonly List<(HSlider Slider, Func<float> Get)> sliders = new();

    /// <summary>The sound's volumes (<see cref="Hearth.Audio.SoundSettings"/>): a slider each, saved as it moves.</summary>
    void SoundSection(VBoxContainer column)
    {
        column.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        var section = Column(6);
        section.AddChild(Text("SectionLabel", "SOUND"));
        var s = Hearth.Audio.Soundscape.Settings;
        (string Label, Func<float> Get, Action<float> Set)[] rows =
        {
            ("All", () => s.Master, (v) => s.Master = v),
            ("Music", () => s.Music, (v) => s.Music = v),
            ("Ambience", () => s.Ambience, (v) => s.Ambience = v),
            ("Steps, doors", () => s.Effects, (v) => s.Effects = v),
            ("Interface", () => s.Interface, (v) => s.Interface = v),
        };
        foreach (var (label, get, set) in rows)
        {
            var row = Row(8);
            var name = Text("NoteLabel", label);
            name.CustomMinimumSize = new Vector2(92, 0);
            row.AddChild(name);
            var slider = new HSlider
            {
                Name = label, MinValue = 0, MaxValue = 1, Step = 0.05, Value = get(),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                CustomMinimumSize = new Vector2(120, 18), TooltipText = $"{label} volume",
            };
            slider.ValueChanged += (v) => { set((float)v); Hearth.Audio.Soundscape.Save(); };
            row.AddChild(slider);
            section.AddChild(row);
            sliders.Add((slider, get));
        }
        section.AddChild(Text("NoteLabel", "Quiet by default. The street sounds follow the hour and the weather.", wrap: true));
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_bottom", 6);
        pad.AddChild(section);
        column.AddChild(pad);
    }

    void Section(VBoxContainer column, string heading, IEnumerable<(string Label, Action Press, Func<bool> On)> options, Label? note)
    {
        var rule = new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddChild(rule);
        var section = Column(8);
        section.AddChild(Text("SectionLabel", heading.ToUpperInvariant()));
        var group = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        group.AddThemeConstantOverride("h_separation", 6);
        group.AddThemeConstantOverride("v_separation", 6);
        foreach (var (label, press, on) in options)
        {
            var button = Button("SheetButton", label, null, null, toggle: true);
            button.Pressed += () => { press(); };
            group.AddChild(button);
            marks.Add((button, on));
        }
        section.AddChild(group);
        if (note != null) section.AddChild(note);
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_bottom", 6);
        pad.AddChild(section);
        column.AddChild(pad);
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
        foreach (var (button, on) in marks) button.SetPressedNoSignal(on());
        foreach (var (slider, get) in sliders) slider.SetValueNoSignal(get());
        qualityNote.Text = Qualities.First((q) => q.Quality == settings.Quality).Note;
    }

    public void Toggle(bool open)
    {
        if (open)
        {
            hud.ClosePopups(Root);
            settings = PictureSettings.Load();
            Paint();
        }
        Show(Root, open, new Vector2(Root.Size.X, 0));
        if (open && KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
        if (!open)
        {
            var owner = Root.GetViewport()?.GuiGetFocusOwner();
            if (owner != null && Root.IsAncestorOf(owner)) hud.PictureButton.GrabFocus();
        }
    }

    public void Layout(Vector2 size, float shelf)
    {
        var w = Mathf.Min(310, size.X - 36);
        scroll.CustomMinimumSize = Vector2.Zero;
        var around = Root.GetCombinedMinimumSize().Y;
        scroll.CustomMinimumSize = new Vector2(0, Mathf.Clamp(body.GetCombinedMinimumSize().Y, 0, Mathf.Max(0, size.Y - shelf - 18 - 14 - around)));
        Root.Size = new Vector2(w, 0);
        Root.Size = new Vector2(w, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(size.X - 18 - w, 18);
    }
}
