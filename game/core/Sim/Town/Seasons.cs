using System;

namespace Hearth.Core.Sim;

/// <summary>Where the lane is in its year: the season, its day, the year, the weekday.</summary>
public sealed record SeasonDate(int Index, string Id, string Name, double DayOfSeason, double SeasonDays, double Year, string Weekday)
{
    /// <summary>"Spring 3, year 1 · Wednesday".</summary>
    public string Label => FormattableString.Invariant($"{Name} {DayOfSeason}, year {Year} · {Weekday}");
}

/// <summary>
/// The calendar over the sim clock: four seasons of <see cref="TownState.SeasonDays"/> days each
/// (day 1 is the first of spring), sunrise and sunset that move with the year, a temperature, and
/// the season's weather odds (snow in winter). Everything is a pure function of the seed, the day
/// and the minute, so nothing here takes from the world's rng.
/// </summary>
public static class Seasons
{
    public const double DEFAULT_SEASON_DAYS = 7;
    public const double MIN_SEASON_DAYS = 1;
    public const double MAX_SEASON_DAYS = 120;

    public static readonly string[] IDS = { "spring", "summer", "autumn", "winter" };
    public static readonly string[] NAMES = { "Spring", "Summer", "Autumn", "Winter" };

    public static double CleanSeasonDays(double value) =>
        double.IsFinite(value) ? Math.Max(MIN_SEASON_DAYS, Math.Min(MAX_SEASON_DAYS, Math.Round(value))) : DEFAULT_SEASON_DAYS;

    public static double SeasonDaysOf(World world) => world.Town != null ? CleanSeasonDays(world.Town.SeasonDays) : DEFAULT_SEASON_DAYS;

    static double DayIndex(double day) => Math.Max(0, Math.Floor(day) - 1);

    public static int SeasonIndex(double day, double seasonDays = DEFAULT_SEASON_DAYS) =>
        (int)(Math.Floor(DayIndex(day) / CleanSeasonDays(seasonDays)) % 4);

    public static SeasonDate DateOf(double day, double seasonDays = DEFAULT_SEASON_DAYS)
    {
        var length = CleanSeasonDays(seasonDays);
        var index = DayIndex(day);
        var season = (int)(Math.Floor(index / length) % 4);
        var year = Math.Floor(index / (length * 4)) + 1;
        var ofSeason = index % length + 1;
        return new SeasonDate(season, IDS[season], NAMES[season], ofSeason, length, year, Calendar.WeekdayName(day));
    }

    public static SeasonDate DateOf(World world) => DateOf(world.Clock.Day, SeasonDaysOf(world));

    /// <summary>0 at the first moment of spring, rising to 1 at the end of winter.</summary>
    public static double YearFraction(double day, double minute, double seasonDays = DEFAULT_SEASON_DAYS)
    {
        var length = CleanSeasonDays(seasonDays);
        var t = (DayIndex(day) + Wrap(minute) / 1440) / (length * 4);
        return t - Math.Floor(t);
    }

    static double Wrap(double minute) => ((minute % 1440) + 1440) % 1440;

    /// <summary>Hours of daylight: about 9.5 in midwinter, 14.5 at midsummer, 12 at the turns between.</summary>
    public static double DayLengthHours(double day, double seasonDays = DEFAULT_SEASON_DAYS)
    {
        // The middle of the day, so a day keeps one length from dawn to dusk.
        var f = YearFraction(day, 720, seasonDays);
        return 12 + 2.5 * Math.Sin((f - 0.125) * Math.PI * 2);
    }

    /// <summary>Sunrise and sunset as minutes of the day.</summary>
    public static (double Rise, double Set) SunTimes(double day, double seasonDays = DEFAULT_SEASON_DAYS)
    {
        var half = DayLengthHours(day, seasonDays) * 30;
        return (720 - half, 720 + half);
    }

    /// <summary>
    /// The minute of an equinox day that has the sun where it stands now: sunrise maps to 06:00,
    /// noon to noon and sunset to 18:00, so <see cref="Time.SunDirection"/> of it gives the season's sky.
    /// </summary>
    public static double SolarMinute(double day, double minute, double seasonDays = DEFAULT_SEASON_DAYS)
    {
        var m = Wrap(minute);
        var (rise, set) = SunTimes(day, seasonDays);
        if (m >= rise && m <= set) return 360 + (m - rise) / (set - rise) * 720;
        var night = 1440 - (set - rise);
        var since = m > set ? m - set : m + 1440 - set;
        var solar = 1080 + since / night * 720;
        return solar >= 1440 ? solar - 1440 : solar;
    }

