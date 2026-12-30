using Godot;
using Hearth.Menu;
using Hearth.View;

namespace Hearth.Hud.Glass;

/// <summary>What a piece of glass looks like: its two colours (their alpha is how white it is over the picture), corners, shadow and rim.</summary>
/// <param name="Top">Its colour at the top; for a lit one, where the light falls.</param>
/// <param name="Foot">At the bottom; for a lit one, away from the light.</param>
/// <param name="Lit">Round and lit from above, as a button is; else flat, as a panel is.</param>
/// <param name="Radius">Its corners; more than half its height makes a pill.</param>
/// <param name="Shadow">0 none, 1 a panel's.</param>
/// <param name="Rim">The bright line round it: 1 a panel's, 0 none.</param>
/// <param name="Reach">How far its shadow spreads, in units.</param>
public readonly record struct Glaze(Color Top, Color Foot, bool Lit = false, float Radius = 26, float Shadow = 1, float Rim = 1, float Reach = 30)
{
    static Color C(string hex, float a = 1) => new(Color.FromHtml(hex), a);

    /// <summary>What panels, bars and notices stand on.</summary>
    public static readonly Glaze Panel = new(C("#ffffff", 0.86f), C("#eaf3fc", 0.69f));
    /// <summary>A round button or a pill on the picture or on a panel.</summary>
    public static readonly Glaze Button = new(C("#ffffff", 0.96f), C("#e2effa", 0.72f), Lit: true, Radius: 99, Shadow: 0.62f, Rim: 0.8f, Reach: 12);
    /// <summary>The likeliest answer: green, its words white with a dark edge (<see cref="Kit.Lit"/>).</summary>
    public static readonly Glaze Answer = new(C("#7ed35f"), C("#2f9436"), Radius: 99, Shadow: 0.7f, Rim: 0.9f, Reach: 13);
    /// <summary>A choice that is made, a row or a tab: light green, and its words stay ink.</summary>
    public static readonly Glaze Chosen = new(C("#cdf8b6"), C("#86dc68"), Radius: 99, Shadow: 0.3f, Rim: 0.9f, Reach: 7);
    /// <summary>A round button that is on: a deeper green, and its icon is white.</summary>
    public static readonly Glaze On = new(C("#8bdc6c"), C("#33983a"), Lit: true, Radius: 99, Shadow: 0.7f, Rim: 0.7f, Reach: 14);
    /// <summary>A panel's heading, its words white with a dark edge.</summary>
    public static readonly Glaze Heading = new(C("#6fc956"), C("#2f9437"), Radius: 18, Shadow: 0.25f, Rim: 0.55f, Reach: 6);
    /// <summary>What needs an eye: a low need, a warning. Its words are ink.</summary>
    public static readonly Glaze Warn = new(C("#ffd9a3"), C("#ffa84a"), Lit: true, Radius: 99, Shadow: 0.62f, Rim: 0.9f, Reach: 12);
    /// <summary>Greyed out: pale, with no light and hardly a shadow.</summary>
    public static readonly Glaze Off = new(C("#e9f0f6", 0.86f), C("#dbe6ef", 0.82f), Radius: 99, Shadow: 0.25f, Rim: 0.35f, Reach: 8);
    /// <summary>A card or a row on a panel: whiter than what it lies on.</summary>
    public static readonly Glaze Card = new(C("#ffffff", 0.72f), C("#fafdff", 0.56f), Radius: 18, Shadow: 0.1f, Rim: 0.3f, Reach: 6);
    /// <summary>A sunken place on a panel: the track of a bar, a field.</summary>
    public static readonly Glaze Well = new(C("#cfdfec", 0.9f), C("#dfeaf4", 0.86f), Radius: 14, Shadow: 0, Rim: 0, Reach: 0);
}

/// <summary>
/// The glass itself: one shader that draws a piece with its shadow, its rim, the bend of the picture at its edge and the picture
/// blurred behind it. Everything shares one material and one blurred picture of the world (<see cref="Haze"/>). Where there is none (a
/// title, a gallery, a screen with a picture of its own), what lies behind each piece is copied and blurred (<see cref="Behind"/>).
/// Nothing is for a piece that lies on another (<see cref="IGround"/>).
/// <para><c>See-through panels</c> (<see cref="See"/>): Full, Less (hardly any of the picture), Off (solid: no copy is made at all).</para>
/// </summary>
public static partial class Pane
{
    public const string FULL = "full", LESS = "less", OFF = "off";

