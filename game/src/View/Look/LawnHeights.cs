using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;

namespace Hearth.View;

/// <summary>Sample the walking surface once per edit (on any thread). The mesh, its normals
/// and the moving tufts all use these same samples. A border of level texels
/// lets the grass shader read beyond the edit without stretching the edge.</summary>
public sealed class LawnHeights
{
    const float Step = (float)TerrainGrid.Step;
    readonly Vector2 _start;
    public readonly IReadOnlyList<FieldTerrain> Patches;
    readonly float[] Samples;
    /// <summary>For the shaders of what grows; null until it is handed over (<see cref="Upload"/>).</summary>
    public ImageTexture? Texture { get; private set; }
    public static void Bind(ShaderMaterial material, LawnHeights? lawn)
    {
        material.SetShaderParameter("bounds", lawn?.Bounds ?? Vector4.Zero);
        material.SetShaderParameter("elevation", lawn?.Texture is { } texture ? texture : default(Variant));
    }

    public readonly int Width, Depth;
    public readonly float Margin;
    public Vector4 Bounds => new(_start.X - Step / 2, _start.Y - Step / 2, 1 / (Width * Step), 1 / (Depth * Step));

    public LawnHeights(IReadOnlyList<FieldTerrain> patches, LawnHeights? previous)
    {
        Patches = patches;
        var box = new Rect2((float)patches[0].X, (float)patches[0].Z, 0, 0);
        foreach (var p in patches)
        {
            box = box.Merge(new Rect2((float)(p.X - p.Radius), (float)(p.Z - p.Radius), (float)p.Radius * 2, (float)p.Radius * 2));
            Margin += (float)Math.Abs(p.Height);
        }
        box = box.Grow(Step).Intersection(new Rect2(-54, -42, 200, 90));
        _start = (box.Position / Step).Floor() * Step;
        Width = Mathf.CeilToInt((box.End.X - _start.X) / Step) + 1;
        Depth = Mathf.CeilToInt((box.End.Y - _start.Y) / Step) + 1;
        Samples = new float[Width * Depth];
        // Copy the unchanged grass, aligned to the world grid even when a
        // new edit moves the texture's origin. Re-evaluate only dirty bounds.
        var dirty = new List<FieldTerrain>();
        if (previous == null) dirty.AddRange(patches);
        else
        {
            int dx = Mathf.RoundToInt((previous._start.X - _start.X) / Step);
            int dz = Mathf.RoundToInt((previous._start.Y - _start.Y) / Step);
            int first = Math.Max(0, -dx), count = Math.Min(previous.Width, Width - dx) - first;
            if (count > 0)
                for (int j = Math.Max(0, -dz); j < Math.Min(previous.Depth, Depth - dz); j++)
                    System.Array.Copy(previous.Samples, j * previous.Width + first, Samples, (j + dz) * Width + first + dx, count);
            dirty.AddRange(previous.Patches.Where(p => !patches.Any(p.SameShape)));
            dirty.AddRange(patches.Where(p => !previous.Patches.Any(p.SameShape)));
        }
        var sampled = new bool[Samples.Length];
        foreach (var p in dirty)
        {
            var local = patches.Where(q => Math.Abs(p.X - q.X) <= p.Radius + q.Radius &&
                Math.Abs(p.Z - q.Z) <= p.Radius + q.Radius).ToArray();
            int left = Math.Max(0, (int)((p.X - p.Radius - _start.X) / Step));
            int top = Math.Max(0, (int)((p.Z - p.Radius - _start.Y) / Step));
            int right = Math.Min(Width - 1, (int)((p.X + p.Radius - _start.X) / Step));
            int bottom = Math.Min(Depth - 1, (int)((p.Z + p.Radius - _start.Y) / Step));
            for (int j = top; j <= bottom; j++)
                for (int i = left; i <= right; i++)
                {
                    int at = j * Width + i;
                    if (sampled[at]) continue;
                    sampled[at] = true;
                    Samples[at] = (float)Occupy.TerrainHeight(local, _start.X + i * Step, _start.Y + j * Step);
                }
        }
    }

    /// <summary>The main thread's part.</summary>
    public void Upload()
    {
        if (Texture != null) return;
        var data = System.Runtime.InteropServices.MemoryMarshal.AsBytes(Samples.AsSpan()).ToArray();
        using var image = Image.CreateFromData(Width, Depth, false, Image.Format.Rf, data);
        Texture = ImageTexture.CreateFromImage(image);
    }

    public float At(float x, float z)
    {
        int i = Mathf.RoundToInt((x - _start.X) / Step), j = Mathf.RoundToInt((z - _start.Y) / Step);
        return (uint)i < Width && (uint)j < Depth ? Samples[j * Width + i] : 0;
    }
}
