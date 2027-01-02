using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

/// <summary>
/// A piece in a swatch, by one rule for every model: the swatch takes the place of the painted colour of the parts it is
/// for, and of their own paint only the shading stays. A part's colour in the game is its base colour times its tile
/// times its corner colours; mixing a swatch into the base alone left it multiplied by the other two (chalk white on a
/// brown tile came out brown). So the tile and the corners of a painted part go grey, against the tone most of its light
/// comes from, and the base is the swatch.
///
/// Which parts are painted is the model's to say: each material carries "hearth_paint" (wood, cloth, body or none) in its
/// glTF extras, written by art/fittings/paint.py. Iron, brass, rubber, glass, stone, paper and leaves are "none" and stay
/// as they are. The older models, which carry no such word, are looked up by their materials' names (<see cref="OlderPaint"/>).
/// </summary>
public static class SwatchPaint
{
    public const string Wood = "wood", Cloth = "cloth", Body = "body", None = "none";

    /// <summary>How much of the painted contrast stays: 1 would be all of it, and chalk white on a dark leg mid-grey.</summary>
    const float Depth = .6f;

    // ---- Which parts ---------------------------------------------------------------------------

    /// <summary>What a swatch does with a material: the model's own word, or for an older model the table's.</summary>
    public static string PartOf(BaseMaterial3D material)
    {
        if (material.HasMeta("extras") && material.GetMeta("extras").AsGodotDictionary() is { } own && own.TryGetValue("hearth_paint", out var part)) return part.AsString();
        if (OlderPaint.WordOf(material.ResourceName) is { } word) return word;
        // (The audit lets no name through that has no word. Should one get here, its metal and its glass stay as they are.)
        return material.Metallic >= .3f || material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled ? None : Body;
    }

    /// <summary>The parts a swatch is for, best first: a fabric the cloth, a wood tone or a paint the wood, and the body of a piece that has none of it.</summary>
    static string[] Wanted(Swatch swatch) => swatch.Group == Swatches.FABRIC ? new[] { Cloth, Body, Wood } : new[] { Wood, Body, Cloth };

    // ---- Tones ---------------------------------------------------------------------------------

    static float Light(Color linear) => .2126f * linear.R + .7152f * linear.G + .0722f * linear.B;

    /// <summary>A tile gone grey, and the tone its light comes from: <c>Own</c> as it was (linear), <c>Grey</c> as it is now.</summary>
    sealed record Tile(Texture2D? Sheet, Color Own, float Grey);

    static readonly Tile Blank = new(null, Colors.White, 1);
    static readonly Dictionary<ulong, Tile> Tiles = new();
    static readonly Dictionary<string, Dictionary<ulong, Part>> Measured = new();
    /// <summary>How large all the faces of a model are, painted or not.</summary>
    static readonly Dictionary<string, float> Whole = new();
    static readonly Dictionary<ulong, (Mesh Of, Mesh Made)> Shaded = new();
    static readonly Dictionary<(ulong, string), Mesh> Made = new();
    static readonly Dictionary<(ulong, Color), Material> Painted = new();
    static readonly HashSet<ulong> Ours = new();

    /// <summary>The swatched tiles, meshes and materials are kept by the code: let them go with the scene.</summary>
    public static void Drop()
    {
        Tiles.Clear();
        Measured.Clear();
        Whole.Clear();
        Shaded.Clear();
        Made.Clear();
        Painted.Clear();
        Ours.Clear();
    }

