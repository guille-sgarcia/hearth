using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.View;
using BuildRay = Hearth.Core.Building.Ray;

namespace Hearth.Build;

public partial class BuildMode
{
    /// <summary>What a placing tool would do at the pointer: the checked result, its price, and a few words.</summary>
    sealed record Proposal(BuildingResult<HouseholdModel> Result, double Price, string Label, string Done, string? NewPieceId = null)
    {
        /// <summary>The core's reasons, with the new piece's made-up id read as what it is ("the bed").</summary>
        public string Reasons(string noun)
        {
            var text = Said(Result.Issues, "\n");
            if (NewPieceId == null) return text;
            text = text.Replace(NewPieceId, "the " + noun.ToLowerInvariant());
            return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
        }
    }

    /// <summary>The core's reasons in words, a piece the house came with by its name ("the ash bed") and not its id.</summary>
    static string Said(IEnumerable<BuildingIssue>? issues, string between)
    {
        var text = string.Join(between, (issues ?? Enumerable.Empty<BuildingIssue>()).Select((issue) => issue.Message));
        text = System.Text.RegularExpressions.Regex.Replace(text, @"builtin-([a-z0-9-]+)", (found) =>
            Builtins.ById(found.Groups[1].Value) is { } def ? "the " + def.Label.ToLowerInvariant() : found.Value);
        return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
    }

    static readonly HashSet<string> TwoPoint = new() { "wall", "room", "slab", "roof", "path", "rail", "picket", "wood-fence", "hedge" };

    bool Drawing(Card card) => TwoPoint.Contains(card.Tool) && !(card.Tool == "roof" && (card.Form != null || card.Color != null || card.Covering != null));

    // ---- Pointer -----------------------------------------------------------------------------

    void PointerDown()
    {
        var ray = RayAt(_mouse);
        var point = RawFloor(ray, _level);
        if (ray is not { } r || point is not { } p) return;
        switch (_hand)
        {
            case "sample":
                _sample = ReadSample(_session.Model, r, p, _level);
                _hud.Paint();
                Toast(_sample?.Label ?? "Nothing there to sample");
                return;
            case "finish":
                ApplySample(p, r);
                return;
            case "clear":
                if (Cards.Find("erase") is { } erase) Place(erase, p, r);
                return;
            case "turn":
                Turn(p);
                return;
            case "move":
                BeginMove(p, r);
                return;
        }
        if (_tool == null) return;
        // Pick at the pointer, even on a narrow exposed edge beside a tabletop item.
        // Only placement and the drag destinations below belong on the build grid.
        if (_tool.Tool is not ("cloth" or "erase")) p = Edit.Snap(p);
        if (Drawing(_tool) && _draft == null)
        {
            // A roof click on this story's roof changes its form instead of starting a new one.
            if (_tool.Tool == "roof" && Edit.RoofAt(_session.Model, p) is { } roof && Stories.StoryOf(roof.Story) == _level)
            {
                Place(_tool, p, r);
                return;
            }
            _draft = p;
            _drawing = true;
            if (_tool.Tool == "slab") Toast(_level == 0 ? "Ground floor started" : _level == 1 ? "Second floor started" : "Third floor started");
            PointerMove();
            return;
        }
        if (Drawing(_tool))
        {
            Place(_tool, DrawEnd(r, p), r);
            return;
        }
        Place(_tool, p, r);
    }

    void PointerMove()
    {
        if (!Active) return;
        var ray = RayAt(_mouse);
        if (_drag != null)
        {
            if (FloorPoint(ray) is { } point) _dragMoves.Push(point);
            return;
        }
        UpdateGhost(ray);
    }

    void PointerUp()
    {
        if (_drag != null)
        {
            ReleaseDrag();
            return;
        }
        if (!_drawing || _draft is not { } start || _tool == null) return;
        _drawing = false;
        var ray = RayAt(_mouse);
        if (ray is not { } r || FloorPoint(ray) is not { } p) return;
        var end = DrawEnd(r, p);
        // A drag draws at once; a click leaves the start down for a second click.
        if (Geom.Dist(start, end) >= 0.24) Place(_tool, end, r);
    }

    /// <summary>
    /// The far end of a wall (or any two-point run) being drawn: snapped to the build grid, held to
    /// 15° steps from its start unless Shift is down, and pulled onto a wall end close by.
    /// </summary>
    Vec2 DrawEnd(BuildRay ray, Vec2 snapped)
    {
        if (_draft is not { } start || _tool == null) return snapped;
        if (_tool.Tool is "room" or "slab" or "roof") return snapped;
        var raw = RawFloor(ray, _level) ?? snapped;
        foreach (var wall in _session.Model.Walls)
        {
            if (Stories.StoryOf(wall.Story) != _level) continue;
            foreach (var end in new[] { wall.A, wall.B })
                if (Geom.Dist(end, raw) < 0.3 && Geom.Dist(end, start) > 0.2) return end;
        }
        if (_shift) return snapped;
        var dx = raw.X - start.X;
        var dz = raw.Z - start.Z;
        var length = Math.Round(Math.Sqrt(dx * dx + dz * dz) / Edit.BUILD_GRID) * Edit.BUILD_GRID;
        var step = Math.PI / 12;
        var angle = Math.Round(Math.Atan2(dz, dx) / step) * step;
        var end2 = new Vec2(start.X + Math.Cos(angle) * length, start.Z + Math.Sin(angle) * length);
        var square = Math.Abs(Math.IEEERemainder(angle, Math.PI / 2)) < 1e-6;
        return square ? Edit.Snap(end2) : new Vec2(Math.Round(end2.X * 1000) / 1000, Math.Round(end2.Z * 1000) / 1000);
    }

