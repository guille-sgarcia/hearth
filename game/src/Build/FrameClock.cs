using System;
using System.Collections.Generic;
using Hearth.Core.Building;

namespace Hearth.Build;

/// <summary>
/// The core <see cref="Throttle"/>'s clock, driven from the main loop: timeouts fire in
/// <see cref="Tick"/> (called from <c>_Process</c>), so a throttled drag touches the
/// scene only on the main thread. Time is the engine's ticks, or a scripted time for stills.
/// </summary>
public sealed class FrameClock : IThrottleClock
{
    sealed class Due
    {
        public double At;
        public Action Run = () => { };
        public bool Dead;
    }

    readonly List<Due> _due = new();
    /// <summary>Set to drive time by hand (a scripted still); null reads the engine's clock.</summary>
    public Func<double>? Source { get; set; }

    public double Now() => Source?.Invoke() ?? Godot.Time.GetTicksMsec();

    public object SetTimeout(Action callback, double ms)
    {
        var due = new Due { At = Now() + Math.Max(0, ms), Run = callback };
        _due.Add(due);
        return due;
    }

    public void ClearTimeout(object handle)
    {
        if (handle is Due due) due.Dead = true;
    }

    /// <summary>Fire every timeout that is due.</summary>
    public void Tick()
    {
        var now = Now();
        foreach (var due in _due.ToArray())
        {
            if (due.Dead || due.At > now) continue;
            due.Dead = true;
            due.Run();
        }
        _due.RemoveAll((d) => d.Dead);
    }
}
