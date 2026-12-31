using System;
using System.Threading.Tasks;

namespace Hearth.Core.Menu;

/// <summary>What the player answers when leaving has to wait for a save.</summary>
public enum Parting
{
    /// <summary>Wait on, or try to save again.</summary>
    Again,
    /// <summary>Go, whatever becomes of the save.</summary>
    Go,
    /// <summary>Do not leave after all.</summary>
    Stay,
}

/// <summary>
/// The saves of a running game, one after another (two at once would take each other's place), and the way out past them: the
/// game may not end while one is unfinished, unless the player says so (<see cref="Leave"/>, <see cref="Finish"/>).
/// </summary>
public sealed class SaveDesk
{
    /// <summary>What there is to save: the game's name, the save's text and its card; and the save the player chose to write it over.</summary>
    public readonly record struct Day(string Game, string Text, SaveCard Card, SaveSlot? Over = null);

    readonly Action<string?, Day, byte[]?> write;
    /// <summary>Done when the player gives up the saves asked for so far; a later one is waited for again.</summary>
    TaskCompletionSource abandoned = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Task last = Task.CompletedTask;

    public SaveDesk(SaveSlots slots) : this((id, day, picture) =>
    {
        if (id == null) slots.WriteAuto(day.Game, day.Text, day.Card, picture);
        else if (id == NEW) slots.WriteNew(day.Text, day.Card, picture);
        else slots.Write(id == SaveSlots.QUICK ? SaveSlots.QuickOf(day.Game) : id, day.Text, day.Card, picture, day.Over);
    }) { }

    /// <param name="write">Puts a day on the disk; throws when it could not.</param>
    public SaveDesk(Action<string?, Day, byte[]?> write) => this.write = write;

    /// <summary>The slot to ask for a new named save (<see cref="SaveSlots.QUICK"/>: this game's quick save; null: its next autosave).</summary>
    public const string NEW = "";

    /// <summary>A save is on its way to the disk.</summary>
    public bool Busy => !last.IsCompleted;
    /// <summary>Done once nothing is on its way. Never fails.</summary>
    public Task Idle => last;

    /// <summary>Write a day into a slot once those before it are written. Null when it is on the disk, else what went wrong.</summary>
    /// <param name="over">The save the player saw in that slot and chose to write over; nothing is written when another is there by then.</param>
    public Task<string?> Keep(Task<Day> day, string? id, string title, byte[]? picture, SaveSlot? over = null)
    {
        var work = After(last, day, id, title, picture, over);
        last = work;
        if (abandoned.Task.IsCompleted) abandoned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return work;
    }

    async Task<string?> After(Task before, Task<Day> asked, string? id, string title, byte[]? picture, SaveSlot? over)
    {
        try
        {
            // (Nothing here waits for the thread that draws, so that one can wait for this: Finish.)
            await before.ConfigureAwait(false);
            var day = await asked.ConfigureAwait(false);
            await Task.Run(() => write(id, day with { Card = day.Card with { Title = title }, Over = over }, picture)).ConfigureAwait(false);
            return null;
        }
        catch (Exception error)
        {
            return error.Message;
        }
    }

    /// <summary>The player goes without what is still being written.</summary>
    public void Abandon() => abandoned.TrySetResult();

    /// <summary>
    /// Stand still until every save is on the disk or given up by the player, however long that takes. Only after this may
    /// anything that could end the process begin.
    /// </summary>
    /// <param name="waiting">Called every so often meanwhile, with the seconds gone.</param>
    public void Finish(Action<double>? waiting = null, double every = 5)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (Task.WaitAny(new[] { last, abandoned.Task }, TimeSpan.FromSeconds(every)) < 0) waiting?.Invoke(clock.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// The way out: save, and see that it is saved. True when the player may go: the day is on the disk, or they chose to go
    /// without it. The menu's Quit, the title screen and the window's own button all come through here.
    /// </summary>
    /// <param name="save">Writes the day; null once it is on the disk, else what went wrong.</param>
    /// <param name="saving">Shows that it is being saved.</param>
    /// <param name="ask">Asks what to do: over a save that failed (what went wrong), or one that takes long (null). When a slow one ends meanwhile, the answer is no longer waited for.</param>
    /// <param name="patience">How long it may take before the player is asked, in seconds.</param>
    public async Task<bool> Leave(Func<Task<string?>> save, Action saving, Func<string?, Task<Parting>> ask, double patience = 6)
    {
        while (true)
        {
            var work = save();
            if (!work.IsCompleted) saving();
            while (!work.IsCompleted)
            {
                if (await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(patience))) == work) break;
                var asked = ask(null);
                if (await Task.WhenAny(work, asked) == work) break;
                switch (await asked)
                {
                    case Parting.Go: Abandon(); return true;
                    case Parting.Stay: return false;
                    default: saving(); break;
                }
            }
            if (await work is not { } wrong) return true;
            switch (await ask(wrong))
            {
                case Parting.Go: return true;
                case Parting.Stay: return false;
            }
        }
    }
}