    // ---- Commits -----------------------------------------------------------------------------

    bool Commit(BuildingResult<HouseholdModel> result, string message, string? pieceId = null)
    {
        if (result.Ok && BuildLife.OutsideLot(result.Value, _session.Model)) { Toast("Stay within your own lot"); return false; }
        var applied = Hearth.Core.Building.Play.ApplyEdit(_session, result, Purse());
        if (!applied.Ok)
        {
            Toast(Said(applied.Issues, "; "));
            return false;
        }
        Sync(message, pieceId);
        return true;
    }

    /// <summary>Every id in the house, and the prefixes of the walls a room tool made (`room-3` of `room-3-south`).</summary>
    HashSet<string> TakenIds()
    {
        var model = _session.Model;
        var ids = new HashSet<string>();
        IEnumerable<string> all = model.Walls.Select((x) => x.Id)
            .Concat(model.Openings.Select((x) => x.Id))
            .Concat(model.Furniture.Select((x) => x.Id))
            .Concat(model.Stairs.Select((x) => x.Id))
            .Concat(model.Roofs.Select((x) => x.Id))
            .Concat((model.Floors ?? new()).Select((x) => x.Id))
            .Concat((model.Terrain ?? new()).Select((x) => x.Id))
            .Concat((model.Addresses ?? new()).Select((x) => x.Id))
            .Concat((model.Yard?.Paths ?? new()).Select((x) => x.Id))
            .Concat((model.Yard?.Rails ?? new()).Select((x) => x.Id))
            .Concat((model.Yard?.Fences ?? new()).Select((x) => x.Id))
            .Concat((model.Yard?.Hedges ?? new()).Select((x) => x.Id));
        foreach (var id in all)
        {
            ids.Add(id);
            var cut = id.LastIndexOf('-');
            if (cut > 0) ids.Add(id[..cut]);
        }
        return ids;
    }

    /// <summary>A fresh id (a loaded save already holds wall-1: the counter steps past whatever is taken). Peeking does not use it up.</summary>
    string NextId(string prefix, bool peek = false)
    {
        var taken = TakenIds();
        var serial = _serial;
        var id = $"{prefix}-{serial++}";
        while (taken.Contains(id)) id = $"{prefix}-{serial++}";
        if (!peek) _serial = serial;
        return id;
    }

    sealed record CheckedPiece(HouseholdModel Model, double Revision, Card Card, Vec2 Position,
        double Yaw, int Level, Proposal Proposal)
    {
        public bool Matches(HouseholdModel model, double revision, Card card, Vec2 point, double yaw, int level, string id) =>
            ReferenceEquals(Model, model) && Revision == revision && ReferenceEquals(Card, card) &&
            Position == point && Yaw == yaw && Level == level && Proposal.NewPieceId == id;
    }
    CheckedPiece? _checkedPiece;
    ulong? _recheckAfter;

    /// <summary>A piece's price: its shelf card's, or the kind's.</summary>
    static double PriceOf(Card card) => card.Price > 0 ? card.Price : Cost.FurniturePrice(card.Kind!);

