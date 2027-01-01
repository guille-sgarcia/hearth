using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Hearth.MotionTool;
using Hearth.People;
using Hearth.People.LookData;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>
/// Dressed people in motion, skinned on the CPU and measured by the motion meter (tools/motion): how much
/// skin shows through what covers it, arms in the body, feet and joints. The limits are what the game does
/// now with some room; before the clothes were cloth, a skirt showed 350 cm² of leg seated and 409 running.
/// </summary>
public class BodiesInMotionTests
{
    static readonly Dictionary<string, FigureParts> Dressed = new();
    static readonly object Gate = new();

    internal static FigureParts Person(string name)
    {
        lock (Gate)
        {
            if (Dressed.Count == 0)
            {
                var root = Hearth.Core.Tests.Building.Gltf.RepoRoot();
                HumanAsset.Load(Path.Combine(root, "public/models/human.bin")); Sculpt.Path = Path.Combine(root, "game/people/heads.bin");
            }
            if (!Dressed.TryGetValue(name, out var parts)) Dressed[name] = parts = FigureParts.Of(Wardrobes.All().First(l => l.Name == name).Look).Dress();
            return parts;
        }
    }

    static MotionScript Motion(string name) => MotionScript.All().First(s => s.Name == name);

    [Theory]
    [InlineData("skirt", "walk", 15, 45)]
    [InlineData("skirt", "sit", 15, 45)]
    [InlineData("skirt-heavy", "sit", 25, 45)]
    [InlineData("skirt", "run", 20, 12)]
    [InlineData("dress-heavy", "walk", 20, 45)]
    [InlineData("dress", "lie", 15, 85)]
    [InlineData("jeans", "sit", 12, 45)]
    [InlineData("hoodie", "walk", 12, 45)]
    public void ClothesCoverTheBodyAndArmsKeepOutOfIt(string look, string motion, double skin, double arms)
    {
        var r = new Meter(new Mannequin(Person(look))).Measure(Motion(motion), 30);
        Assert.True(r.PokeMean < skin, $"{look} {motion}: {r.PokeMean:0.0} cm² of skin outside its clothes ({r.DeepAt})");
        Assert.True(r.ArmMost < arms, $"{look} {motion}: {r.ArmMost:0.0} cm² of arm inside the body ({r.ArmWhere})");
        Assert.True(r.LayerMean < 12, $"{look} {motion}: {r.LayerMean:0.0} cm² of the lower garment outside the upper ({r.LayerAt})");
    }

    /// <summary>Sitting down, what is worn below stays under the top: a wedge of a skirt or of trousers came out through it at the hip.</summary>
    [Theory]
    [InlineData(0, "collar", "skirt")]
    [InlineData(0, "sweater", "skirt")]
    [InlineData(0, "hoodie", "mini")]
    [InlineData(0, "tee", "trousers")]
    [InlineData(0, "tank", "trousers")]
    [InlineData(1, "collar", "trousers")]
    [InlineData(1, "sweater", "jeans")]
    [InlineData(0, "cardigan", "skirt")]
    [InlineData(1, "cardigan", "trousers")]
    public void SeatedTheBottomsStayUnderTheTop(int who, string top, string bottom)
    {
        Person("jeans"); var look = Studio.Row()[who].Clone(); (look.TopStyle, look.BottomStyle, look.Hair) = (top, bottom, "buzz");
        var r = new Meter(new Mannequin(FigureParts.Of(look).Dress())).Measure(Motion("sit"), 12);
        Assert.True(r.LayerMean < (bottom is "skirt" or "mini" ? 1.5 : 4), $"{r.LayerMean:0.0} cm² of the {bottom} come through the {top} ({r.LayerAt})");
    }

    /// <summary>No leg shows in a hole in a skirt or a dress (seen from eight sides; the start of this work had 13 to 30 cm² in these).</summary>
    [Theory]
    [InlineData("dress", "walk", 4)]
    [InlineData("dress-slim", "walk", 4)]
    [InlineData("skirt", "stairs", 5)]
    public void NoLegShowsThroughTheCloth(string look, string motion, double most)
    {
        var r = new Holes(new Mannequin(Person(look))).Look(Motion(motion), 12);
        Assert.True(r.Most < most, $"{look} {motion}: a hole of {r.Most:0.0} cm² at {r.At}");
    }

