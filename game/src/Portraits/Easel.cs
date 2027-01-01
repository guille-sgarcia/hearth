using System;
using Godot;
using Hearth.People;

namespace Hearth.Portraits;

/// <summary>
/// Where somebody sits for their picture: a room of its own with its light, two cameras on the same spot (one sees the person, one
/// the lines between things) and the sheet it is painted on. What it holds is on the main thread only.
/// </summary>
public sealed partial class Easel : Node
{
    /// <summary>The picture's side, and how large it is rendered before it is painted.</summary>
    public const int Side = 512, Raw = 1024;
    const float Fov = 14;
    const uint LinesLayer = 1 << 18;

    readonly SubViewport _view = Hidden("View", Raw), _lines = Hidden("Lines", Raw), _sheet = Hidden("Sheet", Side);
    readonly Camera3D _eye = new() { Fov = Fov, Near = 0.05f, Far = 12 }, _eyeOfLines = new() { Fov = Fov, Near = 0.05f, Far = 12 };
    readonly ShaderMaterial _paint = new() { Shader = new Shader { Code = ArtShaders.Paint } };
    readonly World3D _room = new();
    public Node3D Stage { get; } = new() { Name = "Stage" };

    static SubViewport Hidden(string name, int side) => new()
    {
        Name = name, Size = new Vector2I(side, side), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, TransparentBg = true,
        // (Nothing here glides from one place to the next: it stands where it is put.)
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
    };

    public Easel()
    {
        Name = "Easel";
        ProcessMode = ProcessModeEnum.Always;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _view.World3D = _lines.World3D = _room;
        _view.Msaa3D = Viewport.Msaa.Msaa4X;
        _lines.TransparentBg = false;
        _sheet.TransparentBg = false;
        _sheet.Disable3D = true;
    }

    public override void _Ready()
    {
        foreach (var v in new[] { _view, _lines, _sheet }) AddChild(v);
        _view.AddChild(Stage);
        _view.AddChild(_eye);
        _lines.AddChild(_eyeOfLines);
        _eye.CullMask = ~LinesLayer & 0xFFFFF;
        _eye.Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.80f, 0.80f, 0.92f), AmbientLightEnergy = 0.42f,
            TonemapMode = Godot.Environment.ToneMapper.Agx, TonemapExposure = 1.02f, AdjustmentEnabled = true, AdjustmentSaturation = 1.32f, AdjustmentContrast = 1.06f,
        };
        _eyeOfLines.Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, TonemapMode = Godot.Environment.ToneMapper.Linear, AmbientLightSource = Godot.Environment.AmbientSource.Disabled };
        _lines.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2, 2) }, Layers = LinesLayer, ExtraCullMargin = 1000, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = ArtShaders.Lines }, RenderPriority = 100 },
        });
        // A window up on the left, large and soft; the room's blue beside it; a low sun behind for the warm edge.
        Stage.AddChild(new DirectionalLight3D { LightEnergy = 1.75f, LightColor = new Color(1, 0.94f, 0.86f), RotationDegrees = new Vector3(-34, -46, 0), ShadowEnabled = true, ShadowBlur = 3.5f, LightAngularDistance = 4, DirectionalShadowMaxDistance = 6, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal });
        Stage.AddChild(new DirectionalLight3D { LightEnergy = 0.42f, LightColor = new Color(0.80f, 0.86f, 1), RotationDegrees = new Vector3(-8, 62, 0) });
        Stage.AddChild(new DirectionalLight3D { LightEnergy = 1.9f, LightColor = new Color(1, 0.80f, 0.56f), RotationDegrees = new Vector3(-22, 150, 0) });
        var rect = new ColorRect { Material = _paint, Size = new Vector2(Side, Side) };
        _paint.SetShaderParameter("src", _view.GetTexture());
        _paint.SetShaderParameter("lines", _lines.GetTexture());
        _sheet.AddChild(rect);
    }

    /// <summary>The camera so that <paramref name="top"/> (metres) is at <paramref name="hair"/> of the height and the chin at <paramref name="chinAt"/>.</summary>
    public float Aim(Vector3 head, float top, float chin, float hair, float chinAt)
    {
        var tall = Math.Clamp((top - chin) / (chinAt - hair), 0.25f, 1.4f);
        var middle = top + hair * tall - tall / 2;
        var away = tall / 2 / Mathf.Tan(Mathf.DegToRad(Fov / 2));
        foreach (var eye in new[] { _eye, _eyeOfLines })
        {
            eye.LookAtFromPosition(new Vector3(head.X, middle, head.Z + away), new Vector3(head.X, middle, head.Z), Vector3.Up);
            eye.Current = true;
        }
        return tall;
    }

    public Vector2 On(Vector3 at) => _eye.UnprojectPosition(at) / Raw;

    public void Render() { _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once; _lines.RenderTargetUpdateMode = SubViewport.UpdateMode.Once; }

    public void Paint(int mode, Color wool, Vector3 face, float air, float seed)
    {
        _paint.SetShaderParameter("mode", mode);
        _paint.SetShaderParameter("wool", new Vector3(wool.R, wool.G, wool.B));
        _paint.SetShaderParameter("face", face);
        _paint.SetShaderParameter("air", air);
        _paint.SetShaderParameter("seed", seed);
        _sheet.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    public ViewportTexture RawPicture => _view.GetTexture();
    public ViewportTexture LinePicture => _lines.GetTexture();
    public ViewportTexture Picture => _sheet.GetTexture();
}
