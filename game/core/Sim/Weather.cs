using System;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

/// <summary>weather.ts: Kind is "clear", "cloudy", "rain", "storm" or "fog".</summary>
public sealed record Weather(string Kind, double Sun, double Gloom, bool Wet, double Indoor, string Label);

public sealed record SkyLook(
    double Sun, string SunColor, string Zenith, string Horizon, string? HorizonTo, double HorizonT,
    double FogNear, double FogFar, double Fill, double Exposure, bool Wet, bool Storm);

public static class Weathers
{
    static readonly Dictionary<string, Weather> TABLE = new()
    {
        ["clear"] = new("clear", 1, 0, false, 0, "Clear"),
        ["cloudy"] = new("cloudy", 0.74, 0.12, false, 0, "Cloudy"),
        ["rain"] = new("rain", 0.46, 0.28, true, 6, "Rain"),
        ["storm"] = new("storm", 0.3, 0.45, true, 8, "Storm"),
        ["fog"] = new("fog", 0.58, 0.16, false, 2, "Fog"),
        // Winter's (Seasons): not wet underfoot, but cold enough to keep people in.
        ["snow"] = new("snow", 0.62, 0.2, false, 5, "Snow"),
    };

    /// <summary>A stable 32-bit hash of the seed, a day and a salt (no world rng).</summary>
    public static uint Hash(double seed, double day, double salt) =>
        Mix(JsInt.ToInt32(Math.Floor(seed) * 1315423911) ^ JsInt.ToInt32(Math.Floor(day) * 2654435761) ^ JsInt.ToInt32(salt * 97531 + 0x5bd1));

    static uint Mix(double n)
    {
        var x = JsInt.ToUint32(n);
        x = unchecked((uint)((int)(x ^ (x >> 16)) * 0x7feb352d));
        x = unchecked((uint)((int)(x ^ (x >> 15)) * unchecked((int)0x846ca68b)));
        return x ^ (x >> 16);
    }

    /// <summary>A roof: a house, the green's pavilion, or a workplace. The open lawn is not one.</summary>
    public static bool IsSheltered(double x, double z) =>
        Layout.InsideClosedHouse(x, z) != null || Layout.InsidePavilion(x, z) != null || Workplaces.InsideWorkplace(x, z) != null || ClubPlan.Stands && ClubPlan.Within(x, z);

    /// <summary>Weather for this seed, day, and three-hour block, with the default season length.</summary>
    /// <summary>"Rain", "Snow"... for a kind ("rain", "snow").</summary>
    public static string LabelOf(string kind) => TABLE.TryGetValue(kind, out var weather) ? weather.Label : kind;

    public static Weather WeatherAt(double seed, double day, double minute) => WeatherAt(seed, day, minute, Seasons.DEFAULT_SEASON_DAYS);

    /// <summary>The weather where the world stands: its seed, clock and season length.</summary>
    public static Weather WeatherOf(World world) => WeatherAt(world.Seed, world.Clock.Day, world.Clock.Minute, Seasons.SeasonDaysOf(world), world.Town?.FairStart == true);

    /// <summary>
    /// Weather for this seed, day, and three-hour block. The roll is the TypeScript's; the season
    /// reads it: spring keeps the TypeScript's odds, summer is fairer, autumn wetter and foggier,
    /// and winter turns most of its wet weather to snow.
    /// </summary>
    public static Weather WeatherAt(double seed, double day, double minute, double seasonDays, bool fairStart = false)
    {
        var band = Math.Floor(Calendar.HourClock(minute) / 3);
        var bits = JsInt.ToInt32(Math.Floor(seed) * 1315423911) ^ JsInt.ToInt32(Math.Floor(day) * 2654435761) ^ JsInt.ToInt32(band * 97531);
        var roll = Mix(bits) % 100;
        var kind = "clear";
        switch (Seasons.SeasonIndex(day, seasonDays))
        {
            case 1:
                if (roll >= 94) kind = "storm";
                else if (roll >= 90) kind = "fog";
                else if (roll >= 78) kind = "rain";
                else if (roll >= 56) kind = "cloudy";
                break;
            case 2:
                if (roll >= 92) kind = "storm";
                else if (roll >= 78) kind = "fog";
                else if (roll >= 56) kind = "rain";
                else if (roll >= 30) kind = "cloudy";
                break;
            case 3:
                if (roll >= 95) kind = "storm";
                else if (roll >= 88) kind = "fog";
                else if (roll >= 82) kind = "rain";
                else if (roll >= 60) kind = "snow";
                else if (roll >= 32) kind = "cloudy";
                break;
            default:
                if (roll >= 92) kind = "storm";
                else if (roll >= 82) kind = "fog";
                else if (roll >= 64) kind = "rain";
                else if (roll >= 40) kind = "cloudy";
                break;
        }
        // On the first day the seed's bad weather brings only passing cloud.
        if (fairStart && Math.Floor(day) == 1 && kind != "clear") return TABLE["cloudy"];
        return TABLE[kind];
    }

