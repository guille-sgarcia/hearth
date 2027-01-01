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

    public InteriorProbes(LaneIndex lane, Node3D parent)
    {
        foreach (var s in lane.Structures.Values)
        {
            if (s.Kind is not (StructureKind.House or StructureKind.Workplace) || s.Plan.Size == Vector2.Zero) continue;
            // From a little under the floor to a little over the ceiling's face, as far as it goes into the walls. Any higher and the
            // lowest part of the roof stood in the box too: it took the room's light, a dark band at dusk and a red one at night.
            var bottom = s.FloorTop - 0.12f;
            var top = CeilingOf(s) + 0.08f;
            var centre = new Vector3(s.Plan.GetCenter().X, (bottom + top) / 2, s.Plan.GetCenter().Y);
            var probe = new ReflectionProbe
            {
                Name = $"Probe_{s.Id}",
                // Centre the short fade on the wall, rather than fading out
                // before the fill reaches the plaster. Include the floor too.
                Size = new Vector3(s.Plan.Size.X + 0.16f, top - bottom, s.Plan.Size.Y + 0.16f),
                BoxProjection = true,
                Interior = true,
                // Use the windows, not the sky the probe sees through a cut-away roof.
                AmbientMode = ReflectionProbe.AmbientModeEnum.Color,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
                MaxDistance = Mathf.Max(s.Plan.Size.X, s.Plan.Size.Y) + 2f,
                // The room is seen from a standing person's eyes.
                OriginOffset = new Vector3(0, s.FloorTop + 1.5f - centre.Y, 0),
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

    /// <summary>Each box, as it stands in the lane.</summary>
    internal System.Collections.Generic.IEnumerable<(string Name, Aabb Box)> Boxes()
    {
        foreach (var probe in _probes) yield return (probe.Name, new Aabb(probe.GlobalPosition - probe.Size / 2, probe.Size));
    }

    /// <summary>The underside of a building's ceiling; of one that has none, a room's usual height over its floor.</summary>
    static float CeilingOf(LaneStructure s)
    {
        var lowest = float.PositiveInfinity;
        foreach (var mesh in s.Roofs)
            if (HearthMeta.Kind(mesh) == "ceiling") lowest = Mathf.Min(lowest, LaneIndex.WorldBox(mesh).Position.Y);
        return float.IsFinite(lowest) ? lowest : s.FloorTop + 2.16f;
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