    /// <summary>
    /// The edit a placing tool makes at <paramref name="point"/> (with the drawn start, for a run),
    /// checked by the core but not applied: the ghost shows it and a click applies it.
    /// </summary>
    Proposal? Propose(Card card, Vec2 point, BuildRay ray, bool peek)
    {
        var model = _session.Model;
        if (card.Kind != null)
        {
            var id = NextId(card.Kind, peek);
            if (!peek && _checkedPiece is { } check &&
                check.Matches(model, _world.BuildRevision, card, point, _yaw, _level, id))
                return check.Proposal;
            var piece = new FurniturePiece
            {
                Id = id,
                Kind = card.Kind,
                Position = point,
                Rotation = _yaw,
                Footprint = card.Footprint ?? new Footprint(0.8, 0.6),
                Catalog = card.Catalog,
                // A kit piece starts oak; a Sculta prop starts as it was authored until a swatch is picked.
                Finish = card.Kind == "prop" ? null : "oak",
                Story = _level,
                Paid = PriceOf(card),
            };
            var added = Validate.TryAddFurniture(model, piece);
            var joinable = card.Kind is "counter" or "seat" or "bench" or "sofa";
            var joined = added.Ok && joinable ? Revise.TryJoinNeighbors(added.Value, piece.Id) : added;
            var placement = new Proposal(joined.Ok ? joined : added, PriceOf(card), card.Label, $"{card.Label} placed", piece.Id);
            if (peek && placement.Result.Ok)
                _checkedPiece = new CheckedPiece(model, _world.BuildRevision, card, point, _yaw, _level, placement);
            return placement;
        }
        switch (card.Tool)
        {
            case "stairs":
            {
                if (_level >= Stories.MAX_STORY)
                    return new Proposal(Model.Fail("story", "The third story is the top. Place the stair on the floor below."), Cost.StairPrice(), "Stair", "");
                var from = _level;
                var to = from + 1;
                var usesFloors = (model.Floors ?? new()).Any((floor) => Stories.StoryOf(floor.Story) == from || Stories.StoryOf(floor.Story) == to);
                var rise = usesFloors ? Math.Abs(Stories.CanonicalFloorY(to) - Stories.CanonicalFloorY(from)) : Stories.FlightRise(from, to, Stories.GroundWallTop(model));
                var stair = new StairRun
                {
                    Id = NextId("stair", peek),
                    Position = point,
                    Rotation = _yaw,
                    Width = 1,
                    Run = 3.2,
                    Rise = rise,
                    Steps = Stories.FlightSteps(rise),
                    Form = "straight",
                    Direction = "up",
                    Story = from,
                    Paid = Cost.StairPrice(),
                };
                var added = Validate.TryAddStair(model, stair);
                var result = added.Ok && !usesFloors ? Model.Ok(Stories.RaiseForStair(added.Value)) : added;
                return new Proposal(result, Cost.StairPrice(), "Stair", usesFloors ? "Stair connects the floors" : "Stair opens a story", stair.Id);
            }
            case "door":
            case "window":
            {
                var door = card.Tool == "door";
                if (Edit.HitWall(model, ray, _level) is not { } hit) return null;
                var opening = Joinery.Card(card.Id).Make(NextId(card.Tool, peek), hit.WallId, hit.Along);
                return new Proposal(Validate.TryAddOpening(model, opening), Cost.OpeningPrice(opening.Kind), card.Label, door ? "Door placed" : "Window placed", opening.Id);
            }
        }
        if (_draft is not { } start || !Drawing(card)) return null;
        switch (card.Tool)
        {
            case "wall":
            {
                var wall = new WallSegment { Id = NextId("wall", peek), A = start, B = point, Thickness = 0.22, Height = _runHeight, Exterior = "clapboard", Interior = "plaster", Story = _level, Paid = 0 };
                wall.Paid = Cost.WallPrice(wall);
                var added = Validate.TryAddWall(model, wall);
                return new Proposal(added.Ok ? Model.Ok(Stories.CoverClosedRooms(added.Value)) : added, wall.Paid ?? 0, $"Wall {Geom.Dist(start, point):0.##} m", "Wall placed", wall.Id);
            }
            case "room":
            {
                var id = NextId("room", peek);
                var added = Validate.TryAddRoom(model, id, start, point, _runHeight, _level);
                var price = 2 * (Cost.WallPrice(start, new Vec2(point.X, start.Z)) + Cost.WallPrice(start, new Vec2(start.X, point.Z)));
                var label = $"Room {Math.Abs(point.X - start.X):0.##} × {Math.Abs(point.Z - start.Z):0.##} m";
                if (!added.Ok) return new Proposal(added, price, label, "", id);
                var cursor = added.Value;
                foreach (var wall in cursor.Walls.Where((w) => w.Id.StartsWith($"{id}-")))
                {
                    wall.Story = _level;
                    wall.Paid ??= Cost.WallPrice(wall);
                }
                return new Proposal(Model.Ok(Stories.CoverClosedRooms(cursor)), price, label, "Room closed", id);
            }
            case "slab":
            {
                var span = new FloorSpan { Id = NextId("floor", peek), A = start, B = point, Story = _level, Finish = "oak", Paid = 0 };
                span.Paid = Cost.FloorPrice(span);
                var said = _level == 0 ? "Ground floor placed" : _level == 1 ? "Second floor placed" : "Third floor placed";
                return new Proposal(Validate.TryAddFloor(model, span), span.Paid ?? 0, $"Floor {Math.Abs(point.X - start.X):0.##} × {Math.Abs(point.Z - start.Z):0.##} m", said, span.Id);
            }
            case "roof":
            {
                var roof = new RoofSpan { Id = NextId("roof", peek), A = start, B = point, Depth = 4, Rise = 1.2, Eave = (Math.Max(0, _level) + 1) * 2.4, Story = Math.Max(0, _level), Covering = "shingle", Form = "gable", Paid = 0 };
                roof.Paid = Cost.RoofPrice(roof);
                return new Proposal(Validate.TryAddRoof(model, roof), roof.Paid ?? 0, $"Roof {Geom.Dist(start, point):0.##} m", "Roof placed", roof.Id);
            }
            case "path":
            case "rail":
            case "picket":
            case "wood-fence":
            case "hedge":
            {
                var id = NextId(card.Tool, peek);
                bool City(Vec2 local) => BuildLife.OnSharedLane(BuildLife.ToCity(model, local));
                var kind = card.Tool == "picket" ? "picket" : "wood";
                var (result, price) = card.Tool switch
                {
                    "path" => (Revise.TryAddPath(model, new YardPath { Id = id, A = start, B = point, Width = 0.9, Paid = Cost.PathPrice() }, City), Cost.PathPrice()),
                    "rail" => (Revise.TryAddRail(model, new YardRail { Id = id, A = start, B = point, Paid = Cost.RailPrice() }, City), Cost.RailPrice()),
                    "hedge" => (Revise.TryAddHedge(model, new YardHedge { Id = id, A = start, B = point, Paid = Cost.HedgePrice() }, City), Cost.HedgePrice()),
                    _ => (Revise.TryAddFence(model, new YardFence { Id = id, A = start, B = point, Kind = kind, Paid = Cost.FencePrice(kind) }, City), Cost.FencePrice(kind)),
                };
                var said = card.Tool switch { "path" => "Path laid", "rail" => "Rail set", "hedge" => "Hedge planted", "picket" => "Picket fence set", _ => "Wood fence set" };
                return new Proposal(result, price, $"{card.Label} {Geom.Dist(start, point):0.##} m", said, id);
            }
        }
        return null;
    }