    static Tile TileOf(Texture2D? sheet)
    {
        if (sheet == null) return Blank;
        var id = sheet.GetInstanceId();
        if (Tiles.TryGetValue(id, out var known)) return known;
        using var image = sheet.GetImage();
        if (image == null || image.IsEmpty() || (image.IsCompressed() && image.Decompress() != Error.Ok)) return Tiles[id] = new(sheet, Colors.White, 1);
        image.ClearMipmaps();
        var (wide, high) = (image.GetWidth(), image.GetHeight());
        double r = 0, g = 0, b = 0, all = 0;
        for (var y = 0; y < 32; y++)
        for (var x = 0; x < 32; x++)
        {
            var c = image.GetPixel((2 * x + 1) * wide / 64, (2 * y + 1) * high / 64).SrgbToLinear();
            var light = Light(c);
            (r, g, b, all) = (r + c.R * light, g + c.G * light, b + c.B * light, all + light);
        }
        var own = all > 0 ? new Color((float)(r / all), (float)(g / all), (float)(b / all)) : Colors.White;
        image.Convert(Image.Format.L8);
        var bytes = image.GetData();
        var middle = Math.Max(1e-4f, Light(own));
        var turned = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            var shade = Shade(new Color(i / 255f, 0, 0).SrgbToLinear().R / middle);
            turned[i] = (byte)Mathf.RoundToInt(255 * new Color(shade, 0, 0).LinearToSrgb().R);
        }
        double grey = 0, sum = 0, flat = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = turned[bytes[i]];
            var v = bytes[i] / 255.0;
            flat += v;
            v = Math.Pow(v, 2.2);
            (grey, sum) = (grey + v * v, sum + v);
        }
        using var made = Image.CreateFromData(wide, high, false, Image.Format.L8, bytes);
        made.Convert(Image.Format.Rgb8);
        made.GenerateMipmaps();
        var texture = ImageTexture.CreateFromImage(made);
        var mean = (float)(flat / bytes.Length);
        HomeCopies.Know(texture, new Color(mean, mean, mean));
        // (Between its light and its plain middle: a pattern of pale and dark neither sinks below the swatch nor burns out.)
        return Tiles[id] = new(texture, own, (float)(grey / sum + sum / bytes.Length) / 2);
    }

    /// <summary>What is left of a tone this many times its part's own: shading, never lighter than the swatch.</summary>
    static float Shade(float times) => MathF.Pow(Math.Clamp(times, 0, 1), Depth);

    static Color Corner(BaseMaterial3D material, Color corner) => material.VertexColorIsSrgb ? corner.SrgbToLinear() : corner;

    sealed class Part
    {
        public required BaseMaterial3D Material;
        public required Tile Tile;
        public required string Kind;
        public float Area, Sum, Square, Left, LeftSquare;
        /// <summary>The tone most of the part's light comes from: its dark insides and undersides count for little.</summary>
        public float Tone => Sum > 0 ? Square / Sum : 1;
        /// <summary>That same tone once its corners are grey: half of what they take off goes back into the base, so the part reads as the swatch and its lightest edges stay under white.</summary>
        public float Grey = 1;
    }

    // ---- Painting ------------------------------------------------------------------------------

    /// <summary>
    /// Paint every part of <paramref name="root"/> the swatch is for. <paramref name="everything"/>: a piece of the building
    /// kit, which takes a swatch on all that can be painted. Null or an unknown finish leaves it as it is.
    /// </summary>
    public static void Paint(Node3D root, string? finish, bool everything)
    {
        if (Swatches.Of(finish) is not { } swatch) return;
        var meshes = BuildKit.Meshes(root).Where((m) => m.Mesh != null && !HomeCopies.IsCopy(m) && !(everything && m.Name.ToString().Contains("glass"))).ToList();
        Mesh Source(MeshInstance3D m) => Shaded.TryGetValue(m.Mesh.GetInstanceId(), out var made) ? made.Of : m.Mesh;
        var sources = meshes.Select(Source).ToList();
        var parts = new Dictionary<ulong, Part>(PartsOf(sources));
        if (parts.Count == 0) return;
        if (!everything)
        {
            // (The first sort there is enough of to see on the whole piece: a fabric on a desk is not for the pad on its top alone.)
            float Of(string kind) => parts.Values.Where((p) => p.Kind == kind).Sum((p) => p.Area);
            var (order, all) = (Wanted(swatch), Whole[string.Join(",", sources.Select((s) => s.GetInstanceId()))]);
            var wanted = order.FirstOrDefault((kind) => Of(kind) > .1f * all) ?? order.MaxBy(Of)!;
            foreach (var other in parts.Where((p) => p.Value.Kind != wanted).Select((p) => p.Key).ToList()) parts.Remove(other);
        }

        var main = parts.Values.MaxBy((p) => p.Area)!.Tone;
        var color = Color.FromHtml(swatch.Hex).SrgbToLinear();
        var most = Math.Max(.93f, Math.Max(color.R, Math.Max(color.G, color.B)));
        var key = string.Join(",", parts.Keys);
        for (var n = 0; n < meshes.Count; n++)
        {
            var (mesh, source) = (meshes[n], sources[n]);
            if (Greyed(source, parts, key) is var drawn && drawn != mesh.Mesh) mesh.Mesh = drawn;
            for (var i = 0; i < source.GetSurfaceCount(); i++)
            {
                if (source.SurfaceGetMaterial(i) is { } own && parts.TryGetValue(own.GetInstanceId(), out var part))
                {
                    // (A part painted lighter or darker than the main one stays a little so: the inlay of a table, a bed's rails.)
                    var times = Mathf.Clamp(MathF.Pow(part.Tone / main, Depth), .35f, 1.25f);
                    times = Math.Min(times, most / Math.Max(color.R, Math.Max(color.G, color.B)));
                    mesh.SetSurfaceOverrideMaterial(i, InColor(part, color * (times / (part.Tile.Grey * MathF.Sqrt(part.Grey)))));
                }
                else if (mesh.GetSurfaceOverrideMaterial(i) is { } old && Ours.Contains(old.GetInstanceId())) mesh.SetSurfaceOverrideMaterial(i, null);
            }
        }
        // The mesh drawn from afar, and the one that throws the shadow, carry the colours in their corners: made again in these.
        HomeCopies.Repaint(root, finish, !everything);
    }

    /// <summary>What can be painted on a model and the tones it has, by material. Measured once.</summary>
    static Dictionary<ulong, Part> PartsOf(List<Mesh> sources)
    {
        var key = string.Join(",", sources.Select((s) => s.GetInstanceId()));
        if (Measured.TryGetValue(key, out var known)) return known;
        var parts = new Dictionary<ulong, Part>();
        var read = new List<(Part Part, Godot.Collections.Array Arrays)>();
        float whole = 0;
        foreach (var source in sources.Distinct())
            for (var i = 0; i < source.GetSurfaceCount(); i++)
            {
                if (source.SurfaceGetMaterial(i) is not BaseMaterial3D material) continue;
                if (!parts.TryGetValue(material.GetInstanceId(), out var part))
                {
                    if (PartOf(material) is var kind && kind == None) { whole += AreaOf(source.SurfaceGetArrays(i)); continue; }
                    parts[material.GetInstanceId()] = part = new Part { Material = material, Kind = kind, Tile = TileOf(material.AlbedoTexture) };
                }
                read.Add((part, source.SurfaceGetArrays(i)));
            }
        foreach (var (part, arrays) in read)
            Each(part, arrays, (area, light) =>
            {
                part.Area += area;
                part.Sum += area * light;
                part.Square += area * light * light;
            });
        foreach (var (part, arrays) in read)
            Each(part, arrays, (area, light) =>
            {
                var shade = Shade(light / part.Tone);
                part.Left += area * shade;
                part.LeftSquare += area * shade * shade;
            });
        foreach (var part in parts.Values) part.Grey = part.Left > 0 ? part.LeftSquare / part.Left : 1;
        Whole[key] = whole + parts.Values.Sum((p) => p.Area);
        return Measured[key] = parts;
    }

    static float AreaOf(Godot.Collections.Array arrays)
    {
        var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var count = index.Length > 0 ? index.Length : at.Length;
        float area = 0;
        for (var t = 0; t + 2 < count; t += 3)
        {
            var (a, b, c) = index.Length > 0 ? (index[t], index[t + 1], index[t + 2]) : (t, t + 1, t + 2);
            area += (at[b] - at[a]).Cross(at[c] - at[a]).Length() / 2;
        }
        return area;
    }

    static void Each(Part part, Godot.Collections.Array arrays, Action<float, float> face)
    {
        var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var tones = Tones(part, arrays, at.Length);
        var count = index.Length > 0 ? index.Length : at.Length;
        for (var t = 0; t + 2 < count; t += 3)
        {
            var (a, b, c) = index.Length > 0 ? (index[t], index[t + 1], index[t + 2]) : (t, t + 1, t + 2);
            var area = (at[b] - at[a]).Cross(at[c] - at[a]).Length() / 2;
            face(area, (tones[a] + tones[b] + tones[c]) / 3);
        }
    }

    /// <summary>How light each corner of a surface is drawn: base, tile and corner colour together.</summary>
    static float[] Tones(Part part, Godot.Collections.Array arrays, int count)
    {
        var paint = part.Material.AlbedoColor.SrgbToLinear() * part.Tile.Own;
        var colors = part.Material.VertexColorUseAsAlbedo ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : Array.Empty<Color>();
        var tones = new float[count];
        for (var i = 0; i < count; i++) tones[i] = Light(colors.Length == count ? paint * Corner(part.Material, colors[i]) : paint);
        return tones;
    }

    /// <summary>The mesh with the corners of its painted surfaces gone grey; the mesh itself where it has no coloured corners there.</summary>
    static Mesh Greyed(Mesh source, Dictionary<ulong, Part> parts, string key)
    {
        if (source is not ArrayMesh own || own.GetBlendShapeCount() > 0) return source;
        if (Made.TryGetValue((own.GetInstanceId(), key), out var known)) return known;
        Part? At(int i) => own.SurfaceGetMaterial(i) is { } m && parts.TryGetValue(m.GetInstanceId(), out var part) && part.Material.VertexColorUseAsAlbedo ? part : null;
        if (!Enumerable.Range(0, own.GetSurfaceCount()).Any((i) => At(i) != null)) return Made[(own.GetInstanceId(), key)] = own;
        var copy = new ArrayMesh { ResourceName = own.ResourceName };
        for (var i = 0; i < own.GetSurfaceCount(); i++)
        {
            var arrays = own.SurfaceGetArrays(i);
            if (At(i) is { } part)
            {
                var tones = Tones(part, arrays, arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length);
                var middle = part.Tone;
                arrays[(int)Mesh.ArrayType.Color] = tones.Select((light) =>
                {
                    var shade = Shade(light / middle);
                    var grey = new Color(shade, shade, shade);
                    return part.Material.VertexColorIsSrgb ? grey.LinearToSrgb() : grey;
                }).ToArray();
            }
            // (Not packed: packing rounds the points again, and the piece would no longer be quite the shape it collides as.)
            copy.AddSurfaceFromArrays(own.SurfaceGetPrimitiveType(i), arrays, null, Lods(own, i));
            copy.SurfaceSetMaterial(i, own.SurfaceGetMaterial(i));
            copy.SurfaceSetName(i, own.SurfaceGetName(i));
        }
        Shaded[copy.GetInstanceId()] = (own, copy);
        return Made[(own.GetInstanceId(), key)] = copy;
    }

    /// <summary>The importer's coarser versions of a surface: the same corners, so they go with the copy.</summary>
    static Godot.Collections.Dictionary? Lods(ArrayMesh mesh, int surface)
    {
        var data = RenderingServer.MeshGetSurface(mesh.GetRid(), surface);
        if (!data.TryGetValue("lods", out var found)) return null;
        var wide = mesh.SurfaceGetArrayLen(surface) > 65536;
        var lods = new Godot.Collections.Dictionary();
        foreach (var lod in found.AsGodotArray<Godot.Collections.Dictionary>())
        {
            var bytes = lod["index_data"].AsByteArray();
            var index = new int[bytes.Length / (wide ? 4 : 2)];
            for (var i = 0; i < index.Length; i++) index[i] = wide ? BitConverter.ToInt32(bytes, i * 4) : BitConverter.ToUInt16(bytes, i * 2);
            lods[lod["edge_length"]] = index;
        }
        return lods.Count > 0 ? lods : null;
    }

    static Material InColor(Part part, Color linear)
    {
        var key = (part.Material.GetInstanceId(), linear);
        if (Painted.TryGetValue(key, out var known)) return known;
        var made = (BaseMaterial3D)part.Material.Duplicate();
        made.AlbedoColor = linear.LinearToSrgb() with { A = part.Material.AlbedoColor.A };
        made.AlbedoTexture = part.Tile.Sheet;
        if (made.EmissionEnabled)
        {
            // (A lamp's shade is lit from inside: a dark cloth lets less of the bulb through, and that in its own colour.)
            var through = Math.Min(1, MathF.Sqrt(Light(linear) / Math.Max(Light(part.Material.AlbedoColor.SrgbToLinear()), .01f)));
            made.Emission = (part.Material.Emission.SrgbToLinear() * linear * (through / Math.Max(Math.Max(linear.R, linear.G), Math.Max(linear.B, .01f)))).LinearToSrgb() with { A = 1 };
        }
        Ours.Add(made.GetInstanceId());
        return Painted[key] = made;
    }
}