    /// <summary>How high the noon sun climbs, as a share of the equinox's: lower in winter.</summary>
    public static double NoonHeight(double day, double seasonDays = DEFAULT_SEASON_DAYS)
    {
        var f = YearFraction(day, 720, seasonDays);
        return 0.82 + 0.18 * Math.Sin((f - 0.125) * Math.PI * 2);
    }

    /// <summary>The sun for this day and minute: the clock's sun moved to the season's hours and height.</summary>
    public static (double X, double Y, double Z) SunDirection(double day, double minute, double seasonDays = DEFAULT_SEASON_DAYS)
    {
        var (x, y, z) = Time.SunDirection(SolarMinute(day, minute, seasonDays));
        if (y <= 0) return (x, y, z);
        var lowered = y * NoonHeight(day, seasonDays);
        var flat = Math.Sqrt(Math.Max(0, 1 - lowered * lowered));
        var was = Math.Sqrt(Math.Max(1e-9, x * x + z * z));
        return (x / was * flat, lowered, z / was * flat);
    }

    /// <summary>Air temperature in °C: the season's mean, a day's swing (warmest mid-afternoon) and the sky.</summary>
    public static double TemperatureAt(double seed, double day, double minute, double seasonDays = DEFAULT_SEASON_DAYS, bool fairStart = false)
    {
        var f = YearFraction(day, minute, seasonDays);
        var mean = 11 + 11 * Math.Sin((f - 0.0625) * Math.PI * 2);
        var h = Wrap(minute) / 60;
        var swing = 4 * Math.Cos((h - 15) / 24 * Math.PI * 2);
        var sky = Weathers.WeatherAt(seed, day, minute, seasonDays, fairStart);
        var weather = sky.Kind switch { "rain" => -2, "storm" => -3, "snow" => -2, "fog" => -1, "cloudy" => 0, _ => h < 6 || h > 20 ? -1.5 : 1 };
        // A little day-to-day wander so no two Tuesdays are alike.
        var wander = (Weathers.Hash(seed, day, 7) % 1000 / 1000.0 - 0.5) * 3;
        return Math.Round((mean + swing + weather + wander) * 10) / 10;
    }

    public static double TemperatureOf(World world) => TemperatureAt(world.Seed, world.Clock.Day, world.Clock.Minute, SeasonDaysOf(world), world.Town?.FairStart == true);

    /// <summary>"Mild", "Cold", "Freezing", "Warm", "Hot".</summary>
    public static string FeelOf(double celsius) => celsius switch
    {
        < 0 => "Freezing",
        < 6 => "Cold",
        < 12 => "Cool",
        < 20 => "Mild",
        < 26 => "Warm",
        _ => "Hot",
    };

    /// <summary>
    /// How much a spot out under the sky is worth, against one under a roof, for the season and
    /// hour: cold sends people in, a fine summer day draws them out. 0 in mild weather.
    /// </summary>
    public static double OutdoorPull(double celsius, string skyKind)
    {
        if (celsius < 4) return -Math.Min(24, (4 - celsius) * 2.6 + (skyKind == "snow" ? 6 : 0));
        if (celsius > 29) return -Math.Min(12, (celsius - 29) * 2);
        if (celsius >= 18 && skyKind == "clear") return 4;
        return 0;
    }

    /// <summary>
    /// How much snow lies on the ground and roofs, 0 none to 1 a full white cover: the last two days'
    /// sky hour by hour, snow building up while it falls and melting as fast as the air is above
    /// freezing. A pure function of the date, so a loaded save shows the same street.
    /// </summary>
    public static double SnowCover(double seed, double day, double minute, double seasonDays = DEFAULT_SEASON_DAYS, bool fairStart = false)
    {
        var now = Math.Floor(day) * 1440 + minute;
        var cover = 0.0;
        for (var back = 48; back >= 0; back--)
        {
            var at = now - back * 60;
            var d = Math.Floor(at / 1440);
            var m = at - d * 1440;
            if (d < 1) continue;
            if (Weathers.WeatherAt(seed, d, m, seasonDays, fairStart).Kind == "snow") cover += back == 0 ? 0.35 * (minute % 60) / 60 : 0.35;
            else cover -= Math.Max(0, TemperatureAt(seed, d, m, seasonDays, fairStart) + 0.5) * 0.035;
            cover = Math.Clamp(cover, 0, 1);
        }
        return cover;
    }
}
