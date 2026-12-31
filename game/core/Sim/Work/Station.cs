using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

public sealed record StationPiece(string Name, Box Bounds, double Height, Spot? Use = null, bool Shell = false);

/// <summary>One plan for the walk field, use points and the cutaway. Door faces positive Z.</summary>
public static class Station
{
    public const string Id = "police-station";

    /// <summary>The chair in here somebody sits on, standing where it is used from; null: they stand, or only walk past.</summary>
    public static (float X, float Z, float Yaw)? SeatOf(in AgentSnapshot agent)
    {
        if (agent.Walking || agent.Story != 0 || agent.X is not (>= 73 and <= 84) || agent.Z is not (>= -25 and <= -13) || agent.Action is not (null or "shift" or "talk" or "wait" or "linger") || agent.Posture == "go") return null;
        var (px, pz) = (agent.X, agent.Z);
        bool By(double x, double z, double wide, double deep) => System.Math.Abs(px - x) < wide && System.Math.Abs(pz - z) < deep;
        if (agent.Action == "shift" && By(76, -16.5, .3, .36)) return (76, -16.32f, 0);
        if (By(80.45, -16.35, .28, .28)) return (80.7f, -15.2f, System.MathF.PI / 2);
        if (By(82.55, -14.1, .28, .28)) return (82.3f, -15.2f, -System.MathF.PI / 2);
        foreach (var x in new[] { 77.55f, 81.55f }) if (By(x, -21.5, .28, .28)) return (x - .85f, -21.5f, System.MathF.PI / 2);
        return null;
    }
    public static readonly Chunk Chunk = new(Id, "Police station", "public", new(67.8, -25.2, 84.2, -12));
    public static readonly Spot Approach = new(76, -10);
    public static readonly StationPiece[] Pieces = Plan();
    public static readonly WorkSite Site = new()
    {
        Id = Id, Name = "Police station", Verb = "Take the desk", CareerId = Careers.Police, ChunkId = Id,
        MinX = 68, MaxX = 84, MinZ = -25, MaxZ = -13, DoorX = 76,
        UseX = 76, UseZ = -16.5, FocusX = 76, FocusZ = -15.45,
        Tools = Pieces.Where(p => !p.Shell).Select(p => new WorkTool(p.Bounds.X, p.Bounds.Z, p.Bounds.Sx, p.Bounds.Sz)).ToList()
    };

    public static IReadOnlyList<Waypoint> Cells(World world) => Places(world, "Cell bench");
    public static IReadOnlyList<Waypoint> Benches(World world) => Places(world, "Bench");
    public static IReadOnlyList<Waypoint> InterviewChairs(World world) => Places(world, "Visitor seat", "Officer seat");
    static IReadOnlyList<Waypoint> Places(World world, params string[] names) =>
        Careers.On(world) ? names.SelectMany(Points).ToArray() : System.Array.Empty<Waypoint>();
    public static Waypoint Bench(World world) => Points("Bench")[0];
    public static Waypoint Interview(World world) => Points("Visitor seat")[0];
    public static Waypoint Lab(World world) => Points("Lab")[0];
    static Waypoint[] Points(string name) => Pieces.Where(p => p.Name == name && p.Use.HasValue)
        .Select(p => new Waypoint(p.Use!.Value.X, p.Use.Value.Z, 0)).ToArray();

    static StationPiece[] Plan()
    {
        var parts = new List<StationPiece>();
        void Wall(double x, double z, double w, double d, bool shell = false) =>
            parts.Add(new("Wall", new(x, z, w, d), 2.75, null, shell));
        void Fit(string name, double x, double z, double w, double d, double h, double ux, double uz) =>
            parts.Add(new(name, new(x, z, w, d), h, new(ux, uz)));
        Wall(68, -19, .22, 12, true);
        Wall(84, -19, .22, 12, true);
        Wall(76, -25, 16, .22, true);
        Wall(71.45, -13, 6.9, .22, true);
        Wall(80.55, -13, 6.9, .22, true);
        Wall(73, -15.25, .18, 4.5);
        // Public door to interview at z -14.5, before the staff corridor.
        Wall(79, -13.35, .18, .7);
        Wall(79, -16.4, .18, 2.2);
        Wall(69, -17.5, 2, .18);
        Wall(74.6, -17.5, 5.6, .18);
        Wall(81.5, -17.5, 5, .18);
        Wall(73, -22.25, .18, 5.5);
        Wall(76, -22.25, .18, 5.5);
        Wall(80, -22.25, .18, 5.5);
        Wall(69, -19.5, 2, .18);
        Wall(72.75, -19.5, 1.9, .18);
        Wall(76.2, -19.5, 1.8, .18);
        Wall(80, -19.5, 2.2, .18);
        Wall(83.45, -19.5, 1.1, .18);
        void Solid(string name, double x, double z, double w, double d, double h) =>
            parts.Add(new(name, new(x, z, w, d), h));
        Solid("Filing cabinet", 68.55, -16.97, .66, .62, 1.3);
        Solid("Tea counter", 74.85, -24.55, 1.5, .6, .92);
        Solid("Cycle stand", 72.58, -12.14, 1.24, .8, .8);
        Solid("Hedge", 70, -12.27, 3, .57, .75);
        Solid("Hedge", 82.5, -12.27, 2, .57, .75);
        Solid("Flagpole", 83.7, -11.72, .34, .34, 4.44);
        Solid("Porch column", 74.46, -11.69, .44, .44, 2.55);
        Solid("Porch column", 77.54, -11.69, .44, .44, 2.55);
        Fit("Garden seat", 80.75, -11.74, 1.5, .52, .9, 80.75, -10.9);
        Fit("Notice board", 79, -12.5, 1.8, .18, 1.85, 79, -11.6);
        Fit("Desk", 76, -15.45, 2.25, .72, 1, 76, -16.5);
        Fit("Bench", 73.55, -14.35, .55, 1.7, .46, 74.4, -14.35);
        Fit("Interview", 81.5, -15.2, .8, 1.5, .76, 79.85, -15.2);
        Fit("Visitor seat", 82.3, -15.2, .5, .5, .46, 82.55, -14.1);
        Fit("Officer seat", 80.7, -15.2, .5, .5, .46, 80.45, -16.35);
        Fit("Case board", 68.25, -15.2, .2, 2.1, 1.95, 69.1, -15.2);
        Fit("Office desk", 70.35, -13.85, 1.4, .75, .76, 70.35, -14.8);
        Fit("Office desk", 72.25, -15.5, .75, 1.45, .76, 71.25, -15.5);
        Fit("Evidence", 68.55, -22, .7, 2, 1.9, 69.5, -22);
        Fit("Lab", 71, -24.25, 2.1, .85, .9, 71, -23.2);
        Solid("Lab sink", 69.25, -24.65, .54, .45, .86);
        Solid("Changing bench", 75.39, -21.9, .42, 1.38, .46);
        Fit("Lockers", 73.55, -22.5, .65, 3, 1.9, 74.6, -22.5);
        foreach (var x in new[] { 76, 80 })
        {
            Fit("Cell bench", x + .6, -21.5, .65, 1.9, .46, x + 1.55, -21.5);
            Solid("Toilet", x + 2.55, -24.55, .4, .6, .81);
            Fit("Wash", x + 3.35, -24.65, .54, .45, .86, x + 3.35, -23.91);
            parts.Add(new("Screen", new(x + 3, -23.2, 2, .12), 1.95));
        }
        return parts.ToArray();
    }
}
