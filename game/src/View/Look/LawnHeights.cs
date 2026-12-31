using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Building;

namespace Hearth.View;

/// <summary>Sample the walking surface once per edit. The mesh, its normals
/// and the moving tufts all use these same samples. A border of level texels
/// lets the grass shader read beyond the edit without stretching the edge.</summary>
public sealed class LawnHeights
{
    const float Step = (float)TerrainGrid.Step;
    readonly Vector2 _start;
    public readonly IReadOnlyList<FieldTerrain> Patches;
    readonly float[] Samples;
    public readonly ImageTexture Texture;
    public static void Bind(ShaderMaterial material, LawnHeights? lawn)
    {
        material.SetShaderParameter("bounds", lawn?.Bounds ?? Vector4.Zero);
        material.SetShaderParameter("elevation", lawn == null ? default(Variant) : lawn.Texture);
    }

    public readonly int Width, Depth;
    public readonly float Margin;
    public Vector4 Bounds => new(_start.X - Step / 2, _start.Y - Step / 2, 1 / (Width * Step), 1 / (Depth * Step));

    public LawnHeights(IReadOnlyList<FieldTerrain> patches)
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
        var sampled = new bool[Samples.Length];
        // Widely separated gardens leave the intervening texels untouched.
        foreach (var p in patches)
        {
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
                    Samples[at] = (float)Occupy.TerrainHeight(patches, _start.X + i * Step, _start.Y + j * Step);
                }
        }
        var data = System.Runtime.InteropServices.MemoryMarshal.AsBytes(Samples.AsSpan()).ToArray();
        using var image = Image.CreateFromData(Width, Depth, false, Image.Format.Rf, data);
        Texture = ImageTexture.CreateFromImage(image);
    }

    public float At(float x, float z)
    {
        int i = (int)((x - _start.X) / Step), j = (int)((z - _start.Y) / Step);
        return (uint)i < Width && (uint)j < Depth ? Samples[j * Width + i] : 0;
    }
}
