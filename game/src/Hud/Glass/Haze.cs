using System;
using Godot;
using Godot.Collections;

namespace Hearth.Hud.Glass;

/// <summary>
/// The picture small and blurred, made once a frame for all the glass on the screen: right after the world is drawn and before its
/// own finishing, so no piece needs a copy of the screen (<see cref="Pane"/>). While the camera rests one lasts for two frames (<see cref="Lasts"/>).
/// It works only on the window's own picture, and only while glass is shown.
/// </summary>
public partial class Haze : CompositorEffect
{
    const int NEAR = 270, FAR = 135;
    const string SHADER = "res://ui/glass/haze.glsl";

    /// <summary>The one at work, once it has a picture to show.</summary>
    public static Haze? Now { get; private set; }

    /// <summary>A quarter of the picture, for the bent edge; and an eighth, blurred.</summary>
    public Texture2Drd Near { get; private set; } = new();
    public Texture2Drd Far { get; private set; } = new();

    readonly Godot.Environment look;
    readonly Rid window;
    readonly byte[] push = new byte[48];
    readonly Rid[] sets = new Rid[3];
    RenderingDevice? card;
    Rid shader, pipe, linear, near, half, far, picture;
    Vector2I size;
    Transform3D stood;
    readonly System.Collections.Generic.List<Rid> old = [];
    bool gone, made, seen = true;
    int skipped;

    /// <summary>How many frames one picture lasts while the camera rests. A stage's cloth hardly changes behind its glass: it says more.</summary>
    public int Lasts { get; set; } = 2;
    static Haze? one;
    /// <summary>The one it stands in for: the game's, while a screen with a world of its own is open.</summary>
    Haze? under;

    // (The engine makes one of these by itself when it reads the scripts.)
    public Haze() : this(new Godot.Environment(), default) { }

    Haze(Godot.Environment look, Rid window)
    {
        (this.look, this.window) = (look, window);
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = true;
    }

    /// <summary>Puts it on the picture of a world: the game's in the window, or that of a stage that fills the window. Nothing happens where there is no graphics card to ask (a test without a window).</summary>
    public static Haze? On(WorldEnvironment world, Viewport window)
    {
        if (RenderingServer.GetRenderingDevice() == null || world.Environment is not { } look) return null;
        var made = new Haze(look, window.GetViewportRid());
        world.Compositor = new Compositor { CompositorEffects = new Array<CompositorEffect> { made } };
        made.under = one;
        one = made;
        Follow();
        return made;
    }

    /// <summary>Whether there is any glass to see; it rests while there is not.</summary>
    public static void Shows(bool on) { if (one != null) one.seen = on; Follow(); }

    /// <summary>It rests while the glass is solid too.</summary>
    internal static void Follow() { if (one is { gone: false }) one.Enabled = one.seen && Pane.See != Pane.OFF; }

