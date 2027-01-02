using System;
using Godot;
using Hearth.Anim;
using Station = Hearth.Anim.Station;
using Hearth.Core.Sim;

namespace Hearth.People;

public sealed partial class MotionScript
{
    /// <summary>
    /// A visit as the game has it, on the sim's own times: "bathing" (over the side), "bathing, end" (over the end), both with
    /// ", child" for someone small; "toilet visit". The bath's middle is the world's, its taps to +X (over the end: to -Z).
    /// </summary>
    static MotionScript? Washroom(string name)
    {
        if (name.StartsWith("bathing"))
        {
            bool end = name.Contains("end"), child = name.Contains("child");
            float into = (float)ObjectActions.ENTER_SECONDS["soak"], hold = 8, off = (float)ObjectActions.EXIT_SECONDS["soak"];
            Vector2 along = end ? new(0, -1) : new(1, 0), inward = new(0, -1), rim = end ? new(0, 0.79f) : new(-0.30f, 0.345f), use = end ? new(0, 1.3f) : new(0, 0.89f), seat = along * -BathWay.Sat;
            float facing = MathF.PI, sat = MathF.Atan2(along.X, along.Y);
            return new MotionScript
            {
                Name = name, Seconds = into + hold + off + 0.4f, From = 0.1f, To = into + hold + off,
                Drive = (p, t) =>
                {
                    if (t <= 0) { p.SetPose(PoseKind.Idle, 0); p.Anim.Acts.Play(null); }
                    var m = t < into ? BathWay.At("enter", t, 0) : t < into + hold ? BathWay.At("hold", t - into, into + hold - t) : BathWay.At("exit", MathF.Min(off, t - into - hold), 0);
                    p.Carried = true;
                    p.Anim.Acts.Small = child;
                    p.Anim.Acts.Led = (m.Move, m.Round);
                    p.Anim.Acts.Play(m.Move == "" ? null : Acts.ById("bath"));
                    var at = use.Lerp(rim - inward * BathWay.Outside, m.Up).Lerp(rim + inward * BathWay.Inside, m.In).Lerp(seat, m.Down);
                    float turn = m.Turned * Turn(facing, sat);
                    if (m.Leaving) turn = m.Turned > 0 ? Turn(facing, sat) + Turn(sat, facing + MathF.PI) * (1 - m.Turned) : MathF.PI;
                    p.MoveTo(at.X, at.Y, facing + turn);
                },
            };
        }
        if (name.StartsWith("showering"))
        {
            // ("showering", "showering, singing": from the clothes to the towel, in the shower's own frame, the way out to +Z.)
            var act = Acts.ById(name == "showering" ? "shower" : "shower, singing");
            float into = (float)ObjectActions.ENTER_SECONDS["bathe"], hold = 12, off = (float)ObjectActions.EXIT_SECONDS["bathe"], was = 0;
            string done = ""; (float X, float Z) aside = default;
            return new MotionScript
            {
                Name = name, Seconds = into + hold + off + 0.4f, From = 0.1f, To = into + hold + off, Ground = ShowerWay.Ground,
                Drive = (p, t) =>
                {
                    if (t <= 0) { (done, aside, was) = ("", default, 0); p.SetPose(PoseKind.Idle, 0); p.Anim.Acts.Play(null); }
                    string stage = t < into ? "enter" : t < into + hold ? "hold" : "exit", move = p.Anim.Acts.Move;
                    var m = ShowerWay.At(stage, stage == "enter" ? t : stage == "hold" ? t - into : MathF.Min(off, t - into - hold), stage == "enter" ? hold : MathF.Max(0, into + hold - t), move);
                    aside = stage == "hold" ? ShowerWay.Shift(aside, m, move, t - was) : default; was = t;
                    var (inside, shut) = ShowerWay.Cabin(stage, m); p.Within = inside ? new Cabin(Vector2.Zero, new Vector2(0, 1), ShowerWay.Reach, shut) : null;
                    p.Anim.Acts.Left = MathF.Max(0.5f, into + hold - t - ShowerWay.Out);
                    p.Anim.Acts.Play(m.Washing ? act : null);
                    p.MoveTo(m.X + aside.X, m.Z + aside.Z, m.Yaw);
                    if (m.Gesture != done) { done = m.Gesture; if (done != "") p.Anim.Gesture(ActClips.For(done)); }
                },
            };
        }
        if (name.StartsWith("visit "))
        {
            // (A visit to a machine: 0.8 s in, a hold and 0.6 s out, from where the sim has them stand.)
            var act = Acts.ById(name["visit ".Length..]); var station = Station.Of(act.Id)!.Value;
            float into = (float)ObjectActions.ENTER_SECONDS["exercise"], hold = 9, off = (float)ObjectActions.EXIT_SECONDS["exercise"], was = 0;
            var visits = new System.Collections.Generic.Dictionary<Puppet, MachineVisit>();
            return new MotionScript
            {
                Name = name, Seconds = into + hold + off + 0.4f, From = 0.1f, To = into + hold + off, Ground = (_, z) => station.Up > 0 && MathF.Abs(z) < 0.88f ? station.Up : 0,
                Drive = (p, t) =>
                {
                    if (t <= 0 || !visits.ContainsKey(p)) { was = 0; visits[p] = new MachineVisit(station, 1.1f); p.SetPose(PoseKind.Idle, 0); p.Anim.Acts.Play(null); }
                    var v = visits[p]; string stage = t < into ? "enter" : t < into + hold ? "hold" : "exit";
                    v.Step(MathF.Max(0, t - was), stage, stage == "enter" ? t : stage == "hold" ? t - into : MathF.Min(off, t - into - hold), stage == "enter" ? hold : MathF.Max(0, into + hold - t), true, false, p.Anim.Acts.Move == MachineVisit.GetOn);
                    was = t;
                    p.Carried = v.Carried; p.StepsUp = v.StepsUp;
                    p.Anim.Acts.Led = v.Led(p.Anim.Acts.Move);
                    p.Anim.Acts.Play(v.Acts ? act : null);
                    p.MoveTo(v.At.X, v.At.Y, v.Yaw);
                },
            };
        }
        if (name != "toilet visit") return null;
        {
            float into = (float)ObjectActions.ENTER_SECONDS["toilet"], hold = 4, off = (float)ObjectActions.EXIT_SECONDS["toilet"];
            string done = "";
            return new MotionScript
            {
                Name = name, Seconds = into + hold + off + 0.4f, From = 0.1f, To = into + hold + off,
                Drive = (p, t) =>
                {
                    if (t <= 0) { done = ""; p.SetPose(PoseKind.Idle, 0); p.Anim.Acts.Play(null); }
                    var m = t < into ? ToiletWay.At("enter", t, 0, 0.8f) : t < into + hold ? ToiletWay.At("hold", t - into, into + hold - t, 0.8f) : ToiletWay.At("exit", MathF.Min(off, t - into - hold), 0, 0.8f);
                    float u = Mixer<int>.Smooth(t / into);
                    p.SeatHeight = 0.46f;
                    // (Onto it as Placing has it: turned about and down.)
                    if (t < into) p.MoveTo(0, 0.8f + (ToiletWay.Seat - 0.8f) * Mixer<int>.Smooth(u / 0.72f), MathF.PI * (1 - Mixer<int>.Smooth(u / 0.42f)));
                    else p.MoveTo(0, m.Z, m.Yaw);
                    bool sits = t < into ? u > 0.3f : !m.Stands;
                    if (sits) p.SetPose(PoseKind.Sit, 0.5f); else if (p.Kind == PoseKind.Sit) p.SetPose(PoseKind.Idle, 0.35f);
                    p.Anim.Acts.Play(t >= into && sits ? Acts.ById("toilet, undone") : null);
                    if (m.Gesture != "" && m.Gesture != done) { done = m.Gesture; p.Anim.Gesture(ActClips.For(done)); }
                },
            };
        }
    }

    static float Turn(float from, float to) { float d = (to - from) % MathF.Tau; return d > MathF.PI ? d - MathF.Tau : d < -MathF.PI ? d + MathF.Tau : d; }
}
