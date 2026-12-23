using System;

namespace Hearth.Core.View;

/// <summary>
/// The render scale that keeps the picture up to speed: it comes down when a frame costs more than there is time for,
/// and goes back up once there is room. It works from what frames cost, not how long they last: a frame held for the
/// screen lasts its full turn however little it cost. It moves in steps, seldom (each step the renderer makes its
/// buffers again), and up only where the cost it foresees still fits, so it settles rather than hunts.
/// </summary>
public sealed class ResolutionGovernor
{
    /// <summary>How coarse the picture may get, and the step between scales.</summary>
    public const double Lowest = 0.6, Highest = 1, Step = 0.1;
    /// <summary>Seconds of frames looked at before coming down, and before going up.</summary>
    public const double Down = 0.75, Up = 4;
    /// <summary>The share of a frame's time it may cost before the scale comes down, and what it must foresee to go up.</summary>
    public const double Full = 0.95, Room = 0.8;

    readonly double _budget;
    readonly double[] _costs = new double[64];
    int _count;
    double _time, _easy, _wait;

    public double Scale { get; private set; }

    /// <param name="fps">The frame rate to hold.</param>
    public ResolutionGovernor(double fps, double scale = Highest)
    {
        _budget = 1000 / Math.Max(1, fps);
        Scale = Math.Clamp(scale, Lowest, Highest);
    }

    /// <summary>
    /// A frame went by: what it cost in milliseconds and how long it lasted in seconds. True when the scale changed.
    /// </summary>
    public bool Frame(double cost, double seconds)
    {
        // (A stall, a load or a window dragged about says nothing about the picture.)
        if (cost <= 0 || seconds > 0.5) return false;
        // The first frames after a step are the buffers being made.
        if (_wait > 0) { _wait -= seconds; return false; }
        _costs[_count % _costs.Length] = cost;
        _count++;
        _time += seconds;
        if (_time < Down || _count < 8) return false;
        var middle = Middle();
        _time = 0;
        _count = 0;
        if (middle > _budget * Full)
        {
            _easy = 0;
            if (Scale <= Lowest) return false;
            // As far as the pixels' share of the cost says, one step at least.
            var fit = Scale * Math.Sqrt(_budget * Room / middle);
            return Set(Math.Min(Scale - Step, Math.Floor(fit / Step + 1e-6) * Step));
        }
        var next = Scale + Step;
        if (Scale >= Highest || middle * (next * next) / (Scale * Scale) > _budget * Room) { _easy = 0; return false; }
        _easy += Down;
        return _easy >= Up && Set(next);
    }

    bool Set(double scale)
    {
        scale = Math.Clamp(Math.Round(scale / Step) * Step, Lowest, Highest);
        _easy = 0;
        _wait = 0.25;
        if (Math.Abs(scale - Scale) < 1e-6) return false;
        Scale = scale;
        return true;
    }

    double Middle()
    {
        var n = Math.Min(_count, _costs.Length);
        var span = _costs.AsSpan(0, n);
        span.Sort();
        return span[n / 2];
    }
}
