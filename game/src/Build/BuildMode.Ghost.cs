using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Hud.Glass;
using BuildRay = Hearth.Core.Building.Ray;

namespace Hearth.Build;

public partial class BuildMode
{
    Node3D? _ghost;
    int _previewStage;
    string _ghostKey = "";
    bool _ghostOk = true;
    Vec2? _ghostPoint;
    BuildRay? _ghostRay;
    Vector2 _ghostScreen;

    // Pooled Sims-4-style footprint guide (green/red tiled footprint quad + front directional arrows) — 0 bytes per move.
    Node3D? _footprintGuide;
    MeshInstance3D? _guideTiles;
    QuadMesh? _guideTilesMesh;
    ShaderMaterial? _guideTilesMat;
    MeshInstance3D? _guideArrows;
    QuadMesh? _guideArrowsMesh;
    ShaderMaterial? _guideArrowsMat;
    (double W, double D, bool Ok)? _guideState;

    // Pooled run bars for two-point drags (wall, room, slab, path, fence).
    readonly List<MeshInstance3D> _runBars = new();
    Node3D? _runRoot;

    // Cache key for Check() so mouse motion within the same snapped 0.25 m cell does zero validation or room scoring.
    string _checkCacheKey = "";

    static StandardMaterial3D? _okRunMaterial, _badGhostMaterial;
    static Shader? _tileGridShader, _frontArrowShader;

