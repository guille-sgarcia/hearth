using Godot;

namespace Hearth;

/// <summary>
/// Hearth's root: lights the lane, loads Cinder Lane, gives its walls and
/// floors collision for the camera and physics props, and runs the clock.
/// Command line: <c>--shot=PATH</c> renders a few frames, saves a PNG and quits;
/// <c>--hour=H</c> sets the time of day.
/// </summary>
public partial class Main : Node3D
{
    Atmosphere _air = null!;
    OrbitCamera _camera = null!;
    string? _shot;
    int _frames;

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--shot=")) _shot = arg["--shot=".Length..];
        }
        _air = new Atmosphere { Name = "Atmosphere" };
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--hour=") && float.TryParse(arg["--hour=".Length..], System.Globalization.CultureInfo.InvariantCulture, out var h)) _air.Hour = h;
            if (arg.StartsWith("--overcast=") && float.TryParse(arg["--overcast=".Length..], System.Globalization.CultureInfo.InvariantCulture, out var o)) _air.Overcast = o;
        }
        AddChild(_air);

        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        city.Name = "CinderLane";
        AddChild(city);
        Collide(city);

        _camera = new OrbitCamera { Name = "Camera" };
        AddChild(_camera);
        var ash = FindByName(city, "ash-house");
        _camera.Focus = (ash is Node3D n ? n.GlobalPosition : Vector3.Zero) + new Vector3(0, 1.2f, 0);
        _camera.Current = true;
    }

    /// <summary>Static collision for every mesh of the city, so the camera and props meet walls and floors.</summary>
    static void Collide(Node root)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Mesh is not null) mesh.CreateTrimeshCollision();
            Collide(child);
        }
    }

    static Node? FindByName(Node root, string name)
    {
        if (root.Name == name) return root;
        foreach (var child in root.GetChildren())
        {
            var found = FindByName(child, name);
            if (found is not null) return found;
        }
        return null;
    }

    public override void _Process(double delta)
    {
        if (_shot is null) return;
        _frames++;
        // SDFGI and the sky's radiance converge over a few frames.
        if (_frames < 90) return;
        GetViewport().GetTexture().GetImage().SavePng(_shot);
        GetTree().Quit();
    }
}
