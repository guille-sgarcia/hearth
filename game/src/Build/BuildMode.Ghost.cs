using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Hud.Cloth;
using BuildRay = Hearth.Core.Building.Ray;

namespace Hearth.Build;

public partial class BuildMode
{
    Node3D? _ghost;
    Node3D? _footprintGuide;
    string _ghostKey = "";
    bool _ghostOk = true;
    Vec2? _ghostPoint;
    BuildRay? _ghostRay;
    Vector2 _ghostScreen;

    static StandardMaterial3D? _okRunMaterial, _badGhostMaterial;
    static StandardMaterial3D? _stitchOk, _stitchBad, _hatchBad;

    static StandardMaterial3D OkRunMaterial() => _okRunMaterial ??= new()
    {
        AlbedoColor = new Color(Kit.Butter, 0.55f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        RenderPriority = 1,
    };

    /// <summary>Blocked ghost: 78% opacity, cool desaturated tone (design section 12 / s6-blocked).</summary>
    static StandardMaterial3D BadGhostMaterial() => _badGhostMaterial ??= new()
    {
        AlbedoColor = new Color(0.68f, 0.72f, 0.76f, 0.78f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        RenderPriority = 1,
    };

    static StandardMaterial3D StitchMaterial(bool ok)
    {
        StandardMaterial3D Make(Color tint) => new()
        {
            AlbedoTexture = Kit.Picture("thread/stitch"),
            AlbedoColor = tint,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
            RenderPriority = 2,
        };
        return ok ? _stitchOk ??= Make(Kit.BarPaper) : _stitchBad ??= Make(Kit.Low);
    }

    static StandardMaterial3D HatchMaterial() => _hatchBad ??= new()
    {
        AlbedoTexture = Kit.Picture("marks/hatch"),
        AlbedoColor = new Color(Kit.Low, 0.55f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        RenderPriority = 1,
    };

    void ClearGhost()
    {
        if (_ghost != null && GodotObject.IsInstanceValid(_ghost))
        {
            _ghostRoot.RemoveChild(_ghost);
            _ghost.QueueFree();
        }
        ClearFootprintGuide();
        _ghost = null;
        _ghostKey = "";
        _ghostPoint = null;
        _ghostRay = null;
        _checks?.Cancel();
        if (_hand == "place") Slip = null;
        _hud?.Tip(null, true);
    }

    void ClearFootprintGuide()
    {
        if (_footprintGuide != null && GodotObject.IsInstanceValid(_footprintGuide))
        {
            _ghostRoot.RemoveChild(_footprintGuide);
            _footprintGuide.QueueFree();
        }
        _footprintGuide = null;
    }

    /// <summary>Use <paramref name="key"/>'s ghost, making it with <paramref name="make"/> when the key changes.</summary>
    Node3D? Ghost(string key, Func<Node3D?> make)
    {
        if (_ghost != null && _ghostKey == key) return _ghost;
        ClearGhost();
        var node = make();
        if (node == null) return null;
        node.Name = "Ghost";
        _ghost = node;
        _ghostKey = key;
        _ghostRoot.AddChild(node);
        ApplyGhostLook();
        return node;
    }

    void ApplyGhostFinish()
    {
        if (_tool?.Kind == null || _ghost == null) return;
        // Rebuild the piece ghost cleanly so surface overrides match the new finish.
        var pos = _ghost.Position;
        var rot = _ghost.Rotation;
        var stem = HouseholdView.StemOf(_tool.Kind, _tool.Catalog);
        _ghostRoot.RemoveChild(_ghost);
        _ghost.QueueFree();
        _ghost = BuildKit.Shared.Make(stem) ?? BuildKit.Shared.Make("table");
        if (_ghost == null) return;
        _ghost.Name = "Ghost";
        _ghost.Position = pos;
        _ghost.Rotation = rot;
        _ghostRoot.AddChild(_ghost);
        ApplyGhostLook();
    }

    void ApplyGhostLook()
    {
        if (_ghost == null) return;
        var isRun = _ghostKey.StartsWith("run:");
        if (_tool?.Kind != null && _ghostOk)
        {
            var finish = _previewFinish ?? (_tool.Kind == "prop" ? null : "oak");
            if (finish != null)
            {
                if (_tool.Kind == "prop") HouseholdView.TintProp(_ghost, finish);
                else HouseholdView.TintPiece(_ghost, finish);
            }
        }
        foreach (var n in BuildKit.Walk(_ghost))
        {
            if (n is not GeometryInstance3D g) continue;
            g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            if (!_ghostOk) g.MaterialOverride = BadGhostMaterial();
            else if (isRun) g.MaterialOverride = OkRunMaterial();
            else g.MaterialOverride = null;
        }
    }

    void UpdateFootprintGuide(Vec2 center, double width, double depth, double yaw, bool ok)
    {
        ClearFootprintGuide();
        var guide = new Node3D { Name = "FootprintGuide" };
        var floorY = (float)Stories.FinishedFloorY(_level, Stories.GroundWallTop(_session.Model)) + 0.018f;
        guide.Position = new Vector3((float)center.X, floorY, (float)center.Z);
        guide.Rotation = new Vector3(0, (float)yaw, 0);

        float pad = 0.14f;
        float w = (float)width + pad * 2;
        float d = (float)depth + pad * 2;
        float border = 0.045f;
        var stitchMat = StitchMaterial(ok);

        void Strip(float px, float pz, float sx, float sz, bool alongX)
        {
            var mesh = new QuadMesh { Size = new Vector2(sx, sz), Orientation = PlaneMesh.OrientationEnum.Y };
            var mat = (StandardMaterial3D)stitchMat.Duplicate();
            mat.Uv1Scale = alongX ? new Vector3(Mathf.Max(1f, sx * 3.5f), 1f, 1f) : new Vector3(1f, Mathf.Max(1f, sz * 3.5f), 1f);
            guide.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = mat,
                Position = new Vector3(px, 0, pz),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        Strip(0, -d / 2, w, border, true);
        Strip(0, d / 2, w, border, true);
        Strip(-w / 2, 0, border, d, false);
        Strip(w / 2, 0, border, d, false);

        if (!ok)
        {
            var hatch = (StandardMaterial3D)HatchMaterial().Duplicate();
            hatch.Uv1Scale = new Vector3(Mathf.Max(1f, w * 2.2f), Mathf.Max(1f, d * 2.2f), 1f);
            guide.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(w, d), Orientation = PlaneMesh.OrientationEnum.Y },
                MaterialOverride = hatch,
                Position = new Vector3(0, -0.004f, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        _footprintGuide = guide;
        _ghostRoot.AddChild(guide);
    }

    float Lift(int level) => (float)Stories.StoryBaseY(level, Stories.GroundWallTop(_session.Model));

    /// <summary>
    /// Move the ghost under the pointer at once, and queue the core's check of the spot (at most every
    /// <see cref="DragSyncMs"/>): the ghost shows natural look or desaturated 78% + hatch, and the slip updates.
    /// </summary>
    void UpdateGhost(BuildRay? ray)
    {
        if (_hand != "place" || _tool == null || ray is not { } r || FloorPoint(ray) is not { } point)
        {
            ClearGhost();
            return;
        }
        _ghostPoint = point;
        _ghostRay = r;
        _ghostScreen = _mouse;
        var card = _tool;
        var model = _session.Model;
        if (card.Kind != null)
        {
            var stem = HouseholdView.StemOf(card.Kind, card.Catalog);
            var node = Ghost($"piece:{stem}:{_previewFinish ?? "orig"}", () => BuildKit.Shared.Make(stem) ?? BuildKit.Shared.Make("table"));
            if (node == null) return;
            node.Rotation = new Vector3(0, (float)_yaw, 0);
            var depth = card.Footprint?.Depth ?? 0.6;
            node.Position = HouseholdView.RestOf(node, card.Kind, card.Catalog, depth, _yaw, point.X, point.Z, _level, model);
            var fp = card.Footprint ?? new Footprint(0.8, 0.6);
            UpdateFootprintGuide(point, fp.Width, fp.Depth, _yaw, _ghostOk);
        }
        else if (card.Tool == "stairs")
        {
            var key = $"stair:{_level}:{_yaw:0.000}";
            var lower = (float)Stories.StorySurfaceY(model, _level);
            var upper = (float)Stories.StorySurfaceY(model, _level + 1);
            var steps = Stories.FlightSteps(Math.Abs(upper - lower));
            var node = Ghost(key, () => HouseholdView.StairMesh(new StairRun { Id = "ghost", Width = 1, Run = 3.2, Steps = steps, Rotation = _yaw, Story = _level }, lower, upper));
            if (node == null) return;
            node.Position = new Vector3((float)point.X, lower, (float)point.Z);
            UpdateFootprintGuide(point, 1.0, 3.2, _yaw, _ghostOk);
        }
        else if (card.Tool is "door" or "window")
        {
            ClearFootprintGuide();
            if (Edit.HitWall(model, r, _level) is not { } hit || model.Walls.FirstOrDefault((w) => w.Id == hit.WallId) is not { } wall)
            {
                ClearGhost();
                _hud.Tip("Point at a wall on this story", false);
                return;
            }
            var door = card.Tool == "door";
            var design = Joinery.Card(card.Id);
            var node = Ghost(card.Id, () => HouseholdView.JoineryMesh(BuildKit.Shared, card.Tool, design.Style));
            if (node == null) return;
            var along = Math.Max(0.2, hit.Along - design.Width / 2);
            var length = Math.Max(1e-6, Geom.Dist(wall.A, wall.B));
            node.Position = new Vector3((float)(wall.A.X + (wall.B.X - wall.A.X) * along / length), (float)design.Sill + Lift(_level), (float)(wall.A.Z + (wall.B.Z - wall.A.Z) * along / length));
            node.Rotation = new Vector3(0, HouseholdView.WallYaw(wall.A, wall.B), 0);
            node.Scale = new Vector3((float)design.Width, (float)design.Height / (door ? BuildKit.DoorHeight : 1), (float)wall.Thickness / BuildKit.WallThickness * 1.15f);
        }
        else if (Drawing(card))
        {
            ClearFootprintGuide();
            var end = _draft != null ? DrawEnd(r, point) : point;
            var start = _draft ?? point;
            var node = Ghost("run:" + card.Tool, () => new Node3D());
            if (node == null) return;
            foreach (var child in node.GetChildren())
            {
                node.RemoveChild(child);
                child.QueueFree();
            }
            var floor = _level > 0 ? (float)Stories.CanonicalFloorY(_level) : 0f;
            switch (card.Tool)
            {
                case "wall":
                    node.AddChild(Bar(start, end, Lift(_level), (float)_runHeight, 0.22f));
                    break;
                case "room":
                    var b = new Vec2(end.X, start.Z);
                    var d = new Vec2(start.X, end.Z);
                    foreach (var (a, c) in new[] { (start, b), (b, end), (end, d), (d, start) }) node.AddChild(Bar(a, c, Lift(_level), (float)_runHeight, 0.22f));
                    break;
                case "slab":
                    node.AddChild(Plate(start, end, floor - 0.18f, floor + 0.02f));
                    break;
                case "roof":
                    if (Geom.Dist(start, end) > 0.3)
                    {
                        var roof = BuildKit.Shared.Make("roof") ?? new Node3D();
                        var length = (float)Geom.Dist(start, end);
                        roof.Position = new Vector3((float)start.X, (float)((Math.Max(0, _level) + 1) * 2.4), (float)start.Z);
                        roof.Rotation = new Vector3(0, HouseholdView.WallYaw(start, end), 0);
                        roof.Scale = new Vector3(length, 1, 1);
                        node.AddChild(roof);
                    }
                    else node.AddChild(Bar(start, new Vec2(start.X + 0.05, start.Z), 0, 2.4f, 0.1f));
                    break;
                default:
                    var height = card.Tool switch { "path" => 0.05f, "hedge" => 0.78f, "rail" => 0.55f, _ => 0.9f };
                    node.AddChild(Bar(start, end, 0, height, card.Tool == "path" ? 0.9f : 0.12f));
                    break;
            }
            ApplyGhostLook();
        }
        else
        {
            ClearGhost();
            _hud.Tip(Hint(card), true);
            return;
        }
        _checks.Push(_mouse);
    }

    /// <summary>A box from a to b (a wall or run being drawn), standing on <paramref name="y"/>.</summary>
    static MeshInstance3D Bar(Vec2 a, Vec2 b, float y, float height, float thickness)
    {
        var length = Mathf.Max(0.05f, (float)Geom.Dist(a, b));
        return new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(length, height, thickness) },
            Position = new Vector3((float)(a.X + b.X) / 2, y + height / 2, (float)(a.Z + b.Z) / 2),
            Rotation = new Vector3(0, HouseholdView.WallYaw(a, b), 0),
        };
    }

    static MeshInstance3D Plate(Vec2 a, Vec2 b, float bottom, float top) => new()
    {
        Mesh = new BoxMesh { Size = new Vector3(Mathf.Max(0.05f, (float)Math.Abs(b.X - a.X)), top - bottom, Mathf.Max(0.05f, (float)Math.Abs(b.Z - a.Z))) },
        Position = new Vector3((float)(a.X + b.X) / 2, (bottom + top) / 2, (float)(a.Z + b.Z) / 2),
    };

    /// <summary>Place the ghost at its last aimed spot (called by the slip's Place button or Enter).</summary>
    public void PlaceFromSlip()
    {
        if (!Active || _hand != "place" || _tool == null || _ghostPoint is not { } p || _ghostRay is not { } r) return;
        Place(_tool, p, r);
    }

    /// <summary>Swatches a shelf card can wear before it is placed.</summary>
    public static List<Swatch> CardSwatches(Card card)
    {
        if (card.Kind == null) return new();
        var entry = Catalog.EntryOf(card.Kind, card.Catalog);
        return Swatches.InGroups(entry?.Swatches);
    }

    void RefreshGhostSlip()
    {
        if (_ghostPoint != null && _ghostRay != null) Check(_ghostScreen);
    }

    /// <summary>The throttled check: ask the core whether the ghost's edit would land, update ghost look and the slip.</summary>
    void Check(Vector2 screen)
    {
        if (!Active || _tool == null || _hand != "place") return;
        var ray = RayAt(screen);
        if (ray is not { } r || FloorPoint(ray) is not { } point) return;
        _ghostPoint = point;
        _ghostRay = r;
        var at = _draft != null && Drawing(_tool) ? DrawEnd(r, point) : point;
        if (Propose(_tool, at, r, peek: true) is not { } proposal)
        {
            Slip = null;
            var perMetre = _tool.Tool == "wall" ? $" · {Cost.MARKS.wallPerMeter:0} marks a metre" : "";
            _hud.Tip(_draft == null && Drawing(_tool) ? $"{_tool.Label}: press and drag{perMetre}" : Hint(_tool), true);
            return;
        }
        var fits = proposal.Result.Ok;
        var price = proposal.Price;
        var have = Money;
        var canPay = price <= 0 || price <= have;
        var ok = fits && canPay;
        string line;
        if (!fits)
        {
            var first = proposal.Result.Issues?.FirstOrDefault();
            line = first != null ? Cards.PlainReason(first, _session.Model, proposal.NewPieceId) : "It can't go here.";
        }
        else if (!canPay) line = $"You need {Math.Ceiling(price - have):0} more marks for this.";
        else if (_tool.Kind != null) line = RoomGainLine(proposal.Result.Value, at, _level, _tool);
        else line = proposal.Label;

        var wasOk = _ghostOk;
        _ghostOk = fits;
        if (_ghost != null && wasOk != _ghostOk) ApplyGhostLook();
        if (_tool.Kind != null && _tool.Footprint is { } fp) UpdateFootprintGuide(point, fp.Width, fp.Depth, _yaw, fits);
        else if (_tool.Tool == "stairs") UpdateFootprintGuide(point, 1.0, 3.2, _yaw, fits);

        var worldPos = _ghost != null && GodotObject.IsInstanceValid(_ghost)
            ? _ghost.GlobalPosition + new Vector3(0, 0.55f, 0)
            : Household.ToGlobal(new Vector3((float)at.X, Lift(_level) + 0.55f, (float)at.Z));
        var dim = _tool.Footprint is { } f ? $"{Math.Max(f.Width, f.Depth):0.##} m" : "";
        var swatches = CardSwatches(_tool);
        Slip = new BuildSlip(
            Title: _tool.Label,
            Fits: fits,
            CanPay: canPay,
            Cost: price,
            Have: have,
            Left: have - price,
            Line: line,
            WorldPos: worldPos,
            Dimension: dim,
            IsPlacing: true,
            Swatches: swatches,
            ActiveFinish: _previewFinish,
            HasOriginal: _tool.Kind == "prop");

        // Keep TipText updated for BuildScript's `print` check without showing an extra floating box over the slip.
        _hud.SetTipSummary(fits && canPay ? $"{proposal.Label}{(price > 0 ? $" · {price:0.#} marks" : "")}" : line, ok);
        _hud.PaintSlip();
    }

    /// <summary>When a placed piece is selected in Move/Turn mode, show its slip with finishes and controls.</summary>
    void UpdateSelectedSlip()
    {
        if (_hand == "place") return;
        var piece = SelectedPiece;
        if (piece == null)
        {
            if (Slip != null) { Slip = null; _hud.PaintSlip(); }
            return;
        }
        var entry = Catalog.EntryOf(piece);
        var title = Hearth.Core.Sim.Builtins.ById(piece.Builtin)?.Label ?? entry?.Label ?? piece.Kind;
        var swatches = PieceSwatches(piece);
        var worldPos = Household.Pieces.TryGetValue(piece.Id, out var node) && GodotObject.IsInstanceValid(node)
            ? node.GlobalPosition + new Vector3(0, 0.55f, 0)
            : Household.ToGlobal(new Vector3((float)piece.Position.X, Lift((int)(piece.Story ?? 0)) + 0.55f, (float)piece.Position.Z));
        var decor = DecorOf(piece);
        var line = decor > 0 ? $"Adds +{decor:0.#} to the room's feeling." : "Placed in this room.";
        var dim = $"{Math.Max(piece.Footprint.Width, piece.Footprint.Depth):0.##} m";
        Slip = new BuildSlip(
            Title: title,
            Fits: true,
            CanPay: true,
            Cost: 0,
            Have: Money,
            Left: Money,
            Line: line,
            WorldPos: worldPos,
            Dimension: dim,
            IsPlacing: false,
            Swatches: swatches,
            ActiveFinish: piece.Finish,
            HasOriginal: swatches.Count > 0 || piece.Finish != null);
        _hud.PaintSlip();
    }

    /// <summary>The hint line for a card.</summary>
    public string Hint(Card? card)
    {
        if (_hand == "move") return "Drag a piece, a stair, a wall end or a door along its wall";
        if (_hand == "sample") return "Click a floor, wall or piece to pick up its finish";
        if (_hand == "finish") return _sample != null ? $"Click to paint {_sample.Label}" : "Sample a finish first";
        if (_hand == "clear") return "Click a piece, stair, opening, floor or wall to take it away";
        if (_hand == "turn") return "Click a piece or stair to turn it";
        return card?.Tool switch
        {
            "slab" => "Drag two corners. Ground, second, and third.",
            "stairs" => "Click a floor. The stair meets the floor above.",
            "wall-height" => "Click a wall on this story. The run changes height.",
            "roof" when card.Form != null || card.Covering != null || card.Color != null => "Click. This story's roof changes.",
            "wall" => "Drag to draw a wall. 15° steps; hold Shift to draw free.",
            "room" => "Drag a rectangle to close a room.",
            "floor" => "Click a room to lay this floor.",
            "exterior" => "Click a wall to change its outside.",
            "interior" => "Click a wall to paint its inside.",
            _ => card?.Label ?? "Place",
        };
    }
}
