# What each player roof costs to draw, printed once.
p='game/src/View/LaneView.cs'; s=open(p).read()
a="    public override void _Process(double delta)\n    {\n"
assert s.count(a)==1
s=s.replace(a,"""    int _counted;
    void Count()
    {
        if (++_counted != 150) return;
        foreach (var roof in GetTree().Root.FindChildren("Roof_*", "Node3D", true, false).OfType<Node3D>().Where(n => n.HasMeta("hearth_build")))
        {
            int near = 0, far = 0; long corners = 0;
            foreach (var mesh in roof.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null))
            {
                var hidden = false;
                for (Node? n = mesh; n != roof && n != null; n = n.GetParent()) if (n is Node3D { Visible: false }) hidden = true;
                if (hidden) continue;
                var count = mesh.Mesh.GetSurfaceCount();
                if (mesh.VisibilityRangeBegin <= 5) { near += count; corners += mesh.Mesh.GetFaces().Length; }
                if (mesh.VisibilityRangeEnd == 0 || mesh.VisibilityRangeEnd > 30) far += count;
            }
            GD.Print($"ROOF {roof.Name} draws near {near} far {far}, {corners / 3} triangles near");
        }
    }

"""+a+"        Count();\n")
if "using System.Linq;" not in s: s="using System.Linq;\n"+s
open(p,'w').write(s)
