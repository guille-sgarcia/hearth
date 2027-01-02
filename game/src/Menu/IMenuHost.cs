using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hearth.Core.Menu;
using Hearth.View;

namespace Hearth.Menu;

/// <summary>What the menus ask of the game (<c>Main</c>), or of a stand-in (<c>HudPreview</c>).</summary>
public interface IMenuHost
{
    SaveSlots Slots { get; }
    Hud.StoryOptions? Stories => null;
    void ChangeStories(Hud.JusticeAction change) { }
    /// <summary>The day being played, for the head of the pause menu; null on the title screen.</summary>
    SaveCard? Day { get; }
    /// <summary>Open the saved game the player was shown and play it. Null when it is open, else what went wrong.</summary>
    Task<string?> Load(SaveSlot slot);
    /// <summary>Write the day into a slot (<see cref="SaveDesk.NEW"/>: a new one). Null when it is safe, else what went wrong.</summary>
    /// <param name="over">The save the player was shown in that slot and chose to write over; another one there by then is left alone.</param>
    Task<string?> Save(string id, string title, SaveSlot? over = null);
    /// <summary>The households of a lane a new game can begin with (<see cref="NewGames.CLASSIC"/>, or a cast by its seed).</summary>
    Task<List<StartHome>> Homes(string lane, double seed);
    /// <summary>The houses there that a household of the player's own could move into.</summary>
    Task<List<StartHouse>> Houses(string lane, double seed);
    /// <summary>Begin a new game; <paramref name="makeOver"/> opens the creator on the household first.</summary>
    Task<string?> Begin(NewGame game, bool makeOver);
    /// <summary>Stage the title camera on this household and its residents when picked in New Game.</summary>
    void FocusHome(string householdId, string? agentId = null) { }
    /// <summary>How far the day that is being opened is, 0 to 1; null: none is.</summary>
    float? Opening => null;
    /// <summary>Back to the day.</summary>
    void Resume();
    /// <summary>The way out past the saves: true when the day is safe, or the player goes without it (<see cref="SaveDesk.Leave"/>).</summary>
    /// <param name="save">Write an autosave first; else only what is being written already is waited for.</param>
    Task<bool> Farewell(bool save, Action saving, Func<string?, Task<Parting>> ask);
    /// <summary>Go: to the title screen, or shut the game.</summary>
    void Leave(bool quit);
    /// <summary>Something the player should know before anything else, for the title screen: the last run broke, a save would not open. Null: nothing.</summary>
    string? News { get; }
    void PictureChanged(PictureSettings settings);
    /// <summary>Time the graphics card and put on the quality that suits it; says how it went when it is done.</summary>
    void TestPicture(Action<string> said);
}
