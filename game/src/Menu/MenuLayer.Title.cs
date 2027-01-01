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

    // (The names stand on the green bar over the choices: titleBar, pauseBar.)
    static List<(string, Func<Control>)> TitleBanner() => new() { ("title", () => Kit.Words("A life on Cinder Lane", 19, 560, Kit.Soft)) };

    static List<(string, Func<Control>)> PauseHeader(string line)
    {
        var all = new List<(string, Func<Control>)>();
        if (line.Length > 0) all.Add(($"line {line}", () => Kit.Words(line, 18, 560, Kit.Soft, wrap: true, most: 310)));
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

    /// <summary>A choice that can be taken just now, or is greyed out in its place. The keyboard and the pad pass over a grey one, unless they are on it already: it does nothing there, but is not left by itself.</summary>
    static void Able(KitButton button, bool able, string? why = null)
    {
        button.Refuse(able ? null : why ?? "");
        button.FocusMode = able || button.HasFocus() ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
    }

    KitButton Offered(string offer) => choices.GetChildren().OfType<KitButton>().First((one) => one.GetMeta("offer", "").AsString() == offer);

    /// <summary>The save that Continue opens: the one its lines tell of.</summary>
    SaveSlot? newest;

    /// <summary>There is nothing to go on with, as far as is known: New game is the green one.</summary>
    bool Starts => Known != null && newest == null;
    /// <summary>Continue was pressed while the saves were still being read: it is done once they are known. The save its lines told of then; empty: none yet. Null: it was not.</summary>
    string? wished;
    const string SOON = "Opens as soon as it is found…\n ";

    void GoOn()
    {
        if (busy) return;
        if (Reading)
        {
            wished = newest?.Id ?? "";
            if (newest == null) Lines(Offered("Continue"))[1].Text = SOON;
        }
        else if (newest is { } slot) Do("Opening the day…", () => host.Load(slot), failed: Refresh, day: true);
    }

    /// <summary>What was pressed too soon, unless the player has gone on to something else or it would be another save than they saw there.</summary>
    void Granted()
    {
        if (wished is not { } seen || Reading) return;
        wished = null;
        if (newest is { } slot && (seen.Length == 0 || seen == slot.Id) && page.Length == 0 && !asks.Visible && !parting) Callable.From(GoOn).CallDeferred();
    }

    /// <summary>The title's first choice. Always there and always two lines high, whatever there is to go on with, so that nothing below it moves.</summary>
    Control Onward()
    {
        var button = Choice("Continue", "play", " \n ", GoOn);
        var line = Lines(button)[1];
        line.AutowrapMode = TextServer.AutowrapMode.Off;
        line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return button;
    }

    static List<Label> Lines(Control button) => button.FindChildren("*", "Label", true, false).OfType<Label>().ToList();

    void TitleChoices()
    {
        var all = TitleBanner();
        newest = Known?.Slots.FirstOrDefault((slot) => !slot.Damaged);
        all.Add(("Continue", Onward));
        all.Add(("New game", () => Choice("New game", "house-line", "Choose a household, or make one your own", () => Toggle("new"), "new")));
        all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("before the way out", GlassSheet.Divider));
        all.Add(("Quit", () => Choice("Quit", "sign-out", "", () => Leave(true))));
        if (host.News is { } news) all.Add(($"news {news}", () => Warning(news, 280)));
        // (As the game started it was said already.)
        if (shelf?.Trouble is { } trouble && host.News?.Contains(trouble) != true) all.Add(($"trouble {trouble}", () => Warning($"{trouble}.", 280)));
        all.Add(("version", () => Kit.Words(AppVersion.Line, 18, 540, Kit.Soft)));
        Offer(all);
        var onward = Offered("Continue");
        Lines(onward)[1].Text = newest != null ? $"{Who(newest.Card)}\n{When(newest.Card)}" : Known == null ? wished != null ? SOON : $"{LOOKING}\n " : Loadable ? "None of your saves\ncan be opened" : $"{NOTHING}\n ";
        // (Whoever goes by keys starts on Continue, also while it is still grey. Were that New game meanwhile, a quick Enter would begin another life instead of going on.)
        if (Starts)
        {
            var next = Offered("New game");
            if (onward.HasFocus()) next.GrabFocus();
            if (before == onward) before = next;
        }
        ((GlassCard)onward).On = newest != null;
        if (page.Length == 0) ((GlassCard)Offered("New game")).On = Starts;
        // (While they are read for the first time it can be pressed already: GoOn.)
        Able(onward, !Starts);
        Able(Offered("Load game"), Loadable, NOTHING);
        Granted();
        // Preload households while the title is visible so New Game never opens on an empty sheet.
        if (homes == null && !looking) LookUp();
    }

    void PauseChoices()
    {
        var day = host.Day;
        var all = PauseHeader(day != null ? $"{Who(day)}\n{When(day)}" : "");
        all.Add(("Go on", () => Choice("Go on", "play", "", () => { if (!busy) host.Resume(); }, first: true)));
        all.Add(("Save game", () => Choice("Save game", "floppy-disk", "", () => Toggle("save"), "save")));
        // (Always there: one that went when the saves were read moved the others from under the pointer.)
        all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("before the way out", GlassSheet.Divider));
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
        wished = null;
        if (page == what) CloseSheet();
        else Open(what);
    }

    // ---- New game

    List<StartHome>? homes;
    string? homeId, personId;

    void NewPage()
    {
        Head("New game");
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
        catch (Exception error) { if (IsInstanceValid(this) && IsInsideTree()) Say(error.Message); return; }
        finally { looking = false; }
        homes = found;
        if (!IsInstanceValid(this) || !IsInsideTree() || page != "new") return;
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
            var col = Kit.Column(10);
            var card = GlassSheet.Card(col, 14, 12);
            card.Name = $"Home-{home.Id}";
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
        if (homeId is { } home && personId is { } person) Do("The first morning…", () => host.Begin(home, person, makeOver), day: true);
    }
}
