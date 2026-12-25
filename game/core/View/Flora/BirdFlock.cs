using System;
using System.Collections.Generic;

namespace Hearth.Core.View.Flora;

/// <summary>A place a bird will sit: a ridge, a lantern, a hedge, a branch, or the grass.</summary>
public readonly record struct Perch(double X, double Y, double Z, bool Ground);

public enum BirdDoing { Sit, Peck, Fly, Away }

/// <summary>One small bird: where it is, which way it faces, and what its wings are doing.</summary>
public sealed class Bird
{
    public double X, Y, Z, Yaw, Pitch;
    public BirdDoing Doing;
    /// <summary>0 wings shut, 1 beating.</summary>
    public double Flap;
    /// <summary>The peck or the look about, 0 to 1.</summary>
    public double Bob;
    public int At = -1;
    internal double Wait, T, Span, Lift;
    internal (double X, double Y, double Z) From, To;
    public int Coat;
}

/// <summary>
/// The lane's small birds. They sit about, peck at the grass and change places now and then; when someone walks up they
/// go up together and come down somewhere clear. Seeded and stepped by the picture's clock: it only draws, and the sim
/// never hears of it.
/// </summary>
public sealed class BirdFlock
{
    /// <summary>How near someone may come before a bird on the ground goes, and one off it.</summary>
    public const double Shy = 3.2, ShyUp = 1.9;
    const double Speed = 6.5;

    readonly IReadOnlyList<Perch> _perches;
    readonly bool[] _taken;
    Dice _dice;
    public IReadOnlyList<Bird> Birds => _birds;
    readonly List<Bird> _birds = new();

    /// <summary>How many times birds have been put up (a picture and a sound may want to know).</summary>
    public int Scares { get; private set; }

    public BirdFlock(IReadOnlyList<Perch> perches, int count, long seed)
    {
        _perches = perches;
        _taken = new bool[perches.Count];
        _dice = new Dice(seed);
        for (var i = 0; i < count; i++)
        {
            var bird = new Bird { Coat = _dice.Pick(3) };
            _birds.Add(bird);
            var at = Free(bird, null);
            if (at < 0) { bird.Doing = BirdDoing.Away; continue; }
            Land(bird, at);
        }
    }

    void Land(Bird bird, int at)
    {
        var p = _perches[at];
        bird.At = at;
        _taken[at] = true;
        (bird.X, bird.Y, bird.Z) = (p.X, p.Y, p.Z);
        bird.Doing = p.Ground ? BirdDoing.Peck : BirdDoing.Sit;
        bird.Flap = 0;
        bird.Pitch = 0;
        bird.Wait = _dice.Range(6, 28);
        bird.Yaw = _dice.Range(0, Math.Tau);
    }

    static double Nearest(double x, double z, IReadOnlyList<(double X, double Z)>? people)
    {
        var best = double.MaxValue;
        if (people != null) foreach (var (px, pz) in people) best = Math.Min(best, (px - x) * (px - x) + (pz - z) * (pz - z));
        return Math.Sqrt(best);
    }

    /// <summary>A free perch nobody is near: one not far off if there is one.</summary>
    int Free(Bird bird, IReadOnlyList<(double X, double Z)>? people)
    {
        var best = -1;
        var cost = double.MaxValue;
        for (var tries = 0; tries < 14; tries++)
        {
            var i = _dice.Pick(Math.Max(1, _perches.Count));
            if (i >= _perches.Count || _taken[i]) continue;
            var p = _perches[i];
            if (Nearest(p.X, p.Z, people) < Shy * 1.6) continue;
            var way = Math.Sqrt((p.X - bird.X) * (p.X - bird.X) + (p.Z - bird.Z) * (p.Z - bird.Z));
            if (bird.At >= 0 || bird.Doing == BirdDoing.Fly) { if (way < cost && way > 3) (best, cost) = (i, way); }
            else return i;
        }
        return best;
    }

