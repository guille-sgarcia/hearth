using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Hearth;

/// <summary>
/// Every piece the player can colour, in every swatch there is (the sampler carries any swatch to any piece), painted by
/// the game's own code: the main part comes out in the swatch's colour, what is iron, brass, rubber or glass does not
/// move, a part large enough to see changes, and what is drawn from afar is painted the same. The pieces the houses came
/// with go through the town's own drawing of them, and are put back afterwards as an undo does.
/// What a swatch does with each material of each piece is written down in art/fittings/paint-words.json, and the models
/// are held to it. The tones are worked out here from the finished piece (material, tile and corners), not asked of the painter.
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
        foreach (var mesh in BuildKit.Meshes(root).Where((m) => !HomeCopies.IsCopy(m)))
        for (var i = 0; mesh.Mesh != null && i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (mesh.GetActiveMaterial(i) is not BaseMaterial3D material) continue;
            var own = (BaseMaterial3D)mesh.Mesh.SurfaceGetMaterial(i);
            var kept = SwatchPaint.PartOf(own) == SwatchPaint.None;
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

    /// <summary>What the player can give a colour: the stem, whether the game treats it as a prop, and whether its card offers swatches.</summary>
    static IEnumerable<(string Stem, bool Prop, bool Offered)> Colourable()
    {
        foreach (var entry in Catalog.FURNISH_SHELF.Concat(Catalog.CITY_SHELF).Concat(Catalog.KIT_SHELF))
            if (entry.Kind != null) yield return (HouseholdView.StemOf(entry.Kind, entry.Catalog), entry.Kind == "prop", entry.Swatches != null);
        foreach (var def in Houses.SelectMany((house) => Builtins.Of(house)))
            if (def.Kit is { } kit) yield return (kit.Stem, true, false);
    }

    static readonly string[] Houses = { "ash-house", "birch-house", "cedar-house", "maple-house", "willow-house", "moss-house", "orchard-house" };

    readonly Dictionary<string, string> _files = new();
    readonly Dictionary<string, Dictionary<string, string>> _words = new();
    readonly HashSet<string> _paintedMetal = new(), _little = new();
    readonly HashSet<string> _said = new();

    Node3D? Load(string stem)
    {
        if (!_files.TryGetValue(stem, out var file)) return null;
        using var doc = new GltfDocument();
        using var state = new GltfState();
        return doc.AppendFromFile(file, state) == Error.Ok ? (Node3D)doc.GenerateScene(state) : null;
    }

    static readonly string[] HardNames = { "iron", "brass", "steel", "nickel", "chrome", "copper", "metal", "glass", "screen", "rubber" };

    /// <summary>Hold the words of a piece's materials to the list, and the list to what the materials look like.</summary>
    void CheckWords(string key, Node3D root)
    {
        if (!_said.Add(key)) return;
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var mesh in BuildKit.Meshes(root).Where((m) => m.Mesh != null && !HomeCopies.IsCopy(m)))
        for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (mesh.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D material) continue;
            var (name, word) = (material.ResourceName, SwatchPaint.PartOf(material));
            found[name] = word;
            if (!(material.HasMeta("extras") && material.GetMeta("extras").AsGodotDictionary().ContainsKey("hearth_paint")) && OlderPaint.WordOf(name) == null)
                errors.Add($"{key}: nobody has said what a swatch does with {name}");
            if (word == SwatchPaint.None || _paintedMetal.Contains($"{key}/{name}")) continue;
            if (material.Metallic >= .3f || material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || HardNames.Any(name.ToLowerInvariant().Contains))
                errors.Add($"{key}: {name} is metal, glass or rubber, and a swatch would paint it as {word}");
        }
        if (!_words.TryGetValue(key, out var expected)) errors.Add($"{key} is not in paint-words.json: \"{key}\": {JsonSerializer.Serialize(found)}");
        else if (!expected.OrderBy((e) => e.Key, StringComparer.Ordinal).SequenceEqual(found)) errors.Add($"{key}: paint-words.json has {JsonSerializer.Serialize(expected)}, the model {JsonSerializer.Serialize(found)}");
    }

    /// <summary>A piece before and after: what is not to be painted has stayed, and the main part has the swatch's colour. Returns how far off that is, or null where nothing took it.</summary>
    float? CheckPainted(string who, Swatch swatch, List<Surface> before, List<Surface> after)
    {
        for (var i = 0; i < before.Count; i++)
            if (before[i].Kept && Apart(before[i].Tone, after[i].Tone) > 1)
                errors.Add($"{who} in {swatch.Label}: {before[i].Name} is not to be painted, but went from #{before[i].Tone.ToHtml(false)} to #{after[i].Tone.ToHtml(false)}");
        var painted = Enumerable.Range(0, before.Count).Where((i) => !before[i].Kept && before[i].Material != after[i].Material).ToList();
        var share = painted.Sum((i) => before[i].Area) / before.Sum((s) => s.Area);
        if (share < Seen && !_little.Contains(who)) { errors.Add($"{who} in {swatch.Label}: only {share:P1} of it takes the swatch"); return null; }
        // The main part is the largest painted material, wherever its surfaces are.
        var main = painted.GroupBy((i) => before[i].Material).MaxBy((g) => g.Sum((i) => before[i].Area))!;
        var tone = main.Aggregate(new Color(0, 0, 0), (sum, i) => sum + after[i].Tone * before[i].Area) / main.Sum((i) => before[i].Area);
        var apart = Apart(tone, Color.FromHtml(swatch.Hex));
        if (apart > Near) errors.Add($"{who} in {swatch.Label}: {before[main.First()].Name} comes out #{tone.ToHtml(false)}, {apart:0} levels from #{Color.FromHtml(swatch.Hex).ToHtml(false)}");
        foreach (var i in painted)
            if (after[i].Tone.R > 1 || after[i].Tone.G > 1 || after[i].Tone.B > 1) errors.Add($"{who} in {swatch.Label}: {before[i].Name} is lighter than white");
        // (A lit shade that glows as cream as before hides a dark swatch altogether.)
        static float Light(Color c) => .2126f * c.R + .7152f * c.G + .0722f * c.B;
        foreach (var i in painted)
            if (before[i].Material is BaseMaterial3D { EmissionEnabled: true } was && after[i].Material is BaseMaterial3D now &&
                Light(now.Emission.SrgbToLinear()) > Light(was.Emission.SrgbToLinear()) * Math.Min(1.01f, 1.35f * MathF.Sqrt(Light(Color.FromHtml(swatch.Hex).SrgbToLinear()))))
                errors.Add($"{who} in {swatch.Label}: {before[i].Name} still glows in its old colour");
        return apart;
    }

    void CheckSwatches()
    {
        foreach (var row in File.ReadLines(OS.GetCmdlineUserArgs()[0]).Select((line) => line.Split('\t')))
        {
            if (row[0] != "@words") { _files.TryAdd(row[0], row[1]); continue; }
            using var list = JsonDocument.Parse(File.ReadAllText(row[1]));
            foreach (var piece in list.RootElement.GetProperty("pieces").EnumerateObject())
                _words[piece.Name] = piece.Value.EnumerateObject().ToDictionary((m) => m.Name, (m) => m.Value.GetString()!);
            foreach (var metal in list.RootElement.GetProperty("painted_metal").EnumerateArray()) _paintedMetal.Add(metal.GetString()!);
            foreach (var piece in list.RootElement.GetProperty("little").EnumerateArray()) _little.Add(piece.GetString()!);
        }
        int pieces = 0, tried = 0, copies = 0;
        float worst = 0;
        var keep = new List<string>();
        foreach (var kind in Colourable().GroupBy((p) => (p.Stem, p.Prop)))
        {
            var (stem, prop) = kind.Key;
            if (Load(stem) is not { } model) { errors.Add($"{stem}: no such model to colour"); continue; }
            try
            {
                CheckWords(stem, model);
                var before = Drawn(model);
                if (before.All((s) => s.Kept))
                {
                    keep.Add(stem);
                    if (kind.Any((p) => p.Offered)) errors.Add($"{stem}: its card offers swatches, and nothing of it takes one");
                    continue;
                }
                var points = Points(model);
                pieces++;
                foreach (var swatch in Swatches.ALL)
                {
                    var piece = (Node3D)model.Duplicate();
                    try
                    {
                        if (prop) HouseholdView.TintProp(piece, swatch.Id);
                        else HouseholdView.TintPiece(piece, swatch.Id);
                        tried++;
                        // The colour is all that changes: the piece is the shape it collides as, to the last digit.
                        if (!Points(piece).SequenceEqual(points)) errors.Add($"{stem} in {swatch.Label}: its faces have moved");
                        worst = Math.Max(worst, CheckPainted(stem, swatch, before, Drawn(piece)) ?? 0);
                        if (!HomeCopies.Has(stem)) continue;
                        // And what is drawn from afar is painted the same.
                        var near = BuildKit.Meshes(piece).Where((m) => m.Mesh != null && !HomeCopies.Comes(m)).ToList();
                        HomeCopies.Add(piece, stem, swatch.Id, prop);
                        if (piece.GetNodeOrNull<MeshInstance3D>("Far") is not { } far) { errors.Add($"{stem} in {swatch.Label}: no copy for afar"); continue; }
                        Compare($"{stem} in {swatch.Label}", piece, near, far);
                        copies++;
                    }
                    finally { piece.Free(); }
                }
            }
            catch (Exception error) { errors.Add($"{stem}: {error.Message}"); }
            finally { model.Free(); }
        }
        GD.Print($"Painted {pieces} pieces in {tried} swatches, the main part at most {worst:0} levels off, {copies} copies for afar like them");
        GD.Print($"{keep.Count} pieces keep their own colours: {string.Join(", ", keep)}");
    }

    /// <summary>
    /// The pieces the houses came with, in every swatch, as the town draws them (<see cref="View.BuiltinDrawing"/>): the
    /// beds, cupboards and desk of the city file, the models that stand in for its sofa, fridge, lamp and bench, and the
    /// neighbours' own. Then the finish taken off again: every mesh and material as it was.
    /// </summary>
    void CheckHouses()
    {
        BuildKit.Source = (stem) =>
        {
            if (Load(stem) is not { } model) return null;
            var scene = new PackedScene();
            var packed = scene.Pack(model);
            model.Free();
            return packed == Error.Ok ? scene : null;
        };
        try
        {
            using var doc = new GltfDocument();
            using var state = new GltfState();
            if (doc.AppendFromFile(_files["@lane"], state) != Error.Ok) throw new InvalidDataException("cannot read the town");
            var city = (Node3D)doc.GenerateScene(state);
            AddChild(city);
            View.LaneFurniture.Sort(city);
            var lane = View.LaneIndex.Build(city);
            View.LaneFurniture.Rest(lane);
            View.LaneFixtures.Place(lane, city);
            foreach (var piece in Furnish.Every)
                if (!lane.Pieces.ContainsKey(piece.Id) && BuildKit.Shared.Make(View.FurnishProps.Stem(piece.Model)) is { } node)
                    View.FurnishProps.PlacePiece(lane, city, piece, node);

            int pieces = 0, tried = 0, copies = 0;
            float worst = 0;
            foreach (var house in Houses)
            {
                var shell = BuildLife.AdoptStructure(Sample.CreateHousehold("audit", house), house);
                // (With what the neighbours bring and the beds of those who may still come.)
                foreach (var def in Builtins.Of(house).Where((d) => d.Spare && !shell.Builtins!.Contains(d.Id)))
                {
                    shell.Builtins!.Add(def.Id);
                    shell.Furniture.Add(Builtins.PieceOf(def));
                }
                View.BuiltinDrawing.Apply(lane, shell);
                // (The lamps are switched off and on between one swatch and the next, as their people do.)
                void Switch(bool on)
                {
                    var state = new View.LaneState { LampSwitch = _ => on };
                    foreach (var piece in shell.Furniture)
                        foreach (var (node, _) in View.BuiltinDrawing.NodesOf(piece.Id))
                            foreach (var lamp in BuildKit.Walk(node).OfType<View.LampView>()) lamp.Update(state);
                }
                Switch(true);
                var drawn = shell.Furniture.Where((piece) => Builtins.ById(piece.Builtin) is { Kit: null })
                    .Select((piece) => (Def: Builtins.ById(piece.Builtin)!, Piece: piece, Nodes: View.BuiltinDrawing.NodesOf(piece.Id).Select((n) => n.Node).ToList())).ToList();
                foreach (var def in Builtins.Of(house).Where((d) => d.Kit == null))
                    if (drawn.FirstOrDefault((d) => d.Def.Id == def.Id).Nodes is not { Count: > 0 }) errors.Add($"{def.Id}: nothing in the town draws it");
                var worn = drawn.Select((d) => d.Nodes.SelectMany(Worn).ToList()).ToList();
                var before = drawn.Select((d) => d.Nodes.Select(Drawn).ToList()).ToList();
                foreach (var (def, _, nodes) in drawn)
                {
                    if (Furnish.Every.FirstOrDefault((piece) => piece.Id == def.Id) is { } brought)
                    {
                        // (A model of the library, and a desk has its chair with it: its words are the model's.)
                        if (Load(View.FurnishProps.Stem(brought.Model)) is not { } model) continue;
                        CheckWords(View.FurnishProps.Stem(brought.Model), model);
                        model.Free();
                    }
                    else foreach (var node in nodes) if (BuildKit.Meshes(node).Any((m) => m.Mesh != null)) CheckWords($"{def.Id}/{node.Name}", node);
                }
                foreach (var swatch in Swatches.ALL)
                {
                    foreach (var piece in shell.Furniture) piece.Finish = swatch.Id;
                    View.BuiltinDrawing.Apply(lane, shell);
                    Switch(false);
                    Switch(true);
                    for (var n = 0; n < drawn.Count; n++)
                    {
                        var (def, _, nodes) = drawn[n];
                        tried++;
                        var mine = Enumerable.Range(0, nodes.Count).Where((k) => def.Painted == null || def.Painted.Contains(nodes[k].Name.ToString())).ToList();
                        worst = Math.Max(worst, CheckPainted(def.Id, swatch, mine.SelectMany((k) => before[n][k]).ToList(), mine.SelectMany((k) => Drawn(nodes[k])).ToList()) ?? 0);
                        foreach (var k in Enumerable.Range(0, nodes.Count).Except(mine))
                            if (!Drawn(nodes[k]).Select((s) => s.Tone).SequenceEqual(before[n][k].Select((s) => s.Tone))) errors.Add($"{def.Id} in {swatch.Label}: {nodes[k].Name} is not part of it, but took the swatch");
                        foreach (var far in nodes.SelectMany(BuildKit.Meshes).Where((m) => m.Name == "Far" && HomeCopies.IsCopy(m)))
                        {
                            var root = (Node3D)far.GetParent();
                            Compare($"{def.Id} in {swatch.Label}", root, BuildKit.Meshes(root).Where((m) => m.Mesh != null && !HomeCopies.IsCopy(m)).ToList(), far);
                            copies++;
                        }
                    }
                }
                pieces += drawn.Count;
                foreach (var piece in shell.Furniture) piece.Finish = null;
                Switch(false);
                View.BuiltinDrawing.Apply(lane, shell);
                Switch(true);
                for (var n = 0; n < drawn.Count; n++)
                    if (!drawn[n].Nodes.SelectMany(Worn).SequenceEqual(worn[n])) errors.Add($"{drawn[n].Def.Id}: not as it was once the swatch is taken off");
                View.BuiltinDrawing.ApplyAll(lane, Array.Empty<HouseholdModel>());
            }
            GD.Print($"Painted {pieces} pieces of the houses' own in {tried} swatches, the main part at most {worst:0} levels off, {copies} copies for afar like them");
            city.Free();
        }
        catch (Exception error) { errors.Add($"The houses' own pieces: {error}"); }
        finally { BuildKit.Source = null; }
        foreach (var key in _words.Keys.Except(_said)) errors.Add($"paint-words.json has {key}, which nobody can colour");
    }

    /// <summary>What every mesh under a node wears: its mesh and the material of each surface.</summary>
    static IEnumerable<(ulong, ulong)> Worn(Node3D node) =>
        BuildKit.Meshes(node).Where((m) => m.Mesh != null).SelectMany((m) => Enumerable.Range(0, m.Mesh.GetSurfaceCount())
            .Select((i) => (m.Mesh.GetInstanceId(), m.GetActiveMaterial(i)?.GetInstanceId() ?? 0)));
}
