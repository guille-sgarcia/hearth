using System;
using Godot;

namespace Hearth;

/// <summary>
/// Which Hearth this is. The number is <c>application/config/version</c> in <c>project.godot</c>, and the exported programs take
/// theirs from there too; the build is the commit <c>game/tools/export.sh</c> wrote into <c>build.txt</c>, "" when run from the project.
/// </summary>
public static class AppVersion
{
    static readonly Lazy<string> _number = new(() => ProjectSettings.GetSetting("application/config/version", "").AsString() is { Length: > 0 } set ? set : "0.0.0");
    static readonly Lazy<string> _build = new(() => OS.HasFeature("template") && FileAccess.FileExists("res://build.txt") ? FileAccess.GetFileAsString("res://build.txt").Trim() : "");

    /// <summary>"0.1.0".</summary>
    public static string Number => _number.Value;
    /// <summary>"1a2b3c4d", or "".</summary>
    public static string Build => _build.Value;
    /// <summary>For the title screen: "Version 0.1.0".</summary>
    public static string Line => $"Version {Number}";
    /// <summary>For a report: "0.1.0 (1a2b3c4d)".</summary>
    public static string Full => $"{Number} ({(Build.Length > 0 ? Build : "from the project")})";
}