    /// <summary>No spot of thigh comes through a mini, and hardly one of shin through a heavy skirt: 5.7 cm² of it did on sitting down.</summary>
    [Theory]
    [InlineData("mini", "sit", 0.3)]
    [InlineData("mini", "stairs", 0.3)]
    [InlineData("skirt-heavy", "sit", 0.5)]
    [InlineData("skirt-heavy", "stairs", 1.0)]
    public void NoSpotOfLegComesThrough(string look, string motion, double most)
    {
        // (Dressed for this alone: the cloth of the ones they share is in motion in some other test at the same time.)
        var r = new Holes(new Mannequin(FigureParts.Of(Person(look).Person.Look).Dress())) { Closed = true }.Look(Motion(motion), 1); // (every frame: a third of them let it through)
        Assert.True(r.Most < most, $"{look} {motion}: a spot of {r.Most:0.0} cm² at {r.At}");
    }

    /// <summary>What is worn hides no part of a hand, whoever wears it: a boy's shorts had a hole in the back of each.</summary>
    [Fact]
    public void HandsAreWhole()
    {
        Person("jeans");
        foreach (double years in new[] { 0, 3, 7, 11, 15 }) foreach (var bottom in new[] { "shorts", "jeans", "skirt", "mini" }) foreach (var (weight, height) in new[] { (0.1, 0.9), (0.5, 0.5), (0.95, 0.1) })
        {
            var look = Studio.Row()[1].Clone(); (look.TopStyle, look.BottomStyle, look.Hair, look.Weight, look.Height) = ("sweater", bottom, "buzz", weight, height);
            if (years > 0) look.SetExtra(Hearth.Core.Sim.Look.YoungLook.YEARS, years);
            var parts = FigureParts.Of(look).Dress(); int gone = 0;
            for (int v = 0; v < parts.Hidden!.Length; v++) if (parts.Hidden[v] && parts.Person.Major[v] is Bone.HandL or Bone.HandR) gone++;
            Assert.True(gone == 0, $"{years} years, {bottom}, weight {weight}: {gone} points of the hands are not drawn");
        }
    }

    /// <summary>On a chair the cloth lies on the seat: it hung out under the wood.</summary>
    [Theory]
    [InlineData("skirt")] [InlineData("dress")]
    public void NoClothHangsThroughTheSeat(string look)
    {
        var m = new Mannequin(Person(look)); var script = Motion("sit"); for (int f = 0; f < 150; f++) m.Step(script, f / 60f, 1 / 60f);
        var c = m.Swings.OfType<SkirtCloth>().Single().Solver; var seat = m.Puppet.Around(Vector3.Zero).Seat;
        for (int i = 0; i < c.Count; i++)
            if (!c.Pinned(i) && System.Numerics.Vector3.Dot(c.Out[i], seat.Forward) < seat.Edge - 0.08f) Assert.True(c.Out[i].Y > seat.Top - 0.02f, $"{look}: point {i} is {(seat.Top - c.Out[i].Y) * 1000:0} mm under the top");
    }

    /// <summary>Seated, a dress lies over the lap to near the knees, off the seat's top, out of the legs, and comes to rest.</summary>
    [Fact]
    public void ADressSettlesOverTheLap()
    {
        var parts = Person("dress"); var script = Motion("sit");
        var m = new Mannequin(parts);
        for (int f = 0; f < 200; f++) m.Step(script, f / 60f, 1 / 60f);
        var skirt = m.Swings.OfType<SkirtCloth>().Single();
        var c = skirt.Solver;
        var was = (System.Numerics.Vector3[])c.Out.Clone();
        m.Step(script, 200 / 60f, 1 / 60f);
        for (int i = 0; i < c.Count; i++) Assert.True((c.Out[i] - was[i]).Length() < 0.004f, $"point {i} at {c.Out[i]} still moves {(c.Out[i] - was[i]).Length() * 1000:0.0} mm a frame");
        Assert.InRange(c.DeepestInside(), 0, 0.016f);
        var g = parts.Posing.Frames(); var world = m.Puppet.Skeleton;
        float hips = (world * g[Bone.Hips].Origin).Z, knees = (world * g[Bone.ShinL].Origin).Z, seat = script.Seat!.Value;
        var hem = c.Out[(skirt.Rows - 1) * SkirtCloth.Columns];
        Assert.True(hem.Z > hips + 0.6f * (knees - hips), $"the front hem is at {hem}, hips {hips:0.00}, knees {knees:0.00}");
        // Nowhere that shows is it in the seat; under the sitter it goes down with them into the cushion, and no further.
        for (int i = SkirtCloth.Columns; i < c.Count; i++)
        {
            if (c.Out[i].Z >= knees - 0.16f) continue;
            bool under = MathF.Abs(c.Out[i].X) < parts.Person.Plan.Marks.SeatHalf && c.Out[i].Z > hips - 0.16f;
            Assert.True(c.Out[i].Y > seat - (under ? 0.09f : 0.03f), $"point {i} at {c.Out[i]} is in the seat (hips {hips:0.00})");
        }
    }

