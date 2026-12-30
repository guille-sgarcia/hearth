using System.Linq;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.Play;

/// <summary>Contact review in a fresh --shot lane only. No save or automatic hiring.</summary>
internal static class StationReview
{
    public static void Seat(World world)
    {
        Life.Ensure(world);
        void Place(string id, double x, double z, int rank = -1)
        {
            var a = world.Agents.First(person => person.Id == id);
            Actions.CancelAction(world, a);
            a.X = x;
            a.Z = z;
            a.Story = 0;
            if (rank < 0) return;
            Careers.TakeOn(world, a, Careers.Police);
            while (Life.JobStep(world, id) < rank && Life.Promote(world, a, false)) { }
            Shift.BeginShift(a, Station.Id, world);
        }
        Place("mira", Station.Site.UseX, Station.Site.UseZ, 1);
        Place("jonah", 80.45, -16.35, 3);
        Place("adele", 82.55, -14.1);
        Place("soren", 77.55, -21.5);
    }

    // Visible, base-level colour surfaces. Exclude shadows, engine passes and the rest of the lane.
    public static void Count(Node3D root)
    {
        int draws = 0, triangles = 0;
        foreach (var node in root.FindChildren("*", "GeometryInstance3D", true, false))
        {
            if (node is not GeometryInstance3D { } geometry || !geometry.IsVisibleInTree()) continue;
            if (node is Label3D label) { draws++; triangles += label.Text.Length * 2; continue; }
            Mesh? mesh = null;
            int copies = 1;
            if (node is MeshInstance3D single) mesh = single.Mesh;
            if (node is MultiMeshInstance3D { Multimesh: { } batch })
            {
                mesh = batch.Mesh;
                copies = batch.VisibleInstanceCount < 0 ? batch.InstanceCount : batch.VisibleInstanceCount;
            }
            if (mesh == null) continue;
            draws += mesh.GetSurfaceCount();
            triangles += mesh.GetFaces().Length / 3 * copies;
        }
        GD.Print($"Station visible near geometry: {draws} surfaces, {triangles} triangles");
    }
}
