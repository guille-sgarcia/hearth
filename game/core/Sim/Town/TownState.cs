using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Hearth.Core.Sim;

/// <summary>
/// The street's own life, saved with the world under <c>town</c>: the calendar's season length,
/// the happenings on the calendar (planned, on, over), and the neighbourhood's notices.
/// A save from before it has none; <see cref="Town.Ensure"/> makes a fresh one.
/// </summary>
public sealed class TownState
{
    /// <summary>
    /// Residents keep a believable day (Rhythm): sleep through the night, lunch at work. Off only for
    /// <see cref="Worlds.CreateWorld"/>, the parity world, so its golden traces keep the base sim's day.
    /// </summary>
    public bool Rhythm { get; set; } = true;
    /// <summary>
    /// Ash House's bathroom is walled in with its own door (<see cref="Hearth.Core.Building.AshBath"/>). Set by
    /// <see cref="Worlds.CreateLane"/>; null (and not saved) in the parity world and in saves from before it, whose
    /// back room stays as it was.
    /// </summary>
    public bool? AshBath { get; set; }
    /// <summary>
    /// The homes cost what they cost each day (<see cref="HomePurse"/>), and a house its worth. Set by
    /// <see cref="Worlds.CreateLane"/>; null (and not saved) in the parity world and in saves from before it.
    /// </summary>
    public bool? Costs { get; set; }
    /// <summary>The Bellows (<see cref="Club"/>): who is in, who has paid, who has joined. Null (and not saved) in the parity world.</summary>
    public ClubState? Club { get; set; }
    /// <summary>New lanes start clear or cloudy. Absent on existing saves, including those still on day one.</summary>
    public bool? FairStart { get; set; }
    /// <summary>Households somebody came to when there was no room for a bed: tried again each day. Null (and not saved) when there are none.</summary>
    public List<string>? BedShort { get; set; }
    /// <summary>Days in each season (four to a year).</summary>
    public double SeasonDays { get; set; } = Seasons.DEFAULT_SEASON_DAYS;
    /// <summary>The next happening's number.</summary>
    public double Serial { get; set; } = 1;
    /// <summary>The last day whose public happenings are on the calendar.</summary>
    public double PlannedThrough { get; set; }
    /// <summary>The last day a resident was asked whether to throw a gathering.</summary>
    public double HostedCheck { get; set; }
    public List<TownEvent> Events { get; set; } = new();
    public List<TownNote> Notes { get; set; } = new();
    /// <summary>What the notices last saw: the sky's band ("day:band:kind"), the season, the year's first snow, careers and friendships.</summary>
    public TownSeen Seen { get; set; } = new();

    /// <summary>Bumped on every change the view may want to redraw. Not saved.</summary>
    [JsonIgnore]
    public long Revision { get; set; }
}

/// <summary>A happening on the calendar: a market, a bonfire, a gathering someone throws.</summary>
public sealed class TownEvent
{
    public string Id { get; set; } = "";
    /// <summary>"market", "bonfire", "picnic", "gathering", "birthday" or whatever a caller names.</summary>
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Where, as people say it: "Cinder Green", "Willow House".</summary>
    public string Place { get; set; } = "";
    /// <summary>A chunk id ("cinder-green") or a home chunk ("willow-house").</summary>
    public string Venue { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    /// <summary>How far round the middle the happening reaches (m).</summary>
    public double Radius { get; set; } = 4;
    public double Day { get; set; }
    /// <summary>Minutes of the day it starts and ends (End may pass midnight: 1500 is 01:00 next day).</summary>
    public double Start { get; set; }
    public double End { get; set; }
    public string? HostId { get; set; }
    /// <summary>Who was asked (a gathering at home); null for an open happening.</summary>
    public List<string>? Invited { get; set; }
    /// <summary>"planned", "on", "over" or "off".</summary>
    public string State { get; set; } = "planned";
    /// <summary>Moved under a roof because of the weather.</summary>
    public bool Covered { get; set; }
    /// <summary>Under a roof from the start (a gathering at home).</summary>
    public bool Indoors { get; set; }
    /// <summary>Everyone who came, in the order they came.</summary>
    public List<string> Came { get; set; } = new();
    /// <summary>The most there at once.</summary>
    public double Most { get; set; }
    /// <summary>Minutes each person has stood there so far.</summary>
    public Dictionary<string, double> Stay { get; set; } = new();

    [JsonIgnore]
    public double StartsAt => Day * 1440 + Start;
    [JsonIgnore]
    public double EndsAt => Day * 1440 + End;
}

/// <summary>One line in the neighbourhood's notices ("Maren and Soren are at the bonfire").</summary>
public sealed class TownNote
{
    public double Day { get; set; }
    public double Minute { get; set; }
    /// <summary>"event", "season", "weather", "work", "friends", "visit", "life" or a caller's own.</summary>
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public List<string>? Who { get; set; }
}

public sealed class TownSeen
{
    public string Sky { get; set; } = "";
    public double Season { get; set; } = -1;
    public double SnowYear { get; set; }
    /// <summary>The day a storm was last announced, so a squally day posts once.</summary>
    public double StormDay { get; set; } = -1;
    /// <summary>Career steps by person, as last noticed.</summary>
    public Dictionary<string, double> Steps { get; set; } = new();
    /// <summary>Pairs ("a|b") already noticed as friends.</summary>
    public List<string> Friends { get; set; } = new();
}
