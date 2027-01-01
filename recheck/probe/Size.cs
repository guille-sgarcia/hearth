#if ROAD
using Hearth.Core.Sim;
/// <summary>The road's own ways driven by a car as large as the drawn one: over the kerb, and how near to one that stands or comes the other way.</summary>
static class Size
{
    static (double X, double Z)[] Box(CarPose p, double w, double l) => new[] { (-w, -l), (w, -l), (w, l), (-w, l) }.Select(q => (p.X + q.Item1 * p.Hz + q.Item2 * p.Hx, p.Z - q.Item1 * p.Hx + q.Item2 * p.Hz)).ToArray();
    public static void Run(TextWriter o)
    {
        foreach (var (name, w, l) in new[] { ("the road's car", Road.HALF_WIDTH, Road.HALF_LENGTH), ("new cab without mirrors", .62, 1.416), ("new cab with mirrors", .752, 1.416) })
        {
            double over = -9; string where = ""; double side = -9; int ways = 0;
            for (double a = -38; a <= 116; a += 3.7) for (double b = -38; b <= 116; b += 3.1) foreach (var n0 in new[] { true, false }) foreach (var n1 in new[] { true, false })
            {
                var r = new Road.Route(Road.PickUpX(a), n0, Road.SetDownX(Road.PickUpX(a), b, n1), n1); if (!r.Fits) continue; ways++;
                for (double s = 0; s <= r.Length; s += .05)
                {
                    var p = r.At(s); foreach (var c in Box(p, w, l)) { var e = Math.Max(Math.Max(c.Z - Road.NORTH_KERB, Road.SOUTH_KERB - c.Z), Math.Max(Road.WEST - c.X, c.X - Road.EAST)); if (e > over) { over = e; where = $"from {a:0.0}{(n0 ? "N" : "S")} to {b:0.0}{(n1 ? "N" : "S")} at {s:0.0} of {r.Length:0.0} ({p.X:0.0},{p.Z:0.00})"; } }
                }
            }
            o.WriteLine($"SIZE\t{name}\thalf {w}x{l}\t{ways} ways\tover the kerb at most {over * 100:0.0} cm\t{where}");
            o.WriteLine($"SIZE\t{name}\tpasses a standing car with {(Math.Abs(Road.StandZ(true) - Road.DriveZ(true)) - 2 * w) * 100:0.0} cm between, a coming one with {(Road.DriveZ(true) - Road.DriveZ(false) - 2 * w) * 100:0.0} cm");
            // The nearest two cars that the rules allow: one turns out (TURN_GAP), or drives (CAR_GAP), the other stands or drives.
            foreach (var (rule, gap) in new[] { ("turning out by one that stands", .3), ("driving", .8) })
            {
                double deep = 0; string at = ""; int allowed = 0, bad = 0;
                for (double dx = -8; dx <= 8; dx += .1) foreach (var (fn, tn, tx, on) in new[] { (true, true, -30.0, false), (true, false, 40.0, true), (false, false, 40.0, true), (true, true, 40.0, true), (false, true, -30.0, false) })
                {
                    var r = new Road.Route(20, fn, tx + 20, tn); if (!r.Fits) continue; var stop = new CarPose(20 + dx, Road.StandZ(on), on ? 1 : -1, 0);
                    for (double s = 0; s < Math.Min(r.Length, 14); s += .05)
                    {
                        if (gap < .5 && !r.TurnsOut(s)) break; var p = r.At(s); if (Road.TooNear(p, stop, gap, .14)) continue; allowed++; var d = Deep(Box(p, w, l), Box(stop, w, l)); if (d > 0) bad++; if (d > deep) { deep = d; at = $"{dx:0.0} m along, at {s:0.0}"; }
                    }
                }
                o.WriteLine($"SIZE\t{name}\t{rule}: {allowed} places allowed, {bad} in each other, deepest {deep * 100:0.0} cm {at}");
            }
        }
    }
    static double Deep((double X, double Z)[] a, (double X, double Z)[] b)
    {
        var least = 1e9;
        foreach (var q in new[] { a, b }) for (int i = 0; i < 2; i++)
        {
            double nx = q[i + 1].X - q[i].X, nz = q[i + 1].Z - q[i].Z, n = Math.Sqrt(nx * nx + nz * nz); nx /= n; nz /= n;
            double P((double X, double Z) p) => p.X * nx + p.Z * nz; var d = Math.Min(a.Max(P) - b.Min(P), b.Max(P) - a.Min(P)); if (d <= 0) return 0; least = Math.Min(least, d);
        }
        return least;
    }
}
#endif