    /// <summary>One click of a placing tool (build-mode.ts place).</summary>
    void Place(Card card, Vec2 point, BuildRay ray)
    {
        var model = _session.Model;
        var wallHit = Edit.HitWall(model, ray);
        if (card.Tool == "wall-height")
        {
            if (card.RunHeight is { } h) _runHeight = h;
            if (Edit.HitWall(model, ray, _level) is not { } onStory)
            {
                Toast("Click a wall on this story");
                return;
            }
            Commit(Validate.TrySetWallRunHeight(model, onStory.WallId, _runHeight), $"Wall is {_runHeight} m");
            return;
        }
        if (card.Tool is "door" or "window" && wallHit != null)
        {
            var existing = Edit.OpeningAt(model, wallHit.WallId, wallHit.Along);
            var kind = card.Tool == "door" ? "door" : "window";
            if (existing != null && existing.Kind == kind)
            {
                var design = Joinery.Card(card.Id);
                var next = Model.CloneModel(model);
                next.Openings.RemoveAll(o => o.Id == existing.Id);
                var changed = design.Make(existing.Id, existing.WallId, existing.Along + existing.Width / 2);
                changed.Paid = existing.Paid;
                changed.Transferred = existing.Transferred;
                Commit(Validate.TryAddOpening(next, changed), "Opening changed");
                return;
            }
        }
        if (card.Tool == "roof")
        {
            var existing = Edit.RoofAt(model, point);
            var onStory = existing != null && Stories.StoryOf(existing.Story) == _level ? existing : null;
            if (card.Form != null || card.Color != null || card.Covering != null)
            {
                if (!model.Roofs.Any((roof) => Stories.StoryOf(roof.Story) == _level))
                {
                    Toast("This story has no roof");
                    return;
                }
                if (card.Form != null)
                {
                    var formed = Validate.TrySetStoryRoofForm(model, _level, card.Form);
                    Commit(formed, $"Roof is {card.Form}");
                    return;
                }
                if (card.Color != null)
                {
                    Commit(Validate.TrySetStoryRoofColor(model, _level, card.Color), $"Roof is {card.Label.ToLowerInvariant()}");
                    return;
                }
                Commit(Validate.TrySetStoryRoofCovering(model, _level, card.Covering!), $"Roof is {card.Covering}");
                return;
            }
            if (onStory != null && _draft == null)
            {
                var forms = new[] { "gable", "shed", "hip" };
                var form = forms[(Array.IndexOf(forms, onStory.Form ?? "gable") + 1) % forms.Length];
                var formed = Validate.TrySetRoofForm(model, onStory.Id, form);
                if (!formed.Ok) return;
                Commit(formed, $"Roof is a {form}");
                return;
            }
        }
        if (Drawing(card) && _draft == null)
        {
            _draft = point;
            return;
        }
        if (Propose(card, point, ray, peek: false) is { } proposal)
        {
            _draft = null;
            if (!proposal.Result.Ok)
            {
                Toast(proposal.Reasons(card.Label).Replace("\n", "; "));
                return;
            }
            // A joined run can change its neighbours too. A standalone new
            // piece only needs its own drawing and the props it supports.
            var single = card.Kind != null && proposal.NewPieceId != null &&
                proposal.Result.Value.Furniture.LastOrDefault() is { Join: null } placed && placed.Id == proposal.NewPieceId;
            if (Commit(proposal.Result, proposal.Done, single ? proposal.NewPieceId : null) && card.Kind != null && proposal.NewPieceId != null)
            {
                Settle(proposal.NewPieceId, 0.35f);
                // The next position is checked against the committed model.
                // A second click always runs Propose, even before this refresh.
                _checkedPiece = null;
                _recheckAfter = Engine.GetProcessFrames();
            }
            else PointerMove();
            return;
        }
        switch (card.Tool)
        {
            case "floor":
            {
                if (Edit.RoomAt(model, point) is not { } room) return;
                var named = card.Id.StartsWith("floor-") ? card.Id["floor-".Length..] : "";
                var finish = Validate.FloorFinishes.ContainsKey(named) ? named : Edit.CycleFinish(model.FloorFinishes.TryGetValue(room.Id, out var f) ? f : "oak");
                Commit(Validate.TrySetFloor(model, room.Id, finish), $"Floor is {finish}");
                return;
            }
            case "exterior":
            {
                if (wallHit == null) return;
                var wall = model.Walls.FirstOrDefault((item) => item.Id == wallHit.WallId);
                var finish = Cards.NamedExterior(card.Id) ?? Edit.NextExterior(wall?.Exterior);
                Commit(Validate.TrySetExterior(model, wallHit.WallId, finish), $"Outside is {WallMaterials.WALL_LABEL[finish]}");
                return;
            }
            case "interior":
            {
                if (wallHit == null) return;
                var wall = model.Walls.FirstOrDefault((item) => item.Id == wallHit.WallId);
                var paints = WallMaterials.INTERIOR_PAINTS;
                var finish = Cards.NamedInterior(card.Id) ?? paints[(paints.ToList().IndexOf(wall?.Interior ?? "plaster") + 1) % paints.Count];
                Commit(Revise.TrySetInterior(model, wallHit.WallId, finish), $"Inside is {WallMaterials.WALL_LABEL[finish]}");
                return;
            }
            case "cloth":
            {
                if (Edit.FurnitureAt(model, point, _level) is not { } piece) return;
                // Cycle the piece's own swatches (all of them for a piece off no shelf).
                // The piece's authored colours are one of the round.
                var cloths = PieceSwatches(piece).Select((s) => s.Id).Prepend(Swatches.ORIGINAL).ToArray();
                var finish = cloths[(Array.IndexOf(cloths, piece.Finish ?? Swatches.ORIGINAL) + 1) % cloths.Length];
                Commit(Revise.TrySetPieceFinish(model, piece.Id, finish), Swatches.Of(finish) is { } worn ? $"Piece is {worn.Label.ToLowerInvariant()}" : "Piece is as it came");
                return;
            }
            case "foundation":
            {
                double? height = model.Foundation is { IsCleared: false, Height: > 0 } ? null : 0.4;
                var result = Revise.TrySetFoundation(model, height);
                if (result.Ok && result.Value.Foundation is { IsCleared: false } pad && model.Foundation is not { IsCleared: false }) pad.Paid = Cost.MARKS.foundation;
                Commit(result, height != null ? "House lifted" : "Foundation removed");
                return;
            }
            case "plant":
            {
                var result = Revise.TrySetPlant(model, model.Yard?.Plant == "lawn" ? "herb" : "lawn");
                if (result.Ok && result.Value.Yard != null && model.Yard?.Plant == null) result.Value.Yard.PlantPaid = Cost.MARKS.plant;
                Commit(result, "Yard planted");
                return;
            }
            case "terrain":
            {
                var city = BuildLife.ToCity(model, point);
                var height = _ground == "dip" ? -0.7 : _ground == "terrace" ? 0.28 : 1.1;
                Commit(Revise.TryAddTerrain(model, new TerrainPatch { Id = NextId("ground"), Kind = _ground, X = city.X, Z = city.Z, Radius = 3.2, Height = height, Paid = Cost.MARKS.terrain }), $"Ground {_ground}");
                return;
            }
            case "address":
            {
                var city = BuildLife.ToCity(model, point);
                Commit(Revise.TryClaimAddress(model, new AddressClaim { Id = NextId("address"), Name = "New address", X = city.X, Z = city.Z, Paid = Cost.MARKS.address }, BuildLife.AddressRefusal), "Address claimed");
                return;
            }
            case "copy":
            {
                if (Edit.RoomAt(model, point) is not { } room) return;
                Commit(Revise.TryCopyRoom(model, room.Id), "Room copied");
                return;
            }
            case "erase":
                Erase(point, wallHit);
                return;
        }
    }

