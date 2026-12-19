using Godot;

namespace Hearth.View;

/// <summary>
/// The lane's wind (a port of <c>src/view/wind.ts</c>).
///
/// One breeze over the whole street: a direction that wanders slowly, a steady
/// strength set by the weather (still in fog, a breeze on a clear day, a gale in
/// a storm), and gusts on top that rise and die away over a few seconds. The
/// view stirs it once a frame; the hair, the hems, the rain and the clouds read
/// it. Indoors nobody feels it: <see cref="SetLocal"/> is told, person by
/// person, how much of it reaches them.
/// </summary>
public static class Wind
{
    /// <summary>Steady wind (m/s) for each kind of weather.</summary>
    public static float Base(WeatherKind kind) => kind switch
    {
        WeatherKind.Clear => 1.4f,
        WeatherKind.Cloudy => 2.4f,
        WeatherKind.Fog => 0.5f,
        WeatherKind.Rain => 3.4f,
        WeatherKind.Storm => 7f,
        WeatherKind.Snow => 1.8f,
        _ => 1.4f,
    };

    /// <summary>How much a gust adds on top of the steady wind, as a share of it.</summary>
    const float Gust = 0.85f;

    static float _time;
    /// <summary>Eased toward the weather's base, so a change of sky does not snap the trees still.</summary>
    static float _base = Base(WeatherKind.Clear);

    /// <summary>The wind out in the open right now (m/s, world space), gusts included.</summary>
    public static Vector3 Now { get; private set; } = new(Base(WeatherKind.Clear), 0, 0);
    /// <summary>The wind's own clock (s): for flutter that should keep time with the gusts.</summary>
    public static float Time => _time;
    /// <summary>The wind on the person being updated (m/s, world space). Read by the hair and the hems.</summary>
    public static Vector3 Local { get; private set; }

    /// <summary>Smooth noise in [-1, 1]: a few unrelated sines, so it never repeats on a beat anyone notices.</summary>
    public static float GustNoise(float t) =>
        Mathf.Sin(t * 0.61f) * 0.5f + Mathf.Sin(t * 1.73f + 1.1f) * 0.3f + Mathf.Sin(t * 3.97f + 2.3f) * 0.2f;

    /// <summary>Which way the wind blows (radians about up) at time <paramref name="t"/>: a slow wander round a prevailing westerly.</summary>
    public static float Heading(float t) => 0.35f + Mathf.Sin(t * 0.021f) * 0.6f + Mathf.Sin(t * 0.057f + 0.7f) * 0.25f;

    /// <summary>The wind (m/s) for a steady strength <paramref name="strength"/> at time <paramref name="t"/>.</summary>
    public static Vector3 At(float t, float strength)
    {
        // Gusts come in bursts: the noise is squared on its positive side, so most of the time the air
        // is near the steady strength and now and then it pushes hard.
        var n = GustNoise(t);
        var gust = n > 0 ? n * n * Gust * 2 : n * 0.25f;
        var speed = Mathf.Max(0, strength * (1 + gust));
        var heading = Heading(t) + GustNoise(t * 0.7f + 11) * 0.18f;
        return new Vector3(Mathf.Cos(heading) * speed, 0, Mathf.Sin(heading) * speed);
    }

    /// <summary>Advance the wind by <paramref name="dt"/> seconds under this weather. Call once a frame.</summary>
    public static void Stir(float dt, WeatherKind kind)
    {
        var step = Mathf.Clamp(dt, 0, 0.25f);
        _time += step;
        _base += (Base(kind) - _base) * Mathf.Min(1, step * 0.25f);
        Now = At(_time, _base);
    }

    /// <summary>Settle straight onto this weather's wind (a still picture, a load).</summary>
    public static void Settle(WeatherKind kind)
    {
        _base = Base(kind);
        Now = At(_time, _base);
    }

    /// <summary>Set how much of the open wind reaches the person about to be updated (0 indoors, 1 outside).</summary>
    public static void SetLocal(float share) => Local = Now * Mathf.Clamp(share, 0, 1);
}
