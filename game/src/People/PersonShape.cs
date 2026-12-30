using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>One person's shaped body (Person in src/view/figure/person.ts).</summary>
public sealed class ShapedPerson
{
    public required Appearance Look;
    public required MorphedHuman Human;
    /// <summary>Per welded vertex: how much the house style scales the skin locally (the face moves scale with it).</summary>
    public required float[] Gain;
    public float Lift;
    public required BodyPlan Plan;
    /// <summary>Per welded vertex, the bone carrying most of its weight.</summary>
    public required byte[] Major;
    public Vector3 EyeL, EyeR;
    public float EyeRadius;
    /// <summary>How far the iris reaches round the eyeball (radians): life's ring size on this person's eye.</summary>
    public float IrisReach => Proportion.IrisReach(EyeRadius, Plan.Marks.Scale);
}

/// <summary>
/// Port of shapePerson and its helpers in src/view/figure/person.ts: the morph, the house trunk,
/// head and eyes, the relaxed under-eye, the tucked mouth, the shoe lift and tipped feet, and the
/// measured marks.
/// </summary>
public static class PersonShape
{
    /// <summary>Drawn enlargement of the head and the eyes over life's proportions (<see cref="Proportion"/>): the style's.</summary>
    public static float HouseHead => Style.Head;
    public static float HouseEyes => Style.Eyes(false);
    public static float HouseFeminineEyes => Style.Eyes(true);
    public static float HouseScale(bool feminine) => feminine ? 0.945f : 0.95f;
    public static float HouseTrunk(bool feminine) => 0f;

    static readonly Dictionary<string, float> Lifts = new() { ["sneakers"] = 0.015f, ["flats"] = 0.008f, ["heels"] = 0.055f, ["boots"] = 0.016f, ["barefoot"] = 0 };
    /// <summary>How far the shoe raises the heel off the ground (shoeLift in outfit.ts).</summary>
    public static float ShoeLift(string style) => Lifts.TryGetValue(style, out var l) ? l : 0;

    /// <summary>How much the figure is scaled in the world: the height slider and the frame's house scale.</summary>
    public static float WorldScale(Appearance look) => (float)Bone.Tri(look.Height, 0.92, 1, 1.08) * HouseScale(look.Feminine) * (float)Growth.Size(look);

