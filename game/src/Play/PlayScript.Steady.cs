using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.Play;

/// <summary>
/// A house drawn anew in part while it is looked at (no pictures):
/// <code>
/// steady SECONDS PIECE FINISH,FINISH...           the piece painted over and over, twice a second; no wall and no part of that piece may leap from one frame to the next
/// </code>
/// What is compared is what is drawn: the engine draws between where a thing was and where it is, so a lid put up in the frame it was made in is seen half shut.
/// </summary>
public partial class PlayScript
{
    /// <summary>A wall leaps when its height changes by more than this share of it in a frame, a part when it moves this far (metres) or turns this much (radians).</summary>
    const float WallLeap = 0.25f, PartLeap = 0.12f, TurnLeap = 0.3f;

    async Task<string?> Steady(double seconds, string kind, string[] finishes)
    {
        if (GetTree().Root.FindChild("PlayHouse", true, false) is not { } houses) return "no house is drawn";
        var (was, now) = (new Dictionary<string, Transform3D>(), new Dictionary<string, Transform3D>());
        var leaps = new Dictionary<string, (int Times, float Most)>();
        double passed = 0, next = 0;
        int painted = 0, frames = 0, walls = 0, parts = 0, down = 0;
        while (passed < seconds)
        {
            if (passed >= next)
            {
                next += 0.5;
                if (await Given($"repaint {kind} {finishes[painted++ % finishes.Length]}") is { } wrong) return wrong;
            }
            // (A script's turn comes as a frame begins: everything is still as the last one drew it.)
            await Frames(1);
            passed += GetProcessDeltaTime();
            frames++;
            now.Clear();
            foreach (var house in houses.GetChildren())
                foreach (var node in house.GetChildren().OfType<Node3D>())
                {
                    if (!node.HasMeta("hearth_build") || !node.IsVisibleInTree() || node.IsQueuedForDeletion()) continue;
                    var what = node.GetMeta("hearth_build").AsString();
                    if (what == "wall") now[$"wall {house.Name}/{node.Name}"] = node.GetGlobalTransformInterpolated();
                    else if (what == "piece" && node.Name.ToString().Contains(kind, StringComparison.OrdinalIgnoreCase)) Parts(node, $"part {node.Name}");
                }
            (walls, parts) = (Math.Max(walls, now.Keys.Count((k) => k[0] == 'w')), Math.Max(parts, now.Keys.Count((k) => k[0] == 'p')));
            down = Math.Max(down, now.Count((n) => n.Key[0] == 'w' && n.Value.Basis.Y.Length() < 0.5f));
            foreach (var (key, at) in now)
            {
                if (!was.TryGetValue(key, out var before)) continue;
                float by = key[0] == 'w' ? MathF.Abs(at.Basis.Y.Length() - before.Basis.Y.Length()) / WallLeap
                    : MathF.Max(at.Origin.DistanceTo(before.Origin) / PartLeap, at.Basis.Orthonormalized().GetRotationQuaternion().AngleTo(before.Basis.Orthonormalized().GetRotationQuaternion()) / TurnLeap);
                if (by <= 1) continue;
                var had = leaps.GetValueOrDefault(key);
                leaps[key] = (had.Times + 1, MathF.Max(had.Most, by));
            }
            (was, now) = (now, was);
        }
        GD.Print($"Steady: {kind} painted {painted} times in {frames} frames, {walls} walls ({down} of them down) and {parts} parts looked at; {leaps.Count} leapt");
        foreach (var (key, leap) in leaps.OrderByDescending((l) => l.Value.Times).Take(12)) GD.Print($"Steady: {key} leapt {leap.Times} times, at most {leap.Most:0.0} times what it may");
        return parts == 0 ? $"no {kind} is drawn by a house" : leaps.Count == 0 ? null : $"{leaps.Count} leapt, {leaps.OrderByDescending((l) => l.Value.Times).First().Key} the most";

        void Parts(Node3D node, string path)
        {
            now[path] = node.GetGlobalTransformInterpolated();
            foreach (var child in node.GetChildren()) if (child is Node3D { Visible: true } part) Parts(part, $"{path}/{part.Name}");
        }
    }
}