    static readonly StringName Shape = "shape", Top = "top_tint", Foot = "foot_tint", Make = "make";
    static ShaderMaterial? material, copying;
    static Shader? shared, clear, solid;

    /// <summary>What is asked for now: the player's choice, or by the picture's setting (solid on low).</summary>
    public static string See => Prefs.Now.Glass is FULL or LESS or OFF ? Prefs.Now.Glass : PictureSettings.Applied == PictureQuality.Low ? OFF : FULL;

    /// <summary>The material of everything that is glass over the world.</summary>
    public static ShaderMaterial Material { get { if (material == null) { material = new ShaderMaterial(); Follow(); } return material; } }

    /// <summary>The same for glass over a picture of a screen's own (<see cref="IPicture"/>): each piece copies what lies behind it.</summary>
    static ShaderMaterial Copying { get { if (copying == null) { copying = new ShaderMaterial(); Follow(); } return copying; } }

    /// <summary>Takes up the setting, the picture's quality and the blurred picture (<see cref="Haze"/>) again; cheap when none changed.</summary>
    public static void Follow()
    {
        var see = See;
        Haze.Follow();
        var haze = see == OFF ? null : Haze.Now;
        Shader Solid_() => solid ??= new Shader { Code = Head + Solid + Body };
        Shader Clear_() => clear ??= new Shader { Code = Head + Copied + Clear + Body };
        Wear(material, see == OFF ? Solid_() : haze != null ? shared ??= new Shader { Code = Head + Shared + Clear + Body } : Clear_());
        Wear(copying, see == OFF ? Solid_() : Clear_());
        if (haze != null && material != null)
        {
            material.SetShaderParameter("sharp_view", haze.Near);
            material.SetShaderParameter("soft_view", haze.Far);
        }
        void Wear(ShaderMaterial? on, Shader wanted)
        {
            if (on == null) return;
            if (on.Shader != wanted) on.Shader = wanted;
            if (see != OFF) on.SetShaderParameter("least", see == LESS ? 0.93f : 0f);
        }
        if ((clearly, hazed) == (see != OFF, haze != null)) return;
        (clearly, hazed) = (see != OFF, haze != null);
        Changed?.Invoke();
    }

    static bool clearly = true, hazed;
    static event System.Action? Changed;

    /// <summary>A screen with a picture of its own over the world (a mirror, a stage): glass on it shows that, not the world behind.</summary>
    public interface IPicture { }

    /// <summary>What other glass lies on: that is then drawn as lying on white, and needs no copy of the picture.</summary>
    public interface IGround { }

    static bool Within<T>(Node on)
    {
        for (var up = on.GetParent(); up is CanvasItem; up = up.GetParent())
            if (up is T) return true;
        return false;
    }

    /// <summary>
    /// Has the engine copy and blur the picture behind one piece before that is drawn. By itself it would do so for the whole screen,
    /// which costs more than all the rest of the interface. (An item with nothing to draw: the copy comes with it, the blur with the
    /// glass after it. The engine takes the place in pixels of the screen, not in the item's own measure.)
    /// </summary>
    sealed partial class Behind : Node2D
    {
        Vector2 size;
        Rect2 asked;
        bool copies;

        public Behind()
        {
            ShowBehindParent = true;
            SetNotifyTransform(true);
        }

        /// <param name="own">It lies over a picture of a screen's own, so the world's blurred one is no use to it.</param>
        public void For(Vector2 of, bool own) { (size, copies) = (of, own); Ask(); }

        public override void _EnterTree() { Changed += Ask; asked = default; Ask(); }
        public override void _ExitTree() => Changed -= Ask;
        public override void _Notification(int what) { if (what == NotificationTransformChanged) Ask(); }

        void Ask()
        {
            if (!IsInsideTree()) return;
            const float grain = 32, more = 40;
            var at = GetViewportTransform() * GetGlobalTransform() * new Rect2(Vector2.Zero, size);
            // (On whole steps of the smallest copy, or the blur would crawl while a piece moves.)
            var from = ((at.Position - Vector2.One * more) / grain).Floor() * grain;
            var asks = clearly && (copies || !hazed);
            var to = asks ? new Rect2(from, ((at.End + Vector2.One * more) / grain).Ceil() * grain - from) : default;
            if (to == asked) return;
            asked = to;
            RenderingServer.CanvasItemSetCopyToBackbuffer(GetCanvasItem(), asks, to);
        }
    }

