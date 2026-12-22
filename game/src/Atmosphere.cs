using Godot;
using Hearth.View;

namespace Hearth;

/// <summary>
/// The air over the lane on Godot's renderer: the sky dome (<see cref="LaneSky"/>:
/// gradient, sun, moon, drifting clouds and stars), a sun and moon that hand
/// over at dusk, signed-distance-field global illumination, screen-space
/// occlusion, indirect light and reflections, volumetric fog and a filmic
/// tonemap. The look follows the clock (0..24 h) and the weather: cloud dims
/// and greys the sun, rain and storms darken the sky, fog closes in.
/// </summary>
public partial class Atmosphere : Node3D
{
    public WorldEnvironment World { get; private set; } = null!;
    public DirectionalLight3D Sun { get; private set; } = null!;
    public DirectionalLight3D Moon { get; private set; } = null!;
    public Environment Env => _env;
    Environment _env = null!;
    LaneSky _sky = null!;

    /// <summary>Hour of day, 0 to 24.</summary>
    public float Hour { get; set; } = 10.5f;
    /// <summary>Extra grey on top of the weather's own, 0 clear to 1 storm (the <c>--overcast</c> flag).</summary>
    public float Overcast { get; set; }
    public WeatherKind Weather { get; set; } = WeatherKind.Clear;
    /// <summary>The snow lying, 0 none to 1 white over: a white street fills the picture with light, so the lens takes less of it.</summary>
    public float SnowLying { get; set; }
    /// <summary>The wind the clouds drift on (m/s).</summary>
    public Vector3 WindNow { get; set; }

    float _grey = -1;

    /// <summary>Take on the weather at once instead of over a few seconds.</summary>
    public void Settle() => _grey = -1;