    /// <summary>Stops it and gives back what it holds; the glass then copies the screen again.</summary>
    public void Leave()
    {
        if (gone) return;
        gone = true;
        Enabled = false;
        var before = under is { gone: false } ? under : null;
        if (one == this) { one = before; Follow(); }
        if (Now == this) { Now = before?.Near.TextureRdRid.IsValid == true ? before : null; Pane.Follow(); }
        Near.TextureRdRid = Far.TextureRdRid = default;
        Near.Dispose();
        Far.Dispose();
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            Drop();
            if (card == null) return;
            foreach (var one in new[] { linear, shader }) if (one.IsValid) card.FreeRid(one);
        }));
    }

    void Drop()
    {
        if (card == null) return;
        // (What was made from a texture goes with it.)
        foreach (var one in new[] { near, half, far }) if (one.IsValid) card.FreeRid(one);
        foreach (var one in old) if (one.IsValid) card.FreeRid(one);
        old.Clear();
        near = half = far = picture = default;
    }

    bool Begin()
    {
        if (card != null) return pipe.IsValid;
        card = RenderingServer.GetRenderingDevice();
        if (GD.Load<RDShaderFile>(SHADER)?.GetSpirV() is not { } code) return false;
        shader = card.ShaderCreateFromSpirV(code);
        if (!shader.IsValid) return false;
        pipe = card.ComputePipelineCreate(shader);
        linear = card.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
        return pipe.IsValid;
    }

    Rid Made(Vector2I of) => card!.TextureCreate(new RDTextureFormat
    {
        Width = (uint)of.X, Height = (uint)of.Y, Format = RenderingDevice.DataFormat.R8G8B8A8Unorm,
        UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit,
    }, new RDTextureView());

    Rid Set(Rid from, Rid to)
    {
        var a = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 0 };
        a.AddId(linear);
        a.AddId(from);
        var b = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 1 };
        b.AddId(to);
        return card!.UniformSetCreate(new Array<RDUniform> { a, b }, shader, 0);
    }

    static Vector2I At(Vector2I size, int high) => new(Mathf.Max(1, Mathf.RoundToInt(size.X * (float)high / size.Y)), high);

    public override void _RenderCallback(int type, RenderData data)
    {
        if (gone || data.GetRenderSceneBuffers() is not RenderSceneBuffersRD buffers) return;
        if (buffers.GetRenderTarget() != RenderingServer.ViewportGetRenderTarget(window)) return;
        var now = buffers.GetInternalSize();
        if (now.X < 8 || now.Y < 8 || !Begin()) return;
        var stands = data.GetRenderSceneData().GetCamTransform();
        var fresh = false;
        if (!near.IsValid || At(now, NEAR) != At(size, NEAR))
        {
            // (The glass still shows the last ones: they go once it has the new.)
            old.AddRange([near, half, far]);
            size = now;
            made = true;
            (near, half, far) = (Made(At(size, NEAR)), Made(At(size, FAR)), Made(At(size, FAR)));
            (sets[1], sets[2]) = (Set(near, half), Set(half, far));
            fresh = true;
        }
        // (Say false: the call without it is the engine's old one, and gives the picture before its corners are smoothed, which read as an
        // ordinary one is a jumble of the view.)
        var from = buffers.GetColorLayer(0, false);
        if (from != picture || !card!.UniformSetIsValid(sets[0]))
        {
            if (sets[0].IsValid && card!.UniformSetIsValid(sets[0])) card.FreeRid(sets[0]);
            sets[0] = Set(picture = from, near);
            fresh = true;
        }
        if (!fresh && stands == stood && ++skipped < Lasts) return;
        (skipped, stood) = (0, stands);

        // (The engine's own sums for its AgX curve.)
        const float middle = 0.1841865f;
        float contrast = look.TonemapAgxContrast, bent = Mathf.Pow(middle, contrast), toe = (1 / middle - 1) * bent;
        var slope = contrast * Mathf.Pow(middle, contrast - 1) * toe / ((bent + toe) * (bent + toe));
        var wide = look.TonemapAgxWhite - middle;
        wide = wide * wide / (1 - middle) * slope;
        var adjusts = look.AdjustmentEnabled;
        for (var pass = 0; pass < 3; pass++)
        {
            var to = At(size, pass == 0 ? NEAR : FAR);
            Say(0, to.X); Say(1, to.Y); Say(2, pass);
            Say(3, look.TonemapExposure); Say(4, contrast); Say(5, toe); Say(6, slope); Say(7, wide);
            Say(8, adjusts ? look.AdjustmentBrightness : 1); Say(9, adjusts ? look.AdjustmentContrast : 1); Say(10, adjusts ? look.AdjustmentSaturation : 1);
            var list = card!.ComputeListBegin();
            card.ComputeListBindComputePipeline(list, pipe);
            card.ComputeListBindUniformSet(list, sets[pass], 0);
            card.ComputeListSetPushConstant(list, push, (uint)push.Length);
            card.ComputeListDispatch(list, (uint)(to.X + 7) / 8, (uint)(to.Y + 7) / 8, 1);
            card.ComputeListEnd();
        }
        if (made) { made = false; Callable.From(Shown).CallDeferred(); }
    }

    void Shown()
    {
        if (gone || !near.IsValid) return;
        // (New ones, not the old ones told of a new picture: what is drawn with them would go on showing the last.)
        (Near, Far) = (new Texture2Drd { TextureRdRid = near }, new Texture2Drd { TextureRdRid = far });
        foreach (var one in old) if (one.IsValid) card!.FreeRid(one);
        old.Clear();
        Now = this;
        Pane.Follow();
    }

    void Say(int at, int what) => BitConverter.TryWriteBytes(push.AsSpan(at * 4), what);
    void Say(int at, float what) => BitConverter.TryWriteBytes(push.AsSpan(at * 4), what);
}
