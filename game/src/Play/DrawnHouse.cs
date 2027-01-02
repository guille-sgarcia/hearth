using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// One house <see cref="PlayHouse"/> draws over the lane, with what play needs of it each frame: collision on the
/// lane's layers, doors that swing for whoever is near, and the cutaway. PlayHouse has two: the household's edited shell,
/// and the parts of Ash House the lane file lacks while nobody has edited it (its bathroom wall, stair and loft).
/// </summary>
public sealed partial class DrawnHouse
{
    readonly LaneView _view;
    readonly LaneState _state;
    HouseholdView _house;
    HouseholdModel? _model;
    readonly List<List<Vec2>>[] _rooms = { new(), new(), new() };
    public List<Node3D> Retired { get; } = new();
    readonly List<Rid> _solids = new();
    readonly List<Door> _doors = new();

    sealed class Door
    {
        public required Node3D Node;
        public float Rest, Angle, Speed;
    }

    /// <summary>
    /// Drawn over a house the lane still draws: its upper story shows only to someone up there (from the ground or the
    /// yard the lane's own roof or open rooms are what is seen), and the lane's cutaway does the rest.
    /// </summary>
    public bool OverLane { get; set; }

    public HouseholdView House => _house;
    public HouseholdModel? Model => _model;
    public bool Closed { get; private set; }
    double _lastStory;
    Rect2 _bounds;
    public int Solids => _solids.Count;
    public int Doors => _doors.Count;

    public DrawnHouse(LaneView view, LaneState state, HouseholdView house)
    {
        _view = view;
        _state = state;
        _house = house;
    }

    public bool Bath { get; set; }
    /// <summary>The neighbours' ground it was drawn on (<see cref="YardGround.Others"/>).</summary>
    public string Others { get; set; } = "";

    // Keep the shell and its live door angles, cutaway and physics on a
    // furnishing edit. A changed lane fixture may also replace loft scenery.
    public bool TryFurniture(HouseholdModel model, bool bath)
    {
        if (_model == null || Bath != bath) return false;
        // These collections are diffed separately. Keep them out of the
        // structural comparison, including when a save replaced the records.
        static HouseholdModel Shell(HouseholdModel m) => m with { Furniture = [], Beds = new(), Storage = new() };
        var shell = Shell(model);
        var prior = Shell(_model);
        if (BuildingIndex.SerializeBuilding(shell) != BuildingIndex.SerializeBuilding(prior)) return false;

        var previous = _model.Furniture.ToDictionary(p => p.Id);
        var changed = new List<string>();
        foreach (var piece in model.Furniture)
        {
            if (previous.Remove(piece.Id, out var old) &&
                (old == piece || Hearth.Core.Js.JsJson.Stringify(old) == Hearth.Core.Js.JsJson.Stringify(piece)))
            {
                if (piece.Kind != "food_storage" || Portions(_model, piece.Id) == Portions(model, piece.Id)) continue;
            }
            if (piece.Builtin != null || old?.Builtin != null || _house.Draws?.Invoke(piece.Id) == false) return false;
            changed.Add(piece.Id);
        }
        if (previous.Values.Any(p => p.Builtin != null)) return false;
        changed.AddRange(previous.Keys);

        foreach (var id in changed)
        {
            _house.RefreshPiece(model, id);
            if (_house.Pieces.TryGetValue(id, out var node))
            {
                var item = model.Furniture.First(p => p.Id == id);
                var stem = HouseholdView.StemOf(item.Kind, item.Catalog);
                var shape = Shapes.GetValueOrDefault(stem) ?? (_shopStem == stem ? _shopShape : null);
                // (On a slope it has a shape of its own.)
                if (item.Join == null && shape != null && !HouseholdView.Shaped(node))
                    node.AddChild(Body(shape, LaneCollision.WorldLayer));
                else CollidePiece(node);
            }
        }
        _model = model;
        if (changed.Count != 0)
        {
            _cutDirty = true;
            Index(model, furnitureOnly: true);
        }
        return true;

        static double Portions(HouseholdModel house, string id) =>
            house.Storage.TryGetValue(id, out var bin) ? bin.Items.Sum(i => i.Portions) : 0;
    }

