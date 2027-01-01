using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Build;

/// <summary>
/// The slope under a kit roof's tiles. The tiles are real ones with a finger's gap between them and nothing beneath: from a
/// few steps off a gap is thinner than a pixel, and the whole roof crawled as the camera moved, with the sky in its holes.
/// So the tiles lie on a flat slope painted with those very tiles, seen from above (<see cref="Paint"/>), and past
/// <see cref="Near"/> metres they melt into it: its mip levels are the average a far pixel should show, and a roof
/// of some forty thousand triangles is a few dozen.
/// </summary>
public static class RoofSlopes
{
    /// <summary>Metres from the camera at which the tiles are gone, and over how many before it they fade.</summary>
    public const float Near = 11f, Fade = 4f;
    /// <summary>How far under the tiles' lowest top it lies: modules overlap, and every other one sits 6 mm proud.</summary>
    const float Below = 0.009f;
    const int Wide = 256, Tall = 512;
    /// <summary>How dark it is down in a gap, and how steeply a face may lean and still be the top of a tile.</summary>
    const float InGap = 0.4f, Top = 0.7f;

    static readonly Dictionary<(ulong Mesh, ulong Material), ArrayMesh?> Made = new();

    /// <summary>Lay the slope under a module of tiles (in its place already), and let its tiles go with distance.</summary>
    public static void Under(MeshInstance3D tiles)
    {
        if (tiles.Mesh is not ArrayMesh mesh) return;
        var key = (mesh.GetInstanceId(), tiles.MaterialOverride?.GetInstanceId() ?? 0);
        if (!Made.TryGetValue(key, out var slope)) Made[key] = slope = Paint(mesh, tiles.MaterialOverride);
        if (slope == null) return;
        tiles.VisibilityRangeEnd = Near;
        tiles.VisibilityRangeEndMargin = Fade;
        tiles.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        // (Fewer triangles would open the gaps into bars; whole while they are near enough to be drawn at all.)
        tiles.LodBias = 16;
        tiles.GetParent().AddChild(new MeshInstance3D { Name = $"{tiles.Name}_under", Mesh = slope, Transform = tiles.Transform, CastShadow = tiles.CastShadow });
    }

    static readonly Dictionary<ulong, ArrayMesh> Cut = new();

    /// <summary>The game closes: what all roofs share goes back (<see cref="WayOut.HandBack"/>).</summary>
    public static void Drop() { Made.Clear(); Cut.Clear(); }

    /// <summary>
    /// The kit's rafter feet under the eaves reach as far into the house as they stand out of it, and further the deeper the roof is
    /// (a metre and a half in a ten metre house, at 1.78 m over its floor). Cut off at the wall: outside they look as they did.
    /// </summary>
    public static void CutFeet(Node3D roof)
    {
        const float Under = -0.1f, Wall = BuildKit.RoofDepth / 2 - 0.01f;
        foreach (var part in BuildKit.Meshes(roof))
        {
            if (part.Mesh is not ArrayMesh mesh || mesh.GetAabb().Position.Y > Under) continue;
            if (!Cut.TryGetValue(mesh.GetInstanceId(), out var cut))
            {
                cut = new ArrayMesh { ResourceName = "roof_edge" };
                for (var s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var arrays = mesh.SurfaceGetArrays(s);
                    var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    for (var i = 0; i < at.Length; i++)
                        if (at[i].Y < Under && Math.Abs(at[i].Z) < Wall) at[i].Z = at[i].Z < 0 ? -Wall : Wall;
                    arrays[(int)Mesh.ArrayType.Vertex] = at;
                    cut.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                    cut.SurfaceSetMaterial(s, mesh.SurfaceGetMaterial(s));
                }
                Cut[mesh.GetInstanceId()] = cut;
            }
            part.Mesh = cut;
        }
    }