    /// <summary>Makes a part glass: call it when its size or its look changes, and <see cref="Draw"/> from its <c>_Draw</c>.</summary>
    public static void Dress(CanvasItem on, Vector2 size, Glaze skin)
    {
        on.SetInstanceShaderParameter(Shape, new Vector4(size.X, size.Y, Mathf.Min(skin.Radius, Mathf.Min(size.X, size.Y) / 2), skin.Reach));
        on.SetInstanceShaderParameter(Top, Plain(skin.Top));
        on.SetInstanceShaderParameter(Foot, Plain(skin.Foot));
        var inside = on.IsInsideTree();
        var lies = inside && on is not GlassPart { Ground: true } && Within<IGround>(on);
        var own = inside && Within<IPicture>(on);
        var made = own ? Copying : Material;
        if (on.Material != made) on.Material = made;
        on.SetInstanceShaderParameter(Make, new Vector4(skin.Lit ? 1 : 0, skin.Shadow, skin.Rim, lies ? 1 : 0));
        if (!inside) return;
        var behind = on.GetNodeOrNull<Behind>("Behind");
        if (lies || skin.Top.A > 0.995f && skin.Foot.A > 0.995f)
        {
            if (behind == null) return;
            on.RemoveChild(behind);
            behind.QueueFree();
            return;
        }
        if (behind == null) on.AddChild(behind = new Behind { Name = "Behind" }, false, Node.InternalMode.Front);
        behind.For(size, own);
    }

    // (Given as a colour, the engine would turn it into light, and every tint came out darker than it is written.)
    static Vector4 Plain(Color c) => new(c.R, c.G, c.B, c.A);

    /// <summary>Draws it, with room round it for its shadow.</summary>
    public static void Draw(CanvasItem on, Vector2 size, Glaze skin)
    {
        var room = skin.Reach * 1.6f + 3;
        on.DrawRect(new Rect2(-room, -room, size.X + room * 2, size.Y + room * 2), Colors.White);
    }

    const string Head = """
        shader_type canvas_item;
        // w, h, corner, how far the shadow spreads: in units.
        instance uniform vec4 shape = vec4(100.0, 40.0, 20.0, 20.0);
        instance uniform vec4 top_tint = vec4(1.0);
        instance uniform vec4 foot_tint = vec4(1.0);
        // lit and round, shadow, rim, lies on other glass
        instance uniform vec4 make = vec4(0.0, 1.0, 1.0, 0.0);
        varying vec2 at;

        void vertex() { at = VERTEX; }

        float box(vec2 p, vec2 half_size, float r) {
            vec2 q = abs(p) - half_size + r;
            return length(max(q, vec2(0.0))) + min(max(q.x, q.y), 0.0) - r;
        }

        """;

    // (The world's picture, blurred once for everything.)
    const string Shared = """
        uniform sampler2D sharp_view : repeat_disable, filter_linear;
        uniform sampler2D soft_view : repeat_disable, filter_linear;

        vec3 behind(vec2 uv, float edge, float unit, vec2 pixel) {
            vec3 soft = textureLod(soft_view, uv, 0.0).rgb;
            return edge > 0.0 ? mix(soft, textureLod(sharp_view, uv, 0.0).rgb, smoothstep(0.0, 0.8, edge)) : soft;
        }

        """;

    // (A blurred copy of its own: the picture's smaller copies, four looks to hide their grain.)
    const string Copied = """
        uniform sampler2D picture : hint_screen_texture, repeat_disable, filter_linear_mipmap;

        vec3 behind(vec2 uv, float edge, float unit, vec2 pixel) {
            float small = max(mix(4.4, 2.0, edge) - log2(max(unit, 0.25)), 0.0);
            vec2 step_ = pixel * exp2(small) * 0.6;
            vec3 sum = textureLod(picture, uv + step_ * vec2(1.0, 0.35), small).rgb;
            sum += textureLod(picture, uv + step_ * vec2(-0.35, 1.0), small).rgb;
            sum += textureLod(picture, uv + step_ * vec2(-1.0, -0.35), small).rgb;
            sum += textureLod(picture, uv + step_ * vec2(0.35, -1.0), small).rgb;
            return sum * 0.25;
        }

        """;