    void Erase(Vec2 point, WallHit? wallHit)
    {
        var model = _session.Model;
        if (Edit.FurnitureAt(model, point, _level) is { } piece)
        {
            Commit(Validate.TryRemoveFurniture(model, piece.Id), "Removed");
            return;
        }
        if (Edit.StairAt(model, point) is { } stair)
        {
            Commit(Validate.TryRemoveStair(model, stair.Id), "Stair removed");
            return;
        }
        if (wallHit == null && Edit.FloorAt(model, point, _level) is { } floor)
        {
            Commit(Validate.TryRemoveFloor(model, floor.Id), "Floor removed");
            return;
        }
        if (wallHit == null && Edit.RoofAt(model, point) is { } roof && _walls == "up")
        {
            Commit(Validate.TryRemoveRoof(model, roof.Id), "Roof removed");
            return;
        }
        if (wallHit != null)
        {
            if (Edit.OpeningAt(model, wallHit.WallId, wallHit.Along) is { } opening)
            {
                Commit(Validate.TryRemoveOpening(model, opening.Id), "Opening removed");
                return;
            }
            Commit(Validate.TryRemoveWall(model, wallHit.WallId), "Wall removed");
            return;
        }
        if (_level == 0) Commit(Revise.TryEraseYard(model, point), "Ground cleared");
    }

