using System;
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
        var saves = host.Slots.List();
        var newest = saves.FirstOrDefault((slot) => !slot.Damaged);
        if (newest != null) choices.AddChild(Choice("Continue", "play", $"{Who(newest.Card)}\n{When(newest.Card)}", () => Do("Opening the day…", () => host.Load(newest.Id)), first: true));
        choices.AddChild(Choice("New game", "house-line", newest == null ? "The lane as it is, a lane of other people, or your own" : "", () => Toggle("new"), "new", first: false));
        if (saves.Count > 0) choices.AddChild(Choice("Load game", "folder-open", "", () => Toggle("load"), "load"));
        choices.AddChild(Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings"));
        choices.AddChild(Choice("Quit", "sign-out", "", () => Do("", () => host.Leave(true, false))));
    }

    void PauseChoices()
    {
        Clear(choices);
        var day = host.Day;
        Heading("PauseTitle", "Paused", day != null ? $"{Who(day)}\n{When(day)}" : "");
        choices.AddChild(Choice("Go on", "play", "", () => host.Resume(), first: true));
        choices.AddChild(Choice("Save game", "floppy-disk", "", () => Toggle("save"), "save"));
        if (host.Slots.List().Count > 0) choices.AddChild(Choice("Load game", "folder-open", "", () => Toggle("load"), "load"));
        choices.AddChild(Choice("Settings", "gear-six", "", () => Toggle("settings"), "settings"));
        choices.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        choices.AddChild(Choice("Title screen", "door-open", "", () => Leave(false)));
        choices.AddChild(Choice("Quit", "sign-out", "", () => Leave(true)));
    }

    /// <summary>The day is saved on the way out; with autosaving switched off, that is asked.</summary>
    void Leave(bool quit)
    {
        // (The day must never be lost to a full disk: a save that fails is said, and leaving is still offered.)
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
}
