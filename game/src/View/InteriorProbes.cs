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
            var height = 2.6f;
            var centre = new Vector3(s.Plan.GetCenter().X, s.FloorTop + height / 2, s.Plan.GetCenter().Y);
            var probe = new ReflectionProbe
            {
                Name = $"Probe_{s.Id}",
                Size = new Vector3(s.Plan.Size.X, height, s.Plan.Size.Y),
                BoxProjection = true,
                Interior = true,
                // (Reflections only. Asked for its light too, a probe drawn with the roof cut away lit every table top, tub and
                // counter with bare blue sky, in place of the light that bounces round the room.)
                AmbientMode = ReflectionProbe.AmbientModeEnum.Disabled,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
                MaxDistance = Mathf.Max(s.Plan.Size.X, s.Plan.Size.Y) + 2f,
                // A little in from the walls, so the plaster's inside face is in the box.
                OriginOffset = new Vector3(0, 0.2f, 0),
                BlendDistance = 0.4f,
                Intensity = 0.8f,
                EnableShadows = true,
                CullMask = 0xFFFFF,
            };
            parent.AddChild(probe);
            probe.GlobalPosition = centre;
            _probes.Add(probe);
        }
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
