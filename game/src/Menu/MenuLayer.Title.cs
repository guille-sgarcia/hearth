using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Menu;
using Hearth.Hud;
using Hearth.Hud.Cloth;
using Control = Godot.Control;
using SimTime = Hearth.Core.Sim.Time;

namespace Hearth.Menu;

/// <summary>The title screen, the pause menu column, and the New Game household & person picker, in The Thread's cloth-and-thread language.</summary>
public sealed partial class MenuLayer
{
    void TitleBanner()
    {
        var banner = Kit.Column(4);
        var crest = Kit.Row(10);
        crest.AddChild(Kit.Icon("house-line", 30, Kit.Plum));
        crest.AddChild(Kit.Words("Hearth", 42, 780, Kit.Ink));
        banner.AddChild(crest);
        banner.AddChild(Kit.Words("A life on Cinder Lane", 19, 560, Kit.Soft));
        choices.AddChild(banner);
        choices.AddChild(new ThreadFlourish());
    }

    void PauseHeader(string subtitle)
    {
        choices.AddChild(Kit.Words("Paused", 34, 760, Kit.Ink));
        if (subtitle.Length > 0) choices.AddChild(Kit.Words(subtitle, 18, 560, Kit.Soft, wrap: true, most: 310));
        choices.AddChild(LinenSheet.Divider());
    }

    static string When(SaveCard card) => $"{card.Date}, {SimTime.FormatClock(card.Minute)}";
    static string Who(SaveCard card) => string.Join(" · ", new[] { card.Person, card.Household }.Where((part) => part.Length > 0));

