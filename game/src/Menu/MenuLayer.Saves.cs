using System;
using System.Linq;
using Godot;
using Hearth.Core.Menu;
using Hearth.Hud;
using static Hearth.Hud.HudParts;

namespace Hearth.Menu;

/// <summary>The saved games: a page to open, rename and remove them, and a page to save the day in one.</summary>
public sealed partial class MenuLayer
{
    const float ThumbWide = 144, ThumbHigh = 81;

    void LoadPage()
    {
        Head("folder-open", "Load game");
        var saves = host.Slots.List();
        if (saves.Count == 0) { body.AddChild(Text("NoteLabel", "Nothing is saved yet.")); return; }
        foreach (var slot in saves)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            if (!slot.Damaged) buttons.AddChild(Button("SheetButton", "Play", () => Open(here), "Open this day").With("play"));
            if (!slot.Damaged) buttons.AddChild(IconButton("CloseButton", "pencil-simple", () => Ask("What is it called?", "", slot.Card.Title, ("Keep", () => Change("Renaming…", () => host.Slots.Rename(here.Id, Typed))), ("Cancel", null)), "Rename"));
            buttons.AddChild(IconButton("CloseButton", "trash", () => Ask("Remove this save?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}. It cannot be brought back.", ("Remove", () => Change("Removing…", () => host.Slots.Delete(here.Id))), ("Cancel", null)), "Remove"));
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
        body.AddChild(Text("SectionLabel", "A new save"));
        var fresh = Row(8);
        var name = Line(host.Day is { } day ? $"{(day.Household.Length > 0 ? day.Household : day.Person)}, day {day.Day:0}" : "");
        fresh.AddChild(name);
        void Keep() => SaveIn(SaveDesk.NEW, name.Text);
        name.TextSubmitted += (_) => Keep();
        fresh.AddChild(Button("PrimaryButton", "Save", Keep, "Save the day under this name"));
        body.AddChild(fresh);
        if (saves.Count == 0) return;
        body.AddChild(Text("SectionLabel", "Or over an older one"));
        foreach (var slot in saves)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            buttons.AddChild(Button("SheetButton", "Save here", () => Ask("Save over this one?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}.", ("Save here", () => SaveIn(here.Id, here.Card.Title)), ("Cancel", null))));
            body.AddChild(row);
        }
    }

    void SaveIn(string id, string name) => Do("Saving the day…", () => host.Save(id, SaveSlots.Title(name)), () => { Again("save"); Say("Saved."); });

    /// <summary>Change the saves off the drawing thread: one that is being written is waited for.</summary>
    void Change(string doing, Action work) => Do(doing, () => System.Threading.Tasks.Task.Run(() => { work(); return (string?)null; }), () => Again("load"));

    /// <summary>Draw a page again after it changed something, and the choices with it.</summary>
    void Again(string what)
    {
        var at = scroll.ScrollVertical;
        if (title) TitleChoices(); else PauseChoices();
        if (what == "load" && host.Slots.List().Count == 0) { CloseSheet(); return; }
        Open(what);
        Callable.From(() => scroll.ScrollVertical = at).CallDeferred();
    }

    /// <summary>A saved game: its picture, its name, whose day it is and when it was kept.</summary>
    static Control SlotRow(SaveSlot slot, out Container buttons)
    {
        var card = Make<PanelContainer>("FlatCard", $"Slot-{slot.Id}");
        var row = Row(12);
        card.AddChild(row);
        var picture = Picture(slot.Thumb);
        if (picture != null) row.AddChild(new TextureRect
        {
            Texture = picture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            CustomMinimumSize = new Vector2(ThumbWide, ThumbHigh), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = true,
        });
        else
        {
            var none = new CenterContainer { CustomMinimumSize = new Vector2(ThumbWide, ThumbHigh), MouseFilter = Control.MouseFilterEnum.Ignore };
            none.AddChild(Text("FaintLabel", "No picture"));
            row.AddChild(none);
        }
        var words = Column(2);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(words);
        words.AddChild(Text("CardTitle", slot.Label, wrap: true));
        if (slot.Damaged) words.AddChild(Text("RentNote", "This save is damaged and cannot be opened.", wrap: true));
        else
        {
            words.AddChild(Text("BodyLabel", Who(slot.Card), wrap: true));
            words.AddChild(Text("NoteLabel", $"Day {slot.Card.Day:0} · {When(slot.Card)}", wrap: true));
            words.AddChild(Text("FaintLabel", $"Saved {SaveSlots.Ago(slot.SavedAt, DateTime.UtcNow)}", wrap: true));
            if (slot.Held) words.AddChild(Text("RentNote", "Another program is using this file just now.", wrap: true));
            if (slot.Earlier) words.AddChild(Text("RentNote", "The last save here is damaged; this is the one before it.", wrap: true));
        }
        buttons = Row(6);
        ((Control)buttons).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(buttons);
        return card;
    }
}
