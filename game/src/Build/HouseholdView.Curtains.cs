using Godot;
using Hearth.View;

namespace Hearth.Build;

public partial class HouseholdView
{
    // Both leaves share the existing cutaway mesh. The rail keeps its own finish and
    // contains all the rings, finials and brackets, so hanging hardware costs no nodes.
    static void DressCurtains(LaneIndex lane)
    {
        foreach (var node in lane.Dressings)
        {
            var name = node.Name.ToString();
            if (!name.StartsWith("ash_curtain_")) continue;
            bool alongX = node.GetAabb().Size.X > node.GetAabb().Size.Z;
            var u = alongX ? Vector3.Right : Vector3.Back;
            var z = alongX ? Vector3.Back : Vector3.Left;
            var shapes = new Shapes();
            var surface = shapes.On(node.GetActiveMaterial(0));
            bool bedside = name.StartsWith("ash_curtain_s_");
            bool rail = name.EndsWith("_rod");
            var up = Vector3.Up;
            Vector3 At(float x, float y, float depth) => u*x + up*y + z*depth;

            // Profiles of revolution about the pole, including the bore of each ring.
            void Turn(params Vector2[] profile)
            {
                Vector3 Radius(int i) => up*Mathf.Cos(i*Mathf.Tau/10) + z*Mathf.Sin(i*Mathf.Tau/10);
                Vector3 Point(Vector2 p, int i) => At(p.X,2.085f,0) + Radius(i)*p.Y;
                for (int i = 0; i < 10; i++)
                for (int k = 1; k < profile.Length; k++)
                {
                    var a = profile[k-1];
                    var b = profile[k];
                    var normal = ((Radius(i)+Radius(i+1)).Normalized()*(b.X-a.X) - u*(b.Y-a.Y)).Normalized();
                    Shapes.Quad(surface, Point(a,i), Point(a,i+1), Point(b,i+1), Point(b,i), normal);
                }
            }

            if (rail) Turn(new(-.63f,.001f), new(-.629f,.025f), new(-.6f,.033f), new(-.58f,.014f),
                new(.58f,.014f), new(.6f,.033f), new(.629f,.025f), new(.63f,.001f));
            foreach (float side in new[] { -1f, 1f })
            {
                if (rail)
                {
                    Bar(shapes, At(.565f*side,2.085f,-.068f), new(.024f,.026f,.148f), alongX, node.GetActiveMaterial(0));
                    for (int i = 0; i < 4; i++)
                    {
                        float x = side*(.253f+.086f*i);
                        Turn(new(x-.006f,.023f),new(x-.006f,.034f),new(x+.006f,.034f),
                            new(x+.006f,.023f),new(x-.006f,.023f));
                    }
                    continue;
                }
                // The pleats spread gently below the heading. Close the cut edges and
                // the rolled lower hem, so the cloth also reads from outside the window.
                Vector3 Fold(int i, float t, float face)
                {
                    float f = i/24f;
                    float wave = Mathf.Sin(f*Mathf.Tau*3 + .22f*t);
                    float x = side*(.253f+.258f*f + t*(f-.46f)*.064f);
                    // Above the two south beds the panels stop above the oak
                    // headboard and gather inside the adjacent brass bedposts.
                    if (bedside) x -= side*.145f*f*Mathf.SmoothStep(0, .69f, t);
                    float y = 2.058f - t*((bedside ? .78f : 1.232f)+.009f*wave);
                    // A 55 mm kick at the hem keeps the deepest pleat clear of the projecting sill.
                    float depth = .055f*t*t + (.025f+.009f*t)*wave + face*(t >= .98f ? .007f : .004f);
                    return At(x,y,depth);
                }
                var bands = new[] { 0f, .045f, .55f, .98f, 1f };
                for (int i = 0; i < 24; i++)
                {
                    foreach (float t in new[] { 0f, 1f })
                        Shapes.Quad(surface,Fold(i,t,-1),Fold(i+1,t,-1),Fold(i+1,t,1),Fold(i,t,1),t == 0 ? up : -up);
                    for (int j = 1; j < bands.Length; j++)
                    {
                        var a = bands[j-1];
                        var b = bands[j];
                        foreach (float face in new[] { -1f, 1f })
                        {
                            var p = Fold(i,a,face);
                            var q = Fold(i+1,a,face);
                            var normal = (q-p).Cross(Fold(i,b,face)-p).Normalized();
                            if (normal.Dot(z)*face < 0) normal = -normal;
                            Shapes.Quad(surface,p,q,Fold(i+1,b,face),Fold(i,b,face),normal);
                        }
                        if (i != 0 && i != 23) continue;
                        int end = i == 0 ? 0 : 24;
                        Shapes.Quad(surface,Fold(end,a,-1),Fold(end,b,-1),Fold(end,b,1),Fold(end,a,1),
                            u*(end == 0 ? -side : side));
                    }
                }
            }
            node.Mesh = shapes.Commit();
        }
    }
}
