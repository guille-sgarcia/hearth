using System;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Menu;

namespace Hearth.Menu;

/// <summary>The way out: Quit, the title screen and the window's own button. The day is saved, that is shown, and nobody goes past a save that is late or has failed without saying so.</summary>
public sealed partial class MenuLayer
{
    /// <summary>On the way out already.</summary>
    bool parting;

    /// <summary>Leave for the title screen, or shut the game. With autosaving switched off it is asked whether to save.</summary>
    /// <param name="always">Over a save the menu is still waiting for, too.</param>
    public async void Leave(bool quit, bool always = false)
    {
        if (parting || busy && !always) return;
        parting = true;
        var go = false;
        try
        {
            var save = !title;
            if (save && Prefs.Now.AutosaveMinutes <= 0)
            {
                var answer = await Choose("Save before you go?", "Autosaving is switched off, so what happened since your last save would be lost.", Parting.Stay,
                    ("Save and go", Parting.Again), ("Go without saving", Parting.Go), ("Stay", Parting.Stay));
                if (answer == Parting.Stay) return;
                save = answer == Parting.Again;
            }
            var without = quit ? "Quit without saving" : "Leave without saving";
            go = await host.Farewell(save, () => Wait("Saving the day…", quit ? "The game closes when it is safe." : "One moment."), (wrong) => wrong == null
                ? Choose("Still saving the day…", "The disk is taking its time. If you go now, what happened since your last save may be lost.", Parting.Again, ("Keep waiting", Parting.Again), (without, Parting.Go), ("Stay", Parting.Stay))
                : Choose("The day could not be saved", char.ToUpperInvariant(wrong[0]) + wrong[1..] + (wrong.EndsWith('.') ? "" : "."), Parting.Stay, ("Try again", Parting.Again), (without, Parting.Go), ("Stay", Parting.Stay)));
        }
        catch (Exception error)
        {
            GD.PushError($"Leaving: {error}");
            Ask("That did not work", error.Message, ("Close", column.Visible ? null : host.Resume));
            return;
        }
        finally
        {
            parting = false;
            if (!go && IsInstanceValid(this) && !column.Visible && !HasAnswers) host.Resume();
        }
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        if (go) { if (!quit) ShutAsk(); host.Leave(quit); }
        else ShutAsk();
    }

    /// <summary>The quick save is another game's: open it? The day goes on when not.</summary>
    public async Task<bool> AskOtherGame(SaveSlot slot)
    {
        var open = await Choose("Open another game?", $"This game has no quick save yet. The one there is belongs to another: {Who(slot.Card)}, {When(slot.Card)}. What happened here since you last saved is lost when it opens.", Parting.Stay,
            ("Open it", Parting.Go), ("Stay", Parting.Stay)) == Parting.Go;
        host.Resume();
        return open;
    }

    /// <summary>A question whose answer is waited for. Escape gives <paramref name="away"/>.</summary>
    Task<Parting> Choose(string heading, string text, Parting away, params (string Label, Parting Is)[] answers)
    {
        var said = new TaskCompletionSource<Parting>();
        Ask(heading, text, Array.ConvertAll<(string Label, Parting Is), (string, Action?)>(answers, (one) => (one.Label, () => said.TrySetResult(one.Is))));
        askAway = () => { ShutAsk(); said.TrySetResult(away); };
        return said.Task;
    }

    /// <summary>Something is being done and there is nothing to answer.</summary>
    void Wait(string heading, string text)
    {
        Ask(heading, text);
        askAway = null;
    }

    bool HasAnswers => asks.Visible && askAway != null;
}
