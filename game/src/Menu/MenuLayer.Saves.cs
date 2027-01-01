using System;
using System.Collections.Generic;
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

    const string LOOKING = "Looking at your saves…", NOTHING = "Nothing is saved yet";

    /// <summary>What is saved, as it was last looked at, with the pictures decoded.</summary>
    sealed record Shelf(List<SaveSlot> Slots, string? Trouble, Dictionary<string, Image> Pictures);
    /// <summary>Null while the saves are being read.</summary>
    Shelf? shelf;
    /// <summary>While they are read again: as they were last seen in this menu, for the choices in the column. Null: never yet.</summary>
    Shelf? last;
    Shelf? Known => shelf ?? last;
    int looks;
    /// <summary>Where the list stood before it was read again, and for which look.</summary>
    int heldAt, heldFor = -1;
    /// <summary>The saves are still being read.</summary>
    public bool Reading => shelf == null;
    /// <summary>The page that is open beside the choices; empty when none is.</summary>
    internal string Page => page;
    /// <summary>A test's: done on the other thread before the saves are listed (wait, or throw).</summary>
    internal static Action? Before;
    /// <summary>There may be something to load, as far as is known.</summary>
    bool Loadable => Known is not { Slots.Count: 0, Trouble: null };
    /// <summary>Puts the saves on the page that is open, when that shows any.</summary>
    Action? fillSaves;

    /// <summary>
    /// Look at the saves again, on another thread: a folder with many of them, a slow disk or a sleeping one must not hold the
    /// picture still. What is there within a frame is drawn at once; else the menu comes first and the saves when they are read.
    /// </summary>
    void Look()
    {
        var mine = ++looks;
        var work = ahead ?? Read();
        ahead = null;
        if (shelf != null) last = shelf;
        shelf = work.Wait(4) ? work.Result : null;
        if (shelf == null) Arrive(work, mine);
    }

    System.Threading.Tasks.Task<Shelf>? ahead;
    /// <summary>The pause menu is about to open: the saves are read while the street is drawn once more without the HUD.</summary>
    public void Ahead() => ahead = Read();

    System.Threading.Tasks.Task<Shelf> Read()
    {
        var slots = host.Slots;
        return Beside.Run(System.Threading.Tasks.Task.Run(() =>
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
        }));
    }

    async void Arrive(System.Threading.Tasks.Task<Shelf> work, int mine)
    {
        // (Not before the menu is up, however soon they are read.)
        var found = await Arrival.Later(work);
        // (Not between a button's going down and coming up: the click would be lost with the button.)
        while (IsInstanceValid(this) && IsInsideTree() && (Input.IsMouseButtonPressed(MouseButton.Left) || KitButton.Held)) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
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
        var at = heldFor == looks && page.Length > 0 ? heldAt : scroll.ScrollVertical;
        if (shelf != null) heldFor = -1;
        Stay();
        if (title) TitleChoices(); else PauseChoices();
        // (The page of saves stays open when it turns out that there are none, and says so.)
        fillSaves?.Invoke();
        MarkPageButtons();
        Relayout();
        HudParts.Later(scroll, () => scroll.ScrollVertical = at);
        if (!asks.Visible && GetViewport().GuiGetFocusOwner() == null) FocusFirst(page.Length > 0 ? body : choices);
    }

    void LoadPage()
    {
        Head("Load game");
        Look();
        var rows = Kit.Column(10);
        body.AddChild(rows);
        fillSaves = () => FillLoad(rows);
        fillSaves();
    }

    void FillLoad(Container rows)
    {
        HudParts.Clear(rows);
        if (shelf == null) { rows.AddChild(Kit.Words(LOOKING, 19, 560, Kit.Soft)); return; }
        if (shelf.Trouble != null) rows.AddChild(Warning($"{shelf.Trouble}.", 560));
        else if (shelf.Slots.Count == 0) rows.AddChild(Kit.Words("Nothing is saved yet.", 19, 560, Kit.Soft));
        var primary = false;
        foreach (var slot in shelf.Slots)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            if (!slot.Damaged)
            {
                var play = new Pill("Play", !primary ? Kit.Green : Kit.Clear, 19, 700) { Name = "Play", Icon = "play", High = 44, Pad = 14, Tip = "Open this day" };
                primary = true;
                play.Pressed += () => Open(here);
                buttons.AddChild(play);

                var rename = new MiniButton("pencil-simple", Kit.Ink) { Tip = "Rename" };
                rename.Pressed += () => Ask("What is it called?", "", slot.Card.Title, ("Keep", () => Change("Renaming…", () => host.Slots.Rename(here, Typed))), ("Cancel", null));
                buttons.AddChild(rename);
            }
            var remove = new MiniButton("trash", Kit.Ink) { Tip = "Remove" };
            remove.Pressed += () => Ask("Remove this save?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}. It cannot be brought back.", ("Remove", () => Change("Removing…", () => host.Slots.Delete(here), here)), ("Cancel", null));
            buttons.AddChild(remove);
            rows.AddChild(row);
        }
    }

    void Open(SaveSlot slot)
    {
        void Go() => Do("Opening the day…", () => host.Load(slot), failed: Refresh, day: true);
        if (title) Go();
        else Ask("Leave this day?", $"Whatever happened since you last saved is lost when {slot.Label} opens.", ("Open it", Go), ("Stay", null));
    }

    void SavePage()
    {
        Head("Save game");
        Look();
        var anew = Kit.Column(8);
        anew.AddChild(Kit.Words("A new save", 21, 720, Kit.Ink));
        var fresh = Kit.Row(10);
        var name = Line(host.Day is { } day ? $"{(day.Household.Length > 0 ? day.Household : day.Person)}, day {day.Day:0}" : "");
        fresh.AddChild(name);
        void Keep() => SaveIn(SaveDesk.NEW, name.Text, null);
        name.TextSubmitted += (_) => Keep();
        var saveBtn = new Pill("Save", Kit.Green, 19, 720) { Name = "Save", Icon = "floppy-disk", High = 46, Pad = 18, Tip = "Save the day under this name" };
        saveBtn.Pressed += Keep;
        fresh.AddChild(saveBtn);
        anew.AddChild(fresh);
        body.AddChild(GlassSheet.Card(anew, 14, 12));

        var rows = Kit.Column(12);
        body.AddChild(rows);
        fillSaves = () => FillSave(rows);
        fillSaves();
    }

    void FillSave(Container rows)
    {
        HudParts.Clear(rows);
        if (shelf == null) { rows.AddChild(Kit.Words(LOOKING, 19, 560, Kit.Soft)); return; }
        if (shelf.Trouble != null) rows.AddChild(Warning($"{shelf.Trouble}.", 560));
        var saves = shelf.Slots.Where((slot) => slot.Kind == SaveKind.Named).ToList();
        if (saves.Count == 0) return;
        rows.AddChild(Kit.Words("Or over an older one", 21, 720, Kit.Ink));
        foreach (var slot in saves)
        {
            var here = slot;
            var row = SlotRow(slot, out var buttons);
            var over = new Pill("Save here", Kit.Clear, 19, 660) { High = 44, Pad = 14 };
            over.Pressed += () => Ask("Save over this one?", $"{slot.Label}: {Who(slot.Card)}, {When(slot.Card)}.", ("Save here", () => SaveIn(here.Id, here.Card.Title, here)), ("Cancel", null));
            buttons.AddChild(over);
            rows.AddChild(row);
        }
    }

    /// <param name="over">The save the player saw there and chose to write over.</param>
    void SaveIn(string id, string name, SaveSlot? over) => Do("Saving the day…", () => host.Save(id, SaveSlots.Title(name), over), () => { Again("save"); Say("Saved."); }, Refresh);

    /// <summary>Change the saves off the drawing thread: one that is being written is waited for.</summary>
    /// <param name="gone">The one that is not there any more after it.</param>
    void Change(string doing, Action work, SaveSlot? gone = null) => Do(doing, () => System.Threading.Tasks.Task.Run(() => { work(); return (string?)null; }), () =>
    {
        if (gone != null && Known is { } had) (shelf, last) = (had with { Slots = had.Slots.Where((slot) => slot.Id != gone.Id).ToList() }, null);
        Again("load");
    }, Refresh);

    void Again(string what)
    {
        var at = scroll.ScrollVertical;
        Open(what);
        if (title) TitleChoices(); else PauseChoices();
        MarkPageButtons();
        if (what == "load" && !Loadable) { CloseSheet(); return; }
        // (The saves are still being read: Shelved goes back to the place when they are on the page.)
        if (shelf == null) { (heldAt, heldFor) = (at, looks); return; }
        HudParts.Later(scroll, () => scroll.ScrollVertical = at);
    }

    /// <summary>A saved game: its picture, its name, whose day it is and when it was kept.</summary>
    Control SlotRow(SaveSlot slot, out Container buttons)
    {
        var row = Kit.Row(14);
        var card = GlassSheet.Card(row, 14, 12);
        card.Name = $"Slot-{slot.Id}";

        var thumbFrame = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        var frameBox = new StyleBoxFlat { BgColor = Color.FromHtml("#e9f2fa"), BorderColor = new Color(Kit.Ink, 0.14f), ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3, AntiAliasingSize = 0.7f };
        frameBox.SetBorderWidthAll(1);
        frameBox.SetCornerRadiusAll(10);
        thumbFrame.AddThemeStyleboxOverride("panel", frameBox);

        var picture = shelf!.Pictures.TryGetValue(slot.Id, out var image) ? ImageTexture.CreateFromImage(image) : null;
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
            words.AddChild(Warning("This save is damaged and cannot be opened.", 320));
        }
        else
        {
            words.AddChild(Kit.Words(Who(slot.Card), 19, 600, Kit.Ink, most: 340));
            words.AddChild(Kit.Words($"Day {slot.Card.Day:0} · {When(slot.Card)}", 18, 540, Kit.Soft, figures: true));
            words.AddChild(Kit.Words($"Saved {SaveSlots.Ago(slot.SavedAt, DateTime.UtcNow)}", 18, 540, Kit.Soft));
            if (slot.Held) words.AddChild(Warning("Another program is using this file just now.", 320));
            if (slot.Earlier) words.AddChild(Warning("The last save here is damaged; this is the one before it.", 320));
        }
        buttons = Kit.Row(6);
        ((Control)buttons).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(buttons);
        return card;
    }
}