    const string Clear = """
        uniform float least = 0.0;

        vec4 over(vec4 tint, vec2 uv, vec2 pixel, float unit, vec2 out_, float edge) {
            if (tint.a > 0.995) return tint;
            // (On other glass: a white film over it, and what is under that shows through both.)
            if (make.w > 0.5) return tint;
            // The edge bends the picture inward and is a little clearer than the middle.
            float bend = edge * edge * 6.0 / unit;
            vec3 back = behind(uv - out_ * bend * pixel, edge, unit, pixel);
            float grey = dot(back, vec3(0.299, 0.587, 0.114));
            back = clamp(mix(vec3(grey), back, 1.25) * 1.12, 0.0, 1.0);
            grey = dot(back, vec3(0.299, 0.587, 0.114));
            float light = dot(tint.rgb, vec3(0.299, 0.587, 0.114));
            // Clear where the picture is bright, whiter where it is dark: never darker than the softest words need to pass 4.5 to 1.
            float need = clamp((0.765 - grey) / max(light - grey, 0.02), 0.0, 0.97) * step(0.8, light);
            float much = max(max(tint.a, need), least);
            return vec4(mix(back, tint.rgb, much * (1.0 - 0.38 * edge * edge * (1.0 - least))), 1.0);
        }

        """;

    const string Solid = """
        vec4 over(vec4 tint, vec2 uv, vec2 pixel, float unit, vec2 out_, float edge) {
            if (make.w > 0.5) return tint;
            return vec4(mix(vec3(0.80, 0.88, 0.95), tint.rgb, max(tint.a, 0.72)), 1.0);
        }

        """;

    const string Body = """
        void fragment() {
            vec2 half_size = shape.xy * 0.5;
            vec2 p = at - half_size;
            float r = shape.z;
            // How many units a pixel is.
            float unit = max(length(vec2(dFdx(at.x), dFdy(at.x))), 0.0001);
            float d = box(p, half_size, r);
            float inside = clamp(0.5 - d / unit, 0.0, 1.0);

            float shade = 0.0;
            if (make.y > 0.0) {
                float far = box(p - vec2(0.0, shape.w * 0.42), half_size - vec2(shape.w * 0.12), r);
                float wide = 1.0 - smoothstep(-shape.w * 0.9, shape.w, far);
                float near = 1.0 - smoothstep(-1.0, 4.0, box(p - vec2(0.0, 1.6), half_size, r));
                shade = (0.30 * wide * wide + 0.15 * near) * make.y;
            }

            vec4 glass = vec4(0.0);
            if (inside > 0.0) {
                vec2 q = abs(p) - (half_size - r);
                vec2 out_ = q.x > 0.0 && q.y > 0.0 ? normalize(q) : (q.x > q.y ? vec2(1.0, 0.0) : vec2(0.0, 1.0));
                out_ *= sign(p + 0.0001);
                float edge = clamp(1.0 + d / 10.0, 0.0, 1.0) * step(0.001, make.z);
                float down = clamp(at.y / shape.y, 0.0, 1.0);
                float mixed = make.x > 0.5 ? smoothstep(0.0, 0.9, length((at - shape.xy * vec2(0.42, 0.08)) / vec2(max(shape.x * 0.72, shape.y), shape.y))) : smoothstep(0.0, 0.6, down);
                glass = over(mix(top_tint, foot_tint, mixed), SCREEN_UV, SCREEN_PIXEL_SIZE, unit, out_, edge);
                // A faint blue light inside the bottom, and the bright line, strongest where the light comes from.
                float low = clamp((at.y - shape.y + 20.0) / 20.0, 0.0, 1.0);
                glass.rgb = mix(glass.rgb, glass.rgb * vec3(0.80, 0.90, 0.98), low * low * 0.5 * make.z * (make.x > 0.5 ? 0.7 : 1.0));
                float lit = 0.5 + 0.5 * dot(out_, normalize(vec2(-0.45, -1.0)));
                float line = smoothstep(-2.1, -0.9, d) ;
                float rim = line * make.z * (0.40 + 0.6 * lit);
                glass = mix(glass, vec4(1.0), rim);
            }
            inside *= glass.a;
            float whole = inside + shade * (1.0 - clamp(0.5 - d / unit, 0.0, 1.0));
            vec3 mixed_ = mix(vec3(0.031, 0.078, 0.141), glass.rgb, whole > 0.0 ? inside / whole : 0.0);
            COLOR = vec4(mixed_, whole) * COLOR;
        }
        """;
}