    /// <summary>Someone seated keeps the thigh covered that is covered standing: a dress's front once rode up and bared 42 cm² of it.</summary>
    [Theory]
    [InlineData("dress")]
    [InlineData("dress-slim")]
    [InlineData("skirt")]
    public void ASeatedHemCoversTheThighs(string look)
    {
        double bared = Bared.Of(new Mannequin(Person(look)), Motion("sit"), 2.6f);
        Assert.True(bared < 12, $"{bared:0} cm² of thigh bared by a seated {look}");
    }

    /// <summary>A mini seated: its front lies across both thighs, level between them, and as far down them as it reaches; let go of again on standing.</summary>
    [Theory]
    [InlineData("sit")]
    [InlineData("bite-seated")]
    public void AMiniBridgesTheLap(string motion)
    {
        var parts = Person("mini"); var script = Motion(motion);
        var m = new Mannequin(parts);
        for (int f = 0; f < 200; f++) m.Step(script, f / 60f, 1 / 60f);
        var skirt = m.Swings.OfType<SkirtCloth>().Single(); var c = skirt.Solver;
        var g = parts.Posing.Frames(); var world = m.Puppet.Skeleton;
        System.Numerics.Vector3 At(int bone) { var p = world * g[bone].Origin; return new(p.X, p.Y, p.Z); }
        var hips = At(Bone.Hips); var knee = At(Bone.ShinL); var thigh = At(Bone.LegL);
        int hem = (skirt.Rows - 1) * SkirtCloth.Columns;
        var front = c.Out[hem];
        float reach = (front.Z - hips.Z) / (knee.Z - hips.Z), top = thigh.Y + (knee.Y - thigh.Y) * Math.Clamp((front.Z - thigh.Z) / (knee.Z - thigh.Z), 0, 1);
        Assert.True(reach > 0.38f, $"the front hem is only {reach:0.00} of the way to the knees");
        Assert.True(front.Y > top + 0.02f, $"the front has dropped between the thighs: {(front.Y - top) * 1000:0} mm over their middles");
    }

    /// <summary>Long hair lies on the chest and back of what is worn, not in it: a cardigan is a finger thick. (Where a shoulder is only nearer than the hair behind it, that counts too: a fifth.)</summary>
    [Theory]
    [InlineData("cardigan")]
    [InlineData("skirt")]
    public void LongHairLiesOnTheClothes(string look)
    {
        double share = Sunk.Share(new Mannequin(Person(look)), Motion("walk"));
        Assert.True(share < 0.28, $"{share * 100:0}% of the hair on the chest and back is in the {look}'s top");
    }

    /// <summary>Bent over their work, long hair hangs from the head: it stood out level behind them, combed to the head's own frame.</summary>
    [Fact]
    public void LongHairHangsFromABentHead()
    {
        var look = Studio.Row()[0].Clone(); look.Hair = "long";
        var m = new Mannequin(FigureParts.Of(look).Dress()); var script = MotionScript.Find("act make bed");
        var hair = m.Swings.OfType<HairStrings>().First().Solver;
        float most = 0, bent = 0; int per = 5;
        for (int f = 0; f < 240; f++)
        {
            m.Step(script, f / 60f, 1 / 60f);
            var head = m.Puppet.Posing.Frames()[Bone.Head].Basis.Y.Normalized();
            bent = MathF.Max(bent, MathF.Acos(Math.Clamp(head.Y, -1, 1)));
            if (f < 120) continue;
            // (The lower half of the strand at the back of the head, chain 2 of five.)
            var way = hair.Out[2 * per + 4] - hair.Out[2 * per + 2];
            most = MathF.Max(most, MathF.Acos(Math.Clamp(-way.Y / way.Length(), -1, 1)));
        }
        Assert.True(bent > 0.6f, $"the head is only {bent:0.00} from upright");
        Assert.True(most < 0.75f, $"the strand is {most:0.00} from plumb, the head {bent:0.00}");
    }

