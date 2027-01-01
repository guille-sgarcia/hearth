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
    DirectionalLight3D _skySun = null!;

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
    public float CloudCover => _cover.Grey;
    SkyLight.Cover _cover;
    float _fogNear, _fogFar, _mist;

    // Reuse the existing occlusion pass. Shorter reach and finer detail keep
    // shade at the join between furniture and plaster, not across the wall.
    public void RoomContacts(bool open)
    {
        _env.SsaoRadius = open ? 0.55f : 0.9f;
        _env.SsaoIntensity = open ? 2.1f : 1.6f;
        _env.SsaoDetail = open ? 0.95f : 0.6f;
    }

    /// <summary>Take on the weather at once instead of over a few seconds.</summary>
    public void Settle()
    {
        _grey = -1;
        Jumped();
        _sky?.Settle();
    }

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
            TonemapAgxContrast = 1.35f,
            TonemapAgxWhite = 9f,
            // Light that bounces off walls and grass into rooms and shade.
            SdfgiEnabled = true,
            SdfgiUseOcclusion = true,
            SdfgiCascades = 4,
            SdfgiMinCellSize = 0.15f,
            SdfgiBounceFeedback = 0.6f,
            SdfgiEnergy = 1.0f,
            SsaoEnabled = true,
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
            VolumetricFogEnabled = View.Mist.Can,
            VolumetricFogDensity = 0.004f,
            VolumetricFogAnisotropy = 0.55f,
            VolumetricFogLength = 90f,
            VolumetricFogSkyAffect = 0.15f,
            FogEnabled = true,
            FogMode = Environment.FogModeEnum.Depth,
            // (In depth mode the density is how much of the far end the haze takes: at its default, a hundredth, there was none.)
            FogDensity = 1f,
            FogDepthBegin = 40f,
            FogDepthEnd = 560f,
            FogDepthCurve = 0.8f,
            FogSkyAffect = 0f,
            FogAerialPerspective = 0.55f,
            FogSunScatter = 0.12f,
            AdjustmentEnabled = true,
        };
        RoomContacts(false);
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
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
        };
        AddChild(Sun);
        // The haze over the sky glows about the sun. Each step of a light the sky knows of has its light filtered anew, so it
        // is given one of its own, which moves only when that is done anyway. It lights nothing.
        // (Not eased between physics ticks: the same step told over two frames is filtered twice.)
        _skySun = new DirectionalLight3D { Name = "SkySun", SkyMode = DirectionalLight3D.SkyModeEnum.SkyOnly, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
        AddChild(_skySun);
        Moon = new DirectionalLight3D
        {
            Name = "Moon",
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 40f,
            // (Two shares of the map: the near one reached four metres, short of where the camera ever is, and a room lay in the coarse one, its shadows in blocks.)
            DirectionalShadowSplit1 = 0.4f,
            ShadowBlur = 1.6f,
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

    int _jumpedAt = Engine.GetFramesDrawn();
    bool _mistAlone;
    float _mistMixed;
    /// <summary>
    /// How many frames the sky's light, the bounced light and the mist take to be the new hour's, to a step of a screen's 256. Until
    /// then a street after a jump into the night is still lit by the day, so whatever covers a day being put in waits for it.
    /// </summary>
    public const int LightAnew = 20;
    /// <summary>So many frames were drawn since the light last had to begin anew: a day put in (<see cref="Settle"/>), or the clock at another hour. (Drawn: it goes on while a menu holds the game.)</summary>
    public bool LightThere => Engine.GetFramesDrawn() - _jumpedAt >= LightAnew;
    /// <summary>How far the clock goes between two looks before it is a jump: a quarter of an hour. (The fastest pace is a minute or so.)</summary>
    const float Jump = 0.25f;

    // The lit mist is a mix of this frame's and those before, which after a jump is the old hour's light: until the bounced light it
    // takes in has caught up, it is this one's alone. (By the share, not by the switch: switched off the engine keeps what it
    // had, and the old hour's mist came back with the switch.)
    void Jumped()
    {
        _jumpedAt = Engine.GetFramesDrawn();
        if (_mistAlone || _env == null) return;
        _mistAlone = true;
        _mistMixed = _env.VolumetricFogTemporalReprojectionAmount;
        _env.VolumetricFogTemporalReprojectionAmount = 0;
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        if (_mistAlone && LightThere) { _mistAlone = false; _env.VolumetricFogTemporalReprojectionAmount = _mistMixed; }
        var gone = Mathf.Abs(Hour - _shownHour);
        if (_shownHour >= 0 && Mathf.Min(gone, 24 - gone) > Jump) Jumped();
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

    /// <summary>
    /// The way the drawn sun's light comes. It leans away from straight overhead, so walls take the light and roofs throw
    /// shadows at noon too; its rising, setting and bearing stay the sim's.
    /// </summary>
    static Vector3 Leaning(Vector3 toSun)
    {
        var up = toSun.Y * 0.80f;
        var level = new Vector2(toSun.X, Mathf.Max(toSun.Z, 0) + Mathf.Max(toSun.Y, 0) * 0.25f);
        level = level.Normalized() * Mathf.Sqrt(1 - up * up);
        return new Vector3(level.X, up, level.Y);
    }

    void Apply(float dt)
    {
        var toSun = SunDirection(Hour);
        var look = WeatherLook.Of(Weather);
        var wantCover = SkyLight.CoverOf(Weather);
        if (Overcast > 0) wantCover = wantCover.Toward(SkyLight.CoverOf(WeatherKind.Rain), Mathf.Clamp(Overcast, 0, 1));
        // A change of weather comes over in a few seconds rather than at once.
        var ease = _grey < 0 ? 1f : Mathf.Min(1f, dt * 0.4f);
        _cover = _cover.Toward(wantCover, ease);
        var grey = _grey = _cover.Grey;
        var mist = Weather switch { WeatherKind.Fog => 0.010f, WeatherKind.Rain => 0.005f, WeatherKind.Storm => 0.006f, WeatherKind.Snow => 0.006f, _ => 0.0008f };
        _mist += (mist - _mist) * ease;
        _fogNear += (look.FogNear - _fogNear) * ease;
        _fogFar += (look.FogFar - _fogFar) * ease;
        var light = SkyLight.Clear(toSun.Y).Under(_cover);
        var low = 1f - Smooth(0.10f, 0.45f, Mathf.Abs(toSun.Y));

        var leaning = Leaning(toSun);
        Sun.LookAtFromPosition(Vector3.Zero, -leaning, Vector3.Up);
        Sun.LightEnergy = light.SunEnergy;
        // (A light's colour is given as it looks on a screen.)
        Sun.LightColor = light.Sun.LinearToSrgb();
        Sun.Visible = light.SunEnergy > 0.002f && toSun.Y > -0.05f;
        // Under heavy cloud the sun's shadows go soft.
        // (Any wider and the few samples the filter takes show as speckle on every pale board.)
        // (Low takes so few that at this width a chin's shadow lay on its own shirt as a sprinkling of dots: there it is kept narrow.)
        bool coarse = Sun.DirectionalShadowMode == DirectionalLight3D.ShadowMode.Orthogonal;
        Sun.ShadowBlur = (1.1f + grey * 1.2f) * (coarse ? 0.36f : 1);
        Sun.LightAngularDistance = PictureSettings.Recipe.WideShadows ? 0.5f * (1f - grey) : 0f;
        Sun.ShadowOpacity = 1f - grey * 0.45f;
        Sun.LightVolumetricFogEnergy = 1f + low * 1.5f;

        // The moon stands off the street's line, so the lane's fronts get some of its light.
        var toMoon = new Vector3(-toSun.X * 0.6f, 0.42f + Mathf.Abs(toSun.Y) * 0.3f, 0.55f).Normalized();
        var moonUp = Smooth(0.02f, 0.2f, -toSun.Y);
        Moon.LookAtFromPosition(Vector3.Zero, -toMoon, Vector3.Up);
        Moon.LightEnergy = 0.30f * moonUp * (1f - grey * 0.8f);
        Moon.Visible = Moon.LightEnergy > 0.002f;
        // Reassigning the same mode still bumps the renderer's light version.
        var moonMode = Sun.DirectionalShadowMode == DirectionalLight3D.ShadowMode.Orthogonal
            ? DirectionalLight3D.ShadowMode.Orthogonal : DirectionalLight3D.ShadowMode.Parallel2Splits;
        if (Moon.DirectionalShadowMode != moonMode) Moon.DirectionalShadowMode = moonMode;
        (Moon.ShadowBias, Moon.ShadowNormalBias) = (Sun.ShadowBias, Sun.ShadowNormalBias);

        if (_sky.Update(light, toSun.Y > -0.05f ? leaning with { Y = toSun.Y * 0.8f } : toSun, toMoon, Weather, dt) || _skySun.Visible != Sun.Visible)
        {
            _skySun.Basis = Sun.Basis;
            (_skySun.LightEnergy, _skySun.LightColor, _skySun.Visible) = (Sun.LightEnergy, Sun.LightColor, Sun.Visible);
        }
        _env.AmbientLightEnergy = light.Ambient * PictureSettings.AmbientScale;
        _env.VolumetricFogDensity = _mist + low * (1f - grey) * 0.0022f + light.Night * 0.0016f;
        _env.VolumetricFogAlbedo = new Color(0.92f, 0.94f, 0.97f);
        // Over snow every bright pixel fed the glow, which came back as a milky veil on the trees and walls.
        _env.GlowIntensity = Mathf.Lerp(Mathf.Lerp(0.35f, 0.75f, light.Night), 0.12f, SnowLying);
        _env.GlowBloom = Mathf.Lerp(0.02f, 0f, SnowLying);
        _env.AdjustmentContrast = Mathf.Lerp(1f, 1.08f, SnowLying);
        // The haze is the sky's own colour at the horizon, so the hills and the sea go into it and no edge shows.
        _env.FogLightColor = light.Haze.LinearToSrgb();
        _env.FogLightEnergy = 1f;
        // How far one sees: half a kilometre on a clear day, the far houses in rain, the next one in fog.
        var clear = Mathf.Clamp(1f - (120f - _fogFar) / 78f, 0f, 1f);
        _env.FogDepthBegin = Mathf.Lerp(_fogNear * 0.6f, 45f, clear * clear);
        // Thick weather takes the sky's foot and the hills into one colour, so no outline stands dark against it.
        // (The mist that light shines through is lit by the lamps and the sun alone: it was laid on so thick that far off it went to
        // slate under a white sky. It is thin now, and the haze by distance does the hiding.)
        var thick = 1f - clear;
        _env.FogSkyAffect = 0.85f * thick * thick;
        _env.FogAerialPerspective = 0.55f * clear;
        _env.VolumetricFogAmbientInject = 0.6f * thick;
        _env.FogDepthEnd = Mathf.Lerp(_fogFar * 2.2f, 620f, clear * clear * clear);
        _env.AdjustmentSaturation = Mathf.Lerp(1.07f, 0.98f, grey);
        _env.TonemapExposure = light.Exposure * Mathf.Lerp(1f, 0.86f, SnowLying);
    }
}
