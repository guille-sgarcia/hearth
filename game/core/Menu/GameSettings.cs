using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hearth.Core.Menu;

/// <summary>
/// The player's settings for the interface, the camera and the saving, kept in <c>settings.json</c>. (The picture and
/// the sound keep their own files, <c>picture.json</c> and <c>sound.json</c>.) Anything missing or out of range reads as the default.
/// </summary>
public sealed class GameSettings
{
    public const string ALL = "all", FEW = "few", NONE = "none";
    public static readonly double[] TEXT_SIZES = { 1, 1.15, 1.3 };
    public static readonly double[] SCALES = { 0, 0.85, 1, 1.25, 1.5, 2 };
    public static readonly double[] AUTOSAVES = { 0, 5, 10, 20 };

    /// <summary>The words, over the interface's own size.</summary>
    public double TextSize { get; set; } = 1;
    /// <summary>The interface's scale; 0 follows the window.</summary>
    public double Interface { get; set; }
    public bool ReducedMotion { get; set; }
    /// <summary>See-through panels: "full", "less" or "off"; empty goes by the picture setting (off on low).</summary>
    public string Glass { get; set; } = "";
    public bool FullScreen { get; set; }
    /// <summary>The lines over people when something changes: all, few (goals, skills, wants and what goes wrong) or none.</summary>
    public string PopAmount { get; set; } = ALL;
    /// <summary>The camera moves when the pointer rests on the window's edge.</summary>
    public bool EdgePan { get; set; }
    /// <summary>How fast the camera moves, by the keys and the edges: 0.5..2.</summary>
    public double PanSpeed { get; set; } = 1;
    /// <summary>Real minutes of play between autosaves; 0 for none.</summary>
    public double AutosaveMinutes { get; set; } = 10;
    /// <summary>The line over the portrait (the guide, a pinned want) is folded to its icon and count.</summary>
    public bool GuideFolded { get; set; }
    /// <summary>The keys that are not the defaults (<see cref="KeyBinds.Changed"/>).</summary>
    public Dictionary<string, string>? Keys { get; set; }

    /// <summary>Whether a line of this kind is worth showing at the amount asked for.</summary>
    public bool Shows(string kind, bool good) => PopAmount switch
    {
        NONE => false,
        FEW => kind is "goal" or "skill" or "want" || !good,
        _ => true,
    };

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <param name="text">What was kept, or null.</param>
    /// <param name="before">The older <c>hud.json</c> (its scale, and whether the lines showed), used when there is nothing newer.</param>
    public static GameSettings FromJson(string? text, string? before = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return Older(before);
        GameSettings settings;
        try { settings = JsonSerializer.Deserialize<GameSettings>(text, Json) ?? new(); }
        catch (JsonException) { return new(); }
        var d = new GameSettings();
        settings.TextSize = Within(settings.TextSize, 1, 1.5, d.TextSize);
        settings.Interface = settings.Interface == 0 ? 0 : Within(settings.Interface, 0.75, 3, d.Interface);
        settings.PanSpeed = Within(settings.PanSpeed, 0.5, 2, d.PanSpeed);
        settings.AutosaveMinutes = settings.AutosaveMinutes == 0 ? 0 : Within(settings.AutosaveMinutes, 1, 120, d.AutosaveMinutes);
        if (settings.Glass is not ("full" or "less" or "off")) settings.Glass = "";
        if (settings.PopAmount is not (ALL or FEW or NONE)) settings.PopAmount = d.PopAmount;
        return settings;
    }

    static GameSettings Older(string? before)
    {
        var settings = new GameSettings();
        if (string.IsNullOrWhiteSpace(before)) return settings;
        try
        {
            using var document = JsonDocument.Parse(before);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return settings;
            if (document.RootElement.TryGetProperty("scale", out var scale) && scale.ValueKind == JsonValueKind.Number) settings.Interface = Within(scale.GetDouble(), 0.75, 3, 0);
            if (document.RootElement.TryGetProperty("pops", out var pops) && pops.ValueKind == JsonValueKind.False) settings.PopAmount = NONE;
        }
        catch (JsonException) { }
        return settings;
    }

    static double Within(double value, double least, double most, double otherwise) => double.IsFinite(value) && value >= least && value <= most ? value : otherwise;
}

/// <summary>When to save by itself: after so many real minutes of play, and never while the day is held or a menu is open.</summary>
public sealed class AutosaveClock
{
    double played;

    /// <summary>One frame of play. True when it is time (and the count starts again).</summary>
    public bool Tick(double seconds, bool playing, double everyMinutes)
    {
        if (everyMinutes <= 0) { played = 0; return false; }
        if (!playing || !(seconds > 0)) return false;
        // (A long hitch is not a long time played.)
        played += Math.Min(seconds, 1);
        if (played < everyMinutes * 60) return false;
        played = 0;
        return true;
    }

    /// <summary>A save by hand or a load: start counting again.</summary>
    public void Restart() => played = 0;
}
