using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.View;
using Aabb = Godot.Aabb;

namespace Hearth.Build;

/// <summary>
/// Draws a <see cref="HouseholdModel"/> as Godot meshes (a port of <c>syncHouseholdView</c> in
/// <c>src/building/view.ts</c>): walls cut round their doors and windows with the outside skin and
/// inside paint they carry, kit doors and windows in the holes, floors laid in kit modules per room
/// finish, upper slabs with stair holes, roofs with their covering, colour, dormer and chimney,
/// stairs, kit furniture tinted by finish and settled onto its floor (<c>settle.ts</c>), and the yard.
///
/// Every piece carries metadata the build view reads: <c>hearth_build</c> (wall, opening, piece,
/// stair, roof, floor, yard), <c>hearth_story</c>, and <c>hearth_wall_id</c> or <c>hearth_id</c>.
/// The view never changes the model.
/// </summary>
public partial class HouseholdView : Node3D
{
    public BuildKit Kit { get; }
    /// <summary>The authored ground floor of an adopted house is still showing: do not lay a second one over it.</summary>
    public bool SkipGroundFloors { get; set; }
    /// <summary>Only these walls, openings, pieces, stairs and roofs are drawn, by id (null: all of them).</summary>
    public Func<string, bool>? Draws { get; set; }

    // The lane's windows and door surrounds are cut into its own meshes. Reuse their
    // exact triangles, including window holes, and inherit the parent's cutaway.
    static void PaintOriginal(LaneView view, HouseholdModel model, HashSet<string> original, Action<MeshInstance3D> add)
    {
        var painted = model.Walls.Where(w => original.Contains(w.Id) && w.Interior is not (null or "plaster")).ToArray();
        if (painted.Length == 0 || !view.Lane.Structures.TryGetValue(model.ResidencePlaceId, out var lane) ||
            Hearth.Core.Sim.Layout.StructureById(model.ResidencePlaceId) is not { } lot) return;
        var center = new Vector3((float)(lot.MinX + lot.MaxX) / 2, 0, (float)(lot.MinZ + lot.MaxZ) / 2);
        foreach (var mesh in lane.Walls)
        {
            // The lane indexes glass, sash, crown mouldings and siding as walls too.
            // Exterior walls have a separate lining. Partitions are single numbered meshes.
            var name = mesh.Name.ToString();
            if (!name.EndsWith("_inside") && !(name.Contains("_wall_") && char.IsDigit(name[^1]))) continue;
            var shapes = new Shapes();
            var transform = mesh.GlobalTransform;
            var local = transform.AffineInverse();
            var faces = mesh.Mesh.GetFaces();
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = transform * faces[i];
                var b = transform * faces[i + 1];
                var c = transform * faces[i + 2];
                var normal = (c - a).Cross(b - a).Normalized();
                if (Mathf.Abs(normal.Y) > .01f) continue;
                var mid = (a + b + c) / 3;
                foreach (var wall in painted)
                {
                    var alongX = wall.A.Z == wall.B.Z;
                    if (Mathf.Abs(alongX ? normal.Z : normal.X) < .99f ||
                        Geom.DistToSegment(wall.A, wall.B, new(mid.X, mid.Z)) > wall.Thickness / 2 + .04 ||
                        wall.Exterior != null && normal.Dot(center - mid) < 0) continue;
                    var lift = normal * .003f;
                    Vector2 Uv(Vector3 p) => new(alongX ? p.X : p.Z, p.Y);
                    Shapes.Tri(shapes.On(HouseholdView.Inside(wall.Interior)),
                        local * (a + lift), local * (b + lift), local * (c + lift),
                        (transform.Basis.Transposed() * normal).Normalized(), Uv(a), Uv(b), Uv(c));
                    break;
                }
            }
            if (shapes.Empty) continue;
            var paint = new MeshInstance3D { Mesh = shapes.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            mesh.AddChild(paint);
            add(paint);
        }
    }


    /// <summary>The placed pieces by furniture id, after the last <see cref="Sync"/>.</summary>
    public Dictionary<string, Node3D> Pieces { get; } = new();
    /// <summary>The settled rest height of each piece (in the view's own frame).</summary>
    public Dictionary<string, float> Rest { get; } = new();

    public HouseholdView(BuildKit? kit = null)
    {
        Kit = kit ?? BuildKit.Shared;
        Name = "Household";
    }

    // ---- Materials ---------------------------------------------------------------------------

    static readonly Dictionary<string, Material> Made = new();

    static StandardMaterial3D Plain(string key, Color color, float rough = 0.88f)
    {
        if (Made.TryGetValue(key, out var found)) return (StandardMaterial3D)found;
        var material = new StandardMaterial3D { AlbedoColor = color, Roughness = rough };
        Made[key] = material;
        return material;
    }

    /// <summary>The room-side paint.</summary>
    public static Material Inside(string? paint) =>
        Pattern(paint) ?? Plain("in:" + (paint ?? "plaster"), Color.FromHtml(WallMaterials.INTERIOR_COLOR.GetValueOrDefault(paint ?? "plaster", "#efe6d8")), 0.92f);

    /// <summary>Wall tops, ends and the reveals of openings.</summary>
    public static Material Trim => Plain("trim", Color.FromHtml("#e9dfcf"), 0.85f);

    public static readonly Dictionary<string, string> SlabColor = new()
    {
        ["oak"] = "#c4a574",
        ["tile"] = "#d7ddd8",
        ["painted"] = "#efe6c9",
        ["brick"] = "#a87858",
    };

    /// <summary>Every swatch's colour (<see cref="Swatches"/>): the first four are the web build's piece finishes.</summary>
    public static readonly Dictionary<string, string> PieceColor = Swatches.ALL.ToDictionary((s) => s.Id, (s) => s.Hex);

    static Shader? _skinShader;

    /// <summary>
    /// The street skin, drawn in the shader from wall-space metres (UV): clapboard boards with their
    /// shadow lines, coursed stone, timber framing over render, or running-bond brick. The kit's
    /// own colours (Siding, Stone, Timber, Brick and Mortar), not a copied texture.
    /// </summary>
    public static Material Skin(string? exterior, string? plaster = null)
    {
        var key = "skin:" + (exterior ?? "clapboard") + plaster;
        if (Made.TryGetValue(key, out var found)) return found;
        _skinShader ??= Hearth.View.OneShader.Of(SkinCode);
        var material = new ShaderMaterial { Shader = _skinShader };
        var (pattern, a, b) = (exterior ?? "clapboard") switch
        {
            "stone" => (1, "#b7b2a8", "#8f877b"),
            "timber" => (2, "#ece2cf", "#4a2e1c"),
            "brick" => (3, "#a85e4a", "#d6cdbd"),
            _ => (0, "#ede0c7", "#c9b89a"),
        };
        material.SetShaderParameter("pattern", pattern);
        material.SetShaderParameter("base_color", Color.FromHtml(plaster ?? a));
        material.SetShaderParameter("line_color", plaster == null ? Color.FromHtml(b) : Color.FromHtml(plaster).Darkened(.15f));
        Made[key] = material;
        return material;
    }

    const string SkinCode = @"
shader_type spatial;
uniform int pattern = 0;
uniform vec3 base_color : source_color = vec3(0.93, 0.88, 0.78);
uniform vec3 line_color : source_color = vec3(0.8, 0.72, 0.6);

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void fragment() {
	vec2 m = UV;
	vec3 col = base_color;
	float rough = 0.86;
	if (pattern == 0) {
		// Clapboard: 18 cm boards, each a little darker at its foot where the next overlaps.
		float v = fract(m.y / 0.18);
		col = mix(line_color, base_color, smoothstep(0.0, 0.22, v));
		col *= 0.96 + 0.04 * v;
		float wobble = hash(vec2(floor(m.y / 0.18), 3.0));
		col *= 0.97 + 0.05 * wobble;
	} else if (pattern == 1) {
		// Coursed stone: 30 cm courses, blocks of differing length, recessed mortar.
		float row = floor(m.y / 0.3);
		float w = 0.45 + 0.3 * hash(vec2(row, 1.0));
		float x = m.x / w + hash(vec2(row, 7.0));
		float cell = floor(x);
		vec2 f = vec2(fract(x) * w, fract(m.y / 0.3) * 0.3);
		float mortar = min(min(f.x, w - f.x), min(f.y, 0.3 - f.y));
		float tone = 0.86 + 0.2 * hash(vec2(cell, row));
		col = mix(line_color * 1.05, base_color * tone, smoothstep(0.008, 0.02, mortar));
		rough = 0.95;
	} else if (pattern == 2) {
		// Timber framing: dark posts every 1.2 m, a sole plate, a rail and a head, braces between.
		float px = fract(m.x / 1.2) * 1.2;
		float beam = step(px, 0.12);
		beam = max(beam, step(m.y, 0.16));
		beam = max(beam, step(abs(m.y - 1.1), 0.06));
		beam = max(beam, step(2.22, m.y) * step(m.y, 2.36));
		float d = abs((px - 0.12) - (m.y - 0.16) * 0.55);
		beam = max(beam, step(d, 0.06) * step(0.16, m.y) * step(m.y, 1.04));
		col = mix(base_color, line_color, beam);
		rough = mix(0.92, 0.8, beam);
	} else {
		// Running bond: 7.5 cm courses of 23 cm bricks, every other course half a brick on.
		float row = floor(m.y / 0.075);
		float x = m.x / 0.23 + 0.5 * mod(row, 2.0);
		vec2 f = vec2(fract(x) * 0.23, fract(m.y / 0.075) * 0.075);
		float mortar = min(min(f.x, 0.23 - f.x), min(f.y, 0.075 - f.y));
		float tone = 0.85 + 0.25 * hash(vec2(floor(x), row));
		col = mix(line_color, base_color * tone, smoothstep(0.004, 0.009, mortar));
		rough = 0.93;
	}
	ALBEDO = col;
	ROUGHNESS = rough;
}
";

    // ---- Sync (incremental by stable ID so changing one roof or piece never rebuilds 80 unchanged nodes) ----

    readonly record struct FurnitureSig(
        string Kind, string? Catalog, string? Finish,
        double X, double Z, double Rot, double W, double D, double Story, string? Builtin, string? Join, float Rest, bool Stocked, string House, Stand? Stand, double Lift);

    readonly Dictionary<string, (string Key, Node3D Node)> _wallNodes = new();
    readonly Dictionary<string, (string Key, Node3D Node)> _openingNodes = new();
    readonly Dictionary<string, (FurnitureSig Key, Node3D Node)> _furnitureNodes = new();
    readonly Dictionary<string, (string Key, Node3D Node)> _stairNodes = new();
    readonly Dictionary<string, (string Key, Node3D Node)> _roofNodes = new();
    readonly List<Node> _floorNodes = new();
    string _floorsKey = "";
    string _roomsWallKey = "";
    Dictionary<double, List<Room>> _roomsCache = new();
    readonly List<Node> _loftNodes = new();
    string _loftKey = "";
    HouseholdModel? _drawn;
    int _recutTurn;
    Node? _yardNode;
    string _yardKey = "";
    /// <summary>True when the most recent <see cref="Sync"/> only added/updated/removed roof nodes.</summary>
    public bool LastSyncOnlyRoofs { get; private set; }

    static bool SyncSection<T, TKey>(
        Node parent,
        IEnumerable<T> items,
        Dictionary<string, (TKey Key, Node3D Node)> cache,
        Func<T, string> getId,
        Func<T, (bool Skip, TKey Key)> getKey,
        Func<T, Node3D?> build,
        Action<string, Node3D>? onKept = null) where TKey : IEquatable<TKey>
    {
        var changed = false;
        var seen = new HashSet<string>();
        foreach (var item in items)
        {
            var id = getId(item);
            var (skip, key) = getKey(item);
            if (skip) continue;
            seen.Add(id);
            if (cache.TryGetValue(id, out var existing) && existing.Key.Equals(key) && GodotObject.IsInstanceValid(existing.Node))
            {
                onKept?.Invoke(id, existing.Node);
                continue;
            }
            if (cache.TryGetValue(id, out var stale) && GodotObject.IsInstanceValid(stale.Node))
            {
                parent.RemoveChild(stale.Node);
                stale.Node.QueueFree();
            }
            cache.Remove(id);
            if (build(item) is { } created)
            {
                parent.AddChild(created);
                cache[id] = (key, created);
                onKept?.Invoke(id, created);
                changed = true;
            }
        }
        foreach (var id in cache.Keys.Where((k) => !seen.Contains(k)).ToList())
        {
            var old = cache[id].Node;
            if (GodotObject.IsInstanceValid(old))
            {
                parent.RemoveChild(old);
                old.QueueFree();
            }
            cache.Remove(id);
            changed = true;
        }
        return changed;
    }

