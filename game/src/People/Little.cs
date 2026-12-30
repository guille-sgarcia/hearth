using System;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>What a small child is doing with their body.</summary>
public enum Doing { Stand, Toddle, Crawl, Tumble, Sit, Play, Reach, Tantrum }

/// <summary>
/// How someone of two or three moves: a wide, rolling walk with the hands up for balance; down on hands and knees; sat on
/// the floor with a thump, playing there; both arms up to be lifted; and a tantrum, sat down with fists and heels.
/// Laid over the ordinary pose each frame, after the clips and before the feet are stood on the floor
/// (<see cref="Puppet.Step"/>). Each is eased into the next.
/// </summary>
public sealed class Little
{
    /// <summary>The seat of someone sat on the floor (metres).</summary>
    public const float FloorSeat = 0.035f;

    public Doing Now { get; private set; } = Doing.Stand;
    /// <summary>What the eyes are on (world), or null.</summary>
    public Vector3? Looks;
    float _time, _steps;
    readonly float[] _w = new float[8];

    /// <summary>How far down on hands and knees they are.</summary>
    public float OnFours => _w[(int)Doing.Crawl];
    /// <summary>The pose to ask for under it (sat on the floor, or on their feet).</summary>
    public PoseKind Under => Now is Doing.Tumble or Doing.Sit or Doing.Play or Doing.Tantrum ? PoseKind.Sit : PoseKind.Idle;
    /// <summary>The face that goes with it ("": the mood's own).</summary>
    public string Face => Now switch
    {
        Doing.Tumble => _time < 0.9f ? "surprise" : "puzzle", Doing.Tantrum => "weep", Doing.Reach => "delight", Doing.Play => "focus", Doing.Toddle => "delight", _ => "",
    };

    public void Do(Doing what) { if (what == Now) return; Now = what; _time = 0; }
    /// <summary>Seconds at it.</summary>
    public float For => _time;

    static void Turn(Posing p, int bone, float x, float y = 0, float z = 0) => p.R[bone].Premultiply(BoneRot.FromEuler(new Vector3(x, y, z), "YXZ"));

