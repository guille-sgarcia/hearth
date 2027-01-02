using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// The street living on its own: the calendar (<see cref="Seasons"/>), the happenings
/// (<see cref="Happenings"/>) and the neighbourhood's notices, so a player sees stories happen
/// off camera. <see cref="Tick"/> runs once a substep from the sim loop; <see cref="Post"/> is how
/// any system (the emergent-life ones too) adds a line to the notices.
/// </summary>
public static class Town
{
    /// <summary>Notices kept in the save.</summary>
    public const int KEEP_NOTES = 60;

    /// <summary>A fresh town on a world without one (a new world, or a save from before it); a saved one repaired.</summary>
    public static TownState Ensure(World world)
    {
        var fresh = world.Town == null;
        var town = world.Town ??= new TownState();
        town.SeasonDays = Seasons.CleanSeasonDays(town.SeasonDays);
        if (!double.IsFinite(town.Serial) || town.Serial < 1) town.Serial = 1;
        if (!double.IsFinite(town.PlannedThrough)) town.PlannedThrough = 0;
        if (!double.IsFinite(town.HostedCheck)) town.HostedCheck = 0;
        town.Events = (town.Events ?? new List<TownEvent>()).Where((item) => item != null && !string.IsNullOrEmpty(item.Id) && double.IsFinite(item.Day) && double.IsFinite(item.Start) && double.IsFinite(item.End)).ToList();
        foreach (var item in town.Events)
        {
            item.Came = (item.Came ?? new List<string>()).Where((id) => id != null).ToList();
            item.Stay ??= new Dictionary<string, double>();
            item.Invited = item.Invited?.Where((id) => id != null).ToList();
            if (item.State is not ("planned" or "on" or "over" or "off")) item.State = "planned";
            if (!double.IsFinite(item.Radius) || item.Radius <= 0) item.Radius = 3;
            item.Title ??= item.Kind ?? "";
            item.Kind ??= "gathering";
            item.Place ??= "";
            item.Venue ??= "cinder-green";
            if (!double.IsFinite(item.Most)) item.Most = 0;
        }
        foreach (var number in town.Events.Select((item) => item.Id.StartsWith("ev", StringComparison.Ordinal) && double.TryParse(item.Id[2..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0))
            if (number >= town.Serial) town.Serial = number + 1;
        town.Notes = (town.Notes ?? new List<TownNote>()).Where((note) => note != null && !string.IsNullOrEmpty(note.Text)).ToList();
        town.Seen ??= new TownSeen();
        town.Seen.Steps ??= new Dictionary<string, double>();
        town.Seen.Friends ??= new List<string>();
        town.Seen.Sky ??= "";
        if (fresh)
        {
            // What the street already is is no news: the bonds and career steps it starts with.
            foreach (var bond in world.Relationships) if (bond.Affinity >= FRIENDS_AT) town.Seen.Friends.Add($"{bond.A}|{bond.B}");
            foreach (var home in world.Economy?.Households ?? new List<Hearth.Core.Economy.Household>())
                foreach (var job in home.Employments) town.Seen.Steps[job.CharacterId] = job.StepIndex;
            town.Seen.Season = Seasons.DateOf(world).Index;
        }
        town.Revision++;
        return town;
    }

    /// <summary>Set the season length (days), e.g. short seasons for a test or a faster year.</summary>
    public static void SetSeasonDays(World world, double days)
    {
        var town = Ensure(world);
        town.SeasonDays = Seasons.CleanSeasonDays(days);
        town.Revision++;
    }

    /// <summary>
    /// Whether a career works this day: Sunday is off for everyone, Saturday for all but the bakery,
    /// the kiln market and the stall, which open on Saturdays (Calendar.PlaceOpen).
    /// </summary>
    public static bool WorkDay(string careerId, double day)
    {
        var weekday = Calendar.WeekdayIndex(day);
        if (weekday == 6) return false;
        if (weekday == 5) return careerId is "bakery" or "kiln-tender" or "stall-keeper";
        return true;
    }

    /// <summary>Add a line to the neighbourhood's notices. `who` are the people it is about (for portraits and filters).</summary>
    public static TownNote Post(World world, string kind, string text, List<string>? who = null)
    {
        var town = world.Town ?? Ensure(world);
        var note = new TownNote { Day = world.Clock.Day, Minute = Math.Floor(world.Clock.Minute), Kind = kind, Text = text, Who = who is { Count: > 0 } ? who : null };
        town.Notes.Add(note);
        if (town.Notes.Count > KEEP_NOTES) town.Notes.RemoveRange(0, town.Notes.Count - KEEP_NOTES);
        town.Revision++;
        return note;
    }

    /// <summary>Once a substep: plan, run the happenings, and notice what changed on the street.</summary>
    public static void Tick(World world, double simMinutes, double before, bool newDay)
    {
        var town = world.Town;
        if (town == null) return;
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        Rhythm.Tick(world, simMinutes);
        if (newDay && town.BedShort != null) Furnish.Morning(world);
        if (newDay || town.PlannedThrough < Math.Floor(world.Clock.Day) + Happenings.PLAN_AHEAD - 1) Happenings.PlanAhead(world);
        Happenings.Advance(world);
        var minuteTurned = Math.Floor(now) != Math.Floor(before);
        if (!minuteTurned) return;
        Washroom.Tick(world);
        Happenings.Count(world);
        Happenings.MaybeHost(world);
        Club.Tick(world);
        Chill(world);
        if (Math.Floor(now / 60) != Math.Floor(before / 60)) NoticeHour(world);
    }

    /// <summary>Out in the cold without a fire: comfort drains (a coat only goes so far).</summary>
    static void Chill(World world)
    {
        var celsius = Seasons.TemperatureOf(world);
        if (celsius >= 2) return;
        var rate = Math.Min(0.25, (2 - celsius) * 0.03);
        foreach (var agent in world.Agents)
        {
            if (agent.Role == "player" || Weathers.IsSheltered(agent.X, agent.Z) || (agent.Story ?? 0) > 0) continue;
            if (agent.Channels?.Posture is { Type: "linger" } linger && Happenings.EventById(world, linger.EventId)?.Kind is "bonfire" or "lanterns") continue;
            if (agent.Motives?.Comfort is double comfort) agent.Motives.Comfort = Needs.ClampNeed(comfort - rate);
        }
    }

    /// <summary>Once an hour: the season, the sky, promotions and new friendships.</summary>
    static void NoticeHour(World world)
    {
        var town = world.Town!;
        var date = Seasons.DateOf(world);
        if (town.Seen.Season != date.Index)
        {
            if (town.Seen.Season >= 0) Post(world, "season", SeasonLine(date));
            town.Seen.Season = date.Index;
        }
        var sky = Weathers.WeatherOf(world);
        if (town.Seen.Sky != sky.Kind)
        {
            var was = town.Seen.Sky;
            town.Seen.Sky = sky.Kind;
            if (sky.Kind == "snow" && town.Seen.SnowYear < date.Year)
            {
                town.Seen.SnowYear = date.Year;
                Post(world, "weather", "First snow on Cinder Lane");
            }
            else if (sky.Kind == "storm" && was != "" && was != "storm" && town.Seen.StormDay != world.Clock.Day)
            {
                town.Seen.StormDay = world.Clock.Day;
                Post(world, "weather", "A storm is rolling in over the lane");
            }
        }
        NoticeCareers(world);
        // With lives on, the life layer tells friendships by their stages (Life.Tell posts here too).
        if (world.Life == null || world.LifeOff) NoticeFriends(world);
    }

    static string SeasonLine(SeasonDate date) => date.Index switch
    {
        0 => "Spring has come to Cinder Lane",
        1 => "Summer on Cinder Lane: long light evenings",
        2 => "Autumn: the orchard rows are heavy",
        _ => "Winter has settled on Cinder Lane",
    };

    static void NoticeCareers(World world)
    {
        var seen = world.Town!.Seen.Steps;
        foreach (var home in world.Economy?.Households ?? new List<Hearth.Core.Economy.Household>())
        {
            foreach (var job in home.Employments)
            {
                if (seen.TryGetValue(job.CharacterId, out var was) && job.StepIndex > was)
                {
                    var person = world.Agents.FirstOrDefault((agent) => agent.Id == job.CharacterId);
                    var career = Hearth.Core.Economy.Catalog.CAREERS.FirstOrDefault((item) => item.Id == job.CareerId);
                    var step = career != null && job.StepIndex < career.Steps.Count ? career.Steps[(int)job.StepIndex] : null;
                    if (person != null) Post(world, "work", step != null ? $"{person.Name.Split(' ')[0]} got promoted to {step.Title.ToLowerInvariant()}" : $"{person.Name.Split(' ')[0]} got promoted", new List<string> { person.Id });
                }
                seen[job.CharacterId] = job.StepIndex;
            }
        }
    }

    public const double FRIENDS_AT = 40;

    static void NoticeFriends(World world)
    {
        var town = world.Town!;
        foreach (var bond in world.Relationships)
        {
            if (bond.Affinity < FRIENDS_AT) continue;
            var key = $"{bond.A}|{bond.B}";
            if (town.Seen.Friends.Contains(key)) continue;
            town.Seen.Friends.Add(key);
            var a = world.Agents.FirstOrDefault((agent) => agent.Id == bond.A);
            var b = world.Agents.FirstOrDefault((agent) => agent.Id == bond.B);
            if (a == null || b == null || a.HouseholdId == b.HouseholdId) continue;
            Post(world, "friends", $"{a.Name.Split(' ')[0]} and {b.Name.Split(' ')[0]} have become friends", new List<string> { a.Id, b.Id });
        }
    }
}
