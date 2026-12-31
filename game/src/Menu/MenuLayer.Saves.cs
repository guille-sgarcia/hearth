using System;
using System.Linq;
using Godot;
using Hearth.Core.Menu;
using Hearth.Hud;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Menu;

/// <summary>Saved games in The Thread's kit: open, rename, remove and save into named or automatic slots.</summary>
public sealed partial class MenuLayer
{
    const float ThumbWide = 160, ThumbHigh = 90;

    void LoadPage()
    {
        Head("folder-open", "Load game");
        var saves = host.Slots.List();
        if (saves.Count == 0) { body.AddChild(Kit.Words("Nothing is saved yet.", 19, 560, Kit.Soft)); return; }
        bool primaryUsed = false;
        foreach (var slot in saves)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            if (!slot.Damaged)
            {
                var ground = !primaryUsed ? Kit.Green : Kit.Clear;
                primaryUsed = true;
                var play = new Pill("Play", ground, 19, 700) { Name = "Play", Icon = "play", High = 44, Pad = 14, Tip = "Open this day" };
                play.Pressed += () => Open(here);
                buttons.AddChild(play);

                var rename = new MiniButton("pencil-simple", Kit.Ink) { Tip = "Rename" };
                rename.Pressed += () => Ask("What is it called?", "", slot.Card.Title,
                    ("Keep", () => { host.Slots.Rename(here.Id, Typed); Again("load"); }),
                    ("Cancel", null));
                buttons.AddChild(rename);
            }
            var remove = new MiniButton("trash", Kit.Ink) { Tip = "Remove" };
            remove.Pressed += () => Ask("Remove this save?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}. It cannot be brought back.",
                ("Remove", () => { host.Slots.Delete(here.Id); Again("load"); }),
                ("Cancel", null));
            buttons.AddChild(remove);
            body.AddChild(row);
        }
    }

    void Open(SaveSlot slot)
    {
        void Go() => Do("Opening the day…", () => host.Load(slot.Id));
        if (title) Go();
        else Ask("Leave this day?", $"Whatever happened since you last saved is lost when {slot.Label} opens.", ("Open it", Go), ("Stay", null));
    }

    void SavePage()
    {
        Head("floppy-disk", "Save game");
        var saves = host.Slots.List().Where((slot) => slot.Kind == SaveKind.Named).ToList();
        body.AddChild(Kit.Words("A new save", 21, 720, Kit.Ink));
        var fresh = Kit.Row(10);
        var name = Line(host.Day is { } day ? $"{(day.Household.Length > 0 ? day.Household : day.Person)}, day {day.Day:0}" : "");
        fresh.AddChild(name);
        void Keep() => SaveIn(host.Slots.NewId(), name.Text);
        name.TextSubmitted += (_) => Keep();
        var saveBtn = new Pill("Save", Kit.Green, 19, 720) { Name = "Save", Icon = "floppy-disk", High = 46, Pad = 18, Tip = "Save the day under this name" };
        saveBtn.Pressed += Keep;
        fresh.AddChild(saveBtn);
        body.AddChild(fresh);

        if (saves.Count == 0) return;
        body.AddChild(GlassSheet.Divider());
        body.AddChild(Kit.Words("Or over an older one", 21, 720, Kit.Ink));
        foreach (var slot in saves)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            var over = new Pill("Save here", Kit.Clear, 19, 660) { High = 44, Pad = 14 };
            over.Pressed += () => Ask("Save over this one?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}.",
                ("Save here", () => SaveIn(here.Id, here.Card.Title)),
                ("Cancel", null));
            buttons.AddChild(over);
            body.AddChild(row);
        }
    }

    void SaveIn(string id, string name) => Do("Saving the day…", () => host.Save(id, SaveSlots.Title(name)), () => { Again("save"); Say("Saved."); });

    void Again(string what)
    {
        var at = scroll.ScrollVertical;
        if (title) TitleChoices(); else PauseChoices();
        if (what == "load" && host.Slots.List().Count == 0) { CloseSheet(); return; }
        Open(what);
        Callable.From(() => scroll.ScrollVertical = at).CallDeferred();
    }

    static Control SlotRow(SaveSlot slot, out Container buttons)
    {
        var card = new PanelContainer { Name = $"Slot-{slot.Id}", MouseFilter = Control.MouseFilterEnum.Ignore };
        var box = new StyleBoxFlat { BgColor = new Color(Colors.White, 0.90f), BorderColor = new Color(Kit.Ink, 0.14f), ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 12, ContentMarginBottom = 12, AntiAliasingSize = 0.7f };
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(16);
        card.AddThemeStyleboxOverride("panel", box);

        var row = Kit.Row(14);
        card.AddChild(row);

        var thumbFrame = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        var frameBox = new StyleBoxFlat { BgColor = Color.FromHtml("#e9f2fa"), BorderColor = new Color(Kit.Ink, 0.14f), ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3, AntiAliasingSize = 0.7f };
        frameBox.SetBorderWidthAll(1);
        frameBox.SetCornerRadiusAll(10);
        thumbFrame.AddThemeStyleboxOverride("panel", frameBox);

        var picture = Picture(slot.Thumb);
        if (picture != null)
            thumbFrame.AddChild(new TextureRect
            {
                Texture = picture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                CustomMinimumSize = new Vector2(ThumbWide, ThumbHigh), MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = true,
            });
        else
        {
            var none = new CenterContainer { CustomMinimumSize = new Vector2(ThumbWide, ThumbHigh), MouseFilter = Control.MouseFilterEnum.Ignore };
            none.AddChild(Kit.Words("No picture", 18, 540, Kit.Soft));
            thumbFrame.AddChild(none);
        }
        row.AddChild(thumbFrame);

        var words = Kit.Column(2);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(words);
        words.AddChild(Kit.Words(slot.Label, 22, 740, Kit.Ink, most: 340));
        if (slot.Damaged)
        {
            var warn = Kit.Row(6);
            warn.AddChild(Kit.Icon("warning", 18, Kit.LowInk));
            warn.AddChild(Kit.Words("This save is damaged and cannot be opened.", 18, 640, Kit.LowInk, wrap: true, most: 320));
            words.AddChild(warn);
        }
        else
        {
            words.AddChild(Kit.Words(Who(slot.Card), 19, 600, Kit.Ink, most: 340));
            words.AddChild(Kit.Words($"Day {slot.Card.Day:0} · {When(slot.Card)}", 18, 540, Kit.Soft, figures: true));
            words.AddChild(Kit.Words($"Saved {SaveSlots.Ago(slot.SavedAt, DateTime.UtcNow)}", 18, 540, Kit.Soft));
            if (slot.Earlier)
            {
                var warn = Kit.Row(6);
                warn.AddChild(Kit.Icon("warning", 18, Kit.LowInk));
                warn.AddChild(Kit.Words("The last save here is damaged; this is the one before it.", 18, 640, Kit.LowInk, wrap: true, most: 320));
                words.AddChild(warn);
            }
        }
        buttons = Kit.Row(6);
        ((Control)buttons).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(buttons);
        return card;
    }
}
