using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Menu;
using Hearth.Hud;
using Hearth.Hud.Glass;
using Control = Godot.Control;
using SimTime = Hearth.Core.Sim.Time;

namespace Hearth.Menu;

/// <summary>The title screen, the pause menu column, and the New Game household & person picker, in The Thread's cloth-and-thread language.</summary>
public sealed partial class MenuLayer
{
    /// <summary>
    /// The choices of the column, in their order. One that is there already under the same name stays the very same button: the saves are
    /// often read only after the menu is up, and a button made again at that moment is nowhere for a frame or two, so a click just then does nothing.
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

    static List<(string, Func<Control>)> TitleBanner() => new()
    {
        ("title", () =>
        {
            var banner = Kit.Column(4);
            var crest = Kit.Row(10);
            crest.AddChild(Kit.Icon("house-line", 30, Kit.IconInk));
            crest.AddChild(Kit.Words("Hearth", 42, 780, Kit.Ink));
            banner.AddChild(crest);
            banner.AddChild(Kit.Words("A life on Cinder Lane", 19, 560, Kit.Soft));
            return banner;
        }),
        ("under the heading", GlassSheet.Divider),
    };

    static List<(string, Func<Control>)> PauseHeader(string line)
    {
        var all = new List<(string, Func<Control>)> { ("paused", () => Kit.Words("Paused", 34, 760, Kit.Ink)) };
        if (line.Length > 0) all.Add(($"line {line}", () => Kit.Words(line, 18, 560, Kit.Soft, wrap: true, most: 310)));
        all.Add(("under the heading", GlassSheet.Divider));
        return all;
    }

    /// <summary>Something the player has to know, in the ink of a warning, with its sign.</summary>
    static Control Warning(string line, float most)
    {
        var row = Kit.Row(8);
        var sign = Kit.Icon("warning", 18, Kit.LowInk);
        sign.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        row.AddChild(sign);
        var words = Kit.Words(line, 18, 620, Kit.LowInk, wrap: true, most: most);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(words);
        return row;
    }

    static string When(SaveCard card) => $"{card.Date}, {SimTime.FormatClock(card.Minute)}";
    static string Who(SaveCard card) => string.Join(" · ", new[] { card.Person, card.Household }.Where((part) => part.Length > 0));

    /// <summary>The first choice while the saves are being read: it has the place and the size of the one that comes, so that nothing below it moves.</summary>
    static Control Waiting()
    {
        var button = (GlassCard)Choice(LOOKING, "play", " \n ", () => { });
        button.Name = "Looking";
        button.Disabled = true;
        button.MouseFilter = Control.MouseFilterEnum.Ignore;
        return button;
    }

    void TitleChoices()
    {
        var all = TitleBanner();
        var newest = shelf?.Slots.FirstOrDefault((slot) => !slot.Damaged);
        // (Another look, another button: it opens the save as it was seen then.)
        if (newest != null) all.Add(($"Continue {looks}", () => Choice("Continue", "play", $"{Who(newest.Card)}\n{When(newest.Card)}", () => Do("Opening the day…", () => host.Load(newest), failed: Refresh), first: true)));
        else if (shelf == null) all.Add(("Waiting", Waiting));
        if (newest == null && shelf != null) all.Add(("First game", () => Choice("New game", "house-line", "Choose a household, or make one your own", () => Toggle("new"), "new", first: true)));
        else all.Add(("New game", () => Choice("New game", "house-line", "", () => Toggle("new"), "new")));
        if (Loadable) all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("before the way out", GlassSheet.Divider));
        all.Add(("Quit", () => Choice("Quit", "sign-out", "", () => Leave(true))));
        if (host.News is { } news) all.Add(($"news {news}", () => Warning(news, 280)));
        // (As the game started it was said already.)
        if (shelf?.Trouble is { } trouble && host.News?.Contains(trouble) != true) all.Add(($"trouble {trouble}", () => Warning($"{trouble}.", 280)));
        all.Add(("version", () => Kit.Words(AppVersion.Line, 18, 540, Kit.Soft)));
        Offer(all);
        // Preload households while the title is visible so New Game never opens on an empty sheet.
        if (homes == null && !looking) LookUp();
    }

    void PauseChoices()
    {
        var day = host.Day;
        var all = PauseHeader(day != null ? $"{Who(day)}\n{When(day)}" : "");
        all.Add(("Go on", () => Choice("Go on", "play", "", () => { if (!busy) host.Resume(); }, first: true)));
        all.Add(("Save game", () => Choice("Save game", "floppy-disk", "", () => Toggle("save"), "save")));
        if (Loadable) all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("before the way out", GlassSheet.Divider));
        all.Add(("Title screen", () => Choice("Title screen", "door-open", "", () => Leave(false))));
        all.Add(("Quit", () => Choice("Quit", "sign-out", "", () => Leave(true))));
        Offer(all);
    }

    /// <summary>The title's choices again, with the news in them.</summary>
    public void Fresh() { if (OnTitle) TitleChoices(); }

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
            if (!looking) LookUp();
            return;
        }
        DrawHomes();
    }

    /// <summary>The households are being read.</summary>
    bool looking;

    async void LookUp()
    {
        List<StartHome> found;
        looking = true;
        try { found = await host.Homes(); }
        catch (Exception error) { if (IsInsideTree()) Say(error.Message); return; }
        finally { looking = false; }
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
            var box = new StyleBoxFlat { BgColor = new Color(Colors.White, 0.90f), BorderColor = new Color(Kit.Ink, 0.14f), ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 14, AntiAliasingSize = 0.7f };
            box.SetBorderWidthAll(1);
            box.SetCornerRadiusAll(16);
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

        sheetFoot.AddChild(GlassSheet.Divider());
        var foot = Kit.Row(10);
        var chosen = Kit.Words($"{person.Name}, {picked.Name}", 20, 680, Kit.Ink, most: 340);
        chosen.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chosen.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        foot.AddChild(chosen);

        var makeOver = new Pill("Make them my own", Kit.Clear, 19, 640)
        {
            Icon = "palette",
            High = 46,
            Tip = "Their looks and clothes first, in the creator; then the first morning",
        };
        makeOver.Pressed += () => Start(true);
        foot.AddChild(makeOver);

        var play = new Pill("Begin", Kit.Green, 20, 740)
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

    GlassCard PersonCard(StartHome home, StartPerson person, bool chosen)
    {
        var face = Kit.Row(10);
        // Use the game's rendered portrait hoops, with the person's own wool letter until rendered.
        var hoop = new HeadRound(52).Of(person.Id, person.Name, person.Wool).Plain();
        face.AddChild(hoop);
        var words = Kit.Column(2);
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        words.AddChild(Kit.Words(person.Name, 20, 700, Kit.Ink));
        words.AddChild(Kit.Words(person.Line, 18, 540, Kit.Soft));
        face.AddChild(words);
        if (chosen) face.AddChild(Kit.Icon("check-circle", 20, Kit.Plus));
        var btn = new GlassCard(face, () => Pick(home, person), $"Play {person.Name} first")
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
        HudParts.Later(scroll, () =>
        {
            scroll.ScrollVertical = at;
            if (Nav.On) (body.FindChild($"Person-{person.Id}", true, false) as Control)?.GrabFocus();
        });
    }

    void Start(bool makeOver)
    {
        if (homeId is { } home && personId is { } person) Do("The first morning…", () => host.Begin(home, person, makeOver));
    }
}
