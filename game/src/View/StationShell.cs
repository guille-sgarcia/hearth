using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>One imported mesh per visibility group. The yard stays when the roof comes off.</summary>
public partial class StationShell : Node3D
{
    Node3D rooms = null!, facade = null!;
    readonly Vector3 centre = WorkplaceShells.PlaceOf(Station.Site);

    public override void _Ready()
    {
        var path = WorkplaceShells.PathOf(Station.Id);
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"StationShell: no {path}, run tools/sync-models.sh");
            SetProcess(false);
            return;
        }
        var shell = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        shell.Position = centre;
        AddChild(shell);
        rooms = (Node3D)shell.FindChild("Rooms", true, false);
        facade = (Node3D)shell.FindChild("Facade", true, false);
        rooms.Visible = false;
        // The importer can replace the first untextured surface with a white default.
        // All three groups start with painted masonry, including the brick courses.
        var masonry = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .87f };
        foreach (var node in shell.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            // Use the imported mesh LODs. Keep the broad colour groups on all levels.
            mesh.LodBias = .7f;
            mesh.SetSurfaceOverrideMaterial(0, masonry);
            for (int i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++)
            {
                if (mesh.GetActiveMaterial(i) is not StandardMaterial3D { ResourceName: "Opal" } source) continue;
                var glow = (StandardMaterial3D)source.Duplicate();
                glow.EmissionEnabled = true;
                glow.Emission = mesh == facade ? new Color("208aff") : new Color("ffde90");
                glow.EmissionEnergyMultiplier = 1.6f;
                mesh.SetSurfaceOverrideMaterial(i, glow);
            }
        }
        facade.AddChild(new Label3D { Text = "POLICE", Position = new(0, 2.68f, 7.75f),
            FontSize = 72, PixelSize = .0046f, Modulate = new Color("ffe3a4"), OutlineSize = 0 });
        Partitions();
    }

    // Cutaway walls follow the walking plan. Keep the bar openings between cells.
    void Partitions()
    {
        var walls = new List<(Vector3 Size, Vector3 Position, Color Paint)>();
        foreach (var part in Station.Pieces)
        {
            if (part.Name != "Wall") continue;
            var b = part.Bounds;
            if (b.Z == -13) continue;
            var height = b.Z == -25 ? 2.65f : b.Z == -19.5 && b.X >= 76 ? .15f : 1.16f;
            void Band(float y, float h, float pad, string color) => walls.Add((
                new((float)b.Sx + pad, h, (float)b.Sz + pad),
                new((float)b.X - centre.X, y, (float)b.Z - centre.Z), new Color(color)));
            Band(height / 2, height, 0, "ece1c9");
            Band(height * .24f, height * .48f, .014f, "779a94");
            Band(height, .065f, .035f, "365767");
        }
        var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true, Mesh = new BoxMesh { Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true } },
            InstanceCount = walls.Count };
        for (int i = 0; i < walls.Count; i++)
        {
            var (size, position, paint) = walls[i];
            batch.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(size), position));
            batch.SetInstanceColor(i, paint);
        }
        rooms.AddChild(new MultiMeshInstance3D { Multimesh = batch });
    }

    public override void _Process(double delta)
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null) return;
        var eye = camera.GlobalPosition;
        var focus = camera is OrbitCamera orbit ? orbit.Focus : eye;
        var open = focus.X is > 67 and < 85 && focus.Z is > -26 and < -12 &&
            eye.DistanceSquaredTo(centre) < 34 * 34;
        if (rooms.Visible == open) return;
        rooms.Visible = open;
        facade.Visible = !open;
    }
}
