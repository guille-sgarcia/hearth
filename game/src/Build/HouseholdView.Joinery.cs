using Godot;
using Hearth.View;
using System.Linq;

namespace Hearth.Build;

public partial class HouseholdView
{
    static Material Inlay => Plain("step-inlay", new Color("#ad7751"), .56f);

    static Material Moulding(MeshInstance3D node, float shade)
    {
        var colour = LaneMaterials.Authored(node.GetActiveMaterial(0))?.AlbedoColor ?? new Color("#e9dfcf");
        colour = colour.Darkened(shade);
        return Plain("moulding:" + colour.ToHtml(), colour, .64f);
    }
    static Material Reveal => Plain("sash-reveal", new Color("#59473a"), .73f);
    static Material Catch => Plain("sash-catch", new Color("#c69b53"), .31f);

    // Each baked wall stores all its panes as one mesh. Work in the trim node's
    // frame so cutaways, batching, rotation and the original window glass survive.
    public static void DressOpenings(LaneIndex lane)
    {
        // Without the roof the last lap-board joints show above the plaster. The
        // liner stops at cornice height, so extend only its top row to the cut edge.
        foreach (var (liner, _) in lane.Meshes)
        {
            var name = liner.Name.ToString();
            if (!name.Contains("-house_wall_") || !name.EndsWith("_inside")) continue;
            if (liner.GetParent().GetNodeOrNull<MeshInstance3D>(name[..^6] + "solid") is not { } wall) continue;
            var outside = liner.Transform.AffineInverse() * wall.Transform * wall.GetAabb();
            var end = outside.End.Y;
            var top = liner.GetAabb().End.Y;
            if (end <= top || end-top > .25f || liner.Mesh.GetSurfaceCount() != 1) continue;
            var arrays = liner.Mesh.SurfaceGetArrays(0);
            var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int i = 0; i < vertices.Length; i++)
                if (Mathf.Abs(vertices[i].Y-top) < .001f) vertices[i].Y = end;
            // Bridge the open board ends with a continuous cap in the same
            // surface. Keep the plaster material and the existing cutaway owner.
            using var skin = new SurfaceTool();
            skin.Begin(Mesh.PrimitiveType.Triangles);
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            for (int j = 0; j < (indices.Length == 0 ? vertices.Length : indices.Length); j++)
            {
                int i = indices.Length == 0 ? j : indices[j];
                skin.SetNormal(normals[i]);
                skin.SetUV(uv.Length == vertices.Length ? uv[i] : new Vector2(vertices[i].X+vertices[i].Z,vertices[i].Y));
                skin.AddVertex(vertices[i]);
            }
            var box = outside.Merge(liner.GetAabb());
            var low = box.Position;
            var high = box.End;
            var y = end+.002f;
            Shapes.Quad(skin,new(low.X,y,low.Z),new(high.X,y,low.Z),
                new(high.X,y,high.Z),new(low.X,y,high.Z),Vector3.Up);
            // Ash alone has clapboard jambs. The six neighbours have painted
            // frame blocks. Run the adjoining room finish to the Ash casing.
            if (name is "ash-house_wall_s_0_inside" or "ash-house_wall_s_1_inside")
            {
                bool left = name.EndsWith("_0_inside");
                float start = left ? high.X : 10.53f, stop = left ? 9.48f : low.X;
                void Panel(float a, float b, float bottom) =>
                    Shapes.Quad(skin,new(a,bottom,high.Z),new(b,bottom,high.Z),
                        new(b,end,high.Z),new(a,end,high.Z),Vector3.Back);
                Panel(start,stop,low.Y);
                if (left)
                {
                    Panel(9.48f,10.53f,2.435f);
                    Shapes.Quad(skin,new(high.X,y,2.89f),new(11.05f,y,2.89f),
                        new(11.05f,y,high.Z),new(high.X,y,high.Z),Vector3.Up);
                }
            }
            skin.GenerateTangents();
            skin.Index();
            skin.SetMaterial(liner.Mesh.SurfaceGetMaterial(0));
            liner.Mesh = skin.Commit();
        }
        DressCurtains(lane);
        foreach (var (head, _) in lane.Meshes)
        {
            if (head.Name != "ash-house_door_head") continue;
            var casing = new Shapes();
            var trim = Moulding(head, .06f);
            // Bridge both casings across the exposed ends of the lap boards.
            foreach (float side in new[] { -1f, 1f })
                Bar(casing,new(.529f*side,-1.1825f,.018f),new(.014f,2.10f,.272f),true,trim);
            Bar(casing,new(0,-.129f,.018f),new(1.05f,.012f,.272f),true,trim);
            foreach (float face in new[] { -1f, 1f })
            {
                float faceZ = face > 0 ? .157f : -.12f;
                foreach (float side in new[] { -1f, 1f })
                {
                    Bar(casing,new(.566f*side,-1.18f,faceZ),new(.082f,2.10f,.038f),true,trim);
                    Bar(casing,new(.591f*side,-1.18f,faceZ+.023f*face),new(.014f,2.10f,.016f),true,trim);
                }
                Bar(casing,new(0,-.085f,faceZ),new(1.214f,.096f,.04f),true,trim);
                Bar(casing,new(0,-.033f,faceZ+.01f*face),new(1.25f,.022f,.058f),true,trim);
            }
            Append(head, casing);
        }
        foreach (var pane in lane.Glass)
        {
            var name = pane.Name.ToString();
            if (!name.Contains("-house_wall_") || !name.EndsWith("_glass")) continue;
            if (pane.GetParent().GetNodeOrNull<MeshInstance3D>(name[..^6] + "_trim") is not { } frame) continue;
            var toFrame = frame.Transform.AffineInverse() * pane.Transform;
            var glass = toFrame * pane.GetAabb();
            bool alongX = glass.Size.X > glass.Size.Z;
            var ends = pane.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array()
                .Select(v => toFrame * v).Select(v => Mathf.RoundToInt((alongX ? v.X : v.Z) * 1000))
                .Distinct().OrderBy(v => v).ToArray();
            var shapes = new Shapes();
            for (int i = 0; i + 1 < ends.Length; i += 2)
            {
                var width = (ends[i+1] - ends[i]) * .001f;
                if (width < .25f || width > 2f) continue;
                var centre = glass.GetCenter();
                if (alongX) centre.X = (ends[i+1] + ends[i]) * .0005f;
                else centre.Z = (ends[i+1] + ends[i]) * .0005f;
                SashDetail(shapes, centre, width, glass.Size.Y, alongX, Moulding(frame, .035f), Moulding(frame, .15f));
            }
            Append(frame, shapes);
        }
        foreach (var door in lane.Doors)
        {
            if (!door.Name.ToString().EndsWith("-house_door")) continue;
            var leaf = door.GetChildren().OfType<MeshInstance3D>().FirstOrDefault(n => n.Name.ToString().EndsWith("_door_panel"));
            if (leaf == null) continue;
            var box = leaf.GetAabb();
            var shapes = new Shapes();
            var paint = Moulding(leaf, .08f);
            var w = box.Size.X;
            var bottom = box.Position.Y;
            foreach (float face in new[] { -1f, 1f })
            {
                float z = face * (box.Size.Z / 2 + .005f);
                foreach (float x in new[] { -.215f, .215f })
                    Border(shapes, new(x, bottom + .53f, z), .37f, .73f, .033f, .014f, true, paint);
                Border(shapes, new(0, .252f, z), .445f, .765f, .032f, .014f, true, paint);
                Border(shapes, new(0, .252f, z + face*.009f), .416f, .736f, .018f, .018f, true, paint);
                Bar(shapes, new(w/2-.16f, bottom+.945f,z), new(.074f,.186f,.015f), true, Catch);
                Bar(shapes, new(w/2-.16f, bottom+.901f,z+face*.01f), new(.013f,.026f,.009f), true, Reveal);
                Bar(shapes, new(w/2-.16f,bottom+.97f,z+face*.033f), new(.032f,.032f,.066f), true, Catch);
                Bar(shapes, new(w/2-.209f,bottom+.97f,z+face*.068f), new(.134f,.027f,.03f), true, Catch);
                foreach (float y in new[] { .24f, 1.04f, 1.84f })
                    Bar(shapes, new(-w/2+.023f, bottom+y,z), new(.046f,.116f,.018f), true, Catch);
            }
            Append(leaf, shapes);
        }
    }

    static void Bar(Shapes shapes, Vector3 centre, Vector3 size, bool alongX, Material material)
    {
        var half = (alongX ? size : new Vector3(size.Z, size.Y, size.X)) * .5f;
        shapes.Box(centre - half, centre + half, _ => material);
    }

    static void Border(Shapes shapes, Vector3 centre, float width, float height, float rail, float depth, bool alongX, Material material)
    {
        foreach (float side in new[] { -1f, 1f })
        {
            var end = side * (width - rail) * .5f;
            Bar(shapes, centre + (alongX ? Vector3.Right : Vector3.Back) * end, new(rail, height, depth), alongX, material);
            Bar(shapes, centre + Vector3.Up * (side * (height - rail) * .5f), new(width-2*rail, rail, depth), alongX, material);
        }
    }

    static void SashDetail(Shapes shapes, Vector3 centre, float width, float height, bool alongX, Material paint, Material shadow)
    {
        var normal = alongX ? Vector3.Back : Vector3.Right;
        foreach (float face in new[] { -1f, 1f })
        {
            var at = centre + normal * (face*.064f);
            Border(shapes, at, width+.036f, height+.036f, .034f, .038f, alongX, shadow);
            Border(shapes, at + normal * (face*.024f), width+.058f, height+.058f, .035f, .022f, alongX, paint);
            Bar(shapes, at + Vector3.Up*.014f, new(width,.044f,.042f), alongX, paint);
            Bar(shapes, at + Vector3.Up*.014f + normal*(face*.028f), new(.111f,.031f,.023f), alongX, Catch);
            Bar(shapes, at + Vector3.Up*.033f + normal*(face*.044f), new(.056f,.018f,.029f), alongX, Catch);
            Bar(shapes, centre + normal*(face*.152f) - Vector3.Up*(height*.5f+.06f), new(width+.247f,.034f,.096f), alongX, paint);
        }
    }

    // Keep each leaf or wall a single indexed node. No extra collision or use targets.
    static void Append(MeshInstance3D node, Shapes shapes)
    {
        if (shapes.Empty) return;
        var mesh = new ArrayMesh();
        foreach (var part in new[] { node.Mesh, shapes.Commit() })
        for (int i = 0; i < part.GetSurfaceCount(); i++)
        {
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, part.SurfaceGetArrays(i));
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount()-1, part.SurfaceGetMaterial(i));
        }
        node.Mesh = mesh;
    }

    static Node3D? TrimKit(BuildKit kit, string stem)
    {
        var piece = kit.Make(stem);
        if (piece == null) return null;
        var shapes = new Shapes();
        if (stem.StartsWith("window"))
        {
            SashDetail(shapes, new(.5f,.5f,0), .9f, .9f, true, Trim, Plain("sash-shadow", new Color("#c7beaf")));
            piece.AddChild(new MeshInstance3D { Name = "SashDetail", Mesh = shapes.Commit() });
        }
        else
        {
            // The kit leaf is already ajar, with its long edge along (.89,0,.45).
            foreach (float face in new[] { -1f, 1f })
            {
                foreach (float x in new[] { .30f, .67f })
                    Border(shapes, new(x, .54f, face*.021f), .32f, .76f, .028f, .016f, true, Reveal);
                Bar(shapes, new(.48f,.119f,face*.020f), new(.71f,.048f,.009f), true, Inlay);
            }
            piece.AddChild(new MeshInstance3D { Name = "PanelDetail", Mesh = shapes.Commit(), Position = new(.007f, 0, -.013f), Rotation = new(0, -.489f, 0) });
        }
        return piece;
    }

    static void StepDetail(Shapes shapes, float x, float top, float depth, float width, float riser)
    {
        // Return the bullnose into the end grain. The finished surface stays exactly at top.
        var edge = Mathf.Min(.012f, depth * .1f);
        var half = width * .5f;
        var path = new Vector2[] { new(edge,0), new(.003f,-.003f), new(0,-.010f), new(0,-.03f), new(.006f,-.04f), new(edge,-.04f) };
        var surface = shapes.On(Tread);
        Vector3 Point(Vector2 p, float z) => new(x + p.X, top + p.Y, z);
        for (int i = 1; i < path.Length; i++)
        {
            var a = path[i-1];
            var b = path[i];
            Shapes.Quad(surface, Point(a,-half), Point(b,-half), Point(b,half), Point(a,half),
                new Vector3(b.Y-a.Y, a.X-b.X, 0).Normalized());
            if (i > 1) foreach (float z in new[] { -half, half })
                Shapes.Tri(surface, Point(path[0],z), Point(a,z), Point(b,z), Vector3.Back * Mathf.Sign(z), path[0], a, b);
        }
        var band = depth*.21f;
        shapes.Box(new(x+edge,top-.04f,-half),new(x+depth,top,half),n => n.Y > .5f ? null : Tread);
        void Board(float start, float end, Material material) => Shapes.Quad(shapes.On(material),
            new(x+start,top,-half), new(x+end,top,-half), new(x+end,top,half), new(x+start,top,half), Vector3.Up);
        if (band > edge+.004f)
        {
            Board(edge,band-.004f,Tread);
            Board(band-.004f,band+.004f,Inlay);
            Board(band+.004f,depth,Tread);
        }
        else Board(edge,depth,Tread);
        // Dark reveal, a narrow wear strip and the recessed bead under each nosing.
        Bar(shapes, new(x+.012f,top-.048f,0), new(.012f,.015f,width-.044f), true, Reveal);
        if (riser > .095f) Bar(shapes, new(x+.01f,top-riser+.014f,0), new(.009f,.022f,width-.046f), true, Inlay);
    }
}
