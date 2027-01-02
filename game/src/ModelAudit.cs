using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Hearth;

/// <summary>Exercise the real runtime mesh builder on the same files that ship.</summary>
public partial class ModelAudit : Node
{
    readonly List<string> errors = new();

    public override void _Ready()
    {
        int checkedModels = 0, copies = 0, liners = 0;
        foreach (var entry in File.ReadLines(OS.GetCmdlineUserArgs()[0]))
        {
            var parts = entry.Split('\t');
            if (parts[0] == "@words") continue;
            try
            {
                if (parts[0] == "@levels")
                {
                    CheckBuilding(parts[1], double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
                    checkedModels++;
                    continue;
                }
                var doc = new GltfDocument();
                var state = new GltfState();
                if (doc.AppendFromFile(parts[1], state) != Error.Ok) throw new InvalidDataException("cannot read GLB");
                var model = (Node3D)doc.GenerateScene(state);
                AddChild(model);
                try
                {
                    if (parts[0] == "@lane")
                    {
                        var lane = Hearth.View.LaneIndex.Build(model);
                        var expected = lane.Meshes.Select(pair => pair.Mesh)
                            .Where(m => m.Name.ToString().Contains("-house_wall_") && m.Name.ToString().EndsWith("_inside"))
                            .ToDictionary(m => m, m => Corners(m) + 6 + (m.Name.ToString() switch
                            {
                                "ash-house_wall_s_0_inside" => 18,
                                "ash-house_wall_s_1_inside" => 6,
                                _ => 0,
                            }));
                        HouseholdView.DressOpenings(lane);
                        foreach (var (mesh, count) in expected)
                        {
                            if (mesh.Mesh.GetSurfaceCount() != 1 || Corners(mesh) != count)
                                throw new InvalidDataException($"{mesh.Name} needs {count} indexed corners in one plaster surface");
                            liners++;
                        }
                        CheckWallLayers(lane, expected.Keys);
                        CheckTown(lane, Path.GetDirectoryName(parts[1])!);
                        CheckStairSides();
                        CheckJoinery();
                        if (liners != 35) throw new InvalidDataException($"expected 35 house liners, found {liners}");
                        continue;
                    }
                    var near = BuildKit.Meshes(model).Where(m => m.Mesh != null).ToList();
                    if (!near.Any()) throw new InvalidDataException("empty model");
                    if (parts.Length > 2 && parts[2] == "1" && !HomeCopies.Has(parts[0]))
                        throw new InvalidDataException($"unregistered distant mesh {parts[0]}");
                    if (HomeCopies.Has(parts[0]))
                    {
                        HomeCopies.Add(model, parts[0], null);
                        var far = model.GetNodeOrNull<MeshInstance3D>("Far");
                        if (far == null)
                            throw new InvalidDataException("missing distant mesh");
                        if (near.Any(m => HomeCopies.Comes(m) && !m.VisibilityParent.IsEmpty))
                            throw new InvalidDataException("a part that comes and goes must not hang on the distant mesh");
                        near.RemoveAll(HomeCopies.Comes);
                        foreach (var m in near)
                            if (m.GetNodeOrNull<Node>(m.VisibilityParent) != far || m.VisibilityRangeEnd != 0)
                                throw new InvalidDataException("independent visibility ranges can leave a gap");
                        Compare(parts[0], model, near, far);
                        if (parts[0] == "bedroom/bedside-lamp") CheckLamp(model);
                        if (parts[0] == "bookcase") CheckRejections(model, near, far);
                        if (parts[0] == "study/bookshelf")
                        {
                            var shelf = near.Single();
                            var wood = Enumerable.Range(0, shelf.Mesh.GetSurfaceCount())
                                .Single(i => shelf.Mesh.SurfaceGetMaterial(i).ResourceName == "WalnutWood");
                            HouseholdView.TintProp(model, null);
                            var walnut = ((BaseMaterial3D)shelf.GetActiveMaterial(wood)).AlbedoColor;
                            if (walnut.R <= walnut.G || walnut.G <= walnut.B || walnut.R > .8f)
                                throw new InvalidDataException("missing default walnut finish");
                            HouseholdView.TintProp(model, "chalk");
                            var white = ((BaseMaterial3D)shelf.GetActiveMaterial(wood)).AlbedoColor;
                            if (white.R < .8f || white.G < .8f || white.B < .8f)
                                throw new InvalidDataException("missing chalk paint");
                        }
                        if (parts[0] is "television" or "living/television" || parts[0].StartsWith("home/tv-"))
                        {
                            View.TelevisionView.Attach(model, parts[0], "test-tv");
                            static ShaderMaterial? Screen(MeshInstance3D m) =>
                                Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(i => m.GetActiveMaterial(i))
                                    .OfType<ShaderMaterial>().SingleOrDefault();
                            var picture = Screen(far);
                            if (picture?.Shader == null || !near.Any(m => Screen(m) == picture))
                                throw new InvalidDataException("near and far television screens must share their shader");
                        }
                        copies++;
                    }
                    else if (near.Any(m => m.VisibilityRangeEnd > 0))
                        throw new InvalidDataException("range limit without a distant mesh");
                    checkedModels++;
                }
                finally { model.Free(); }
            }
            catch (Exception ex) { errors.Add($"{parts[1]}: {ex.Message}"); }
        }
        CheckSwatches();
        CheckHouses();
        foreach (var error in errors) GD.PushError(error);
        GD.Print($"Checked {checkedModels} models including {copies} combined copies and {liners} house liners");
        WayOut.Quit(GetTree(), errors.Count == 0 && copies > 0 ? 0 : 1);
    }

    static void CheckLamp(Node3D model)
    {
        var other = (Node3D)model.Duplicate();
        try
        {
            View.LampView.Attach(model, "bedroom/bedside-lamp", "ash-lamp");
            View.LampView.Attach(other, "bedroom/bedside-lamp", "neighbour");
            var ash = model.GetNode<View.LampView>("LampView");
            var neighbour = other.GetNode<View.LampView>("LampView");
            static BaseMaterial3D[] Shades(Node3D root) => BuildKit.Meshes(root)
                .Where(m => m.Mesh != null && m.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly)
                .SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(i => m.GetActiveMaterial(i)))
                .OfType<BaseMaterial3D>().Where(m => m.EmissionEnabled).ToArray();

            var original = Shades(other);
            var state = new View.LaneState { LampSwitch = id => id != "ash-lamp" };
            ash.Update(state);
            neighbour.Update(state);
            var off = Shades(model);
            if (off.Length < 2 || off.Any(m => m.EmissionEnergyMultiplier != 0) ||
                !Shades(other).SequenceEqual(original) || original.Any(m => m.EmissionEnergyMultiplier <= 0))
                throw new InvalidDataException("Ash's switch must isolate both copies from the neighbour");
            state.LampSwitch = _ => false;
            neighbour.Update(state);
            if (!Shades(other).SequenceEqual(off)) throw new InvalidDataException("off shades should share materials");
            state.LampSwitch = _ => true;
            neighbour.Update(state);
            ash.Update(state);
            if (!Shades(other).SequenceEqual(original) || Shades(model).Any(m => m.EmissionEnergyMultiplier != 1.4f))
                throw new InvalidDataException("switching on must restore each shade's finish and brightness");
        }
        finally { other.Free(); }
    }

