using System;
using Godot;

namespace Hearth.Menu;

/// <summary>
/// When a day just put in may be shown: every condition of that is here, whoever asks (the cover of a start, the menu a day is opened
/// from, a loading page). <see cref="Begin"/> when the day is put in; then <see cref="Done"/> once a frame, and <see cref="Share"/> for a bar.
/// </summary>
public sealed class Readiness
{
    /// <summary>What it asks of the game.</summary>
    public sealed class Hooks
    {
        /// <summary>The played person is in the lane (out of sight at work too: nobody waits for them to come home), and their picture is made.</summary>
        public required Func<(bool There, bool Face)> Met { get; init; }
        /// <summary>How many of those who live here are in, and how many there are; and nobody at all is still being cut, whoever passes by neither.</summary>
        public required Func<(int In, int All, bool Idle)> People { get; init; }
        /// <summary>The lane's own parts are put together.</summary>
        public required Func<bool> Lane { get; init; }
        /// <summary>The latest world has lit the street, even if the clock stayed at the same hour.</summary>
        public required Func<bool> Light { get; init; }
        /// <summary>The HUD has been drawn for this day, and its panels are filled.</summary>
        public required Func<bool> Hud { get; init; }
    }

    /// <summary>A frame that nobody notices, how many of them in a row are wanted, and how long they are waited for once all else is there (a slow machine may never have them).</summary>
    const ulong Short = 50, Calm = 3000;
    const int InARow = 4;
    /// <summary>Milliseconds after the person is there for their picture: a start goes on without it then.</summary>
    const ulong ForAFace = 20000;
    /// <summary>Milliseconds for all of it. Only a start that is broken gets so far; a day is shown then as far as it is.</summary>
    const ulong Broken = 90000;

    readonly Hooks on;
    ulong begun, last, there, rest;
    int frames, row;
    bool done;

    public Readiness(Hooks hooks) => on = hooks;

    /// <summary>How much of it is there, 0 to 1; it never goes back.</summary>
    public float Share { get; private set; }
    /// <summary>What the last day shown still lacked when it was shown: nothing, unless the start was broken.</summary>
    public string Lacked { get; private set; } = "";
    /// <summary>Milliseconds it was waited for.</summary>
    public ulong Took { get; private set; }

    public void Begin()
    {
        (begun, last, there, rest, frames, row, done) = (0, 0, 0, 0, 0, 0, false);
        (Share, Lacked, Took) = (0, "", 0);
    }

    public bool Done()
    {
        if (done) return true;
        var now = Time.GetTicksMsec();
        var took = last == 0 ? 0 : now - last;
        last = now;
        // (Putting the lane together is one long frame, before the second time of asking; and a new day's snapshot comes with the next frame or two.)
        if (++frames < 3) { begun = now; return false; }
        var (stands, face) = on.Met();
        var (inside, all, idle) = on.People();
        var (lane, hud) = (on.Lane(), on.Hud());
        if (!stands) there = 0;
        else if (there == 0) there = now;
        var faced = face || there > 0 && now - there > ForAFace;
        // Met and Hud already require a published day. An empty lane has no figures to build.
        var everybody = idle && inside >= all;
        Share = Math.Max(Share, (all > 0 ? 0.5f * Math.Min(1, inside / (float)all) : 0) + (lane ? 0.15f : 0) + (stands && faced ? 0.15f : 0) + (hud ? 0.15f : 0));
        var lacks = !stands ? "the person" : !faced ? "their picture" : !everybody ? $"everybody ({inside} of {all} are in)" : !lane ? "the lane" : !on.Light() ? "the light" : !hud ? "the HUD" : "";
        row = took < Short ? row + 1 : 0;
        if (lacks != "") rest = 0;
        else if (rest == 0) (rest, row) = (now, 0);
        if (lacks == "" ? row < InARow && now - rest < Calm : now - begun < Broken) return false;
        (done, Share, Lacked, Took) = (true, 1, lacks, now - begun);
        GD.Print($"Start: ready after {Took / 1000.0:0.0} s{(lacks == "" ? "" : $", without {lacks}")}{(row < InARow ? ", its frames still long" : "")}");
        return true;
    }
}
