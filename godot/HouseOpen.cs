using Godot;
using Hearth.Sim;

namespace Hearth;

/// <summary>
/// The occupied house, once cinder-lane.glb is in the scene. Its roof and ceiling
/// go away, and the wall nodes that stand between the camera and the people inside
/// go away with them. Capsules take their pose from the current act. The catalog
/// props the lane file does not contain are the Sculta meshes under public/models/props.
/// </summary>
public sealed class HouseOpen
{
    public readonly record struct CapsulePose(double Drop, float HeightScale, double Yaw);

    readonly record struct Lid(string HouseId, Node3D Node);

    sealed class Wall
    {
        public string HouseId = "";
        public MeshInstance3D Mesh = null!;
        public double Cx, Cz, Nx, Nz, Half;
        public bool Measured;
    }

    /// <summary>How far past a wall's end the sightline may cross and still count as blocked.</summary>
    public const double SightMargin = 1.6;

    static readonly (string Id, string File)[] MissingProps =
    [
        ("ash-tub", "bathroom/ash-tub.glb"),
        ("ash-counter", "kitchen/ash-kitchen.glb"),
        ("ash-loft-sofa", "living/ash-loft-sofa.glb"),
        ("ash-loft-bookcase", "study/ash-loft-bookcase.glb"),
    ];

    readonly Node3D _city;
    readonly List<Lid> _lids = [];
    readonly List<Wall> _walls = [];

    HouseOpen(Node3D city) => _city = city;

    public static HouseOpen Bind(Node3D city, Node host)
    {
        var open = new HouseOpen(city);
        open.Index(city);
        open.PlaceMissing(host);
        return open;
    }

    /// <summary>
    /// Sit and sleep drop the capsule. Talk turns it toward PartnerId.
    /// A ride keeps the body on the sim, which is already walking the commute stops,
    /// and turns it to face the next one.
    /// </summary>
    public static CapsulePose PoseOf(World world, Person person)
    {
        var action = person.Action;
        if (action == null) return new CapsulePose(0, 1f, person.Yaw);
        if (action.Type == "use" && action.Verb == "sleep") return new CapsulePose(0.48, 0.45f, person.Yaw);
        if (action.Type == "use" && action.Verb == "sit") return new CapsulePose(0.30, 0.72f, person.Yaw);
        if (action.Type == "talk")
        {
            var partner = world.Agents.FirstOrDefault(agent => agent.Id == action.PartnerId);
            if (partner == null) return new CapsulePose(0, 1f, person.Yaw);
            return new CapsulePose(0, 1f, Math.Atan2(partner.X - person.X, partner.Z - person.Z));
        }
        if (action.Type == "ride" && action.Waypoints.Count > 0)
        {
            var stop = action.Waypoints[0];
            var dx = stop.X - person.X;
            var dz = stop.Z - person.Z;
            if (dx * dx + dz * dz > 1e-4) return new CapsulePose(0, 1f, Math.Atan2(dx, dz));
        }
        return new CapsulePose(0, 1f, person.Yaw);
    }

    public static Color SkyColor(string kind) => kind switch
    {
        "storm" => new Color("3e4c57"),
        "rain" => new Color("6a7d8c"),
        "fog" => new Color("c5ccd1"),
        "cloudy" => new Color("8b98a3"),
        _ => new Color("8eafc6"),
    };

    public static void Tint(Godot.Environment sky, World world)
    {
        var kind = Weather.At(world.Seed, world.Clock.Day, world.Clock.Minute);
        sky.BackgroundColor = SkyColor(kind);
    }

    public void Picture(World world, Camera3D camera)
    {
        var inside = PeopleInside(world);
        foreach (var lid in _lids) lid.Node.Visible = !inside.ContainsKey(lid.HouseId);
        var cam = camera.GlobalPosition;
        foreach (var wall in _walls)
        {
            wall.Mesh.Visible = true;
            if (!inside.TryGetValue(wall.HouseId, out var people)) continue;
            Measure(wall);
            if (wall.Half < 0.05) continue;
            foreach (var person in people)
            {
                if (!CutsSightline(wall.Cx, wall.Cz, wall.Nx, wall.Nz, wall.Half, cam.X, cam.Z, person.X, person.Z)) continue;
                wall.Mesh.Visible = false;
                break;
            }
        }
    }