    bool _cutDirty;

    /// <summary>Draw this model (null: nothing).</summary>
    public void Show(HouseholdModel? model)
    {
        var keep = new HashSet<Node>();
        if (model != null && _model != null)
        {
            if (_model.ObjectPrefix == model.ObjectPrefix && _model.ResidencePlaceId == model.ResidencePlaceId &&
                Stories.GroundWallTop(_model) == Stories.GroundWallTop(model))
            {
                var previous = _model.Furniture.ToDictionary(p => p.Id);
                foreach (var piece in model.Furniture)
                {
                    if (!_house.Pieces.TryGetValue(piece.Id, out var old) || !previous.TryGetValue(piece.Id, out var was) ||
                        piece.Kind == "food_storage" || piece.Position != was.Position || piece.Rotation != was.Rotation ||
                        piece.Story != was.Story || piece.Kind != was.Kind || piece.Builtin != was.Builtin ||
                        piece.Finish != was.Finish || piece.Catalog != was.Catalog || piece.Join != was.Join ||
                        piece.Footprint.Width != was.Footprint.Width || piece.Footprint.Depth != was.Footprint.Depth) continue;
                    int level = (int)(piece.Story ?? 0);
                    if (!_house.StandsTheSame(_model, model, piece) || HouseholdView.FloorAt(_model, level, piece.Position) != HouseholdView.FloorAt(model, level, piece.Position)) continue;
                    if (Catalog.MountOf(piece) == "top" && Catalog.TopUnder(_model, piece.Position, level) != Catalog.TopUnder(model, piece.Position, level)) continue;
                    keep.Add(old);
                }
            }
        }
        // (The walls are made anew, whole: one that is down to its stub goes on so, or the whole house stood up for a moment at every new chair.)
        var down = new Dictionary<string, float>();
        if (model != null && _model?.ResidencePlaceId == model.ResidencePlaceId)
            foreach (var piece in _pieces)
                if (piece is { Kind: "wall", WallId: { } wall } && GodotObject.IsInstanceValid(piece.Node) && piece.Node.Scale.Y < 1) down.TryAdd(wall, piece.Node.Scale.Y);
        _model = model;
        Closed = false;
        _solids.Clear();
        _doors.Clear();
        Present(true);
        if (model == null)
        {
            foreach (var child in _house.GetChildren()) child.QueueFree();
            _pieces.Clear();
            return;
        }
        _bounds = Bounds(model);
        _house.Sync(model, keep);
        for (var story = 0; story < _rooms.Length; story++)
        {
            var rooms = Rooms.DeriveRooms(model, story);
            _rooms[story] = rooms.Select(room => room.Polygon.ToList()).ToList();
        }
        Collide(keep);
        Index(model);
        foreach (var piece in _pieces)
            if (piece is { Kind: "wall", WallId: { } wall } && down.TryGetValue(wall, out var high)) piece.Node.Scale = new Vector3(1, high, 1);
    }

    /// <summary>In the picture and in physics, or neither.</summary>
    public void Present(bool on)
    {
        _house.Visible = on;
        _house.ProcessMode = on ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled;
    }

    /// <summary>One frame of the cutaway and the doors.</summary>
    public void Step(float dt)
    {
        if (_model == null) return;
        Cut(dt);
        Swing(dt);
    }

    // ---- Collision and doors -----------------------------------------------------------------