    internal void Shape(Puppet body, float dt)
    {
        _time += dt;
        float speed = body.Motion.Speed;
        _steps += dt * (Now == Doing.Crawl ? 1.2f + speed * 3.2f : 0);
        for (int i = 0; i < _w.Length; i++) _w[i] += ((i == (int)Now ? 1 : 0) - _w[i]) * (1 - MathF.Exp(-dt / (i == (int)Doing.Tumble ? 0.05f : 0.12f)));
        var p = body.Posing; var plan = body.Plan; float s = plan.Marks.Scale;

        float walk = 0; foreach (var e in body.Anim.Mix.Entries) if (e.State.Kind == PoseKind.Walk) walk += e.Weight;
        float toddle = walk * (1 - OnFours);
        if (toddle > 0.01f)
        {
            // Rolling from foot to foot, feet apart, the hands out and up for balance.
            float roll = MathF.Sin(body.Anim.Cycles * MathF.Tau), w = toddle;
            Turn(p, Bone.Hips, 0, 0.10f * roll * w, 0.10f * roll * w); Turn(p, Bone.Spine, -0.05f * w, -0.08f * roll * w, -0.13f * roll * w); Turn(p, Bone.Head, 0, 0, 0.05f * roll * w);
            Turn(p, Bone.LegL, 0, 0, 0.13f * w); Turn(p, Bone.LegR, 0, 0, -0.13f * w); Turn(p, Bone.FootL, 0, 0.2f * w, -0.1f * w); Turn(p, Bone.FootR, 0, -0.2f * w, 0.1f * w);
            Turn(p, Bone.ArmL, -0.45f * w, 0, 0.75f * w); Turn(p, Bone.ArmR, -0.45f * w, 0, -0.75f * w);
            Turn(p, Bone.ForeL, -0.75f * w, 0, 0.3f * w + 0.12f * roll * w); Turn(p, Bone.ForeR, -0.75f * w, 0, -0.3f * w + 0.12f * roll * w);
            p.HipsPos.Y += 0.012f * MathF.Abs(roll) * w;
        }
        if (OnFours > 0.005f) Crawl(p, plan, OnFours);
        float tumble = _w[(int)Doing.Tumble], play = _w[(int)Doing.Play], reach = _w[(int)Doing.Reach], rage = _w[(int)Doing.Tantrum], sits = tumble + play + rage + _w[(int)Doing.Sit];
        if (sits > 0.01f)
        {
            // Sat on the floor: the legs out in front and apart, a round back.
            float w = MathF.Min(1, sits);
            Turn(p, Bone.LegL, 0.06f * w, 0.34f * w); Turn(p, Bone.LegR, 0.06f * w, -0.34f * w);
            Turn(p, Bone.Spine, 0.10f * w); Turn(p, Bone.Head, 0.04f * w);
        }
        if (tumble > 0.01f)
        {
            // Down with a bump: the arms fly up, the head nods with it, then a hand to the floor either side.
            float bump = _time < 1.2f ? MathF.Exp(-_time / 0.22f) : 0, w = tumble;
            Turn(p, Bone.Spine, -0.35f * bump * w); Turn(p, Bone.Head, 0.35f * bump * w);
            Turn(p, Bone.ArmL, -1.3f * bump * w, 0, (0.35f + 0.9f * bump) * w); Turn(p, Bone.ArmR, -1.3f * bump * w, 0, -(0.35f + 0.9f * bump) * w);
            Turn(p, Bone.LegL, -0.5f * bump * w); Turn(p, Bone.LegR, -0.5f * bump * w);
        }
        if (play > 0.01f)
        {
            // Bent over the things on the floor between the knees, a hand to each in turn; one lifted now and then to look at.
            float w = play, t = _time;
            Turn(p, Bone.Spine, 0.26f * w); Turn(p, Bone.Chest, 0.14f * w); Turn(p, Bone.Neck, 0.12f * w); Turn(p, Bone.Head, (0.16f + 0.05f * MathF.Sin(t * 1.3f)) * w, 0.12f * MathF.Sin(t * 0.9f) * w, 0.08f * MathF.Sin(t * 0.6f) * w);
            for (int side = 1; side >= -1; side -= 2)
            {
                float u = t * 0.45f + (side > 0 ? 0 : 0.5f); u -= MathF.Floor(u);
                float lift = Mixer<int>.Smooth(MathF.Min(u, 1 - u) * 5 - 0.6f), knock = side < 0 && u > 0.35f && u < 0.6f ? MathF.Abs(MathF.Sin(u * 60)) : 0;
                float x = 0.03f + 0.05f * (1 - lift), y = (0.055f + 0.13f * lift + 0.03f * knock) / s, z = 0.23f - 0.05f * lift;
                p.ReachTo(side, Floor(body, new Vector3(side * x / s, y, z / s)), new Vector3(-side * 0.3f, -0.55f, 0.78f).Normalized(), new Vector3(-side * 0.75f, -0.5f, -0.1f).Normalized(), new System.Numerics.Vector3(0.9f, -0.3f, -0.4f), w, Fist.Grip);
            }
        }
        if (reach > 0.01f)
        {
            // Both arms up, on tiptoe, opening and shutting the hands.
            float w = reach, bob = MathF.Sin(_time * 7) * Mixer<int>.Smooth(MathF.Sin(_time * 1.1f) + 0.4f);
            Turn(p, Bone.ArmL, -2.55f * w, 0, -0.10f * w); Turn(p, Bone.ArmR, -2.55f * w, 0, 0.10f * w);
            Turn(p, Bone.ForeL, (-0.15f + 0.12f * bob) * w); Turn(p, Bone.ForeR, (-0.15f - 0.12f * bob) * w);
            Turn(p, Bone.Spine, -0.08f * w); Turn(p, Bone.Neck, -0.22f * w); Turn(p, Bone.Head, -0.28f * w, 0, 0.06f * bob * w);
            Turn(p, Bone.FootL, (0.12f + 0.10f * bob) * w); Turn(p, Bone.FootR, (0.12f + 0.10f * bob) * w);
            p.HipsPos.Y += (0.012f + 0.012f * bob) * w;
            if (w > 0.5f) p.ShapeL = p.ShapeR = HandShape.Open;
        }
        if (rage > 0.01f)
        {
            // Sat down on the spot: heels and fists in turn, the head thrown back and shaken. It comes in waves.
            float w = rage, t = _time, wave = 0.55f + 0.45f * MathF.Sin(t * 0.9f), beat = t * 9;
            Turn(p, Bone.Spine, (-0.32f + 0.10f * MathF.Sin(beat * 0.5f)) * w * wave); Turn(p, Bone.Head, (-0.30f * wave + 0.1f) * w, 0.35f * MathF.Sin(t * 6.5f) * wave * w);
            for (int side = 1; side >= -1; side -= 2)
            {
                float hit = MathF.Max(0, MathF.Sin(beat + (side > 0 ? 0 : MathF.PI))) * wave;
                int leg = side > 0 ? Bone.LegL : Bone.LegR, arm = side > 0 ? Bone.ArmL : Bone.ArmR;
                Turn(p, leg, -0.55f * hit * w); Turn(p, leg + 1, 0.75f * hit * w);
                Turn(p, arm, (-0.5f - 1.5f * MathF.Max(0, MathF.Sin(beat + (side > 0 ? MathF.PI : 0)))) * w * wave, 0, side * 0.35f * w); Turn(p, arm + 1, -0.9f * w);
            }
            if (w > 0.5f) p.ShapeL = p.ShapeR = HandShape.Grip;
        }
    }