    /// <summary>A hoodie's cords swing as they run, hang still again after, and end where they are cut to be.</summary>
    [Fact]
    public void LooseEndsSwingAndComeToRest()
    {
        var m = new Mannequin(Person("hoodie")); var script = Motion("run-stop");
        var line = m.Swings.OfType<Dangles>().Single().Solver;
        float most = 0, last = 0;
        int frames = (int)(script.Seconds * 60);
        for (int f = 0; f < frames; f++)
        {
            var was = (System.Numerics.Vector3[])line.Out.Clone();
            m.Step(script, f / 60f, 1 / 60f);
            last = 0;
            for (int i = 0; i < line.Count; i++)
            {
                most = MathF.Max(most, (line.Out[i] - line.Target[i]).Length());
                last = MathF.Max(last, (line.Out[i] - was[i]).Length());
            }
            Assert.InRange(line.MostStretch(), 0, 0.12f);
        }
        Assert.True(most > 0.01f, $"they never leave the body: {most * 1000:0} mm");
        Assert.True(last < 0.003f, $"still moving {last * 1000:0.0} mm a frame");
    }

    /// <summary>A leg held where its foot already is stays as it was, bent or all but straight.</summary>
    [Theory]
    [InlineData("walk")]
    [InlineData("sit")]
    [InlineData("stairs")]
    public void AFootHeldWhereItIsMovesNothing(string motion)
    {
        var m = new Mannequin(Person("jeans")); var script = Motion(motion);
        for (int f = 0; f < 110; f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            if (f % 5 != 0) continue;
            var p = m.Puppet.Posing;
            var was = p.Frames().ToArray();
            p.PlaceFoot(1, was[Bone.FootL].Origin); p.PlaceFoot(-1, was[Bone.FootR].Origin);
            var now = p.Frames();
            for (int k = 0; k < Bone.Count; k++)
            {
                Assert.True(was[k].Origin.DistanceTo(now[k].Origin) < 2e-3f, $"{Bone.Names[k]} went {was[k].Origin.DistanceTo(now[k].Origin) * 1000:0.0} mm at {f / 60f:0.00} s");
                Assert.True(was[k].Basis.GetRotationQuaternion().AngleTo(now[k].Basis.GetRotationQuaternion()) < 0.02f, $"{Bone.Names[k]} turned at {f / 60f:0.00} s");
            }
        }
    }

    /// <summary>No bone's path kinks: poses cross over, feet ease onto the ground (the old code jumped up to half a metre in a frame), and a hand is laid on the body without a knock.</summary>
    [Theory]
    [InlineData("walk", 45)]
    [InlineData("run", 80)]
    [InlineData("sit", 60)]
    [InlineData("lie", 70)]
    [InlineData("stairs", 50)]
    [InlineData("start-stop", 65)]
    [InlineData("run-stop", 80)]
    [InlineData("turn", 16)]
    [InlineData("rub-neck", 8)]
    [InlineData("heart", 6)]
    [InlineData("talk", 4)]
    public void NothingJumps(string motion, double most)
    {
        var parts = Person("jeans"); var script = Motion(motion);
        var m = new Mannequin(parts);
        Vector3[]? a = null, b = null;
        for (int f = 0; f < script.Seconds * 60; f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            var g = parts.Posing.Frames(); var world = m.Puppet.Skeleton;
            var now = new Vector3[Bone.Count];
            for (int k = 0; k < now.Length; k++) now[k] = world * g[k].Origin;
            if (a is not null && b is not null && f > 5)
                for (int k = 0; k < now.Length; k++)
                {
                    float kink = (now[k] - 2 * b[k] + a[k]).Length() * 1000;
                    Assert.True(kink < most, $"{Bone.Names[k]} jumped {kink:0.0} mm at {f / 60f:0.00} s of {motion}");
                }
            a = b; b = now;
        }
    }

    /// <summary>Getting into bed after sitting, nobody hangs in the air over it: the body is on the bed as soon as it is level.</summary>
    [Fact]
    public void NobodyHoversOverTheBed()
    {
        var parts = Person("hoodie");
        var m = new Mannequin(parts);
        foreach (var name in new[] { "sit", "lie" })
        {
            var script = Motion(name);
            for (int f = 0; f < 4 * 60; f++)
            {
                m.StepBody(script, f / 60f, 1 / 60f);
                if (name == "sit" || f < 60) continue;
                if (f % 6 != 0) continue;
                m.Skin();
                float gap = m.Meshes.Min(k => k.At.Min(p => p.Y)) - 0.5f;
                Assert.True(gap < 0.02f, $"{gap * 1000:0} mm over the bed at {f / 60f:0.00} s");
            }
        }
    }

