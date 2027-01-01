using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Hearth.Core.Sim;
using Act = Hearth.Core.Sim.Action;
static class G
{
    static double E(string n, double d) => Environment.GetEnvironmentVariable(n) is { Length: > 0 } s ? double.Parse(s, CultureInfo.InvariantCulture) : d;
    public static readonly double HW = E("CAR_W", .575), HL = E("CAR_L", 1.275); // the drawn cab, half
    public static Act? Post(Agent a) => a.Channels?.Posture ?? a.Action;
    public static bool Rides(Agent a) => Post(a)?.Type == "ride";
    public static (double X, double Z)[] Box(Agent a) => Box(a, HW, HL);
    public static (double X, double Z)[] Box(Agent a, double hw, double hl)
    {
        double s = Math.Sin(a.Yaw), c = Math.Cos(a.Yaw); var p = new (double, double)[4]; int i = 0;
        foreach (var (u, v) in new[] { (-hw, -hl), (hw, -hl), (hw, hl), (-hw, hl) }) p[i++] = (a.X + u * c + v * s, a.Z - u * s + v * c);
        return p;
    }
    public static bool Off((double X, double Z)[] b) => b.Any(p => p.X < -42 || p.X > 120 || p.Z < -9.5 || p.Z > -3.18);
    public static bool Meet((double X, double Z)[] a, (double X, double Z)[] b)
    {
        foreach (var q in new[] { a, b }) for (int i = 0; i < 2; i++)
        {
            double nx = q[i + 1].X - q[i].X, nz = q[i + 1].Z - q[i].Z;
            double a0 = a.Min(p => p.X * nx + p.Z * nz), a1 = a.Max(p => p.X * nx + p.Z * nz), b0 = b.Min(p => p.X * nx + p.Z * nz), b1 = b.Max(p => p.X * nx + p.Z * nz);
            if (a1 <= b0 || b1 <= a0) return false;
        }
        return true;
    }
    /// <summary>Distance of a point from the drawn car (0 inside); depth how far inside.</summary>
    public static (double Out, double In) Near(Agent car, double x, double z)
    {
        double dx = x - car.X, dz = z - car.Z, s = Math.Sin(car.Yaw), c = Math.Cos(car.Yaw);
        double u = Math.Abs(dx * c - dz * s) - HW, v = Math.Abs(dx * s + dz * c) - HL;
        return (Math.Sqrt(Math.Pow(Math.Max(0, u), 2) + Math.Pow(Math.Max(0, v), 2)), Math.Max(0, Math.Min(-u, -v)));
    }
    public static double Now(World w) => w.Clock.Day * 1440 + w.Clock.Minute;
    public static string At(World w) => $"d{w.Clock.Day}-{Time.FormatClock(w.Clock.Minute)}";
    public static string Say(Agent a) { var p = Post(a); return $"{a.Id}({a.X:0.00},{a.Z:0.00},s{a.Story ?? 0}) {p?.Type}/{p?.Next?.Type}/{p?.Label ?? p?.Next?.Label ?? p?.Clip}"; }
}
/// <summary>Everything looked at from outside, after every step.</summary>
class Watcher(World w, string tag, TextWriter o, bool lateness = true)
{
    class Ride { public double T0, X0, Z0, Still, Longest, LX, LZ; public string Aim = "", Role = ""; public bool Off; }
    readonly Dictionary<string, Ride> open = new();
    readonly Dictionary<string, (double X, double Z, bool Ride, double Story, string What)> last = new();
    readonly Dictionary<string, double> started = new(), roadSince = new(), boardSince = new();
    readonly HashSet<string> arrived = new(), missed = new(), hitNow = new(), carNow = new();
    readonly Dictionary<string, double> hitDeep = new();
    public double RideT, OffT, MeetT, HitT, Steps; public int Rides, Most, Offs, Meets, Hits, Jumps, Faults;
    readonly Dictionary<string, (double Start, double Deep, string Text)> hit = new();
    void F(string kind, string text) { Faults++; o.WriteLine($"FAULT\t{tag}\t{kind}\t{G.At(w)}\t{text}"); }
    public void Look(double motion)
    {
        Steps++;
        var now = G.Now(w); var cars = new List<(Agent A, (double X, double Z)[] B)>();
        var ids = w.Agents.Select(a => a.Id).ToHashSet();
        foreach (var gone in open.Keys.Where(k => !ids.Contains(k)).ToList()) { o.WriteLine($"NOTE\t{tag}\tgone-mid-ride\t{G.At(w)}\t{gone}"); open.Remove(gone); }
        foreach (var a in w.Agents)
        {
            var p = G.Post(a); bool r = p?.Type == "ride";
            if (last.TryGetValue(a.Id, out var was))
            {
                double d = Math.Sqrt(Math.Pow(a.X - was.X, 2) + Math.Pow(a.Z - was.Z, 2));
                double may = r && was.Ride ? 5.4 * motion * 1.05 + .02 : r != was.Ride ? 2.2 : 0;
                if (may > 0 && d > may) { Jumps++; F(r && was.Ride ? "jump-in-ride" : r ? "jump-board" : "jump-out", $"{d:0.00} m from {was.X:0.00},{was.Z:0.00} ({was.What}) to {G.Say(a)}"); }
            }
            last[a.Id] = (a.X, a.Z, r, a.Story ?? 0, $"{p?.Type}/{p?.Next?.Type}");
            if (r)
            {
                if (!open.TryGetValue(a.Id, out var ride)) { open[a.Id] = ride = new Ride { T0 = now, X0 = a.X, Z0 = a.Z, Aim = p!.Aim?.Place ?? "", Role = a.Role, LX = a.X, LZ = a.Z }; Rides++; if ((a.Story ?? 0) != 0) F("story", G.Say(a)); }
                if (Math.Abs(a.X - ride.LX) + Math.Abs(a.Z - ride.LZ) < 1e-4) { ride.Still += motion; ride.Longest = Math.Max(ride.Longest, ride.Still); } else ride.Still = 0;
                (ride.LX, ride.LZ) = (a.X, a.Z);
                RideT += motion; var b = G.Box(a); cars.Add((a, b));
                if (G.Off(b)) { OffT += motion; if (!ride.Off) { ride.Off = true; Offs++; if (Offs < 4) F("off-road", G.Say(a)); } }
                if (now - ride.T0 > 90 && now - ride.T0 < 90 + motion * 1.5 + .01) F("ride-over-90-min", G.Say(a));
            }
            else if (open.Remove(a.Id, out var ride))
            {
                o.WriteLine($"RIDE\t{tag}\t{G.At(w)}\t{a.Id}\t{ride.Role}\t{ride.Aim}\t{now - ride.T0:0.00}\t{ride.X0:0.0},{ride.Z0:0.0}\t{a.X:0.0},{a.Z:0.0}\t{ride.Longest:0.0}\t{p?.Type}/{p?.Next?.Type}/{p?.Next?.By}");
                if ((a.Story ?? 0) == 0 && a.Z > -9.4 && a.Z < -3.28) F("out-in-the-road", G.Say(a));
            }
            // somebody who stays on the carriageway
            if (!r && (a.Story ?? 0) == 0 && a.Z > -9.4 && a.Z < -3.3 && a.X > -42 && a.X < 120) { if (roadSince.TryAdd(a.Id, now)) { } else if (now - roadSince[a.Id] > 45) { o.WriteLine($"NOTE\t{tag}\ton-road-45-min\t{G.At(w)}\t{G.Say(a)}"); roadSince[a.Id] = now + 1e9; } } else roadSince.Remove(a.Id);
            if (p?.Type == "go" && p.Next?.Type == "board") { if (!boardSince.TryAdd(a.Id, now) && now - boardSince[a.Id] > 40) { F("on-the-way-to-a-car-40-min", G.Say(a)); boardSince[a.Id] = now + 1e9; } } else boardSince.Remove(a.Id);
            if (lateness && Commute.Schedule(w, a) is { } job && Town.WorkDay(job.Site.CareerId, w.Clock.Day) && a.Life?.OffDay != w.Clock.Day)
            {
                var key = $"{a.Id}{w.Clock.Day}";
                if (Commute.WorkTrip(p)) started.TryAdd(key, now);
                if (w.Clock.Minute > job.Start - 150 && w.Clock.Minute < job.End && Commute.AtWorkplace(a, job.Site) && arrived.Add(key))
                    o.WriteLine($"CAME\t{tag}\t{w.Clock.Day}\t{a.Id}\t{a.Role}\t{w.Clock.Minute - job.Start:0.00}\t{(started.TryGetValue(key, out var t) ? now - t : -1):0.0}\t{a.Commute?.By}");
                if (w.Clock.Minute >= job.End && !arrived.Contains(key) && missed.Add(key)) o.WriteLine($"MISSED\t{tag}\t{w.Clock.Day}\t{a.Id}\t{a.Role}\t{a.Commute?.Status}");
            }
        }
        Most = Math.Max(Most, cars.Count);
        var meeting = new HashSet<string>();
        for (int i = 0; i < cars.Count; i++) for (int k = i + 1; k < cars.Count; k++)
            if (Math.Abs(cars[i].A.X - cars[k].A.X) < 3 && G.Meet(cars[i].B, cars[k].B))
            {
                MeetT += motion; var key = cars[i].A.Id + "+" + cars[k].A.Id; meeting.Add(key);
                if (carNow.Add(key)) { Meets++; if (Meets < 6) F("cars-meet", $"{G.Say(cars[i].A)} yaw {cars[i].A.Yaw:0.00} | {G.Say(cars[k].A)} yaw {cars[k].A.Yaw:0.00}"); }
            }
        carNow.IntersectWith(meeting);
        var hitting = new HashSet<string>();
        foreach (var (c, _) in cars) foreach (var a in w.Agents)
        {
            if (a == c || G.Rides(a) || (a.Story ?? 0) != 0 || Math.Abs(a.X - c.X) > 3) continue;
            var (d, deep) = G.Near(c, a.X, a.Z); if (d >= .16) continue; // a body is some 0.2 round
            var key = c.Id + ">" + a.Id; hitting.Add(key); HitT += motion; var into = d > 0 ? .2 - d : .2 + deep;
            if (!hit.TryGetValue(key, out var h) || into > h.Deep) hit[key] = (hit.TryGetValue(key, out h) ? h.Start : now, into, $"car {G.Say(c)} still {open[c.Id].Still:0.0} | {G.Say(a)} {(deep > 0 ? "INSIDE" : "touch")}");
        }
        foreach (var key in hit.Keys.Where(k => !hitting.Contains(k)).ToList()) { var h = hit[key]; hit.Remove(key); Hits++; o.WriteLine($"HIT\t{tag}\t{G.At(w)}\t{h.Deep:0.00}\t{now - h.Start:0.00}\t{h.Text}"); }
    }
    public void Sum()
    {
        foreach (var (id, r) in open) o.WriteLine($"NOTE\t{tag}\topen-at-end\t{G.At(w)}\t{id} since {G.Now(w) - r.T0:0.0} min");
        o.WriteLine($"SUM\t{tag}\trides {Rides}\tmost {Most}\trideT {RideT:0}\toffT {OffT:0.0}\toffs {Offs}\tmeetT {MeetT:0.0}\tmeets {Meets}\thitT {HitT:0.0}\thits {Hits}\tjumps {Jumps}\tfaults {Faults}\tstranded {Stranded.Recoveries(w)}");
    }
}
