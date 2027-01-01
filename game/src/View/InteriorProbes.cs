using Godot;

namespace Hearth.View;

/// <summary>
/// One box-projected reflection probe inside each closed house and workplace,
/// in interior mode, so a polished floor or a window pane indoors reflects the
/// room around it instead of the open sky. Drawn once when the lane loads
/// (rooms do not move); <see cref="Refresh"/> redraws them after the light
/// changes a lot (day to night).
/// </summary>
public sealed class InteriorProbes
{
    readonly System.Collections.Generic.List<ReflectionProbe> _probes = new();
    static int Room => (int)ProjectSettings.GetSetting("rendering/reflections/reflection_atlas/reflection_count");

    public InteriorProbes(LaneIndex lane, Node3D parent)
    {
        foreach (var s in lane.Structures.Values)
        {
            if (s.Kind is not (StructureKind.House or StructureKind.Workplace) || s.Plan.Size == Vector2.Zero) continue;
            // (One more than the atlas holds, all in view at once, and the renderer gives up altogether.)
            if (_probes.Count >= Room)
            {
                GD.PushWarning($"InteriorProbes: no room for {s.Id}. Raise reflection_count in project.godot");
                continue;
            }
            var height = 2.6f;
            var centre = new Vector3(s.Plan.GetCenter().X, s.FloorTop + height / 2, s.Plan.GetCenter().Y);
            var probe = new ReflectionProbe
            {
                Name = $"Probe_{s.Id}",
                // Centre the short fade on the wall, rather than fading out
                // before the fill reaches the plaster. Include the floor too.
                Size = new Vector3(s.Plan.Size.X + 0.16f, height + 0.24f, s.Plan.Size.Y + 0.16f),
                BoxProjection = true,
                Interior = true,
                // Use the windows, not the sky the probe sees through a cut-away roof.
                AmbientMode = ReflectionProbe.AmbientModeEnum.Color,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
                MaxDistance = Mathf.Max(s.Plan.Size.X, s.Plan.Size.Y) + 2f,
                OriginOffset = new Vector3(0, 0.2f, 0),
                BlendDistance = 0.12f,
                Intensity = 0.8f,
                EnableShadows = true,
                CullMask = 0xFFFFF,
            };
            parent.AddChild(probe);
            probe.GlobalPosition = centre;
            float glazing = 0;
            foreach (var pane in s.Glass)
            {
                var size = LaneIndex.WorldBox(pane).Size;
                glazing += size.Y * Mathf.Max(size.X, size.Z);
            }
            float windows = Mathf.SmoothStep(0, 0.13f, glazing / s.Plan.Area);
            probe.AmbientColorEnergy = Mathf.Lerp(0.34f, 1f, windows);
            _probes.Add(probe);
        }
    }

    Color _last;

    // The sun still casts the window shapes. Supply the diffuse sky that reaches
    // the rest of the room, without a light or shadow map per window.
    public void WindowLight(float altitude, float cover)
    {
        float day = Mathf.SmoothStep(-0.08f, 0.46f, altitude);
        float twilight = Mathf.SmoothStep(-0.55f, -0.12f, altitude);
        // The probe reaches every wall. Leave blue twilight to the sky seen
        // through the windows, and preserve the falloff of the warm lamps.
        var night = new Color(0.098f, 0.044f, 0.012f);
        var dusk = new Color(0.160f, 0.077f, 0.024f);
        var noon = new Color(0.63f, 0.62f, 0.70f).Lerp(new Color(0.58f, 0.57f, 0.57f), cover);
        var bounce = night.Lerp(dusk, twilight).Lerp(noon, day);
        var change = bounce - _last;
        if (new Vector3(change.R, change.G, change.B).LengthSquared() < 0.000009f) return;
        _last = bounce;
        var colour = bounce.LinearToSrgb();
        foreach (var probe in _probes) probe.AmbientColor = colour;
    }

    /// <summary>Redraw every probe (each is drawn over a few frames).</summary>
    public void Refresh()
    {
        foreach (var probe in _probes)
        {
            // Toggling the mode asks the renderer for a fresh capture.
            probe.UpdateMode = ReflectionProbe.UpdateModeEnum.Always;
            probe.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;
        }
    }
}