    /// <summary>
    /// Physics for the drawn house on <see cref="LaneCollision"/>'s layers: walls, floors, stairs, roofs,
    /// window frames and pieces on the world layer, the walls with a street face also on the solid layer
    /// (they pull the play camera in), door leaves on the door layer with their own kinematic bodies.
    /// </summary>
    void Collide(HashSet<Node> keep)
    {
        foreach (var child in _house.GetChildren())
        {
            if (keep.Contains(child)) continue;
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            switch (kind)
            {
                case "yard":
                    continue;
                case "opening" when node.Name.ToString().StartsWith("Door_"):
                    _doors.Add(new Door { Node = node, Rest = node.Rotation.Y });
                    DoorBody(node);
                    continue;
            }
            // One static body per furnishing, even for hundreds of books. The
            // near and far stand-ins share the same picking surface.
            if (kind == "piece")
            {
                CollidePiece(node);
                continue;
            }
            var solid = kind == "wall" && node.HasMeta("hearth_street_side") && node.GetMeta("hearth_street_side").AsInt32() != 0;
            foreach (var mesh in BuildKit.Meshes(node))
            {
                if (mesh.Mesh == null || mesh.Name.ToString().Contains("glass", StringComparison.OrdinalIgnoreCase)) continue;
                var shape = mesh.Mesh.CreateTrimeshShape();
                if (shape == null) continue;
                var body = Body(shape, LaneCollision.WorldLayer | (solid ? LaneCollision.SolidLayer : 0));
                mesh.AddChild(body);
                if (solid) _solids.Add(body.GetRid());
            }
            // Floors laid in kit modules are one MultiMesh: one flat shape over the tiles' tops.
            foreach (var multi in BuildKit.Walk(node).OfType<MultiMeshInstance3D>())
                if (TileShape(multi) is { } tiles) multi.AddChild(Body(tiles, LaneCollision.WorldLayer));
        }
    }

    // Read the kit mesh before the renderer is busy. Collision is local
    // to the root, so identical unjoined pieces can share an immutable shape.
    static readonly Dictionary<string, ConcavePolygonShape3D> Shapes = new();
    static bool _prepared;

    public static void Drop()
    {
        foreach (var shape in Shapes.Values) shape.Dispose();
        Shapes.Clear();
        _shopShape?.Dispose();
        _shopShape = null;
        _shopStem = null;
        _prepared = false;
    }

    public static void PrepareFurnishings()
    {
        if (_prepared) return;
        _prepared = true;
        var kit = BuildKit.Shared;
        foreach (var item in Hearth.Core.Sim.Furnish.Brought.Values)
        {
            var stem = HouseholdView.StemOf(item.Kind, item.Catalog);
            if (kit.Make(stem) is not { } node) continue;
            try
            {
                if (HomeCopies.Has(stem)) HomeCopies.Add(node, stem, null, item.Kind == "prop");
                else HomeCopies.AddIfComplex(node, stem, null);
                if (PieceShape(node) is { } shape) Shapes[stem] = shape;
            }
            finally { node.Free(); }
        }
    }

    // Keep only the latest preview shape. The painted ghost cannot supply
    // the materials for the distance copy, so use the original kit scene.
    static string? _shopStem;
    static ConcavePolygonShape3D? _shopShape;

    public static void PrepareShopPiece(Card card, bool collision)
    {
        if (card.Kind == null) return;
        var stem = HouseholdView.StemOf(card.Kind, card.Catalog);
        if (collision && (Shapes.ContainsKey(stem) || _shopStem == stem)) return;
        if (BuildKit.Shared.Make(stem) is not { } node) return;
        try
        {
            if (collision)
            {
                _shopShape = PieceShape(node);
                _shopStem = stem;
                return;
            }
            var prop = card.Kind == "prop";
            var finish = card.PlacementFinish;
            if (prop) HouseholdView.TintProp(node, finish);
            else HouseholdView.TintPiece(node, finish);
            if (HomeCopies.Has(stem)) HomeCopies.Add(node, stem, finish, prop);
            else if (card.Kind != "food_storage") HomeCopies.AddIfComplex(node, stem, finish);
        }
        finally { node.Free(); }
    }

    static void CollidePiece(Node3D node)
    {
        if (PieceShape(node) is { } shape) node.AddChild(Body(shape, LaneCollision.WorldLayer));
    }

    static ConcavePolygonShape3D? PieceShape(Node3D node)
    {
        var faces = new List<Vector3>();
        foreach (var part in BuildKit.Meshes(node))
        {
            if (part.Mesh == null || part.VisibilityRangeBegin > 0 ||
                part.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly ||
                part.Name.ToString().Contains("glass", StringComparison.OrdinalIgnoreCase)) continue;
            var at = HomeCopies.Under(part, node);
            foreach (var v in part.Mesh.GetFaces()) faces.Add(at * v);
        }
        return faces.Count == 0 ? null : new ConcavePolygonShape3D { Data = faces.ToArray() };
    }