    void Go(Bird bird, IReadOnlyList<(double X, double Z)>? people, bool scared)
    {
        var to = Free(bird, people);
        if (to < 0) { bird.Wait = 1; return; }
        if (bird.At >= 0) _taken[bird.At] = false;
        _taken[to] = true;
        bird.At = to;
        var p = _perches[to];
        bird.From = (bird.X, bird.Y, bird.Z);
        bird.To = (p.X, p.Y, p.Z);
        var way = Math.Sqrt(Math.Pow(p.X - bird.X, 2) + Math.Pow(p.Y - bird.Y, 2) + Math.Pow(p.Z - bird.Z, 2));
        bird.T = 0;
        bird.Span = Math.Max(0.6, way / (Speed * (scared ? 1.35 : 1)));
        bird.Lift = Math.Min(3.5, (scared ? 1.6 : 0.7) + way * 0.09);
        bird.Doing = BirdDoing.Fly;
    }

    /// <summary>Move on <paramref name="dt"/> seconds, with people where they are. <paramref name="about"/> false (night, a storm): they stay at roost and are hidden.</summary>
    public void Step(double dt, IReadOnlyList<(double X, double Z)> people, bool about = true)
    {
        dt = Math.Clamp(dt, 0, 0.1);
        var scared = false;
        foreach (var bird in _birds)
        {
            if (bird.Doing == BirdDoing.Away)
            {
                if (!about) continue;
                var at = Free(bird, people);
                if (at >= 0) Land(bird, at);
                continue;
            }
            if (!about && bird.Doing != BirdDoing.Fly)
            {
                if (bird.At >= 0) _taken[bird.At] = false;
                bird.At = -1;
                bird.Doing = BirdDoing.Away;
                continue;
            }
            if (bird.Doing == BirdDoing.Fly)
            {
                bird.T = Math.Min(1, bird.T + dt / bird.Span);
                var t = bird.T;
                var ease = t * t * (3 - 2 * t);
                var up = Math.Sin(Math.PI * Math.Pow(t, 0.75)) * bird.Lift;
                double x = bird.From.X + (bird.To.X - bird.From.X) * ease, z = bird.From.Z + (bird.To.Z - bird.From.Z) * ease;
                var y = bird.From.Y + (bird.To.Y - bird.From.Y) * ease + up;
                double dx = bird.To.X - bird.From.X, dz = bird.To.Z - bird.From.Z;
                bird.Yaw = Math.Atan2(dx, dz);
                var rise = dt > 0 ? (y - bird.Y) / dt : 0;
                bird.Pitch = Math.Clamp(rise * 0.12, -0.7, 0.8);
                (bird.X, bird.Y, bird.Z) = (x, y, z);
                bird.Flap = t > 0.9 ? 0.7 : rise < -0.4 ? 0.35 : 1;
                if (t >= 1) { var yaw = bird.Yaw; Land(bird, bird.At); bird.Yaw = yaw; }
                continue;
            }
            var ground = bird.Doing == BirdDoing.Peck;
            // (Up on a roof or a lantern nobody walks near.)
            if (bird.Y < 2.2 && Nearest(bird.X, bird.Z, people) < (ground ? Shy : ShyUp))
            {
                Go(bird, people, true);
                if (bird.Doing == BirdDoing.Fly) scared = true;
                continue;
            }
            bird.Wait -= dt;
            var beat = bird.Wait * (ground ? 1.9 : 0.7) + bird.Coat;
            bird.Bob = Math.Max(0, Math.Sin(beat * 2.2) * Math.Sin(beat * 0.63 + 1));
            if (ground && bird.Bob <= 0 && _dice.Next() < dt * 0.6) bird.Yaw += _dice.Range(-0.9, 0.9);
            if (bird.Wait <= 0) Go(bird, people, false);
        }
        if (scared) Scares++;
    }
}
