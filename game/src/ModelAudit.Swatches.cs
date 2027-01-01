using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Hearth;

/// <summary>
/// Every piece the player can colour, in every swatch it is offered, painted by the game's own code: the main part comes
/// out in the swatch's colour, what is iron, brass, rubber or glass does not move, and a part large enough to see changes.
/// The tones are worked out here from the finished piece (material, tile and corners), not asked of the painter.
/// </summary>
public partial class ModelAudit
{
    /// <summary>How far the main part may lie from the swatch, in levels of 255 on the worst channel: its shading makes it a little darker.</summary>
    const float Near = 24;
    /// <summary>The smallest share of a piece's faces that has to change for the swatch to be seen on it.</summary>
    const float Seen = .1f;

    sealed record Surface(string Name, Material? Material, bool Kept, float Area, Color Tone);

    static readonly Dictionary<ulong, Color> Sheets = new();

    static Color Sheet(Texture2D? sheet)
    {
        if (sheet == null) return Colors.White;
        if (Sheets.TryGetValue(sheet.GetInstanceId(), out var known)) return known;
        using var image = sheet.GetImage();
        if (image.IsCompressed() && image.Decompress() != Error.Ok) throw new InvalidDataException("unreadable tile");
        var sum = new Color(0, 0, 0);
        for (var y = 0; y < 32; y++)
        for (var x = 0; x < 32; x++) sum += image.GetPixel((2 * x + 1) * image.GetWidth() / 64, (2 * y + 1) * image.GetHeight() / 64).SrgbToLinear();
        return Sheets[sheet.GetInstanceId()] = sum / 1024;
    }

    /// <summary>The surfaces of a piece as the game draws them, each with the tone most of its light comes from.</summary>
    static List<Surface> Drawn(Node3D root)
    {
        var found = new List<Surface>();
        foreach (var mesh in BuildKit.Meshes(root))
        for (var i = 0; mesh.Mesh != null && i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (mesh.GetActiveMaterial(i) is not BaseMaterial3D material) continue;
            var own = (BaseMaterial3D)mesh.Mesh.SurfaceGetMaterial(i);
            var kept = own.Metallic >= .3f || own.Transparency != BaseMaterial3D.TransparencyEnum.Disabled ||
                own.HasMeta("extras") && own.GetMeta("extras").AsGodotDictionary().TryGetValue("hearth_paint", out var part) && part.AsString() == "none";
            var paint = material.AlbedoColor.SrgbToLinear() * Sheet(material.AlbedoTexture);
            var arrays = mesh.Mesh.SurfaceGetArrays(i);
            var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (index.Length == 0) index = Enumerable.Range(0, at.Length).ToArray();
            var colors = material.VertexColorUseAsAlbedo ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : Array.Empty<Color>();
            Color Corner(int v) => colors.Length == 0 ? Colors.White : material.VertexColorIsSrgb ? colors[v].SrgbToLinear() : colors[v];
            float area = 0, light = 0;
            var tone = new Color(0, 0, 0);
            for (var t = 0; t < index.Length; t += 3)
            {
                var size = (at[index[t + 1]] - at[index[t]]).Cross(at[index[t + 2]] - at[index[t]]).Length() / 2;
                var c = paint * (Corner(index[t]) + Corner(index[t + 1]) + Corner(index[t + 2])) / 3;
                var weight = size * (.2126f * c.R + .7152f * c.G + .0722f * c.B);
                area += size;
                light += weight;
                tone += c * weight;
            }
            tone = (light > 0 ? tone / light : paint).LinearToSrgb();
            found.Add(new($"{own.ResourceName}", material, kept, area, tone));
        }
        return found;
    }

    static Vector3[] Points(Node3D root) => BuildKit.Meshes(root).Where((m) => m.Mesh != null).SelectMany((m) => m.Mesh.GetFaces()).ToArray();

    static float Apart(Color a, Color b) => 255 * Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    /// <summary>What can be painted: the stem, whether the game treats it as a prop, and its swatches.</summary>
    static IEnumerable<(string Stem, bool Prop, List<Swatch> Offered)> Paintable()
    {
        foreach (var entry in Catalog.FURNISH_SHELF.Concat(Catalog.CITY_SHELF).Concat(Catalog.KIT_SHELF))
            if (entry.Kind != null) yield return (HouseholdView.StemOf(entry.Kind, entry.Catalog), entry.Kind == "prop", Swatches.InGroups(entry.Swatches));
        // What the houses came with is coloured through its shelf card too, and in every swatch where it has none.
        foreach (var def in new[] { "ash-house", "birch-house", "cedar-house", "maple-house", "willow-house", "moss-house", "orchard-house" }.SelectMany((house) => Builtins.Of(house)))
        {
            var stem = def.Kit?.Stem ?? Furnish.Every.Where((piece) => piece.Id == def.Id).Select((piece) => View.FurnishProps.Stem(piece.Model)).FirstOrDefault();
            if (stem != null) yield return (stem, true, Catalog.EntryOf(def.Kind, def.Catalog) is { } card ? Swatches.InGroups(card.Swatches) : Swatches.ALL.ToList());
        }
    }

