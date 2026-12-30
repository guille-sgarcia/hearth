using System;
using System.IO;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>Welded position offsets baked by tools/sculpt.py, before proportions and skinning.</summary>
internal static class FaceSculpt
{
    readonly record struct Key(int Vertex, Vector3 Feminine, Vector3 Masculine, Vector3 Child, Vector3 Smile);
    static readonly Lazy<Key[]> Keys = new(Read);

    static Key[] Read()
    {
        var bytes = typeof(FaceSculpt).Assembly.GetName().Name == "Hearth"
            ? Godot.FileAccess.GetFileAsBytes("res://src/People/Form/sculpt.bin")
            : File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "sculpt.bin"));
        using var reader = new BinaryReader(new MemoryStream(bytes));
        if (reader.ReadUInt32() != 0x31504353 || reader.ReadInt32() != HumanAsset.Shared.Welded)
            throw new InvalidDataException("sculpt.bin: expected SCP1 on the current MakeHuman cage");
        var keys = new Key[reader.ReadInt32()];
        Vector3 Delta() => new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) * 0.00001f;
        for (int i = 0; i < keys.Length; i++)
            keys[i] = new Key(reader.ReadUInt16(), Delta(), Delta(), Delta(), Delta());
        return keys;
    }

    static void Add(float[] p, int v, Vector3 d)
    {
        p[3 * v] += d.X;
        p[3 * v + 1] += d.Y;
        p[3 * v + 2] += d.Z;
    }

    internal static void Shape(Appearance look, float[] p, float male)
    {
        float youth = (float)Growth.Youth(look);
        foreach (ref readonly var k in Keys.Value.AsSpan())
            Add(p, k.Vertex, k.Feminine.Lerp(k.Masculine, male) + k.Child * youth);
    }

    internal static void Smile(float[] d)
    {
        foreach (ref readonly var k in Keys.Value.AsSpan()) Add(d, k.Vertex, k.Smile);
    }

    /// <summary>Fit the inner rim to the actual globe after the creator and growth
    /// morphs. Carry the correction through the adjacent lid, not just the seam.</summary>
    internal static void FitLids(MorphedHuman human)
    {
        var asset = human.Asset;
        var p = human.Positions;
        var (start, adjacent) = asset.Neighbours();
        float radius = (human.Joint("eyeTopL") - human.Joint("eyeL")).Length();
        var shift = new float[asset.Welded];
        var layer = new byte[asset.Welded];
        var rings = new System.Collections.Generic.List<int>(1200);
        foreach (string side in new[] { "L", "R" })
        {
            var centre = human.Joint("eye" + side);
            foreach (int v in asset.Landmarks["eyeLoop" + side])
            {
                var offset = new Vector3(p[3 * v], p[3 * v + 1], p[3 * v + 2]) - centre;
                // The inner edge sits just *inside* the globe, the outer skin above it.
                float z = MathF.Sqrt(MathF.Max(0, 0.98f * radius * radius - offset.X * offset.X - offset.Y * offset.Y));
                shift[v] = Math.Clamp(z - offset.Z, -0.002f, 0.003f);
                layer[v] = 1;
                rings.Add(v);
            }
        }
        int begin = 0;
        for (byte ring = 1; ring <= 6; ring++)
        {
            int end = rings.Count;
            for (int i = begin; i < end; i++)
            {
                int v = rings[i];
                for (int j = start[v]; j < start[v + 1]; j++)
                {
                    int u = adjacent[j];
                    if (layer[u] != 0) continue;
                    float sum = 0;
                    int count = 0;
                    for (int h = start[u]; h < start[u + 1]; h++)
                        if (layer[adjacent[h]] == ring) { sum += shift[adjacent[h]]; count++; }
                    layer[u] = (byte)(ring + 1);
                    shift[u] = 0.72f * sum / count;
                    rings.Add(u);
                }
            }
            begin = end;
        }
        foreach (int v in rings) p[v * 3 + 2] += shift[v];
    }
}
