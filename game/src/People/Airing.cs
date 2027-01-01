using System;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// The cover of a bed while that is made: taken up by its near edge and thrown, so that air runs under it to the far side, and
/// the creases it lay in smoothed out by the hands. Heights over the bed as made, by place in the bed's own frame; nothing is
/// left of it once they are done. No engine calls.
/// </summary>
public sealed class Airing
{
    /// <summary>How long the air takes to run a metre under it (seconds), how wide the hands lift it, and how far off it still rises.</summary>
    const float Runs = 0.30f, Wide = 0.62f, Far = 2.1f;
    /// <summary>The creases it is found in (metres), and how wide the hands smooth them.</summary>
    const float Creased = 0.017f, Palm = 0.24f;
    /// <summary>How high the hands had it, each sixtieth of a second back.</summary>
    readonly float[] _was = new float[64];
    int _now;
    float _owed, _in, _fell;
    Vector2 _at, _way, _side;
    bool _taken;
    /// <summary>How creased it is still, over the bed in a coarse grid: 1 as found.</summary>
    const int Cols = 12, Rows = 14;
    readonly float[] _rough = new float[Cols * Rows];
    float _x0, _dx, _z0, _dz;

    public Airing() => Array.Fill(_rough, 1);

    /// <summary>One frame; false where nothing of it is to be seen any more, and nothing was.</summary>
    public bool Step(Duvet duvet, string move, float round, float done, bool over, Vector3 left, Vector3 right, Vector2 way, float dt)
    {
        (_x0, _dx, _z0, _dz) = (duvet.Left, (duvet.Right - duvet.Left) / (Cols - 1), duvet.Start, duvet.Long / (Rows - 1));
        // (It is found a little untidy, not made so: it comes up while they walk up to it.)
        _in = MathF.Min(1, _in + dt / 0.5f);
        Vector3 l = duvet.In(left), r = duvet.In(right);
        bool held = move == "throw cover" && round is > ActClips.Takes and < ActClips.Lands;
        float high = 0;
        if (held)
        {
            var on = new Vector3(duvet.Bed.Head.X + way.X, 0, duvet.Bed.Head.Y + way.Y);
            var to = duvet.In(on);
            (_at, _way) = (new Vector2((l.X + r.X) / 2, (l.Z + r.Z) / 2), new Vector2(to.X, to.Z).Normalized());
            _side = new Vector2(_way.Y, -_way.X);
            _taken = true;
            // (From the moment it is taken: a fist's height over the cover is no lift yet.)
            float ease = Math.Clamp((round - ActClips.Takes) / 0.1f, 0, 1) * Math.Clamp((ActClips.Lands - round) / 0.08f, 0, 1);
            high = MathF.Max(0, (l.Y + r.Y) / 2 - duvet.Top - 0.02f) * ease;
        }
        _owed += dt;
        for (; _owed >= 1 / 60f; _owed -= 1 / 60f) _was[_now = (_now + 1) % _was.Length] = high;
        if (dt > 0) Smooth(l, r, move == "smooth sheet", dt);
        // (Whatever they have not come to is gone by the time they turn away.)
        if (over || done > 0.8f) _fell = MathF.Min(1, _fell + dt / 0.5f);
        return dt > 0 || _in < 1;
    }

    void Smooth(Vector3 l, Vector3 r, bool palms, float dt)
    {
        for (int z = 0; z < Rows; z++)
            for (int x = 0; x < Cols; x++)
            {
                ref float rough = ref _rough[z * Cols + x];
                float px = _x0 + x * _dx, pz = _z0 + z * _dz;
                // (The throw takes the worst out of it as the air goes by.)
                if (_taken) rough = MathF.Min(rough, 1 - 2.2f * Lift(px, pz));
                rough = MathF.Max(rough, 0);
                if (!palms) continue;
                float near = MathF.Min((px - l.X) * (px - l.X) + (pz - l.Z) * (pz - l.Z), (px - r.X) * (px - r.X) + (pz - r.Z) * (pz - r.Z));
                rough *= MathF.Exp(-9 * dt * MathF.Exp(-near / (Palm * Palm)));
            }
    }

    /// <summary>How far the air has it off the bed at a place.</summary>
    float Lift(float x, float z)
    {
        if (!_taken) return 0;
        var off = new Vector2(x, z) - _at;
        float into = off.Dot(_way), aside = off.Dot(_side);
        float ahead = MathF.Max(0, into), back = ahead * Runs * 60;
        int i = (int)back;
        if (i >= _was.Length - 1) return 0;
        float a = _was[(_now - i + _was.Length * 2) % _was.Length], b = _was[(_now - i - 1 + _was.Length * 2) % _was.Length];
        float high = a + (b - a) * (back - i);
        // (As high beyond the hands as at them for a little: the air bellies it out. Then it runs out.)
        float still = MathF.Max(0, 1 - ahead / Far);
        return high * still * MathF.Exp(-aside * aside / (Wide * Wide));
    }

    /// <summary>How much higher than made it is there.</summary>
    public float At(float x, float z)
    {
        float u = Math.Clamp((x - _x0) / _dx, 0, Cols - 1.001f), v = Math.Clamp((z - _z0) / _dz, 0, Rows - 1.001f);
        int i = (int)v * Cols + (int)u; u -= (int)u; v -= (int)v;
        float rough = (_rough[i] * (1 - u) + _rough[i + 1] * u) * (1 - v) + (_rough[i + Cols] * (1 - u) + _rough[i + Cols + 1] * u) * v;
        float crease = MathF.Sin(x * 11 + 2.3f * MathF.Sin(z * 4.1f + 0.7f)) * MathF.Sin(z * 9 + 1.7f * MathF.Sin(x * 5.3f)) + 0.5f * MathF.Sin(x * 23 - z * 17);
        return Lift(x, z) + Creased * _in * (1 - _fell) * rough * (0.9f + crease);
    }
}