    /// <summary>The slopes of a covering (one of a shed's, two of a gable's), each a flat piece with a picture of its tiles.</summary>
    static ArrayMesh? Paint(ArrayMesh mesh, Material? over)
    {
        var made = new ArrayMesh { ResourceName = "roof_slope" };
        foreach (var side in new[] { 1f, -1f })
        {
            var up = new Vector3(0, BuildKit.RoofDepth / 2, side * BuildKit.RoofRise).Normalized();
            var down = new Vector3(0, -up.Z * side, side * up.Y);
            var faces = new List<(Vector3 A, Vector3 B, Vector3 C, Color Colour)>();
            var lean = Vector3.Zero; var rough = 0.8f; float low = float.MaxValue, x0 = float.MaxValue, x1 = float.MinValue, t0 = float.MaxValue, t1 = float.MinValue;
            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if ((over ?? mesh.SurfaceGetMaterial(s)) is not BaseMaterial3D paint) return null;
                rough = paint.Roughness;
                var arrays = mesh.SurfaceGetArrays(s);
                var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(); var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array(); var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                for (var i = 0; i + 2 < index.Length; i += 3)
                {
                    Vector3 a = at[index[i]], b = at[index[i + 1]], c = at[index[i + 2]], n = normal[index[i]];
                    // Only this side of the ridge: a tile's upright edges look up on both, and with those of the other side counted the
                    // slope sank to where they would lie on it, two metres under its tiles and through the room.
                    if (n.Dot(up) < Top || n.Z * side < 0 || (a.Z + b.Z + c.Z) * side < 0) continue;
                    faces.Add((a, b, c, paint.AlbedoColor));
                    lean += n * (b - a).Cross(c - a).Length();
                    foreach (var p in new[] { a, b, c })
                    {
                        low = Math.Min(low, p.Dot(up)); var t = p.Dot(down);
                        x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); t0 = Math.Min(t0, t); t1 = Math.Max(t1, t);
                    }
                }
            }
            if (faces.Count == 0) continue;
            var height = new float[Wide * Tall]; Array.Fill(height, float.MinValue);
            var colour = new Color[Wide * Tall];
            foreach (var (a, b, c, own) in faces) Draw(a, b, c, own);
            var bytes = new byte[Wide * Tall * 3];
            for (var y = 0; y < Tall; y++)
            {
                // (Courses are staggered: past a row's last tile the tile goes on, or each module would end in a dark notch.)
                int first = -1, last = -1;
                for (var x = 0; x < Wide; x++) if (height[y * Wide + x] > float.MinValue) { if (first < 0) first = x; last = x; }
                for (var x = 0; x < Wide; x++)
                {
                    var tile = height[y * Wide + x] > float.MinValue;
                    var from = first < 0 ? faces[0].Colour : tile || x < first || x > last ? colour[y * Wide + Math.Clamp(x, first, last)] : colour[y * Wide + Nearest(y, x)];
                    var shade = first < 0 || !tile && x > first && x < last ? InGap : 1f;
                    var o = (y * Wide + x) * 3;
                    bytes[o] = Byte(from.R * shade); bytes[o + 1] = Byte(from.G * shade); bytes[o + 2] = Byte(from.B * shade);
                }
            }
            var picture = Image.CreateFromData(Wide, Tall, false, Image.Format.Rgb8, bytes);
            picture.GenerateMipmaps();
            lean = lean.Normalized();
            Vector3 P(float x, float t) => new Vector3(x, 0, 0) + down * t + up * (low - Below);
            var arraysOut = new Godot.Collections.Array(); arraysOut.Resize((int)Mesh.ArrayType.Max);
            arraysOut[(int)Mesh.ArrayType.Vertex] = new[] { P(x0, t0), P(x1, t0), P(x1, t1), P(x0, t1) };
            arraysOut[(int)Mesh.ArrayType.Normal] = new[] { lean, lean, lean, lean };
            arraysOut[(int)Mesh.ArrayType.TexUV] = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            arraysOut[(int)Mesh.ArrayType.Index] = side > 0 ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
            made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arraysOut);
            made.SurfaceSetMaterial(made.GetSurfaceCount() - 1, new StandardMaterial3D
            {
                ResourceName = "roof_slope", AlbedoTexture = ImageTexture.CreateFromImage(picture), Roughness = rough,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic, TextureRepeat = false,
            });

            void Draw(Vector3 a, Vector3 b, Vector3 c, Color own)
            {
                Vector3 In(Vector3 p) => new((p.X - x0) / (x1 - x0) * Wide - 0.5f, (p.Dot(down) - t0) / (t1 - t0) * Tall - 0.5f, p.Dot(up));
                a = In(a); b = In(b); c = In(c);
                var area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
                if (Math.Abs(area) < 1e-6f) return;
                int l = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X)))), r = Math.Min(Wide - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
                int o = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), u = Math.Min(Tall - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
                for (var y = o; y <= u; y++)
                    for (var x = l; x <= r; x++)
                    {
                        float v = ((x - a.X) * (c.Y - a.Y) - (c.X - a.X) * (y - a.Y)) / area, w = ((b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y)) / area;
                        if (v < -0.001f || w < -0.001f || v + w > 1.001f) continue;
                        var h = a.Z + (b.Z - a.Z) * v + (c.Z - a.Z) * w;
                        if (h <= height[y * Wide + x]) continue;
                        height[y * Wide + x] = h; colour[y * Wide + x] = own;
                    }
            }
            int Nearest(int y, int x)
            {
                for (var d = 1; ; d++)
                {
                    if (x - d >= 0 && height[y * Wide + x - d] > float.MinValue) return x - d;
                    if (x + d < Wide && height[y * Wide + x + d] > float.MinValue) return x + d;
                }
            }
        }
        return made.GetSurfaceCount() > 0 ? made : null;
    }

    static byte Byte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255), 0, 255);
}