    /// <summary>
    /// True when the wall plane stands between the camera and the person, and the
    /// crossing falls along the wall or just past its ends.
    /// </summary>
    public static bool CutsSightline(double cx, double cz, double nx, double nz, double half, double camX, double camZ, double x, double z)
    {
        var sideCam = (camX - cx) * nx + (camZ - cz) * nz;
        var sidePerson = (x - cx) * nx + (z - cz) * nz;
        if (sideCam * sidePerson >= 0 || Math.Abs(sidePerson) < 0.05) return false;
        var t = sideCam / (sideCam - sidePerson);
        var px = camX + (x - camX) * t;
        var pz = camZ + (z - camZ) * t;
        var along = (px - cx) * nz + (pz - cz) * nx;
        return Math.Abs(along) <= half + SightMargin;
    }

    void Index(Node node)
    {
        if (node is Node3D body)
        {
            var name = body.Name.ToString();
            foreach (var house in Catalog.Houses)
            {
                if (house.Kind != "house" || !name.StartsWith(house.Id + "_", StringComparison.Ordinal)) continue;
                if (name.Contains("_roof", StringComparison.Ordinal) || name.Contains("_ceiling", StringComparison.Ordinal))
                    _lids.Add(new Lid(house.Id, body));
                else if (name.Contains("_wall_", StringComparison.Ordinal) && body is MeshInstance3D mesh)
                    _walls.Add(new Wall { HouseId = house.Id, Mesh = mesh });
                break;
            }
        }
        foreach (var child in node.GetChildren()) Index(child);
    }

    void PlaceMissing(Node host)
    {
        var props = Catalog.TemplateObjects();
        foreach (var (id, file) in MissingProps)
        {
            var prop = props.FirstOrDefault(item => item.Id == id);
            if (prop == null || _city.FindChild(id, true, false) != null) continue;
            var node = LoadProp(file);
            if (node == null) continue;
            node.Name = id;
            var floor = prop.Story > 0 ? Rules.UpperSlabTop : Rules.FinishedFloor;
            node.Position = new Vector3((float)prop.X, (float)floor, (float)prop.Z);
            node.Rotation = new Vector3(0, (float)prop.Yaw, 0);
            host.AddChild(node);
        }
    }

    static Node3D? LoadProp(string relative)
    {
        var root = ProjectSettings.GlobalizePath("res://");
        var glb = Path.GetFullPath(Path.Combine(root, "..", "public", "models", "props", relative));
        if (!File.Exists(glb)) return null;
        var doc = new GltfDocument();
        var state = new GltfState();
        if (doc.AppendFromFile(glb, state) != Error.Ok) return null;
        return doc.GenerateScene(state) as Node3D;
    }

    static Dictionary<string, List<Person>> PeopleInside(World world)
    {
        var found = new Dictionary<string, List<Person>>();
        foreach (var house in Catalog.Houses)
        {
            if (house.Kind != "house") continue;
            foreach (var person in world.Agents)
            {
                if (!Rules.InsideHouse(house, person.X, person.Z)) continue;
                if (!found.TryGetValue(house.Id, out var list))
                {
                    list = [];
                    found[house.Id] = list;
                }
                list.Add(person);
            }
        }
        return found;
    }

    static void Measure(Wall wall)
    {
        if (wall.Measured) return;
        wall.Measured = true;
        var aabb = wall.Mesh.GetAabb();
        var xf = wall.Mesh.GlobalTransform;
        var pos = aabb.Position;
        var size = aabb.Size;
        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
        for (var i = 0; i < 8; i++)
        {
            var corner = xf * (pos + new Vector3((i & 1) == 0 ? 0 : size.X, (i & 2) == 0 ? 0 : size.Y, (i & 4) == 0 ? 0 : size.Z));
            if (corner.X < minX) minX = corner.X;
            if (corner.X > maxX) maxX = corner.X;
            if (corner.Z < minZ) minZ = corner.Z;
            if (corner.Z > maxZ) maxZ = corner.Z;
        }
        if (double.IsInfinity(minX)) return;
        var sx = maxX - minX;
        var sz = maxZ - minZ;
        var alongZ = sx < sz;
        wall.Cx = (minX + maxX) / 2;
        wall.Cz = (minZ + maxZ) / 2;
        wall.Nx = alongZ ? 1 : 0;
        wall.Nz = alongZ ? 0 : 1;
        wall.Half = (alongZ ? sz : sx) / 2;
    }
}