    static bool SyncSection<T>(
        Node parent,
        IEnumerable<T> items,
        Dictionary<string, (string Key, Node3D Node)> cache,
        Func<T, string> getId,
        Func<T, string?> getKey,
        Func<T, Node3D?> build,
        Action<string, Node3D>? onKept = null) =>
        SyncSection<T, string>(parent, items, cache, getId, (item) => { var k = getKey(item); return (k == null, k ?? ""); }, build, onKept);

    static string PointsKey(IEnumerable<Vec2> pts) => string.Join(";", pts.Select((p) => $"{p.X:0.###},{p.Z:0.###}"));


    /// <summary>What every part of a drawn house depends on.</summary>
    static string HouseKey(HouseholdModel model) =>
        $"{model.ResidencePlaceId}|{model.ObjectPrefix}|{model.AdoptedStructureId}|{model.LaneFacade}|{model.Foundation?.Height}|{Stories.GroundWallTop(model):0.###}";

    /// <summary>(<paramref name="floors"/>: the ground story's floors, for whoever asks about many pieces.)</summary>
    FurnitureSig SigOf(HouseholdModel model, FurniturePiece p, string house, List<List<Vec2>>? floors = null)
    {
        var story = (int)Stories.StoryOf(p.Story);
        var rest = FloorAt(model, story, p.Position, _lawn) + (Catalog.MountOf(p) == "top" ? (float)Catalog.TopUnder(model, p.Position, story) : 0);
        var stocked = p.Kind == "food_storage" && model.Storage.TryGetValue(p.Id, out var bin) && bin.Items.Sum((item) => item.Portions) > 0;
        return new(p.Kind, p.Catalog, p.Finish, p.Position.X, p.Position.Z, p.Rotation, p.Footprint.Width, p.Footprint.Depth, story, p.Builtin, p.Join, rest, stocked, house,
            // (Out in the yard it stands on the ground as that is there, a rug on the paving under it.)
            YardGround.Of(model, p, _lawn, floors), LaidUnder(model, p, floors));
    }

    /// <summary>Only the ground has another shape: the yard is laid anew, and what stands or lies differently on it is stood up again.</summary>
    public void SyncGround(HouseholdModel model)
    {
        if (_drawn is not { } before) { Sync(model); return; }
        var lawn = LawnOf(model);
        var floors = Stories.WalkablePolygons(model, 0);
        var moved = model.Furniture.Where(piece => Pieces.ContainsKey(piece.Id) && !StandsTheSame(before, model, piece, lawn, floors)).ToList();
        _drawn = model;
        _lawn = lawn;
        foreach (var piece in moved)
        {
            StandUp(Pieces[piece.Id], model, piece, (int)Stories.StoryOf(piece.Story));
            Rest[piece.Id] = Pieces[piece.Id].Position.Y;
        }
        var house = HouseKey(model);
        foreach (var piece in model.Furniture)
            if (_furnitureNodes.TryGetValue(piece.Id, out var kept)) _furnitureNodes[piece.Id] = (SigOf(model, piece, house, floors), kept.Node);
        LayYard(model);
    }

    /// <summary>Rebuild the household from the model, but for the pieces in <paramref name="keep"/> (play hangs collision and lamps on the parts).</summary>
    public void Sync(HouseholdModel model, HashSet<Node>? keep = null)
    {
        _lawn = LawnOf(model);
        foreach (var child in GetChildren())
        {
            if (keep?.Contains(child) == true) continue;
            RemoveChild(child);
            child.QueueFree();
        }
        _wallNodes.Clear();
        _openingNodes.Clear();
        _stairNodes.Clear();
        _roofNodes.Clear();
        _floorNodes.Clear();
        _floorsKey = "";
        _loftNodes.Clear();
        _loftKey = "";
        _yardNode = null;
        var house = HouseKey(model);
        var saved = Pieces.Where((p) => keep?.Contains(p.Value) == true).ToList();
        _furnitureNodes.Clear();
        foreach (var (id, node) in saved)
            if (model.Furniture.FirstOrDefault((p) => p.Id == id) is { } piece) _furnitureNodes[id] = (SigOf(model, piece, house), node);
        SyncEdit(model);
    }

    /// <summary>Draw only what changed since the last drawing. The node moves to the model's city anchor.</summary>
    public void SyncEdit(HouseholdModel model)
    {
        _drawn = model;
        _lawn = LawnOf(model);
        var house = HouseKey(model);
        Position = new Vector3((float)model.CityAnchor.X, (float)(model.Foundation?.Height ?? 0), (float)model.CityAnchor.Z);
        Rotation = new Vector3(0, (float)model.CityAnchor.Yaw, 0);

        var groundTop = (float)Stories.GroundWallTop(model);
        var wallGeoKey = string.Join(";", model.Walls.Select((w) => $"{w.Id}:{w.A.X:0.###},{w.A.Z:0.###}-{w.B.X:0.###},{w.B.Z:0.###}:{w.Story ?? 0}"));
        Dictionary<double, List<Room>> rooms;
        if (wallGeoKey == _roomsWallKey)
        {
            rooms = _roomsCache;
        }
        else
        {
            _roomsWallKey = wallGeoKey;
            rooms = new Dictionary<double, List<Room>>();
            foreach (var story in Rooms.StoriesOf(model)) rooms[story] = Rooms.DeriveRooms(model, story);
            _roomsCache = rooms;
        }
        var ends = new Dictionary<(long, long, double), int>();
        foreach (var wall in model.Walls)
        {
            foreach (var p in new[] { wall.A, wall.B })
            {
                var key = (Key(p.X), Key(p.Z), Stories.StoryOf(wall.Story));
                ends[key] = ends.GetValueOrDefault(key) + 1;
            }
        }
        bool Joined(Vec2 p, double story) => ends.GetValueOrDefault((Key(p.X), Key(p.Z), story)) > 1;
        var openingsByWall = model.Openings.GroupBy((o) => o.WallId).ToDictionary(
            (g) => g.Key,
            (g) => string.Join(",", g.OrderBy((o) => o.Along).Select((o) => $"{o.Id}:{o.Kind}:{o.Along:0.###}:{o.Width:0.###}:{o.Height:0.###}:{o.Sill:0.###}")));
        var roomsKeyByStory = rooms.ToDictionary(
            (kv) => kv.Key,
            (kv) => string.Join("|", kv.Value.Select((r) => $"{r.Id}:{PointsKey(r.Polygon)}")));

        var nonRoofChanged = false;
        nonRoofChanged |= SyncSection(this, model.Walls, _wallNodes,
            (w) => w.Id,
            (w) =>
            {
                if (Draws?.Invoke(w.Id) == false) return null;
                var story = Stories.StoryOf(w.Story);
                var fresh = _recut.ContainsKey(w.Id) ? _recutTurn : 0;
                return $"{house}|{fresh}|{w.A.X:0.###},{w.A.Z:0.###}|{w.B.X:0.###},{w.B.Z:0.###}|{w.Thickness:0.###}|{w.Height:0.###}|{w.Exterior}|{w.Interior}|{story}|{groundTop:0.###}|{Joined(w.A, story)}|{Joined(w.B, story)}|{openingsByWall.GetValueOrDefault(w.Id, "")}|{roomsKeyByStory.GetValueOrDefault(story, "")}";
            },
            (w) =>
            {
                var story = Stories.StoryOf(w.Story);
                return PlaceWall(model, w, groundTop, rooms.GetValueOrDefault(story) ?? new List<Room>(), Joined(w.A, story), Joined(w.B, story));
            });

        var byId = model.Walls.ToDictionary((wall) => wall.Id);
        nonRoofChanged |= SyncSection(this, model.Openings, _openingNodes,
            (o) => o.Id,
            (o) =>
            {
                if (!byId.TryGetValue(o.WallId, out var wall) || Draws?.Invoke(o.Id) == false) return null;
                var fresh = _recut.ContainsKey(o.WallId) ? _recutTurn : 0;
                return $"{house}|{fresh}|{o.WallId}|{o.Kind}|{o.Style}|{o.Along:0.###}|{o.Width:0.###}|{o.Height:0.###}|{o.Sill:0.###}|{wall.A.X:0.###},{wall.A.Z:0.###}|{wall.B.X:0.###},{wall.B.Z:0.###}|{wall.Thickness:0.###}|{wall.Story ?? 0}|{groundTop:0.###}";
            },
            (o) => byId.TryGetValue(o.WallId, out var wall) ? PlaceOpening(o, wall, groundTop) : null);

        var rests = new Dictionary<string, (Node3D Node, float Y)>();
        foreach (var (id, node) in Pieces) if (Rest.TryGetValue(id, out var y)) rests[id] = (node, y);
        Pieces.Clear();
        Rest.Clear();
        var plates = Stories.WalkablePolygons(model, 0);
        nonRoofChanged |= SyncSection<FurniturePiece, FurnitureSig>(this, model.Furniture, _furnitureNodes,
            (p) => p.Id,
            (p) => Draws?.Invoke(p.Id) == false
                ? (true, default)
                : (false, SigOf(model, p, house, plates)),
            (p) => PlaceFurniture(model, p, groundTop),
            (id, node) =>
            {
                Pieces[id] = node;
                Rest[id] = rests.TryGetValue(id, out var was) && was.Node == node ? was.Y : node.Position.Y;
            });

        nonRoofChanged |= SyncSection(this, model.Stairs, _stairNodes,
            (s) => s.Id,
            (s) => $"{s.Position.X:0.###},{s.Position.Z:0.###}|{s.Rotation:0.###}|{s.Width:0.###}|{s.Run:0.###}|{s.Rise:0.###}|{s.Steps}|{s.Form}|{s.Direction}|{s.Story ?? 0}|{groundTop:0.###}|{OpenSides(model, s)}",
            (s) => PlaceStair(model, s));

        var roofsChanged = SyncSection(this, model.Roofs, _roofNodes,
            (r) => r.Id,
            (r) => Draws?.Invoke(r.Id) == false ? null
                : UnderRooms(r, rooms) ? null
                : RoofKey(r, Against(r, rooms, out var joins), joins, groundTop),
            (r) => PlaceRoof(Against(r, rooms, out var joins), groundTop, joins));

        var stairsFloorKey = string.Join(";", model.Stairs.Select((s) => $"{s.Id}:{s.Position.X:0.###},{s.Position.Z:0.###}:{s.Rotation:0.###}:{s.Story ?? 0}"));
        var finishKey = string.Join(";", model.FloorFinishes.OrderBy((kv) => kv.Key).Select((kv) => $"{kv.Key}={kv.Value}"));
        var spansKey = string.Join(";", (model.Floors ?? new List<FloorSpan>()).Select((f) => $"{f.Id}:{f.A.X:0.###},{f.A.Z:0.###}-{f.B.X:0.###},{f.B.Z:0.###}:{f.Story ?? 0}:{f.Finish}"));
        var nextFloorsKey = $"{SkipGroundFloors}|{groundTop:0.###}|{string.Join("|", roomsKeyByStory.OrderBy((kv) => kv.Key).Select((kv) => $"{kv.Key}={kv.Value}"))}|{finishKey}|{stairsFloorKey}|{spansKey}";
        if (nextFloorsKey != _floorsKey)
        {
            nonRoofChanged = true;
            _floorsKey = nextFloorsKey;
            foreach (var old in _floorNodes)
            {
                if (GodotObject.IsInstanceValid(old)) { RemoveChild(old); old.QueueFree(); }
            }
            _floorNodes.Clear();
            foreach (var (story, list) in rooms)
            {
                foreach (var room in list)
                {
                    if (story > 0)
                    {
                        var holes = model.Stairs
                            .Where((stair) => Stories.DestinationStory(stair) == story)
                            .Select((stair) => (IReadOnlyList<Vec2>)Stories.StairOpening(stair))
                            .Where((hole) => Geom.PointInPolygon(Geom.Centroid(hole), room.Polygon))
                            .ToList();
                        var top = (float)Stories.FinishedFloorY(story, groundTop);
                        var finish = Rooms.RoomFinish(model, room) ?? "oak";
                        var slab = Slab($"Slab_{room.Id}", room.Polygon, holes, top - (float)Stories.SLAB_THICKNESS, top, SlabColor.GetValueOrDefault(finish, "#c4a574"));
                        if (slab != null)
                        {
                            if (Pattern(finish) is { } surface) slab.MaterialOverride = surface;
                            Tag(slab, "floor", story);
                            AddChild(slab);
                            _floorNodes.Add(slab);
                        }
                        continue;
                    }
                    if (SkipGroundFloors) continue;
                    if (TileRoomFloor(model, room) is { } floor)
                    {
                        AddChild(floor);
                        _floorNodes.Add(floor);
                    }
                }
            }
            foreach (var span in model.Floors ?? new List<FloorSpan>())
                if (PlaceFloorSpan(model, span, rooms.GetValueOrDefault(Stories.StoryOf(span.Story))) is { } node) { AddChild(node); _floorNodes.Add(node); }
        }

        var flight = model.AdoptedStructureId == "ash-house" ? model.Stairs.FirstOrDefault((stair) => stair.Id == AshLoft.ASH_STAIR.Id) : null;
        var loftKey = flight == null ? ""
            : $"{house}|{flight.Position}|{flight.Rotation}|{wallGeoKey}|{string.Join(",", AshLoft.ASH_LOFT_PIECES.Select((p) => Builtins.Governed(model, p.Id)))}";
        if (loftKey != _loftKey)
        {
            nonRoofChanged = true;
            foreach (var old in _loftNodes)
                if (GodotObject.IsInstanceValid(old)) { RemoveChild(old); old.QueueFree(); }
            _loftNodes.Clear();
            _loftKey = loftKey;
            if (flight != null)
            {
                var from = GetChildCount();
                PlaceLoftDen(model);
                for (var i = from; i < GetChildCount(); i++) _loftNodes.Add(GetChild(i));
            }
        }

        nonRoofChanged |= LayYard(model);
        LastSyncOnlyRoofs = roofsChanged && !nonRoofChanged;

        // Edited roofs and upper floors can move or be cut away without
        // moving the camera far enough to rebuild the static lighting cache.
        if (roofsChanged || nonRoofChanged)
            foreach (var part in RoofNodes.Concat(_floorNodes))
                if (part.HasMeta("hearth_build") && (part.GetMeta("hearth_build").AsString() == "roof" || part.GetMeta("hearth_story").AsDouble() > 0))
                    foreach (var mesh in BuildKit.Meshes(part)) mesh.GIMode = GeometryInstance3D.GIModeEnum.Dynamic;
    }

