using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;
using Hearth.Play;

namespace Hearth.View;

/// <summary>One imported mesh per visibility group. The yard stays when the roof comes off.</summary>
public partial class StationShell : Node3D
{
    public LaneView Lane { get; init; } = null!;
    public PlaySession Session { get; init; } = null!;
    Node3D wallArt = null!, rooms = null!, facade = null!, frontage = null!;
    readonly MeshInstance3D[] gates = new MeshInstance3D[2];
    readonly OmniLight3D[] bulbs = new OmniLight3D[2];
    /// <summary>Over the front desk, the office, the interview room and the cells: somebody is always up here.</summary>
    static readonly Vector3[] CEILING = { new(0, 2.5f, 3.2f), new(-5.6f, 2.5f, 3.2f), new(5.2f, 2.5f, 3.4f), new(1.6f, 2.5f, -2.6f) };
    readonly OmniLight3D[] indoors = new OmniLight3D[CEILING.Length];
    readonly StationBoard board = new();
    readonly Vector3 centre = WorkplaceShells.PlaceOf(Station.Site);

    internal static (Node3D, Node3D, Node3D, Node3D) Prepare(Node3D shell, LaneMaterials? materials)
    {
        var rooms = (Node3D)shell.FindChild("Rooms", true, false);
        var facade = (Node3D)shell.FindChild("Facade", true, false);
        var frontage = (Node3D)shell.FindChild("Frontage", true, false);
        if (materials?.Flora is { } flora) flora.StationFrontage = frontage;
        var wallArt = (Node3D)shell.FindChild("WallArt", true, false);
        wallArt.Reparent(rooms, false);
        rooms.Visible = false;
        // The importer can replace the first untextured surface with a white default.
        // All three groups start with painted masonry, including the brick courses.
        var masonry = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .87f };
        foreach (var node in shell.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            // Use the imported mesh LODs. Keep the broad colour groups on all levels.
            mesh.LodBias = .7f;
            if (mesh.Name != "Grille") mesh.SetSurfaceOverrideMaterial(0, masonry);
            for (int i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++)
            {
                if (mesh.GetActiveMaterial(i) is not StandardMaterial3D source) continue;
                if (materials != null && source.ResourceName == "Paned") mesh.SetSurfaceOverrideMaterial(i, materials.Glass.Pane);
                if (source.ResourceName != "Opal") continue;
                var glow = (StandardMaterial3D)source.Duplicate();
                glow.EmissionEnabled = true;
                glow.Emission = mesh == facade ? new Color("208aff") : new Color("ffde90");
                glow.EmissionEnergyMultiplier = 1.6f;
                mesh.SetSurfaceOverrideMaterial(i, glow);
            }
        }
        shell.FindChild("Grille", true, false).Reparent(rooms, false);
        // The bounced light keeps still things in its store even once they are hidden. The closed building would go on
        // shutting the light out of the opened rooms, whose shadows then turn black (LaneIndex does this for the lane's roofs).
        foreach (var part in new[] { facade, frontage })
        {
            if (part is GeometryInstance3D self) self.GIMode = GeometryInstance3D.GIModeEnum.Dynamic;
            foreach (var node in part.FindChildren("*", "GeometryInstance3D", true, false))
                ((GeometryInstance3D)node).GIMode = GeometryInstance3D.GIModeEnum.Dynamic;
        }
        return (rooms, facade, frontage, wallArt);
    }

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
        (rooms, facade, frontage, wallArt) = Prepare(shell, Lane.Materials);
        facade.AddChild(new Label3D { Text = "POLICE", Position = new(0, 2.68f, 7.75f),
            FontSize = 72, PixelSize = .0046f, Modulate = new Color("ffe3a4"), OutlineSize = 0 });
        var grille = (MeshInstance3D)shell.FindChild("Grille", true, false);

        for (int i = 0; i < 2; i++)
        {
            gates[i] = i == 0 ? grille : new MeshInstance3D { Mesh = grille.Mesh, Name = "SecondGrille" };
            if (i != 0) rooms.AddChild(gates[i]);
            gates[i].Position = new(2 + i * 4, 0, -.61f);
            bulbs[i] = new OmniLight3D { Position = new(i == 0 ? -1.54f : 1.54f, 2.04f, 7.71f),
                LightColor = new Color("4faaff"), OmniRange = 2.45f, ShadowEnabled = false,
                DistanceFadeEnabled = true, DistanceFadeBegin = 22, DistanceFadeLength = 8 };
            facade.AddChild(bulbs[i]);
        }
        for (int i = 0; i < indoors.Length; i++)
            rooms.AddChild(indoors[i] = new OmniLight3D { Position = CEILING[i], LightColor = new Color("ffdfae"), OmniRange = 7.5f, OmniAttenuation = 1.1f,
                ShadowEnabled = false, Visible = false, LightSpecular = .2f });
        rooms.AddChild(board);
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
        if (rooms.Visible != open)
        {
            rooms.Visible = open;
            facade.Visible = frontage.Visible = !open;
        }
        if (!open)
        {
            var dark = LampClock.Darkness(Lane.State.Hour);
            foreach (var lamp in bulbs)
            {
                lamp.Visible = dark > .02f;
                lamp.LightEnergy = dark * 1.35f;
            }
            return;
        }
        var night = LampClock.Darkness(Lane.State.Hour);
        foreach (var lamp in indoors)
        {
            lamp.Visible = night > .02f;
            lamp.LightEnergy = night * 1.25f;
        }
        wallArt.Visible = Lane.State.Walls == WallMode.Up;
        for (int i = 0; i < gates.Length; i++)
        {
            float x = 2 + 4 * i;
            bool near = false;
            foreach (var body in Lane.State.Bodies)
                if (Mathf.Abs(body.X - 76 - x) < 1.12f && Mathf.Abs(body.Z + 19.5f) < 1.45f)
                { near = true; break; }
            var gate = gates[i];
            gate.Position = gate.Position.MoveToward(new Vector3(x - (near ? 1.87f : 0), 0, -.61f), (float)delta * 3.6f);
        }
        board.Refresh(Session);
    }
}
