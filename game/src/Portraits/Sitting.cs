using System;
using Godot;
using Hearth.Anim;
using Hearth.People;
using Expression = Hearth.Anim.Expression;

namespace Hearth.Portraits;

/// <summary>How somebody holds themselves for their picture: by their age, their mood and a little by who they are.</summary>
public readonly record struct Sitting(float Turn, float Tilt, float Nod, float Shoulders, int Hand, HandPlace Place, Expression Face, float Air)
{
    public static readonly string[] MOODS = ["calm", "glad", "low", "sharp", "flirty", "tired"];

    /// <param name="own">0..1, the same for a person always: which way they turn, how much they tilt.</param>
    /// <param name="bold">-1 shy .. 1 outgoing.</param>
    public static Sitting For(string stage, double years, string mood, float own, float bold)
    {
        var way = own < 0.5f ? 1f : -1f;
        var (turn, tilt, nod, shoulders, hand) = stage switch
        {
            "toddler" or "infant" => (0.34f, 0.10f, -0.06f, 0.10f, 0),
            "child" => (0.40f, 0.13f, -0.03f, 0.06f, 0),
            "teen" => (0.62f, 0.07f, 0.05f, -0.03f, 0),
            "elder" => (0.46f, 0.04f, 0.02f, -0.02f, 0),
            _ => (0.56f, 0.05f, 0, 0, 0),
        };
        turn -= 0.08f * bold;
        nod -= 0.03f * bold;
        tilt += 0.04f * (own * 7 % 1 - 0.5f);
        var place = HandPlace.Heart;
        var face = FaceMap.For("content", 0.7f);
        var air = 0f;
        switch (mood)
        {
            case "glad": face = FaceMap.For("cheerful", 0.85f); tilt += 0.05f; nod -= 0.04f; shoulders += 0.03f; air = 0.35f; break;
            case "low": face = FaceMap.For("sad", 0.95f); tilt += 0.06f; nod += 0.16f; shoulders -= 0.07f; air = -0.55f; break;
            case "sharp": face = FaceMap.For("angry", 0.85f); tilt = 0; nod += 0.07f; turn -= 0.14f; shoulders += 0.05f; air = -0.3f; break;
            case "flirty": face = FaceMap.For("flirty", 1); tilt += 0.10f; turn += 0.12f; nod += 0.05f; air = 0.25f; if (stage is "young" or "adult" or "elder") (hand, place) = (1, HandPlace.Mouth); break;
            case "tired": face = FaceMap.For("tired", 1); tilt += 0.12f; nod += 0.11f; shoulders -= 0.08f; air = -0.35f; break;
        }
        return new Sitting(turn * way, tilt * way, nod, shoulders, hand * (int)way, place, face with { Saccades = 0, Droop = 0, Slump = 0 }, air);
    }

    /// <summary>The bones, after the plain standing pose.</summary>
    public void Bones(Posing p)
    {
        // (The head comes back most of the way to who is looking.)
        var back = -Turn * 0.62f;
        p.R[Bone.Chest].Y += -Turn * 0.10f;
        p.R[Bone.Neck].Y += back * 0.45f;
        p.R[Bone.Head].Y += back * 0.55f;
        p.R[Bone.Neck].Z += Tilt * 0.45f;
        p.R[Bone.Head].Z += Tilt * 0.55f;
        p.R[Bone.Neck].X += Nod * 0.45f;
        p.R[Bone.Head].X += Nod * 0.55f;
        p.R[Bone.ArmL].Z += Shoulders;
        p.R[Bone.ArmR].Z -= Shoulders;
        p.R[Bone.Chest].X -= Shoulders * 0.4f;
        if (Hand != 0) p.HandTo(Hand, Place, 1, 0);
    }

    /// <summary>The eyes meet whoever looks at the picture.</summary>
    public Vector2 Gaze => new(-Turn * 0.28f, Nod * 0.6f);
}
