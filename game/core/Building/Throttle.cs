using System;
using System.Diagnostics;
using System.Threading;

namespace Hearth.Core.Building;

/// <summary>
/// Runs `run` on the newest value at most once every `ms`. Values pushed in between are not
/// dropped: the newest waits for the next slot, and `Flush` runs it at once (a drag's release).
/// </summary>
public interface ILatestThrottle<T>
{
    void Push(T value);
    /// <summary>Run the pending value now, if there is one. Returns whether one ran, and it.</summary>
    (bool Ran, T? Value) Flush();
    /// <summary>Hand back the pending value without running it, and forget it.</summary>
    (bool Had, T? Value) Take();
    /// <summary>Forget the pending value and start the next push afresh.</summary>
    void Cancel();
    bool Pending();
}

public interface IThrottleClock
{
    double Now();
    object SetTimeout(Action callback, double ms);
    void ClearTimeout(object handle);
}

/// <summary>
/// Wall time and a thread-pool timer. A Godot caller that must run on the main thread passes its
/// own clock (one driven from `_Process`).
/// </summary>
public sealed class SystemThrottleClock : IThrottleClock
{
    private static readonly Stopwatch Watch = Stopwatch.StartNew();

    public double Now() => Watch.Elapsed.TotalMilliseconds;

    public object SetTimeout(Action callback, double ms) =>
        new Timer((_) => callback(), null, TimeSpan.FromMilliseconds(Math.Max(0, ms)), Timeout.InfiniteTimeSpan);

    public void ClearTimeout(object handle) => (handle as Timer)?.Dispose();
}

/// <summary>throttle.ts</summary>
public static class Throttle
{
    public static ILatestThrottle<T> LatestThrottle<T>(Action<T> run, double ms, IThrottleClock? clock = null) =>
        new Latest<T>(run, ms, clock ?? new SystemThrottleClock());

    private sealed class Latest<T> : ILatestThrottle<T>
    {
        private readonly Action<T> _run;
        private readonly double _ms;
        private readonly IThrottleClock _clock;
        private double _last = double.NegativeInfinity;
        private bool _waiting;
        private T? _value;
        private object? _timer;

        public Latest(Action<T> run, double ms, IThrottleClock clock)
        {
            _run = run;
            _ms = ms;
            _clock = clock;
        }

        private void StopTimer()
        {
            if (_timer != null) _clock.ClearTimeout(_timer);
            _timer = null;
        }

        private (bool, T?) Fire()
        {
            StopTimer();
            var had = _waiting;
            var held = _value;
            _waiting = false;
            _value = default;
            if (!had) return (false, default);
            _last = _clock.Now();
            _run(held!);
            return (true, held);
        }

        public void Push(T value)
        {
            _waiting = true;
            _value = value;
            var wait = _ms - (_clock.Now() - _last);
            if (wait <= 0) Fire();
            else if (_timer == null) _timer = _clock.SetTimeout(() => Fire(), wait);
        }

        public (bool Ran, T? Value) Flush() => Fire();

        public (bool Had, T? Value) Take()
        {
            StopTimer();
            var had = _waiting;
            var held = _value;
            _waiting = false;
            _value = default;
            return (had, held);
        }

        public void Cancel()
        {
            StopTimer();
            _waiting = false;
            _value = default;
            _last = double.NegativeInfinity;
        }

        public bool Pending() => _waiting;
    }
}
