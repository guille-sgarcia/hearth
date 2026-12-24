using System;
using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>
/// The animation tree's state layer: one state plays, the ones it left fade out while they keep
/// running (each keeps its own clock), and the weights always add to one. A fade is eased (smoothstep),
/// so a crossfade starts and lands softly, and one cut short by the next turns about softly too.
/// </summary>
public sealed class Mixer<TState> where TState : notnull
{
    public sealed class Entry
    {
        public required TState State;
        /// <summary>Its share before they are made to add to one, on its way to 1 (playing) or 0 (left), and how fast it is going.</summary>
        public float Fade, Going;
        /// <summary>The fade it is on: from what share, how fast that was going, to what, how long, and how far in.</summary>
        internal float From, Start, To, Seconds, At;
        /// <summary>Seconds since this state started playing.</summary>
        public float Time;
        /// <summary>The eased, normalised weight this frame.</summary>
        public float Weight;
    }

    readonly List<Entry> _entries = new();
    /// <summary>The states in the mix (a list, not an interface: walked every frame without an enumerator on the heap).</summary>
    public List<Entry> Entries => _entries;
    public TState Current { get; private set; }

    public Mixer(TState start)
    {
        Current = start;
        _entries.Add(new Entry { State = start, Fade = 1, To = 1, Weight = 1 });
    }

    /// <summary>Crossfade to <paramref name="state"/> over <paramref name="seconds"/>; 0 cuts.</summary>
    public void Play(TState state, float seconds)
    {
        if (EqualityComparer<TState>.Default.Equals(state, Current)) return;
        Current = state;
        Entry? found = null;
        foreach (var e in _entries)
        {
            if (EqualityComparer<TState>.Default.Equals(e.State, state)) found = e;
            else Send(e, 0, seconds);
        }
        if (found is null)
        {
            found = new Entry { State = state, Fade = 0 };
            _entries.Add(found);
        }
        // (A state coming back mid-fade picks up from where it was, and keeps its clock.)
        Send(found, 1, seconds);
        if (seconds <= 0)
        {
            _entries.Clear();
            found.Fade = 1; found.Going = 0;
            found.Time = 0;
            _entries.Add(found);
        }
        Normalise();
    }

    public void Tick(float dt)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            e.Time += dt;
            if (e.Seconds > 0)
            {
                e.At = MathF.Min(e.Seconds, e.At + dt);
                float u = e.At / e.Seconds, u2 = u * u, u3 = u2 * u, start = e.Start * e.Seconds;
                e.Fade = MathF.Max(0, (2 * u3 - 3 * u2 + 1) * e.From + (u3 - 2 * u2 + u) * start + (3 * u2 - 2 * u3) * e.To);
                e.Going = ((6 * u2 - 6 * u) * (e.From - e.To) + (3 * u2 - 4 * u + 1) * start) / e.Seconds;
                if (e.At >= e.Seconds) { e.Fade = e.To; e.Going = 0; e.Seconds = 0; }
            }
            if (e.Fade <= 0 && e.To == 0 && e.Seconds == 0 && !EqualityComparer<TState>.Default.Equals(e.State, Current)) _entries.RemoveAt(i);
        }
        Normalise();
    }

    /// <summary>
    /// Start one toward 0 or 1 from where it is and as it is going: from rest that is a smoothstep, and one that is turned
    /// about on the way eases round (with only its share kept, every change of mind jolted the body).
    /// </summary>
    static void Send(Entry e, float to, float seconds)
    {
        if (seconds <= 0) { e.Fade = to; e.Going = 0; e.Seconds = 0; e.To = to; return; }
        if (e.To == to && e.Seconds == 0 && e.Fade == to) return;
        e.From = e.Fade; e.Start = e.Going; e.To = to; e.Seconds = seconds; e.At = 0;
    }

    void Normalise()
    {
        float sum = 0;
        foreach (var e in _entries) { e.Weight = e.Fade; sum += e.Weight; }
        if (sum <= 1e-6f)
        {
            foreach (var e in _entries) e.Weight = EqualityComparer<TState>.Default.Equals(e.State, Current) ? 1 : 0;
            return;
        }
        foreach (var e in _entries) e.Weight /= sum;
    }

    /// <summary>The current state's weight (1 once its fade is done).</summary>
    public float WeightOf(TState state)
    {
        foreach (var e in _entries) if (EqualityComparer<TState>.Default.Equals(e.State, state)) return e.Weight;
        return 0;
    }

    public bool Settled => _entries.Count == 1;

    public static float Smooth(float x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }
}

