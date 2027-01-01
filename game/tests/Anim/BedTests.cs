using Godot;
using Hearth.Anim;
using Hearth.MotionTool;
using Hearth.People.LookData;
using Hearth.People;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>Whoever sleeps lies on the bed they are in: every bed model of the game, read from its GLB.</summary>
public class BedTests(Xunit.Abstractions.ITestOutputHelper log)
{
    static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../.."));

    /// <summary>Where the repository keeps a model of the game: <c>game/models</c> is a copy that tools/sync-models.sh makes, not there on a fresh checkout.</summary>
    static string Source(string path) => Path.Combine(Root(), path.StartsWith("models/building/") ? "src/building/assets/" + path["models/building/".Length..] : "public/" + path);

    /// <summary>The triangles under a node of a GLB (plain floats, no compression), in the world, turned and moved as asked.</summary>
    static List<Vector3> Triangles(string path, string? id, float yaw = 0, Vector3 at = default) => Surfaces(path, id, yaw, at).SelectMany(k => k).ToList();
    static List<List<Vector3>> Surfaces(string path, string? id, float yaw = 0, Vector3 at = default) => Glb.Surfaces(Source(path), id, yaw, at).Select(k => k.Faces).ToList();

    public static readonly TheoryData<string, string?> Beds = new()
    {
        { "models/props/bedroom/single-bed.glb", null }, { "models/props/bedroom/double-bed.glb", null }, { "models/props/bedroom/loft-bed.glb", null }, { "models/building/bed.glb", null },
        { "models/cinder-lane.glb", "ash-bed" }, { "models/cinder-lane.glb", "birch-bed" }, { "models/cinder-lane.glb", "maple-bed" },
        { "models/cinder-lane.glb", "willow-bed" }, { "models/cinder-lane.glb", "moss-bed" }, { "models/cinder-lane.glb", "orchard-bed" },
    };

