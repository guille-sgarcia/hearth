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

    static readonly (PictureQuality Quality, string Label, string Note)[] Qualities =
    {
        (PictureQuality.Low, "Low", "No global light or fog; FXAA and a 75% render. For slower machines."),
        (PictureQuality.Medium, "Medium", "Global light, soft corners and fog; 2× MSAA."),
        (PictureQuality.High, "High", "Everything on: reflections, indirect light, 4× MSAA and sharper shadows."),
    };

    static readonly (float? Scale, string Label)[] Resolutions = { (null, "Preset"), (0.75f, "75%"), (1f, "Full") };
    static readonly (float Scale, string Label)[] Sizes = { (0, "Auto"), (1f, "100%"), (1.25f, "125%"), (1.5f, "150%"), (2f, "200%") };

    public PicturePanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Sheet", "Picture");
        Root.Visible = false;
        var column = Column(0);
        Root.AddChild(column);

        var header = Row(8);
        var title = Text("PanelTitle", "Picture");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(title);
        var close = Button("CloseButton", "Close", () => Toggle(false), "Close (Esc)");
        close.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        header.AddChild(close);
        column.AddChild(header);

        qualityNote = Text("NoteLabel", "", wrap: true);
        Section(column, "Quality", Qualities.Select((q) => (q.Label, (Action)(() => Commit(() => settings.Quality = q.Quality)), (Func<bool>)(() => settings.Quality == q.Quality))), qualityNote);
        Section(column, "Resolution", Resolutions.Select((r) => (r.Label, (Action)(() => Commit(() => settings.Scale = r.Scale)), (Func<bool>)(() => settings.Scale == r.Scale))),
            Text("NoteLabel", "How sharp the street is drawn. Preset follows the quality.", wrap: true));
        Section(column, "Interface size", Sizes.Select((z) => (z.Label, (Action)(() => { hud.UiScale = z.Scale; Paint(); }), (Func<bool>)(() => Math.Abs(hud.prefs.Scale - z.Scale) < 0.01f))),
            Text("NoteLabel", "Auto grows the HUD with the window, so it reads the same at 1080p and 4K.", wrap: true));
        Paint();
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

    public void Layout(Vector2 size)
    {
        var w = Mathf.Min(300, size.X - 36);
        Root.Size = new Vector2(w, 0);
        Root.Size = new Vector2(w, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(size.X - 18 - w, 18);
    }
}