    static StandardMaterial3D OkRunMaterial() => _okRunMaterial ??= new()
    {
        AlbedoColor = new Color(Kit.Green, 0.55f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        RenderPriority = 1,
    };

    /// <summary>Blocked ghost: translucent red tint so the piece visibly reads as blocked on its red tiles.</summary>
    static StandardMaterial3D BadGhostMaterial() => _badGhostMaterial ??= new()
    {
        AlbedoColor = new Color(0.88f, 0.26f, 0.22f, 0.68f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        RenderPriority = 1,
    };

    static Shader TileGridShader() => _tileGridShader ??= new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
            uniform vec2 footprint = vec2(1.0, 1.0);
            uniform vec4 fill_col : source_color = vec4(0.16, 0.78, 0.22, 0.46);
            uniform vec4 line_col : source_color = vec4(0.12, 0.64, 0.16, 0.98);
            uniform vec4 rim_col : source_color = vec4(1.0, 1.0, 1.0, 0.55);

            void fragment() {
                vec2 p = UV * footprint;
                float edge = min(min(p.x, footprint.x - p.x), min(p.y, footprint.y - p.y));
                float border = 1.0 - smoothstep(0.036, 0.052, edge);
                float inner_rim = smoothstep(0.036, 0.052, edge) * (1.0 - smoothstep(0.068, 0.088, edge));

                vec2 g = abs(fract(p * 2.0 + 0.5) - 0.5) / 2.0;
                float grid = 1.0 - smoothstep(0.014, 0.024, min(g.x, g.y));

                vec4 c = mix(fill_col, vec4(line_col.rgb, max(fill_col.a, 0.72)), grid * 0.75);
                c = mix(c, vec4(rim_col.rgb, max(c.a, rim_col.a)), inner_rim * 0.65);
                c = mix(c, line_col, border);
                ALBEDO = c.rgb;
                ALPHA = c.a;
            }
            """,
    };

    static Shader FrontArrowShader() => _frontArrowShader ??= new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
            uniform float count = 2.0;
            uniform vec4 arrow_col : source_color = vec4(0.24, 0.76, 0.24, 0.96);

            void fragment() {
                // Repeat clean forward-pointing chevrons across the front (+Z) edge of the footprint.
                float cell = fract(UV.x * count);
                vec2 p = vec2((cell - 0.5) * 2.0, UV.y); // x in [-1, 1], y in [0, 1] (+Z is y=1)
                float tip = 0.88 - abs(p.x) * 0.82;
                float outer = smoothstep(0.04, -0.02, p.y - tip) * smoothstep(0.10, 0.16, p.y);
                float inner = smoothstep(0.04, -0.02, p.y - (tip - 0.30)) * smoothstep(0.06, 0.12, p.y);
                float chev = clamp(outer - inner * 0.85, 0.0, 1.0) * smoothstep(0.84, 0.72, abs(p.x));
                // Small bright outline halo for legibility on dark floors at night
                float halo = clamp(smoothstep(0.10, -0.02, p.y - (tip + 0.06)) * smoothstep(0.04, 0.14, p.y) * smoothstep(0.92, 0.78, abs(p.x)) - chev, 0.0, 1.0);
                ALBEDO = mix(vec3(1.0), arrow_col.rgb, smoothstep(0.0, 0.45, chev));
                ALPHA = max(chev * arrow_col.a, halo * 0.45);
            }
            """,
    };

    /// <summary>What the ghost of a piece was last stood up for.</summary>
    (Node3D, HouseholdModel, IReadOnlyList<FieldTerrain>, Vec2, double, int, Card)? _ghostSpot;

    void ClearGhost()
    {
        if (_ghost != null && GodotObject.IsInstanceValid(_ghost))
        {
            if (_ghost == _runRoot) _ghost.Visible = false;
            else
            {
                _ghostRoot.RemoveChild(_ghost);
                _ghost.QueueFree();
            }
        }
        HideFootprintGuide();
        HideGroundGhost();
        _previewStage = 0;
        _checkedPiece = null;
        _recheckAfter = null;
        _ghost = null;
        _ghostSpot = null;
        _ghostKey = "";
        _ghostPoint = null;
        _ghostRay = null;
        _checkCacheKey = "";
        _checks?.Cancel();
        if (_hand == "place") Slip = null;
        _hud?.Tip(null, true);
    }

    void HideFootprintGuide()
    {
        if (_footprintGuide != null && GodotObject.IsInstanceValid(_footprintGuide))
            _footprintGuide.Visible = false;
    }

    void EnsureFootprintGuide()
    {
        if (_footprintGuide != null && GodotObject.IsInstanceValid(_footprintGuide)) return;
        _footprintGuide = new Node3D { Name = "FootprintGuide", Visible = false };

        _guideTilesMesh = new QuadMesh { Orientation = PlaneMesh.OrientationEnum.Y };
        _guideTilesMat = new ShaderMaterial { Shader = TileGridShader(), RenderPriority = 1 };
        _guideTiles = new MeshInstance3D
        {
            Name = "FootprintTiles",
            Mesh = _guideTilesMesh,
            MaterialOverride = _guideTilesMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _footprintGuide.AddChild(_guideTiles);

        _guideArrowsMesh = new QuadMesh { Orientation = PlaneMesh.OrientationEnum.Y };
        _guideArrowsMat = new ShaderMaterial { Shader = FrontArrowShader(), RenderPriority = 2 };
        _guideArrows = new MeshInstance3D
        {
            Name = "FrontArrows",
            Mesh = _guideArrowsMesh,
            MaterialOverride = _guideArrowsMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _footprintGuide.AddChild(_guideArrows);

        _ghostRoot.AddChild(_footprintGuide);
        _guideState = null;
    }

    /// <summary>Use <paramref name="key"/>'s ghost, making it with <paramref name="make"/> when the key changes.</summary>
    Node3D? Ghost(string key, Func<Node3D?> make)
    {
        if (_ghost != null && _ghostKey == key)
        {
            _ghost.Visible = true;
            return _ghost;
        }
        ClearGhost();
        var node = make();
        if (node == null) return null;
        node.Name = "Ghost";
        _ghost = node;
        _ghostKey = key;
        if (node.GetParent() != _ghostRoot) _ghostRoot.AddChild(node);
        node.Visible = true;
        ApplyGhostLook();
        return node;
    }

    void ApplyGhostFinish()
    {
        if (_tool?.Kind == null || _ghost == null) return;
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
        _ghostKey = $"piece:{stem}:{_previewFinish ?? "orig"}";
        _ghostRoot.AddChild(_ghost);
        ApplyGhostLook();
        if (_ghostPoint is { } at) StandGhost(_ghost, _tool, at);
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
            // (The footing under it is stone whatever the piece is made of.)
            if (g.GetParent() is Hearth.View.Footstone) continue;
            if (!_ghostOk) g.MaterialOverride = BadGhostMaterial();
            else if (isRun) g.MaterialOverride = OkRunMaterial();
            else g.MaterialOverride = null;
        }
    }

    /// <summary>Stand the piece held where the pointer is: on the floor, or out in the yard on the ground as that is there.</summary>
    void StandGhost(Node3D node, Card card, Vec2 point)
    {
        // (The pointer moves far more often than the spot it snaps to, and a rug is bent to the ground anew.)
        var spot = (node, _session.Model, (IReadOnlyList<FieldTerrain>)_patches, point, _yaw, _level, card);
        if (spot.Equals(_ghostSpot)) return;
        _ghostSpot = spot;
        node.Rotation = new Vector3(0, (float)_yaw, 0);
        HouseholdView.StandUp(node, _session.Model, new FurniturePiece { Id = "ghost", Kind = card.Kind!, Catalog = card.Catalog, Position = point, Rotation = _yaw, Story = _level,
            Footprint = card.Footprint ?? new() { Width = 0.6, Depth = 0.6 } }, _level, _patches);
    }

    void UpdateFootprintGuide(Vec2 center, double width, double depth, double yaw, bool ok)
    {
        EnsureFootprintGuide();
        var guide = _footprintGuide!;
        // Round footprint tiles up to clean 0.5 m grid steps around the piece (Sims-4 style).
        float w = Mathf.Max(0.5f, Mathf.Ceil(((float)width + 0.12f) * 2f) * 0.5f);
        float d = Mathf.Max(0.5f, Mathf.Ceil(((float)depth + 0.12f) * 2f) * 0.5f);
        var floorY = Underfoot(center) + 0.022f;
        // Out on a hill or in a hollow the tiles lie level over the ground under them.
        if (_level == 0 && _patches.Count > 0 && !YardGround.Indoors(_session.Model, center) &&
            YardGround.Under(_patches, Geom.LocalToCity(_session.Model.CityAnchor, center), yaw + _session.Model.CityAnchor.Yaw, w, d) is { } lies && (lies.Rise != 0 || lies.Low != 0))
            floorY = (float)(lies.Rise - (_session.Model.Foundation?.Height ?? 0)) + 0.022f;
        guide.Position = new Vector3((float)center.X, floorY, (float)center.Z);
        guide.Rotation = new Vector3(0, (float)yaw, 0);
        guide.Visible = true;

        var state = (Math.Round(width, 3), Math.Round(depth, 3), ok);
        if (_guideState == state) return;
        _guideState = state;

        _guideTilesMesh!.Size = new Vector2(w, d);
        _guideTilesMat!.SetShaderParameter("footprint", new Vector2(w, d));
        _guideTilesMat.SetShaderParameter("fill_col", ok
            ? new Color(0.16f, 0.78f, 0.22f, 0.48f)
            : new Color(0.88f, 0.16f, 0.14f, 0.52f));
        _guideTilesMat.SetShaderParameter("line_col", ok
            ? new Color(0.10f, 0.60f, 0.15f, 0.98f)
            : new Color(0.76f, 0.10f, 0.10f, 0.98f));

        // Front directional arrows standing just ahead of the piece's front (+Z) edge.
        int arrowCount = Mathf.Clamp((int)Mathf.Round(w / 0.55f), 1, 4);
        float arrowSpan = Mathf.Min(w - 0.08f, arrowCount * 0.42f);
        const float arrowDepth = 0.28f;
        _guideArrowsMesh!.Size = new Vector2(Mathf.Max(0.32f, arrowSpan), arrowDepth);
        _guideArrows!.Position = new Vector3(0, 0.004f, d * 0.5f + arrowDepth * 0.5f + 0.03f);
        _guideArrowsMat!.SetShaderParameter("count", (float)arrowCount);
        _guideArrowsMat.SetShaderParameter("arrow_col", ok
            ? new Color(0.22f, 0.78f, 0.22f, 0.98f)
            : new Color(0.88f, 0.22f, 0.18f, 0.98f));
    }

    /// <summary>The height (in the household's frame) of the floor at a point, or of the lawn as it is there.</summary>
    float Underfoot(Vec2 at) => HouseholdView.FloorAt(_session.Model, _level, at, _patches);

    float Lift(int level) => (float)Stories.StoryBaseY(level, Stories.GroundWallTop(_session.Model));

    Node3D EnsureRunRoot()
    {
        if (_runRoot != null && GodotObject.IsInstanceValid(_runRoot)) return _runRoot;
        _runRoot = new Node3D { Name = "RunGhost" };
        _runBars.Clear();
        for (var i = 0; i < 4; i++) AddBar();
        return _runRoot;
    }

    void AddBar()
    {
        var bar = new MeshInstance3D
        {
            Mesh = new BoxMesh(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _runRoot!.AddChild(bar);
        _runBars.Add(bar);
    }

    /// <summary>One length of a run that follows the ground: <paramref name="lies"/> takes a metre along x to it.</summary>
    void SetLength(int idx, Transform3D lies, float height, float thickness)
    {
        while (_runBars.Count <= idx) AddBar();
        var bar = _runBars[idx];
        ((BoxMesh)bar.Mesh).Size = new Vector3(1, height, thickness);
        bar.Transform = lies;
        bar.MaterialOverride = _ghostOk ? OkRunMaterial() : BadGhostMaterial();
        bar.Visible = true;
    }

    void SetBar(int idx, Vec2 a, Vec2 b, float y, float height, float thickness)
    {
        var bar = _runBars[idx];
        var box = (BoxMesh)bar.Mesh;
        var length = Mathf.Max(0.05f, (float)Geom.Dist(a, b));
        box.Size = new Vector3(length, height, thickness);
        bar.Transform = new Transform3D(new Basis(Vector3.Up, HouseholdView.WallYaw(a, b)), new Vector3((float)(a.X + b.X) / 2, y + height / 2, (float)(a.Z + b.Z) / 2));
        bar.MaterialOverride = _ghostOk ? OkRunMaterial() : BadGhostMaterial();
        bar.Visible = true;
    }

    Node3D? _runRoof;
    float _runRoofLength;

    /// <summary>A roof as it will stand there: the size and covering <see cref="Propose"/> gives it.</summary>
    void SetRoof(Vec2 a, Vec2 b)
    {
        var length = (float)Geom.Dist(a, b);
        if (_runRoof == null || !GodotObject.IsInstanceValid(_runRoof) || Mathf.Abs(_runRoofLength - length) > 0.001f)
        {
            if (_runRoof != null && GodotObject.IsInstanceValid(_runRoof)) { _runRoot!.RemoveChild(_runRoof); _runRoof.QueueFree(); }
            _runRoof = new Node3D();
            _runRoofLength = length;
            HouseholdView.GableRoof(_runRoof, length, 4, 1.2f, HouseholdView.TileColor(BuildKit.Shared, "shingle"), HouseholdView.Skin("clapboard"));
            _runRoot!.AddChild(_runRoof);
        }
        _runRoof.Position = new Vector3((float)a.X, (float)((Math.Max(0, _level) + 1) * 2.4), (float)a.Z);
        _runRoof.Rotation = new Vector3(0, HouseholdView.WallYaw(a, b), 0);
        _runRoof.Visible = true;
        foreach (var node in BuildKit.Walk(_runRoof))
            if (node is GeometryInstance3D part)
            {
                part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                part.MaterialOverride = _ghostOk ? OkRunMaterial() : BadGhostMaterial();
            }
    }

    void SetPlate(int idx, Vec2 a, Vec2 b, float bottom, float top)
    {
        var bar = _runBars[idx];
        var box = (BoxMesh)bar.Mesh;
        box.Size = new Vector3(Mathf.Max(0.05f, (float)Math.Abs(b.X - a.X)), top - bottom, Mathf.Max(0.05f, (float)Math.Abs(b.Z - a.Z)));
        bar.Transform = new Transform3D(Basis.Identity, new Vector3((float)(a.X + b.X) / 2, (bottom + top) / 2, (float)(a.Z + b.Z) / 2));
        bar.MaterialOverride = _ghostOk ? OkRunMaterial() : BadGhostMaterial();
        bar.Visible = true;
    }

    /// <summary>
    /// Move the ghost under the pointer at once, and queue the core's check only when snapped geometry changes:
    /// zero per-frame mesh/material churn and zero work when stationary inside one 0.25 m grid cell.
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
        if (card.Tool != "terrain") HideGroundGhost();
        if (card.Kind != null)
        {
            var stem = HouseholdView.StemOf(card.Kind, card.Catalog);
            var node = Ghost($"piece:{stem}:{_previewFinish ?? "orig"}", () => BuildKit.Shared.Make(stem) ?? BuildKit.Shared.Make("table"));
            if (node == null) return;
            StandGhost(node, card, point);
            var fp = card.Footprint ?? new Footprint(0.8, 0.6);
            UpdateFootprintGuide(point, fp.Width, fp.Depth, _yaw, _ghostOk);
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
            UpdateFootprintGuide(point, 1.0, 3.2, _yaw, _ghostOk);
        }
        else if (card.Tool is "door" or "window")
        {
            HideFootprintGuide();
            if (WallUnder(r, _level) is not { } hit || model.Walls.FirstOrDefault((w) => w.Id == hit.WallId) is not { } wall)
            {
                ClearGhost();
                _hud.Tip("Point at a wall on this story", false);
                return;
            }
            var door = card.Tool == "door";
            var design = Joinery.Card(card.Id);
            var node = Ghost(card.Id, () => HouseholdView.JoineryMesh(BuildKit.Shared, card.Tool, design.Style));
            if (node != null)
            {
                var along = Math.Max(0.2, hit.Along - design.Width / 2);
                var length = Math.Max(1e-6, Geom.Dist(wall.A, wall.B));
                node.Position = new Vector3((float)(wall.A.X + (wall.B.X - wall.A.X) * along / length), (float)design.Sill + Lift(_level), (float)(wall.A.Z + (wall.B.Z - wall.A.Z) * along / length));
                node.Rotation = new Vector3(0, HouseholdView.WallYaw(wall.A, wall.B), 0);
                node.Scale = new Vector3((float)design.Width, (float)design.Height / (door ? BuildKit.DoorHeight : 1), (float)wall.Thickness / BuildKit.WallThickness * 1.15f);
            }
        }
        else if (Drawing(card))
        {
            HideFootprintGuide();
            var end = _draft != null ? DrawEnd(r, point) : point;
            var start = _draft ?? point;
            var node = Ghost("run:" + card.Tool, EnsureRunRoot);
            if (node == null) return;
            foreach (var bar in _runBars) bar.Visible = false;
            if (_runRoof != null) _runRoof.Visible = false;
            var floor = _level > 0 ? (float)Stories.CanonicalFloorY(_level) : 0f;
            switch (card.Tool)
            {
                case "wall":
                    SetBar(0, start, end, Lift(_level), (float)_runHeight, 0.22f);
                    break;
                case "room":
                    var b = new Vec2(end.X, start.Z);
                    var d = new Vec2(start.X, end.Z);
                    SetBar(0, start, b, Lift(_level), (float)_runHeight, 0.22f);
                    SetBar(1, b, end, Lift(_level), (float)_runHeight, 0.22f);
                    SetBar(2, end, d, Lift(_level), (float)_runHeight, 0.22f);
                    SetBar(3, d, start, Lift(_level), (float)_runHeight, 0.22f);
                    break;
                case "slab":
                    SetPlate(0, start, end, floor - 0.18f, floor + 0.02f);
                    break;
                case "roof":
                    if (Geom.Dist(start, end) > 0.3) SetRoof(start, end);
                    else SetBar(0, start, new Vec2(start.X + 0.05, start.Z), 0, 2.4f, 0.1f);
                    break;
                default:
                    var height = card.Tool switch { "path" => 0.05f, "hedge" => 0.78f, "rail" => 0.55f, _ => 0.9f };
                    var thickness = card.Tool == "path" ? 0.9f : 0.12f;
                    if (_patches.Count == 0) SetBar(0, start, end, 0, height, thickness);
                    else
                    {
                        // (Out on a hill it is cut into lengths that follow the ground.)
                        var n = 0;
                        foreach (var (from, to) in HouseholdView.Lengths(model, start, end, 0, .04, _patches)) SetLength(n++, HouseholdView.Between(from, to).Translated(Vector3.Up * height / 2), height, thickness);
                    }
                    break;
            }
        }
        else if (card.Tool is "copy" or "foundation" or "plant" or "terrain" or "address" or "roof")
        {
            HideFootprintGuide();
            if (_ghost != null && GodotObject.IsInstanceValid(_ghost)) _ghost.Visible = false;
            Check(_mouse);
            return;
        }
        else
        {
            ClearGhost();
            _hud.Tip(Hint(card), true);
            return;
        }
        // Two-point drags and wall openings (door/window) recompute immediately on every snapped change
        // so release never charges more than displayed and opening replacement previews respond instantly.
        if ((_draft != null && Drawing(card)) || card.Tool is "door" or "window") Check(_mouse);
        else _checks.Push(_mouse);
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
        _checkCacheKey = "";
        if (_ghostPoint != null && _ghostRay != null) Check(_ghostScreen);
    }

    /// <summary>
    /// Cached validation check: skips Propose and room scoring whenever (revision, tool, story, snapped point,
    /// yaw, finish, draft, wall height, purse) is unchanged.
    /// </summary>
    void Check(Vector2 screen)
    {
        if (!Active || _tool == null || _hand != "place") return;
        var ray = RayAt(screen);
        if (ray is not { } r || FloorPoint(ray) is not { } point) return;
        _ghostPoint = point;
        _ghostRay = r;
        var at = _draft != null && Drawing(_tool) ? DrawEnd(r, point) : point;

        // Openings depend on wall hit along-coordinate, not only floor snap.
        string hitPart = "";
        if (_tool.Tool is "door" or "window")
        {
            var hit = WallUnder(r, _level);
            hitPart = hit != null ? $"{hit.WallId}@{Math.Round(hit.Along, 2)}" : "none";
        }
        var cacheKey = $"{_world.BuildRevision}|{_tool.Id}|{_level}|{at.X:0.##},{at.Z:0.##}|{_yaw:0.###}|{_previewFinish ?? ""}|{(_tool.Tool == "terrain" ? _ground : "")}|{_draft?.X:0.##},{_draft?.Z:0.##}|{_runHeight:0.##}|{Math.Round(Money)}|{hitPart}";
        if (cacheKey == _checkCacheKey && Slip != null)
        {
            _hud.PlaceSlipOnly();
            return;
        }
        _checkCacheKey = cacheKey;

        if (Propose(_tool, at, r, peek: true) is not { } proposal)
        {
            Slip = null;
            _lastShownCost = double.NaN;
            _lastShownKey = "";
            var perMetre = _tool.Tool == "wall" ? $" · {Cost.MARKS.wallPerMeter:0} marks a metre" : "";
            _hud.Tip(_draft == null && Drawing(_tool) ? $"{_tool.Label}: press and drag{perMetre}" : Hint(_tool), true);
            _hud.PaintSlip();
            return;
        }
        ShowProposalSlip(_tool, proposal, at, cacheKey);
    }

    void ShowProposalSlip(Card tool, Proposal proposal, Vec2 at, string cacheKey = "")
    {
        var fits = proposal.Result.Ok;
        var price = proposal.Price;
        var have = Money;
        var canPay = price <= 0 || price <= have;
        var ok = fits && canPay;
        string line;
        if (!fits) line = Cards.PlainReasons(proposal.Result.Issues, _session.Model, proposal.NewPieceId);
        else if (!canPay) line = $"You need {Math.Ceiling(price - have):0} more marks for this.";
        else if (tool.Kind != null) line = RoomGainLine(proposal.Result.Value, at, _level, tool);
        else line = proposal.Label;

        var wasOk = _ghostOk;
        _ghostOk = fits;
        if (_ghost != null && wasOk != _ghostOk) ApplyGhostLook();
        if (tool.Kind != null && tool.Footprint is { } fp) UpdateFootprintGuide(at, fp.Width, fp.Depth, _yaw, fits);
        else if (tool.Tool == "stairs") UpdateFootprintGuide(at, 1.0, 3.2, _yaw, fits);
        else if (tool.Tool == "terrain") ShowGroundGhost(at, fits && canPay);

        var worldPos = _ghost != null && GodotObject.IsInstanceValid(_ghost) && _ghost.Visible
            ? _ghost.GlobalPosition + new Vector3(0, 0.55f, 0)
            : Household.ToGlobal(new Vector3((float)at.X, Underfoot(at) + 0.55f, (float)at.Z));
        var dim = tool.Footprint is { } f ? $"{Math.Max(f.Width, f.Depth):0.##} m" : "";
        var swatches = CardSwatches(tool);
        _lastShownCost = price;
        _lastShownKey = cacheKey;
        Slip = new BuildSlip(
            Title: tool.Label,
            Fits: fits,
            CanPay: canPay,
            Cost: price,
            Have: have,
            Left: have - price,
            Breakdown: proposal.Breakdown,
            Line: line,
            WorldPos: worldPos,
            Dimension: dim,
            IsPlacing: true,
            Swatches: swatches,
            ActiveFinish: _previewFinish,
            HasOriginal: tool.Kind == "prop");

        var costTag = price > 0.01 ? $" · {price:0.#} marks" : price < -0.01 ? $" · refunds {-price:0.#}" : "";
        _hud.SetTipSummary(fits && canPay ? $"{proposal.Label}{costTag}" : line, ok);
        _hud.PaintSlip();
    }

    /// <summary>What R does to what is held, for the slip's hint (<see cref="Rotate"/>): nothing for what cannot be turned.</summary>
    internal string TurnHint => _tool switch
    {
        { Kind: not null } or { Tool: "stairs" } => " · R to turn",
        { Tool: "terrain" } => " · R for rise, dip or terrace",
        { Tool: "roof" } => " · R for other tiles",
        _ => "",
    };

    string _selectedSlipKey = "";

    /// <summary>When a placed piece is selected in Move/Turn mode, show its passive slip (dirty-checked so stationary frames do 0 work).</summary>
    void UpdateSelectedSlip()
    {
        if (_hand == "place") return;
        var piece = SelectedPiece;
        if (piece == null)
        {
            if (Slip != null) { Slip = null; _selectedSlipKey = ""; _hud.PaintSlip(); }
            return;
        }
        var key = $"{piece.Id}|{_world.BuildRevision}|{piece.Finish ?? ""}|{Math.Round(Money)}";
        if (key == _selectedSlipKey && Slip != null)
        {
            _hud.PlaceSlipOnly();
            return;
        }
        _selectedSlipKey = key;
        var entry = Catalog.EntryOf(piece);
        var title = Hearth.Core.Sim.Builtins.ById(piece.Builtin)?.Label ?? entry?.Label ?? piece.Kind;
        var swatches = PieceSwatches(piece);
        var worldPos = Household.Pieces.TryGetValue(piece.Id, out var node) && GodotObject.IsInstanceValid(node)
            ? node.GlobalPosition + new Vector3(0, 0.55f, 0)
            : Household.ToGlobal(new Vector3((float)piece.Position.X, Lift((int)(piece.Story ?? 0)) + 0.55f, (float)piece.Position.Z));
        var decor = DecorOf(piece);
        var line = !InRoom(piece) ? decor > 0 ? "It stands outside, so no room gains from it." : "It stands outside."
            : decor > 0 ? $"Adds +{decor:0.#} to the room's feeling." : "Placed in this room.";
        var dim = $"{Math.Max(piece.Footprint.Width, piece.Footprint.Depth):0.##} m";
        Slip = new BuildSlip(
            Title: title,
            Fits: true,
            CanPay: true,
            Cost: 0,
            Have: Money,
            Left: Money,
            Breakdown: "",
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
