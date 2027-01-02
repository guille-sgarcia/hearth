using Godot;
using Hearth.Build;
using System.Collections.Generic;

namespace Hearth.View;

/// <summary>The local bulb and both copies of the shade share a switch, never a neighbour's material.</summary>
public partial class LampView : Node3D
{
    // A finish can be shared across houses. Swap overrides on the instance
    // and never change the imported shade or a cached variant after creation.
    static readonly Dictionary<(BaseMaterial3D Source, float Energy), BaseMaterial3D> Variants = new();
    readonly List<(MeshInstance3D Mesh, int Surface, BaseMaterial3D Source, Material? Original)> _shades = new();

    /// <summary>The game closes: let go of the shared shades.</summary>
    public static void Drop()
    {
        foreach (var shade in Variants.Values) shade.Dispose();
        Variants.Clear();
    }

    static BaseMaterial3D WithEnergy(BaseMaterial3D source, float energy)
    {
        if (source.EmissionEnergyMultiplier == energy) return source;
        if (Variants.TryGetValue((source, energy), out var cached)) return cached;
        var copy = (BaseMaterial3D)source.Duplicate();
        copy.EmissionEnergyMultiplier = energy;
        return Variants[(source, energy)] = copy;
    }

    /// <summary>
    /// How a lamp's light falls off after dark. By the book a bulb is ten times as bright at a hand's breadth as at a metre, and an eye takes that; a picture does
    /// not, and whoever stood beside a lamp had no face left. It falls off gently instead, and gives what it did at <paramref name="same"/> metres: the room is as
    /// light as it was, and skin and white cloth beside the shade keep their colour and their folds. (By day a lamp is as it always was.)
    /// </summary>
    public static (float Energy, float Falloff) Soft(float energy, float falloff, float same, float night, float gentlest = Beside)
    {
        float gentle = Mathf.Lerp(falloff, Mathf.Min(falloff, gentlest), night);
        return (energy * Mathf.Pow(same, gentle - falloff), gentle);
    }
    /// <summary>For a lamp one stands beside, and for a light under a ceiling, half a metre and more over their heads.</summary>
    public const float Beside = 0.45f, Overhead = 0.9f;

    /// <summary>
    /// Lamps standing together share the evening between them: each gives less the more others there are about it, so that four in a corner are a brighter corner and
    /// not four times one. Asked again only when one is lit, put out, set down, taken away or hidden.
    /// </summary>
    public static void Share(List<LampView> lamps)
    {
        if (!_stirred) return;
        _stirred = false;
        foreach (var one in lamps)
        {
            float others = 0;
            if (one.Far && one.IsInsideTree())
                foreach (var other in lamps)
                    if (other != one && other.Far && other._on == true && other.IsVisibleInTree()) others += Mathf.Clamp(1.25f - one.GlobalPosition.DistanceTo(other.GlobalPosition) / 4.8f, 0, 1);
            one._share = 1 / (1 + 0.40f * others);
        }
    }
    static bool _stirred;
    float _share = 1;
    bool Far => _bulb is { OmniRange: > 3 };

    string _id = "";
    Main? _game;
    bool? _on;
    OmniLight3D? _bulb;

    public static void Attach(Node3D model, string stem, string id)
    {
        var lamp = new LampView { Name = "LampView", _id = id };
        Aabb? bounds = null;
        lamp.Learn(model);
        foreach (var (mesh, i, _, _) in lamp._shades)
        {
            if (mesh.VisibilityRangeBegin > 0) continue;
            var by = HomeCopies.Under(mesh, model);
            foreach (var point in mesh.Mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                bounds = bounds?.Expand(by * point) ?? new Aabb(by * point, Vector3.Zero);
        }
        if (bounds == null) { lamp.Free(); return; }
        lamp.Position = bounds.Value.GetCenter();
        // Ash's original bedside light belongs to the lane socket and has its own shadows.
        if (id != "ash-lamp")
        {
            lamp._bulb = new OmniLight3D
            {
                OmniRange = stem == "decor/floor-lamp" ? 6.4f : stem is "decor/ceiling-light" or "dining/chandelier" or "dining/pendant" or "kitchen/pendant" ? 5 : 2.2f,
                LightColor = Color.FromHtml("#ffd394"), LightVolumetricFogEnergy = 0,
                DistanceFadeEnabled = true, DistanceFadeBegin = 14, DistanceFadeLength = 5
            };
            lamp.AddChild(lamp._bulb);
        }
        model.AddChild(lamp);
    }

    /// <summary>The lit surfaces of the model and what they wear.</summary>
    void Learn(Node3D model)
    {
        _shades.Clear();
        foreach (var mesh in BuildKit.Meshes(model))
        {
            if (mesh.Mesh == null || mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) continue;
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                if (mesh.GetActiveMaterial(i) is BaseMaterial3D { EmissionEnabled: true } source)
                    _shades.Add((mesh, i, source, mesh.GetSurfaceOverrideMaterial(i)));
        }
    }

    /// <summary>
    /// Change what the lamps under a node wear. Their shades are first put back as they were without the switch, and the
    /// switch then works on the new ones: it would otherwise bring the old colour back.
    /// </summary>
    public static void Redress(Node3D root, System.Action change)
    {
        var lamps = new List<LampView>();
        foreach (var node in BuildKit.Walk(root)) if (node is LampView lamp) lamps.Add(lamp);
        foreach (var lamp in lamps)
            foreach (var (mesh, surface, _, original) in lamp._shades)
                if (surface < mesh.Mesh.GetSurfaceCount()) mesh.SetSurfaceOverrideMaterial(surface, original);
        change();
        foreach (var lamp in lamps)
        {
            lamp.Learn(lamp.GetParent<Node3D>());
            lamp._on = null;
        }
    }

    public override void _EnterTree()
    {
        for (Node? node = GetParent(); node != null; node = node.GetParent())
        {
            if (node is BuildMode) return;
            if (node is Main main) { _game = main; main.Lamps.Add(this); _stirred = true; break; }
        }
    }

    // (A storey put away takes its lamps with it.)
    public override void _Notification(int what) { if (what == NotificationVisibilityChanged) _stirred = true; }

    public override void _ExitTree()
    {
        _game?.Lamps.Remove(this); _stirred = true;
        _game = null;
    }

    public void Update(LaneState state)
    {
        bool on = state.LampSwitch(_id);
        if (_on != on)
        {
            _on = on; _stirred = true;
            foreach (var (mesh, surface, source, original) in _shades)
            {
                // Ash's baked socket uses a brighter shade than the shop lamp.
                var material = !on ? WithEnergy(source, 0) : _id == "ash-lamp" ? WithEnergy(source, 1.4f) : original;
                if (mesh.GetSurfaceOverrideMaterial(surface) != material)
                    mesh.SetSurfaceOverrideMaterial(surface, material);
            }
            if (_bulb != null) _bulb.Visible = on;
        }
        if (on && _bulb != null)
        {
            float dusk = Mathf.Clamp((Mathf.Abs(12 - state.Hour) - 5) / 2, 0, 1);
            var (energy, falloff) = Soft(Far ? .35f + 2.4f * dusk : .12f + .55f * dusk, 1, Far ? 3 : 1.5f, dusk);
            energy *= Mathf.Lerp(1, _share, dusk);
            if (_bulb.LightEnergy != energy) _bulb.LightEnergy = energy;
            if (_bulb.OmniAttenuation != falloff) _bulb.OmniAttenuation = falloff;
        }
    }
}
