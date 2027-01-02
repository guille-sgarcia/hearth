using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// A short scripted motion for looking at bodies and clothes: the studio films it (<c>--motion=NAME</c>)
/// and the motion meter measures it. The script tells a <see cref="Puppet"/> what the game would tell it.
/// </summary>
public sealed partial class MotionScript
{
    public required string Name;
    public required float Seconds;
    /// <summary>What the person is told at time t (seconds from the start), once a frame.</summary>
    public required Action<Puppet, float> Drive;
    /// <summary>A seat's top, or a mattress's (metres), where the person sits or lies.</summary>
    public float? Seat, Bed;
    /// <summary>The ground's height.</summary>
    public Func<float, float, float>? Ground;
    /// <summary>Wind across the person (m/s).</summary>
    public Vector3 Wind = new(0.6f, 0, 0.3f);
    /// <summary>What part a contact sheet shows (seconds).</summary>
    public float From, To;


    /// <summary>Do something once when the clock passes a mark.</summary>
    static void Once(Puppet p, float t, float at, ref int done, int index, Action what)
    {
        if (t < at || done > index) return;
        done = index + 1;
        what();
    }

    /// <summary>
    /// Back onto a bed from its foot, legs up, lie down in it, sit up at <paramref name="until"/> and get off it, as the
    /// game has it (0.9 s in, 0.7 s out). (Standing on <paramref name="floor"/>.)
    /// </summary>
    public static MotionScript InBed(BedShape bed, float floor, float until)
    {
        int lay = 0;
        var way = new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw));
        var foot = bed.Head + way * (bed.Length + 0.35f);
        return new MotionScript
        {
            Name = "bed", Seconds = until + 2, From = 0.1f, To = until + 1.5f, Bed = bed.Top - floor, Ground = (_, _) => floor,
            Drive = (p, t) =>
            {
                if (t <= 0) { lay = 0; p.SetPose(PoseKind.Idle, 0); }
                float u = t < until ? Mixer<int>.Smooth((t - 0.1f) / 0.9f) : 1 - Mixer<int>.Smooth((t - until) / 0.7f);
                bool leaving = t >= until;
                var o = p.SitUpOn(bed, floor, true, bed.Top, foot, Math.Clamp((u - 0.15f) / 0.75f, 0, 1), leaving, out bool sits);
                p.MoveTo(o.X, o.Y, bed.Yaw);
                if (!leaving && t < 1 && sits) Once(p, t, 0, ref lay, 0, () => p.SetPose(PoseKind.Sit, 0.5f));
                Once(p, t, 1, ref lay, 1, () => p.SetPose(PoseKind.Sleep, 0.5f));
                Once(p, t, until, ref lay, 2, () => p.SetPose(PoseKind.Sit, 0.5f));
                if (leaving && !sits) Once(p, t, 0, ref lay, 3, () => p.SetPose(PoseKind.Idle, 0.35f));
            },
        };
    }

    static MotionScript Go(string name, float seconds, float from, float to, Func<float, float> z, Func<float, float>? yaw = null, Func<float, float, float>? ground = null) => new()
    {
        Name = name, Seconds = seconds, From = from, To = to, Ground = ground,
        Drive = (p, t) => p.MoveTo(0, z(t), yaw?.Invoke(t) ?? 0),
    };

    static MotionScript Gesture(string name, Clip clip, PoseKind kind = PoseKind.Idle, float? seat = null)
    {
        int done = 0;
        return new MotionScript
        {
            Name = name, Seconds = clip.Seconds + 1, From = 0.4f, To = clip.Seconds + 0.6f, Seat = seat,
            Drive = (p, t) =>
            {
                if (t <= 0) { done = 0; p.Posing.LegsUp = 0; p.SetPose(kind, 0); p.Anim.Acts.Play(null); if (kind == PoseKind.Talk) p.Anim.Talking = false; }
                p.MoveTo(0, 0, 0);
                Once(p, t, 0.4f, ref done, 0, () => p.Anim.Gesture(clip));
            },
        };
    }

    /// <summary>
    /// Someone at an act (<c>Acts</c> in the core): in the pose the game has them in for it, at a top of the usual height.
    /// <paramref name="move"/>: only that one of its moves, with no asides.
    /// </summary>
    public static MotionScript At(Hearth.Core.Sim.Act act, string? move = null, float seconds = 7, string? shot = null)
    {
        var (kind, seat, top) = Stage(act.Id);
        if (move is not null) act = act with { Opening = null, Asides = [], Moves = [Array.Find(act.Moves, m => m.Clip == move) ?? act.Moves[0]] };
        var gestured = new HashSet<Puppet>();
        return new MotionScript
        {
            Name = move is null ? act.Id : "do " + move, Seconds = seconds, From = move is null ? 0.6f : 1.4f, To = seconds - 0.1f, Seat = seat, Top = top,
            Drive = (p, t) =>
            {
                if (t <= 0) { gestured.Remove(p); p.Posing.LegsUp = 0; p.Posing.Top = top ?? 0.9f; p.SetPose(kind, 0); p.Anim.Acts.Play(null); }
                p.MoveTo(0, 0, 0);
                if (t >= 0.3f) p.Anim.Acts.Play(act); // (once each: the same act again is nothing)
                if (shot is not null && t >= 1.5f && gestured.Add(p)) p.Anim.Gesture(ActClips.For(shot), 1);
            },
        };
    }

    /// <summary>The top's height worked at, where there is one (metres).</summary>
    public float? Top;

    /// <summary>The pose, seat and top the game has an act at.</summary>
    public static (PoseKind Kind, float? Seat, float? Top) Stage(string act) => act switch
    {
        "cook" or "cook with care" or "cook angrily" or "grill" or "grill, open" or "fold clothes" or "load clothes" or "wash hands" or "brush teeth" or "shift" or "bake" or "market" or "bakery" or "dye-works" or "orchard-rows" or "kiln-market" or "ellison-stall" or "press" or "clinic" or "harbor" => (PoseKind.Work, null, 0.91f),
        "ferry" => (PoseKind.Idle, null, 1.25f),
        "take prints" => (PoseKind.Idle, null, 0.90f),
        "review board" => (PoseKind.Idle, null, 1.45f),
        "interview" or "answer questions" => (PoseKind.Sit, 0.46f, 0.76f),
        "make bed" => (PoseKind.Work, null, 0.53f),
        "planting" => (PoseKind.Idle, null, 0),
        "telephone" => (PoseKind.Idle, null, 0.77f),
        "planting, kneeling" => (PoseKind.Idle, null, 0.24f),
        "picnic, seated" => (PoseKind.Idle, null, null),
        "chess" => (PoseKind.Idle, null, 0.73f),
        "eat" or "type" or "computer" or "write" or "study" => (PoseKind.Sit, 0.46f, 0.75f),
        "toilet" or "toilet, undone" or "sit" or "lounge" or "cuddle" or "brood" or "cry" or "watch television" => (PoseKind.Sit, 0.46f, null),
        "row" or "arms folded" or "sorry" or "close" or "quiet word" => (PoseKind.Talk, null, null),
        _ => (act.EndsWith(", seated") ? PoseKind.Sit : PoseKind.Idle, act.EndsWith(", seated") ? 0.46f : null, null),
    };

    /// <summary>
    /// A script by name: one of <see cref="All"/>; "act ID" an act of the core's table as it plays; "do CLIP" one move of the
    /// act that has it; "shot CLIP" one gesture (standing; "shot CLIP, seated").
    /// </summary>
    public static MotionScript Find(string name)
    {
        if (All().Find(s => s.Name == name) is { } script || (script = Washroom(name)) is not null) return script;
        if (name.StartsWith("act ")) return At(Everyone().Find(a => a.Id == name[4..]) ?? throw new ArgumentException($"no act {name[4..]}"), seconds: 14);
        // ("do fork and plate+fork bite": a gesture over one.)
        if (name.StartsWith("do ") && name.IndexOf('+') is > 0 and var plus)
        {
            string loop = name[3..plus], over = name[(plus + 1)..];
            return At(Everyone().Find(a => Array.Exists(a.Moves, m => m.Clip == loop)) ?? throw new ArgumentException($"no act with {loop}"), loop, 1.8f + ActClips.For(over).Seconds, over);
        }
        // ("do pull ups, new": as someone unfit does it.)
        if (name.StartsWith("do ") && name.EndsWith(", new"))
        {
            var made = Find(name[..^5]); var drive = made.Drive;
            return new MotionScript { Name = name, Seconds = made.Seconds, From = made.From, To = made.To, Drive = (p, t) => { p.Anim.Acts.Fit = 0.1f; drive(p, t); } };
        }
        if (name.StartsWith("do ")) return At(Everyone().Find(a => Array.Exists(a.Moves, m => m.Clip == name[3..])) ?? throw new ArgumentException($"no act with {name[3..]}"), name[3..], 1.8f + MathF.Max(3.2f, ActClips.For(name[3..]).Seconds));
        // ("little toddle": how a small child moves; walking at their pace where it is a way of getting about.)
        if (name.StartsWith("little "))
        {
            var what = Enum.Parse<Doing>(name[7..], true); float pace = what == Doing.Toddle ? 0.55f : what == Doing.Crawl ? 0.35f : 0;
            return new MotionScript
            {
                Name = name, Seconds = 4.4f, From = pace > 0 ? 1.6f : 0.5f, To = 4.2f, Seat = null,
                Drive = (p, t) =>
                {
                    if (t <= 0) { p.Little = new Little(); p.SetPose(PoseKind.Idle, 0); }
                    p.SeatHeight = Little.FloorSeat;
                    if (t >= 0.5f || pace > 0) p.Little!.Do(what);
                    if (p.Kind is not PoseKind.Walk || p.Little!.Under == PoseKind.Sit) p.SetPose(p.Little!.Under, what == Doing.Tumble ? 0.22f : 0.4f);
                    p.MoveTo(0, pace * t, 0);
                },
            };
        }
        if (!name.StartsWith("shot ")) throw new ArgumentException($"no motion {name}");
        bool seated = name.EndsWith(", seated");
        return Gesture(name, ActClips.For(name[5..^(seated ? 8 : 0)]), seated ? PoseKind.Sit : PoseKind.Talk, seated ? 0.46f : null);
    }

    /// <summary>Every act of the core's table: at something, in a talk, with nothing on.</summary>
    public static List<Hearth.Core.Sim.Act> Everyone() => [.. Hearth.Core.Sim.Acts.All, .. Hearth.Core.Sim.Acts.ToneActs, .. Hearth.Core.Sim.Acts.Idles];

    /// <summary>Every script, made fresh.</summary>
    public static List<MotionScript> All()
    {
        const float tread = 0.29f, rise = 0.17f;
        static float Ramp(float t, float from, float speed) => MathF.Max(0, t - from) * speed;
        var list = new List<MotionScript>
        {
            Go("walk", 4, 2, 3.1f, t => 1.35f * t),
            Go("run", 3.5f, 2, 2.75f, t => 3.4f * t),
            Go("start-stop", 4.2f, 0.4f, 3.6f, t => t < 0.5f ? 0 : t < 2.2f ? Ramp(t, 0.5f, 1.4f) : 1.4f * 1.7f),
            Go("run-stop", 3.4f, 1.3f, 3.2f, t => t < 1.6f ? 3.4f * t : 3.4f * 1.6f),
            Go("turn", 3.4f, 0.4f, 3.2f, _ => 0, t => t < 0.5f ? 0 : t < 1.9f ? MathF.PI : -MathF.PI / 2),
            Go("stairs", 5, 1.2f, 3.6f, t => 0.7f * t, null, (_, z) => MathF.Max(0, MathF.Min(8, MathF.Floor((z - 0.6f) / tread) + 1)) * rise),
            Go("uneven", 3, 0.3f, 2.6f, _ => 0, null, (x, z) => x * 0.22f + 0.04f),
        };
        // Down onto a seat and up again, moving as the sim moves someone onto it.
        int sat = 0;
        list.Add(new MotionScript
        {
            Name = "sit", Seconds = 5.6f, From = 0.4f, To = 5.2f, Seat = 0.46f,
            Drive = (p, t) =>
            {
                if (t <= 0) { sat = 0; p.Posing.LegsUp = 0; p.SetPose(PoseKind.Idle, 0); }
                // (The sim's own way onto a seat, 0.9 s in and 0.7 s out, as Placing has it: down while they back onto it, up as they leave.)
                float u = t < 3 ? Mixer<int>.Smooth((t - 0.3f) / 0.9f) : 1 - Mixer<int>.Smooth((t - 3.6f) / 0.7f);
                p.MoveTo(0, 0.35f * (1 - Mixer<int>.Smooth(u / 0.72f)), 0);
                Once(p, t, 0.63f, ref sat, 0, () => p.SetPose(PoseKind.Sit, 0.5f));
                Once(p, t, 3.77f, ref sat, 1, () => p.SetPose(PoseKind.Idle, 0.35f));
            },
        });
        int lay = 0;
        list.Add(new MotionScript
        {
            Name = "lie", Seconds = 6, From = 0.4f, To = 5.6f, Bed = 0.5f,
            Drive = (p, t) =>
            {
                if (t <= 0) { lay = 0; p.SetPose(PoseKind.Idle, 0); }
                p.MoveTo(0, 0, 0);
                Once(p, t, 0.6f, ref lay, 0, () => p.SetPose(PoseKind.Sleep, 0.5f));
                Once(p, t, 4.2f, ref lay, 1, () => p.SetPose(PoseKind.Idle, 0.35f));
            },
        });
        int working = 0;
        list.Add(new MotionScript
        {
            Name = "work", Seconds = 3, From = 0.2f, To = 2.6f,
            Drive = (p, t) =>
            {
                if (t <= 0) { working = 0; p.SetPose(PoseKind.Idle, 0); }
                p.MoveTo(0, 0, 0);
                Once(p, t, 0.4f, ref working, 0, () => p.SetPose(PoseKind.Work, 0.3f));
            },
        });
        list.Add(new MotionScript { Name = "wind", Seconds = 3.5f, From = 1, To = 3.4f, Wind = new Vector3(6, 0, 2), Drive = (p, t) => { if (t <= 0) p.SetPose(PoseKind.Idle, 0); p.MoveTo(0, 0, 0); } });
        list.Add(Gesture("talk", Clips.Open, PoseKind.Talk));
        list.Add(Gesture("wave", Clips.Wave));
        list.Add(Gesture("heart", Clips.Heart));
        list.Add(Gesture("comfort", Clips.Comfort));
        list.Add(Gesture("rub-neck", Clips.RubNeck));
        list.Add(Gesture("watch", Clips.Watch));
        list.Add(Gesture("bite", Clips.Bite));
        list.Add(Gesture("bite-seated", Clips.Bite, PoseKind.Sit, 0.46f));
        list.Add(Gesture("look-away", Clips.LookAway));
        list.Add(Gesture("stretch", Clips.Stretch));
        return list;
    }
}
