using Godot;
using Hearth.Build;
using System.Collections.Generic;

namespace Hearth.View;

/// <summary>The local bulb and both copies of the shade share a switch, never a neighbour's material.</summary>
public partial class LampView : Node3D
{
    readonly List<(BaseMaterial3D Material, float Power)> _shades = new();
    string _id = "";
    public bool? Lit => _on;
    Main? _game;
    bool? _on;
    OmniLight3D? _bulb;

    public static void Attach(Node3D model, string stem, string id)
    {
        var lamp = new LampView { Name = "LampView", _id = id };
        Aabb? bounds = null;
        foreach (var mesh in BuildKit.Meshes(model))
        {
            if (mesh.Mesh == null || mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) continue;
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.GetActiveMaterial(i) is not BaseMaterial3D { EmissionEnabled: true } source) continue;
                var shade = (BaseMaterial3D)source.Duplicate();
                lamp._shades.Add((shade, id == "ash-lamp" ? 1.4f : shade.EmissionEnergyMultiplier));
                mesh.SetSurfaceOverrideMaterial(i, shade);
                if (mesh.VisibilityRangeBegin > 0) continue;
                var by = HomeCopies.Under(mesh, model);
                foreach (var point in mesh.Mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                    bounds = bounds?.Expand(by * point) ?? new Aabb(by * point, Vector3.Zero);
            }
        }
        if (bounds == null) { lamp.Free(); return; }
        lamp.Position = bounds.Value.GetCenter();
        // Ash's original bedside light belongs to the lane socket and has its own shadows.
        if (id != "ash-lamp")
        {
            lamp._bulb = new OmniLight3D
            {
                OmniRange = stem == "decor/floor-lamp" ? 6.4f : 2.2f,
                LightColor = Color.FromHtml("#ffd394"), LightVolumetricFogEnergy = 0,
                DistanceFadeEnabled = true, DistanceFadeBegin = 14, DistanceFadeLength = 5
            };
            lamp.AddChild(lamp._bulb);
        }
        model.AddChild(lamp);
    }

    public override void _EnterTree()
    {
        for (Node? node = GetParent(); node != null; node = node.GetParent())
            if (node is Main main) { _game = main; main.Lamps.Add(this); break; }
    }

    public override void _ExitTree()
    {
        _game?.Lamps.Remove(this);
        _game = null;
    }

    public void Update(LaneState state)
    {
        bool on = state.LampSwitch(_id);
        if (_on != on)
        {
            _on = on;
            foreach (var (shade, power) in _shades) shade.EmissionEnergyMultiplier = on ? power : 0;
            if (_bulb != null) _bulb.Visible = on;
        }
        if (on && _bulb != null)
        {
            float dusk = Mathf.Clamp((Mathf.Abs(12 - state.Hour) - 5) / 2, 0, 1);
            _bulb.LightEnergy = _bulb.OmniRange > 3 ? .35f + 2.4f * dusk : .12f + .55f * dusk;
        }
    }
}