    static float Ease(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static readonly LinkedList<(string key, ShapedPerson person)> _kept = new();

    /// <summary>
    /// The shaped body, kept for the next build of the same shape (remember("person") in build.ts):
    /// a new outfit, hair, colour or height reuses it. Its look and world scale are this look's.
    /// </summary>
    public static ShapedPerson ShapeKept(Appearance look, float lift)
    {
        string key = BodyFields.ShapeKey(look, lift);
        ShapedPerson? kept = null;
        lock (_kept)
            for (var node = _kept.First; node is not null; node = node.Next)
                if (node.Value.key == key) { kept = node.Value.person; _kept.Remove(node); _kept.AddLast(node); break; }
        if (kept is null)
        {
            kept = Shape(look, lift);
            lock (_kept) { _kept.AddLast((key, kept)); while (_kept.Count > 8) _kept.RemoveFirst(); }
            return kept;
        }
        var marks = kept.Plan.Marks.Copy();
        marks.Scale = WorldScale(look);
        return new ShapedPerson
        {
            Look = look, Human = kept.Human, Gain = kept.Gain, Lift = kept.Lift, Major = kept.Major,
            Plan = new BodyPlan { Marks = marks, Joints = kept.Plan.Joints, Min = kept.Plan.Min, Max = kept.Plan.Max },
            EyeL = kept.EyeL, EyeR = kept.EyeR, EyeRadius = kept.EyeRadius,
        };
    }

    /// <summary>
    /// Only the shaped body's points (no normals, airbrush or marks): what a live morph's two ends need.
    /// </summary>
    public static float[] ShapedPositions(Appearance look, float lift, HumanAsset? asset = null) => Shape(look, lift, asset, positionsOnly: true).Human.Positions;

    public static ShapedPerson Shape(Appearance look, float lift, HumanAsset? asset = null, bool positionsOnly = false)
    {
        asset ??= HumanAsset.Shared;
        bool fem = look.Feminine;
        MorphedHuman human;
        using (Prof.Lap("shape: morph")) human = HumanMorph.Morph(look, asset);
        var lapS = Prof.Lap("shape: style");
        var gain = new float[asset.Welded];
        Proportion.Apply(human, gain, fem);
        StretchTrunk(human, HouseTrunk(fem), 0);
        Growth.Shape(human, look);
        float young = Style.Step == 0 ? 0 : (float)Growth.Youth(look);
        ApplyHouseStyle(human, gain, fem, (float)Growth.Head(look), 1 + 0.14f * young);
        HumanMorph.RelaxUnderEye(human, Proportion.Natural(fem) * Proportion.Head(fem) * (fem ? HouseFeminineEyes : HouseEyes), fem);
        if (Style.Sculpt) FaceSculpt.FitLids(human);
        TuckMouth(human);
        var P = human.Positions;
        int n = asset.Welded;
        var major = new byte[n];
        for (int v = 0; v < n; v++) major[v] = asset.SkinIndex[v * 4];
        bool IsTorso(int v) => major[v] <= Bone.Chest;
        bool IsArm(int v) => major[v] >= Bone.ArmL && major[v] <= Bone.HandR;

        (float minX, float maxX, float minZ, float maxZ, int n) Slab(float y, float half, Func<int, bool> keep)
        {
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity, minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            int c = 0;
            for (int v = 0; v < n; v++)
            {
                float py = P[v * 3 + 1];
                if (MathF.Abs(py - y) > half || !keep(v)) continue;
                float x = P[v * 3], z = P[v * 3 + 2];
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
                c++;
            }
            return (minX, maxX, minZ, maxZ, c);
        }

        var hips0 = human.Joint("hips"); var chest0 = human.Joint("chest");
        // The waist: the trunk's narrowest outline between hips and ribs, read off the edges that cross
        // each height (a thin slab of points can miss the side of a coarse mesh altogether).
        float waistY = hips0.Y, waistHalf = float.PositiveInfinity;
        float w0 = hips0.Y + 0.07f, wStep = 0.005f;
        var outline = new float[Math.Max(1, (int)((chest0.Y + 0.06f - w0) / wStep) + 1)];
        var (edgeStart, edgeTo) = asset.Neighbours();
        for (int v = 0; v < n; v++)
        {
            if (P[v * 3] <= 0 || !IsTorso(v)) continue;
            for (int e = edgeStart[v]; e < edgeStart[v + 1]; e++)
            {
                int u = edgeTo[e]; float ya = P[v * 3 + 1], yb = P[u * 3 + 1];
                if (yb <= ya || !IsTorso(u)) continue;
                for (int k = Math.Max(0, (int)MathF.Ceiling((ya - w0) / wStep)); k < outline.Length && w0 + k * wStep <= yb; k++)
                    outline[k] = MathF.Max(outline[k], P[v * 3] + (P[u * 3] - P[v * 3]) * (w0 + k * wStep - ya) / (yb - ya));
            }
        }
        for (int k = 0; k < outline.Length; k++) if (outline[k] > 0.05f && outline[k] < waistHalf) { waistHalf = outline[k]; waistY = w0 + k * wStep; }
        if (!float.IsFinite(waistHalf)) { waistY = human.Joint("spine").Y; waistHalf = Slab(waistY, 0.015f, IsTorso).maxX; }
        var waist = Slab(waistY, 0.012f, IsTorso);
        Shift(human, 0, lift, -(waist.minZ + waist.maxZ) / 2);
        waistY += lift;
        if (lift > 0.03f) TipFeet(human, lift - 0.0065f);
        lapS.Dispose();
        if (positionsOnly) return new ShapedPerson { Look = look, Human = human, Gain = gain, Plan = null!, Major = major, Lift = lift };
        using (Prof.Lap("shape: airbrush")) human.Airbrush = HumanMorph.AirbrushField(human, fem);
        using (Prof.Lap("shape: normals")) human.Normals = HumanMorph.WeldedNormals(asset, P, human.FaceMask, human.Airbrush);

        Vector3 J(string name) => human.Joint(name);
        float fat = (float)(look.Weight - 0.4) / 0.6f;
        float muscle = (float)(look.Muscle - 0.4) / 0.6f;
        Vector3 shoulder = J("armL"), elbow = J("foreL"), wrist = J("handL");
        Vector3 hip = J("legL"), knee = J("shinL"), ankle = J("footL");
        var headPivot = J("head"); var neckJ = J("neck");

        float RadiusAlong(Vector3 a, Vector3 b, float t0, float t1, Func<int, bool> keep)
        {
            var u = b - a; float l2 = u.LengthSquared();
            double sum = 0; int count = 0;
            for (int v = 0; v < n; v++)
            {
                if (!keep(v)) continue;
                var w = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) - a;
                float t = w.Dot(u) / l2;
                if (t < t0 || t > t1) continue;
                sum += (w - u * t).Length(); count++;
            }
            return count > 0 ? (float)(sum / count) : 0.03f;
        }
        bool LeftArm(int v) => P[v * 3] > 0 && IsArm(v);
        float armRadius = RadiusAlong(shoulder, elbow, 0.3f, 0.6f, v => LeftArm(v) && major[v] == Bone.ArmL) * 1.1f;
        float wristRadius = RadiusAlong(elbow, wrist, 0.85f, 1.0f, v => LeftArm(v) && major[v] == Bone.ForeL) * 1.05f;
        var thighSlab = Slab(hip.Y + (knee.Y - hip.Y) * 0.15f, 0.01f, v => P[v * 3] > 0.005f && !IsArm(v));
        float thighRadius = float.IsFinite(thighSlab.minX) ? (thighSlab.maxX - thighSlab.minX) / 2 : 0.08f;
        float ankleRadius = RadiusAlong(new Vector3(ankle.X, ankle.Y + 0.06f, ankle.Z), ankle, 0, 0.4f, v => P[v * 3] > 0 && major[v] == Bone.ShinL) * 1.04f;
        bool NotArm(int v) => !IsArm(v);
        var hipSlab = Slab(hip.Y + 0.04f, 0.012f, NotArm);
        float seatHalf = 0;
        for (float y = hip.Y - 0.12f; y < hip.Y + 0.06f; y += 0.01f) seatHalf = MathF.Max(seatHalf, Slab(y, 0.006f, NotArm).maxX);
        float ribY = chest0.Y + lift, chestFront = float.NegativeInfinity;
        for (float y = J("chest").Y; y < shoulder.Y - 0.02f; y += 0.005f)
        {
            var s = Slab(y, 0.004f, IsTorso);
            if (s.n > 0 && s.maxZ > chestFront) { chestFront = s.maxZ; ribY = y; }
        }
        var rib = Slab(ribY, 0.006f, IsTorso);
        float crotchY = float.PositiveInfinity;
        for (int v = 0; v < n; v++) if (IsTorso(v) && MathF.Abs(P[v * 3]) < 0.015f && P[v * 3 + 1] < hip.Y + 0.05f) crotchY = MathF.Min(crotchY, P[v * 3 + 1]);
        if (!float.IsFinite(crotchY)) crotchY = hip.Y - 0.065f;
        var neckSlab = Slab((neckJ.Y + headPivot.Y) / 2, 0.006f, v => major[v] == Bone.Neck);
        float neckRadius = float.IsFinite(neckSlab.minX) ? (neckSlab.maxX - neckSlab.minX) / 2 : 0.045f;
        var neckBase = new Vector3(0, neckJ.Y, float.IsFinite(neckSlab.minZ) ? (neckSlab.minZ + neckSlab.maxZ) / 2 : neckJ.Z);
        float shoulderTop = shoulder.Y;
        for (int v = 0; v < n; v++)
            if (MathF.Abs(P[v * 3] - shoulder.X) < 0.02f && MathF.Abs(P[v * 3 + 2] - shoulder.Z) < 0.05f && !(major[v] == Bone.Head || major[v] == Bone.Neck))
                shoulderTop = MathF.Max(shoulderTop, P[v * 3 + 1]);
        float footMin = float.PositiveInfinity, footMax = float.NegativeInfinity;
        for (int v = 0; v < n; v++) { if (major[v] != Bone.FootL) continue; footMin = MathF.Min(footMin, P[v * 3 + 2]); footMax = MathF.Max(footMax, P[v * 3 + 2]); }
        var toe = new Vector3(ankle.X + 0.012f, 0.026f, footMax - 0.012f);
        float heelLow = float.PositiveInfinity;
        for (int v = 0; v < n; v++) if (major[v] == Bone.FootL && P[v * 3 + 2] < footMin + 0.03f) heelLow = MathF.Min(heelLow, P[v * 3 + 1]);
        var heel = new Vector3(ankle.X, 0.034f + (float.IsFinite(heelLow) ? MathF.Max(0, heelLow) : lift), footMin + 0.032f);
        var seatSlab = Slab(hip.Y - 0.06f, 0.012f, v => P[v * 3] > 0.01f && !IsArm(v));
        float backDepth = float.IsFinite(seatSlab.minZ) ? hip.Z - seatSlab.minZ : thighRadius;
        float sitHeight = backDepth + (J("hips").Y - hip.Y);

        float top = 0;
        for (int v = 0; v < n; v++) if (major[v] == Bone.Head) top = MathF.Max(top, P[v * 3 + 1]);

        var marks = new Landmarks
        {
            Feminine = fem, Fat = fat, Muscle = muscle, Lift = lift,
            HipY = hip.Y, CrotchY = crotchY, WaistY = waistY, RibY = ribY, ShoulderY = shoulderTop - 0.014f,
            NeckBase = neckBase, HeadPivot = headPivot, NeckRadius = neckRadius,
            Shoulder = shoulder, Elbow = elbow, Wrist = wrist, WristRadius = wristRadius, ArmRadius = armRadius,
            ArmAngle = MathF.Atan2(wrist.X - shoulder.X, shoulder.Y - wrist.Y),
            Hip = hip, Knee = knee, Ankle = ankle, ThighRadius = thighRadius, AnkleRadius = ankleRadius,
            Toe = toe, Heel = heel, WaistHalf = waistHalf, HipHalf = hipSlab.maxX, SeatHalf = seatHalf,
            Crown = top, BellyFront = Slab(waistY, 0.05f, IsTorso).maxZ, ChestHalf = rib.maxX, ChestFront = chestFront, ChestBack = -rib.minZ, SitHeight = sitHeight,
            Scale = WorldScale(look),
        };
        var joints = new Vector3[Bone.Count];
        for (int b = 0; b < Bone.Count; b++) joints[b] = J(Bone.Names[b]);
        Vector3 lo = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity), hi = -lo;
        for (int v = 0; v < n; v++)
        {
            var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            lo = lo.Min(p); hi = hi.Max(p);
        }
        var plan = new BodyPlan
        {
            Marks = marks, Joints = joints,
            Min = new Vector3(lo.X - 0.09f, -0.03f, lo.Z - 0.1f),
            Max = new Vector3(hi.X + 0.09f, hi.Y + 0.06f, hi.Z + 0.1f),
        };
        var eyeL = J("eyeL"); var eyeR = J("eyeR"); var eyeTop = J("eyeTopL");
        return new ShapedPerson
        {
            Look = look, Human = human, Gain = gain, Lift = lift, Plan = plan, Major = major,
            EyeL = eyeL, EyeR = eyeR, EyeRadius = (eyeTop - eyeL).Length(),
        };
    }

    /// <summary>Lengthen the trunk and neck in place (stretchTrunk in person.ts).</summary>
    public static void StretchTrunk(MorphedHuman human, float trunk, float neck)
    {
        if (trunk == 0 && neck == 0) return;
        var asset = human.Asset; var P = human.Positions; var Jt = human.Joints;
        float y0 = human.Joint("legL").Y + 0.015f, y1 = human.Joint("neck").Y, y2 = human.Joint("head").Y, ys = human.Joint("armL").Y;
        float Lift(float y) => y <= y0 ? 0 : y < y1 ? trunk * (y - y0) / (y1 - y0) : y < y2 ? trunk + neck * (y - y1) / (y2 - y1) : trunk + neck;
        float shoulder = Lift(ys), crown = trunk + neck;
        float ByBone(int bone, float y) => bone <= Bone.Neck ? Lift(y) : bone == Bone.Head ? crown : bone <= Bone.HandR ? shoulder : 0;
        int n = asset.Welded;
        for (int v = 0; v < n; v++)
        {
            float y = P[v * 3 + 1], d = 0;
            for (int k = 0; k < 4; k++)
            {
                int w = asset.SkinWeight[v * 4 + k];
                if (w != 0) d += w / 255f * ByBone(asset.SkinIndex[v * 4 + k], y);
            }
            P[v * 3 + 1] = y + d;
        }
        foreach (var (name, i) in asset.Joint)
        {
            int bone = Array.IndexOf(Bone.Names, name);
            float y = Jt[i * 3 + 1], d;
            if (bone >= 0) d = bone <= Bone.Neck ? Lift(y) : ByBone(bone, y);
            else if (name.StartsWith("handTip")) d = shoulder;
            else if (name.StartsWith("toe")) d = 0;
            else d = crown;
            Jt[i * 3 + 1] = y + d;
        }
        human.Height += crown;
    }

    static readonly string[] OnHead = ["head", "headTop", "eyeL", "eyeR", "eyeFrontL", "eyeFrontR", "eyeTopL", "eyeTopR", "jaw", "teethUpper", "teethUpperFront", "teethLower", "mouth"];

    /// <summary>The house head and eyes (applyHouseStyle in person.ts).</summary>
    static void ApplyHouseStyle(MorphedHuman m, float[] gain, bool feminine, float grown = 1, float eyed = 1)
    {
        var asset = m.Asset; var P = m.Positions; var Jt = m.Joints;
        var head = m.Joint("head"); var eyeL = m.Joint("eyeL"); var eyeR = m.Joint("eyeR"); var top = m.Joint("eyeTopL");
        float r = (top - eyeL).Length();
        float H = HouseHead * Proportion.Head(feminine) * grown, E = (feminine ? HouseFeminineEyes : HouseEyes) * eyed;
        // Grow into the socket, not out of the face. Move the rim, globe and
        // rotation pivot together; taper the displacement off across the orbit.
        float seat = Style.Sculpt ? (E - 1) * r * 0.82f : 0;
        // (A child's head is already large beside its body: drawn, it grows by less.)
        H *= 1 + (1.03f / Style.Head - 1) * Math.Clamp((eyed - 1) / 0.14f, 0, 1) * (Style.Step == 0 ? 0 : 1);
        Vector3[] eyes = [eyeL, eyeR];
        for (int v = 0; v < asset.Welded; v++)
        {
            int i = v * 3;
            float x = P[i], y = P[i + 1], z = P[i + 2];
            float g = 1;
            foreach (var c in eyes)
            {
                float dx = x - c.X, dy = (y - c.Y) * 1.15f, dz = z - c.Z;
                float w = 1 - Ease(r * 1.05f, r * 3.6f, MathF.Sqrt(dx * dx + dy * dy + dz * dz));
                if (w <= 0) continue;
                float kk = 1 + (E - 1) * w;
                x = c.X + (x - c.X) * kk; y = c.Y + (y - c.Y) * kk; z = c.Z + (z - c.Z) * kk;
                z -= seat * w;
                g *= kk;
            }
            float k = 1 + (H - 1) * asset.BoneWeight(v, Bone.Head);
            P[i] = head.X + (x - head.X) * k; P[i + 1] = head.Y + (y - head.Y) * k; P[i + 2] = head.Z + (z - head.Z) * k;
            gain[v] *= g * k;
        }
        foreach (var name in OnHead)
        {
            int i = asset.Joint[name] * 3;
            if (name.StartsWith("eye"))
            {
                var c = name.EndsWith('L') ? eyeL : eyeR;
                Jt[i] = c.X + (Jt[i] - c.X) * E; Jt[i + 1] = c.Y + (Jt[i + 1] - c.Y) * E; Jt[i + 2] = c.Z + (Jt[i + 2] - c.Z) * E - seat;
            }
            Jt[i] = head.X + (Jt[i] - head.X) * H; Jt[i + 1] = head.Y + (Jt[i + 1] - head.Y) * H; Jt[i + 2] = head.Z + (Jt[i + 2] - head.Z) * H;
        }
    }

    /// <summary>Draw the deep inside of the mouth in a little toward the lips (tuckMouth).</summary>
    static void TuckMouth(MorphedHuman m)
    {
        var P = m.Positions;
        var lips = m.Asset.Landmarks["lipLoop"];
        var c = Vector3.Zero;
        foreach (var v in lips) c += new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) / lips.Length;
        var onLoop = new HashSet<int>(); foreach (var v in lips) onLoop.Add(v);
        foreach (var v in m.Asset.Landmarks["mouthInterior"])
        {
            if (onLoop.Contains(v)) continue;
            var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            float d = (p - c).Length();
            float near = float.PositiveInfinity;
            foreach (var u in lips) near = MathF.Min(near, (p - new Vector3(P[u * 3], P[u * 3 + 1], P[u * 3 + 2])).Length());
            float k = 1 - 0.18f * Ease(0.012f, 0.03f, d) - 0.1f * Ease(0.002f, 0.008f, near);
            var q = c + (p - c) * k;
            P[v * 3] = q.X; P[v * 3 + 1] = q.Y; P[v * 3 + 2] = q.Z;
        }
    }

    static void Shift(MorphedHuman m, float dx, float dy, float dz)
    {
        foreach (var arr in new[] { m.Positions, m.Joints })
            for (int i = 0; i < arr.Length; i += 3) { arr[i] += dx; arr[i + 1] += dy; arr[i + 2] += dz; }
    }

    /// <summary>Point the feet down at the ankle until the ball is back on the sole, toes level (tipFeet).</summary>
    static void TipFeet(MorphedHuman m, float drop)
    {
        var P = m.Positions; var asset = m.Asset; int n = asset.Welded;
        foreach (var (bone, name) in new[] { (Bone.FootL, "footL"), (Bone.FootR, "footR") })
        {
            var aj = m.Joint(name); float ay = aj.Y, az = aj.Z;
            float front = float.NegativeInfinity;
            for (int v = 0; v < n; v++) if (asset.SkinIndex[v * 4] == bone) front = MathF.Max(front, P[v * 3 + 2]);
            float ballZ = front - 0.062f, ballY = float.PositiveInfinity;
            for (int v = 0; v < n; v++) if (asset.SkinIndex[v * 4] == bone && MathF.Abs(P[v * 3 + 2] - ballZ) < 0.01f) ballY = MathF.Min(ballY, P[v * 3 + 1]);
            if (!float.IsFinite(ballY)) continue;
            float dy = ballY - ay, dz = ballZ - az;
            double lo = 0, hi = Math.Atan2(dz, -dy);
            for (int i = 0; i < 30; i++)
            {
                double t = (lo + hi) / 2;
                if (dy * Math.Cos(t) - dz * Math.Sin(t) > dy - drop) lo = t; else hi = t;
            }
            float turn = (float)((lo + hi) / 2);
            float by = ay + dy * MathF.Cos(turn) - dz * MathF.Sin(turn), bz = az + dy * MathF.Sin(turn) + dz * MathF.Cos(turn);
            for (int v = 0; v < n; v++)
            {
                float w = asset.BoneWeight(v, bone);
                if (w <= 0) continue;
                float t = turn * w;
                float y = P[v * 3 + 1] - ay, z = P[v * 3 + 2] - az;
                float ny = ay + y * MathF.Cos(t) - z * MathF.Sin(t), nz = az + y * MathF.Sin(t) + z * MathF.Cos(t);
                float k = Math.Clamp((nz - (bz - 0.012f)) / 0.03f, 0, 1);
                float back = -turn * k * k * (3 - 2 * k) * w;
                if (back != 0)
                {
                    float ry = ny - by, rz = nz - bz;
                    ny = by + ry * MathF.Cos(back) - rz * MathF.Sin(back);
                    nz = bz + ry * MathF.Sin(back) + rz * MathF.Cos(back);
                }
                P[v * 3 + 1] = ny; P[v * 3 + 2] = nz;
            }
        }
    }

    /// <summary>The welded triangles of the skin, leaving out the regions listed.</summary>
    public static int[] SkinTriangles(HumanAsset asset, params string[] skip)
    {
        var skipIds = new HashSet<int>(); foreach (var s in skip) skipIds.Add(asset.RegionId(s));
        var out_ = new List<int>(asset.Index.Length);
        var index = asset.Index; var remap = asset.Remap; var region = asset.Region;
        for (int t = 0; t < index.Length; t += 3)
        {
            if (skipIds.Contains(region[index[t]]) || skipIds.Contains(region[index[t + 1]]) || skipIds.Contains(region[index[t + 2]])) continue;
            out_.Add(remap[index[t]]); out_.Add(remap[index[t + 1]]); out_.Add(remap[index[t + 2]]);
        }
        return out_.ToArray();
    }
}