/// <summary>A 1-D blend space: clips placed along a parameter (a speed); the two either side of it share the weight.</summary>
public sealed class BlendSpace1D
{
    public readonly (float At, Clip Clip)[] Points;

    public BlendSpace1D(params (float At, Clip Clip)[] points)
    {
        Points = points;
        Array.Sort(Points, (a, b) => a.At.CompareTo(b.At));
    }

    /// <summary>Each point's weight at <paramref name="x"/> (clamped at the ends); they add to one.</summary>
    public float[] Weights(float x)
    {
        var w = new float[Points.Length];
        if (Points.Length == 0) return w;
        if (x <= Points[0].At) { w[0] = 1; return w; }
        if (x >= Points[^1].At) { w[^1] = 1; return w; }
        for (int i = 0; i < Points.Length - 1; i++)
        {
            if (x >= Points[i + 1].At) continue;
            float u = (x - Points[i].At) / (Points[i + 1].At - Points[i].At);
            w[i] = 1 - u;
            w[i + 1] = u;
            break;
        }
        return w;
    }

    /// <summary>Every clip at the same phase, weighted, into <paramref name="into"/>.</summary>
    public void Sample(float x, float phase, PoseDelta into, float weight = 1)
    {
        int n = Points.Length;
        if (n == 0) return;
        if (x <= Points[0].At) { Points[0].Clip.Sample(phase, into, weight); return; }
        if (x >= Points[n - 1].At) { Points[n - 1].Clip.Sample(phase, into, weight); return; }
        int k = 0;
        while (x >= Points[k + 1].At) k++;
        float u = (x - Points[k].At) / (Points[k + 1].At - Points[k].At);
        if (u < 1) Points[k].Clip.Sample(phase, into, (1 - u) * weight);
        if (u > 0) Points[k + 1].Clip.Sample(phase, into, u * weight);
    }
}

/// <summary>
/// One-shot clips layered over the base (gestures, nods, a stretch): each plays once at its own
/// length, fading in and out at its ends, and is dropped when it is done.
/// </summary>
public sealed class OneShots
{
    public sealed class Shot
    {
        public required Clip Clip;
        public float Time;
        public float Weight = 1;
        public float FadeIn = 0.25f, FadeOut = 0.35f;
        public float Envelope => Math.Min(Mixer<int>.Smooth(Time / Math.Max(1e-3f, FadeIn)), Mixer<int>.Smooth((Clip.Seconds - Time) / Math.Max(1e-3f, FadeOut)));
    }

    readonly List<Shot> _shots = new();
    public IReadOnlyList<Shot> Playing => _shots;
    public bool Busy => _shots.Count > 0;

    public Shot Play(Clip clip, float weight = 1, float fadeIn = 0.25f, float fadeOut = 0.35f)
    {
        var s = new Shot { Clip = clip, Weight = weight, FadeIn = MathF.Min(fadeIn, clip.Seconds * 0.5f), FadeOut = MathF.Min(fadeOut, clip.Seconds * 0.5f) };
        _shots.Add(s);
        return s;
    }

    public void Tick(float dt)
    {
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            _shots[i].Time += dt;
            if (_shots[i].Time >= _shots[i].Clip.Seconds) _shots.RemoveAt(i);
        }
    }

    /// <summary>Fade every shot out now (the body has to do something else).</summary>
    public void Cancel(float fade = 0.2f)
    {
        foreach (var s in _shots)
        {
            float left = s.Clip.Seconds - s.Time;
            if (left > fade) { s.Time = s.Clip.Seconds - fade; s.FadeOut = fade; }
        }
    }

    public void Sample(PoseDelta into, float weight = 1)
    {
        foreach (var s in _shots) s.Clip.Sample(s.Time / s.Clip.Seconds, into, s.Weight * s.Envelope * weight);
    }

    public void Clear() => _shots.Clear();
}
