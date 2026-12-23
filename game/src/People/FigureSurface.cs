using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;

namespace Hearth.People;

/// <summary>
/// Lays a <see cref="FigureMesh"/> out as the card reads it and makes the mesh from that, all on the thread at hand.
/// <para>
/// A mesh given its surfaces the usual way (<c>AddSurfaceFromArrays</c>) queues them for the renderer, and the queue is
/// emptied by the main thread: a head of hair landing there stopped the picture for a tenth of a second. A mesh that
/// comes into being with its surfaces in place (what loading a mesh from a file does) is made where it is asked for. It
/// also skips widening bones, weights and colours to whole numbers and floats only to have them narrowed again.
/// </para>
/// The layout is the engine's own for an uncompressed surface (<c>RenderingServer::_surface_set_data</c>): positions,
/// then octahedral normals (and tangents); colour, UV and custom streams side by side; bones and weights side by side.
/// <see cref="Differs"/> holds it against what the engine makes itself.
/// </summary>
public static class FigureSurface
{
    static readonly StringName Surfaces = "_surfaces", Names = "_blend_shape_names";
    const float Tiny = 0.00001f;

    /// <summary>Bytes on loan while a surface is laid out.</summary>
    ref struct Loan
    {
        byte[] _bytes; readonly int _length;
        public Loan(int length) { _length = length; _bytes = ArrayPool<byte>.Shared.Rent(Math.Max(1, length)); }
        public readonly Span<byte> Span => _bytes.AsSpan(0, _length);
        public readonly Span<T> As<T>() where T : struct => MemoryMarshal.Cast<byte, T>(Span);
        public void Dispose() { ArrayPool<byte>.Shared.Return(_bytes); _bytes = []; }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static ushort Half(float v) => (ushort)Math.Clamp(v * 65535f, 0f, 65535f);

    static (float X, float Y) Octahedron(float x, float y, float z)
    {
        float sum = MathF.Abs(x) + MathF.Abs(y) + MathF.Abs(z);
        x /= sum; y /= sum; z /= sum;
        if (z < 0) (x, y) = ((1 - MathF.Abs(y)) * (x >= 0 ? 1 : -1), (1 - MathF.Abs(x)) * (y >= 0 ? 1 : -1));
        return (x * 0.5f + 0.5f, y * 0.5f + 0.5f);
    }

    static uint Normal(Vector3 n)
    {
        var (x, y) = Octahedron(n.X, n.Y, n.Z);
        return Half(x) | (uint)Half(y) << 16;
    }

    static uint Tangent(ReadOnlySpan<float> t)
    {
        var (x, y) = Octahedron(t[0], t[1], t[2]);
        y = MathF.Max(y, 1f / 32767f) * 0.5f + 0.5f;
        if (t[3] < 0) y = 1 - y;
        uint a = Half(x), b = Half(y);
        // (The two decode alike, but this one is not taken for a compressed surface.)
        if (a == 0 && b == 65535) a = 65535;
        return a | b << 16;
    }

    /// <summary>Fill an empty mesh. False when it cannot be done this way (it already holds something).</summary>
    public static bool Fill(ArrayMesh mesh, FigureMesh from)
    {
        using var surface = Lay(from);
        using var all = new Godot.Collections.Array { surface };
        if (from.Shapes.Length > 0) mesh.Set(Names, Array.ConvertAll(from.Shapes, s => s.Name));
        mesh.Set(Surfaces, all);
        return mesh.GetSurfaceCount() == 1;
    }

    static Godot.Collections.Dictionary Lay(FigureMesh m)
    {
        int n = m.Verts.Length;
        bool hair = m.Tangents is not null;
        var format = Mesh.ArrayFormat.FormatVertex | Mesh.ArrayFormat.FormatNormal | Mesh.ArrayFormat.FormatBones | Mesh.ArrayFormat.FormatWeights | Mesh.ArrayFormat.FormatIndex
            | (Mesh.ArrayFormat)(long)RenderingServer.ArrayFormat.FlagFormatCurrentVersion;
        var d = new Godot.Collections.Dictionary();

        // Positions, then the directions.
        int turned = hair ? 8 : 4;
        using (var bytes = new Loan(n * (12 + turned)))
        {
            Points(bytes.Span, m.Verts, m.Normals, m.Tangents);
            d["vertex_data"] = Variant.CreateFrom(bytes.Span);
        }
        if (hair) format |= Mesh.ArrayFormat.FormatTangent;

        // Colour, UV, the rest position (hair's shaders read none) and the palette's weights.
        int stride = 0, uvAt = 0, restAt = 0, inkAt = 0;
        if (m.Colors is not null) { format |= Mesh.ArrayFormat.FormatColor; stride += 4; }
        if (m.Uvs is not null) { format |= Mesh.ArrayFormat.FormatTexUV; uvAt = stride; stride += 8; }
        if (!hair) { format |= Mesh.ArrayFormat.FormatCustom0 | BodyMesh.RestFormat; restAt = stride; stride += 16; }
        if (m.Inks is not null)
        {
            format |= Mesh.ArrayFormat.FormatCustom1 | (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Mesh.ArrayFormat.FormatCustom1Shift);
            inkAt = stride;
            stride += 4;
        }
        if (stride > 0)
            using (var bytes = new Loan(n * stride))
            {
                // (Every stream is made of four-byte words.)
                var to = bytes.As<uint>();
                int step = stride / 4;
                if (m.Colors is { } colors) for (int i = 0; i < n; i++) to[i * step] = colors[i];
                if (m.Uvs is { } uvs)
                {
                    var uv = MemoryMarshal.Cast<uint, float>(to);
                    for (int i = 0, at = uvAt / 4; i < n; i++, at += step) { uv[at] = uvs[i].X; uv[at + 1] = uvs[i].Y; }
                }
                if (!hair)
                {
                    var rest = MemoryMarshal.Cast<uint, float>(to);
                    var points = m.Rest ?? m.Verts;
                    for (int i = 0, at = restAt / 4; i < n; i++, at += step)
                    {
                        rest[at] = points[i].X; rest[at + 1] = points[i].Y; rest[at + 2] = points[i].Z;
                        rest[at + 3] = m.RestW is { } w ? w[i] : 1;
                    }
                }
                if (m.Inks is { } inks)
                {
                    static uint Byte(float v) => (byte)Math.Clamp(v * 255f + 0.5f, 0, 255);
                    for (int i = 0, at = inkAt / 4; i < n; i++, at += step) to[at] = Byte(inks[i * 4]) | Byte(inks[i * 4 + 1]) << 8 | Byte(inks[i * 4 + 2]) << 16 | Byte(inks[i * 4 + 3]) << 24;
                }
                d["attribute_data"] = Variant.CreateFrom(bytes.Span);
            }

        using (var bytes = new Loan(n * 16))
        {
            var to = bytes.As<ushort>();
            for (int i = 0; i < n; i++)
            {
                m.Bones.AsSpan(i * 4, 4).CopyTo(to.Slice(i * 8, 4));
                m.Weights.AsSpan(i * 4, 4).CopyTo(to.Slice(i * 8 + 4, 4));
            }
            d["skin_data"] = Variant.CreateFrom(bytes.Span);
        }

        d["index_data"] = Indices(m.Index, n);
        d["index_count"] = m.Index.Length;
        if (m.Lods.Length > 0)
        {
            var lods = new Godot.Collections.Array();
            foreach (var (error, index) in m.Lods) { lods.Add(error); lods.Add(Indices(index, n)); }
            d["lods"] = lods;
        }
        if (m.Shapes.Length > 0) d["blend_shapes"] = Shapes(m);

        d["aabb"] = Box(m.Verts);
        d["bone_aabbs"] = BoneBoxes(m);
        d["primitive"] = (int)Mesh.PrimitiveType.Triangles;
        d["format"] = (long)format;
        d["vertex_count"] = n;
        d["uv_scale"] = Vector4.Zero;
        return d;
    }

    static void Points(Span<byte> bytes, ReadOnlySpan<Vector3> verts, ReadOnlySpan<Vector3> normals, ReadOnlySpan<float> tangents)
    {
        int n = verts.Length;
        MemoryMarshal.AsBytes(verts).CopyTo(bytes);
        var to = MemoryMarshal.Cast<byte, uint>(bytes[(n * 12)..]);
        if (tangents.IsEmpty) for (int i = 0; i < n; i++) to[i] = Normal(normals[i]);
        else for (int i = 0; i < n; i++) { to[i * 2] = Normal(normals[i]); to[i * 2 + 1] = Tangent(tangents.Slice(i * 4, 4)); }
    }

    static Variant Indices(int[] index, int n)
    {
        if (n > 65536) return Variant.CreateFrom(MemoryMarshal.AsBytes(index.AsSpan()));
        using var bytes = new Loan(index.Length * 2);
        var to = bytes.As<ushort>();
        for (int i = 0; i < index.Length; i++) to[i] = (ushort)index[i];
        return Variant.CreateFrom(bytes.Span);
    }

    /// <summary>One shape after another: how far each point moves, and the normal it ends with.</summary>
    static Variant Shapes(FigureMesh m)
    {
        int n = m.Verts.Length, turned = m.Tangents is null ? 4 : 8, one = n * (12 + turned);
        using var bytes = new Loan(one * m.Shapes.Length);
        using var still = new Loan(n * turned);
        {
            // (The normals where a shape moves nothing are the mesh's own.)
            using var whole = new Loan(one);
            Points(whole.Span, m.Verts, m.Normals, m.Tangents);
            whole.Span[(n * 12)..].CopyTo(still.Span);
        }
        for (int s = 0; s < m.Shapes.Length; s++)
        {
            var (_, at, offsets, normals) = m.Shapes[s];
            var to = bytes.Span.Slice(s * one, one);
            to[..(n * 12)].Clear();
            still.Span.CopyTo(to[(n * 12)..]);
            var points = MemoryMarshal.Cast<byte, Vector3>(to[..(n * 12)]);
            var ways = MemoryMarshal.Cast<byte, uint>(to[(n * 12)..]);
            for (int i = 0; i < at.Length; i++) { points[at[i]] = offsets[i]; ways[at[i] * turned / 4] = Normal(normals[i]); }
        }
        return Variant.CreateFrom(bytes.Span);
    }

    static Aabb Box(ReadOnlySpan<Vector3> points)
    {
        if (points.IsEmpty) return default;
        Vector3 lo = points[0], hi = lo;
        foreach (var p in points) { lo = lo.Min(p); hi = hi.Max(p); }
        return new Aabb(lo, hi - lo);
    }

    /// <summary>The box of what each bone moves: what the renderer culls a posed mesh by.</summary>
    static Godot.Collections.Array BoneBoxes(FigureMesh m)
    {
        int count = 0;
        foreach (var b in m.Bones) count = Math.Max(count, b + 1);
        var lo = new Vector3[count]; var hi = new Vector3[count]; var any = new bool[count];
        for (int i = 0; i < m.Bones.Length; i++)
        {
            if (m.Weights[i] == 0) continue;
            int b = m.Bones[i];
            var p = m.Verts[i / 4];
            if (!any[b]) { any[b] = true; lo[b] = p; hi[b] = p + new Vector3(Tiny, Tiny, Tiny); }
            else { lo[b] = lo[b].Min(p); hi[b] = hi[b].Max(p); }
        }
        var output = new Godot.Collections.Array();
        for (int b = 0; b < count; b++) output.Add(any[b] ? new Aabb(lo[b], hi[b] - lo[b]) : new Aabb(Vector3.Zero, -Vector3.One));
        return output;
    }

    /// <summary>What this layout has otherwise than the engine's own for the same mesh (empty: nothing).</summary>
    public static string Differs(FigureMesh from, ArrayMesh engines)
    {
        using var mine = Lay(from);
        using var theirs = RenderingServer.MeshGetSurface(engines.GetRid(), 0);
        var output = new System.Text.StringBuilder();
        foreach (var key in theirs.Keys)
        {
            var name = key.AsString();
            var b = theirs[key];
            if (!mine.TryGetValue(key, out var a)) { output.Append($"{name} missing ({b.VariantType}); "); continue; }
            if (b.VariantType == Variant.Type.PackedByteArray) Same(name, a.AsByteArray(), b.AsByteArray());
            else if (name == "lods")
            {
                var (la, lb) = (a.AsGodotArray(), b.AsGodotArray());
                if (la.Count != lb.Count) { output.Append($"lods {la.Count} for {lb.Count}; "); continue; }
                for (int i = 0; i < lb.Count; i++)
                    if (lb[i].VariantType == Variant.Type.PackedByteArray) Same($"lod {i}", la[i].AsByteArray(), lb[i].AsByteArray());
                    else if (la[i].AsSingle() != lb[i].AsSingle()) output.Append($"lod {i} {la[i]} for {lb[i]}; ");
            }
            else if (name == "bone_aabbs")
            {
                var (la, lb) = (a.AsGodotArray(), b.AsGodotArray());
                int off = Math.Abs(la.Count - lb.Count);
                string first = "";
                for (int i = 0; i < Math.Min(la.Count, lb.Count); i++) { var (p, q) = (la[i].AsAabb(), lb[i].AsAabb()); if (!p.IsEqualApprox(q)) { off++; if (first == "") first = $"{i}: {p} for {q}"; } }
                if (off > 0) output.Append($"bone_aabbs {off} of {lb.Count} ({first}); ");
            }
            else if (a.ToString() != b.ToString()) output.Append($"{name} {a} for {b}; ");
        }
        return output.ToString();
        void Same(string name, byte[] a, byte[] b)
        {
            if (a.Length != b.Length) { output.Append($"{name} {a.Length} bytes for {b.Length}; "); return; }
            int off = 0, first = -1;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) { off++; if (first < 0) first = i; }
            if (off > 0) output.Append($"{name} {off} bytes of {a.Length} differ, first at {first} ({a[first]} for {b[first]}); ");
        }
    }
}