    void Turn(Vec2 point)
    {
        var model = _session.Model;
        if (Edit.FurnitureAt(model, point, _level) is { } piece)
        {
            _selected = ("furniture", piece.Id);
            if (Commit(Revise.TryTurnFurniture(model, piece.Id, piece.Rotation + Math.PI / 2), "Turned")) Settle(piece.Id, 0.12f);
            return;
        }
        if (Edit.StairAt(model, point) is { } stair)
        {
            _selected = ("stair", stair.Id);
            Commit(Revise.TryTurnStair(model, stair.Id, stair.Rotation + Math.PI / 2), "Turned");
            return;
        }
        _yaw += Math.PI / 2;
        Toast("The next piece is turned");
    }

    // ---- Moving ------------------------------------------------------------------------------

    void BeginMove(Vec2 point, BuildRay ray)
    {
        var model = _session.Model;
        var wallHit = Edit.HitWall(model, ray, _level);
        if (wallHit != null && Edit.OpeningAt(model, wallHit.WallId, wallHit.Along) is { } opening)
        {
            var origin = Model.CloneModel(model);
            _drag = new Drag { Origin = origin, Apply = (at) => Revise.TryMoveOpeningAlong(origin, opening.Id, Math.Max(0.2, ProjectAlong(origin, opening.WallId, at))) };
            return;
        }
        if (!BeginDrag(point)) Toast("Nothing there to move");
    }

    bool BeginDrag(Vec2 point)
    {
        var model = _session.Model;
        if (Edit.FurnitureAt(model, point, _level) is { } furn)
        {
            var origin = Model.CloneModel(model);
            _selected = ("furniture", furn.Id);
            _drag = new Drag { Origin = origin, PieceId = furn.Id, Apply = (at) => Revise.TryMoveFurniture(origin, furn.Id, at, furn.Rotation) };
            return true;
        }
        if (Edit.StairAt(model, point) is { } stair)
        {
            var origin = Model.CloneModel(model);
            _selected = ("stair", stair.Id);
            _drag = new Drag { Origin = origin, Apply = (at) => Revise.TryMoveStair(origin, stair.Id, at, stair.Rotation) };
            return true;
        }
        // A piece the house came with (the bed, the desk, the bath) is not a household piece: say so,
        // rather than grabbing a wall end behind it or doing nothing.
        var city = BuildLife.ToCity(model, point);
        var fixedPiece = _world.Objects.FirstOrDefault((obj) =>
            obj.Block != null && (obj.Story ?? 0) == _level && !obj.Id.StartsWith("raised-") && !Builtins.Governed(model, obj.Id) &&
            Math.Abs(city.X - obj.X) <= obj.Block.Sx / 2 + 0.05 && Math.Abs(city.Z - obj.Z) <= obj.Block.Sz / 2 + 0.05);
        if (fixedPiece != null)
        {
            Toast($"The {fixedPiece.Label.ToLowerInvariant()} came with the house and can't be moved");
            return true;
        }
        (string Id, string End, double Distance)? nearest = null;
        foreach (var wall in model.Walls)
        {
            if (Stories.StoryOf(wall.Story) != _level) continue;
            foreach (var (end, at) in new[] { ("a", wall.A), ("b", wall.B) })
            {
                var distance = Geom.Dist(at, point);
                if (distance < 0.45 && (nearest == null || distance < nearest.Value.Distance)) nearest = (wall.Id, end, distance);
            }
        }
        if (nearest is { } near)
        {
            var origin = Model.CloneModel(model);
            _drag = new Drag { Origin = origin, Apply = (at) => Revise.TryMoveWallEnd(origin, near.Id, near.End, at) };
            return true;
        }
        return false;
    }

    /// <summary>Move a dragged piece to <paramref name="point"/>. False when the move is refused (its reason is kept for the tooltip).</summary>
    bool ApplyDragPoint(Vec2 point)
    {
        if (_drag == null) return false;
        var moved = _drag.Apply(point);
        if (moved.Ok && BuildLife.OutsideLot(moved.Value, _drag.Origin)) moved = Model.Fail("lot", "Stay within your own lot");
        if (!moved.Ok)
        {
            _drag.Refusal = Said(moved.Issues, "; ");
            _hud.Tip(_drag.Refusal, false);
            return false;
        }
        _drag.Refusal = null;
        _hud.Tip(null, true);
        _drag.Previewed = true;
        _session.Replace(moved.Value);
        return true;
    }

