using System;
using System.IO;
using System.IO.Compression;

namespace Hearth.Core.Sim.Look;

/// <summary>
/// A mesh's vertex streams kept small in memory. Floats are put on a 16-bit grid between each component's
/// lowest and highest value (a person's positions to about 0.03 mm), each value taken from the one before
/// it, split into its low and high bytes and deflated; whole numbers the same way without the grid. It is
/// what a play figure keeps so that a shape change need not read its meshes back from the renderer.
/// </summary>
public static class StreamPack
{
    /// <summary>One packed stream: how many values, how many a vertex, and the bytes.</summary>
    public sealed class Packed
    {
        public required int Count { get; init; }
        public required int Stride { get; init; }
        public required float[] Low { get; init; }
        public required float[] Step { get; init; }
        public required byte[] Bytes { get; init; }
        /// <summary>Bytes held.</summary>
        public int Size => Bytes.Length + (Low.Length + Step.Length) * 4;
    }

    /// <summary>
    /// Pack floats, <paramref name="stride"/> a vertex. <paramref name="levels"/> is how finely each
    /// component's range is divided (at most 65535): directions and colours need far fewer than positions.
    /// </summary>
    public static Packed Floats(ReadOnlySpan<float> values, int stride, int levels = 65535)
    {
        int count = values.Length, items = count / stride;
        var low = new float[stride]; var step = new float[stride];
        var planes = new byte[count * 2];
        for (int c = 0; c < stride; c++)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (int i = c; i < count; i += stride) { float v = values[i]; if (v < lo) lo = v; if (v > hi) hi = v; }
            if (items == 0) lo = hi = 0;
            low[c] = lo; step[c] = (hi - lo) / levels;
            float scale = hi > lo ? levels / (hi - lo) : 0;
            int before = 0, at = c * items;
            for (int i = c, k = 0; i < count; i += stride, k++)
            {
                int q = Math.Clamp((int)((values[i] - lo) * scale + 0.5f), 0, levels);
                int d = Zig((short)(q - before));
                before = q;
                planes[at + k] = (byte)d;
                planes[count + at + k] = (byte)(d >> 8);
            }
        }
        return new Packed { Count = count, Stride = stride, Low = low, Step = step, Bytes = Deflate(planes) };
    }

    /// <summary>The floats back, each within about half a step of what was packed.</summary>
    public static float[] Floats(Packed p)
    {
        var output = new float[p.Count];
        Floats(p, output);
        return output;
    }

    public static void Floats(Packed p, Span<float> output)
    {
        int count = p.Count, stride = p.Stride, items = count / stride;
        var planes = Inflate(p.Bytes, count * 2);
        for (int c = 0; c < stride; c++)
        {
            float lo = p.Low[c], step = p.Step[c];
            ushort q = 0;
            int at = c * items;
            for (int i = c, k = 0; i < count; i += stride, k++)
            {
                q = unchecked((ushort)(q + Zag(planes[at + k] | planes[count + at + k] << 8)));
                output[i] = lo + q * step;
            }
        }
    }

    /// <summary>Pack whole numbers exactly (indices, bones), each taken from the one <paramref name="stride"/> before it.</summary>
    public static Packed Ints(ReadOnlySpan<int> values, int stride)
    {
        int count = values.Length;
        var planes = new byte[count * 4];
        for (int i = 0; i < count; i++)
        {
            int d = unchecked(values[i] - (i >= stride ? values[i - stride] : 0));
            uint z = (uint)((d << 1) ^ (d >> 31));
            planes[i] = (byte)z; planes[count + i] = (byte)(z >> 8); planes[2 * count + i] = (byte)(z >> 16); planes[3 * count + i] = (byte)(z >> 24);
        }
        return new Packed { Count = count, Stride = stride, Low = [], Step = [], Bytes = Deflate(planes) };
    }

    public static int[] Ints(Packed p)
    {
        int count = p.Count, stride = p.Stride;
        var planes = Inflate(p.Bytes, count * 4);
        var output = new int[count];
        for (int i = 0; i < count; i++)
        {
            uint z = (uint)(planes[i] | planes[count + i] << 8 | planes[2 * count + i] << 16 | planes[3 * count + i] << 24);
            int d = (int)(z >> 1) ^ -(int)(z & 1);
            output[i] = unchecked(d + (i >= stride ? output[i - stride] : 0));
        }
        return output;
    }

    static int Zig(short d) => (ushort)((d << 1) ^ (d >> 15));
    static int Zag(int z) => (z >> 1) ^ -(z & 1);

    static byte[] Deflate(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var z = new DeflateStream(output, CompressionLevel.Fastest, true)) z.Write(raw);
        return output.ToArray();
    }

    static byte[] Inflate(byte[] bytes, int length)
    {
        var raw = new byte[length];
        using var z = new DeflateStream(new MemoryStream(bytes), CompressionMode.Decompress);
        z.ReadExactly(raw);
        return raw;
    }
}
