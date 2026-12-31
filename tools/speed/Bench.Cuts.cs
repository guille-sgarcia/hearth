using System;
using System.Linq;
using Godot;
using Hearth.View;

namespace Hearth.Play;

// For paired Linux diagnostics only. Never changes a player's saved settings.
public partial class Bench
{
    readonly string[] _cuts = (System.Environment.GetEnvironmentVariable("SPEED_CUTS") ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries);
    string Variant => _cuts.Length == 0 ? "" : _cuts[_at / _tourSize];
    bool _autoAdded;
    readonly bool _proof = System.Environment.GetEnvironmentVariable("SPEED_PROOF") == "1";
    readonly bool _pan = System.Environment.GetEnvironmentVariable("SPEED_PAN") == "1";
    float[]? _glow;
    Light3D[]? _shadowLights;

    static int Compiled(Performance.Monitor m) => (int)Performance.GetMonitor(m);
    readonly bool _firstLook = System.Environment.GetEnvironmentVariable("SPEED_FIRST") == "1";
    readonly System.Collections.Generic.Dictionary<GeometryInstance3D, GeometryInstance3D.ShadowCastingSetting> _changed = new();
    readonly System.Collections.Generic.Dictionary<MeshInstance3D, Mesh> _nearShadows = new();
    void TrialPeople(string group)
    {
        int twins = 0, small = 0;
        foreach (var mesh in _game.People.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            string name = mesh.Name.ToString();
            if (name is "Shade_0" or "Shade_1")
            {
                twins++;
                mesh.Visible = group != "nonecast";
                if (name == "Shade_0" && mesh.GetParent().GetNodeOrNull<MeshInstance3D>("Shade_1") is { } far)
                {
                    _nearShadows.TryAdd(mesh, mesh.Mesh);
                    var wanted = group is "coarse" or "coarsest" ? far.Mesh : _nearShadows[mesh];
                    if (mesh.Mesh != wanted) mesh.Mesh = wanted;
                }
                mesh.LodBias = group == "coarsest" ? .01f : group == "bias" ? .25f : 1f;
            }
            else if (mesh.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off)
            {
                small++;
                if (_at == 0) GD.Print($"EXTRA {mesh.GetPath()}");
            }
            if ((group == "nonecast" || group == "minor") && name is not ("Shade_0" or "Shade_1") &&
                mesh.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off)
            {
                _changed[mesh] = mesh.CastShadow;
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }
        GD.Print($"TWINS {group} {twins} other casters {small}");
    }

    // Inspect source geometry outside sampling. Actual rasterized totals (including LOD)
    // come from the viewport counters in the bench report.
    void CountResidents()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null) return;
        int residents = 0, visible = 0, surfaces = 0, triangles = 0;
        foreach (var (_, person) in _game.People.People())
        {
            residents++;
            if (!camera.IsPositionInFrustum(person.GlobalPosition + Vector3.Up)) continue;
            visible++;
            foreach (var instance in person.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            {
                if (!instance.IsVisibleInTree() || instance.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly ||
                    instance.Mesh is not ArrayMesh mesh || instance.Skin == null) continue;
                for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                {
                    surfaces++;
                    triangles += mesh.SurfaceGetArrayIndexLen(i) / 3;
                }
            }
        }
        if (_frame == _settle - 5)
            foreach (var (_, person) in _game.People.People())
            {
                float away = person.GlobalPosition.DistanceTo(camera.GlobalPosition);
                bool seen = camera.IsPositionInFrustum(person.GlobalPosition + Vector3.Up);
                foreach (var one in person.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
                {
                    if (!one.IsVisibleInTree() || one.Skin == null || one.Mesh is not ArrayMesh mesh) continue;
                    float own = (one.GlobalTransform * one.GetAabb()).GetCenter().DistanceTo(camera.GlobalPosition);
                    bool parentNear = one.VisibilityParent.IsEmpty || one.GetNodeOrNull<GeometryInstance3D>(one.VisibilityParent) is not { } lighter ||
                        (lighter.GlobalTransform * lighter.GetAabb()).GetCenter().DistanceTo(camera.GlobalPosition) < lighter.VisibilityRangeBegin;
                    if (own < one.VisibilityRangeBegin || one.VisibilityRangeEnd > 0 && own > one.VisibilityRangeEnd || !parentNear) continue;
                    int vertices = 0;
                    for (int i = 0; i < mesh.GetSurfaceCount(); i++) vertices += mesh.SurfaceGetArrayLen(i);
                    GD.Print($"SKIN {_at} {_stops[_at].Name} {person.Name} {away:F1} {(seen ? 1 : 0)} {one.Name} {vertices} {mesh.GetBlendShapeCount()} {one.VisibilityRangeBegin:F1}");
                }
            }
        GD.Print($"CAST {_at} {Variant} {_frame} {residents} {visible} {surfaces} {triangles}");
    }

    readonly double[] _arrivalWall = new double[1024];
    float _lastScale;
    long _lastShadowCount;
    void TrialFrame(double elapsed)
    {
        if (_shots != null && _at >= 0 && (_stops[_at].Name is "maple-play" or "ash") && _frame is 1 or 2 or 4 or 8 or 16 or 30 or 60 or 90 or 120 or 180)
        {
            System.IO.Directory.CreateDirectory(_shots);
            GetViewport().GetTexture()?.GetImage()?.SavePng(System.IO.Path.Combine(_shots, $"{_stops[_at].Name}-{Variant}-{_frame:000}.png"));
        }
        if (_shots != null && _at >= 0 && _stops[_at].Name == "gi-walk" && _frame > _settle && _frame <= _settle + _sample && (_frame - _settle) % 2 == 0)
        {
            System.IO.Directory.CreateDirectory(_shots);
            GetViewport().GetTexture()?.GetImage()?.SavePng(System.IO.Path.Combine(_shots, $"{(_frame - _settle) / 2:000}.png"));
        }
        if (_at >= 0 && (_frame == _settle - 5 || _frame == _settle + _sample + 2)) CountResidents();
        if (_firstLook && _at >= 0 && _frame <= _settle + _sample)
            GD.Print($"FIRST {_stops[_at].Name} {_frame} {Compiled(Performance.Monitor.PipelineCompilationsDraw)} {Compiled(Performance.Monitor.PipelineCompilationsMesh)} {Compiled(Performance.Monitor.PipelineCompilationsSurface)} {Compiled(Performance.Monitor.PipelineCompilationsSpecialization)}");
        if (_cuts.Length == 0) return;
        if (Variant == "steps" && _at >= 0 && _frame > _settle)
        {
            var n = _frame - _settle;
            if (n % 90 == 45)
                PictureSettings.SetScale(GetViewport(), n / 90 % 2 == 0 ? .60f : .67f);
        }
        if (Variant == "player" && _at >= 0)
        {
            var viewport = GetViewport();
            var scale = viewport.Scaling3DScale;
            if (_frame < _arrivalWall.Length) _arrivalWall[_frame] = elapsed;
            if (_frame == _settle + _sample + 2)
                GD.Print($"ARRIVAL {_stops[_at].Name} {string.Join(",", _arrivalWall.Take(_frame).Select(t => t.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}");
            if (_frame == 1 || scale != _lastScale)
                GD.Print($"SCALE {_stops[_at].Name} {_frame} {scale} {Godot.Time.GetTicksMsec()}");
            _lastScale = scale;
            if (_stops[_at].Name == "ash-night")
            {
                var count = RenderingServer.ViewportGetRenderInfo(viewport.GetViewportRid(), RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame);
                if (_frame == 1 || Math.Abs(count - _lastShadowCount) > 10000)
                    GD.Print($"SHADOW {_frame} {scale} {count}");
                _lastShadowCount = count;
            }
        }
        LaneLights.ListLamps = _frame == _settle;
        if (Variant.StartsWith("lamp-still-guard") && _frame > _settle)
        {
            var rid = GetViewport().GetViewportRid();
            var type = RenderingServer.ViewportRenderInfoType.Shadow;
            GD.Print($"MAP {_at} {Variant} {_frame} {RenderingServer.ViewportGetRenderInfo(rid, type, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} {RenderingServer.ViewportGetRenderInfo(rid, type, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)}");
        }
        if ((_proof || Variant.StartsWith("lamp-still", StringComparison.Ordinal)) && _frame == _settle - 28)
            foreach (var person in GetTree().Root.FindChildren("*", "Node3D", true, false).OfType<Hearth.People.Person>())
            {
                person.SetProcess(false);
                if (_stops[_at].Name == "solo-wall" && person.Figure?.Skeleton is { } sk)
                {
                    int arm = Hearth.People.Bone.ArmL;
                    int fore = Hearth.People.Bone.ForeL;
                    var dir = (sk.GetBoneGlobalPose(fore).Origin - sk.GetBoneGlobalPose(arm).Origin).Normalized();
                    var parent = sk.GetBoneGlobalPose(sk.GetBoneParent(arm)).Basis.GetRotationQuaternion();
                    var lift = new Quaternion(dir, new Vector3(.75f,.66f,.05f).Normalized());
                    sk.SetBonePoseRotation(arm, (parent.Inverse() * lift * parent * sk.GetBonePoseRotation(arm)).Normalized());
                }
            }
        if (Variant == "shadows" && _shadowLights != null)
            foreach (var light in _shadowLights) light.ShadowEnabled = false;
        if (Variant == "m60-reenter" && _frame >= _settle)
        {
            int frame = _frame - _settle;
            var env = _game.Air.Env;
            if (frame == 25) env.SdfgiEnabled = true;
            env.SdfgiEnergy = Mathf.Clamp((frame - 25) / 30f, 0f, 1f);
        }
        if (!_pan || _shots == null || _frame < _settle || _frame > _settle + _sample) return;
        int i = _frame - _settle;
        if (i > 0)
        {
            System.IO.Directory.CreateDirectory(_shots);
            GetViewport().GetTexture()?.GetImage()?.SavePng(System.IO.Path.Combine(_shots, $"{Variant}-{i:000}.png"));
        }
        _game.Camera.Yaw = _stops[_at].Yaw + 0.14f * Mathf.Sin(i * Mathf.Pi * 2 / _sample);
        if (System.Environment.GetEnvironmentVariable("SPEED_ZOOM") == "1")
        {
            _game.Camera.TargetDistance = 8f + 17f * i / _sample;
            _game.Camera.Yaw = -1.15f + .32f * Mathf.Sin(i * Mathf.Pi * 2 / _sample);
        }
        var zoom = System.Environment.GetEnvironmentVariable("SPEED_ZOOM");
        if (zoom is "house" or "loft")
        {
            float mix = .5f - .5f * Mathf.Cos(i * Mathf.Tau / _sample);
            var height = zoom == "loft" ? (float)Hearth.Core.Building.AshLoft.AshSlabTop() + LaneView.LifeHeight : 1.4f;
            var here = new Vector3(8, 1.2f, -6).Lerp(new Vector3(10, height, 8), mix);
            var laneIndex = _game.View.Lane;
            var ash = laneIndex.Structures["ash-house"];
            var parts = ash.Roofs.Where(m => !laneIndex.Canopies.Contains(m))
                .Concat(ash.Walls.Where(m => m.Name.ToString().Contains("_gable_"))).ToArray();
            GD.Print($"COVER {i} {parts.Length} {parts.Count(m => m.Visible)} {ash.Walls.Count(m => m.Name.ToString().Contains("_gable_"))}");
            _game.Look(here - new Vector3(0, LaneView.LifeHeight, 0));
            _game.Camera.Yaw = Mathf.Lerp(-1.15f, -2.75f, mix);
            _game.Camera.Pitch = Mathf.Lerp(.34f, .85f, mix);
            _game.Camera.TargetDistance = Mathf.Lerp(34f, 10f, mix);
        }
        _game.Camera.Snap();
    }

    readonly System.Collections.Generic.Dictionary<Light3D, (bool Fade, float Begin, float Length, float Shadow)> _whyLights = new();
    readonly System.Collections.Generic.Dictionary<GeometryInstance3D, GeometryInstance3D.ShadowCastingSetting> _whyCast = new();
    // One contributor taken away at a time, at a fixed scale, to see what a stop's milliseconds are spent on.
    // Lamps go by their distance fade: the lane sets their visibility and shadows itself, but never this.
    void Why(string group, Viewport view)
    {
        foreach (var (light, was) in _whyLights)
            if (GodotObject.IsInstanceValid(light))
                (light.DistanceFadeEnabled, light.DistanceFadeBegin, light.DistanceFadeLength, light.DistanceFadeShadow) = was;
        foreach (var (mesh, was) in _whyCast) if (GodotObject.IsInstanceValid(mesh)) mesh.CastShadow = was;
        _whyLights.Clear(); _whyCast.Clear();
        PictureSettings.SetScale(view, .6f);
        _scale = .6f;
        var air = _game.Air;
        air.Moon.ShadowEnabled = air.Sun.ShadowEnabled = group != "skyshade";
        air.Env.GlowEnabled = group != "glow";
        _game.People.Visible = group != "people";
        if (_game.View.Materials.Flora is { } flora) flora.Visible = group != "plants";
        var lights = GetTree().Root.FindChildren("*", "Light3D", true, false).OfType<Light3D>().Where(l => l is not DirectionalLight3D).ToArray();
        void Fade(Light3D light, bool whole)
        {
            _whyLights[light] = (light.DistanceFadeEnabled, light.DistanceFadeBegin, light.DistanceFadeLength, light.DistanceFadeShadow);
            light.DistanceFadeEnabled = true;
            light.DistanceFadeShadow = .01f;
            if (whole) (light.DistanceFadeBegin, light.DistanceFadeLength) = (.01f, .01f);
        }
        foreach (var light in lights)
        {
            string name = light.Name.ToString();
            bool lit = light.IsVisibleInTree();
            if (group == "base" && _at < _tourSize && lit)
                GD.Print($"LAMP {_stops[_at].Name} {name} shadow {light.ShadowEnabled} energy {light.LightEnergy:F2} away {light.GlobalPosition.DistanceTo(view.GetCamera3D().GlobalPosition):F1}");
            if (group == "lampshade" && light is OmniLight3D || group == "streetshade" && light is SpotLight3D) Fade(light, false);
            if (group == "alllamps" || group == "porch" && name.StartsWith("PorchLight") || group == "street" && name.StartsWith("StreetLight") ||
                group == "dimrooms" && name.StartsWith("RoomLight") && !light.ShadowEnabled) Fade(light, true);
        }
        if (group is "castpeople" or "casthouse")
            foreach (var mesh in GetTree().Root.FindChildren("*", "GeometryInstance3D", true, false).OfType<GeometryInstance3D>())
            {
                if (mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off) continue;
                bool person = _game.People.IsAncestorOf(mesh);
                if (person != (group == "castpeople")) continue;
                _whyCast[mesh] = mesh.CastShadow;
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
    }

    void ConfigureCut()
    {
        if (_cuts.Length == 0) return;
        var cut = Variant;
        var lane = _game.View;
        var env = _game.Air.Env;
        var view = GetViewport();
        if (cut is "half" or "edge" or "fullgi" or "player" or "steps")
        {
            RenderingServer.GISetUseHalfResolution(cut is "half" or "edge");
            if (cut == "edge")
            {
                view.Msaa3D = Viewport.Msaa.Msaa2X;
                view.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
            }
            if (cut == "player")
            {
                var q = _tour.Length == 0 ? PictureQuality.Medium : Enum.Parse<PictureQuality>(_tour[_at / _tourSize], true);
                new PictureSettings { Quality = q }.Apply(view, env, _game.Air.Sun);
                GD.Print($"PLAYER {_stops[_at].Name} {PictureSettings.Applied} scale {view.Scaling3DScale} sdfgi {env.SdfgiEnabled}");
                if (!_autoAdded) { AddChild(new FrameKeeper()); _autoAdded = true; }
            }
            else PictureSettings.SetScale(view, cut == "steps" || System.Environment.GetEnvironmentVariable("SPEED_67") == "1" ? .67f : .60f);
            _scale = view.Scaling3DScale;
            return;
        }
        if (cut.StartsWith("why-")) { Why(cut[4..], view); return; }
        if (cut.StartsWith("storm-"))
        {
            if (_tour[_at / _tourSize] == "medium") PictureSettings.SetScale(view, .6f);
            _scale = view.Scaling3DScale;
            return;
        }
        if (cut.StartsWith("pair-"))
        {
            bool medium = _tour[_at / _tourSize] == "medium";
            bool lamps = cut != "pair-base";
            bool effects = medium && cut == "pair-all";
            if (medium) PictureSettings.SetScale(view, .6f);
            int volume = effects ? 32 : 64;
            RenderingServer.EnvironmentSetVolumetricFogVolumeSize(volume, volume);
            RenderingServer.DirectionalShadowAtlasSetSize(!medium || effects ? 2048 : 4096, true);
            _game.Air.Moon.DirectionalShadowSplit1 = lamps ? .4f : .1f;
            _game.Air.Moon.ShadowBlur = lamps ? 1.6f : 1f;
            foreach (var light in GetTree().Root.FindChildren("*", "Light3D", true, false).OfType<Light3D>())
            {
                if (light.Name == "StreetLight") light.LightSize = lamps ? 0 : .12f;
                if (light.Name != "RoomLight") continue;
                light.LightSize = lamps ? 0 : .08f;
                light.ShadowBlur = lamps ? 1.4f : 1;
                light.ShadowBias = lamps ? .2f : .04f;
                light.ShadowNormalBias = lamps ? 3f : 1.2f;
            }
            _scale = view.Scaling3DScale;
            return;
        }
        if (cut.StartsWith("plant-", StringComparison.Ordinal)) lane.Materials.Flora?.TrialPlant(cut[6..]);
        if (cut.StartsWith("leaf-", StringComparison.Ordinal)) lane.Materials.Flora?.TrialCoverage(cut[5..]);
        if (cut == "auto" && !_autoAdded)
        {
            AddChild(new FrameKeeper());
            _autoAdded = true;
        }
        if (cut == "ssao") env.SsaoEnabled = false;
        if (cut == "fog") env.VolumetricFogEnabled = false;
        if (cut == "gi") env.SdfgiEnabled = false;
        if (cut == "msaa") view.Msaa3D = Viewport.Msaa.Disabled;
        if (cut == "post") { env.GlowEnabled = false; env.AdjustmentEnabled = false; }
        if (cut == "scale60") PictureSettings.SetScale(view, .6f);
        foreach (var node in lane.GetChildren().OfType<ReflectionProbe>())
            node.Visible = cut != "probes";
        if (lane.Materials.Flora is { } flora) flora.Visible = cut != "trees";
        if (lane.Materials.Tufts is { } grass) grass.Visible = cut != "grass";
        foreach (var node in lane.Batches.GetChildren().OfType<MeshInstance3D>())
            if (node.Name.ToString().EndsWith("_glass", StringComparison.Ordinal))
                node.Layers = cut == "glass" ? 0u : 1u;
        _shadowLights ??= GetTree().Root.FindChildren("*", "Light3D", true, false).OfType<Light3D>()
            .Where(light => light.ShadowEnabled).ToArray();
        foreach (var light in _shadowLights) light.ShadowEnabled = cut != "shadows";
        _game.Air.Sun.ShadowEnabled = cut != "shadows";
        if (cut.StartsWith("m60", StringComparison.Ordinal))
        {
            PictureSettings.SetScale(view, 0.6f);
            string[] features = cut.Split('-');
            lane.Materials.Flora?.TrialDetail(features.Contains("flora"));
            var sun = _game.Air.Sun;
            sun.DirectionalShadowSplit1 = features.Contains("wide") ? .30f : .10f;
            sun.DirectionalShadowBlendSplits = !features.Contains("hard");
            if (features.Contains("bias")) { sun.ShadowBias = .05f; sun.ShadowNormalBias = 1; }
            if (features.Contains("split"))
                _game.Air.Sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
            if (features.Contains("fxaa"))
            {
                view.Msaa3D = Viewport.Msaa.Disabled;
                view.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
            }
            _glow ??= Enumerable.Range(0, 7).Select(i => env.GetGlowLevel(i)).ToArray();
            for (int i = 0; i < 7; i++)
                env.SetGlowLevel(i, features.Contains("glow") && i >= 3 ? 0 : _glow[i]);
            if (features.Contains("outdoor") || features.Contains("reenter"))
                env.SdfgiEnabled = false;
        }
        LaneLights.Trial = cut.StartsWith("lamp-", StringComparison.Ordinal) ? cut[5..] : "";
        if (LaneLights.Trial != "")
        {
            PictureSettings.SetScale(view, .6f);
            view.Msaa3D = Viewport.Msaa.Disabled;
            view.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
            RenderingServer.EnvironmentSetSdfgiRayCount(LaneLights.Trial switch
            {
                "guard4" or "guard4two" or "guard4slow" => RenderingServer.EnvironmentSdfgiRayCount.Count4,
                "guard8" or "guard8two" => RenderingServer.EnvironmentSdfgiRayCount.Count8,
                _ => RenderingServer.EnvironmentSdfgiRayCount.Count16,
            });
            var mode = LaneLights.Trial;
            env.SdfgiCascades = mode.Contains("two") ? 2 : 3;
            env.SdfgiUseOcclusion = mode != "guardopen";
            RenderingServer.EnvironmentSetSdfgiFramesToUpdateLight(mode.Contains("slow")
                ? RenderingServer.EnvironmentSdfgiFramesToUpdateLight.In16Frames
                : RenderingServer.EnvironmentSdfgiFramesToUpdateLight.In4Frames);
            bool isolated = mode.StartsWith("still-guard-");
            string group = mode.Split('-').Last();
            if (mode.StartsWith("guard-tile-"))
                foreach (var material in FinishShader.All()) material.SetShaderParameter("tile_trial", int.Parse(group));
            _game.Air.Moon.ShadowEnabled = !isolated && group != "moon";
            _game.People.Visible = group != "people" && group != "empty";
            if (group == "gi") env.SdfgiEnabled = false;
            if (group == "fog") env.VolumetricFogEnabled = false;
            if (group == "glow") env.GlowEnabled = false;
            if (group == "ssao") env.SsaoEnabled = false;
            foreach (var hud in GetTree().Root.FindChildren("*","CanvasLayer",true,false).OfType<Hearth.Hud.GameHud>())
                hud.Visible = group == "hud";
            if (lane.Materials.Flora is { } plants) plants.Visible = group != "plants" && group != "empty";
            foreach (var probe in lane.GetChildren().OfType<ReflectionProbe>()) probe.Visible = group != "probes";
            foreach (var mesh in lane.Batches.GetChildren().OfType<MeshInstance3D>())
                if (mesh.Name.ToString().EndsWith("_glass")) mesh.Layers = group == "glass" ? 0u : 1u;
            foreach (var (node, state) in _changed)
                if (GodotObject.IsInstanceValid(node)) node.CastShadow = state;
            _changed.Clear();
            if (mode.StartsWith("guard-avatar-")) TrialPeople(group);
            if (isolated)
                foreach (var node in GetTree().Root.FindChildren("*","GeometryInstance3D",true,false).OfType<GeometryInstance3D>())
                {
                    if (node.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off) continue;
                    string path = node.GetPath().ToString().ToLowerInvariant();
                    bool mute = group switch
                    {
                        "decor" => path.Contains("curtain") || path.Contains("clock") || path.Contains("television") || path.Contains("_tv"),
                        "door" => path.Contains("door"),
                        "batch" => lane.Batches.IsAncestorOf(node),
                        "skin" => node is MeshInstance3D mesh && mesh.Skin != null,
                        "cast" => _game.People.IsAncestorOf(node),
                        "all" => true,
                        _ => false
                    };
                    if (!mute) continue;
                    _changed[node] = node.CastShadow;
                    node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                }
            if (mode.StartsWith("guard-study-"))
            {
                const uint actor = 1u << 15;
                foreach (var mesh in _game.People.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
                    if (mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) mesh.Layers = actor;
                foreach (var source in GetTree().Root.FindChildren("*", "Light3D", true, false).OfType<Light3D>())
                {
                    string family = source switch
                    {
                        OmniLight3D point => point.GlobalPosition.Y < 2f ? "bed" : "ceiling",
                        SpotLight3D => "spots",
                        _ => "sky"
                    };
                    if (source is OmniLight3D omni)
                    {
                        var how = group == "dual" ? OmniLight3D.ShadowMode.DualParaboloid : OmniLight3D.ShadowMode.Cube;
                        if (omni.OmniShadowMode != how) omni.OmniShadowMode = how;
                    }
                    uint mask = group == family ? source.ShadowCasterMask & ~actor : source.ShadowCasterMask | actor;
                    if (source.ShadowCasterMask != mask) source.ShadowCasterMask = mask;
                }
                if (group == "depth") env.VolumetricFogEnabled = false;
                RenderingServer.EnvironmentSetVolumetricFogVolumeSize(group == "small" ? 32 : 64, group == "small" ? 32 : 64);
                RenderingServer.DirectionalShadowAtlasSetSize(group == "atlas" ? 2048 : 4096, true);
                _glow ??= Enumerable.Range(0, 7).Select(i => env.GetGlowLevel(i)).ToArray();
                for (int i = 0; i < 7; i++) env.SetGlowLevel(i, group == "levels" && i >= 3 ? 0 : _glow[i]);
            }
            if (mode.StartsWith("guard-study-") || mode.StartsWith("guard-final-"))
            {
                var sun = _game.Air.Sun;
                sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
                sun.DirectionalShadowSplit1 = .30f;
                sun.DirectionalShadowBlendSplits = false;
            }
            if (mode.StartsWith("guard-final-"))
            {
                var goals = (System.Environment.GetEnvironmentVariable("SPEED_FINAL") ?? "").Split(',');
                bool apply = group != "before";
                TrialPeople(apply && goals.Contains("twin") ? "coarsest" : "base");
                if (apply && goals.Contains("depth")) env.VolumetricFogEnabled = false;
                int volume = apply && goals.Contains("small") ? 32 : 64;
                RenderingServer.EnvironmentSetVolumetricFogVolumeSize(volume, volume);
                RenderingServer.DirectionalShadowAtlasSetSize(apply && goals.Contains("atlas") ? 2048 : 4096, true);
                if (apply && goals.Contains("two")) env.SdfgiCascades = 2;
                if (apply && goals.Contains("open")) env.SdfgiUseOcclusion = false;
                if (apply && goals.Contains("slow")) RenderingServer.EnvironmentSetSdfgiFramesToUpdateLight(RenderingServer.EnvironmentSdfgiFramesToUpdateLight.In16Frames);
                if (apply && goals.Contains("four")) RenderingServer.EnvironmentSetSdfgiRayCount(RenderingServer.EnvironmentSdfgiRayCount.Count4);
                if (apply && goals.Contains("eight")) RenderingServer.EnvironmentSetSdfgiRayCount(RenderingServer.EnvironmentSdfgiRayCount.Count8);
                if (group.StartsWith("fsr2"))
                {
                    view.Scaling3DMode = Viewport.Scaling3DModeEnum.Fsr2;
                    view.Scaling3DScale = group.EndsWith("50") ? .50f : group.EndsWith("55") ? .55f : .60f;
                    view.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                }
            }
            GD.Print($"MUTE {mode} {_changed.Count}");
            _game.Air.Moon.DirectionalShadowMaxDistance = LaneLights.Trial.Contains("single") ? 24f : 40f;
        }
        if (_proof || LaneLights.Trial != "")
            foreach (var person in GetTree().Root.FindChildren("*", "Node3D", true, false).OfType<Hearth.People.Person>())
                person.SetProcess(_at == 0 || _tourSize > 1 || !_proof);
        _scale = view.Scaling3DScale;
    }
}
