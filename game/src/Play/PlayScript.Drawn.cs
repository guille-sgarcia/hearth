using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Play;

/// <summary>
/// Where things are drawn, against where they are (no pictures):
/// <code>
/// watch on                                        from here on everything in sight is looked at in every frame, whatever the steps after it do
/// watch off                                       fails where something was drawn away from where it was: moved and shown at once, and seen on its way;
///                                                 and where somebody goes on their way out of the house in a towel
/// </code>
/// Everything here moves by the frame, so the engine's drawing between two physics ticks is off (project.godot): with it whoever was put
/// somewhere else was seen on the way there for one picture, and everybody who walked, and the camera, moved by fits and starts.
/// </summary>
public partial class PlayScript
{
    /// <summary>This far off it may be drawn (metres), and as far as the quickest thing goes in the time of a frame (metres a second).</summary>
    const float DrawnOff = 0.3f, Quickest = 15;

    sealed class Seen { public int Frames; public readonly Dictionary<string, (int Times, float Most, int First, string How)> Off = new(); public Each? Look; public double Took; public readonly Dictionary<string, int> Towel = new(); }
    Seen? _seen;

    string? Watch(bool on)
    {
        if (on)
        {
            if (_seen != null) return "it is watched already";
            var seen = _seen = new Seen();
            AddChild(seen.Look = new Each(-2000, (dt) => LookAt(seen, dt)) { ProcessMode = ProcessModeEnum.Always });
            return null;
        }
        if (_seen is not { } done) return "nothing is watched";
        _seen = null;
        done.Look!.QueueFree();
        GD.Print(FormattableString.Invariant($"Drawn: {done.Frames} frames looked at, {done.Off.Count} things drawn away from where they were"));
        foreach (var (what, off) in done.Off.OrderByDescending((o) => o.Value.Most).Take(30)) GD.Print(FormattableString.Invariant($"Drawn: {what}: {off.Times} times, up to {off.Most:0.0} m off, first in frame {off.First} ({off.How})"));
        // (A moment of it is the change itself.)
        if (done.Towel.FirstOrDefault((t) => t.Value > 20) is { Key: not null } bare) return $"{bare.Key} was on the way out of the house in a towel for {bare.Value} frames";
        return done.Off.Count == 0 ? null : $"{done.Off.Count} drawn where they were not, {done.Off.OrderByDescending((o) => o.Value.Most).First().Key} the furthest";
    }

    // (As a frame begins everything is still as the last one drew it.)
    void LookAt(Seen seen, double dt)
    {
        float may = DrawnOff + Quickest * MathF.Max((float)Math.Max(dt, seen.Took), 1 / 60f);
        seen.Took = dt;
        seen.Frames++;
        foreach (var id in _people.Ids)
            if (_session.Agent(id) is { } who && _people.OutInATowel(who)) seen.Towel[id] = seen.Towel.GetValueOrDefault(id) + 1;
        Into(GetTree().Root);

        void Into(Node node)
        {
            if (node is AudioStreamPlayer3D) return;
            if (node is Node3D thing)
            {
                if (!thing.Visible) return;
                Transform3D drawn = thing.GetGlobalTransformInterpolated(), at = thing.GlobalTransform;
                float off = drawn.Origin.DistanceTo(at.Origin);
                if (off > may)
                {
                    // (Names the engine makes up are another's each time.)
                    var what = string.Join('/', thing.GetPath().ToString().Split('/').Skip(3).Select((n) => n.StartsWith('@') ? n.Split('@')[1] : n));
                    var had = seen.Off.GetValueOrDefault(what, (0, 0, seen.Frames, FormattableString.Invariant($"drawn at {drawn.Origin:0.0}, is at {at.Origin:0.0}")));
                    seen.Off[what] = (had.Item1 + 1, MathF.Max(had.Item2, off), had.Item3, had.Item4);
                    return;
                }
            }
            else if (node is CanvasItem or CanvasLayer) return;
            int count = node.GetChildCount();
            for (int i = 0; i < count; i++) Into(node.GetChild(i));
        }
    }
}
