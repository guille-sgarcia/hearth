using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Hearth.People;
using Hearth.Play;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.Creator;

/// <summary>
/// Timing per creator edit (<c>--bench</c> on the creator preview): what it costs to show a look
/// after a swatch pick or a slider drag. Each edit is timed the old way (a whole new figure) and the
/// way the stage now takes it (a recolour, a live shape), a few times, and the medians are printed.
/// </summary>
public static class CreatorBench
{
    sealed record Edit(string Name, string Key, object Value, string Kind);

    static readonly Edit[] Edits =
    {
        new("top colour", "top", "#2f6f4f", "colour"),
        new("trousers colour", "bottom", "#7a3b2b", "colour"),
        new("skin tone", "skin", "#8d5a3b", "colour"),
        new("hair colour", "hairColor", "#c9a35b", "colour"),
        new("eye colour", "eye", "#3a6a9a", "colour"),
        new("lip colour", "lipColor", "#9a2a4a", "colour"),
        new("blush amount", "blush", 0.8, "colour"),
        new("weight slider", "weight", 0.7, "shape"),
        new("jaw slider", "jaw", 0.75, "shape"),
        new("height slider", "height", 0.8, "shape"),
    };

    static double Median(List<double> xs)
    {
        xs.Sort();
        return xs.Count == 0 ? double.NaN : xs[xs.Count / 2];
    }

    public static async System.Threading.Tasks.Task Run(Node host, CoreLook look, int repeats = 5, string only = "")
    {
        var lines = new List<string> { "edit | full rebuild ms | in place: main thread at the edit ms | in place: all on ms (wall, frames included) | each drag step ms | path" };
        // Warm the shaders, the asset and the kept shapes.
        var warm = Person.Build(LookBridge.ToDrawn(look));
        host.AddChild(warm);
        foreach (var edit in Edits)
        {
            if (only != "" && edit.Kind != only && edit.Key != only) continue;
            var next = CoreLook.FromRender(look.ToRender());
            next.Set(edit.Key, edit.Value);
            var drawn = LookBridge.ToDrawn(next);
            var full = new List<double>();
            for (int i = 0; i < repeats; i++)
            {
                var clock = Stopwatch.StartNew();
                var p = Person.Build(drawn);
                full.Add(clock.Elapsed.TotalMilliseconds);
                p.Free();
            }
            var first = new List<double>();
            var step = new List<double>();
            var lands = new List<double>();
            var bindMs = new List<double>();
            string path = "rebuild";
            for (int i = 0; i < repeats; i++)
            {
                // Each try starts from the base look on show, takes the edit, then a few drag steps.
                Person shown;
                using (MeshSource.Keeping()) shown = Person.Build(LookBridge.ToDrawn(look));
                host.AddChild(shown);
                // (As on the stage: the figure binds its clothes and hair while it is on show.)
                var bindClock = Stopwatch.StartNew();
                var binding = shown.Figure.LiveBinding();
                while (!binding.IsCompleted) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                bindMs.Add(bindClock.Elapsed.TotalMilliseconds);
                var clock = Stopwatch.StartNew();
                var done = shown.Edit(drawn);
                first.Add(clock.Elapsed.TotalMilliseconds);
                // (The morph's meshes are made on a worker that may need the main thread: wait frames, not sleep.)
                while (done == Figure.Edited.Waiting)
                {
                    await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                    done = shown.Edit(drawn);
                }
                // (A face repaint lands from a worker; time until it is on.)
                while (shown.Figure.FacePending)
                {
                    await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                    shown.Figure.Settle();
                }
                lands.Add(clock.Elapsed.TotalMilliseconds);
                path = done == Figure.Edited.Done ? (shown.Figure.Live is { Attached: true } live ? $"live morph (bound while on show: {LiveShape.LastBind}; ends and meshes on a worker {live.PrepareMs:0} ms, swapped in on the main thread {live.AttachMs:0.0} ms; {live.Stages})" : "in place") : "rebuild";
                if (done == Figure.Edited.Done)
                {
                    for (int k = 1; k <= 4; k++)
                    {
                        var dragged = CoreLook.FromRender(next.ToRender());
                        if (edit.Value is double d) dragged.Set(edit.Key, Math.Clamp(d - 0.05 * k, 0, 1));
                        else dragged.Set("blush", 0.1 * k);
                        var drawnStep = LookBridge.ToDrawn(dragged);
                        var c = Stopwatch.StartNew();
                        shown.Edit(drawnStep);
                        step.Add(c.Elapsed.TotalMilliseconds);
                    }
                }
                host.RemoveChild(shown);
                shown.Free();
                // (Let the freed figures' meshes go before the next one, on a machine short of memory.)
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            string Ms(List<double> xs) => path == "rebuild" || xs.Count == 0 ? "-" : Median(xs).ToString("0.00");
            lines.Add($"{edit.Name} | {Median(full):0.0} | {Ms(first)} | {Ms(lands)} | {Ms(step)} | {path}");
        }
        warm.QueueFree();
        foreach (var line in lines) GD.Print("BENCH " + line);
    }
}
