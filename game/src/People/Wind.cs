using System;
using Godot;

namespace Hearth.People;

/// <summary>
/// The lane's wind as people feel it (port of src/view/wind.ts). One breeze over the street:
/// a slowly wandering direction, a steady strength the view sets from the weather, and gusts.
/// The view calls <see cref="Stir"/> once a frame (default: a calm breeze, as on a clear day);
/// hair and hems read <see cref="Now"/> scaled by each person's <see cref="Person.Shelter"/>.
/// </summary>
public static class Wind
{
    /// <summary>Steady wind (m/s) for each kind of weather.</summary>
    public static float BaseFor(string weather) => weather switch
    {
        "cloudy" => 2.4f, "fog" => 0.5f, "rain" => 3.4f, "storm" => 7f, _ => 1.4f,
    };

    const float Gust = 0.85f;
    static float _time;
    static float _base = 1.4f;
    /// <summary>The steady strength (m/s) the wind eases toward; set by the view from the weather.</summary>
    public static float Target = 1.4f;
    /// <summary>World-space wind now (m/s), gusts included.</summary>
    public static Vector3 Now { get; private set; } = new(1.4f, 0, 0);
    public static float Time => _time;
    static ulong _lastFrame = ulong.MaxValue;

    public static float GustNoise(float t) => MathF.Sin(t * 0.61f) * 0.5f + MathF.Sin(t * 1.73f + 1.1f) * 0.3f + MathF.Sin(t * 3.97f + 2.3f) * 0.2f;
    public static float Heading(float t) => 0.35f + MathF.Sin(t * 0.021f) * 0.6f + MathF.Sin(t * 0.057f + 0.7f) * 0.25f;

    public static Vector3 At(float t, float strength)
    {
        float n = GustNoise(t);
        float gust = n > 0 ? n * n * Gust * 2 : n * 0.25f;
        float speed = MathF.Max(0, strength * (1 + gust));
        float heading = Heading(t) + GustNoise(t * 0.7f + 11) * 0.18f;
        return new Vector3(MathF.Cos(heading) * speed, 0, MathF.Sin(heading) * speed);
    }

    /// <summary>Advance the wind by dt seconds. Safe to call from every person: it steps once per frame.</summary>
    public static void Stir(float dt)
    {
        ulong frame = Engine.GetProcessFrames();
        if (frame == _lastFrame) return;
        _lastFrame = frame;
        float step = Math.Clamp(dt, 0, 0.25f);
        _time += step;
        _base += (Target - _base) * MathF.Min(1, step * 0.25f);
        Now = At(_time, _base);
    }
}