    static void CheckTown(View.LaneIndex lane, string models)
    {
        // The headless audit reads source GLBs without an editor import.
        foreach (var piece in Hearth.Core.Sim.Furnish.Every)
        {
            var stem = View.FurnishProps.Stem(piece.Model);
            if (!HomeCopies.Has(stem) && piece.Kind != "television") continue;
            var path = piece.Model.StartsWith("../building/")
                ? Path.Combine(models, "../../src/building/assets", stem + ".glb")
                : Path.Combine(models, "props", piece.Model);
            using var doc = new GltfDocument();
            using var state = new GltfState();
            if (doc.AppendFromFile(Path.GetFullPath(path), state) != Error.Ok)
                throw new InvalidDataException($"missing town model for {piece.Id}");
            var node = (Node3D)doc.GenerateScene(state);
            View.FurnishProps.PlacePiece(lane, lane.City, piece, node);
            if (node.GetNodeOrNull<MeshInstance3D>("Far") == null ||
                node.GetNodeOrNull<MeshInstance3D>("Shade") == null ||
                piece.Kind == "television" && node.GetNodeOrNull<View.TelevisionView>("TelevisionView") == null)
                throw new InvalidDataException($"missing town copy or television view for {piece.Id}");
        }
    }

    static void CheckJoinery()
    {
        foreach (var design in Joinery.All)
        {
            var node = HouseholdView.JoineryMesh(BuildKit.Shared, design.Kind, design.Style)
                ?? throw new InvalidDataException($"Missing {design.Id}");
            try
            {
                var leaf = node.GetNode<MeshInstance3D>("Joinery").Mesh.GetFaces();
                // A coplanar trim face flickers even on a thin partition, since both
                // the casing and the wall scale by thickness / WallThickness.
                if (leaf.Any(v => Mathf.IsEqualApprox(Mathf.Abs(v.Z), BuildKit.WallThickness / 2)))
                    throw new InvalidDataException($"{design.Id} has trim flush with the wall");
                if (design.Kind != "door") continue;
                // Sample the installed dimensions at <= 5 mm. Only the clear opening
                // above the lower panel can be transparent. Check the stiles and top too.
                var panel = design.Style switch { "plank" => 1f, "glazed" => .48f, _ => design.Panel };
                int nx = (int)Math.Ceiling(design.Width / .005);
                int ny = (int)Math.Ceiling(design.Height / .005);
                for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    var at = new Vector2((i+.5f)/nx, (j+.5f)*BuildKit.DoorHeight/ny);
                    if (at.Y > BuildKit.DoorHeight * panel && at.Y < BuildKit.DoorHeight - .085f
                        && at.X > .085f && at.X < 1 - .085f) continue;
                    Vector2 Corner(int k) => new(leaf[k].X, leaf[k].Y);
                    bool covered = false;
                    for (int k = 0; k < leaf.Length && !covered; k += 3)
                    {
                        var a = Corner(k);
                        var b = Corner(k+1);
                        var c = Corner(k+2);
                        if (Mathf.Abs((b-a).Cross(c-a)) < 1e-8f) continue;
                        var ab = (b-a).Cross(at-a);
                        var bc = (c-b).Cross(at-b);
                        var ca = (a-c).Cross(at-c);
                        const float tolerance = 1e-7f;
                        covered = (ab >= -tolerance && bc >= -tolerance && ca >= -tolerance) ||
                                  (ab <= tolerance && bc <= tolerance && ca <= tolerance);
                    }
                    if (!covered) throw new InvalidDataException($"{design.Id} has a gap at {at}");
                }
            }
            finally { node.Free(); }
        }
    }

    static void CheckStairSides()
    {
        foreach (double yaw in new[] { 0, Math.PI / 2, -.6 })
        {
            var flight = new StairRun { Width = 1, Run = 3.2, Rotation = yaw, Story = 1 };
            var edge = Stories.StairOpening(flight, 0);
            var house = new HouseholdModel();
            house.Walls.Add(new WallSegment { A = edge[0], B = edge[1], Story = 0 });
            void Expect(bool plus, bool minus)
            {
                if (HouseholdView.OpenSides(house, flight) != (plus, minus))
                    throw new InvalidDataException($"wrong rail side at yaw {yaw}");
            }
            Expect(true, true);
            house.Walls.Add(new WallSegment { A = edge[3], B = edge[2], Story = 1 });
            Expect(false, true);
            house.Walls.Add(new WallSegment { A = edge[0], B = edge[1], Story = 1 });
            Expect(false, false);
            house.Walls.RemoveAt(1);
            Expect(true, false);
        }
    }

    static int Corners(MeshInstance3D mesh)
    {
        var arrays = mesh.Mesh.SurfaceGetArrays(0);
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        return indices.Length > 0 ? indices.Length : arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
    }

    void CheckRejections(Node3D root, List<MeshInstance3D> near, MeshInstance3D far)
    {
        void Reject(string defect)
        {
            int before = errors.Count;
            Compare("probe", root, near, far);
            if (errors.Count == before) throw new InvalidDataException($"accepted {defect} copy");
            errors.RemoveRange(before, errors.Count - before);
        }
        far.Visible = false;
        Reject("hidden");
        far.Visible = true;
        far.Position = Vector3.Right;
        Reject("shifted");
        far.Position = Vector3.Zero;
        far.MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.White };
        Reject("white");
        far.MaterialOverride = null;
    }

    // Retain the source material groups by matching their points to the combined mesh.
    // The simplifier snaps to cells no larger than 30 mm. Search the adjacent cells too.
    const float Step = .04f;
    static Vector3I Cell(Vector3 p) => (Vector3I)(p / Step).Floor();
    static Vector3 RGB(Color c) => new(c.R, c.G, c.B);

    // Every wall of the lane cut at its stub's height: both halves are there, no slot is left in the lower one,
    // and the wall is as it was once it stands again. Says how long the cutting takes.
    static void CheckStubs(View.LaneIndex lane)
    {
        var stubs = new View.StubMeshes();
        var (walls, most, all, corners) = (0, 0.0, 0.0, 0);
        var slowest = "";
        foreach (var structure in lane.Structures.Values)
        foreach (var wall in structure.Walls.Concat(structure.Jambs).Distinct())
        {
            if (wall.Mesh == null) continue;
            var (whole, before) = (wall.Mesh, wall.GetChildCount());
            var height = ((structure.FloorTop > .05f ? structure.FloorTop : .34f) + View.WallCutaway.StubRise - wall.GlobalPosition.Y) / wall.Scale.Y;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var halves = stubs.Of(whole, height);
            var took = clock.Elapsed.TotalMilliseconds;
            (walls, all) = (walls + 1, all + took);
            if (took > most) (most, slowest) = (took, wall.Name);
            if (halves == null) continue;
            foreach (var half in new[] { halves.Below, halves.Above })
                for (var s = 0; s < half.GetSurfaceCount(); s++) corners += half.SurfaceGetArrayLen(s);
            if (halves.Below.GetAabb().End.Y > halves.Height + .001f || halves.Above.GetAabb().Position.Y < halves.Height - .001f)
                throw new InvalidDataException($"{wall.Name}: cut at {halves.Height}, but the halves overlap");
            var fold = new View.FoldingWall(stubs, wall);
            foreach (var goal in new[] { 0f, 1f, 0f })
                for (var n = 0; n < 2; n++) fold.To(goal, .4f, height);
            fold.To(0, 1, height);
            if (wall.Mesh != halves.Below || View.FoldingWall.MeshOf(wall) != whole) throw new InvalidDataException($"{wall.Name}: no stub");
            fold.To(1, 1, height);
            if (wall.Mesh != whole || wall.GetChildCount() != before || wall.HasMeta("hearth_whole")) throw new InvalidDataException($"{wall.Name}: not as it was once up again");
        }
        GD.Print($"Cut {walls} walls in {all:0.0} ms, the slowest {slowest} in {most:0.00} ms, {corners} corners in the halves");
    }

    // A camera just inside or outside a reveal can hit only the liner.
    // Inspect both the transition and the settled wall in each camera mode.
    static void CheckWallLayers(View.LaneIndex lane, IEnumerable<MeshInstance3D> liners)
    {
        var cut = new View.WallCutaway(lane);
        CheckStubs(lane);
        var surrounds = lane.Dressings.Where(m => View.LaneIndex.IsDoorSurround(m.Name.ToString()))
            .ToDictionary(m => m, m => m.Transform);
        if (surrounds.Count < 27) throw new InvalidDataException("missing outside door surrounds");
        foreach (var frame in surrounds.Keys)
        {
            var plan = lane.Structures[frame.Name.ToString().Split('_')[0]].Plan;
            var at = View.LaneIndex.WorldBox(frame).GetCenter();
            float outside = Mathf.Sign(at.Z - plan.GetCenter().Y);
            var camera = new Vector3(at.X, at.Y, plan.GetCenter().Y);
            foreach (float dx in new[] { -.4f, 0f, .4f })
                cut.Update(new Vector3(at.X + dx, .34f, at.Z + outside * .8f), camera, View.WallMode.Cut, .05f);
            cut.Update(null, camera, View.WallMode.Up, 10);
            foreach (var wall in lane.Walls)
                if (!cut.AtRest(wall))
                    throw new InvalidDataException($"{wall.Name} still cut after walking past {frame.Name}");
        }
        foreach (var liner in liners)
        {
            string name = liner.Name.ToString();
            var solid = liner.GetParent().GetNode<MeshInstance3D>(name[..^6] + "solid");
            var centre = lane.Structures[name.Split('_')[0]].Plan.GetCenter();
            var inside = new Vector3(centre.X, .34f, centre.Y);
            var at = View.LaneIndex.WorldBox(solid).GetCenter();
            var outward = (at - inside) with { Y = 0 };
            outward = outward.Normalized();
            foreach (var mode in Enum.GetValues<View.WallMode>())
            foreach (var feet in new[] { inside, at + outward * .16f })
            foreach (float dt in new[] { .05f, 10f })
            {
                cut.Update(feet, at + outward * 2f + Vector3.Up, mode, dt);
                foreach (var (frame, rest) in surrounds)
                    if (!frame.Transform.IsEqualApprox(rest))
                        throw new InvalidDataException($"{frame.Name}: distorted casing in {mode}");
                if (liner.Visible != solid.Visible ||
                    solid.Visible && Mathf.Abs(cut.Up(liner) - cut.Up(solid)) > .01f)
                    throw new InvalidDataException($"{name}: exposed cladding in {mode} at {feet}");
            }
            cut.Update(null, at, View.WallMode.Up, 10);
        }
    }

    static Color Diffuse(BaseMaterial3D material)
    {
        var color = material.AlbedoColor;
        if (material.AlbedoTexture == null) return color;
        using var image = material.AlbedoTexture.GetImage();
        if (image.IsCompressed() && image.Decompress() != Error.Ok) throw new InvalidDataException("unreadable diffuse tile");
        image.Resize(1, 1, Image.Interpolation.Lanczos);
        return color * image.GetPixel(0, 0);
    }

    void Compare(string stem, Node3D root, List<MeshInstance3D> near, MeshInstance3D far)
    {
        if (far.Mesh == null || !far.Visible || far.VisibilityRangeBegin != HomeCopies.Far)
        {
            errors.Add($"{stem}: missing distant mesh");
            return;
        }
        var points = new Dictionary<Vector3I, List<(Vector3 Position, Vector3 Color)>>();
        for (int s = 0; s < far.Mesh.GetSurfaceCount(); ++s)
        {
            // (A television's picture, once it is switched in, is a shader: both copies share it, and no swatch is for it.)
            if (far.GetActiveMaterial(s) is not BaseMaterial3D material) continue;
            var farPaint = Diffuse(material);
            var arrays = far.Mesh.SurfaceGetArrays(s);
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            for (int i = 0; i < positions.Length; ++i)
            {
                var p = far.Transform * positions[i];
                var cell = Cell(p);
                if (!points.TryGetValue(cell, out var list)) points[cell] = list = new();
                var tint = material.VertexColorUseAsAlbedo
                    ? (material.VertexColorIsSrgb ? colors[i] : colors[i].LinearToSrgb())
                    : Colors.White;
                list.Add((p, RGB(farPaint * tint)));
            }
        }
        if (points.Count == 0) throw new InvalidDataException("empty distant mesh");
        Aabb? bounds = null;
        foreach (var mesh in near)
        for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); ++s)
        {
            if ((mesh.GetSurfaceOverrideMaterial(s) ?? mesh.Mesh.SurfaceGetMaterial(s)) is not BaseMaterial3D material) continue;
            if (material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && material.AlbedoColor.A < .9f) continue;
            var paint = Diffuse(material);
            if (far.Mesh.SurfaceGetMaterial(0)?.ResourceName == "fitting_copy" &&
                RenderingServer.GetCurrentRenderingMethod() == "gl_compatibility")
                paint = paint.LinearToSrgb();
            var at = HomeCopies.Under(mesh, root);
            var arrays = mesh.Mesh.SurfaceGetArrays(s);
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var colors = material.VertexColorUseAsAlbedo ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : Array.Empty<Color>();
            var delta = Vector3.Zero;
            int found = 0;
            for (int i = 0; i < positions.Length; ++i)
            {
                var p = at * positions[i];
                bounds = bounds?.Expand(p) ?? new Aabb(p, Vector3.Zero);
                var vertex = colors.Length > 0 ? colors[i] : Colors.White;
                var expected = RGB(paint * (material.VertexColorIsSrgb ? vertex : vertex.LinearToSrgb()));
                var cell = Cell(p);
                float best = float.PositiveInfinity;
                Vector3 actual = default;
                for (int x = -1; x <= 1; ++x)
                for (int y = -1; y <= 1; ++y)
                for (int z = -1; z <= 1; ++z)
                {
                    if (!points.TryGetValue(cell + new Vector3I(x,y,z), out var list)) continue;
                    foreach (var candidate in list)
                    {
                        var d = (p - candidate.Position).LengthSquared();
                        if (d >= Step * Step) continue;
                        // Adjacent groups often share a seam. Prefer the matching material
                        // within the snap radius instead of choosing an arbitrary side.
                        var score = d + .01f * (expected - candidate.Color).LengthSquared();
                        if (score < best) (best, actual) = (score, candidate.Color);
                    }
                }
                if (float.IsPositiveInfinity(best)) continue;
                delta += expected - actual;
                found++;
            }
            if (found < positions.Length * .95f || (delta / Math.Max(1,found)).Abs().Length() > .14f)
                errors.Add($"{stem}/{material.ResourceName}: matched {found}/{positions.Length}, mean RGB difference {delta / Math.Max(1, found)}");
        }
        if (bounds is Aabb box) Regions(stem, root, near, far, box);
        var actualBounds = far.Transform * far.GetAabb();
        if (bounds is not Aabb b || b.Position.DistanceTo(actualBounds.Position) > .06f || b.End.DistanceTo(actualBounds.End) > .06f)
            errors.Add($"{stem}: near {bounds} far {actualBounds}");
    }
}
