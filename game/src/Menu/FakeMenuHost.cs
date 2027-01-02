using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Hud;
using Hearth.View;

namespace Hearth.Menu;

/// <summary>The menus without the game (<c>HudPreview --menu</c>): real saves of the stand-in world in a folder of their own, and nothing to play.</summary>
public sealed class FakeMenuHost : IMenuHost
{
    readonly FakeHudSession session;
    public SaveSlots Slots { get; }
    public SaveCard? Day => SaveSlots.Describe(session.World);

    public FakeMenuHost(FakeHudSession session, bool empty)
    {
        this.session = session;
        var folder = System.IO.Path.Combine(ProjectSettings.GlobalizePath("user://preview"), "saves-shown");
        if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
        Slots = new SaveSlots(folder);
        if (empty) return;
        var text = SaveFormat.SaveWorld(session.World, DateTime.UtcNow.ToString("o"));
        var card = SaveSlots.Describe(session.World);
        using var picture = GD.Load<Texture2D>("res://ui/preview/backdrop.jpg").GetImage();
        if (picture.IsCompressed()) picture.Decompress();
        picture.Resize(320, 180);
        var thumb = picture.SavePngToBuffer();
        void Keep(string id, string title, double day, double hoursAgo, byte[]? shown) =>
            Slots.Write(id, text, card with { Title = title, Day = day, SavedAt = DateTime.UtcNow.AddHours(-hoursAgo).ToString("o") }, shown);
        Keep("save-1", "Before the move across the lane", 12, 50, thumb);
        Keep("save-2", "The longest name that a saved day can be", 31, 26, thumb);
        Keep(SaveSlots.QUICK, "", 32, 3, null);
        Keep("auto-1", "", 33, 0.2, thumb);
        Keep("save-3", "Lost to a full disk", 3, 90, null);
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, SaveSlots.FOLDER, "save-3.json"), text[..(text.Length / 2)]);
        System.IO.File.SetLastWriteTimeUtc(System.IO.Path.Combine(folder, SaveSlots.FOLDER, "save-3.json"), DateTime.UtcNow.AddHours(-90));
    }

    /// <summary>What the menu asked for last.</summary>
    public string Last { get; private set; } = "";

    Task<string?> Said(string what)
    {
        Last = what;
        GD.Print($"[menu] {what}");
        return Task.FromResult<string?>(null);
    }

    public Task<string?> Load(SaveSlot slot) => Said($"load {slot.Id}");
    public Task<string?> Save(string id, string title, SaveSlot? over = null) => Said($"save {id} {title}");
    public Task<List<StartHome>> Homes(string lane, double seed) => Task.Run(() => NewGames.Homes(NewGames.Lane(lane, seed)));
    public Task<List<StartHouse>> Houses(string lane, double seed) => Task.Run(() => NewGames.Houses(NewGames.Lane(lane, seed)));
    public Task<string?> Begin(NewGame game, bool makeOver) => Said($"begin {game} {makeOver}");
    public void Resume() => GD.Print("[menu] resume");
    public async Task<bool> Farewell(bool save, System.Action saving, Func<string?, Task<Parting>> ask)
    {
        await Said($"farewell save={save}");
        return true;
    }
    public void Leave(bool quit) => GD.Print($"[menu] leave quit={quit}");
    public string? News => null;
    public void TestPicture(System.Action<string> said) => said("Medium suits this machine: 12.0 ms a frame.");
    public void PictureChanged(PictureSettings settings) => GD.Print($"[menu] picture {settings.Quality}");
}