    public static SkyLook SkyLookOf(double minute, Weather weather)
    {
        var dir = Time.SunDirection(minute);
        var dark = Time.Darkness(minute);
        var clockSun = dir.Y > 0 ? 0.45 + dir.Y * 0.85 : 0.04;
        var sunColor = weather.Wet ? (dir.Y > 0.45 ? "#d5dde6" : "#c48a68") : dir.Y > 0.45 ? "#fff6ea" : "#ffb07a";
        var zenith = "#79b7e6";
        var horizon = "#f2d7be";
        string? horizonTo = "#d5e6f4";
        var horizonT = Math.Min(1, Math.Max(0, dir.Y));
        if (dark > 0.75)
        {
            zenith = weather.Wet ? "#070b16" : weather.Kind == "fog" ? "#1c2636" : "#10182c";
            horizon = weather.Wet ? "#141822" : weather.Kind == "fog" ? "#3a4454" : "#243044";
            horizonTo = null;
            horizonT = 0;
        }
        else if (dir.Y < 0.15)
        {
            zenith = weather.Wet ? "#3a4258" : weather.Kind == "fog" ? "#6d7c90" : "#5d7198";
            horizon = weather.Wet ? "#8a5a48" : weather.Kind == "cloudy" ? "#c4a090" : "#e48962";
            horizonTo = null;
            horizonT = 0;
        }
        else if (weather.Kind == "storm")
        {
            zenith = "#3e5168";
            horizon = "#8d847c";
            horizonTo = null;
            horizonT = 0;
        }
        else if (weather.Wet)
        {
            zenith = "#5d7288";
            horizon = "#b0a090";
            horizonTo = null;
            horizonT = 0;
        }
        else if (weather.Kind == "cloudy")
        {
            zenith = "#7f96ab";
            horizon = "#d5dbe2";
            horizonTo = null;
            horizonT = 0;
        }
        else if (weather.Kind == "fog")
        {
            zenith = "#c5d0d8";
            horizon = "#e7e4dc";
            horizonTo = null;
            horizonT = 0;
        }
        var fogNear = weather.Kind == "fog" ? 8 : weather.Wet ? 26 : 48;
        var fogFar = weather.Kind == "fog" ? 42 : weather.Wet ? 76 : 120;
        var exposure = weather.Kind == "storm" ? 0.7 : weather.Wet ? 0.8 : weather.Kind == "fog" ? 0.88 : weather.Kind == "cloudy" ? 0.92 : 1;
        var fill = 0.08 + (1 - Math.Min(1, dark + weather.Gloom * 0.5)) * 0.1;
        return new SkyLook(clockSun * weather.Sun, sunColor, zenith, horizon, horizonTo, horizonT, fogNear, fogFar, fill, exposure, weather.Wet, weather.Kind == "storm");
    }
}

/// <summary>stream.ts: which chunks of the one city are resident.</summary>
public static class Streams
{
    public static List<string> NextActiveChunks(IReadOnlyList<string> current, double x, double z, double radius = Layout.PLAY_STREAM_RADIUS, double margin = Layout.PLAY_STREAM_MARGIN)
    {
        var keep = radius + margin;
        var active = new List<string>();
        foreach (var chunk in Layout.CHUNKS)
        {
            var distance = Layout.DistanceToAabb(x, z, chunk.Bounds);
            if (distance <= radius) { active.Add(chunk.Id); continue; }
            if (!(distance <= keep)) continue;
            foreach (var id in current) if (id == chunk.Id) { active.Add(chunk.Id); break; }
        }
        return active;
    }

    /// <summary>Whether the chunks that would be active now are the ones that are, in the same order (nearly every substep).</summary>
    static bool SameChunks(World world, double x, double z, double radius, double keep)
    {
        var current = world.ActiveChunks;
        var at = 0;
        foreach (var chunk in Layout.CHUNKS)
        {
            var distance = Layout.DistanceToAabb(x, z, chunk.Bounds);
            var held = at < current.Count && current[at] == chunk.Id;
            if (distance <= radius) { if (!held) return false; at++; }
            else if (distance <= keep && held) at++;
            else if (current.Contains(chunk.Id)) return false;
        }
        foreach (var chunk in HomePlots.Chunks)
        {
            if (!world.Buildings.ContainsKey(chunk.Id)) continue;
            var held = at < current.Count && current[at] == chunk.Id;
            if (Layout.DistanceToAabb(x, z, chunk.Bounds) > (held ? keep : radius)) continue;
            if (!held) return false;
            at++;
        }
        return at == current.Count;
    }

    public static List<string> ApplyStream(World world, double radius = Layout.PLAY_STREAM_RADIUS, double margin = Layout.PLAY_STREAM_MARGIN)
    {
        Agent? player = null;
        foreach (var agent in world.Agents) if (agent.Role == "player") { player = agent; break; }
        player ??= world.Agents[0];
        var current = world.ActiveChunks;
        if (SameChunks(world, player.X, player.Z, radius, radius + margin)) return current;
        var next = NextActiveChunks(current, player.X, player.Z, radius, margin);
        foreach (var chunk in HomePlots.Chunks)
            if (world.Buildings.ContainsKey(chunk.Id) && Layout.DistanceToAabb(player.X, player.Z, chunk.Bounds) <= radius + (current.Contains(chunk.Id) ? margin : 0))
                next.Add(chunk.Id);
        world.ActiveChunks = next;
        return next;
    }
}
