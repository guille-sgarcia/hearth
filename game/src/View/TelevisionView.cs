using System.Collections.Generic;
using Godot;
using Hearth.Build;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>One shader across the catalogue, with independent power on each near and distant instance.</summary>
public partial class TelevisionView : Node3D
{
    static ShaderMaterial? _picture;
    static readonly StringName Power = "tv_power";
    TelevisionPower _switch = new();
    Vector3? _lastPosition;
    readonly List<MeshInstance3D> _screens = new();
    string _id = "";
    bool _on;
    OmniLight3D? _light;
    Main? _game;

    /// <summary>The game closes: let go of it.</summary>
    public static void Drop() { _picture?.Dispose(); _picture = null; }

    public static void Attach(Node3D model, string stem, string id)
    {
        if (stem is not ("television" or "living/television") && !stem.StartsWith("home/tv-")) return;
        var set = new TelevisionView { Name = "TelevisionView", _id = id };
        foreach (var mesh in BuildKit.Meshes(model))
        {
            if (mesh.Mesh == null || mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) continue;
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.GetActiveMaterial(i) is not BaseMaterial3D mat) continue;
                if (!mat.EmissionEnabled && mat.ResourceName is not ("WarmPicture" or "tv_screen" or "dark_glass")) continue;
                var points = mesh.Mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                if (points.Length == 0) continue;
                var box = new Godot.Aabb(points[0], Vector3.Zero);
                foreach (var p in points) box = box.Expand(p);
                var c = box.GetCenter();
                mesh.SetSurfaceOverrideMaterial(i, _picture ??= new ShaderMaterial
                {
                    Shader = GD.Load<Shader>("res://src/View/television.gdshader")
                });
                mesh.SetInstanceShaderParameter("tv_rect", new Vector4(c.X, c.Y, box.Size.X, box.Size.Y));
                mesh.SetInstanceShaderParameter("tv_front", box.End.Z);
                set._screens.Add(mesh);
                set.Position = HomeCopies.Under(mesh, model) * new Vector3(c.X, c.Y, box.End.Z);
            }
        }
        if (set._screens.Count == 0) { set.Free(); return; }
        model.AddChild(set);
    }

    public override void _EnterTree()
    {
        for (Node? node = GetParent(); node != null; node = node.GetParent())
        {
            // Build mode edits a separate model while the saved watch action is
            // paused. Its preview must not replay that action at the new spot.
            if (node is BuildMode) return;
            if (node is Main main) { _game = main; main.Televisions.Add(this); break; }
        }
    }

    public override void _ExitTree()
    {
        _game?.Televisions.Remove(this);
        _game = null;
    }

    public void Update(SimSnapshot snapshot, float hour, double seconds)
    {
        var at = GlobalPosition;
        if (_lastPosition is { } previous && !at.IsEqualApprox(previous)) _switch = new();
        _lastPosition = at;
        bool on = _switch.Update(snapshot, _id, seconds);
        if (_on != on)
        {
            _on = on;
            foreach (var screen in _screens) screen.SetInstanceShaderParameter(Power, on ? 1f : 0f);
        }
        float night = Mathf.SmoothStep(5.5f, 8f, Mathf.Abs(hour - 12));
        if (!on || night <= 0 || PictureSettings.Applied == PictureQuality.Low)
        {
            if (_light != null) _light.Visible = false;
            return;
        }
        if (_light == null)
        {
            _light = new OmniLight3D
            {
                Position = new Vector3(0, .12f, .68f), LightColor = new Color("#97c9ea"),
                OmniRange = 2.65f, OmniAttenuation = 1.25f, ShadowEnabled = false,
                LightIndirectEnergy = 0, LightVolumetricFogEnergy = 0
            };
            AddChild(_light);
        }
        _light.Visible = true;
        _light.LightEnergy = .44f * night;
    }
}