    [Theory]
    [MemberData(nameof(Beds))]
    public void ASleeperLiesOnTheBedWithTheirHeadOnThePillow(string path, string? id)
    {
        foreach (float yaw in new[] { 0f, 0.7f })
        {
            var faces = Triangles(path, id, yaw, new Vector3(1, 0.34f, 2));
            var bed = BedShape.Of(faces, yaw)!.Value;
            log.WriteLine($"{yaw} {bed}");
            // The head is where the board is (the loft bed's posts are level all round: where its pillow is).
            Assert.InRange(bed.Length, 1.4f, 2f);
            float tall = faces.Max(f => f.Y); var board = faces.Where(f => f.Y > tall - 0.02f).Aggregate(Vector3.Zero, (a, f) => a + f) / faces.Count(f => f.Y > tall - 0.02f);
            if (!path.Contains("loft")) Assert.True((new Vector2(board.X, board.Z) - bed.Head).Dot(new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw))) < 0.03f, "the head is not at the headboard");
            else Assert.True(bed.Pillow > bed.Top + 0.02f, "the head is not at the pillow");
            foreach (var look in new[] { "hoodie", "dress-slim", "dress-heavy", "mini" })
            {
                var parts = BodiesInMotionTests.Person(look);
                var m = new Mannequin(parts);
                var script = new MotionScript { Name = "bed", Seconds = 3, From = 0, To = 3, Bed = bed.Top - 0.34f, Ground = (_, _) => 0.34f, Drive = (p, t) =>
                {
                    if (t <= 0) p.SetPose(PoseKind.Sleep, 0);
                    var o = p.LieOn(bed, 0.34f);
                    p.MoveTo(o.X, o.Y, bed.Yaw);
                } };
                for (int f = 0; f < 60; f++) m.StepBody(script, f / 60f, 1 / 60f);
                m.Skin();
                var way = new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw));
                var body = m.Meshes.First(k => k.Name == "body");
                float Along(Vector3 p) => (new Vector2(p.X, p.Z) - bed.Head).Dot(way);
                float crown = body.At.Min(Along); float feet = body.At.Max(Along);
                float Low(int bone)
                {
                    float low = 9;
                    for (int v = 0; v < body.At.Length; v++) if (body.Bones[v * 4] == bone && body.Weights[v * 4] > 0.6f) low = MathF.Min(low, body.At[v].Y);
                    return low;
                }
                float hips = 9;
                foreach (var k in m.Meshes) for (int v = 0; v < k.At.Length; v++) for (int w = 0; w < 4; w++) if ((k.Bones[v * 4 + w] == Bone.Hips || (parts.Posing.OnSide && k.Bones[v * 4 + w] is Bone.LegL or Bone.LegR)) && k.Weights[v * 4 + w] > 0.5f) hips = MathF.Min(hips, k.At[v].Y);
                float chest = Low(Bone.Chest) - bed.Top, head = Low(Bone.Head) - bed.Pillow, foot = MathF.Min(Low(Bone.FootL), Low(Bone.FootR)) - bed.Top;
                string where = $"{look} in {id ?? Path.GetFileName(path)}";
                log.WriteLine($"{where}: seat {(hips - bed.Top) * 1000:0} back {chest * 1000:0} foot {foot * 1000:0} mm over the top, head {head * 1000:0} over the pillow; crown {crown:0.00}, toes {feet:0.00} of {bed.Length:0.00} m");
                Assert.InRange(hips - bed.Top, -0.03f, 0.03f);
                Assert.InRange(chest, -0.03f, 0.02f);
                Assert.InRange(foot, -0.02f, 0.04f);
                // (On the build kit's bed the pillow is lower than the duvet: the head is not tipped back all the way.)
                Assert.InRange(head, -0.04f, bed.Pillow < bed.Top ? 0.06f : 0.02f);
                Assert.InRange(crown, 0, 0.12f);
                // (A mini is lain in with the legs long.)
                if (look != "mini") Assert.True(feet < bed.Length + 0.07f, $"{where}: the feet are {feet - bed.Length:0.00} m past the end");
            }
        }
    }

    /// <summary>
    /// Asleep they are under the bed's own duvet: it is found in every bed, goes over the whole body below the shoulders with
    /// nothing of it or its clothes through, leaves the head out, and the feet are on the bed, in a mini too.
    /// </summary>
    [Theory]
    [MemberData(nameof(Beds))]
    public void ASleeperIsUnderTheDuvet(string path, string? id)
    {
        var at = new Vector3(1, 0.34f, 2);
        var duvet = Duvet.Of(Surfaces(path, id, 0.7f, at), 0.7f);
        Assert.NotNull(duvet);
        var bed = duvet.Bed;
        foreach (var look in new[] { "hoodie", "dress-heavy", "mini" })
        {
            var parts = BodiesInMotionTests.Person(look);
            var m = new Mannequin(parts); var covers = new Covers(parts.Person);
            var script = MotionScript.InBed(bed, at.Y, 6);
            var skirt = m.Swings.OfType<SkirtCloth>().FirstOrDefault();
            bool changed = false;
            for (int f = 0; f < 200; f++) { m.Step(script, f / 60f, 1 / 60f); if (m.Puppet.Kind == PoseKind.Sleep) changed = covers.Lay(duvet, m.Puppet, 1 / 60f, skirt); }
            m.Skin();
            string where = $"{look} in {id ?? Path.GetFileName(path)}";
            int through = 0, all = 0; float worst = 0, toes = 0, chin = 9; string worstAt = "";
            foreach (var k in m.Meshes)
                foreach (int v in k.Index.Distinct())
                {
                    var p = duvet.In(k.At[v]);
                    toes = MathF.Max(toes, p.Z);
                    if (k.IsBody && k.Bones[v * 4] == Bone.Head) chin = MathF.Min(chin, duvet.Edge - p.Z);
                    if (k.IsHair || p.Z < duvet.Edge + 0.05f) continue;
                    all++;
                    float h = duvet.Height(p.X, p.Z);
                    // (Beyond its flat top there is only the rim: nothing may be out there above the sheet.)
                    float over = float.IsNaN(h) ? p.Y - duvet.Top : p.Y - h;
                    if (over <= 0) continue;
                    through++;
                    if (over > worst) (worst, worstAt) = (over, $"{k.Name} {p}");
                }
            log.WriteLine($"{where}: {through} of {all} points through, worst {worst * 1000:0} mm ({worstAt}); toes {toes:0.00}, cover {duvet.Edge:0.00}..{duvet.Foot:0.00} of {bed.Length:0.00} m; {(changed ? "still moving" : "at rest")}");
            Assert.True(through < all * 0.002f && worst < 0.012f, $"{where}: {through} of {all} points through the cover, worst {worst * 1000:0} mm at {worstAt}");
            Assert.True(toes < bed.Length + 0.01f, $"{where}: the feet are {toes - bed.Length:0.00} m past the end");
            Assert.True(chin > 0.03f, $"{where}: the cover is over the chin ({chin:0.00} m)");
            Assert.InRange(duvet.Foot, duvet.Edge + 0.6f, bed.Length);
        }
    }

    /// <summary>Its faces all look out, and it is one closed skin at the edge: no way in shows from above.</summary>
    [Fact]
    public void TheCoverFacesOut()
    {
        var duvet = Duvet.Of(Surfaces("models/building/bed.glb", null), 0)!;
        duvet.Lay([], 0.4f, 1);
        int wrong = 0;
        for (int t = 0; t < duvet.Index.Length; t += 3)
        {
            Vector3 a = duvet.At[duvet.Index[t]], b = duvet.At[duvet.Index[t + 1]], c = duvet.At[duvet.Index[t + 2]];
            var face = (c - a).Cross(b - a);
            var n = duvet.Normal[duvet.Index[t]] + duvet.Normal[duvet.Index[t + 1]] + duvet.Normal[duvet.Index[t + 2]];
            if (face.Length() > 1e-7f && face.Dot(n) < 0) wrong++;
        }
        Assert.Equal(0, wrong);
        // Empty, it lies about as the bed's own does.
        Assert.InRange(duvet.At[Duvet.Along / 2 * Duvet.Across + Duvet.Across / 2].Y, duvet.Top - 0.02f, duvet.Top + 0.03f);
    }

    /// <summary>
    /// On a bed too short for straight legs they turn on their side, toward the rest of the bed, with the knees drawn up
    /// along it: no knee stands up under the cover. Getting in and out, no leg goes through the mattress.
    /// </summary>
    [Theory]
    [InlineData("models/building/bed.glb", null)]
    [InlineData("models/cinder-lane.glb", "ash-bed")]
    [InlineData("models/props/bedroom/single-bed.glb", null)]
    public void NoKneesStandUpUnderTheCover(string path, string? id)
    {
        var bed = Duvet.Of(Surfaces(path, id, 0), 0)!.Bed;
        foreach (var look in new[] { "hoodie", "dress-heavy" })
        {
            var parts = BodiesInMotionTests.Person(look);
            var m = new Mannequin(parts);
            var script = MotionScript.InBed(bed, 0, 3);
            float knees = 0, sunk = 9;
            for (int f = 0; f < 5 * 60; f++)
            {
                m.StepBody(script, f / 60f, 1 / 60f);
                var g = parts.Posing.Frames();
                foreach (int b in new[] { Bone.ShinL, Bone.ShinR, Bone.FootL, Bone.FootR })
                {
                    var p = m.Puppet.Skeleton * g[b].Origin;
                    if (f is > 100 and < 180 && b is Bone.ShinL or Bone.ShinR && f is > 100 and < 180) knees = MathF.Max(knees, p.Y - bed.Top);
                    float along = (new Vector2(p.X, p.Z) - bed.Head).Dot(new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw)));
                    // (While they are on the bed: once the stand begins they are off its foot.)
                    if (f is > 50 and < 200 && along < bed.Length - 0.1f) sunk = MathF.Min(sunk, p.Y - bed.Top);
                }
                if (f == 150)
                {
                    Assert.True(parts.Posing.OnSide, $"{look}: on the back in a bed of {bed.Length:0.00} m");
                    // The belly is toward the middle of the bed.
                    var front = m.Puppet.Skeleton.Basis * g[Bone.Hips].Basis.Z;
                    var left = new Vector3(MathF.Cos(bed.Yaw), 0, -MathF.Sin(bed.Yaw));
                    Assert.True(front.Normalized().Dot(left) * bed.Toward > 0.8f, $"{look}: turned to the bed's edge ({front})");
                }
            }
            log.WriteLine($"{look} in {id ?? Path.GetFileName(path)}: knees {knees * 1000:0} mm over the mattress; the lowest a knee or ankle comes {sunk * 1000:0} mm");
            Assert.InRange(knees, 0, 0.25f);
            Assert.True(sunk > 0, $"{look}: a leg is {-sunk * 1000:0} mm in the mattress");
        }
    }

    /// <summary>Drawn up over them and turned down again without a jump.</summary>
    [Fact]
    public void TheCoverMovesSmoothly()
    {
        var duvet = Duvet.Of(Surfaces("models/props/bedroom/single-bed.glb", null), 0)!;
        var parts = BodiesInMotionTests.Person("hoodie");
        var m = new Mannequin(parts); var covers = new Covers(parts.Person);
        var script = MotionScript.InBed(duvet.Bed, 0, 3);
        Vector3[]? was = null; float most = 0;
        for (int f = 0; f < 210; f++)
        {
            m.Step(script, f / 60f, 1 / 60f);
            if (f < 60) continue;
            if (f == 180) covers.TurnDown();
            covers.Lay(duvet, m.Puppet, 1 / 60f);
            if (was != null) for (int i = 0; i < was.Length; i++) most = MathF.Max(most, was[i].DistanceTo(duvet.At[i]));
            was = (Vector3[])duvet.At.Clone();
        }
        log.WriteLine($"most {most * 1000:0} mm a frame");
        Assert.InRange(most, 0, 0.13f);
    }

    /// <summary>The sheet turned back over the kit bed's duvet and the throw across it go with it, and nothing else of the bed does.</summary>
    [Fact]
    public void TheDuvetsEdgesGoWithIt()
    {
        var surfaces = Surfaces("models/building/bed.glb", null);
        var duvet = Duvet.Of(surfaces, 0)!;
        var own = surfaces[duvet.Aside[0]];
        bool On(Vector3 p) => p.Y > own.Min(q => q.Y) - .004f && p.Y < own.Max(q => q.Y) + .004f && p.X > own.Min(q => q.X) - .004f && p.X < own.Max(q => q.X) + .004f;
        Assert.Equal(2, duvet.Strips.Count);
        foreach (var (surface, triangles) in duvet.Strips)
        {
            Assert.DoesNotContain(surface, duvet.Aside);
            foreach (int t in triangles) for (int k = 0; k < 3; k++) Assert.True(On(surfaces[surface][t * 3 + k]));
        }
        // The throw whole; of the sheets a part: there is a bed under it still.
        Assert.Contains(duvet.Strips, s => s.Triangles.Length == surfaces[s.Surface].Count / 3);
        Assert.Contains(duvet.Strips, s => s.Triangles.Length < surfaces[s.Surface].Count / 3);
        Assert.Empty(Duvet.Of(Surfaces("models/props/bedroom/single-bed.glb", null), 0)!.Strips);
    }

    /// <summary>
    /// A bed is made from its side: the near edge goes up with the hands, the far side after it, nothing jumps, and it lies as
    /// the bed's own does when they are done.
    /// </summary>
    [Theory]
    [InlineData("models/props/bedroom/single-bed.glb")]
    [InlineData("models/props/bedroom/double-bed.glb")]
    public void TheCoverIsThrownOutAndSmoothed(string path)
    {
        var duvet = Duvet.Of(Surfaces(path, null, 0), 0)!;
        // (Beside it at its middle, the bed to the left of them.)
        float across = (duvet.Left + duvet.Right) / 2, along = duvet.Start + duvet.Long * 0.5f;
        Vector3 World(float x, float y, float z) { var o = duvet.Bed.Head; var w = new Vector2(MathF.Sin(duvet.Bed.Yaw), MathF.Cos(duvet.Bed.Yaw)); var s = new Vector2(w.Y, -w.X); var q = o + s * x + w * z; return new Vector3(q.X, y, q.Y); }
        var into = World(1, 0, 0) - World(0, 0, 0); var way = new Vector2(into.X, into.Z);
        var throws = ActClips.For("throw cover"); var air = new Airing();
        duvet.Lay([], duvet.Start - 0.085f, 1);
        var made = (Vector3[])duvet.At.Clone();
        float near = 0, far = 0, nearAt = 0, farAt = 0, most = 0, rough = 0; Vector3[]? was = null;
        void One(string move, float round, float done, bool over, float high, float t)
        {
            float x = duvet.Left + 0.1f;
            air.Step(duvet, move, round, done, over, World(x, duvet.Top + high, along - 0.24f), World(x, duvet.Top + high, along + 0.24f), way, 1 / 60f);
            duvet.Lay([], duvet.Start - 0.085f, 1, air: air);
            float a = duvet.Height(x + 0.02f, along) - duvet.Top, b = duvet.Height(duvet.Right - 0.15f, along) - duvet.Top;
            if (a > near) (near, nearAt) = (a, t);
            if (b > far) (far, farAt) = (b, t);
            if (was != null) for (int i = 0; i < was.Length; i++) most = MathF.Max(most, was[i].DistanceTo(duvet.At[i]));
            was = (Vector3[])duvet.At.Clone();
            Assert.All(duvet.At, p => Assert.True(p.IsFinite()));
        }
        for (int f = 0; f < 78; f++)
        {
            float round = f / 78f;
            float high = round < ActClips.Takes ? 0.05f : round < ActClips.Tops ? 0.05f + 0.4f * Mixer<int>.Smooth((round - ActClips.Takes) / (ActClips.Tops - ActClips.Takes)) : 0.45f - 0.4f * Mixer<int>.Smooth(MathF.Min(1, (round - ActClips.Tops) / (ActClips.Lands - ActClips.Tops)));
            One("throw cover", round, 0.5f * round, false, high, f / 60f);
            if (f == 12) for (int i = 0; i < Duvet.Across * Duvet.Along; i++) rough = MathF.Max(rough, MathF.Abs(duvet.At[i].Y - made[i].Y));
        }
        for (int f = 0; f < 80; f++) One("smooth sheet", 0, 0.5f + 0.5f * f / 80, false, 0.03f, 1.3f + f / 60f);
        for (int f = 0; f < 30; f++) One("", 0, 1, true, 0.4f, 9);
        Assert.InRange(rough, 0.008f, 0.06f);
        Assert.InRange(near, 0.28f, 0.50f);
        Assert.InRange(far, 0.05f, near);
        Assert.InRange(farAt - nearAt, 0.1f, 0.6f);
        Assert.InRange(most, 0.005f, 0.09f);
        var end = (Vector3[])duvet.At.Clone();
        duvet.Lay([], duvet.Start - 0.085f, 1);
        for (int i = 0; i < end.Length; i++) Assert.True(end[i].DistanceTo(duvet.At[i]) < 0.002f, $"{i}: {end[i] - duvet.At[i]}");
        Assert.Equal(1.3f, throws.Seconds);
    }
}
