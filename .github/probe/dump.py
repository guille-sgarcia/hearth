# The pieces in and over the bakery, printed while DUMP is set.
p='game/src/View/LaneView.cs'; s=open(p).read()
a="""    public override void _Process(double delta)
    {
"""
assert s.count(a)==1
s=s.replace(a,"""    int _dumped;
    void Dump()
    {
        if (++_dumped % 100 != 0) return;
        GD.Print($"DUMP frame {_dumped} camera {Camera.GlobalPosition} near {Camera.Near}");
        foreach (var node in GetTree().Root.FindChildren("*", "GeometryInstance3D", true, false))
        {
            if (node is not GeometryInstance3D mesh || !mesh.IsVisibleInTree() || mesh.Layers == 0) continue;
            var box = mesh.GlobalTransform * mesh.GetAabb();
            if (box.End.X < 59.5f || box.Position.X > 63.5f || box.End.Z < 4.3f || box.Position.Z > 8 || box.End.Y < 0.3f || box.Size.X < 1.5f || box.Size.Z < 1.5f) continue;
            GD.Print($"DUMP {_dumped} {mesh.GetClass()} {mesh.GetPath()} x {box.Position.X:0.0}..{box.End.X:0.0} y {box.Position.Y:0.00}..{box.End.Y:0.00} z {box.Position.Z:0.0}..{box.End.Z:0.0} {mesh.GIMode} casts {mesh.CastShadow}");
        }
    }

"""+a+"""        if (OS.GetEnvironment("DUMP") != "") Dump();
""")
open(p,'w').write(s)
