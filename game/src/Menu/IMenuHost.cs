using System.Collections.Generic;
using System.Threading.Tasks;
using Hearth.Core.Menu;
using Hearth.View;

namespace Hearth.Menu;

/// <summary>What the menus ask of the game (<c>Main</c>), or of a stand-in (<c>HudPreview</c>).</summary>
public interface IMenuHost
{
    SaveSlots Slots { get; }
    /// <summary>The day being played, for the head of the pause menu; null on the title screen.</summary>
    SaveCard? Day { get; }
    /// <summary>Open a saved game and play it. Null when it is open, else what went wrong.</summary>
    Task<string?> Load(string id);
    /// <summary>Write the day into a slot. Null when it is safe, else what went wrong.</summary>
    Task<string?> Save(string id, string title);
    /// <summary>The households of a lane a new game can begin with (<see cref="NewGames.CLASSIC"/>, or a cast by its seed).</summary>
    Task<List<StartHome>> Homes(string lane, double seed);
    /// <summary>The houses there that a household of the player's own could move into.</summary>
    Task<List<StartHouse>> Houses(string lane, double seed);
    /// <summary>Begin a new game; <paramref name="makeOver"/> opens the creator on the household first.</summary>
    Task<string?> Begin(NewGame game, bool makeOver);
    /// <summary>Back to the day.</summary>
    void Resume();
    /// <summary>Write an autosave and go to the title screen, or shut the game.</summary>
    Task<string?> Leave(bool quit, bool save);
    void PictureChanged(PictureSettings settings);
}