    public IEnumerable<Node3D> RoofNodes => _roofNodes.Values.Select((v) => v.Node);

    /// <summary>Lay the yard anew if it, the ground it lies on or the way to the door has changed.</summary>
    bool LayYard(HouseholdModel model)
    {
        var key = YardFingerprint(model);
        if (key == _yardKey && _yardNode != null && GodotObject.IsInstanceValid(_yardNode) && SameGround(_lawn, _yardLawn)) return false;
        (_yardKey, _yardLawn) = (key, _lawn);
        if (_yardNode != null && GodotObject.IsInstanceValid(_yardNode)) { RemoveChild(_yardNode); _yardNode.QueueFree(); }
        _yardNode = PlaceYard(model);
        AddChild(_yardNode);
        return true;
    }

    /// <summary>The ground the yard was last laid on: a neighbour's hill may reach into it.</summary>
    IReadOnlyList<FieldTerrain>? _yardLawn;

    static bool SameGround(IReadOnlyList<FieldTerrain>? a, IReadOnlyList<FieldTerrain>? b) =>
        ReferenceEquals(a, b) || (a?.Count ?? 0) == (b?.Count ?? 0) && (a == null || b == null || a.Zip(b).All((pair) => pair.First.SameShape(pair.Second)));

    static string YardFingerprint(HouseholdModel model)
    {
        var y = model.Yard;
        var f = model.Foundation;
        var a = model.Addresses;
        // (The plot's own walk leads from the door, and the pad lies under the walls.)
        var walk = HomePlots.Entrance(model) is { } door ? $"{door.Inside}{door.Outside}" : "";
        var pad = model.Walls.Count == 0 ? "" : $"{model.Walls.Min((w) => Math.Min(w.A.X, w.B.X))},{model.Walls.Max((w) => Math.Max(w.A.X, w.B.X))},{model.Walls.Min((w) => Math.Min(w.A.Z, w.B.Z))},{model.Walls.Max((w) => Math.Max(w.A.Z, w.B.Z))}";
        return $"{f?.Height}|{f?.IsCleared}|{y?.Plant}|{walk}|{pad}|"
            + string.Join(",", (y?.Paths ?? new()).Select((p) => $"{p.Id}:{p.A.X:0.##},{p.A.Z:0.##}-{p.B.X:0.##},{p.B.Z:0.##}:{p.Width}")) + "|"
            + string.Join(",", (y?.Rails ?? new()).Select((p) => $"{p.Id}:{p.A.X:0.##},{p.A.Z:0.##}-{p.B.X:0.##},{p.B.Z:0.##}")) + "|"
            + string.Join(",", (y?.Fences ?? new()).Select((p) => $"{p.Id}:{p.Kind}:{p.A.X:0.##},{p.A.Z:0.##}-{p.B.X:0.##},{p.B.Z:0.##}")) + "|"
            + string.Join(",", (y?.Hedges ?? new()).Select((p) => $"{p.Id}:{p.A.X:0.##},{p.A.Z:0.##}-{p.B.X:0.##},{p.B.Z:0.##}")) + "|"
            + string.Join(",", (a ?? new()).Select((p) => $"{p.Id}:{p.Name}:{p.X:0.##},{p.Z:0.##}"));
    }

    /// <summary>Refresh the dragged piece and any small objects it carries, picks up or drops.</summary>
    public void RefreshPiece(HouseholdModel model, string id)
    {
        if (_drawn is { } before)
        {
            foreach (var prop in model.Furniture)
            {
                if (prop.Id == id || Catalog.MountOf(prop) != "top" || !Pieces.TryGetValue(prop.Id, out var mounted)) continue;
                var level = Stories.StoryOf(prop.Story);
                var previous = before.Furniture.FirstOrDefault(p => p.Id == prop.Id);
                // Worked out afresh, not added to: a table bought and sold again must leave the vase exactly where it stood.
                if (previous?.Position == prop.Position && previous.Rotation == prop.Rotation &&
                    Catalog.TopUnder(model, prop.Position, level) == Catalog.TopUnder(before, prop.Position, level) && StandsTheSame(before, model, prop)) continue;
                mounted.Rotation = new Vector3(0, (float)prop.Rotation, 0);
                StandUp(mounted, model, prop, (int)level);
                Rest[prop.Id] = mounted.Position.Y;
            }
        }
        _drawn = model;
        var house = HouseKey(model);
        foreach (var prop in model.Furniture)
            if (prop.Id != id && Catalog.MountOf(prop) == "top" && _furnitureNodes.TryGetValue(prop.Id, out var kept)) _furnitureNodes[prop.Id] = (SigOf(model, prop, house), kept.Node);
        _furnitureNodes.Remove(id);
        if (Pieces.Remove(id, out var old))
        {
            Rest.Remove(id);
            RemoveChild(old);
            old.QueueFree();
        }
        var piece = model.Furniture.FirstOrDefault(p => p.Id == id);
        if (piece == null || PlaceFurniture(model, piece, (float)Stories.GroundWallTop(model)) is not { } node) return;
        AddChild(node);
        Pieces[id] = node;
        _furnitureNodes[id] = (SigOf(model, piece, house), node);
        Rest[id] = node.Position.Y;
    }

    static long Key(double v) => (long)Math.Round(v * 100);

    public static void Tag(Node node, string kind, double story, string? id = null)
    {
        node.SetMeta("hearth_build", kind);
        node.SetMeta("hearth_story", story);
        if (id != null) node.SetMeta(kind == "wall" || kind == "opening" ? "hearth_wall_id" : "hearth_id", id);
    }

    public static float WallYaw(Vec2 a, Vec2 b) => Mathf.Atan2(-(float)(b.Z - a.Z), (float)(b.X - a.X));

    static float StoryLift(double? story, float groundTop) => (float)Stories.StoryBaseY(Stories.StoryOf(story), groundTop);

    // ---- Walls -------------------------------------------------------------------------------

    Node3D PlaceWall(HouseholdModel model, WallSegment wall, float groundTop, List<Room> rooms, bool joinA, bool joinB)
    {
        var dx = (float)(wall.B.X - wall.A.X);
        var dz = (float)(wall.B.Z - wall.A.Z);
        var length = Mathf.Sqrt(dx * dx + dz * dz);
        var holder = new Node3D { Name = $"Wall_{wall.Id}" };
        holder.Position = new Vector3((float)wall.A.X, StoryLift(wall.Story, groundTop), (float)wall.A.Z);
        holder.Rotation = new Vector3(0, WallYaw(wall.A, wall.B), 0);
        Tag(holder, "wall", Stories.StoryOf(wall.Story), wall.Id);
        if (length < 0.01f) return holder;
        var normal = new Vector2(-dz / length, dx / length);
        holder.SetMeta("hearth_normal", new Vector3(normal.X, 0, normal.Y));

        // Which face is the street: the side out of every room. Between two rooms both are paint.
        var mid = new Vec2((wall.A.X + wall.B.X) / 2, (wall.A.Z + wall.B.Z) / 2);
        bool InRoom(double side) => rooms.Any((room) => Geom.PointInPolygon(new Vec2(mid.X + normal.X * side, mid.Z + normal.Y * side), room.Polygon));
        var recut = _recut.GetValueOrDefault(wall.Id);
        var plus = InRoom(0.3);
        var minus = InRoom(-0.3);
        var original = wall.Exterior == "clapboard" && (wall.Id.StartsWith("kept-") || wall.Id.StartsWith("entry-"));
        var skin = Skin(wall.Exterior, original && model.AdoptedStructureId is { } lot ? Hearth.Core.Sim.Layout.StructureById(lot)?.Plaster : null);
        var paint = Inside(wall.Interior);
        if (recut != null)
        {
            if (original && recut.Skin != null) skin = recut.Skin;
            if (wall.Interior is null or "plaster" && recut.Lining != null) paint = recut.Lining;
            // A removed partition may leave no closed room to infer the street from.
            plus = recut.Side < 0;
            minus = !plus;
            joinA = joinB = false;
        }
        var plusMat = plus && !minus ? paint : plus ? paint : skin;
        var minusMat = plus && !minus ? skin : paint;
        if (!plus && !minus) (plusMat, minusMat) = (skin, paint);
        holder.SetMeta("hearth_street_side", plus && !minus ? -1 : plus ? 0 : 1);

        var t = (float)wall.Thickness;
        var h = (float)wall.Height;
        var x0 = joinA ? -t / 2 : 0;
        var x1 = joinB ? length + t / 2 : length;
        var holes = model.Openings
            .Where((opening) => opening.WallId == wall.Id)
            .Select((opening) => (A: Mathf.Clamp((float)opening.Along, 0, length), B: Mathf.Clamp((float)(opening.Along + opening.Width), 0, length), Sill: (float)opening.Sill, Top: Mathf.Min(h, (float)(opening.Sill + opening.Height))))
            .Where((hole) => hole.B > hole.A + 0.01f)
            .OrderBy((hole) => hole.A)
            .ToList();
        var lap = original && recut != null && model.AdoptedStructureId == AshBath.HOUSE;
        var shapes = new Shapes();
        // Over a doorway: its own mesh, put away when the wall is cut down (squashed with it, it lay across the way through).
        var heads = new Shapes();
        var headed = false;
        Material? Side(Vector3 n, bool capA, bool capB)
        {
            if (n.Z > 0.5f) return plusMat;
            if (n.Z < -0.5f) return minusMat;
            if (n.X < -0.5f && !capA) return null;
            if (n.X > 0.5f && !capB) return null;
            return Trim;
        }
        void Piece(float a, float b, float y0, float y1, bool capA, bool capB, bool head = false)
        {
            if (b - a < 0.005f || y1 - y0 < 0.005f) return;
            headed |= head;
            var target = head ? heads : shapes;
            target.Box(new Vector3(a, y0, -t / 2), new Vector3(b, y1, t / 2), (n) =>
                lap && n.Z * recut!.Side > 0 ? null : Side(n, capA, capB));
            if (lap) LapBoards(target, skin, recut!.Side, a, b, y0, y1, h);
        }
        var cursor = x0;
        var first = true;
        foreach (var hole in holes)
        {
            if (hole.A > cursor) Piece(cursor, hole.A, 0, h, first ? !joinA : true, true);
            if (hole.Sill > 0.01f) Piece(hole.A, hole.B, 0, hole.Sill, false, false);
            if (hole.Top < h - 0.01f) Piece(hole.A, hole.B, hole.Top, h, false, false, hole.Sill <= 0.01f);
            cursor = Mathf.Max(cursor, hole.B);
            first = false;
        }
        if (x1 > cursor) Piece(cursor, x1, 0, h, first ? !joinA : true, !joinB);
        var mesh = new MeshInstance3D { Name = "Body", Mesh = shapes.Commit() };
        holder.AddChild(mesh);
        if (headed || recut?.Trim.Count > 0)
        {
            Node3D details = headed ? new MeshInstance3D { Mesh = heads.Commit() } : new Node3D();
            details.Name = WallDetails;
            holder.AddChild(details);
            if (recut != null) foreach (var part in recut.Trim)
            {
                part.Transform = holder.Transform.AffineInverse() * part.Transform;
                details.AddChild(part);
            }
        }
        return holder;
    }