    void CheckSwatches()
    {
        var files = File.ReadLines(OS.GetCmdlineUserArgs()[0]).Select((line) => line.Split('\t')).Where((row) => row[0] != "@lane").GroupBy((row) => row[0]).ToDictionary((g) => g.Key, (g) => g.First()[1]);
        int pieces = 0, tried = 0;
        float worst = 0;
        foreach (var kind in Paintable().GroupBy((p) => (p.Stem, p.Prop)))
        {
            var (stem, prop) = kind.Key;
            if (!files.TryGetValue(stem, out var file)) { errors.Add($"{stem}: no such model to colour"); continue; }
            using var doc = new GltfDocument();
            using var state = new GltfState();
            if (doc.AppendFromFile(file, state) != Error.Ok) { errors.Add($"{stem}: cannot read GLB"); continue; }
            var model = (Node3D)doc.GenerateScene(state);
            try
            {
                var offered = kind.SelectMany((p) => p.Offered).Distinct().ToList();
                // The sampler paints any piece in any finish: a new model that is offered none must stand it too.
                if (offered.Count == 0 && File.Exists(Path.ChangeExtension(file, ".model.json"))) offered = Swatches.ALL.ToList();
                if (offered.Count == 0) continue;
                var before = Drawn(model);
                var points = Points(model);
                var whole = before.Sum((s) => s.Area);
                pieces++;
                var first = true;
                foreach (var swatch in offered)
                {
                    var piece = (Node3D)model.Duplicate();
                    try
                    {
                        if (prop) HouseholdView.TintProp(piece, swatch.Id);
                        else HouseholdView.TintPiece(piece, swatch.Id);
                        var after = Drawn(piece);
                        tried++;
                        // The colour is all that changes: the piece is the shape it collides as, to the last digit.
                        if (!Points(piece).SequenceEqual(points)) errors.Add($"{stem} in {swatch.Label}: its faces have moved");
                        for (var i = 0; i < before.Count; i++)
                            if (before[i].Kept && Apart(before[i].Tone, after[i].Tone) > 1)
                                errors.Add($"{stem} in {swatch.Label}: {before[i].Name} is not to be painted, but went from #{before[i].Tone.ToHtml(false)} to #{after[i].Tone.ToHtml(false)}");
                        var painted = Enumerable.Range(0, before.Count).Where((i) => !before[i].Kept && before[i].Material != after[i].Material).ToList();
                        var share = painted.Sum((i) => before[i].Area) / whole;
                        if (share < Seen) { if (after.Any((s) => !s.Kept)) errors.Add($"{stem} in {swatch.Label}: only {share:P1} of it takes the swatch"); continue; }
                        // The main part is the largest painted material, wherever its surfaces are.
                        var main = painted.GroupBy((i) => before[i].Name).MaxBy((g) => g.Sum((i) => before[i].Area))!;
                        var tone = main.Aggregate(new Color(0, 0, 0), (sum, i) => sum + after[i].Tone * before[i].Area) / main.Sum((i) => before[i].Area);
                        var apart = Apart(tone, Color.FromHtml(swatch.Hex));
                        worst = Math.Max(worst, apart);
                        if (apart > Near) errors.Add($"{stem} in {swatch.Label}: {main.Key} comes out #{tone.ToHtml(false)}, {apart:0} levels from #{Color.FromHtml(swatch.Hex).ToHtml(false)}");
                        foreach (var i in painted)
                            if (after[i].Tone.R > 1 || after[i].Tone.G > 1 || after[i].Tone.B > 1) errors.Add($"{stem} in {swatch.Label}: {before[i].Name} is lighter than white");
                        if (!first || !HomeCopies.Has(stem)) continue;
                        // And what is drawn from afar is painted the same.
                        first = false;
                        var near = BuildKit.Meshes(piece).Where((m) => m.Mesh != null).ToList();
                        HomeCopies.Add(piece, stem, swatch.Id, prop);
                        if (piece.GetNodeOrNull<MeshInstance3D>("Far") is { } far) Compare(stem, piece, near, far);
                    }
                    finally { piece.Free(); }
                }
            }
            catch (Exception error) { errors.Add($"{stem}: {error.Message}"); }
            finally { model.Free(); }
        }
        // The houses' own sofa, fridge, benches and bedside lamp hang their model under the node that is painted: the copy
        // drawn from afar has to take the swatch there too.
        foreach (var stem in new[] { "sofa", "fridge", "bench", "bedroom/bedside-lamp" })
        {
            using var doc = new GltfDocument();
            using var state = new GltfState();
            if (!files.TryGetValue(stem, out var file) || doc.AppendFromFile(file, state) != Error.Ok) { errors.Add($"{stem}: cannot read GLB"); continue; }
            var own = new Node3D();
            var model = (Node3D)doc.GenerateScene(state);
            own.AddChild(model);
            try
            {
                var near = BuildKit.Meshes(model).Where((m) => m.Mesh != null).ToList();
                HomeCopies.Add(model, stem, null);
                foreach (var finish in new[] { "navy", "chalk", "walnut" })
                {
                    HouseholdView.TintProp(own, finish);
                    Compare($"a house's own {stem} in {finish}", model, near, model.GetNode<MeshInstance3D>("Far"));
                }
            }
            catch (Exception error) { errors.Add($"a house's own {stem}: {error.Message}"); }
            finally { own.Free(); }
        }
        GD.Print($"Painted {pieces} pieces in {tried} swatches, the main part at most {worst:0} levels off");
    }
}
