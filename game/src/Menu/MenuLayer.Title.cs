using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Menu;
using Hearth.Hud;
using static Hearth.Hud.HudParts;
using SimTime = Hearth.Core.Sim.Time;

namespace Hearth.Menu;

/// <summary>The two columns of choices (the title screen's, the pause menu's) and the page that begins a new game.</summary>
public sealed partial class MenuLayer
{
    void Heading(string kind, string name, string line)
    {
        choices.AddChild(Text(kind, name));
        if (line.Length > 0) choices.AddChild(Text("NoteLabel", line, wrap: true));
        choices.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
    }

    static string When(SaveCard card) => $"{card.Date}, {SimTime.FormatClock(card.Minute)}";
    static string Who(SaveCard card) => string.Join(" · ", new[] { card.Person, card.Household }.Where((part) => part.Length > 0));

    void TitleChoices()
    {
        Clear(choices);
        Heading("GameTitle", "Hearth", "A life on Cinder Lane");
        var newest = shelf?.Slots.FirstOrDefault((slot) => !slot.Damaged);
        if (newest != null) choices.AddChild(Choice("Continue", "play", $"{Who(newest.Card)}\n{When(newest.Card)}", () => Do("Opening the day…", () => host.Load(newest), failed: Refresh), first: true));
        else if (shelf == null) choices.AddChild(Text("NoteLabel", LOOKING));
        choices.AddChild(Choice("New game", "house-line", newest == null ? "Choose a household, or make one your own" : "", () => Toggle("new"), "new", first: false));
        if (shelf is { Slots.Count: > 0 }) choices.AddChild(Choice("Load game", "folder-open", "", () => Toggle("load"), "load"));
        choices.AddChild(Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings"));
        choices.AddChild(Choice("Quit", "sign-out", "", () => Leave(true)));
        if (host.News is { } news) choices.AddChild(Text("RentNote", news, wrap: true));
        // (As the game started it was said already.)
        if (shelf?.Trouble is { } trouble && host.News?.Contains(trouble) != true) choices.AddChild(Text("RentNote", $"{trouble}.", wrap: true));
        choices.AddChild(Text("NoteLabel", AppVersion.Line));
    }

    void PauseChoices()
    {
        Clear(choices);
        var day = host.Day;
        Heading("PauseTitle", "Paused", day != null ? $"{Who(day)}\n{When(day)}" : "");
        choices.AddChild(Choice("Go on", "play", "", () => host.Resume(), first: true));
        choices.AddChild(Choice("Save game", "floppy-disk", "", () => Toggle("save"), "save"));
        if (shelf is not { Slots.Count: 0, Trouble: null }) choices.AddChild(Choice("Load game", "folder-open", "", () => Toggle("load"), "load"));
        choices.AddChild(Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings"));
        choices.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        choices.AddChild(Choice("Title screen", "door-open", "", () => Leave(false)));
        choices.AddChild(Choice("Quit", "sign-out", "", () => Leave(true)));
    }

    /// <summary>The title's choices again, with the news in them.</summary>
    public void Fresh() { if (OnTitle) TitleChoices(); }

    void Toggle(string what)
    {
        if (busy) return;
        if (page == what) CloseSheet();
        else Open(what);
    }

    // ---- A new game

    List<StartHome>? homes;
    string? homeId, personId;

    void NewPage()
    {
        Head("house-line", "New game");
        if (homes == null)
        {
            status.Text = "Looking up and down the lane…";
            LookUp();
            return;
        }
        DrawHomes();
    }

    async void LookUp()
    {
        List<StartHome> found;
        try { found = await host.Homes(); }
        catch (Exception error) { if (IsInsideTree()) Say(error.Message); return; }
        homes = found;
        if (!IsInsideTree() || page != "new") return;
        Say("");
        DrawHomes();
        FocusFirst(body);
    }

    void DrawHomes()
    {
        Clear(body);
        Clear(sheetFoot);
        var picked = homes!.FirstOrDefault((home) => home.Id == homeId) ?? homes![0];
        homeId = picked.Id;
        var person = picked.People.FirstOrDefault((one) => one.Id == personId) ?? picked.People[0];
        personId = person.Id;
        body.AddChild(Text("SectionLabel", "Who will you play?"));
        foreach (var home in homes!)
        {
            var card = Make<PanelContainer>("FlatCard", $"Home-{home.Id}");
            var column = Column(8);
            card.AddChild(column);
            var head = Row(10);
            var name = Text("CardTitle", home.Name);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            head.AddChild(name);
            var facts = Text("MetaLabel", $"{home.Tenure} · {home.Marks:0} marks");
            facts.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            head.AddChild(facts);
            column.AddChild(head);
            var people = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            people.AddThemeConstantOverride("h_separation", 8);
            people.AddThemeConstantOverride("v_separation", 8);
            foreach (var one in home.People) people.AddChild(PersonCard(home, one, one == person));
            column.AddChild(people);
            body.AddChild(card);
        }
        sheetFoot.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        var foot = Row(8);
        var chosen = Text("BodyLabel", $"{person.Name}, {picked.Name}", wrap: true);
        chosen.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chosen.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        foot.AddChild(chosen);
        foot.AddChild(Button("SheetButton", "Make them my own", () => Start(true), "Their looks and clothes first, in the creator; then the first morning").With("palette"));
        var play = Button("PrimaryButton", "Begin", () => Start(false), "Play them as they are");
        foot.AddChild(play);
        sheetFoot.AddChild(foot);
        Relayout();
    }

    Button PersonCard(StartHome home, StartPerson person, bool chosen)
    {
        var face = Row(8);
        var picture = new Portrait { CustomMinimumSize = new Vector2(38, 50), MouseFilter = Control.MouseFilterEnum.Ignore };
        picture.SetLook(person.Look);
        face.AddChild(picture);
        var words = Column(0);
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        words.AddChild(Text("GoalTitle", person.Name));
        words.AddChild(Text("MetaLabel", person.Line));
        face.AddChild(words);
        if (chosen) face.AddChild(HudIcons.Icon("check-circle", 18, HudTheme.Green));
        var button = Composed("CardItem", face, () => Pick(home, person), $"Play {person.Name} first");
        button.Name = $"Person-{person.Id}";
        button.ToggleMode = true;
        button.SetPressedNoSignal(chosen);
        return button;
    }

    void Pick(StartHome home, StartPerson person)
    {
        (homeId, personId) = (home.Id, person.Id);
        var at = scroll.ScrollVertical;
        DrawHomes();
        Callable.From(() =>
        {
            scroll.ScrollVertical = at;
            if (KeyboardNav) (body.FindChild($"Person-{person.Id}", true, false) as Control)?.GrabFocus();
        }).CallDeferred();
    }

    void Start(bool makeOver)
    {
        if (homeId is { } home && personId is { } person) Do("The first morning…", () => host.Begin(home, person, makeOver));
    }
}