    // The lane wall and its children retire together. Only mount fittings where the
    // original run still has enough solid wall, independently on each side of the door.
    public void MountFront(LaneView view, HouseholdModel model)
    {
        if (model.AdoptedStructureId is not { } lot || !view.Lane.Structures.TryGetValue(lot, out var source) ||
            source.FrontFittings.Count == 0 || Hearth.Core.Sim.Layout.StructureById(lot) is not { } plan) return;
        var outward = plan.MinZ >= 0 ? -1 : 1;
        var front = outward < 0 ? plan.MinZ : plan.MaxZ;
        foreach (var (mesh, at) in source.FrontFittings)
        {
            var half = mesh.GetAabb().Size / 2;
            var wall = model.Walls.FirstOrDefault(w => (w.Story ?? 0) == 0 && w.Id.StartsWith("kept-") &&
                w.A.Z == front && w.B.Z == front && w.A.X <= at.X - half.X && w.B.X >= at.X + half.X);
            if (wall == null || wall.Height < at.Y + half.Y ||
                GetNodeOrNull<Node3D>($"Wall_{wall.Id}") is not { } holder) continue;
            if (_wallNodes.TryGetValue(wall.Id, out var drawn)) _wallNodes[wall.Id] = ("", drawn.Node);
            var along = at.X - wall.A.X;
            if (model.Openings.Any(o => o.WallId == wall.Id &&
                o.Along < along + half.X && o.Along + o.Width > along - half.X &&
                o.Sill < at.Y + half.Y && o.Sill + o.Height > at.Y - half.Y)) continue;

            var details = holder.GetNodeOrNull<Node3D>(WallDetails);
            if (details == null)
            {
                details = new Node3D { Name = WallDetails };
                holder.AddChild(details);
            }
            var copy = (MeshInstance3D)mesh.Duplicate(0);
            details.AddChild(copy);
            copy.Position = new Vector3((float)along, at.Y, outward * ((float)wall.Thickness / 2 + half.Z));
            copy.Visible = true;
            if (copy.GetNodeOrNull<OmniLight3D>("Sconce/PorchLight") is { } light)
                view.Lights.RegisterPorch(light, lot);
        }
    }

    const string WallDetails = "WallDetails";

    /// <summary>Hide the door heads and porch fittings when their wall becomes a stub.</summary>
    public static void CutHeads(Node3D wall, bool cut)
    {
        if (wall.GetNodeOrNull<Node3D>(WallDetails) is not { } heads || heads.Visible == !cut) return;
        heads.Visible = !cut;
        heads.ProcessMode = cut ? Node.ProcessModeEnum.Disabled : Node.ProcessModeEnum.Inherit;
    }

    Node3D? PlaceOpening(Opening opening, WallSegment wall, float groundTop)
    {
        var door = opening.Kind == "door";
        var piece = JoineryMesh(Kit, opening.Kind, opening.Style, _recut.ContainsKey(wall.Id));
        if (piece == null) return null;
        var dx = wall.B.X - wall.A.X;
        var dz = wall.B.Z - wall.A.Z;
        var length = Math.Max(1e-6, Math.Sqrt(dx * dx + dz * dz));
        piece.Name = $"{(door ? "Door" : "Window")}_{opening.Id}";
        piece.Position = new Vector3((float)(wall.A.X + dx * opening.Along / length), (float)opening.Sill + StoryLift(wall.Story, groundTop), (float)(wall.A.Z + dz * opening.Along / length));
        piece.Rotation = new Vector3(0, WallYaw(wall.A, wall.B), 0);
        piece.Scale = new Vector3(
            (float)opening.Width / (door ? BuildKit.DoorWidth : BuildKit.WindowWidth),
            (float)opening.Height / (door ? BuildKit.DoorHeight : BuildKit.WindowHeight),
            (float)wall.Thickness / BuildKit.WallThickness);
        if (!door && _recut.TryGetValue(wall.Id, out var run)) FitLaneWindow(piece, opening, wall, run);
        Tag(piece, "opening", Stories.StoryOf(wall.Story), wall.Id);
        piece.SetMeta("hearth_opening_id", opening.Id);
        foreach (var mesh in BuildKit.Meshes(piece))
            if (mesh.Name.ToString().Contains("glass")) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return piece;
    }

    // ---- Furniture ---------------------------------------------------------------------------

    /// <summary>The kit file a piece is drawn from.</summary>
    public static string StemOf(string kind, string? catalog) => kind switch
    {
        "bed" => "bed",
        "food_storage" => catalog == "larder" ? "larder" : "pantry",
        "seat" => "seat",
        "table" => "table",
        "desk" => "desk",
        "counter" => "counter",
        "bench" => "bench",
        "cupboard" => "cupboard",
        "sofa" => "sofa",
        "prop" => catalog ?? "table",
        _ => "table",
    };

    static readonly Dictionary<(ulong, string), Material> Tinted = new();