    public override void _Ready()
    {
        _sky = new LaneSky();
        _env = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky.Material, RadianceSize = Sky.RadianceSizeEnum.Size256, ProcessMode = Sky.ProcessModeEnum.Incremental },
            AmbientLightSource = Environment.AmbientSource.Sky,
            ReflectedLightSource = Environment.ReflectionSource.Sky,
            TonemapMode = Environment.ToneMapper.Agx,
            TonemapExposure = 1.0f,
            // Light that bounces off walls and grass into rooms and shade.
            SdfgiEnabled = true,
            SdfgiUseOcclusion = true,
            SdfgiCascades = 4,
            SdfgiMinCellSize = 0.15f,
            SdfgiBounceFeedback = 0.6f,
            SdfgiEnergy = 1.0f,
            SsaoEnabled = true,
            SsaoRadius = 0.9f,
            SsaoIntensity = 1.6f,
            SsaoDetail = 0.6f,
            SsilEnabled = true,
            SsilRadius = 3f,
            SsilIntensity = 0.8f,
            SsrEnabled = true,
            SsrMaxSteps = 48,
            SsrFadeIn = 0.15f,
            SsrFadeOut = 2f,
            GlowEnabled = true,
            GlowIntensity = 0.35f,
            GlowBloom = 0.02f,
            GlowHdrThreshold = 1.1f,
            GlowBlendMode = Environment.GlowBlendModeEnum.Softlight,
            VolumetricFogEnabled = true,
            VolumetricFogDensity = 0.004f,
            VolumetricFogAnisotropy = 0.55f,
            VolumetricFogLength = 90f,
            VolumetricFogSkyAffect = 0.15f,
            FogEnabled = true,
            FogMode = Environment.FogModeEnum.Depth,
            FogDepthBegin = 60f,
            FogDepthEnd = 220f,
            FogSkyAffect = 0.2f,
            FogAerialPerspective = 0.6f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.06f,
            AdjustmentContrast = 1.04f,
        };
        World = new WorldEnvironment { Environment = _env, CameraAttributes = new CameraAttributesPractical { AutoExposureEnabled = false } };
        AddChild(World);

        Sun = new DirectionalLight3D
        {
            Name = "Sun",
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 70f,
            DirectionalShadowBlendSplits = true,
            ShadowBlur = 1.2f,
            LightAngularDistance = 0.6f,
            LightEnergy = 1.6f,
        };
        AddChild(Sun);
        Moon = new DirectionalLight3D
        {
            Name = "Moon",
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 40f,
            LightColor = new Color(0.62f, 0.72f, 1f),
            LightEnergy = 0f,
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
        };
        AddChild(Moon);
        Apply(0);
    }

    // The light creeps with the hour: a tenth of a second is a fortieth of a degree of sun. Each step moves the sun, the sky's
    // light and two dozen settings, so it is taken that often, and at once when the weather or the hour jumps.
    const float Beat = 0.1f;
    float _since;
    (WeatherKind Weather, float Overcast, float Snow) _shown;
    float _shownHour = -1;

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        _sky.Drift(WindNow, dt);
        _since += dt;
        var asked = (Weather, Overcast, SnowLying);
        if (_since < Beat && _grey >= 0 && asked == _shown && Mathf.Abs(Hour - _shownHour) < 0.02f) return;
        _shown = asked;
        _shownHour = Hour;
        Apply(_since);
        _since = 0;
    }

    static float Smooth(float a, float b, float x)
    {
        var t = Mathf.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// Where the sun is for this hour: the sim's own sun (<c>Time.SunDirection</c>, time.ts
    /// sunDirection), up at 6 in the east (+x), overhead at noon, down at 18 in the west, so the
    /// drawn sun, the lamps (<c>LampClock</c>) and the sim's darkness and weather light all agree.
    /// </summary>
    public static Vector3 SunDirection(float hour)
    {
        var (x, y, z) = Hearth.Core.Sim.Time.SunDirection(hour * 60.0);
        return new Vector3((float)x, (float)y, (float)z).Normalized();
    }

    /// <summary>How grey the weather makes the day, 0 clear to 1 storm.</summary>
    static float GreyOf(WeatherKind kind) => kind switch
    {
        WeatherKind.Cloudy => 0.35f,
        WeatherKind.Fog => 0.45f,
        WeatherKind.Rain => 0.65f,
        WeatherKind.Storm => 0.88f,
        WeatherKind.Snow => 0.55f,
        _ => 0f,
    };

    void Apply(float dt)
    {
        var toSun = SunDirection(Hour);
        var sunUp = Smooth(-0.02f, 0.08f, toSun.Y);
        var dusk = 1f - Smooth(0.05f, 0.35f, toSun.Y);
        var moonUp = Smooth(0f, 0.12f, -toSun.Y);
        var look = WeatherLook.Of(Weather);
        var wantGrey = Mathf.Clamp(Mathf.Max(Overcast, GreyOf(Weather)), 0f, 1f);
        // A change of weather comes over in a few seconds rather than at once.
        _grey = _grey < 0 ? wantGrey : _grey + (wantGrey - _grey) * Mathf.Min(1f, dt * 0.4f);
        var grey = _grey;
        var dark = LampClock.Darkness(Hour);

        Sun.LookAtFromPosition(Vector3.Zero, -toSun, Mathf.Abs(toSun.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        Sun.LightEnergy = 1.7f * sunUp * (1f - grey * 0.75f);
        var sunColor = new Color(1f, 0.96f, 0.9f).Lerp(new Color(1f, 0.62f, 0.36f), dusk * sunUp);
        if (look.Wet) sunColor = sunColor.Lerp(new Color("#d5dde6"), 0.6f);
        Sun.LightColor = sunColor;
        Sun.Visible = sunUp > 0.001f;
        // Under heavy cloud the sun's shadows go soft.
        Sun.ShadowBlur = 1.2f + grey * 3f;
        Sun.LightAngularDistance = 0.6f + grey * 4f;

        var toMoon = new Vector3(-toSun.X, Mathf.Abs(toSun.Y) + 0.25f, -toSun.Z).Normalized();
        Moon.LookAtFromPosition(Vector3.Zero, -toMoon, Mathf.Abs(toMoon.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        Moon.LightEnergy = 0.14f * moonUp * (1f - grey * 0.6f);
        Moon.Visible = moonUp > 0.001f;

        _sky.Update(toSun, dark, Weather, sunColor, WindNow, dt, Mathf.Lerp(0.55f, 1.15f, sunUp) * (1f - grey * 0.25f));
        _env.AmbientLightEnergy = Mathf.Lerp(0.25f, 1f, sunUp) * PictureSettings.AmbientScale;
        _env.VolumetricFogDensity = Mathf.Lerp(0.003f, 0.02f, grey) + dusk * 0.002f + (Weather == WeatherKind.Fog ? 0.035f : 0f);
        // Falling snow is not a grey vapour between the flakes: half the mist rain has.
        if (Weather == WeatherKind.Snow) _env.VolumetricFogDensity *= 0.5f;
        // Over snow every bright pixel fed the glow, which came back as a milky veil on the trees and walls.
        _env.GlowIntensity = Mathf.Lerp(0.35f, 0.12f, SnowLying);
        _env.GlowBloom = Mathf.Lerp(0.02f, 0f, SnowLying);
        _env.AdjustmentContrast = Mathf.Lerp(1.04f, 1.12f, SnowLying);
        _env.VolumetricFogAlbedo = new Color(0.9f, 0.92f, 0.95f);
        _env.FogLightColor = new Color(0.72f, 0.8f, 0.9f).Lerp(new Color(0.06f, 0.07f, 0.12f), 1f - sunUp);
        // The distance haze closes in with the weather (the web build's fog near and far, a little longer).
        _env.FogDepthBegin = look.FogNear * 1.25f;
        _env.FogDepthEnd = look.FogFar * 1.8f;
        _env.FogSkyAffect = Weather == WeatherKind.Fog ? 0.6f : 0.2f;
        _env.AdjustmentSaturation = Mathf.Lerp(1.08f, 0.85f, grey);
        _env.TonemapExposure = Mathf.Lerp(1.9f, 1f, sunUp) * Mathf.Lerp(1f, look.Exposure, 0.6f);
    }
}