    void TitleChoices()
    {
        HudParts.Clear(choices);
        TitleBanner();
        var saves = host.Slots.List();
        var newest = saves.FirstOrDefault((slot) => !slot.Damaged);
        if (newest != null)
            choices.AddChild(Choice("Continue", "play", $"{Who(newest.Card)}\n{When(newest.Card)}", () => Do("Opening the day…", () => host.Load(newest.Id)), first: true));
        choices.AddChild(Choice("New game", "house-line", newest == null ? "Choose a household, or make one your own" : "", () => Toggle("new"), "new", first: newest == null));
        if (saves.Count > 0) choices.AddChild(Choice("Load game", "folder-open", "", () => Toggle("load"), "load"));
        choices.AddChild(Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings"));
        choices.AddChild(LinenSheet.Divider());
        choices.AddChild(Choice("Quit", "sign-out", "", () => Do("", () => host.Leave(true, false))));
        // Preload households while the title is visible so New Game never opens on an empty sheet.
        if (homes == null) LookUp();
    }

    void PauseChoices()
    {
        HudParts.Clear(choices);
        var day = host.Day;
        PauseHeader(day != null ? $"{Who(day)}\n{When(day)}" : "");
        choices.AddChild(Choice("Go on", "play", "", () => host.Resume(), first: true));
        choices.AddChild(Choice("Save game", "floppy-disk", "", () => Toggle("save"), "save"));
        if (host.Slots.List().Count > 0) choices.AddChild(Choice("Load game", "folder-open", "", () => Toggle("load"), "load"));
        choices.AddChild(Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings"));
        choices.AddChild(LinenSheet.Divider());
        choices.AddChild(Choice("Title screen", "door-open", "", () => Leave(false)));
        choices.AddChild(Choice("Quit", "sign-out", "", () => Leave(true)));
    }

    void Leave(bool quit)
    {
        void Go(bool save) => Do(save ? "Saving the day…" : "", async () =>
        {
            var wrong = await host.Leave(quit, save);
            if (wrong == null) return null;
            Ask("The day could not be saved", wrong, ("Stay", null), (quit ? "Quit without saving" : "Leave without saving", () => Go(false)));
            return null;
        });
        if (Prefs.Now.AutosaveMinutes > 0) Go(true);
        else Ask("Save before you go?", "Autosaving is switched off, so what happened since your last save would be lost.", ("Save and go", () => Go(true)), ("Go without saving", () => Go(false)), ("Stay", null));
    }

    void Toggle(string what)
    {
        if (busy) return;
        if (page == what) CloseSheet();
        else Open(what);
    }

    // ---- New game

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
        HudParts.Clear(body);
        HudParts.Clear(sheetFoot);
        var picked = homes!.FirstOrDefault((home) => home.Id == homeId) ?? homes![0];
        homeId = picked.Id;
        var person = picked.People.FirstOrDefault((one) => one.Id == personId) ?? picked.People[0];
        personId = person.Id;
        host.FocusHome(picked.Id, person.Id);

        body.AddChild(Kit.Words("Who will you play?", 21, 720, Kit.Ink));
        foreach (var home in homes!)
        {
            var card = new PanelContainer { Name = $"Home-{home.Id}", MouseFilter = Control.MouseFilterEnum.Ignore };
            var box = new StyleBoxFlat { BgColor = new Color(Kit.BarPaper, 0.7f), BorderColor = new Color(Kit.Seam, 0.8f), ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 14, AntiAliasingSize = 0.7f };
            box.SetBorderWidthAll(2);
            box.SetCornerRadiusAll(5);
            card.AddThemeStyleboxOverride("panel", box);

            var col = Kit.Column(10);
            card.AddChild(col);
            var head = Kit.Row(10);
            var name = Kit.Words(home.Name, 24, 750, Kit.Ink);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            head.AddChild(name);
            var facts = Kit.Words($"{home.Tenure} · {home.Marks:0} marks", 18, 600, Kit.Soft, figures: true);
            facts.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            head.AddChild(facts);
            col.AddChild(head);

            var people = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            people.AddThemeConstantOverride("h_separation", 10);
            people.AddThemeConstantOverride("v_separation", 10);
            foreach (var one in home.People) people.AddChild(PersonCard(home, one, one == person));
            col.AddChild(people);
            body.AddChild(card);
        }

        sheetFoot.AddChild(LinenSheet.Divider());
        var foot = Kit.Row(10);
        var chosen = Kit.Words($"{person.Name}, {picked.Name}", 20, 680, Kit.Ink, most: 340);
        chosen.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chosen.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        foot.AddChild(chosen);

        var makeOver = new WovenLabel("Make them my own", Kit.Undyed, 19, 640)
        {
            Icon = "palette",
            High = 46,
            Tip = "Their looks and clothes first, in the creator; then the first morning",
        };
        makeOver.Pressed += () => Start(true);
        foot.AddChild(makeOver);

        var play = new WovenLabel("Begin", Kit.Butter, 20, 740)
        {
            Name = "Begin",
            Icon = "play",
            High = 46,
            Tip = "Play them as they are",
        };
        play.Pressed += () => Start(false);
        foot.AddChild(play);
        sheetFoot.AddChild(foot);
        Relayout();
    }

    ClothCard PersonCard(StartHome home, StartPerson person, bool chosen)
    {
        var face = Kit.Row(10);
        // Use the game's rendered portrait hoops, with the person's own wool letter until rendered.
        var hoop = new Hoop(52).Of(person.Id, person.Name, person.Wool).Plain();
        face.AddChild(hoop);
        var words = Kit.Column(2);
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        words.AddChild(Kit.Words(person.Name, 20, 700, Kit.Ink));
        words.AddChild(Kit.Words(person.Line, 18, 540, Kit.Soft));
        face.AddChild(words);
        if (chosen) face.AddChild(Kit.Icon("check-circle", 20, Kit.Plus));
        var btn = new ClothCard(face, () => Pick(home, person), $"Play {person.Name} first")
        {
            Name = $"Person-{person.Id}",
            On = chosen,
        };
        return btn;
    }

    void Pick(StartHome home, StartPerson person)
    {
        (homeId, personId) = (home.Id, person.Id);
        host.FocusHome(home.Id, person.Id);
        var at = scroll.ScrollVertical;
        DrawHomes();
        Callable.From(() =>
        {
            scroll.ScrollVertical = at;
            if (Nav.On) (body.FindChild($"Person-{person.Id}", true, false) as Control)?.GrabFocus();
        }).CallDeferred();
    }

    void Start(bool makeOver)
    {
        if (homeId is { } home && personId is { } person) Do("The first morning…", () => host.Begin(home, person, makeOver));
    }

    /// <summary>Stitched cloth-and-thread flourish under the Hearth title: basted seam + two wool knots + needle.</summary>
    sealed partial class ThreadFlourish : Control
    {
        public ThreadFlourish()
        {
            CustomMinimumSize = new Vector2(200, 18);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            var y = Size.Y / 2f;
            for (var x = 0f; x < Size.X - 6f; x += 10f)
                DrawLine(new Vector2(x, y), new Vector2(Mathf.Min(x + 6f, Size.X), y), Kit.Seam, 2f);
            // Warm embroidered wool accent dots (berry, butter, lake — never why-red).
            var mid = Size.X * 0.5f;
            DrawCircle(new Vector2(mid - 16, y), 4.5f, Kit.Wool("lake"));
            DrawCircle(new Vector2(mid, y), 5.5f, Kit.Butter);
            DrawCircle(new Vector2(mid + 16, y), 4.5f, Kit.Wool("berry"));
        }
    }
}