    /// <summary>
    /// When the sim stops a runner dead, the body brakes over a few steps: never harder than legs can, not far past the place,
    /// and to exactly it. At a walk it is where the sim has it.
    /// </summary>
    [Theory]
    [InlineData(3.4f, 60)]
    [InlineData(3.4f, 20)]
    [InlineData(3.4f, 144)]
    [InlineData(1.4f, 60)]
    public void ARunnerBrakesAndAWalkerIsWhereTheyAre(float speed, int fps)
    {
        var m = Hearth.People.Motion.Fresh(0, 0);
        float dt = 1f / fps, was = 0, wasV = 0, stop = 0, past = 0;
        for (int f = 1; f <= 4 * fps; f++)
        {
            float t = f * dt;
            float at = speed * MathF.Min(t, 2);
            m.Track(0, at, dt);
            float v = (m.Z - was) / dt;
            if (t > 1.5f && t < 2) Assert.InRange(at - m.Z, -speed * dt - 0.005f, speed > 2 ? 0.6f : 0.02f);
            if (t >= 2) { stop = MathF.Max(stop, (wasV - v) / dt); past = MathF.Max(past, m.Z - at); }
            was = m.Z; wasV = v;
        }
        Assert.InRange(stop, 0, 13.5f);
        Assert.InRange(past, 0, fps < 30 ? 0.22f : 0.1f);
        Assert.InRange(MathF.Abs(m.Z - speed * 2), 0, 0.002f);
    }

    /// <summary>Hands land where a gesture sends them, on any build.</summary>
    [Theory]
    [InlineData("jeans")]
    [InlineData("sweater-heavy")]
    [InlineData("dress-slim")]
    public void ABiteReachesTheMouth(string look)
    {
        var parts = Person(look); var script = Motion("bite");
        var m = new Mannequin(parts);
        float near = 1;
        for (int f = 0; f < script.Seconds * 60; f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            var g = parts.Posing.Frames(); var j = parts.Person.Plan.Joints;
            var fingers = g[Bone.HandR] * ((j[Bone.HandR] - j[Bone.ForeR]).Normalized() * 0.15f);
            near = MathF.Min(near, fingers.DistanceTo(g[Bone.Head] * (parts.Posing.Mouth - j[Bone.Head])));
        }
        Assert.InRange(near, 0, 0.09f);
    }

    [Fact]
    public void AHalfBoneTakesWhatAJointSharesAndNothingMore()
    {
        int[] bones = [Bone.ArmL, Bone.ForeL, Bone.Chest, 0]; float[] w = [0.5f, 0.3f, 0.2f, 0];
        HalfJoints.Share(bones, w, 0);
        Assert.Equal(1, w.Sum(), 5);
        Assert.Equal([Bone.ArmL, Bone.Count, Bone.Chest, 0], bones);
        Assert.Equal(0.6f, w[1], 5);
        Assert.Equal(0.2f, w[0], 5);
    }

    [Fact]
    public void FarOffPeopleFadeToTheSkinnedPoseAndBack()
    {
        var n = new Nearness { Value = 1 };
        float was = 1;
        for (int i = 0; i < 60; i++) { float v = n.Step(40, true, 1 / 60f); Assert.InRange(was - v, 0, 0.06f); was = v; }
        Assert.Equal(0, was);
        for (int i = 0; i < 60; i++) was = n.Step(5, true, 1 / 60f);
        Assert.Equal(1, was);
        Assert.InRange(n.Step(5, false, 1 / 60f), 0.9f, 1);
    }

    /// <summary>The added bones come in the documented order: the joints' halves, the skirt's grid, the hair.</summary>
    [Fact]
    public void AddedBonesKeepTheirOrder()
    {
        var parts = Person("dress");
        var names = parts.ExtraBones().Select(b => b.Name).ToList();
        Assert.Equal(["elbowL", "elbowR", "kneeL", "kneeR"], names.Take(4));
        Assert.Equal("dress0_0", names[4]);
        Assert.Equal("dress5_13", names[4 + SkirtCloth.Columns * 6 - 1]);
        Assert.StartsWith("hair", names[4 + SkirtCloth.Columns * 6]);
    }
}
