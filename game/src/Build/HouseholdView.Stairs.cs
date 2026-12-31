using System.Linq;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

public partial class HouseholdView
{
    // Sample along each local edge so a wall across the landing does not
    // suppress a whole rail, and two collinear wall runs count as one.
    public static (bool Plus, bool Minus) OpenSides(HouseholdModel model, StairRun stair)
    {
        var corners = Stories.StairOpening(stair, 0);
        var level = System.Math.Min(Stories.StoryOf(stair.Story), Stories.DestinationStory(stair));
        bool Open(Vec2 a, Vec2 b)
        {
            foreach (var t in new[] { .16, .5, .84 })
            {
                var at = new Vec2(a.X+(b.X-a.X)*t, a.Z+(b.Z-a.Z)*t);
                if (!model.Walls.Any(w => Stories.StoryOf(w.Story) == level &&
                    Geom.DistToSegment(w.A, w.B, at) <= .12 + w.Thickness / 2)) return true;
            }
            return false;
        }
        return (Open(corners[3], corners[2]), Open(corners[0], corners[1]));
    }

    // The straight flight climbs in local +X.
    // Rail and storage share the four tread surfaces and leave the walk field alone.
    static void StairJoinery(Shapes shapes, int steps, float depth, float riser, float width, int sign, bool cupboard)
    {
        float half = depth * steps / 2, side = sign * width / 2;
        float first = -half + depth / 2, last = -first, railZ = side - sign * .048f;
        float Height(float x) => riser + (x-first) * riser / depth;

        void Beam(float x0, float x1, float offset, float z, float h, float d, Material mat)
        {
            var st = shapes.On(mat);
            var a = new Vector3(x0, Height(x0)+offset, z);
            var b = new Vector3(x1, Height(x1)+offset, z);
            var y = Vector3.Up * h;
            var r = Vector3.Back * d;
            var normal = new Vector3(-riser, depth, 0).Normalized();
            Shapes.Quad(st,a,b,b+r,a+r,-normal);
            Shapes.Quad(st,a+y,b+y,b+y+r,a+y+r,normal);
            Shapes.Quad(st,a,b,b+y,a+y,Vector3.Forward);
            Shapes.Quad(st,a+r,b+r,b+y+r,a+y+r,Vector3.Back);
            Shapes.Quad(st,a,a+y,a+y+r,a+r,Vector3.Left);
            Shapes.Quad(st,b,b+y,b+y+r,b+r,Vector3.Right);
        }

        void Newel(float x)
        {
            float top = Height(x);
            Bar(shapes,new(x,top+.36f,railZ),new(.077f,.72f,.077f),true,Riser);
            Bar(shapes,new(x,top+.067f,railZ),new(.096f,.134f,.096f),true,Inlay);
            var st = shapes.On(Tread);
            var profile = new Vector2[] { new(.68f,.046f), new(.71f,.046f), new(.75f,.027f),
                new(.79f,.042f), new(.88f,.042f), new(.89f,.055f), new(.912f,.055f),
                new(.92f,.029f), new(.95f,.043f), new(.98f,.029f), new(.989f,0) };
            Vector3 Direction(int i) => new(Mathf.Cos(i*Mathf.Tau/10),0,Mathf.Sin(i*Mathf.Tau/10));
            Vector3 Point(int i,Vector2 p) => new Vector3(x,top+p.X,railZ) + Direction(i)*p.Y;
            for (int i = 0; i < 10; i++)
            for (int j = 1; j < profile.Length; j++)
            {
                var a = profile[j-1];
                var b = profile[j];
                var n = ((Direction(i)+Direction(i+1)).Normalized()*(b.X-a.X) + Vector3.Up*(a.Y-b.Y)).Normalized();
                if (b.Y == 0)
                    Shapes.Tri(st, Point(i,a),Point(i+1,a),Point(i,b),n,Vector2.Zero,Vector2.Right,Vector2.Down);
                else Shapes.Quad(st,Point(i,a),Point(i+1,a),Point(i+1,b),Point(i,b),n);
            }
        }

        Newel(first);
        Newel(last);
        Beam(first,last,.817f,railZ-.019f,.024f,.038f,Riser);
        Beam(first,last,.841f,railZ-.028f,.038f,.056f,Tread);
        for (int i = 1; i < steps-1; i++)
        {
            float x = first + i*depth;
            Bar(shapes,new(x,Height(x)+.413f,railZ),new(.025f,.826f,.025f),true,Reveal);
        }
        // Keep the sloping return above the floor and below the tread noses.
        float start = Mathf.Max(-half, first + (.303f-riser)*depth/riser);
        Beam(start,half,-.30f,side-sign*.0015f-.0175f,.15f,.035f,Inlay);
        Beam(start,half,-.175f,side+sign*.0205f-.0045f,.025f,.009f,Tread);

        if (!cupboard) return;
        float w = Mathf.Min(.76f, half*.48f), centre = half-w/2-.09f;
        float h = Mathf.Min(1.82f, Height(centre-w/2)-.36f);
        if (h < .82f) return;
        Bar(shapes,new(centre,h/2,side-sign*.014f),new(w,h,.018f),true,Reveal);
        Bar(shapes,new(centre,h/2,side),new(w-.036f,h-.036f,.018f),true,Riser);
        Border(shapes,new(centre,h/2,side+sign*.012f),w-.042f,h-.05f,.038f,.017f,true,Inlay);
        foreach (float f in new[] { .27f, .73f })
            Border(shapes,new(centre,h*f,side+sign*.012f),w-.194f,h*.46f-.112f,.024f,.012f,true,Inlay);
        Bar(shapes,new(centre-w*.34f,h*.51f,side+sign*.03f),new(.026f,.133f,.041f),true,Tread);
    }
}
