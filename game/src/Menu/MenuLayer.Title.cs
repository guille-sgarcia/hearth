using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Menu;
using Hearth.Hud;
using static Hearth.Hud.HudParts;
using SimTime = Hearth.Core.Sim.Time;

namespace Hearth.Menu;

/// <summary>The two columns of choices (the title screen's, the pause menu's).</summary>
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

    /// <summary>The first choice while the saves are being read: it has the place and the size of the one that comes, so that nothing below it moves.</summary>
    static Button Waiting()
    {
        var button = Choice(LOOKING, "play", " \n ", () => { }, first: true);
        button.Name = "Looking";
        button.Disabled = true;
        button.MouseFilter = Control.MouseFilterEnum.Ignore;
        return button;
    }

    void TitleChoices()
    {
        var all = Heading("GameTitle", "Hearth", "A life on Cinder Lane");
        var newest = shelf?.Slots.FirstOrDefault((slot) => !slot.Damaged);
        // (Another look, another button: it opens the save as it was seen then.)
        if (newest != null) all.Add(($"Continue {looks}", () => Choice("Continue", "play", $"{Who(newest.Card)}\n{When(newest.Card)}", () => Do("Opening the day…", () => host.Load(newest), failed: Refresh), first: true)));
        else if (shelf == null) all.Add(("Waiting", Waiting));
        all.Add(("New game", () => Choice("New game", "house-line", "The lane as it is, a lane of other people, or your own", () => Toggle("new"), "new")));
        if (Loadable) all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("Quit", () => Choice("Quit", "sign-out", "", () => Leave(true))));
        if (host.News is { } news) all.Add(($"news {news}", () => Text("RentNote", news, wrap: true)));
        // (As the game started it was said already.)
        if (shelf?.Trouble is { } trouble && host.News?.Contains(trouble) != true) all.Add(($"trouble {trouble}", () => Text("RentNote", $"{trouble}.", wrap: true)));
        all.Add(("version", () => Text("NoteLabel", AppVersion.Line)));
        Offer(all);
    }

    void PauseChoices()
    {
        var day = host.Day;
        var all = Heading("PauseTitle", "Paused", day != null ? $"{Who(day)}\n{When(day)}" : "");
        all.Add(("Go on", () => Choice("Go on", "play", "", () => host.Resume(), first: true)));
        all.Add(("Save game", () => Choice("Save game", "floppy-disk", "", () => Toggle("save"), "save")));
        if (Loadable) all.Add(("Load game", () => Choice("Load game", "folder-open", "", () => Toggle("load"), "load")));
        all.Add(("Settings", () => Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings")));
        all.Add(("before the way out", Rule));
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
}