    /// <summary>Lerp every surface (but glass) toward the finish colour, as tintPiece does.</summary>
    public static void TintPiece(Node3D root, string? finish)
    {
        if (finish == null || !PieceColor.TryGetValue(finish, out var hex)) return;
        var color = Color.FromHtml(hex);
        foreach (var mesh in BuildKit.Meshes(root))
        {
            if (mesh.Mesh == null || mesh.Name.ToString().Contains("glass")) continue;
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D source) continue;
                if (source.ResourceName is "Nickel" or "Paper") continue;
                var key = (source.GetInstanceId(), finish);
                if (!Tinted.TryGetValue(key, out var copy))
                {
                    var made = (BaseMaterial3D)source.Duplicate();
                    made.AlbedoColor = source.AlbedoColor.Lerp(color, 0.72f);
                    Tinted[key] = copy = made;
                }
                mesh.SetSurfaceOverrideMaterial(i, copy);
            }
        }
    }

    static readonly string[] WoodWords = { "wood", "oak", "walnut", "mahogany", "frame", "timber", "shelf", "plank", "board", "spruce", "cherry", "console", "side_", "coffee_" };
    static readonly string[] FabricWords = { "cloth", "linen", "fabric", "rug", "runner", "fringe", "cushion", "shade", "welt", "upholst", "throw", "pillow", "blanket", "duvet", "sage", "sofa_", "loveseat_" };
    static readonly string[] KeepWords = { "glass", "glow", "bulb", "brass", "metal", "nickel", "paper", "leaf", "soil", "stem", "page", "cover", "screen", "bezel", "print", "paint", "terracotta", "pot", "marble", "ceramic", "liner", "book", "dish", "bowl" };

    static bool NameHas(string name, string[] words)
    {
        var lower = name.ToLowerInvariant();
        foreach (var word in words) if (lower.Contains(word)) return true;
        return false;
    }

    /// <summary>
    /// A Sculta prop in a swatch: only the surfaces the swatch is about change (a wood tone the wood, a
    /// fabric the cloth and shades, a paint the painted wood), so brass, glass, leaves and pages stay as
    /// authored. A prop with no surface of that sort takes it on everything but those.
    /// </summary>
    public static void TintProp(Node3D root, string? finish)
    {
        if (Swatches.Of(finish) is not { } swatch) return;
        var color = Color.FromHtml(swatch.Hex);
        var words = swatch.Group == Swatches.FABRIC ? FabricWords : WoodWords;
        var meshes = BuildKit.Meshes(root).Where((m) => m.Mesh != null).ToList();
        string Name(Material? m) => m?.ResourceName ?? "";
        var any = meshes.Any((m) => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Any((i) => NameHas(Name(m.Mesh.SurfaceGetMaterial(i)), words)));
        var strength = swatch.Group == Swatches.PAINT ? 0.88f : 0.78f;
        foreach (var mesh in meshes)
        {
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D source) continue;
                var name = Name(source);
                var hit = any ? NameHas(name, words) : !NameHas(name, KeepWords);
                if (!hit) continue;
                var key = (source.GetInstanceId(), "prop:" + swatch.Id);
                if (!Tinted.TryGetValue(key, out var copy))
                {
                    var made = (BaseMaterial3D)source.Duplicate();
                    made.AlbedoColor = source.AlbedoColor.Lerp(color, strength);
                    Tinted[key] = copy = made;
                }
                mesh.SetSurfaceOverrideMaterial(i, copy);
            }
        }
    }

    /// <summary>
    /// Where a piece's node stands (its origin, in the house's frame): on the finished floor of its story,
    /// a hood over its range, a picture hung at eye height against the back of its footprint (the wall).
    /// </summary>
    public static Vector3 RestOf(Node3D node, string kind, string? catalog, double depth, double yaw, double x, double z, int story, HouseholdModel model, IReadOnlyList<FieldTerrain>? lawn = null, Stand? stand = null)
    {
        if (catalog == "hood") return new Vector3((float)x, StoryLift(story, (float)Stories.GroundWallTop(model)) + 1.84f, (float)z);
        var floor = stand is { } feet ? (float)(feet.Rise - (model.Foundation?.Height ?? 0)) : FloorAt(model, story, new Vec2(x, z), lawn);
        var box = LocalBox(node);
        if (kind == "prop" && Catalog.EntryOf(kind, catalog)?.Mount == "wall")
        {
            // The lane's deepest sill projects 15 cm beyond the plaster.
            // Leave the folded cloth in front of it within the wall footprint.
            var gap = catalog == "home/curtains" ? .16f : .02f;
            var back = -(float)depth / 2 + gap - box.Position.Z;
            var y = floor + (float)(Catalog.EntryOf(kind, catalog)?.Hang ?? 1.5) - box.GetCenter().Y;
            return new Vector3((float)x + Mathf.Sin((float)yaw) * back, y, (float)z + Mathf.Cos((float)yaw) * back);
        }
        // A rug lies a hair above the boards (and above any rug the lane was dressed with) so it never flickers.
        var mount = kind == "prop" ? Catalog.EntryOf(kind, catalog)?.Mount : null;
        if (mount == "ceiling") return new Vector3((float)x, floor + (float)Stories.GroundWallTop(model) - box.End.Y - 0.08f, (float)z);
        var lift = mount == "flat" ? 0.012f : mount == "top" ? (float)Catalog.TopUnder(model, new Vec2(x, z), story) : 0f;
        return new Vector3((float)x, floor - box.Position.Y + lift, (float)z);
    }

    /// <summary>
    /// The height of what is underfoot at a point of a story, in the house's frame: the story's finished floor, or out in
    /// the yard (the ground story, outside every room and floor) the lot, a foundation below the house.
    /// </summary>
    public static float FloorAt(HouseholdModel model, int story, Vec2 at, IReadOnlyList<FieldTerrain>? lawn = null) =>
        story == 0 && !Stories.OnWalkableFloor(model, 0, at)
            ? YardHeight(model, at, lawn)
            : (float)Stories.StorySurfaceY(model, story);

    /// <summary>The box of every mesh under <paramref name="root"/>, in root's own frame (root's transform left out).</summary>
    public static Aabb LocalBox(Node3D root)
    {
        Aabb? box = null;
        foreach (var mesh in BuildKit.Meshes(root))
        {
            if (mesh.Mesh == null || !mesh.Visible) continue;
            var at = Transform3D.Identity;
            for (Node? n = mesh; n != null && n != root; n = n.GetParent())
                if (n is Node3D n3) at = n3.Transform * at;
            var b = at * mesh.Mesh.GetAabb();
            box = box is { } have ? have.Merge(b) : b;
        }
        return box ?? new Aabb();
    }

    Node3D? PlaceFurniture(HouseholdModel model, FurniturePiece piece, float groundTop)
    {
        // The house's own pieces are the lane's drawing, moved (BuiltinDrawing), but for those the lane has no mesh for.
        var draw = Builtins.ById(piece.Builtin)?.Kit;
        if (piece.Builtin != null && draw == null) return null;
        var stem = draw?.Stem ?? StemOf(piece.Kind, piece.Catalog);
        var custom = draw != null || piece.Kind == "prop" && piece.Catalog != null && Kit.Has(piece.Catalog);
        var node = draw != null ? LaneFixtures.Make(draw) : Kit.Make(stem) ?? Kit.Make("table");
        if (node == null) return null;
        node.Name = $"Piece_{piece.Id}";
        var story = Stories.StoryOf(piece.Story);
        node.Rotation = new Vector3(0, (float)piece.Rotation, 0);
        Tag(node, "piece", story, piece.Id);
        node.SetMeta("hearth_use", Builtins.SimId(piece, model));
        if (!custom) TintPiece(node, piece.Finish);
        else TintProp(node, piece.Finish);
        PlacedModel.Attach(draw == null ? node : node.GetChild<Node3D>(0), stem, Builtins.SimId(piece, model), piece.Finish, custom);
        if (piece.Kind == "food_storage")
        {
            var stored = model.Storage.TryGetValue(piece.Id, out var bin) ? bin.Items.Sum((item) => item.Portions) : 0;
            foreach (var food in BuildKit.Walk(node).OfType<Node3D>().Where((n) => n.Name.ToString().StartsWith("Food_")).ToList()) food.Visible = stored > 0;
        }
        if (draw == null && !HomeCopies.Has(stem) && piece.Kind != "food_storage")
            HomeCopies.AddIfComplex(node, stem, piece.Finish);
        if (piece.Join != null)
        {
            var plank = new MeshInstance3D
            {
                Name = $"Join_{piece.Join}",
                Mesh = new BoxMesh { Size = new Vector3((float)piece.Footprint.Width + 0.06f, 0.045f, 0.1f) },
                MaterialOverride = Plain("join:" + (piece.Finish == "cloth" ? "cloth" : "oak"), Color.FromHtml(piece.Finish == "cloth" ? "#6e8f86" : "#c4a574"), 0.7f),
                Position = new Vector3(0, 0.74f, (float)piece.Footprint.Depth / 2),
            };
            node.AddChild(plank);
        }
        // settle.ts: drop or lift until the lowest point sits on the finished floor. The hood hangs over a
        // range (its origin is the canopy's underside) and a picture on the wall: those keep their height.
        if (piece.Catalog == "hood" || Catalog.MountOf(piece) == "wall") node.SetMeta("hearth_mount", "wall");
        StandUp(node, model, piece, (int)story);
        return node;
    }

    /// <summary>The adopted Ash House's loft den (a sofa and a bookcase), in a shell that has not taken them in as its own pieces.</summary>
    void PlaceLoftDen(HouseholdModel model)
    {
        foreach (var piece in AshLoft.ASH_LOFT_PIECES)
        {
            if (Builtins.Governed(model, piece.Id) || Builtins.ById(piece.Id)?.Kit is not { } draw || LaneFixtures.Make(draw) is not { } node) continue;
            PlacedModel.Attach(node.GetChild<Node3D>(0), draw.Stem, piece.Id);
            node.Name = $"Loft_{piece.Id}";
            var box = LocalBox(node);
            node.Position = new Vector3((float)piece.X, (float)Stories.FinishedFloorY(1, AshLoft.ASH_WALL_TOP) - box.Position.Y, (float)piece.Z);
            Tag(node, "fixture", 1, piece.Id);
            node.SetMeta("hearth_label", piece.Label);
            AddChild(node);
        }
        if (model.Stairs.FirstOrDefault((stair) => stair.Id == AshLoft.ASH_STAIR.Id) is { } flight && LandingRail(model, flight) is { } rail) AddChild(rail);
    }

    // ---- Stairs ------------------------------------------------------------------------------

    static readonly Dictionary<string, ArrayMesh?> Rails = new();

    /// <summary>
    /// The rail round an open stair hole on the floor above: along its low end and its sides, but not where the flight
    /// comes up, nor along a wall. One mesh of the kit's rail bays and newels (<c>home/stair-rail</c>, <c>home/stair-post</c>).
    /// </summary>
    Node3D? LandingRail(HouseholdModel model, StairRun stair)
    {
        var story = Stories.DestinationStory(stair);
        var hole = Stories.StairOpening(stair, 0.07);
        bool Walled(Vec2 a, Vec2 b)
        {
            var mid = Geom.Lerp(a, b, 0.5);
            return model.Walls.Any((wall) => Stories.StoryOf(wall.Story) == story && Geom.DistToSegment(wall.A, wall.B, mid) < 0.45);
        }
        // (The flight climbs along its own x: the side at its far end is where people step off.)
        var sides = new[] { (hole[0], hole[1]), (hole[2], hole[3]), (hole[3], hole[0]) }.Where((side) => !Walled(side.Item1, side.Item2)).ToList();
        if (sides.Count == 0) return null;
        var key = string.Join(";", sides.Select((s) => $"{s.Item1.X:0.00},{s.Item1.Z:0.00},{s.Item2.X:0.00},{s.Item2.Z:0.00}"));
        if (!Rails.TryGetValue(key, out var mesh))
        {
            var parts = new Dictionary<string, (HomeCopies.Gathered Part, Material Material)>();
            void Put(string stem, Transform3D at)
            {
                if (Kit.Make(stem) is not { } from) return;
                foreach (var m in BuildKit.Meshes(from).Where((m) => m.Mesh != null))
                    for (var i = 0; i < m.Mesh.GetSurfaceCount(); i++)
                    {
                        if (m.Mesh.SurfaceGetMaterial(i) is not { } material) continue;
                        if (!parts.TryGetValue(material.ResourceName, out var into)) parts[material.ResourceName] = into = (new HomeCopies.Gathered(), material);
                        into.Part.Add(m.Mesh.SurfaceGetArrays(i), at * HomeCopies.Under(m, from), Colors.White);
                    }
                from.Free();
            }
            var posts = new HashSet<(long, long)>();
            foreach (var (a, b) in sides)
            {
                var length = Geom.Dist(a, b);
                var bays = Math.Max(1, (int)Math.Round(length));
                var turn = new Basis(Vector3.Up, WallYaw(a, b));
                for (var i = 0; i < bays; i++)
                {
                    var at = Geom.Lerp(a, b, (i + 0.5) / bays);
                    Put("home/stair-rail", new Transform3D(turn * Basis.FromScale(new Vector3((float)(length / bays), 1, 1)), new Vector3((float)at.X, 0, (float)at.Z)));
                }
                foreach (var end in new[] { a, b })
                    if (posts.Add((Key(end.X), Key(end.Z)))) Put("home/stair-post", new Transform3D(Basis.Identity, new Vector3((float)end.X, 0, (float)end.Z)));
            }
            Rails[key] = mesh = parts.Count > 0 ? HomeCopies.Lighter(parts.Values.ToList()) : null;
        }
        if (mesh == null) return null;
        // (Seen from the lane it is behind walls and under a roof.)
        var node = new Node3D { Name = $"Rail_{stair.Id}", Position = new Vector3(0, (float)Stories.StorySurfaceY(model, (int)story), 0) };
        node.AddChild(new MeshInstance3D { Name = "Rail", Mesh = mesh, VisibilityRangeEnd = 24, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        Tag(node, "fixture", story, "ash-landing-rail");
        return node;
    }

    static Material Tread => Plain("tread", Color.FromHtml("#c4a574"), 0.72f);
    static Material Riser => Plain("riser", Color.FromHtml("#8d6848"), 0.82f);

    /// <summary>Solid steps from the lower finished floor; the last tread is flush with the upper one.</summary>
    public static Node3D StairMesh(StairRun stair, float lowerY, float upperY, (bool Plus, bool Minus)? sides = null)
    {
        var group = new Node3D { Name = $"Stair_{stair.Id}" };
        group.Position = new Vector3((float)stair.Position.X, lowerY, (float)stair.Position.Z);
        group.Rotation = new Vector3(0, (float)stair.Rotation, 0);
        Tag(group, "stair", Stories.StoryOf(stair.Story), stair.Id);
        var steps = Math.Max(1, (int)stair.Steps);
        var rise = Mathf.Max(0.05f, upperY - lowerY);
        var depth = (float)stair.Run / steps;
        var riser = rise / steps;
        var width = Mathf.Max(0.4f, (float)stair.Width - 0.02f);
        var shapes = new Shapes();
        for (var i = 0; i < steps; i++)
        {
            var top = (i + 1) * riser;
            var x = -(float)stair.Run / 2 + depth * i;
            shapes.Box(new Vector3(x + 0.006f, 0, -(width - 0.04f) / 2), new Vector3(x + depth - 0.006f, top - 0.04f, (width - 0.04f) / 2), (_) => Riser);
            StepDetail(shapes, x - .004f, top, depth + .008f, width, riser);
        }
        if (steps >= 3 && stair.Run >= 1 && rise > 1)
        {
            var (plus, minus) = sides ?? (true, true);
            if (plus) StairJoinery(shapes, steps, depth, riser, width, 1, true);
            if (minus) StairJoinery(shapes, steps, depth, riser, width, -1, !plus);
        }
        group.AddChild(new MeshInstance3D { Name = "Steps", Mesh = shapes.Commit() });
        return group;
    }

    Node3D PlaceStair(HouseholdModel model, StairRun stair)
    {
        var from = Stories.StoryOf(stair.Story);
        var to = Stories.DestinationStory(stair);
        var lowerY = (float)Stories.StorySurfaceY(model, Math.Min(from, to));
        var upperY = (float)Stories.StorySurfaceY(model, Math.Max(from, to));
        if (stair.Form == "return" && Kit.Make("stair-return") is { } kit)
        {
            kit.Name = $"Stair_{stair.Id}";
            kit.Position = new Vector3((float)stair.Position.X, lowerY, (float)stair.Position.Z);
            kit.Rotation = new Vector3(0, (float)stair.Rotation, 0);
            kit.Scale = new Vector3((float)stair.Run / BuildKit.ReturnRun, (upperY - lowerY) / BuildKit.ReturnRise, (float)stair.Width / BuildKit.ReturnWidth);
            Tag(kit, "stair", from, stair.Id);
            return kit;
        }
        return StairMesh(stair, lowerY, upperY, OpenSides(model, stair));
    }

    // ---- Roofs -------------------------------------------------------------------------------

    static readonly Dictionary<string, (string Stem, string Material)> RoofMaterial = new()
    {
        ["shingle"] = ("roof", "Shingle"),
        ["shingle-dark"] = ("roof", "ShingleDark"),
        ["slate"] = ("roof", "Slate"),
        ["slate-dark"] = ("roof", "SlateDark"),
        ["tile"] = ("floor-tile", "Tile"),
        ["grout"] = ("floor-tile", "Grout"),
    };

    /// <summary>
    /// A roof laid by hand stays in the house when a story is built over it. Where that story's rooms cover all of it, it would
    /// stand in them from wall to wall: it is not drawn until they are gone.
    /// </summary>
    static bool UnderRooms(RoofSpan roof, Dictionary<double, List<Room>> rooms)
    {
        var above = rooms.Where(one => one.Key > Stories.StoryOf(roof.Story)).SelectMany(one => one.Value).ToList();
        double dx = roof.B.X - roof.A.X, dz = roof.B.Z - roof.A.Z, length = Math.Sqrt(dx * dx + dz * dz);
        if (above.Count == 0 || length < 0.01) return false;
        // (A hand inside the edges: a roof over the same walls ends where the rooms do.)
        for (var i = 0; i <= 8; i++)
            for (var j = 0; j <= 8; j++)
            {
                double along = 0.05 + 0.9 * i / 8, across = (0.05 + 0.9 * j / 8 - 0.5) * roof.Depth / length;
                var at = new Vec2(roof.A.X + dx * along - dz * across, roof.A.Z + dz * along + dx * across);
                if (!above.Any(room => Geom.PointInPolygon(at, room.Polygon))) return false;
            }
        return true;
    }

    /// <summary>Sides of a roof, in its own frame: the two ends of its ridge, and across it.</summary>
    [Flags] public enum RoofSides { None = 0, Start = 1, End = 2, Left = 4, Right = 8 }

    /// <summary>
    /// A roof beside a higher story ends in its wall: the eaves would hang into the room behind it. Where two roofs share a room
    /// (round the corner of a smaller story) each ends in the seam between them. Such a side has no board or gutter (<paramref name="joins"/>).
    /// </summary>
    static RoofSpan Against(RoofSpan roof, Dictionary<double, List<Room>> rooms, out RoofSides joins)
    {
        joins = RoofSides.None;
        var above = rooms.Where(one => one.Key > Stories.StoryOf(roof.Story)).SelectMany(one => one.Value).ToList();
        double dx = roof.B.X - roof.A.X, dz = roof.B.Z - roof.A.Z, length = Math.Sqrt(dx * dx + dz * dz), half = roof.Depth / 2;
        if (above.Count == 0 || length < 1) return roof;
        (dx, dz) = (dx / length, dz / length);
        // (In metres along the ridge and across it, from the middle.)
        var middle = new Vec2((roof.A.X + roof.B.X) / 2, (roof.A.Z + roof.B.Z) / 2);
        Vec2 At(double along, double across) => new(middle.X + dx * along - dz * across, middle.Z + dz * along + dx * across);
        const double Out = 0.25, Back = Clear + Over;
        var own = rooms.GetValueOrDefault(Stories.StoryOf(roof.Story)) ?? new();
        // How far this side draws back. `edge` is a point along it (from -1/2 to 1/2), so far out.
        double Side(Func<double, double, Vec2> edge, RoofSides side, ref RoofSides joined)
        {
            var spots = Enumerable.Range(0, 9).Select(i => 0.9 * (i / 8.0 - 0.5)).ToList();
            if (!spots.Any(at => above.Any(room => Geom.PointInPolygon(edge(at, Out), room.Polygon)) || own.Any(room => Geom.PointInPolygon(edge(at, Out), room.Polygon) && Geom.PointInPolygon(edge(at, -Out), room.Polygon)))) return 0;
            joined |= side;
            return Back;
        }
        var start = -length / 2 + Side((at, past) => At(-length / 2 - past, at * roof.Depth), RoofSides.Start, ref joins);
        var end = length / 2 - Side((at, past) => At(length / 2 + past, at * roof.Depth), RoofSides.End, ref joins);
        var left = -half + Side((at, past) => At(at * length, -half - past), RoofSides.Left, ref joins);
        var right = half - Side((at, past) => At(at * length, half + past), RoofSides.Right, ref joins);
        if (end - start < 0.5 || right - left < 0.5) return roof;
        return roof with { A = At(start, (left + right) / 2), B = At(end, (left + right) / 2), Depth = right - left };
    }

    Node3D PlaceRoof(RoofSpan roof, float groundTop, RoofSides joins)
    {
        var dx = (float)(roof.B.X - roof.A.X);
        var dz = (float)(roof.B.Z - roof.A.Z);
        var length = Mathf.Max(0.01f, Mathf.Sqrt(dx * dx + dz * dz));
        var hip = roof.Form == "hip";
        var shed = roof.Form == "shed";
        var slate = roof.Form is null or "gable" && roof.Covering == "slate" && roof.Color == "slate-dark";
        var node = new Node3D();
        node.Name = $"Roof_{roof.Id}";
        // (The model puts the ground story's eaves at 2.4 m; the lane's own houses have walls of 2.7 m, which came up through the roof.)
        var eave = Stories.StoryOf(roof.Story) > 0 ? (float)roof.Eave : Mathf.Max((float)roof.Eave, groundTop);
        node.Position = new Vector3((float)roof.A.X, eave, (float)roof.A.Z);
        node.Rotation = new Vector3(0, Mathf.Atan2(-dz, dx), 0);
        var rise = roof.Form == "flat" ? Mathf.Min((float)roof.Rise, 0.22f) : (float)roof.Rise;
        // (Over a seam the eaves are in the room: lifted to the walls' top there.)
        if ((joins & (RoofSides.Left | RoofSides.Right)) != 0 || hip && joins != 0)
            node.Position += Vector3.Up * (rise * Over / (Mathf.Min((float)roof.Depth, hip ? length : float.MaxValue) / 2 + Clear));
        node.Scale = new Vector3(length / BuildKit.RoofLength, Mathf.Max(0.05f, rise) / BuildKit.RoofRise, (float)roof.Depth / BuildKit.RoofDepth);
        Tag(node, "roof", Stories.StoryOf(roof.Story), roof.Id);
        if (hip) HipRoof(node, length, (float)roof.Depth, rise, TileColor(Kit, roof.Color ?? roof.Covering), joins);
        else if (shed) ShedRoof(node, length, (float)roof.Depth, rise, TileColor(Kit, roof.Color ?? roof.Covering), Siding(roof), joins);
        else if (slate) SlateGable(node, length, (float)roof.Depth, rise);
        else GableRoof(node, length, (float)roof.Depth, rise, TileColor(Kit, roof.Color ?? roof.Covering), Siding(roof), joins);
        var parent = new Vector3(length / BuildKit.RoofLength, Mathf.Max(0.05f, rise) / BuildKit.RoofRise, (float)roof.Depth / BuildKit.RoofDepth);
        if (roof.Dormer == true) node.AddChild(Ornament("dormer", roof, length, parent, "#efe6d8"));
        if (roof.Chimney == true) node.AddChild(Ornament("chimney", roof, length, parent, "#6e5a52"));
        return node;
    }

    // Lay slates in metres, so neither the courses nor the bargeboards stretch with the ridge.
    static void SlateGable(Node3D roof, float length, float depth, float rise)
    {
        var shapes = new Shapes();
        var trim = Plain("barge", Color.FromHtml("#765344"));
        var gable = Plain("gable", Color.FromHtml("#efddb7"));
        var bed = Plain("felt", Color.FromHtml("#344353"));
        var stones = new[] { "#54657a", "#48596a", "#516075", "#586979", "#505d6b" }
            .Select(color => shapes.On(Plain(color, Color.FromHtml(color)))).ToArray();
        // Depth is measured between the wall centres. Clear both wall caps at the eaves.
        var half = depth / 2 + .15f;
        var run = half + .16f;
        const float left = -.23f;
        var right = length - left;
        foreach (int sign in new[] { -1, 1 })
        {
            var x = sign == -1 ? -.09f : length + .09f;
            Shapes.Tri(shapes.On(gable), new(x, -.04f, -half), new(x, rise, 0), new(x, -.04f, half),
                Vector3.Right * sign, Vector2.Zero, Vector2.Up, Vector2.Right);
            var normal = new Vector3(0, half, sign * rise).Normalized();
            Vector3 At(float u, float v) => new(u, rise * (1 - v / half), sign * v);
            Shapes.Quad(shapes.On(bed), At(left, 0), At(right, 0), At(right, run), At(left, run), normal);
            var rows = Mathf.CeilToInt(run / .32f);
            for (int row = 0; row < rows; row++)
            {
                var top = run * row / rows;
                var end = run * (row + 1) / rows - .008f;
                for (int j = 0; ; j++)
                {
                    var start = left + j * .44f - row % 2 * .22f;
                    if (start >= right) break;
                    var a = Mathf.Max(start, left);
                    var b = Mathf.Min(start + .432f, right);
                    if (b <= a) continue;
                    var lift = normal * .023f;
                    Shapes.Quad(stones[(row * 3 + j * 7 + j * row) % stones.Length], At(a, top), At(b, top),
                        At(b, end) + lift, At(a, end) + lift, normal);
                }
            }
            var eave = At(0, run);
            shapes.Box(new(left, eave.Y - .095f, eave.Z - .034f), new(right, eave.Y, eave.Z + .034f), _ => trim);
            foreach (float edge in new[] { left, right })
                Shapes.Quad(shapes.On(trim), At(edge, 0), At(edge, run), At(edge, run) + Vector3.Down * .1f,
                    At(edge, 0) + Vector3.Down * .1f, edge == left ? Vector3.Left : Vector3.Right);
        }
        shapes.Box(new(left, rise - .045f, -.107f), new(right, rise + .061f, .107f), _ => bed);
        roof.AddChild(new MeshInstance3D { Mesh = shapes.Commit(), Scale = Vector3.One / roof.Scale });
    }

    /// <summary>
    /// All that a roof is drawn from. (Where it ends depends on the rooms of its own and of higher stories, the gable on the siding
    /// below: <paramref name="lies"/> and <paramref name="joins"/> are what <see cref="Against"/> makes of it.)
    /// </summary>
    string RoofKey(RoofSpan r, RoofSpan lies, RoofSides joins, float groundTop) =>
        $"{lies.A.X:0.###},{lies.A.Z:0.###}-{lies.B.X:0.###},{lies.B.Z:0.###}|{lies.Depth:0.###}|{r.Rise:0.###}|{r.Eave:0.###}|{r.Form}|{r.Covering}|{r.Color}|{r.Story ?? 0}|{r.Chimney}|{r.Dormer}|{joins}|{groundTop:0.###}|{SidingOf(r)}";

    /// <summary>What the walls under a roof wear outside.</summary>
    Material Siding(RoofSpan roof) =>
        Skin(SidingOf(roof));

    string SidingOf(RoofSpan roof) =>
        _drawn?.Walls.FirstOrDefault(wall => wall.Exterior != null && Stories.StoryOf(wall.Story) == Stories.StoryOf(roof.Story))?.Exterior ?? "clapboard";

    /// <summary>The colour of a roof's tiles, from the name of its covering or of the colour chosen for it.</summary>
    public static Color TileColor(BuildKit kit, string name) =>
        name == "slate-dark" ? Color.FromHtml("#566174")
        : RoofMaterial.TryGetValue(name, out var source) && kit.MaterialNamed(source.Stem, source.Material) is BaseMaterial3D paint ? paint.AlbedoColor
        : Color.FromHtml("#9a6a52");

    /// <summary>
    /// Four slopes that meet in a ridge (in a point over a square plan), tiled in metres. The kit's piece for it is no hip roof but a
    /// slab with two blocks on it, saved standing on edge.
    /// </summary>
    public static void HipRoof(Node3D roof, float length, float depth, float rise, Color color, RoofSides joins = RoofSides.None)
    {
        var (shapes, near) = (new Shapes(), new Shapes());
        // As the gable: past both wall caps, and a little further for the eaves.
        float half = depth / 2 + Clear, ends = Mathf.Min(half, length / 2 + Clear), west = ends - Clear, east = length - west;
        // The way down from the ridge, 0 there and 1 over the walls. Each slope reaches to where its neighbours begin.
        var foot = 1 + Over / Mathf.Min(half, ends);
        Vector3 Corner(int x, int z, float down) => new((x < 0 ? west : east) + x * ends * down, rise * (1 - down), z * half * down);
        foreach (var z in new[] { -1, 1 }) Slope(shapes, near, color, Corner(-1, z, 0), Corner(1, z, 0), Corner(-1, z, foot), Corner(1, z, foot), true, joins.HasFlag(z < 0 ? RoofSides.Left : RoofSides.Right));
        foreach (var x in new[] { -1, 1 }) Slope(shapes, near, color, Corner(x, -1, 0), Corner(x, 1, 0), Corner(x, -1, foot), Corner(x, 1, foot), true, joins.HasFlag(x < 0 ? RoofSides.Start : RoofSides.End));
        Ridge(shapes, color, west - .05f, east + .05f, rise);
        Lay(roof, "Hip", shapes, near);
    }

    /// <summary>
    /// One slope over the whole depth, high along one long wall, with that side and both ends closed up to it. (The kit's piece is one
    /// half of a gable: it left the other half of the house open to the sky.)
    /// </summary>
    public static void ShedRoof(Node3D roof, float length, float depth, float rise, Color color, Material siding, RoofSides joins = RoofSides.None)
    {
        var (shapes, near) = (new Shapes(), new Shapes());
        float half = depth / 2 + Clear, fall = rise / (half * 2), low = half + Over, high = -half - Over;
        float Y(float z) => fall * (half - z);
        float west = -Clear - Over / 2, east = length - west;
        Slope(shapes, near, color, new(west, Y(high), high), new(east, Y(high), high), new(west, Y(low), low), new(east, Y(low), low), false, joins.HasFlag(RoofSides.Right));
        var trim = Painted(shapes, Barge);
        foreach (var (x, side, sort) in new[] { (west, Vector3.Left, RoofSides.Start), (east, Vector3.Right, RoofSides.End) })
            if (!joins.HasFlag(sort)) Shapes.Quad(trim, new(x, Y(high) + .03f, high), new(x, Y(low) + .03f, low), new(x, Y(low) - .1f, low), new(x, Y(high) - .1f, high), side);
        Shapes.Quad(trim, new(west, Y(high) + .03f, high), new(east, Y(high) + .03f, high), new(east, Y(high) - .1f, high), new(west, Y(high) - .1f, high), Vector3.Forward);
        float back = -depth / 2 - Face, front = depth / 2 + Face;
        foreach (var end in new[] { -1, 1 })
            Ends(shapes, siding, length, end, new(0, -.04f, back), new(0, Y(back) - Under, back), new(0, Mathf.Max(-.03f, Y(front) - Under), front), new(0, -.04f, front));
        foreach (var (z, side, skin) in new[] { (back, Vector3.Forward, siding), (back + Face * 2, Vector3.Back, Inside(null)) })
            Shapes.Quad(shapes.On(skin), new(-Face, -.04f, z), new(length + Face, -.04f, z), new(length + Face, Y(z) - Under, z), new(-Face, Y(z) - Under, z), side);
        Lay(roof, "Shed", shapes, near);
    }

    /// <summary>
    /// Two slopes and their closed ends (a flat roof is a very low one). The kit's piece is one metre of roof: stretched over a house its
    /// boards were half a metre wide and its rafter feet lumps under the eaves, reaching into the room, and it has no ends.
    /// </summary>
    public static void GableRoof(Node3D roof, float length, float depth, float rise, Color color, Material siding, RoofSides joins = RoofSides.None)
    {
        var (shapes, near) = (new Shapes(), new Shapes());
        float half = depth / 2 + Clear, low = half + Over, west = -Clear - Over / 2, east = length - west;
        float Y(float z) => rise * (1 - Mathf.Abs(z) / half);
        foreach (var z in new[] { -low, low })
        {
            Slope(shapes, near, color, new(west, rise, 0), new(east, rise, 0), new(west, Y(z), z), new(east, Y(z), z), false, joins.HasFlag(z < 0 ? RoofSides.Left : RoofSides.Right));
            foreach (var (x, side, sort) in new[] { (west, Vector3.Left, RoofSides.Start), (east, Vector3.Right, RoofSides.End) })
                if (!joins.HasFlag(sort)) Shapes.Quad(Painted(shapes, Barge), new(x, rise + .03f, 0), new(x, Y(z) + .03f, z), new(x, Y(z) - .1f, z), new(x, rise - .1f, 0), side);
        }
        var front = depth / 2 + Face;
        foreach (var end in new[] { -1, 1 })
            Ends(shapes, siding, length, end, new(0, -.04f, -front), new(0, Y(front) - Under, -front), new(0, rise - Under, 0), new(0, Y(front) - Under, front), new(0, -.04f, front));
        Ridge(shapes, color, west, east, rise);
        Lay(roof, "Gable", shapes, near);
    }

    /// <summary>The wall between the top of an end wall and the roof over it, seen from outside and from the room.</summary>
    static void Ends(Shapes shapes, Material siding, float length, int end, params Vector3[] edge)
    {
        foreach (var (x, side, skin) in new[] { (Face, 1, siding), (-Face, -1, Inside(null)) })
        {
            var at = new Vector3(end < 0 ? -x : length + x, 0, 0);
            Vector2 Uv(Vector3 p) => new(p.Z, p.Y);
            for (var i = 1; i + 1 < edge.Length; i++)
                Shapes.Tri(shapes.On(skin), at + edge[0], at + edge[i], at + edge[i + 1], Vector3.Right * (end * side), Uv(edge[0]), Uv(edge[i]), Uv(edge[i + 1]));
        }
    }

    // Past the wall caps, the eaves beyond that, the faces of a wall, and a finger under the boards.
    /// <summary>A roof as drawn from afar, and over it the near one's tiles with their edges and gaps, gone past a dozen metres.</summary>
    static void Lay(Node3D roof, string name, Shapes shapes, Shapes near)
    {
        roof.AddChild(new MeshInstance3D { Name = name, Mesh = shapes.Commit(), Scale = Vector3.One / roof.Scale });
        roof.AddChild(new MeshInstance3D
        {
            Name = name + "_tiles", Mesh = near.Commit(), Scale = Vector3.One / roof.Scale, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityRangeEnd = 12, VisibilityRangeEndMargin = 4, VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
        });
    }

    const float Clear = .15f, Over = .16f, Face = .105f, Under = .02f;
    static readonly Color Barge = Color.FromHtml("#765344"), Metal = Color.FromHtml("#8b9096");

    /// <summary>The one surface all painted parts of a roof share (one draw call, however many colours), set to paint in this colour.</summary>
    static SurfaceTool Painted(Shapes shapes, Color color)
    {
        if (!Made.TryGetValue("roof-paint", out var paint))
            Made["roof-paint"] = paint = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.88f };
        var surface = shapes.On(paint);
        surface.SetColor(color);
        return surface;
    }

    static void Ridge(Shapes shapes, Color color, float west, float east, float rise)
    {
        Painted(shapes, color.Darkened(.18f));
        shapes.Box(new(west, rise - .05f, -.1f), new(east, rise + .055f, .1f), _ => Made["roof-paint"]);
    }

    /// <summary>A gutter of a hand's width along an eave. Round a hip its ends go on by its own depth, so that two meet in the corner.</summary>
    static void Gutter(Shapes shapes, Vector3 from, Vector3 to, Vector3 outward, bool corners)
    {
        var along = (to - from).Normalized();
        Vector3 At(bool end, float away, float up) => (end ? to : from) + outward * away + Vector3.Up * up + (corners ? along * (end ? away : -away) : Vector3.Zero);
        void Strip(float a0, float u0, float a1, float u1, Vector3 normal) =>
            Shapes.Quad(Painted(shapes, Metal), At(false, a0, u0), At(true, a0, u0), At(true, a1, u1), At(false, a1, u1), normal);
        Strip(.005f, -.11f, .075f, -.11f, Vector3.Down);
        Strip(.075f, -.11f, .11f, -.03f, (outward + Vector3.Down * .4f).Normalized());
        Strip(.11f, -.03f, .095f, -.03f, Vector3.Up);
        Strip(.095f, -.03f, .07f, -.085f, (Vector3.Up * .4f - outward).Normalized());
        Strip(.07f, -.085f, .005f, -.085f, Vector3.Up);
        if (corners) return;
        foreach (var end in new[] { false, true })
            Shapes.Quad(Painted(shapes, Metal), At(end, .005f, -.11f), At(end, .075f, -.11f), At(end, .11f, -.03f), At(end, .005f, -.03f), end ? along : -along);
    }

    /// <summary>A slope from its top edge a0-b0 to its eave a1-b1, tiled in rows along the eave, with a board and a gutter under that.</summary>
    static void Slope(Shapes shapes, Shapes near, Color color, Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, bool hips, bool seam)
    {
        var bed = Painted(near, color.Darkened(.45f));
        var tiles = new[] { 0f, .05f, -.04f, .09f, -.07f }.Select(by => by < 0 ? color.Lightened(-by) : color.Darkened(by)).ToArray();
        var along = (b1 - a1).Normalized();
        var fall = (a1 - a0) - along * (a1 - a0).Dot(along);
        var normal = along.Cross(fall).Normalized();
        if (normal.Y < 0) normal = -normal;
        Shapes.Tri(bed, a0, b1, a1, normal, Vector2.Zero, Vector2.One, Vector2.Down);
        if (a0.DistanceTo(b0) > .001f) Shapes.Tri(bed, a0, b0, b1, normal, Vector2.Zero, Vector2.Right, Vector2.One);
        var run = fall.Length();
        fall /= run;
        float width = a1.DistanceTo(b1), from = (a0 - a1).Dot(along), to = (b0 - a1).Dot(along);
        Vector3 At(float u, float v) => a0 + fall * v + along * (u - from);
        (float Left, float Right) Edge(float v) => (Mathf.Lerp(from, 0, v / run), Mathf.Lerp(to, width, v / run));
        var rows = Mathf.CeilToInt(run / .32f);
        void Course(Shapes on, int row, float gap, float above, float below)
        {
            float top = run * row / rows, end = run * (row + 1) / rows - gap;
            var (upper, lower) = (Edge(top), Edge(end));
            for (var j = 0; ; j++)
            {
                var start = j * .44f - row % 2 * .22f;
                if (start >= width) break;
                float l0 = Mathf.Clamp(start, upper.Left, upper.Right), r0 = Mathf.Clamp(start + .44f - gap, upper.Left, upper.Right);
                float l1 = Mathf.Clamp(start, lower.Left, lower.Right), r1 = Mathf.Clamp(start + .44f - gap, lower.Left, lower.Right);
                if (Mathf.Max(r0 - l0, r1 - l1) < .004f) continue;
                Vector3 a = At(l0, top) + normal * above, b = At(r0, top) + normal * above, c = At(r1, end) + normal * below, d = At(l1, end) + normal * below;
                var tile = Painted(on, tiles[(row * 3 + j * 7 + j * row) % tiles.Length]);
                if (r1 - l1 > .001f) Shapes.Tri(tile, a, c, d, normal, Vector2.Zero, Vector2.One, Vector2.Down);
                if (r0 - l0 > .001f) Shapes.Tri(tile, a, b, c, normal, Vector2.Zero, Vector2.Right, Vector2.One);
            }
        }
        for (var row = 0; row < rows; row++)
        {
            Course(near, row, .008f, .006f, .029f);
            // (The same tiles with no gaps, under these: a gap thinner than a pixel crawls.)
            Course(shapes, row, 0, -.006f, -.006f);
        }
        var outward = new Vector3(normal.X, 0, normal.Z).Normalized();
        if (!seam) Shapes.Quad(Painted(shapes, Barge), a1, b1, b1 + Vector3.Down * .1f, a1 + Vector3.Down * .1f, outward);
        if (!seam) Gutter(shapes, a1, b1, outward, hips);
        if (!hips) return;
        var lift = normal * .034f;
        foreach (var (top, low, inward) in new[] { (a0, a1, along), (b0, b1, -along) })
            Shapes.Quad(Painted(shapes, color.Darkened(.18f)), top + lift, low + lift, low + inward * .13f + lift, top + inward * .13f + lift, normal);
    }

    Node3D Ornament(string kind, RoofSpan roof, float length, Vector3 parentScale, string color)
    {
        var made = Kit.Make(kind);
        Node3D node = made ?? new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = kind == "dormer" ? new Vector3(0.7f, 0.55f, 0.55f) : new Vector3(0.34f, 0.8f, 0.34f) },
            MaterialOverride = Plain("orn:" + kind, Color.FromHtml(color), 0.8f),
        };
        node.Name = $"Roof_{roof.Id}_{kind}";
        node.Scale = new Vector3(1 / parentScale.X, 1 / parentScale.Y, 1 / parentScale.Z);
        // (A hip's ridge is short, or only a point: in the middle it always stands on it. A shed is highest along its back wall.)
        if (kind == "chimney" && made != null)
            node.Position = new Vector3(BuildKit.RoofLength * (roof.Form == "hip" ? 0.5f : 0.68f), BuildKit.RoofRise - 0.16f / parentScale.Y, roof.Form == "shed" ? -0.42f * BuildKit.RoofDepth : 0);
        else
            node.Position = new Vector3(BuildKit.RoofLength * (kind == "dormer" ? 0.42f : 0.68f), kind == "dormer" ? 0.35f : 0.7f, kind == "dormer" ? 0.35f : 0);
        return node;
    }

    // ---- Floors ------------------------------------------------------------------------------

    static string FloorStem(string finish) => finish switch
    {
        "tile" => "floor-tile",
        "painted" => "floor-painted",
        "brick" => "floor-brick",
        _ => "floor-oak",
    };

    static bool StairHole(HouseholdModel model, double story, Vec2 point) => model.Stairs.Any((stair) =>
    {
        if (Stories.DestinationStory(stair) != story) return false;
        var dx = point.X - stair.Position.X;
        var dz = point.Z - stair.Position.Z;
        var c = Math.Cos(-stair.Rotation);
        var s = Math.Sin(-stair.Rotation);
        var lx = dx * c + dz * s;
        var lz = -dx * s + dz * c;
        return Math.Abs(lx) <= stair.Run / 2 && Math.Abs(lz) <= stair.Width / 2;
    });

    /// <summary>A room's floor laid in the kit's 0.5 m modules of its finish (one MultiMesh).</summary>
    Node3D? TileRoomFloor(HouseholdModel model, Room room)
    {
        var finish = Rooms.RoomFinish(model, room) ?? "oak";
        var tile = Kit.FirstMesh(FloorStem(finish));
        var holder = new Node3D { Name = $"Floor_{room.Id}" };
        Tag(holder, "floor", room.Story, room.Id);
        holder.SetMeta("finish", finish);
        var minX = room.Polygon.Min((p) => p.X);
        var maxX = room.Polygon.Max((p) => p.X);
        var minZ = room.Polygon.Min((p) => p.Z);
        var maxZ = room.Polygon.Max((p) => p.Z);
        var top = (float)Stories.FINISHED_FLOOR;
        if (Pattern(finish) is { } surface)
        {
            var shapes = new Shapes();
            shapes.Slab(room.Polygon, Array.Empty<IReadOnlyList<Vec2>>(), top - .03f, top, surface);
            if (!shapes.Empty) holder.AddChild(new MeshInstance3D { Name = "Boards", Mesh = shapes.Commit() });
            return holder;
        }
        var spots = new List<Vector3>();
        var m = BuildKit.FloorModule;
        for (var x = Math.Floor(minX / m) * m; x < maxX; x += m)
        {
            for (var z = Math.Floor(minZ / m) * m; z < maxZ; z += m)
            {
                var center = new Vec2(x + m / 2, z + m / 2);
                if (!Geom.PointInPolygon(center, room.Polygon) || StairHole(model, room.Story, center)) continue;
                spots.Add(new Vector3((float)center.X, top - 0.03f, (float)center.Z));
            }
        }
        if (spots.Count == 0) return holder;
        if (tile is not { } kit)
        {
            var slab = Slab("Slab", room.Polygon, Array.Empty<IReadOnlyList<Vec2>>(), top - 0.03f, top, SlabColor.GetValueOrDefault(finish, "#c4a574"));
            if (slab != null) holder.AddChild(slab);
            return holder;
        }
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = kit.Mesh, InstanceCount = spots.Count };
        for (var i = 0; i < spots.Count; i++) multi.SetInstanceTransform(i, new Transform3D(Basis.Identity, spots[i]) * kit.At);
        holder.AddChild(new MultiMeshInstance3D { Name = "Tiles", Multimesh = multi });
        return holder;
    }

    static MeshInstance3D? Slab(string name, IReadOnlyList<Vec2> polygon, IReadOnlyList<IReadOnlyList<Vec2>> holes, float bottom, float top, string color)
    {
        if (polygon.Count < 3 || top <= bottom + 0.01f) return null;
        var shapes = new Shapes();
        shapes.Slab(polygon, holes, bottom, top, Plain("slab:" + color, Color.FromHtml(color), 0.86f));
        if (shapes.Empty) return null;
        return new MeshInstance3D { Name = name, Mesh = shapes.Commit() };
    }

    Node3D? PlaceFloorSpan(HouseholdModel model, FloorSpan span, List<Room>? rooms)
    {
        var story = Stories.StoryOf(span.Story);
        var polygon = Stories.FloorPolygon(span);
        var top = (float)Stories.CanonicalFloorY(story);
        var bottom = story <= 0 ? top - 0.18f : top - (float)Stories.SLAB_THICKNESS;
        var holes = story <= 0
            ? new List<IReadOnlyList<Vec2>>()
            : model.Stairs
                .Where((stair) => Math.Max(Stories.StoryOf(stair.Story), Stories.DestinationStory(stair)) == story)
                .Select((stair) => (IReadOnlyList<Vec2>)Stories.StairOpening(stair))
                .Where((hole) => Geom.PointInPolygon(Geom.Centroid(hole), polygon))
                .ToList();
        // A room finish may share a plane with a manual floor, including in old saves.
        // Recess only the substrate beneath a finish. Preserve isolated spans and
        // the walking surface used by feet, stair ends and furniture.
        if ((story > 0 || !SkipGroundFloors) && rooms is { Count: > 0 } &&
            Mathf.IsEqualApprox(top, (float)Stories.FinishedFloorY(story, Stories.GroundWallTop(model))))
        {
            var x0 = polygon.Min(p => p.X);
            var x1 = polygon.Max(p => p.X);
            var z0 = polygon.Min(p => p.Z);
            var z1 = polygon.Max(p => p.Z);
            if (rooms.Any(r => r.Polygon.Max(p => p.X) > x0 && r.Polygon.Min(p => p.X) < x1 &&
                               r.Polygon.Max(p => p.Z) > z0 && r.Polygon.Min(p => p.Z) < z1))
                top -= .003f;
        }
        var slab = Slab($"Slab_{span.Id}", polygon, holes, bottom, top, SlabColor.GetValueOrDefault(span.Finish ?? "oak", "#c4a574"));
        if (slab == null) return null;
        Tag(slab, "floor", story, span.Id);
        return slab;
    }

    // ---- Yard --------------------------------------------------------------------------------

    static void Lay(Node3D node, Vec2 a, Vec2 b, float y)
    {
        node.Position = new Vector3((float)(a.X + b.X) / 2, y, (float)(a.Z + b.Z) / 2);
        node.Rotation = new Vector3(0, WallYaw(a, b), 0);
    }

    Node3D PlaceYard(HouseholdModel model)
    {
        var yard = new Node3D { Name = "Yard" };
        Tag(yard, "yard", 0);
        if (HomePlots.Find(model.AdoptedStructureId) is { } lot && HomePlots.Entrance(model) is { } door)
            AddFrontWalk(yard, model, lot, door);
        var pad = model.Foundation;
        if (pad is { IsCleared: false, Height: > 0 } && model.Walls.Count > 0)
        {
            var minX = model.Walls.Min((w) => Math.Min(w.A.X, w.B.X));
            var maxX = model.Walls.Max((w) => Math.Max(w.A.X, w.B.X));
            var minZ = model.Walls.Min((w) => Math.Min(w.A.Z, w.B.Z));
            var maxZ = model.Walls.Max((w) => Math.Max(w.A.Z, w.B.Z));
            var node = Kit.Make("foundation") ?? new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = Plain("pad", Color.FromHtml("#8d8478"), 0.95f) };
            node.Name = "Foundation";
            node.Scale = new Vector3((float)Math.Max(1, maxX - minX + 0.4), (float)pad.Height, (float)Math.Max(1, maxZ - minZ + 0.4));
            node.Position = new Vector3((float)(minX + maxX) / 2, -(float)pad.Height / 2, (float)(minZ + maxZ) / 2);
            yard.AddChild(node);
        }
        foreach (var path in model.Yard?.Paths ?? new List<YardPath>())
        {
            if (Shaped(model, path.A, path.B, path.Width))
            {
                var paving = new Laid(model, _lawn);
                paving.Add(path.A, path.B, path.Width, _ => YardGround.PathTop, Plain("path", Color.FromHtml("#c2b5a4"), 0.9f));
                yard.AddChild(new MeshInstance3D { Name = $"Path_{path.Id}", Mesh = paving.Commit() });
                continue;
            }
            var length = (float)Geom.Dist(path.A, path.B);
            var node = new MeshInstance3D { Name = $"Path_{path.Id}", Mesh = new BoxMesh { Size = new Vector3(1, 0.04f, 1) }, MaterialOverride = Plain("path", Color.FromHtml("#c2b5a4"), 0.9f) };
            Lay(node, path.A, path.B, YardHeight(model, path.A, null) + (float)YardGround.PathTop - 0.02f);
            node.Scale = new Vector3(Mathf.Max(0.1f, length), 1, (float)path.Width);
            yard.AddChild(node);
        }
        foreach (var rail in model.Yard?.Rails ?? new List<YardRail>()) yard.AddChild(Fence(model, $"Rail_{rail.Id}", rail.A, rail.B, "wood-fence", "#6b4a32"));
        foreach (var fence in model.Yard?.Fences ?? new List<YardFence>())
            yard.AddChild(Fence(model, $"Fence_{fence.Id}", fence.A, fence.B, fence.Kind == "picket" ? "picket-fence" : "wood-fence", fence.Kind == "picket" ? "#f4f1ea" : "#8a5a32"));
        foreach (var hedge in model.Yard?.Hedges ?? new List<YardHedge>())
        {
            foreach (var (a, b) in Lengths(model, hedge.A, hedge.B, 0, .04))
            {
                var node = Kit.Make("hedge") ?? new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1, 0.78f, 0.44f), }, MaterialOverride = Plain("hedge", Color.FromHtml("#386632"), 0.92f) };
                node.Name = $"Hedge_{hedge.Id}";
                node.Transform = Between(a, b);
                yard.AddChild(node, true);
            }
        }
        if (model.Yard?.Plant is { } plant)
        {
            var center = Revise.PlantCenter(model);
            var green = Plain("plant:" + plant, Color.FromHtml(plant == "herb" ? "#3f6b45" : "#6f8f4e"), 0.95f);
            Vec2 west = new(center.X - 3, center.Z), east = new(center.X + 3, center.Z);
            MeshInstance3D node;
            if (Shaped(model, west, east, 3))
            {
                var bed = new Laid(model, _lawn);
                var walk = YardGround.FrontWalk(model);
                bed.Add(west, east, 6, p => Draped.PlantingOver(model.Yard, walk, p), green);
                node = new MeshInstance3D { Mesh = bed.Commit() };
            }
            else node = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(6, 0.05f, 6) }, MaterialOverride = green, Position = new Vector3((float)center.X, YardHeight(model, center, null) + (float)YardGround.PlantingTop - 0.025f, (float)center.Z) };
            node.Name = $"Plant_{plant}";
            yard.AddChild(node);
        }
        return yard;
    }

    /// <summary>A fence run: the kit's post and 1 m bay repeated along it, or plain posts and a rail.</summary>
    Node3D Fence(HouseholdModel model, string name, Vec2 a, Vec2 b, string stem, string color)
    {
        var group = new Node3D { Name = name };
        var yaw = WallYaw(a, b);
        // (A post at every end of a length: on a bank they stand closer.)
        var lengths = Lengths(model, a, b, 1, .06).ToList();
        var posts = lengths.Select(l => l.A).Append(lengths[^1].B);
        var kit = Kit.Make(stem);
        var post = kit != null ? BuildKit.FindSuffix(kit, "Post") : null;
        var bay = kit != null ? BuildKit.FindSuffix(kit, "Bay") : null;
        if (post is MeshInstance3D postMesh && bay is MeshInstance3D bayMesh)
        {
            foreach (var at in posts) group.AddChild(new MeshInstance3D { Mesh = postMesh.Mesh, Position = at, Rotation = new Vector3(0, yaw, 0) });
            foreach (var (from, to) in lengths) group.AddChild(new MeshInstance3D { Mesh = bayMesh.Mesh, Transform = Between(from, to) });
        }
        else
        {
            var material = Plain("fence:" + color, Color.FromHtml(color), 0.7f);
            foreach (var at in posts)
                group.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.1f, 0.9f, 0.1f) }, MaterialOverride = material, Position = at + Vector3.Up * 0.35f });
            foreach (var (from, to) in lengths)
                group.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1, 0.08f, 0.03f) }, MaterialOverride = material, Transform = Between(from, to).Translated(Vector3.Up * 0.5f) });
        }
        kit?.Free();
        return group;
    }

    // ---- The lane under an adopted house -----------------------------------------------------

    /// <summary>
    /// Put away (or bring back) the lane's own drawing of an adopted house: its walls, roofs,
    /// ceiling, door, glass, jambs, curtains and wall dressings, which the household now draws.
    /// The authored floor goes only when <paramref name="floors"/> (a finish has been chosen).
    /// Furniture, lawns and the base trim stay. Returns the nodes it changed so they can be restored.
    /// </summary>
    public static List<(Node3D Node, bool Was)> HideAdopted(LaneView view, string structureId, bool floors, bool keepWalls = false, bool keepRoof = false)
    {
        var changed = new List<(Node3D, bool)>();
        // Most edits leave the shell standing. The finished floors are already
        // indexed, so a brush stroke need not walk every object in the city.
        if (keepWalls && keepRoof && view.Lane.Structures.TryGetValue(structureId, out var lane))
        {
            if (floors) foreach (var floor in lane.Floors)
            {
                changed.Add((floor, floor.Visible));
                floor.Visible = false;
            }
            return changed;
        }
        foreach (var node in BuildKit.Walk(view.City))
        {
            if (node is not Node3D n3) continue;
            var meta = n3.HasMeta("extras") ? n3.GetMeta("extras").AsGodotDictionary() : null;
            var structure = meta != null && meta.TryGetValue("hearth_structure", out var s) ? s.AsString() : "";
            var kind = meta != null && meta.TryGetValue("hearth_kind", out var k) ? k.AsString() : "";
            var name = n3.Name.ToString();
            var ours = structure == structureId || (structureId == "ash-house" && name.StartsWith("ash_") && (name.Contains("curtain") || name.Contains("jamb") || name.Contains("door_head")));
            if (!ours) continue;
            var roof = kind is "roof" or "ceiling" || name.Contains("chimney") || name.Contains("downspout");
            if (roof ? keepRoof : keepWalls && kind != "floor") continue;
            var hide = roof || kind is "wall" or "door" or "door_panel" || (kind == "floor" && floors)
                || name.Contains("curtain") || name.Contains("jamb") || name.Contains("door_head") || name.Contains("_frame_") || name.Contains("corner") || name.Contains("downspout");
            if (!hide) continue;
            changed.Add((n3, n3.Visible));
            n3.Visible = false;
        }
        return changed;
    }
}