    void ReleaseDrag()
    {
        if (_drag == null) return;
        var (had, last) = _dragMoves.Take();
        if (had) ApplyDragPoint(last);
        var piece = _drag.PieceId;
        if (!_drag.Previewed)
        {
            // A click changes only the selection. No geometry, money or paths changed.
            DropDrag();
            _hud.Tip(null, true);
            _hud.Paint();
            return;
        }
        var final = Model.CloneModel(_session.Model);
        _session.Replace(_drag.Origin);
        if (SameModel(_drag.Origin, final))
        {
            // Only picked, not moved: nothing to pay, undo or say.
            DropDrag();
            _hud.Tip(null, true);
            Sync();
            return;
        }
        var moved = Hearth.Core.Building.Play.ApplyEdit(_session, Model.Ok(final), Purse());
        DropDrag();
        _hud.Tip(null, true);
        if (!moved.Ok)
        {
            Toast(Said(moved.Issues, "; "));
            Sync();
            return;
        }
        Sync("Moved", piece);
        if (piece != null) Settle(piece, 0.22f);
    }

    void DropDrag()
    {
        _dragMoves?.Cancel();
        _drag = null;
    }

    static double ProjectAlong(HouseholdModel model, string wallId, Vec2 point)
    {
        var wall = model.Walls.FirstOrDefault((item) => item.Id == wallId);
        if (wall == null) return 0.2;
        var dx = wall.B.X - wall.A.X;
        var dz = wall.B.Z - wall.A.Z;
        var len = Math.Sqrt(dx * dx + dz * dz);
        if (len < 1e-9) len = 1;
        return ((point.X - wall.A.X) * dx + (point.Z - wall.A.Z) * dz) / len;
    }

    // ---- Sample and finish -------------------------------------------------------------------

    static Sample? ReadSample(HouseholdModel model, BuildRay ray, Vec2 point, double level)
    {
        Color Tone(string finish, string fallback) => Color.FromHtml(Cards.FinishColor.GetValueOrDefault(finish, fallback));
        var piece = Edit.FurnitureAt(model, point, level);
        if (piece?.Finish is { } pf) return new Sample("piece", pf, pf, Tone(pf, "#c4a574"));
        var room = Edit.RoomAt(model, point);
        var wallHit = Edit.HitWall(model, ray);
        if (wallHit != null && wallHit.Y > 0.4)
        {
            var wall = model.Walls.FirstOrDefault((item) => item.Id == wallHit.WallId);
            var exterior = wall?.Exterior ?? "clapboard";
            var interior = wall?.Interior ?? "plaster";
            if (wallHit.Y > 1.2) return new Sample("exterior", exterior, exterior, Tone(exterior, "#e4d0bc"));
            return new Sample("interior", interior, interior, Tone(interior, "#efe6d8"));
        }
        if (room != null)
        {
            var floor = model.FloorFinishes.TryGetValue(room.Id, out var f) ? f : "oak";
            return new Sample("floor", floor, floor, Tone(floor, "#c4922a"));
        }
        return null;
    }

    void ApplySample(Vec2 point, BuildRay ray)
    {
        if (_sample == null)
        {
            Toast("Sample a finish first");
            return;
        }
        var model = _session.Model;
        var wallHit = Edit.HitWall(model, ray);
        switch (_sample.Kind)
        {
            case "floor":
                if (Edit.RoomAt(model, point) is { } room) Commit(Validate.TrySetFloor(model, room.Id, _sample.Finish), _sample.Label);
                return;
            case "exterior" when wallHit != null:
                Commit(Validate.TrySetExterior(model, wallHit.WallId, _sample.Finish), _sample.Label);
                return;
            case "interior" when wallHit != null:
                Commit(Revise.TrySetInterior(model, wallHit.WallId, _sample.Finish), _sample.Label);
                return;
            case "piece":
                if (Edit.FurnitureAt(model, point, _level) is { } piece) Commit(Revise.TrySetPieceFinish(model, piece.Id, _sample.Finish), _sample.Label);
                return;
        }
    }

    // ---- Settling (settle.ts, with a little weight) ------------------------------------------

    readonly Dictionary<string, (float Offset, float Speed)> _settles = new();

    /// <summary>
    /// What draws a piece and the height each node rests at: the household's own node, or the lane's (a bed the house
    /// came with is still the lane file's bed, <see cref="BuiltinDrawing"/>; the bedside lamp is five nodes and a light).
    /// Heights are in the world.
    /// </summary>
    List<(Node3D Node, float Height)> DrawnBy(string pieceId)
    {
        if (Household.Pieces.TryGetValue(pieceId, out var own) && Household.Rest.TryGetValue(pieceId, out var rest))
            return own.HasMeta("hearth_mount") ? new() : new() { (own, Household.GlobalPosition.Y + rest) };
        return BuiltinDrawing.NodesOf(pieceId).Where((part) => GodotObject.IsInstanceValid(part.Node)).ToList();
    }

