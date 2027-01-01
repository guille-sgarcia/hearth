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
    /// <summary>
    /// The choices of the column, in their order. One that is there already under the same name stays the very same button: the saves are
    /// often read only after the menu is up, and a button made again at that moment is nowhere for a frame or two, so a click just then does nothing.
    /// For the same reason no choice may come, go or change its place because of what is found in the saves: one that has nothing to do is greyed out (<see cref="Able"/>),
    /// and words that come late stand under the last choice. (A click aimed at "Save game" fell beside it when "Load game" below it went.) <c>HudPreview --menu-rows</c> checks it.
    /// </summary>
    void Offer(List<(string Name, Func<Control> Make)> wanted)
    {
        var there = choices.GetChildren().OfType<Control>().Where((one) => one.HasMeta("offer")).ToDictionary((one) => one.GetMeta("offer").AsString());
        foreach (var gone in choices.GetChildren().Where((one) => !one.HasMeta("offer") || !wanted.Any((want) => want.Name == one.GetMeta("offer").AsString())))
        {
            choices.RemoveChild(gone);
            gone.QueueFree();
        }
        for (var i = 0; i < wanted.Count; i++)
        {
            if (!there.TryGetValue(wanted[i].Name, out var one))
            {
                one = wanted[i].Make();
                one.SetMeta("offer", wanted[i].Name);
                choices.AddChild(one);
            }
            if (one.GetIndex() != i) choices.MoveChild(one, i);
        }
    }

    static List<(string, Func<Control>)> Heading(string kind, string name, string line)
    {
        var all = new List<(string, Func<Control>)> { ($"{kind} {name}", () => Text(kind, name)) };
        if (line.Length > 0) all.Add(($"line {line}", () => Text("NoteLabel", line, wrap: true)));
        all.Add(("under the heading", Rule));
        return all;
    }

    static Control Rule() => new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore };

    static string When(SaveCard card) => $"{card.Date}, {SimTime.FormatClock(card.Minute)}";
    static string Who(SaveCard card) => string.Join(" · ", new[] { card.Person, card.Household }.Where((part) => part.Length > 0));

    /// <summary>A choice that can be taken just now, or is greyed out in its place. The keyboard and the pad pass over a grey one, unless they are on it already: it does nothing there, but is not left by itself.</summary>
    /// <param name="soon">It may light up in a moment: it can be gone to all the same.</param>
    static void Able(Button button, bool able, string? why = null, bool soon = false)
    {
        button.Disabled = !able;
        button.FocusMode = able || soon || button.HasFocus() ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
        button.Modulate = new Color(1, 1, 1, able ? 1 : 0.5f);
        button.TooltipText = able ? "" : why ?? "";
    }

    Button Offered(string offer) => choices.GetChildren().OfType<Button>().First((one) => one.GetMeta("offer", "").AsString() == offer);

    /// <summary>The save that Continue opens: the one its lines tell of.</summary>
    SaveSlot? newest;

    /// <summary>The title's first choice. Always there and always two lines high, whatever there is to go on with, so that nothing below it moves.</summary>
    Button Onward()
    {
        var button = Choice("Continue", "play", " \n ", () => { if (newest is { } slot) Do("Opening the day…", () => host.Load(slot), failed: Refresh); }, first: true);
        var line = Lines(button)[1];
        line.AutowrapMode = TextServer.AutowrapMode.Off;
        line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return button;
    }

    static List<Label> Lines(Button button) => button.FindChildren("*", "Label", true, false).OfType<Label>().ToList();

    void TitleChoices()
    {
        var all = Heading("GameTitle", "Hearth", "A life on Cinder Lane");
        newest = shelf?.Slots.FirstOrDefault((slot) => !slot.Damaged);
        all.Add(("Continue", Onward));
        all.Add(("New game", () => Choice("New game", "house-line", "Choose a household, or make one your own", () => Toggle("new"), "new")));
        all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("Quit", () => Choice("Quit", "sign-out", "", () => Leave(true))));
        if (host.News is { } news) all.Add(($"news {news}", () => Text("RentNote", news, wrap: true)));
        // (As the game started it was said already.)
        if (shelf?.Trouble is { } trouble && host.News?.Contains(trouble) != true) all.Add(($"trouble {trouble}", () => Text("RentNote", $"{trouble}.", wrap: true)));
        all.Add(("version", () => Text("NoteLabel", AppVersion.Line)));
        Offer(all);
        var onward = Offered("Continue");
        Lines(onward)[1].Text = newest != null ? $"{Who(newest.Card)}\n{When(newest.Card)}" : shelf == null ? $"{LOOKING}\n " : $"{(Loadable ? "None of your saves can be opened" : NOTHING)}\n ";
        // (Whoever goes by keys starts on Continue, also while it is still grey. Were that New game meanwhile, a quick Enter would begin another life instead of going on.)
        if (newest == null && !Reading)
        {
            var next = Offered("New game");
            if (onward.HasFocus()) next.GrabFocus();
            if (before == onward) before = next;
        }
        Able(onward, newest != null, soon: Reading);
        Able(Offered("Load game"), Loadable, NOTHING);
    }

    void PauseChoices()
    {
        var day = host.Day;
        var all = Heading("PauseTitle", "Paused", day != null ? $"{Who(day)}\n{When(day)}" : "");
        all.Add(("Go on", () => Choice("Go on", "play", "", () => host.Resume(), first: true)));
        all.Add(("Save game", () => Choice("Save game", "floppy-disk", "", () => Toggle("save"), "save")));
        all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("before the way out", Rule));
        all.Add(("Title screen", () => Choice("Title screen", "door-open", "", () => Leave(false))));
        all.Add(("Quit", () => Choice("Quit", "sign-out", "", () => Leave(true))));
        Offer(all);
        Able(Offered("Load game"), Loadable, NOTHING);
    }

    /// <summary>The title's choices again, with the news in them.</summary>
    public void Fresh() { if (OnTitle) { Stay(); TitleChoices(); } }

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
        catch (Exception error) { if (IsInstanceValid(this) && IsInsideTree()) Say(error.Message); return; }
        homes = found;
        if (!IsInstanceValid(this) || !IsInsideTree() || page != "new") return;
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
        Later(scroll, () =>
        {
            scroll.ScrollVertical = at;
            if (KeyboardNav) (body.FindChild($"Person-{person.Id}", true, false) as Control)?.GrabFocus();
        });
    }

    void Start(bool makeOver)
    {
        if (homeId is { } home && personId is { } person) Do("The first morning…", () => host.Begin(home, person, makeOver));
    }
}
