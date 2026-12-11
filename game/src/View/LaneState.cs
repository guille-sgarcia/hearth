using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// What the world view reads each frame. Today <c>Main</c> fills it from the
/// command line; once <c>Hearth.Core</c> runs the sim, an adapter copies the
/// world into it (the clock, the weather, where the people are, which lamps
/// are switched on). The view never writes back: it only draws.
/// </summary>
public sealed class LaneState
{
    /// <summary>Hour of day, 0 to 24.</summary>
    public float Hour { get; set; } = 10.5f;
    public WeatherKind Weather { get; set; } = WeatherKind.Clear;
    /// <summary>Where the selected person stands (feet), or null with nobody to follow.</summary>
    public Vector3? Player { get; set; }
    /// <summary>Everyone's feet, the player included: doors open for them.</summary>
    public List<Vector3> Bodies { get; } = new();
    /// <summary>
    /// Whether a switched lamp (by the sim object id, e.g. "ash-lamp") is on. The sim's
    /// <c>lampLit</c>: a piece with <c>lit !== false</c>. Unknown ids are on.
    /// </summary>
    public Func<string, bool> LampSwitch { get; set; } = _ => true;
    /// <summary>Play-mode walls: the usual cut, all down, or all left standing.</summary>
    public WallMode Walls { get; set; } = WallMode.Cut;
}

/// <summary>Play-mode walls for the house in view (the web build's <c>playWalls</c>).</summary>
public enum WallMode { Cut, Down, Up }
