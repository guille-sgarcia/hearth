using System;
using System.Collections.Generic;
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

    const string LOOKING = "Looking at your saves…", NOTHING = "Nothing is saved yet";

    /// <summary>What is saved, as it was last looked at, with the pictures decoded.</summary>
    sealed record Shelf(List<SaveSlot> Slots, string? Trouble, Dictionary<string, Image> Pictures);
    /// <summary>Null while the saves are being read.</summary>
    Shelf? shelf;
    int looks;
    /// <summary>The saves are still being read.</summary>
    public bool Reading => shelf == null;
    /// <summary>The page that is open beside the choices; empty when none is.</summary>
    internal string Page => page;
    /// <summary>A test's: done on the other thread before the saves are listed (wait, or throw).</summary>
    internal static Action? Before;
    /// <summary>There may be something to load, as far as is known.</summary>
    bool Loadable => shelf is not { Slots.Count: 0, Trouble: null };
    /// <summary>Puts the saves on the page that is open, when that shows any.</summary>
    Action? fillSaves;

    /// <summary>
    /// Look at the saves again, on another thread: a folder with many of them, a slow disk or a sleeping one must not hold the
    /// picture still. What is there within a frame is drawn at once; else the menu comes first and the saves when they are read.
    /// </summary>
    void Look()
    {
        var mine = ++looks;
        var slots = host.Slots;
        var work = System.Threading.Tasks.Task.Run(() =>
        {
            var pictures = new Dictionary<string, Image>();
            try
            {
                Before?.Invoke();
                var all = slots.List(out var trouble);
                foreach (var slot in all)
                    if (Picture(slot.Thumb) is { } picture) pictures[slot.Id] = picture;
                return new Shelf(all, trouble, pictures);
            }
            catch (Exception error) { return new Shelf(new(), $"Your saved games cannot be listed just now. They have not been touched ({error.Message})", pictures); }
        });
        shelf = work.Wait(16) ? work.Result : null;
        if (shelf == null) Arrive(work, mine);
    }

    async void Arrive(System.Threading.Tasks.Task<Shelf> work, int mine)
    {
        // (Not before the menu is up, however soon they are read.)
        var found = await Arrival.Later(work);
        // (Not between a button's going down and coming up: the click would be lost with the button.)
        while (IsInstanceValid(this) && IsInsideTree() && Input.IsMouseButtonPressed(MouseButton.Left)) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (mine != looks || !IsInstanceValid(this) || !IsInsideTree() || !Active) return;
        shelf = found;
        Shelved();
    }

    /// <summary>Look at the saves again and show them as they are now, on the page that is open too.</summary>
    void Refresh()
    {
        Look();
        Shelved();
    }

    void Shelved()
    {
        // (Only a question is up: OpenQuestion.)
        if (!column.Visible) return;
        var at = scroll.ScrollVertical;
        Stay();
        if (title) TitleChoices(); else PauseChoices();
        // (The page of saves stays open when it turns out that there are none, and says so.)
        fillSaves?.Invoke();
        foreach (var button in choices.GetChildren().OfType<BaseButton>()) button.SetPressedNoSignal(page.Length > 0 && button.GetMeta("page", "").AsString() == page);
        Relayout();
        Later(scroll, () => scroll.ScrollVertical = at);
        if (!asks.Visible && GetViewport().GuiGetFocusOwner() == null) FocusFirst(page.Length > 0 ? body : choices);
    }

    void LoadPage()
    {
        Head("folder-open", "Load game");
        Look();
        var rows = Column(10);
        body.AddChild(rows);
        fillSaves = () => FillLoad(rows);
        fillSaves();
    }

    void FillLoad(Container rows)
    {
        Clear(rows);
        if (shelf == null) { rows.AddChild(Text("NoteLabel", LOOKING)); return; }
        if (shelf.Trouble != null) rows.AddChild(Text("RentNote", $"{shelf.Trouble}.", wrap: true));
        else if (shelf.Slots.Count == 0) rows.AddChild(Text("NoteLabel", $"{NOTHING}."));
        foreach (var slot in shelf.Slots)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            if (!slot.Damaged) buttons.AddChild(Button("SheetButton", "Play", () => Open(here), "Open this day").With("play"));
            if (!slot.Damaged) buttons.AddChild(IconButton("CloseButton", "pencil-simple", () => Ask("What is it called?", "", slot.Card.Title, ("Keep", () => Change("Renaming…", () => host.Slots.Rename(here, Typed))), ("Cancel", null)), "Rename"));
            buttons.AddChild(IconButton("CloseButton", "trash", () => Ask("Remove this save?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}. It cannot be brought back.", ("Remove", () => Change("Removing…", () => host.Slots.Delete(here))), ("Cancel", null)), "Remove"));
            rows.AddChild(row);
        }
    }

    void Open(SaveSlot slot)
    {
        void Go() => Do("Opening the day…", () => host.Load(slot), failed: Refresh);
        if (title) Go();
        else Ask("Leave this day?", $"Whatever happened since you last saved is lost when {slot.Label} opens.", ("Open it", Go), ("Stay", null));
    }

    void SavePage()
    {
        Head("floppy-disk", "Save game");
        Look();
        body.AddChild(Text("SectionLabel", "A new save"));
        var fresh = Row(8);
        var name = Line(host.Day is { } day ? $"{(day.Household.Length > 0 ? day.Household : day.Person)}, day {day.Day:0}" : "");
        fresh.AddChild(name);
        void Keep() => SaveIn(SaveDesk.NEW, name.Text, null);
        name.TextSubmitted += (_) => Keep();
        fresh.AddChild(Button("PrimaryButton", "Save", Keep, "Save the day under this name"));
        body.AddChild(fresh);
        var rows = Column(10);
        body.AddChild(rows);
        fillSaves = () => FillSave(rows);
        fillSaves();
    }

    void FillSave(Container rows)
    {
        Clear(rows);
        if (shelf == null) { rows.AddChild(Text("NoteLabel", LOOKING)); return; }
        if (shelf.Trouble != null) rows.AddChild(Text("RentNote", $"{shelf.Trouble}.", wrap: true));
        var saves = shelf.Slots.Where((slot) => slot.Kind == SaveKind.Named).ToList();
        if (saves.Count == 0) return;
        rows.AddChild(Text("SectionLabel", "Or over an older one"));
        foreach (var slot in saves)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            buttons.AddChild(Button("SheetButton", "Save here", () => Ask("Save over this one?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}.", ("Save here", () => SaveIn(here.Id, here.Card.Title, here)), ("Cancel", null))));
            rows.AddChild(row);
        }
    }

    /// <param name="over">The save the player saw there and chose to write over.</param>
    void SaveIn(string id, string name, SaveSlot? over) => Do("Saving the day…", () => host.Save(id, SaveSlots.Title(name), over), () => { Again("save"); Say("Saved."); }, Refresh);

    /// <summary>Change the saves off the drawing thread: one that is being written is waited for.</summary>
    void Change(string doing, Action work) => Do(doing, () => System.Threading.Tasks.Task.Run(() => { work(); return (string?)null; }), () => Again("load"), Refresh);

    /// <summary>Draw a page again after it changed something, and the choices with it.</summary>
    void Again(string what)
    {
        var at = scroll.ScrollVertical;
        Open(what);
        if (title) TitleChoices(); else PauseChoices();
        foreach (var button in choices.GetChildren().OfType<BaseButton>()) button.SetPressedNoSignal(button.GetMeta("page", "").AsString() == page);
        if (what == "load" && !Loadable) { CloseSheet(); return; }
        Later(scroll, () => scroll.ScrollVertical = at);
    }

    /// <summary>A saved game: its picture, its name, whose day it is and when it was kept.</summary>
    Control SlotRow(SaveSlot slot, out Container buttons)
    {
        var card = Make<PanelContainer>("FlatCard", $"Slot-{slot.Id}");
        var row = Row(12);
        card.AddChild(row);
        var picture = shelf!.Pictures.TryGetValue(slot.Id, out var image) ? ImageTexture.CreateFromImage(image) : null;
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
