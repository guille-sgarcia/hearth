using Layout = Hearth.Core.Sim.Layout;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using System;
using System.Collections.Generic;

namespace Hearth.View;

// No physics, names or person meshes. One cached colour surface per place.
internal sealed class CaseViews
{
    readonly List<(CrimeScene Scene, MeshInstance3D Node)> shown = new();
    double revision, clock;

    internal void Sync(Node parent, IReadOnlyList<CrimeScene> scenes, LaneState lane, double build, double dt)
    {
        if (scenes.Count == 0 && shown.Count == 0) return;
        clock += dt;
        while (shown.Count > scenes.Count)
        {
            shown[^1].Node.QueueFree();
            shown.RemoveAt(shown.Count - 1);
        }
        for (int i = 0; i < scenes.Count; i++)
        {
            var s = scenes[i];
            float x = (float)s.X, z = (float)s.Z;
            var node = i < shown.Count ? shown[i].Node : null;
            if (node == null)
            {
                node = new MeshInstance3D { Name = "LaneTrace", VisibilityRangeEnd = 35, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                parent.AddChild(node);
                shown.Add((s, node));
            }
            var house = Layout.InsideClosedHouse(x, z);
            var focus = lane.Player ?? Vector3.Zero;
            // (A workplace has a roof and walls too: only from inside is there anything to see in it.)
            var shop = house == null ? Workplaces.InsideWorkplace(x, z) : null;
            node.Visible = (house == null || Layout.InsideClosedHouse(focus.X, focus.Z)?.Id == house.Id)
                && (shop == null || Workplaces.InsideWorkplace(focus.X, focus.Z)?.Id == shop.Id)
                && (s.Story == 0 || focus.Y > 2.1f);
            if (!node.Visible) { node.Mesh = null; continue; }
            var old = shown[i].Scene;
            if (node.Mesh == null || build != revision || old.Kind != s.Kind || old.Story != s.Story ||
                (s.Kind != "dust" && (old.X != s.X || old.Z != s.Z)))
            {
                node.Mesh = Make(s);
                shown[i] = (s, node);
            }
            if (s.Kind == "dust")
            {
                node.Position = new(x, Ground(x,z,s.Story), z);
                node.Rotation = new(0, (float)clock * 2, .09f * MathF.Sin((float)clock * 15));
                node.Scale = Vector3.One * (1 + .06f * MathF.Sin((float)clock * 19));
            }
            else { node.Transform = Transform3D.Identity; }
        }
        revision = build;
    }

    static float Ground(double x, double z, double story) =>
        (float)(Occupy.StairVisual(x,z,story) ?? Occupy.PlateTopAt(x,z,story) ??
            (story > 0 ? Stories.FinishedFloorY(story, AshLoft.ASH_WALL_TOP) :
             Layout.InsideClosedHouse(x,z) != null ? Stories.FINISHED_FLOOR : Grass(x,z)));

    // HouseholdView renders raised grass as a hemisphere. Its silhouette
    // differs from the gentler cosine used for walking speed.
    static double Grass(double x, double z)
    {
        double y = 0;
        foreach (var patch in Occupy.WalkField().Terrain)
        {
            if (patch.Kind == "dip") continue;
            double r = double.Hypot(x-patch.X,z-patch.Z)/patch.Radius;
            if (r < 1) y = Math.Max(y,2*Math.Max(.08*patch.Radius,Math.Abs(patch.Height))*Math.Sqrt(1-r*r));
        }
        return y;
    }

    // Keep the chalk and reflective tape legible under street lighting.
    ShaderMaterial? finish;
    ArrayMesh Make(CrimeScene scene)
    {
        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        mesh.SetMaterial(finish ??= new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            void vertex() {
                if (UV.y > 0.0) {
                    float age = fract(TIME * 0.84 + UV.x);
                    float swell = sin(age * 3.14159);
                    VERTEX += NORMAL * UV.y * (swell * 1.12 - 1.0);
                    VERTEX.y += age * 0.19;
                    COLOR.rgb = mix(COLOR.rgb, vec3(1.0, 0.91, 0.78), smoothstep(0.56, 1.0, age));
                }
            }
            void fragment() {
                vec3 paint = COLOR.rgb;
                ALBEDO = paint;
                ROUGHNESS = 0.94;
                EMISSION = paint * (0.075 + 0.24 * max(0.0, paint.r - paint.b));
            }
            """ } });
        var stair = Occupy.OnStair(new Vec2(scene.X,scene.Z),scene.Story);
        float angle = stair == null ? .28f : (float)stair.Rotation;
        float c = MathF.Cos(angle), t = MathF.Sin(angle);
        float width = stair == null ? 1f : MathF.Min(1f,(float)stair.Width / 1.85f);
        Vector3 At(float u,float v,float h)
        {
            v *= width;
            float x = (float)scene.X + u*c - v*t, z = (float)scene.Z + u*t + v*c;
            return new(x,Ground(x,z,scene.Story)+.026f+h,z);
        }
        void Tri(Color color, Vector3 a, Vector3 b, Vector3 d)
        {
            mesh.SetColor(color.SrgbToLinear());
            var normal = (d-a).Cross(b-a).Normalized();
            if (normal.Y < 0) { (b,d) = (d,b); normal = -normal; }
            mesh.SetNormal(normal);
            mesh.AddVertex(a); mesh.AddVertex(b); mesh.AddVertex(d);
        }
        void Quad(Color color, Vector3 a, Vector3 b, Vector3 d, Vector3 e)
        { Tri(color,a,b,d); Tri(color,a,d,e); }
        Color cream = new("fff4d2"), blue = new("8ea8bb"), ink = new("20334b"), gold = new("ffbc19");
        // Four posts round the place, a broad striped tape at the height of the hip, and the side one comes in by left open.
        void Cordon()
        {
            const float High = .94f, Broad = .15f;
            // (A post does not stand in a wall or a wardrobe: it is drawn in until it is clear of them.)
            Vector3 Corner(float u, float v)
            {
                foreach (float draw in new[] { 1f, .9f, .8f, .72f })
                {
                    var at = At(u * draw, v * draw, 0);
                    if (!Hearth.Core.Sim.Grid.BodyBlocked(at.X, at.Z, .07, scene.Story)) return at;
                }
                return At(u * .8f, v * .8f, 0);
            }
            Vector3[] posts = [Corner(-1.4f, -1.02f), Corner(1.4f, -1.02f), Corner(1.4f, 1.02f), Corner(-1.4f, 1.02f)];
            // The way in: from the front door of a house, else the side with the most room before it.
            var middle = At(0, 0, 0);
            var door = Households.DoorStep(scene.Place);
            int open = 0; float best = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                var mid = (posts[i] + posts[(i + 1) % 4]) / 2;
                var before = mid + (mid - middle).Normalized() * .7f;
                float far = door is { } step ? new Vector2(before.X - (float)step.X, before.Z - (float)step.Z).Length() : i;
                if (Hearth.Core.Sim.Grid.BodyBlocked(before.X, before.Z, .2, scene.Story)) far += 100;
                if (far < best) (best, open) = (far, i);
            }
            foreach (var foot in posts)
                for (int i = 0; i < 8; i++)
                {
                    Vector3 Rim(int n, float r, float h) => foot + new Vector3(r * MathF.Cos(n * MathF.PI / 4), h, r * MathF.Sin(n * MathF.PI / 4));
                    Quad(ink, Rim(i, .15f, 0), Rim(i + 1, .15f, 0), Rim(i + 1, .04f, .05f), Rim(i, .04f, .05f));
                    Quad(ink, Rim(i, .032f, .04f), Rim(i + 1, .032f, .04f), Rim(i + 1, .032f, High), Rim(i, .032f, High));
                    Quad(gold, Rim(i, .045f, High), Rim(i + 1, .045f, High), Rim(i + 1, .045f, High + .07f), Rim(i, .045f, High + .07f));
                    Tri(gold, foot + Vector3.Up * (High + .085f), Rim(i, .045f, High + .07f), Rim(i + 1, .045f, High + .07f));
                }
            // Slanting stripes, a hand and a half long.
            void Tape(Vector3 a, Vector3 b, float sag)
            {
                int stripes = Math.Max(4, (int)MathF.Round(a.DistanceTo(b) / .17f));
                Vector3 On(float t, float h) => a.Lerp(b, Mathf.Clamp(t, 0, 1)) + Vector3.Up * (High - .05f - h - sag * 4 * t * (1 - t));
                float slant = .5f / stripes;
                for (int i = -1; i <= stripes; i++)
                {
                    float t = i / (float)stripes, n = (i + 1f) / stripes;
                    Quad(i % 2 == 0 ? ink : gold, On(t, Broad), On(n, Broad), On(n + slant, 0), On(t + slant, 0));
                }
            }
            for (int i = 0; i < 4; i++) if (i != open) Tape(posts[i], posts[(i + 1) % 4], .05f);
            // What was let down there hangs from its post.
            var hook = posts[open] + Vector3.Up * (High - .05f);
            var aside = (posts[(open + 1) % 4] - posts[open]).Normalized() * .13f;
            for (int i = 0; i < 5; i++)
                Quad(i % 2 == 0 ? ink : gold, hook + Vector3.Down * (i * .13f), hook + aside + Vector3.Down * (i * .13f + .05f), hook + aside + Vector3.Down * (i * .13f + .18f), hook + Vector3.Down * (i * .13f + .13f));
        }
        if (scene.Kind == "dust")
        {
            // Each puff grows from its own centre. Collapse before wrapping
            // its phase so the new puff rises without a visible reset.
            for (int j=0;j<16;j++)
            {
                float a = j*2.4f, radius = j<12 ? .46f : .23f;
                var centre = new Vector3(MathF.Cos(a)*.51f, .42f+.064f*(j%6), MathF.Sin(a)*.48f);
                mesh.SetUV(new Vector2(j*.382f,radius));
                void Puff(int i,int k)
                {
                    float p = i*MathF.Tau/14, q = (k/7f-.5f)*MathF.PI;
                    var n = new Vector3(MathF.Cos(p)*MathF.Cos(q),MathF.Sin(q),MathF.Sin(p)*MathF.Cos(q));
                    mesh.SetColor(cream.Lerp(new Color("bd8559"),.37f*(1-n.Y)).SrgbToLinear());
                    mesh.SetNormal(n);
                    mesh.AddVertex(centre+radius*n);
                }
                for(int i=0;i<14;i++) for(int k=0;k<7;k++)
                {
                    if(k>0) { Puff(i,k); Puff(i+1,k); Puff(i,k+1); }
                    if(k<6) { Puff(i+1,k); Puff(i+1,k+1); Puff(i,k+1); }
                }
            }
            mesh.SetUV(Vector2.Zero);
            // A loose scrap of paper tumbles just outside the cloud.
            Quad(cream,new(.79f,.52f,0),new(.96f,.6f,.04f),new(.93f,.71f,.03f),new(.76f,.63f,0));
            for(int j=0;j<5;j++)
            {
                float a=j*MathF.Tau/5;
                var p=new Vector3(MathF.Sin(a)*1.1f,1.18f+.1f*(j%2),MathF.Cos(a)*1.1f);
                Vector3 Spark(int i) => p + (i%2==0?.22f:.067f)*(new Vector3(MathF.Cos(a),0,-MathF.Sin(a))*MathF.Cos(i*MathF.PI/4)+Vector3.Up*MathF.Sin(i*MathF.PI/4));
                for(int i=0;i<8;i++) Tri(gold,p,Spark(i),Spark(i+1));
            }
        }
        else if (scene.Kind == "sheet")
        {
            Vector3 Fold(int i,int j)
            {
                float u=i/16f-1,v=j/9f-1;
                float ridge=.31f+.09f*MathF.Cos(4*u)+.055f*MathF.Sin(9*u);
                float height=MathF.Max(0,1-MathF.Pow(u,6))*MathF.Max(0,1-v*v);
                return At(u*.98f,v*(.43f+.026f*MathF.Sin(i*1.4f)),height*(ridge+.035f*MathF.Sin(i*1.65f+v*4)));
            }
            for(int i=0;i<32;i++) for(int j=0;j<18;j++)
                Quad(j is 1 or 16 || i is 1 or 30 ? blue : new Color("fffdf1"),Fold(i,j),Fold(i+1,j),Fold(i+1,j+1),Fold(i,j+1));
        }
        else
        {
            Vector2[] edge = [new(-.95f,0),new(-.9f,.13f),new(-.74f,.16f),new(-.64f,.09f),new(-.56f,.24f),
                new(-.32f,.33f),new(-.47f,.53f),new(-.36f,.6f),new(-.14f,.35f),new(-.17f,.25f),new(-.34f,.18f),
                new(.13f,.19f),new(.79f,.34f),new(.87f,.41f),new(.94f,.26f),new(.22f,0)];
            foreach(int sign in new[]{-1,1})
                for(int i=1;i<edge.Length;i++)
                {
                    var a=edge[i-1];var b=edge[i];var w=(b-a).Normalized().Orthogonal()*.023f;
                    Vector3 P(Vector2 p)=>At(p.X,p.Y*sign,.008f);
                    int n = stair != null ? (int)MathF.Ceiling(a.DistanceTo(b)/.06f) :
                        Occupy.WalkField().Terrain.Count == 0 || Grass(scene.X, scene.Z) == 0 ? 1 : (int)MathF.Ceiling(a.DistanceTo(b)/.12f);
                    for(int k=0;k<n;k++)
                    {
                        var l=a.Lerp(b,k/(float)n);var r=a.Lerp(b,(k+1f)/n);
                        var border = w*1.55f;
                        Quad(ink,P(l-border),P(l-w),P(r-w),P(r-border));
                        Quad(cream,P(l-w),P(l+w),P(r+w),P(r-w));
                        Quad(ink,P(l+w),P(l+border),P(r+border),P(r+w));
                    }
                }
            foreach(int sign in new[]{-1,1})
            {
                var mark=At(sign*.68f,.57f,0);
                foreach(int side in new[]{-1,1})
                {
                    Vector3 Card(float x,float y)=>mark+new Vector3(x,y,side*(.115f-y*.46f))*1.22f;
                    Quad(gold,Card(-.12f,0),Card(.12f,0),Card(.12f,.25f),Card(-.12f,.25f));
                    void Stroke(float x,float y,float w,float h)
                    {
                        Vector3 D(float u,float v)=>Card(side*u,v)+Vector3.Back*side*.004f;
                        Quad(ink,D(x,y),D(x+w,y),D(x+w,y+h),D(x,y+h));
                    }
                    if(sign<0) { Stroke(-.015f,.05f,.03f,.15f); Stroke(-.045f,.17f,.04f,.03f); }
                    else { foreach(float y in new[]{.05f,.115f,.18f}) Stroke(-.05f,y,.1f,.025f); Stroke(.025f,.12f,.025f,.07f); Stroke(-.05f,.06f,.025f,.07f); }
                }
            }
            Cordon();
        }
        return mesh.Commit();
    }
}