    /// <summary>A place on the floor by where they are sat (x left, y up, z ahead; body units) in the skeleton's space.</summary>
    static Vector3 Floor(Puppet body, Vector3 at) => at + new Vector3(0, -body.Lift / body.Plan.Marks.Scale, 0);

    /// <summary>On hands and knees: the back level, a hand and the other side's knee forward together.</summary>
    void Crawl(Posing p, BodyPlan plan, float w)
    {
        var j = plan.Joints;
        float thigh = (j[Bone.ShinL] - j[Bone.LegL]).Length(), arm = (j[Bone.ForeL] - j[Bone.ArmL]).Length() + (j[Bone.HandL] - j[Bone.ForeL]).Length();
        var was = new Quaternion[Bone.Count]; for (int b = 0; b < Bone.Count; b++) was[b] = p.R[b].Q;
        var hips = p.HipsPos;
        p.Neutral();
        float knee = plan.Marks.AnkleRadius * 1.5f, swing = MathF.Sin(_steps * MathF.Tau * 0.5f);
        // (The shoulders a little lower or higher than the hips, as the arms are long.)
        float trunk = (j[Bone.ArmL].Y - j[Bone.LegL].Y), tip = MathF.Asin(Math.Clamp((thigh + knee - arm * 0.97f) / trunk, -0.5f, 0.6f)), level = MathF.PI / 2 - 0.02f + tip;
        Turn(p, Bone.Hips, level, 0.05f * swing, 0);
        Turn(p, Bone.Neck, -0.42f); Turn(p, Bone.Head, -0.62f, -0.06f * swing);
        for (int side = 1; side >= -1; side -= 2)
        {
            float go = swing * side; // (the left hand and the right knee go together)
            int leg = side > 0 ? Bone.LegL : Bone.LegR, up = side > 0 ? Bone.ArmL : Bone.ArmR;
            Turn(p, leg, -level + 0.30f * go, 0, 0); Turn(p, leg + 1, MathF.PI / 2 - 0.30f * go + 0.12f * MathF.Max(0, -MathF.Cos(_steps * MathF.Tau * 0.5f) * side)); Turn(p, leg + 2, 0.75f);
            Turn(p, up, -level - 0.30f * go, 0, 0); p.R[up + 1].Q = Quaternion.Identity; Turn(p, up + 1, -0.12f - 0.25f * MathF.Max(0, MathF.Cos(_steps * MathF.Tau * 0.5f) * side)); Turn(p, up + 2, -1.25f);
        }
        p.HipsPos = new Vector3(p.HipsPos.X, thigh + knee + (j[Bone.Hips].Y - j[Bone.LegL].Y) * 0.2f, p.HipsPos.Z - trunk * 0.4f);
        p.ShapeL = p.ShapeR = HandShape.Flat;
        for (int b = 0; b < Bone.Count; b++) p.R[b].Q = was[b].Slerp(p.R[b].Q, w);
        p.HipsPos = hips.Lerp(p.HipsPos, w);
    }
}
