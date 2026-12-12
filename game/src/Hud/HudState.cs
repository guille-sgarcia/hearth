using System.Collections.Generic;
using Hearth.Core.Sim;

namespace Hearth.Hud;

/// <summary>One need bar: <c>needs.ts shownNeedIds / shownNeedValue</c>, 0..100.</summary>
public sealed record HudNeed(string Id, string Label, double Value);

/// <summary>A row of the bonds list: first name and the bond's word (<c>describeBond</c>).</summary>
public sealed record HudBond(string AgentId, string FirstName, string Word, string Title);

/// <summary>A member of the controlled household, for the People menu.</summary>
public sealed record HudMember(string Id, string Name, string? Occasion);

/// <summary>A household on the lane, for the Homes menu.</summary>
public sealed record HudHome(string Id, string Name, bool Played);

/// <summary>
/// A pill over the shelf: what the person does now (Stop), a household member's trip (Stop), or a
/// waiting use (Drop at <see cref="Index"/>). From action-menu.ts paintQueue.
/// </summary>
public sealed record HudQueueItem(string Kind, string AgentId, int Index, string Label, string Place, bool Disabled, string Hint);

/// <summary>One line of an action card.</summary>
public sealed record HudCardItem(string Id, string Label, bool Disabled, string Hint);

/// <summary>
/// The open action card (action-menu.ts): its title, why uses are greyed, its offers, and the world
/// point it hangs beside. <see cref="Kind"/> is "object", "person", "stair" or "ground".
/// </summary>
public sealed record HudCard(string Target, string Kind, string Title, string Note, List<HudCardItem> Items,
    double X, double Y, double Z, double HalfX, double HalfZ, double Yaw, double Story = 0);

/// <summary>
/// Everything the HUD shows, captured from a <see cref="World"/> in one go by <see cref="HudCapture.Capture"/>.
/// Immutable once built, so it can cross from the sim thread to the main thread.
/// </summary>
public sealed record HudState
{
    public long Stamp { get; init; }
    public string AgentId { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>"Content", "Steady" or a strained word (<c>moodLabel</c>).</summary>
    public string Mood { get; init; } = "";
    /// <summary>The emotion's name (<c>agent.emotion.name</c>).</summary>
    public string Emotion { get; init; } = "";
    public string JobLine { get; init; } = "";
    public Appearance? Look { get; init; }
    public List<HudNeed> Needs { get; init; } = new();

    public string Household { get; init; } = "";
    public double Marks { get; init; }
    public string PurseLabel { get; init; } = "";
    public string RentNote { get; init; } = "";
    public bool Owned { get; init; }
    public string TenureLabel { get; init; } = "";
    /// <summary>"Play Birch" for the next household; empty when there is none.</summary>
    public string SwitchLabel { get; init; } = "";
    public string? SwitchHomeId { get; init; }
    /// <summary>"simple" or "tracked".</summary>
    public string MoneyMode { get; init; } = "simple";

    public double Day { get; init; }
    public double Minute { get; init; }
    public double TimeScale { get; init; }
    /// <summary>Index into <c>Time.PACE_SCALE</c>, or -1.</summary>
    public int Pace { get; init; } = -1;
    public string Clock { get; init; } = "";
    /// <summary>"Monday · Morning · Storm · Day 1 · Ash House".</summary>
    public string PhaseLine { get; init; } = "";
    /// <summary>"Adult · busy block".</summary>
    public string LaneLine { get; init; } = "";

    public List<HudBond> Bonds { get; init; } = new();
    public List<HudMember> Members { get; init; } = new();
    public List<HudHome> Homes { get; init; } = new();

    /// <summary>What E does from where the person stands (<c>promptFor</c>).</summary>
    public string Prompt { get; init; } = "";

    /// <summary>Every workplace's board (<c>dutyView</c>), in <c>WORK_SITES</c> order.</summary>
    public List<DutyView> Duties { get; init; } = new();
    /// <summary>The workplace the person works or stands in, or empty.</summary>
    public string DutyHere { get; init; } = "";

    public List<HudQueueItem> Queue { get; init; } = new();
    public HudCard? Card { get; init; }
}
