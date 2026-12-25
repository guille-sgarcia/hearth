using System;
using Hearth.Core.Sim;

namespace Hearth.Anim;

/// <summary>
/// Plays an <see cref="Act"/> on a body: the opening, the moves in turn (each a loop held for a while, the next faded in over
/// it), and the asides over them, with the tool in hand and the face of each. Godot-free; <see cref="Step"/> once a frame.
/// </summary>
public sealed class ActPlayer
{
    readonly Random _rng;
    OneShots.Shot? _hold;
    int _move = -1;
    float _left, _aside, _asideLeft, _weight;
    string _asideFace = "";
    bool _begun;

    public ActPlayer(int seed) { _rng = new Random(seed); }

    /// <summary>What the body is at (null: nothing in particular).</summary>
    public Act? Act { get; private set; }
    /// <summary>The things the move under way is done with.</summary>
    public string[] With { get; private set; } = [];
    /// <summary>The face to show ("": the mood's own).</summary>
    public string Face => _asideLeft > 0 ? _asideFace : _begun && Act is { } act ? act.Face : "";
    /// <summary>The hands are taken: no gesture of the body's own comes over it.</summary>
    public bool Busy => _begun && Act is { Loose: false, Still: false };
    /// <summary>The body does something of its own accord here (its idle habits are the act's).</summary>
    public bool Leads => _begun && Act is { Still: false };

    public void Play(Act? act)
    {
        if (ReferenceEquals(act, Act)) return;
        Act = act;
        Stop(0.4f);
    }

    void Stop(float fade)
    {
        _hold?.Release(fade);
        _hold = null;
        _move = -1; _begun = false; _asideLeft = 0;
        With = [];
    }

    /// <summary>
    /// One frame. <paramref name="ready"/>: the body is where the act is done (on its feet at the piece, or down on the seat);
    /// until then, and once it leaves, nothing plays. <paramref name="talking"/>: gestures of talk have the hands, so no asides.
    /// </summary>
    public void Step(float dt, OneShots shots, bool ready, bool talking = false)
    {
        if (dt <= 0) return;
        if (Act is not { Still: false } act || !ready) { if (_begun) Stop(0.3f); return; }
        if (!_begun)
        {
            _begun = true;
            _aside = Wait(act) * 0.6f;
            Next(act, shots, 0.4f);
            if (act.Opening is { } opening) { var clip = ActClips.For(opening); shots.Play(clip); _aside += clip.Seconds; }
        }
        // (Cancelled from under it: begin the loop again.)
        if (_hold is { Leaving: > 0 }) { _move = -1; Next(act, shots, 0.4f); }
        _left -= dt;
        if (_left <= 0) Next(act, shots, 0.6f);
        if (_asideLeft > 0) _asideLeft -= dt;
        _aside -= dt;
        if (_aside > 0 || act.Asides.Length == 0) return;
        if (talking || shots.Gesturing) { _aside = 0.5f; return; }
        var aside = act.Asides[Pick(act.Asides.Length, i => Hearth.Core.Sim.Acts.Fits(act.Asides[i].Clip, With) ? act.Asides[i].Weight : 0)];
        // (Nothing to do with what is in hand just now: later.)
        if (!Hearth.Core.Sim.Acts.Fits(aside.Clip, With)) { _aside = 2; return; }
        var shot = ActClips.For(aside.Clip);
        shots.Play(shot, 1, 0.3f, 0.35f);
        _asideFace = aside.Face; _asideLeft = aside.Face.Length > 0 ? shot.Seconds * 0.85f : 0;
        _aside = shot.Seconds + Wait(act);
    }

    float Wait(Act act) => (float)(act.Every * (0.6 + 0.8 * _rng.NextDouble()));

    int Pick(int count, Func<int, double> weight)
    {
        double total = 0;
        for (int i = 0; i < count; i++) total += weight(i);
        double at = _rng.NextDouble() * total;
        for (int i = 0; i < count; i++) if ((at -= weight(i)) < 0) return i;
        return count - 1;
    }

    void Next(Act act, OneShots shots, float fade)
    {
        _left = 6 + 4 * (float)_rng.NextDouble();
        int next = _move < 0 || act.Moves.Length == 1 ? Pick(act.Moves.Length, i => act.Moves[i].Weight) : (_move + 1) % act.Moves.Length;
        if (next == _move) return;
        _move = next;
        var clip = ActClips.For(act.Moves[next].Clip);
        // (The old one stays under the new until that is wholly in, or the arms would drop between the two.)
        var old = _hold;
        _hold = shots.Hold(clip, 1, fade, act.Loose, (float)_rng.NextDouble() * (act.Loose ? 1 : 0));
        old?.Release(fade * 2.5f);
        With = act.Moves[next].With;
    }
}