    void Raise(string pieceId, float offset)
    {
        foreach (var (node, rest) in DrawnBy(pieceId))
        {
            var at = node.GlobalPosition;
            node.GlobalPosition = new Vector3(at.X, rest + offset, at.Z);
        }
    }

    /// <summary>Drop a piece onto its floor from <paramref name="height"/> on a damped spring.</summary>
    void Settle(string pieceId, float height)
    {
        if (DrawnBy(pieceId).Count == 0) return;
        _settles[pieceId] = (height, 0);
        if (_session.Model.Furniture.FirstOrDefault(p => p.Id == pieceId) is { } surface)
            foreach (var item in Catalog.CarriedBy(_session.Model, surface)) _settles[item.Id] = (height, 0);
        ResumeSettles();
    }

    void ResumeSettles()
    {
        foreach (var (id, s) in _settles.ToArray())
        {
            if (DrawnBy(id).Count == 0) _settles.Remove(id);
            else Raise(id, s.Offset);
        }
    }

    void FinishSettles()
    {
        foreach (var id in _settles.Keys.ToArray()) Raise(id, 0);
        _settles.Clear();
    }

    /// <summary>For checks: what draws the selected piece, how far off its rest it is, and whether it is marked or tinted.</summary>
    public string DrawnLine()
    {
        if (SelectedPiece is not { } piece) return "nothing selected";
        var parts = DrawnBy(piece.Id);
        var tinted = parts.SelectMany((part) => BuildKit.Meshes(part.Node)).Where((mesh) => mesh.Mesh != null)
            .Count((mesh) => Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Any((i) => mesh.GetSurfaceOverrideMaterial(i) != null));
        return $"{piece.Id} finish {piece.Finish ?? "original"}: " +
            string.Join(", ", parts.Select((part) => $"{part.Node.Name} at {part.Node.GlobalPosition} ({part.Node.GlobalPosition.Y - part.Height:+0.000;-0.000;0} off rest)")) +
            $"; {_marks.Count} meshes marked, {tinted} with their own surface material";
    }

    // ---- The selected piece's mark -------------------------------------------------------------

    /// <summary>The piece marked now, and what each of its meshes had for an overlay before.</summary>
    string? _marked;
    readonly List<(GeometryInstance3D Mesh, Material? Was)> _marks = new();
    static ShaderMaterial? _markMaterial;

    /// <summary>A gold edge round the selected piece, and a little warmth where its sides turn away.</summary>
    static ShaderMaterial MarkMaterial => _markMaterial ??= new ShaderMaterial
    {
        Shader = new Shader
        {
            Code = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, shadows_disabled;
void fragment() {
	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 1.6);
	ALBEDO = vec3(1.0, 0.62, 0.18);
	// (Only at the turning edges: over the faces it made a navy bed look brown while its colour was being picked.)
	ALPHA = 0.35 * rim * rim;
}
",
        },
        // And an edge round it, the piece's own back faces swollen a little and drawn behind it.
        NextPass = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"
shader_type spatial;
render_mode unshaded, cull_front, shadows_disabled;
void vertex() {
	vec3 world = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz) * 0.022;
	VERTEX += (inverse(MODEL_MATRIX) * vec4(world, 0.0)).xyz;
}
void fragment() { ALBEDO = vec3(1.0, 0.55, 0.08); }
",
            },
        },
    };

    void ClearMark()
    {
        foreach (var (mesh, was) in _marks)
            if (GodotObject.IsInstanceValid(mesh)) mesh.MaterialOverlay = was;
        _marks.Clear();
        _marked = null;
    }

    /// <summary>Wash the selected piece (one placed or one the house came with) so it is plain which one the swatches and keys are for.</summary>
    void MarkSelected()
    {
        var id = SelectedPiece?.Id ?? "";
        if (id == _marked) return;
        ClearMark();
        _marked = id;
        if (id == "") return;
        var nodes = Household.Pieces.TryGetValue(id, out var own) ? new List<Node3D> { own } : BuiltinDrawing.NodesOf(id).Select((part) => part.Node).ToList();
        foreach (var node in nodes)
        {
            foreach (var mesh in BuildKit.Walk(node).OfType<GeometryInstance3D>())
            {
                _marks.Add((mesh, mesh.MaterialOverlay));
                mesh.MaterialOverlay = MarkMaterial;
            }
        }
    }

    void StepSettles(float dt)
    {
        if (_settles.Count == 0) return;
        const float stiffness = 260f, damping = 15f;
        var steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.005f));
        var h = dt / steps;
        foreach (var (id, start) in _settles.ToArray())
        {
            var (x, v) = start;
            for (var i = 0; i < steps; i++)
            {
                v += (-stiffness * x - damping * v) * h;
                x += v * h;
            }
            if (Mathf.Abs(x) < 0.0008f && Mathf.Abs(v) < 0.01f)
            {
                x = 0;
                _settles.Remove(id);
            }
            else _settles[id] = (x, v);
            Raise(id, x);
        }
    }
}
