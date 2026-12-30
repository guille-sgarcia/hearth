using System;
using System.Linq;
using Godot;
using Hearth.View;

namespace Hearth.Play;

// For paired Linux diagnostics only. Never changes a player's saved settings.
public partial class Bench
{
    readonly string[] _cuts = (System.Environment.GetEnvironmentVariable("SPEED_CUTS") ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries);
    string Variant => _cuts.Length == 0 ? "" : _cuts[_at / _tourSize];
    bool _autoAdded;

    void ConfigureCut()
    {
        if (_cuts.Length == 0) return;
        var cut = Variant;
        var lane = _game.View;
        var env = _game.Air.Env;
        var view = GetViewport();
        if (cut == "auto" && !_autoAdded)
        {
            AddChild(new FrameKeeper());
            _autoAdded = true;
        }
        if (cut == "ssao") env.SsaoEnabled = false;
        if (cut == "fog") env.VolumetricFogEnabled = false;
        if (cut == "gi") env.SdfgiEnabled = false;
        if (cut == "msaa") view.Msaa3D = Viewport.Msaa.Disabled;
        if (cut == "post") { env.GlowEnabled = false; env.AdjustmentEnabled = false; }
        if (cut == "scale60") PictureSettings.SetScale(view, .6f);
        foreach (var node in lane.GetChildren().OfType<ReflectionProbe>())
            node.Visible = cut != "probes";
        if (lane.Materials.Flora is { } flora) flora.Visible = cut != "trees";
        if (lane.Materials.Tufts is { } grass) grass.Visible = cut != "grass";
        foreach (var node in lane.Batches.GetChildren().OfType<MeshInstance3D>())
            if (node.Name.ToString().EndsWith("_glass", StringComparison.Ordinal))
                node.Layers = cut == "glass" ? 0u : 1u;
        foreach (var light in GetTree().Root.FindChildren("*", "Light3D", true, false).OfType<Light3D>())
            RenderingServer.LightSetShadow(light.GetBase(), cut != "shadows" && light.ShadowEnabled);
        _scale = view.Scaling3DScale;
    }
}
