using System;
using System.Collections.Generic;

namespace Hearth.Core.Creator;

/// <summary>One step of a figure build: a stage name ("wait" = waiting on a worker), or the finished figure.</summary>
public readonly record struct BuildStep<F>(string? Stage, F? Figure, bool Done)
{
    public static BuildStep<F> Step(string stage) => new(stage, default, false);
    public static BuildStep<F> Finish(F figure) => new(null, figure, true);
}

/// <summary>stage/pump.ts: one build runs, one waits, the newest request wins. Generic so it is testable without a renderer.</summary>
public sealed class Pump<L, F> where L : class
{
    readonly Func<L, IEnumerator<BuildStep<F>>> start;
    readonly Action<F, L> ready;
    readonly Func<double> budget;
    readonly Func<double> now;
    (L Look, IEnumerator<BuildStep<F>> Steps, double Since)? running;
    L? waiting;
    bool disposed;

    public Pump(Func<L, IEnumerator<BuildStep<F>>> start, Action<F, L> ready, Func<double>? budget = null, Func<double>? now = null)
    {
        this.start = start;
        this.ready = ready;
        this.budget = budget ?? (() => 20);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        this.now = now ?? (() => clock.Elapsed.TotalMilliseconds);
    }

    void Begin()
    {
        if (running != null || waiting == null) return;
        var look = waiting;
        waiting = null;
        running = (look, start(look), now());
    }

    public void Request(L look)
    {
        if (disposed) return;
        waiting = look;
        Begin();
    }

    /// <summary>Run build steps for up to the budget. True while anything is running or waiting.</summary>
    public bool Step()
    {
        if (disposed) return false;
        Begin();
        var t0 = now();
        var first = true;
        var limit = budget();
        while (running != null && (first || now() - t0 < limit))
        {
            first = false;
            var steps = running.Value.Steps;
            if (!steps.MoveNext()) throw new InvalidOperationException("a build ended without a figure");
            var step = steps.Current;
            if (!step.Done)
            {
                if (step.Stage == "wait") break;
                continue;
            }
            var done = running.Value;
            running = null;
            ready(step.Figure!, done.Look);
            Begin();
        }
        return running != null || waiting != null;
    }

    public double? BusySince() => running?.Since;
    public (L? Running, L? Waiting) Queue() => (running?.Look, waiting);

    /// <summary>Forget the waiting request (only that look, when given). Returns whether one was dropped.</summary>
    public bool Drop(L? only = null)
    {
        if (waiting == null || (only != null && !ReferenceEquals(waiting, only) && !Equals(waiting, only))) return false;
        waiting = null;
        return true;
    }

    public void Dispose()
    {
        disposed = true;
        running = null;
        waiting = null;
    }
}

public sealed record CameraPose(double Yaw, (double X, double Y, double Z) Target, (double X, double Y, double Z) Position);

/// <summary>stage/turntable.ts: the figure turns about its upright axis while the camera stays in front; values ease to goals.</summary>
public sealed class Turntable
{
    public const double DRAG_TURN = 0.0105;
    const double LAG = 0.1;

    string framing;
    bool profile;
    double spin;
    double zoom = 1;
    double yaw;
    double distance;
    double pitch;
    (double X, double Y, double Z)? target;

    public Turntable(string start = "full")
    {
        framing = start;
        distance = Framings.FRAMINGS[start].Distance;
        pitch = Framings.FRAMINGS[start].Pitch;
    }

    static double Approach(double from, double to, double dt) => to + (from - to) * Math.Exp(-Math.Max(0, dt) / LAG);
    FramingSpec Spec => Framings.FRAMINGS[framing];
    double GoalYaw() => spin + Spec.Yaw + (profile ? Math.PI / 2 : 0);

    CameraPose Pose((double X, double Y, double Z) aim)
    {
        var t = target ?? aim;
        var d = distance;
        return new CameraPose(yaw, t, (t.X, t.Y + Math.Sin(pitch) * d, t.Z + Math.Cos(pitch) * d));
    }

    public string Framing() => framing;
    public bool Profile() => profile;

    public void SetFraming(string f, bool p = false)
    {
        framing = f;
        profile = p;
        zoom = 1;
    }

    public void Drag(double dx) => spin += dx * DRAG_TURN;
    public void Turn(double delta) => spin += delta;

    /// <summary>Face the camera again: the nearest whole turn, so the figure turns back the short way.</summary>
    public void Front()
    {
        spin = Hearth.Core.Js.JsMath.Round(spin / (2 * Math.PI)) * 2 * Math.PI;
        profile = false;
    }

    public void Zoom(double wheelDelta) => zoom = Framings.ZoomBy(zoom, wheelDelta);
    public double ZoomLevel() => zoom;
    public double Yaw() => yaw;

    public CameraPose Step(double dt, (double X, double Y, double Z) aim)
    {
        yaw = Approach(yaw, GoalYaw(), dt);
        distance = Approach(distance, Spec.Distance * Math.Min(Framings.ZOOM_MAX, Math.Max(Framings.ZOOM_MIN, zoom)), dt);
        pitch = Approach(pitch, Spec.Pitch, dt);
        var t = target ?? aim;
        target = (Approach(t.X, aim.X, dt), Approach(t.Y, aim.Y, dt), Approach(t.Z, aim.Z, dt));
        return Pose(aim);
    }

    public CameraPose Snap((double X, double Y, double Z) aim)
    {
        yaw = GoalYaw();
        distance = Spec.Distance * zoom;
        pitch = Spec.Pitch;
        target = aim;
        return Pose(aim);
    }
}
