using System;
using System.Collections.Generic;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>What carries a body that is not on its feet, and so what the height of its place is measured to.</summary>
public enum Bear
{
    /// <summary>Sat: the height of what they sit on (metres).</summary>
    Seat,
    /// <summary>On their back: the height of what they lie on (metres).</summary>
    Back,
    /// <summary>Hands and feet on the floor: the hips' own height, as a share of what it is standing. Lengths go with the body's size.</summary>
    Limbs,
    /// <summary>Hung by the hands from a bar at <see cref="BodyTrack.Bar"/>: how far the shoulders are under the wrists, as a share of the arm.</summary>
    Hang,
}

/// <summary>Where the hips are carried this frame, <see cref="W"/> of the way (0..1), and how far the body is tipped forward (radians; -90 degrees on its back).</summary>
public struct BodyAim
{
    public float W, Pitch, Bar;
    public Bear Bear;
    public Vector3 At;
}

/// <summary>A foot brought to a place: the ball of it there, its toes tipped down by <see cref="Pitch"/> (up: less than nothing).</summary>
public struct FootAim
{
    public float W, Pitch;
    /// <summary>1 the left foot, -1 the right.</summary>
    public int Side;
    /// <summary>Lengths go with the body's size.</summary>
    public bool Sized;
    public Vector3 At;
}

/// <summary>One stop of the hips' or a foot's way: the time (0..1), the place (metres from the middle of where they stand; a foot's x is out to its own side) and the tip.</summary>
public readonly record struct Put(float T, float X, float Y, float Z, float Pitch = 0);

/// <summary>A way through places, eased as a clip's keys are.</summary>
public abstract class PlaceTrack
{
    public required Put[] Spots;
    Track[]? _curves;

    protected (Vector3 At, float Pitch) Where(float t, bool loop)
    {
        var c = _curves ??= Curves();
        return (new(c[0].Sample(t, loop), c[1].Sample(t, loop), c[2].Sample(t, loop)), c[3].Sample(t, loop));
    }

    Track[] Curves()
    {
        var made = new Track[4];
        for (int i = 0; i < 4; i++)
        {
            float Part(in Put s) => i switch { 0 => s.X, 1 => s.Y, 2 => s.Z, _ => s.Pitch };
            bool same = true;
            foreach (var s in Spots) same &= Part(s) == Part(Spots[0]);
            var keys = new Key[same ? 1 : Spots.Length];
            for (int k = 0; k < keys.Length; k++) keys[k] = new Key(Spots[k].T, Part(Spots[k]));
            made[i] = new Track { Bone = 0, Ch = Ch.PX, Keys = keys };
        }
        return made;
    }
}

public sealed class BodyTrack : PlaceTrack
{
    public required Bear Bear;
    /// <summary>The height of the bar hung from (metres).</summary>
    public float Bar;
    public BodyAim At(float t, bool loop, float weight)
    {
        var (at, pitch) = Where(t, loop);
        return new BodyAim { W = weight, At = at, Pitch = pitch, Bear = Bear, Bar = Bar };
    }
}

public sealed class FootTrack : PlaceTrack
{
    public required int Side;
    public bool Sized;
    public FootAim At(float t, bool loop, float weight)
    {
        var (at, pitch) = Where(t, loop);
        return new FootAim { W = weight, At = at, Pitch = pitch, Side = Side, Sized = Sized };
    }
}

/// <summary>
/// Where the body is at a piece it gets onto or up to, in the piece's own frame: <see cref="Ahead"/> metres from its middle
/// away from where people come to it, on something <see cref="Up"/> high, and turned about (<see cref="Turned"/>: the head
/// toward the far end, lying), <see cref="Aside"/> metres to their own left of it; one with a saddle is got onto from the side (<see cref="Beside"/>, <see cref="MachineVisit"/>). A clip's places are measured from there.
/// </summary>
public readonly record struct Station(float Ahead, float Up = 0, bool Turned = false, float Aside = 0, bool Beside = false)
{
    static readonly Dictionary<string, Station> OF = new()
    {
        ["treadmill walk"] = new(-0.10f, 0.18f), ["treadmill walk, new"] = new(0.08f, 0.18f), ["treadmill run"] = new(-0.10f, 0.18f),
        ["bike"] = new(-0.22f, Beside: true), ["bench press"] = new(-0.18f, Turned: true), ["dumbbells"] = new(-0.95f),
        ["pull ups"] = new(0), ["punch bag"] = new(-0.80f), ["yoga"] = new(0, 0.02f), ["stretch down"] = new(0, 0.02f),
        // (Off the cabinet with the record on, and up to the board.)
        ["dance"] = new(-1.25f), ["chess"] = new(-0.52f),
        // (Under the tap, and over the grill.)
        ["wash hands"] = new(-0.48f), ["brush teeth"] = new(-0.50f), ["grill"] = new(-0.58f), ["grill, open"] = new(-0.58f), ["water plant"] = new(-0.68f),
        // (The handset at arm's length.)
        ["paint at easel"] = new(-0.62f),
        ["telephone"] = new(-ActClips.HandsetAhead),
        // (Clear of the doors' swing, on the side of the grip.)
        ["fridge snack"] = new(-0.90f, Aside: 0.12f), ["dish from the cupboard"] = new(-0.77f, Aside: 0.03f), ["load clothes"] = new(-0.84f, Aside: -0.10f), ["fold clothes"] = new(-0.84f, Aside: -0.10f),
    };

    /// <summary>The station of an act (null: it is done where people come to the piece).</summary>
    public static Station? Of(string act) => OF.TryGetValue(act, out var at) ? at : null;

    /// <summary>The same for someone this fit: a beginner may stand elsewhere (up at the rail they hold).</summary>
    public static Station? Of(string act, float fit) => fit < ActClips.Beginner && OF.TryGetValue(act + ", new", out var at) ? at : Of(act);
}