    static StaticBody3D Body(Shape3D shape, uint layer)
    {
        var body = new StaticBody3D { Name = "Collision", CollisionLayer = layer, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = shape });
        return body;
    }

    static ConcavePolygonShape3D? TileShape(MultiMeshInstance3D multi)
    {
        var mm = multi.Multimesh;
        if (mm?.Mesh == null || mm.InstanceCount == 0) return null;
        var box = mm.Mesh.GetAabb();
        var faces = new Vector3[mm.InstanceCount * 6];
        for (var i = 0; i < mm.InstanceCount; i++)
        {
            var t = mm.GetInstanceTransform(i);
            var y = box.End.Y;
            var a = t * new Vector3(box.Position.X, y, box.Position.Z);
            var b = t * new Vector3(box.End.X, y, box.Position.Z);
            var c = t * new Vector3(box.End.X, y, box.End.Z);
            var d = t * new Vector3(box.Position.X, y, box.End.Z);
            faces[i * 6 + 0] = a; faces[i * 6 + 1] = b; faces[i * 6 + 2] = c;
            faces[i * 6 + 3] = a; faces[i * 6 + 4] = c; faces[i * 6 + 5] = d;
        }
        return new ConcavePolygonShape3D { Data = faces, BackfaceCollision = true };
    }

    /// <summary>A box round the leaf, riding the hinge (the piece's origin) as it turns.</summary>
    static void DoorBody(Node3D door)
    {
        var b = HouseholdView.LocalBox(door);
        if (b.Size == Vector3.Zero) return;
        var body = new AnimatableBody3D { Name = "DoorBody", SyncToPhysics = true, CollisionLayer = LaneCollision.DoorLayer, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(Mathf.Max(b.Size.X, 0.04f), Mathf.Max(b.Size.Y, 0.04f), Mathf.Max(b.Size.Z, 0.04f)) },
            Position = b.GetCenter(),
        });
        door.AddChild(body);
    }

    /// <summary>Doors swing open on their sprung hinge for anyone near (<see cref="LaneDoors.Swing"/>).</summary>
    void Swing(float dt)
    {
        foreach (var door in _doors)
        {
            if (!GodotObject.IsInstanceValid(door.Node)) continue;
            var at = door.Node.GlobalPosition;
            var open = false;
            foreach (var body in _state.Bodies)
            {
                if (new Vector2(body.X - at.X, body.Z - at.Z).Length() < LaneDoors.Reach && Mathf.Abs(body.Y - at.Y) < 1.6f)
                {
                    open = true;
                    break;
                }
            }
            (door.Angle, door.Speed) = LaneDoors.Swing(door.Angle, door.Speed, open ? LaneDoors.Open : 0f, dt);
            var r = door.Node.Rotation;
            door.Node.Rotation = new Vector3(r.X, door.Rest + door.Angle, r.Z);
        }
    }

    // ---- The play cutaway --------------------------------------------------------------------

    /// <summary>The story a body at this height stands on.</summary>
    double StoryAt(float y) => y > Stories.FinishedFloorY(1, Stories.GroundWallTop(_model!)) - 0.6 ? 1 : 0;

    bool InRoom(Vec2 local, double story)
    {
        var s = (int)Math.Clamp(story, 0, _rooms.Length - 1);
        return _rooms[s].Any((polygon) => Geom.PointInPolygon(local, polygon));
    }

    void Cut(float dt)
    {
        var model = _model!;
        var eye = _view.Camera.GlobalPosition;
        var player = _state.Player;
        var story = player is { } p ? StoryAt(p.Y) : 0;
        var local = player is { } q ? Geom.CityToLocal(model.CityAnchor, new Vec2(q.X, q.Z)) : (Vec2?)null;
        var inside = local is { } l && Near(l, 0) && InRoom(l, story);
        var beside = !inside && local is { } b && Near(b, 2.5f);
        var mode = _state.Walls;
        // A low camera can see in from the pavement, even while following someone
        // across the street. Keep a wider margin on exit to avoid flicker.
        var window = eye.Y < (Closed ? 5 : 6) &&
            Near(Geom.CityToLocal(model.CityAnchor, new Vec2(eye.X, eye.Z)), Closed ? 12 : 15);
        var closed = !inside && !beside && !window && (OverLane || model.Roofs.Count > 0);
        // When the lane is showing the roof, the hidden interior cannot be cut.
        // Doors, lights and collision continue to run independently.
        if (!_cutDirty && closed && Closed && OverLane && story == _lastStory) return;
        _cutDirty = false;
        _lastStory = story;
        if (closed != Closed)
        {
            Closed = closed;
            RefreshBuiltins();
        }
        // The house the person is in or beside never pulls the camera in: its walls are cut instead.
        if ((inside || beside) && _solids.Count > 0)
        {
            var ignore = _view.Camera.Ignore;
            foreach (var rid in _solids) ignore.Add(rid);
            _view.Camera.Ignore = ignore;
        }
        var ease = closed && OverLane ? 1f : 1f - Mathf.Exp(-dt * 9f);
        var lowered = new HashSet<string>();
        var open = !closed && (OverLane ? model.AdoptedStructureId is { } lot && _view.Cutaway.OpenRoof == lot : inside && mode != WallMode.Up);
        // (The roofs first: what hangs from a ceiling goes by them.)
        foreach (var piece in _pieces)
        {
            if (piece.Kind != "roof" || !GodotObject.IsInstanceValid(piece.Node)) continue;
            piece.Node.Visible = mode == WallMode.Up || !(inside || beside && Hides(piece.Node, eye, player!.Value));
            open |= !piece.Node.Visible;
        }
        foreach (var piece in _pieces)
        {
            var node = piece.Node;
            if (!GodotObject.IsInstanceValid(node)) continue;
            var kind = piece.Kind;
            var level = piece.Story;
            if (kind is "opening" or "yard") continue;
            if (kind == "roof")
            {
                // (From upstairs the roof of a wing below is seen from above, as it is.)
                node.Visible = mode == WallMode.Up || !(inside && level >= story || beside && Hides(node, eye, player!.Value));
                continue;
            }
            // Inside, the stories over the person are away (their floors, walls and pieces).
            // Over the lane's own drawing the upper story is there only for someone on it.
            var above = level > story && (OverLane || (inside && mode != WallMode.Up));
            var visible = !above && !(closed && piece.Indoors);
            // A picture or curtain goes down with the wall it hangs on, including a baked wall.
            if (visible && level == story && inside && mode != WallMode.Up && piece.Mount is { } normal)
                visible = mode != WallMode.Down && !piece.Partition && normal.Dot(eye - node.GlobalPosition) >= 0;
            if (node.Visible != visible) node.Visible = visible;
            // What hangs from a ceiling is off with it: a lamp in the air over the open rooms hides what is under it.
            var hanging = !(visible && open);
            if (piece.Overhead && piece.Hanging != hanging) Hang(node, piece.Hanging = hanging);
            // Out of physics too, or a click would land on the hidden floor overhead.
            var process = above ? Node.ProcessModeEnum.Disabled : Node.ProcessModeEnum.Inherit;
            if (node.ProcessMode != process) node.ProcessMode = process;
            if (kind != "wall" || above) continue;
            var stub = false;
            if (mode == WallMode.Down) stub = (inside || beside) && level == story;
            else if (mode == WallMode.Cut && level == story && player is { } feet)
            {
                var mid = node.ToGlobal(new Vector3(piece.Length / 2, 0, 0));
                var facing = (eye.X - mid.X) * (feet.X - mid.X) + (eye.Z - mid.Z) * (feet.Z - mid.Z) < 0;
                if (inside) stub = piece.Partition || facing;
                else if (beside) stub = facing && Hides(node, eye, feet);
            }
            var goal = stub ? StubScale(piece.Height, level) : 1f;
            var s = node.Scale;
            var y = s.Y + (goal - s.Y) * ease;
            if (Mathf.Abs(y - goal) < 0.004f) y = goal;
            if (y != s.Y) node.Scale = new Vector3(1, y, 1);
            if (piece.Stubbed != stub)
            {
                piece.Stubbed = stub;
                HouseholdView.CutHeads(node, stub);
                if (OverLane) Tint(node, stub);
            }
            if (stub && piece.WallId != null) lowered.Add(piece.WallId);
        }
        foreach (var piece in _pieces)
        {
            if (piece.Kind != "opening" || !GodotObject.IsInstanceValid(piece.Node)) continue;
            var shown = !(piece.Story > story && (OverLane || (inside && mode != WallMode.Up))) && !(piece.WallId != null && lowered.Contains(piece.WallId));
            piece.Node.Visible = shown && !(closed && piece.Indoors);
            // A door or window put away with its wall leaves physics with it.
            piece.Node.ProcessMode = shown ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled;
        }
    }

    /// <summary>
    /// How far a wall is squashed to leave a stub <see cref="WallCutaway.StubRise"/> above its floor. A ground-story wall
    /// starts at the lot, a third of a metre under the boards: measured from there the stub ended two centimetres
    /// over them and read as a white patch on the floor.
    /// </summary>
    public static float StubScale(float height, double story) =>
        Mathf.Min(1f, (WallCutaway.StubRise + (story <= 0 ? (float)Stories.FinishedFloorY(0) : 0f)) / Mathf.Max(0.1f, height));

    /// <summary>A drawn piece of the house as <see cref="Cut"/> needs it each frame, read once from its metadata.</summary>
    sealed record Piece(Node3D Node, string Kind, double Story, string? WallId, bool Partition, bool Indoors, float Height, float Length)
    {
        /// <summary>Down to a stub, and wearing the stub's colour.</summary>
        public bool Stubbed { get; set; }
        public Vector3? Mount { get; init; }
        public bool Overhead { get; init; }
        public bool Hanging { get; set; } = true;
    }

    /// <summary>Take a ceiling lamp out of sight and out of reach, and leave its light in the room.</summary>
    static void Hang(Node3D lamp, bool shown)
    {
        foreach (var node in BuildKit.Walk(lamp))
            if (node != lamp && node is GeometryInstance3D or CollisionObject3D && ((Node3D)node).Visible != shown) ((Node3D)node).Visible = shown;
    }

    static bool IsHanging(Node3D lamp)
    {
        foreach (var node in BuildKit.Walk(lamp))
            if (node != lamp && node is GeometryInstance3D or CollisionObject3D && !((Node3D)node).Visible) return false;
        return true;
    }
    /// <summary>The colour the lane's own cut walls take, so a stub among them matches (the walls' paint is a surface override).</summary>
    static void Tint(Node3D wall, bool cut)
    {
        foreach (var mesh in BuildKit.Meshes(wall))
        {
            for (var i = 0; mesh.Mesh != null && i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                const string kept = "hearth_paint";
                if (!mesh.HasMeta(kept)) mesh.SetMeta(kept, new Godot.Collections.Dictionary());
                var paints = mesh.GetMeta(kept).AsGodotDictionary();
                if (!paints.ContainsKey(i)) paints[i] = mesh.GetActiveMaterial(i);
                var paint = paints[i].As<Material>();
                mesh.SetSurfaceOverrideMaterial(i, cut && paint is BaseMaterial3D or ShaderMaterial ? WallCutaway.AsCut(paint) : paint);
            }
        }
    }
    readonly List<Piece> _pieces = new();

    /// <summary>
    /// Reads the drawn pieces' metadata once per drawing. (Read every frame, each <c>GetMeta</c> made
    /// Godot strings, variants and names for the collector: thousands a frame.)
    /// </summary>
    // ApplyAll restores the lane's original visibility, including on undo and load.
    public void RefreshBuiltins()
    {
        if (_model == null) return;
        foreach (var item in _model.Furniture)
        {
            if (item.Builtin == null || !InRoom(item.Position, item.Story ?? 0)) continue;
            // Room lights keep their own switch state behind a closed roof.
            foreach (var (node, _) in BuiltinDrawing.NodesOf(item.Id))
                if (HearthMeta.Kind(node) != "light_socket") node.Visible = !Closed;
        }
    }

    void Index(HouseholdModel model, bool furnitureOnly = false)
    {
        if (furnitureOnly) _pieces.RemoveAll(p => p.Kind == "piece");
        else _pieces.Clear();
        var furniture = model.Furniture.ToDictionary(f => f.Id);
        var shell = OverLane && model.AdoptedStructureId is { } lot ? Hearth.Core.Sim.Layout.StructureById(lot) : null;
        bool UnderRoof(Vec2 point) => shell != null && point.X >= shell.MinX && point.X <= shell.MaxX &&
            point.Z >= shell.MinZ && point.Z <= shell.MaxZ;
        foreach (var child in _house.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            if (furnitureOnly && kind != "piece") continue;
            var story = node.GetMeta("hearth_story").AsDouble();
            var wallId = node.HasMeta("hearth_wall_id") ? node.GetMeta("hearth_wall_id").AsString() : null;
            var partition = node.HasMeta("hearth_street_side") && node.GetMeta("hearth_street_side").AsInt32() == 0;
            var wall = wallId == null ? null : model.Walls.FirstOrDefault((w) => w.Id == wallId);
            Vector3? mount = null;
            var overhead = false;
            var indoors = kind == "floor" && story == 0 && node.HasMeta("finish");
            if (kind == "piece" && node.HasMeta("hearth_id") &&
                furniture.TryGetValue(node.GetMeta("hearth_id").AsString(), out var item))
            {
                indoors = InRoom(item.Position, story);
                overhead = Catalog.MountOf(item) == "ceiling";
                if (Catalog.MountOf(item) == "wall" && model.Walls.Any(w => (w.Story ?? 0) == story &&
                    Geom.DistToSegment(w.A, w.B, item.Position) < .45))
                {
                    var x = Math.Sin(item.Rotation);
                    var z = Math.Cos(item.Rotation);
                    partition = InRoom(new Vec2(item.Position.X - x * .7, item.Position.Z - z * .7), story);
                    mount = new Vector3((float)x, 0, (float)z);
                }
            }
            // A starting partition keeps its ID when moved outside. Hide it and its
            // openings only if the entire segment still lies under the lane roof.
            indoors |= wall != null && Hearth.Core.Sim.BuildLife.InteriorPartition(wallId) &&
                UnderRoof(wall.A) && UnderRoof(wall.B);
            _pieces.Add(new Piece(node, kind, story, wallId, partition, indoors, (float)(wall?.Height ?? 2.4), wall == null ? 0 : (float)Geom.Dist(wall.A, wall.B)) { Mount = mount, Overhead = overhead, Hanging = !overhead || IsHanging(node) });
        }
    }

    bool Near(Vec2 at, float margin) => _bounds.Size.X > 0 && _bounds.Size.Y > 0 &&
        at.X >= _bounds.Position.X - margin && at.X <= _bounds.End.X + margin &&
        at.Z >= _bounds.Position.Y - margin && at.Z <= _bounds.End.Y + margin;

    static Rect2 Bounds(HouseholdModel model)
    {
        if (model.Walls.Count == 0) return default;
        var minX = model.Walls.Min((w) => Math.Min(w.A.X, w.B.X));
        var maxX = model.Walls.Max((w) => Math.Max(w.A.X, w.B.X));
        var minZ = model.Walls.Min((w) => Math.Min(w.A.Z, w.B.Z));
        var maxZ = model.Walls.Max((w) => Math.Max(w.A.Z, w.B.Z));
        return new Rect2((float)minX, (float)minZ, (float)(maxX - minX), (float)(maxZ - minZ));
    }

    /// <summary>True when the node's box stands between the camera and the person (knees to crown).</summary>
    static bool Hides(Node3D node, Vector3 eye, Vector3 feet)
    {
        // Unscaled: a stubbed wall must still count as the wall it was, or it would spring back up.
        var box = new Transform3D(node.GlobalBasis.Orthonormalized(), node.GlobalPosition) * HouseholdView.LocalBox(node);
        foreach (var h in new[] { 0.5f, 1.0f, 1.5f, 1.75f })
            if (box.Grow(0.05f).IntersectsSegment(eye, feet + new Vector3(0, h, 0))) return true;
        return false;
    }
}
