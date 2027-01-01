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
    /// <summary>Does something in every frame, first or last of all.</summary>
    sealed partial class Each(int turn, System.Action<double> does) : Node
    {
        public override void _Ready() => ProcessPriority = turn;
        public override void _Process(double delta) => does(delta);
    }

    /// <summary>A wall leaps when its height changes by more than this share of it in a frame (and what it sinks by itself in that time), a part when it moves this far (metres) or turns this much (radians; and what a door swings by itself in that time).</summary>
    const float WallLeap = 0.25f, PartLeap = 0.12f, TurnLeap = 0.3f, Swings = 9;

    async Task<string?> Steady(double seconds, string kind, string[] finishes)
    {
        if (GetTree().Root.FindChild("PlayHouse", true, false) is not { } houses) return "no house is drawn";
        var (was, now) = (new Dictionary<string, Transform3D>(), new Dictionary<string, Transform3D>());
        var seen = new Dictionary<string, double>();
        // (A house may be drawn anew between two frames, and is then seen here before anybody else sees it: only what stood there as the last frame was drawn counts.)
        var stood = new HashSet<ulong>();
        var leaps = new Dictionary<string, (int Times, float Most)>();
        double passed = 0, next = 0, had = 0, prior = 0, ago = 0;
        int painted = 0, frames = 0, walls = 0, parts = 0, down = 0;
        // (Every frame is looked at, those too in which the script waits for the sim. As one begins everything is still as the last one drew it.)
        Each first = new(-2000, Look), last = new(2000, (_) => { stood.Clear(); foreach (var house in houses.GetChildren()) foreach (var node in house.GetChildren()) stood.Add(node.GetInstanceId()); });
        AddChild(first); AddChild(last);
        string? wrong = null;
        while (passed < seconds && wrong == null)
        {
            if (passed >= next)
            {
                next += 0.5;
                wrong = await Given($"repaint {kind} {finishes[painted++ % finishes.Length]}");
            }
            await Frames(1);
        }
        first.QueueFree(); last.QueueFree();
        if (wrong != null) return wrong;
        GD.Print($"Steady: {kind} painted {painted} times in {frames} frames, {walls} walls ({down} of them down) and {parts} parts looked at; {leaps.Count} leapt");
        foreach (var (key, leap) in leaps.OrderByDescending((l) => l.Value.Times).Take(12)) GD.Print($"Steady: {key} leapt {leap.Times} times, at most {leap.Most:0.0} times what it may");
        return parts == 0 ? $"no {kind} is drawn by a house" : leaps.Count == 0 ? null : $"{leaps.Count} leapt, {leaps.OrderByDescending((l) => l.Value.Times).First().Key} the most";

        void Look(double dt)
        {
            // (What stands there was moved in the last frame, by as long as that one had: a door goes on further in the one after a slow one.)
            (passed, ago, prior, had) = (passed + had, prior, had, dt);
            frames++;
            now.Clear();
            foreach (var house in houses.GetChildren())
                foreach (var node in house.GetChildren().OfType<Node3D>())
                {
                    if (!stood.Contains(node.GetInstanceId()) || !node.HasMeta("hearth_build") || !node.IsVisibleInTree() || node.IsQueuedForDeletion()) continue;
                    var what = node.GetMeta("hearth_build").AsString();
                    if (what == "wall") now[$"wall {house.Name}/{node.Name}"] = node.GetGlobalTransformInterpolated();
                    else if (what == "piece" && node.Name.ToString().Contains(kind, StringComparison.OrdinalIgnoreCase)) Parts(node, $"part {node.Name}");
                }
            (walls, parts) = (Math.Max(walls, now.Keys.Count((k) => k[0] == 'w')), Math.Max(parts, now.Keys.Count((k) => k[0] == 'p')));
            down = Math.Max(down, now.Count((n) => n.Key[0] == 'w' && n.Value.Basis.Y.Length() < 0.5f));
            foreach (var (key, at) in now)
            {
                if (!was.TryGetValue(key, out var before)) continue;
                // (The frame a thing is made anew in is passed over: one or two may lie between. And the picture is up to a tick behind: some of what the frame before did is seen only now.)
                float gone = (float)(passed - seen[key] + ago);
                float by = key[0] == 'w' ? MathF.Abs(at.Basis.Y.Length() - before.Basis.Y.Length()) / (WallLeap + 1 - MathF.Exp(-9 * gone))
                    : MathF.Max(at.Origin.DistanceTo(before.Origin) / PartLeap, at.Basis.Orthonormalized().GetRotationQuaternion().AngleTo(before.Basis.Orthonormalized().GetRotationQuaternion()) / (TurnLeap + Swings * gone));
                if (by <= 1) continue;
                var sofar = leaps.GetValueOrDefault(key);
                leaps[key] = (sofar.Times + 1, MathF.Max(sofar.Most, by));
            }
            foreach (var (key, at) in now) (was[key], seen[key]) = (at, passed);
        }

        void Parts(Node3D node, string path)
        {
            now[path] = node.GetGlobalTransformInterpolated();
            foreach (var child in node.GetChildren()) if (child is Node3D { Visible: true } part) Parts(part, $"{path}/{part.Name}");
        }
    }
}
