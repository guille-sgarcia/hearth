using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using BuildRay = Hearth.Core.Building.Ray;

namespace Hearth.Build;

public partial class BuildMode
{
    Node3D? _ghost;
    int _previewStage;
    string _ghostKey = "";
    bool _ghostOk = true;

    static StandardMaterial3D? _okMaterial, _badMaterial;

    static StandardMaterial3D GhostMaterial(bool ok)
    {
        StandardMaterial3D Make(Color c) => new()
        {
            AlbedoColor = c,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            NoDepthTest = false,
            RenderPriority = 1,
        };
        return ok ? _okMaterial ??= Make(new Color(0.36f, 0.78f, 0.5f, 0.45f)) : _badMaterial ??= Make(new Color(0.9f, 0.32f, 0.24f, 0.5f));
    }

    /// <summary>What the ghost of a piece was last stood up for.</summary>
    (Node3D, HouseholdModel, IReadOnlyList<FieldTerrain>, Vec2, double, int, Card)? _ghostSpot;

    void ClearGhost()
    {
        if (_ghost != null && GodotObject.IsInstanceValid(_ghost))
        {
            _ghostRoot.RemoveChild(_ghost);
            _ghost.QueueFree();
        }
        _previewStage = 0;
        _checkedPiece = null;
        _recheckAfter = null;
        _ghost = null;
        _ghostSpot = null;
        _ghostKey = "";
        _checks?.Cancel();
        _hud?.Tip(null, true);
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
        Paint(node, _ghostOk);
        return node;
    }

    static void Paint(Node3D node, bool ok)
    {
        var material = GhostMaterial(ok);
        foreach (var n in BuildKit.Walk(node))
        {
            if (n is not GeometryInstance3D g) continue;
            g.MaterialOverride = material;
            g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }

    float Lift(int level) => (float)Stories.StoryBaseY(level, Stories.GroundWallTop(_session.Model));

    /// <summary>
    /// Move the ghost under the pointer at once, and queue the core's check of the spot (at most every
    /// <see cref="DragSyncMs"/>): the ghost turns green or red and the tooltip says why and what it costs.
    /// </summary>
    void UpdateGhost(BuildRay? ray)
    {
        if (_hand != "place" || _tool == null || ray is not { } r || FloorPoint(ray) is not { } point)
        {
            ClearGhost();
            return;
        }
        var card = _tool;
        var model = _session.Model;
        if (card.Kind != null)
        {
            var stem = HouseholdView.StemOf(card.Kind, card.Catalog);
            var node = Ghost("piece:" + stem, () => BuildKit.Shared.Make(stem) ?? BuildKit.Shared.Make("table"));
            if (node == null) return;
            // (The pointer moves far more often than the spot it snaps to, and a rug is bent to the ground anew.)
            var spot = (node, model, (IReadOnlyList<FieldTerrain>)_patches, point, _yaw, _level, card);
            if (!spot.Equals(_ghostSpot))
            {
                _ghostSpot = spot;
                node.Rotation = new Vector3(0, (float)_yaw, 0);
                HouseholdView.StandUp(node, model, new FurniturePiece { Id = "ghost", Kind = card.Kind, Catalog = card.Catalog, Position = point, Rotation = _yaw, Story = _level,
                    Footprint = card.Footprint ?? new() { Width = 0.6, Depth = 0.6 } }, _level, _patches);
            }
            Paint(node, _ghostOk);
        }
        else if (card.Tool == "stairs")
        {
            var lower = (float)Stories.StorySurfaceY(model, _level);
            var upper = (float)Stories.StorySurfaceY(model, _level + 1);
            var steps = Stories.FlightSteps(Math.Abs(upper - lower));
            var flight = new StairRun { Id = "ghost", Position = point, Width = 1, Run = 3.2, Steps = steps, Rotation = _yaw, Story = _level };
            var sides = HouseholdView.OpenSides(model, flight);
            var key = $"stair:{_level}:{_yaw:0.000}:{sides}";
            var node = Ghost(key, () => HouseholdView.StairMesh(flight, lower, upper, sides));
            if (node == null) return;
            node.Position = new Vector3((float)point.X, lower, (float)point.Z);
        }
        else if (card.Tool is "door" or "window")
        {
            if (WallUnder(r, _level) is not { } hit || model.Walls.FirstOrDefault((w) => w.Id == hit.WallId) is not { } wall)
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
                    if (_patches.Count == 0) node.AddChild(Bar(start, end, 0, height, card.Tool == "path" ? 0.9f : 0.12f));
                    else
                        foreach (var (from, to) in HouseholdView.Lengths(model, start, end, 0, .04, _patches))
                            node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1, height, card.Tool == "path" ? 0.9f : 0.12f) }, Transform = HouseholdView.Between(from, to).Translated(Vector3.Up * height / 2) });
                    break;
            }
            Paint(node, _ghostOk);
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

    /// <summary>The throttled check: ask the core whether the ghost's edit would land, and colour it.</summary>
    void Check(Vector2 screen)
    {
        if (!Active || _tool == null || _hand != "place") return;
        var ray = RayAt(screen);
        if (ray is not { } r || FloorPoint(ray) is not { } point) return;
        var at = _draft != null && Drawing(_tool) ? DrawEnd(r, point) : point;
        if (Propose(_tool, at, r, peek: true) is not { } proposal)
        {
            var perMetre = _tool.Tool == "wall" ? $" · {Cost.MARKS.wallPerMeter:0} marks a metre" : "";
            _hud.Tip(_draft == null && Drawing(_tool) ? $"{_tool.Label}: press and drag{perMetre}" : Hint(_tool), true);
            return;
        }
        var ok = proposal.Result.Ok;
        var price = proposal.Price;
        string text;
        if (!ok) text = proposal.Reasons(_tool.Label);
        else if (price > 0 && price > Money)
        {
            ok = false;
            text = "The purse cannot cover that";
        }
        else text = proposal.Label;
        text += price > 0 ? $"\n{price:0.#} marks" : "";
        _ghostOk = ok;
        if (_ghost != null) Paint(_ghost, ok);
        _hud.Tip(text, ok);
    }

    /// <summary>The hint line for a card (build-mode.ts paint's hint).</summary>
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
