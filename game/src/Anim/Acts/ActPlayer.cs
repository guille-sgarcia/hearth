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
    OneShots.Shot? _hold, _over;
    int _move = -1;
    float _left, _aside, _asideLeft;
    string _asideFace = "";
    bool _begun;
    /// <summary>A job in steps: when each ends (seconds in), and how far in it is.</summary>
    float[] _ends = [];
    float _in;
    /// <summary>The shortest a step may be drawn (seconds); one with less is left out.</summary>
    const float ShortestStep = 0.85f;

    public ActPlayer(int seed) { _rng = new Random(seed); }

    /// <summary>The seconds until they are down on what they lie on to do it.</summary>
    float _lying;

    /// <summary>What the body is at (null: nothing in particular).</summary>
    public Act? Act { get; private set; }
    /// <summary>The seconds there are for the act from here on (not known: a job in steps takes its time over them).</summary>
    public float Left = float.NaN;
    /// <summary>How fit the body is, 0..1: how quick a belt or a repetition goes, and whether a move is done as a beginner does it.</summary>
    public float Fit = 0.5f;
    /// <summary>How worn out by it they are, 0..1: it goes slower toward the end.</summary>
    public float Worn;
    /// <summary>The body is a child's: a step over something is climbed (a clip's ", small", where it has one).</summary>
    public bool Small;
    /// <summary>
    /// The move there is to be at and how far on that is (0..1; less than nothing: it goes round by itself), where whoever
    /// moves the body about has both on one clock (null: the act takes its own time).
    /// </summary>
    public (string Move, float Round)? Led;
    /// <summary>On a belt, and how fast that goes under the feet now (m/s).</summary>
    public bool OnBelt => _begun && _hold is { Leaving: 0, Clip.Belt: > 0 };
    public float Belt { get; private set; }
    /// <summary>How far round its loop the move under way is (0..1).</summary>
    public float Round => _hold is { } hold ? hold.Clip.Stays ? MathF.Min(1, hold.Time / hold.Clip.Seconds) : hold.Time / hold.Clip.Seconds + hold.Phase - MathF.Floor(hold.Time / hold.Clip.Seconds + hold.Phase) : 0;
    /// <summary>How long they have been at the act (seconds), and how much of the time there is for it has gone (0..1).</summary>
    float _spent;
    public float Done => float.IsNaN(Left) ? MathF.Min(1, _spent / 12) : _spent / MathF.Max(0.1f, _spent + MathF.Max(0, Left));
    /// <summary>How much of what they eat is gone (0..1): less with each bite, and nothing left at the end.</summary>
    public float Eaten { get; private set; }
    float _bite;
    /// <summary>The gesture over the move, and how far on that is (0..1; "": none).</summary>
    public (string Clip, float Round) Over => _over is { Leaving: 0 } over && over.Time < over.Clip.Seconds ? (over.Clip.Name, over.Time / over.Clip.Seconds) : ("", 0);
    /// <summary>The move under way ("": none).</summary>
    public string Move => _begun && Act is { } act && _move >= 0 ? act.Moves[_move].Clip : "";
    /// <summary>The things the move under way is done with.</summary>
    public string[] With { get; private set; } = [];
    /// <summary>They are in the hands just now (put down or not taken yet: no).</summary>
    public bool Has => _lying <= 0 && (_hold is not { } hold || Round >= hold.Clip.Has && Round <= hold.Clip.Lets);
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
        _spent = _bite = Eaten = 0;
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
        _lying -= dt;
        float quick = (0.8f + 0.4f * Fit) * (1 - 0.22f * Worn);
        float want = OnBelt && ready ? _hold!.Clip.Belt * quick : 0;
        Belt += Math.Clamp(want - Belt, -2.4f * dt, 1.4f * dt);
        if (Led is null && _hold is { } going && going.Clip.Body is not null) going.Rate = quick;
        if (Act is not { Still: false } act || !ready) { if (_begun) Stop(0.3f); return; }
        if (!_begun)
        {
            _begun = true;
            _aside = Wait(act) * 0.6f;
            if (act.InOrder) Plan(act);
            if (Led is null) Next(act, shots, 0.4f);
            if (act.Opening is { } opening) { var clip = ActClips.For(opening); shots.Play(clip); _aside += clip.Seconds; }
        }
        if (Led is { } led)
        {
            if (_hold is { Leaving: > 0 }) _move = -1;
            int at = At(act, led.Move);
            if (at < 0) { if (_begun) Stop(0.3f); return; }
            if (at != _move) Next(act, shots, _move < 0 ? 0.25f : 0.3f, at);
            // (Led through a step, as off a saddle, the hands are wanted: an aside begun before it is let go of.)
            if (led.Round >= 0 && _over is { } over) { over.End(0.25f); _over = null; _asideLeft = 0; }
            if (led.Round >= 0) (_hold!.Time, _hold.Rate) = (Math.Clamp(led.Round, 0, 1) * _hold.Clip.Seconds, 0);
            else _hold!.Rate = 1;
            if (led.Round >= 0) return;
            _left = 1;
        }
        _spent += dt;
        if (_bite > 0 && (_bite -= dt) <= 0) Eaten = MathF.Max(Eaten, MathF.Min(1, Done + 0.12f));
        if (Done > 0.88f) Eaten = MathF.Min(1, Eaten + dt);
        // (Cancelled from under it: begin the loop again.)
        if (_hold is { Leaving: > 0 }) { _move = -1; Next(act, shots, 0.4f); }
        _left -= dt;
        if (act.InOrder) { _in += dt; if (_in >= _ends[_move]) Next(act, shots, 0.45f); }
        else if (_left <= 0) Next(act, shots, 0.6f);
        if (_asideLeft > 0) _asideLeft -= dt;
        _aside -= dt;
        if (_aside > 0 || act.Asides.Length == 0) return;
        if (talking || shots.Gesturing) { _aside = 0.5f; return; }
        var aside = act.Asides[Fitting(act)];
        // (Nothing to do with what is in hand just now: later.)
        if (!Hearth.Core.Sim.Acts.Fits(aside.Clip, With)) { _aside = 2; return; }
        var shot = ActClips.For(aside.Clip);
        _over = shots.Play(shot, 1, 0.3f, 0.35f);
        // (On the fork as that leaves the plate.)
        if (aside.Clip is "fork bite" or "bite") _bite = shot.Seconds * 0.14f;
        _asideFace = aside.Face; _asideLeft = aside.Face.Length > 0 ? shot.Seconds * 0.85f : 0;
        _aside = shot.Seconds + Wait(act);
    }

    /// <summary>The step the clock is in.</summary>
    int Step(Act act)
    {
        int i = 0;
        while (i < act.Moves.Length - 1 && _in >= _ends[i]) i++;
        return i;
    }

    // (Each by itself: what a lambda in Step takes with it would be made anew every frame, for everyone.)
    static int At(Act act, string move)
    {
        for (int i = 0; i < act.Moves.Length; i++) if (act.Moves[i].Clip == move) return i;
        return -1;
    }

    int Fitting(Act act) => Pick(act.Asides.Length, i => Hearth.Core.Sim.Acts.Fits(act.Asides[i].Clip, With) ? act.Asides[i].Weight : 0);

    float Wait(Act act) => (float)(act.Every * (0.6 + 0.8 * _rng.NextDouble()));

    int Pick(int count, Func<int, double> weight)
    {
        double total = 0;
        for (int i = 0; i < count; i++) total += weight(i);
        double at = _rng.NextDouble() * total;
        for (int i = 0; i < count; i++) if ((at -= weight(i)) < 0) return i;
        return count - 1;
    }

    /// <summary>Share the time out over the steps by their weights; the slightest go first where there is not enough for all.</summary>
    void Plan(Act act)
    {
        var share = Shares(act, float.IsNaN(Left) ? 0 : Left);
        _ends = new float[share.Length]; _in = 0;
        float end = 0;
        for (int i = 0; i < share.Length; i++) _ends[i] = end += share[i];
        // (The last goes on until the body leaves.)
        for (int i = share.Length - 1; i >= 0; i--) { _ends[i] = float.PositiveInfinity; if (share[i] > 0) break; }
    }

    /// <summary>
    /// The least time a step is worth drawing in: a loop its shortest; one gone through once (a door opened, a receiver lifted) what it takes
    /// drawn at its quickest, or the fridge stood open by itself.
    /// </summary>
    static float Least(ActMove move)
    {
        var clip = ActClips.For(move.Clip);
        return clip.Stays ? clip.Seconds / Quickest : ShortestStep;
    }
    const float Quickest = 1.8f;

    /// <summary>
    /// The seconds each step gets of <paramref name="seconds"/> (0 or less: not known, about two and a half a step); 0 for one left out.
    /// One with too little takes what it needs from those that have more; only where there is not enough for all is one left out.
    /// </summary>
    public static float[] Shares(Act act, float seconds)
    {
        var moves = act.Moves; var share = new float[moves.Length];
        if (seconds <= 0) seconds = moves.Length * 2.5f;
        for (int i = 0; i < share.Length; i++) share[i] = (float)moves[i].Weight;
        // Which are kept: the slightest go first, until what is left fits.
        while (true)
        {
            float need = 0; int kept = 0, least = -1;
            for (int i = 0; i < share.Length; i++) if (share[i] > 0) { need += Least(moves[i]); kept++; if (least < 0 || share[i] < share[least]) least = i; }
            if (kept <= 1 || need <= seconds) break;
            share[least] = 0;
        }
        // And shared out by weight, those that would have less than they need given just that.
        var given = new float[share.Length];
        while (true)
        {
            float sum = 0, free = seconds; bool more = false;
            for (int i = 0; i < share.Length; i++) { free -= given[i]; if (share[i] > 0 && given[i] == 0) sum += share[i]; }
            for (int i = 0; i < share.Length; i++)
                if (share[i] > 0 && given[i] == 0 && share[i] / sum * free is var part && part < Least(moves[i]) - 1e-4f && sum > share[i]) { given[i] = Least(moves[i]); more = true; break; }
            if (more) continue;
            for (int i = 0; i < share.Length; i++) if (share[i] > 0 && given[i] == 0) given[i] = share[i] / sum * free;
            return given;
        }
    }

    void Next(Act act, OneShots shots, float fade, int to = -1)
    {
        _left = 6 + 4 * (float)_rng.NextDouble();
        int next = to >= 0 ? to : act.InOrder ? Step(act) : _move < 0 || act.Moves.Length == 1 ? Pick(act.Moves.Length, i => act.Moves[i].Weight) : (_move + 1) % act.Moves.Length;
        // (One of no weight is only for whoever leads them through it.)
        for (int i = 0; to < 0 && act.Moves[next].Weight <= 0 && i < act.Moves.Length; i++) next = (next + 1) % act.Moves.Length;
        if (next == _move) return;
        _move = next;
        var clip = Small && ActClips.All.TryGetValue(act.Moves[next].Clip + ", small", out var small) ? small : ActClips.For(act.Moves[next].Clip, Fit);
        // (The old one stays under the new until that is wholly in, or the arms would drop between the two.)
        var old = _hold;
        _hold = shots.Hold(clip, 1, fade, act.Loose, (float)_rng.NextDouble() * (act.Loose ? 1 : 0));
        // (A step gone through once is drawn over the time it has.)
        if (clip.Stays && act.InOrder && !float.IsInfinity(_ends[next])) _hold.Rate = Math.Clamp(clip.Seconds / MathF.Max(0.1f, _ends[next] - _in), 0.6f, Quickest);
        old?.Release(fade * 2.5f);
        With = act.Moves[next].With;
        // (A racked bar stays in its rack until they lie under it.)
        if ((old is null or { Leaving: > 0 }) && clip.Body is { Bear: Bear.Back }) _lying = fade;
    }
}
