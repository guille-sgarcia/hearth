using Godot;

namespace Hearth.Hud.Glass;

/// <summary>
/// The dark over the world behind something opened, with up to two soft holes for the people it is about. It never takes the pointer.
/// </summary>
public sealed partial class Dimmer : ColorRect
{
    readonly ShaderMaterial look;
    Tween? motion;
    float dark;
    /// <summary>It goes away while nothing is dark, and costs nothing then. (Not where it also holds back the pointer.)</summary>
    public bool Rests { get => rests; init => rests = value; }
    readonly bool rests;

    public Dimmer()
    {
        Name = "Dimmer";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Material = look = new ShaderMaterial { Shader = Code() };
        Resized += () => look.SetShaderParameter("size", Size);
    }

    // (It is drawn, clear, for its first second on the screen: the card makes its way of drawing ready then, and not on the frame of a click.)
    int seen;
    public override void _Ready() => SetProcess(rests);
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || ++seen < 60) return;
        SetProcess(false);
        if (dark <= 0) Visible = false;
    }

    /// <summary>Darkens the world (200 ms).</summary>
    /// <param name="to">34 % round a person, 53 % under the board, 78 % for why; 0 is none.</param>
    /// <param name="holes">What stays clear: middle and half size, in units; two at most.</param>
    public void Dim(float to, params Rect2[] holes)
    {
        for (var i = 0; i < 2; i++)
        {
            var hole = i < holes.Length ? holes[i] : new Rect2();
            var middle = hole.GetCenter();
            look.SetShaderParameter(i == 0 ? "hole_a" : "hole_b", new Vector4(middle.X, middle.Y, hole.Size.X / 2, hole.Size.Y / 2));
        }
        if (to == dark) return;
        var from = dark;
        dark = to;
        motion?.Kill();
        if (rests && to > 0) Visible = true;
        if (!IsInsideTree()) { look.SetShaderParameter("dark", to); if (rests) Visible = to > 0; return; }
        motion = CreateTween();
        motion.TweenMethod(Callable.From<float>((v) => look.SetShaderParameter("dark", v)), from, to, Kit.Still ? 0.1 : 0.2);
        if (rests && to <= 0) motion.TweenCallback(Callable.From(() => Visible = false));
    }

    static Shader? code;
    static Shader Code() => code ??= new Shader
    {
        Code = """
            shader_type canvas_item;
            uniform vec2 size = vec2(1920.0, 1080.0);
            uniform float dark = 0.0;
            uniform float corners = 0.0;
            uniform vec4 hole_a = vec4(0.0);
            uniform vec4 hole_b = vec4(0.0);

            float hole(vec2 at, vec4 h) {
                if (h.z <= 0.0) return 1.0;
                return smoothstep(0.62, 1.35, length((at - h.xy) / h.zw));
            }

            void fragment() {
                vec2 at = UV * size;
                float far = length((UV - vec2(0.5, 0.45)) / vec2(1.2, 1.0));
                float shade = clamp((far - 0.66) / 0.34, 0.0, 1.0) * corners;
                float over = dark * hole(at, hole_a) * hole(at, hole_b);
                COLOR = vec4(0.031, 0.078, 0.141, max(shade, over));
            }
            """,
    };
}
