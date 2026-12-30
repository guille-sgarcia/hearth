using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>Temporary fittings drawn from the same footprints as the sim.</summary>
public partial class StationShell : Node3D
{
    readonly Node3D inside = new() { Name = "Interior" };
    readonly Node3D cover = new() { Name = "Roof" };
    readonly Node3D front = new() { Name = "Front" };
    readonly Dictionary<string, StandardMaterial3D> materials = new();
    readonly BoxMesh cube = new();
    const string Navy = "233d55", Trim = "e2c385", Stone = "e2dac7", Wood = "a16c45";

    void Part(Node3D parent, string name, double x, double y, double z, double w, double h, double d, string color)
    {
        if (!materials.TryGetValue(color, out var material))
            materials[color] = material = new StandardMaterial3D { AlbedoColor = new Color(color), Roughness = .82f };
        parent.AddChild(new MeshInstance3D
        {
            Name = name, Mesh = cube, MaterialOverride = material,
            Position = new((float)x, (float)y, (float)z), Scale = new((float)w, (float)h, (float)d)
        });
    }

    public override void _Ready()
    {
        AddChild(inside);
        AddChild(cover);
        AddChild(front);
        Part(this, "Approach", 76, .012, -11.72, 2.16, .045, 2.48, "c7bca7");
        Part(this, "Foundation", 76, -.04, -19, 16.25, .14, 12.25, "b9b1a1");
        Part(cover, "Eaves", 76, 2.81, -19, 16.65, .22, 12.65, Navy);
        Part(cover, "Roof", 76, 3, -19, 16.3, .22, 12.3, "436473");
        Part(front, "Canopy", 76, 2.57, -12.58, 4, .18, 1.24, Navy);
        Part(front, "Sign", 76, 2.8, -11.99, 3.9, .54, .12, Navy);
        front.AddChild(new Label3D { Text = "POLICE", Position = new(76, 2.8f, -11.9f),
            FontSize = 80, PixelSize = .005f, Modulate = new Color(Trim), OutlineSize = 0 });
        foreach (var x in new[] { 69.6, 72, 80, 82.4 })
        {
            Part(front, "Frame", x, 1.52, -12.85, 1.62, 1.5, .12, Navy);
            Part(front, "Glass", x, 1.52, -12.77, 1.42, 1.3, .06, "8daeb2");
            Part(front, "Mullion", x, 1.52, -12.7, .08, 1.3, .08, Stone);
        }
        foreach (var item in Station.Pieces)
        {
            var b = item.Bounds;
            var wall = item.Name == "Wall";
            var board = item.Name.EndsWith("board");
            var parent = item.Name == "Notice board" ? this : item.Shell ? b.Z == -13 ? front : this : inside;
            var height = wall && !item.Shell ? 1.3 : item.Height;
            var color = wall ? Stone : board ? "956b47" : item.Name switch
            {
                "Lockers" or "Evidence" or "Screen" => "618388",
                "Lab" or "Wash" => "d3e1dd", "Desk" => Navy, _ => Wood
            };
            Part(parent, item.Name, b.X, height / 2, b.Z, b.Sx, height, b.Sz, color);
            if (wall) Part(parent, "Trim", b.X, height, b.Z, b.Sx + .02, .075, b.Sz + .02, Navy);
            if (board)
                for (int i = 0; i < 3; i++)
                    Part(parent, "Note", b.X + (b.Sx > 1 ? (i - 1) * .45 : .115), 1.25 + i % 2 * .2,
                        b.Z + (b.Sz > 1 ? (i - 1) * .48 : .1), b.Sx > 1 ? .35 : .02, .38, b.Sz > 1 ? .35 : .02, i == 1 ? Trim : Stone);
            if (item.Name is "Desk" or "Lab" or "Interview" or "Office desk")
                Part(parent, "Worktop", b.X, height, b.Z, b.Sx + .06, .065, b.Sz + .06, Trim);
        }
        // A self-lit strip marks the night counter without adding a shadow pass.
        Part(inside, "Desk light", 76, .91, -15.07, 1.95, .05, .04, "ffe3b4");
        materials["ffe3b4"].EmissionEnabled = true;
        materials["ffe3b4"].Emission = new Color("ffe3b4");
    }

    public override void _Process(double delta)
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null) return;
        var eye = camera.GlobalPosition;
        var focus = camera is OrbitCamera orbit ? orbit.Focus : eye;
        var open = focus.X is > 67 and < 85 && focus.Z is > -26 and < -12 &&
            eye.DistanceSquaredTo(new Vector3(76, 1, -19)) < 34 * 34;
        inside.Visible = open;
        cover.Visible = front.Visible = !open;
    }
}
