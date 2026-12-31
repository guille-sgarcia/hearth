using System;

namespace Hearth.Core.View;

/// <summary>
/// The render scale that keeps the picture up to speed: it comes down when a frame costs more than there is time for,
/// and goes back up once there is room. Only missed frames reveal time outside the GPU: a frame held for the
/// screen lasts its full turn however little it cost. It moves in steps, seldom (each step the renderer makes its
/// buffers again), and up only where the cost it foresees still fits, so it settles rather than hunts.
/// </summary>
public sealed class ResolutionGovernor
{
    /// <summary>How coarse the picture may get, and the step between scales.</summary>
    public const double Lowest = 0.6, Highest = 1, Step = 0.1;
    /// <summary>Seconds of frames looked at before coming down, and before going up.</summary>
    public const double Down = 0.75, Up = 4;
    // Allow for clock jitter at refresh. Leave room on the way up for the next scene.
    public const double Miss = 1.02, Room = 0.8;

    readonly double _budget;
    readonly double[] _costs = new double[64];
    readonly double[] _lengths = new double[64];
    double _outside, _previousScale, _previousLength, _expectedSaving;
    double _blockedCost, _beforeGpu, _ceilingCost, _held;
    int _count;
    double _time, _easy, _wait, _loadingGrace;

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
    public bool Frame(double cost, double seconds, bool loading = false)
    {
        // (A stall, a load or a window dragged about says nothing about the picture.)
        if (!(cost > 0 && seconds > 0 && seconds <= 0.5)) return false;
        // A new figure or a mesh read can land just after an easy stretch.
        // Defer only promotion. A miss during loading still matters.
        _loadingGrace = loading ? 2 : Math.Max(0, _loadingGrace - seconds);
        // The first frames after a step are the buffers being made.
        if (_wait > 0) { _wait -= seconds; return false; }
        int index = _count % _costs.Length;
        _costs[index] = cost;
        _lengths[index] = seconds * 1000;
        _count++;
        _time += seconds;
        if (_time < Down || _count < 8) return false;
        var gpu = Middle(_costs);
        var length = Middle(_lengths);
        bool missed = length > _budget * Miss;
        // A held frame may include a long wait for refresh. Never learn that wait as work.
        _outside = missed ? Math.Max(0, length - gpu) : _outside * Math.Exp(-_time / 10);
        _held = length <= _budget * 1.01 ? _held + _time : 0;
        _time = 0;
        _count = 0;

        if (_previousScale > 0)
        {
            var restore = _previousScale;
            _previousScale = 0;
            // Pixel cost is an upper bound. Require a quarter of the predicted saving
            // unless the new picture already meets the deadline.
            if (missed && gpu < _budget && _previousLength - length < _expectedSaving * 0.25)
            {
                _blockedCost = _beforeGpu;
                _ceilingCost = 0;
                return Set(restore);
            }
        }
        // After a failed trial, wait for a materially different workload. A timer
        // alone would make the same CPU-bound scene pulse forever.
        if (_blockedCost > 0)
        {
            bool similarGpu = gpu >= _blockedCost * 0.85 && gpu <= _blockedCost * 1.15;
            bool similarFrame = Math.Abs(length - _previousLength) < _budget * 0.25;
            if (_held < Up && similarGpu && (!missed || similarFrame)) return false;
            _blockedCost = 0;
        }
        if (missed)
        {
            _easy = 0;
            if (Scale <= Lowest) return false;
            var fit = Scale * Math.Sqrt(Math.Max(0, _budget * Room - _outside) / gpu);
            var lower = Math.Max(Lowest, Math.Min(Scale - Step, Math.Floor(fit / Step + 1e-6) * Step));
            // Preserve an off-grid preset (e.g. 67%) if the trial has to be undone.
            _beforeGpu = gpu;
            _previousScale = Scale;
            _previousLength = length;
            _expectedSaving = gpu * (1 - lower * lower / (Scale * Scale));
            _ceilingCost = gpu * lower * lower / (Scale * Scale);
            return Set(lower);
        }
        // Keep the failed upper setting out of reach as the estimate fades.
        if (_ceilingCost > 0 && gpu > _ceilingCost * 0.9) return false;
        _ceilingCost = 0;
        var next = Math.Min(Highest, Math.Round((Scale + Step) / Step) * Step);
        if (Scale >= Highest || gpu * next * next / (Scale * Scale) + _outside > _budget * Room)
        {
            _easy = 0;
            return false;
        }
        _easy += Down;
        return _easy >= Up && _loadingGrace == 0 && Set(next);
    }

    bool Set(double scale)
    {
        scale = Math.Round(scale, 6);
        _easy = 0;
        _wait = 0.25;
        if (Math.Abs(scale - Scale) < 1e-6) return false;
        Scale = scale;
        return true;
    }

    double Middle(double[] samples)
    {
        var n = Math.Min(_count, _costs.Length);
        var span = samples.AsSpan(0, n);
        span.Sort();
        return span[n / 2];
    }
}
