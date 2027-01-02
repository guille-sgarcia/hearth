// The motion meter. Bodies and clothes in motion, skinned, measured and drawn on the CPU.
//   dotnet run -c Release -- meter [--looks=a,b] [--motions=walk,sit] [--every=4] [--csv=FILE]
//   dotnet run -c Release -- sheet --out=FILE.png [--looks=...] [--motions=...] [--cols=10] [--yaw=0.6] [--zoom=1] [--focus=Y] [--fps=60]
//   dotnet run -c Release -- holes [--looks=skirt,dress] [--motions=...] [--every=3] [--list=8]
//   dotnet run -c Release -- list
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim.Look;
using Hearth.MotionTool;
using Hearth.People;
using Hearth.People.LookData;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var opt = args.Skip(1).Select(a => a.TrimStart('-').Split('=', 2)).ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : "1");
string Get(string k, string d) => opt.TryGetValue(k, out var v) ? v : d;
float Val(string k, float d) => opt.TryGetValue(k, out var v) ? float.Parse(v, CultureInfo.InvariantCulture) : d;

string root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "public/models/human.bin"))) root = Path.GetDirectoryName(root) ?? throw new Exception("no public/models/human.bin above " + AppContext.BaseDirectory);
HumanAsset.Load(Path.Combine(root, "public/models/human.bin")); Sculpt.Path = Path.Combine(root, "game/people/heads.bin");

var all = Wardrobes.All();
var looks = Get("looks", "all") is "all" ? all : Get("looks", "").Split(',').Select(n => all.First(l => l.Name == n)).ToList();
var names = Get("motions", "all");
List<MotionScript> Scripts() => names == "all" ? MotionScript.All() : names.Split(names.Contains(';') ? ';' : ',').Select(MotionScript.Find).ToList();

switch (args.FirstOrDefault())
{
    case "list":
        Console.WriteLine("looks: " + string.Join(", ", all.Select(l => l.Name)));
        Console.WriteLine("motions: " + string.Join(", ", MotionScript.All().Select(m => m.Name)));
        Console.WriteLine("acts (--motions=\"act ID;act ID\"): " + string.Join("; ", MotionScript.Everyone().Select(a => a.Id)));
        Console.WriteLine("clips (--motions=\"do CLIP;shot CLIP\"): " + string.Join("; ", ActClips.All.Values.Select(c => (c.Loop ? "do " : "shot ") + c.Name)));
        break;
    case "meter":
    {
        var csv = new StringBuilder("look,motion,skin mean cm2,skin worst cm2,skin deep mm,layer mean cm2,layer worst cm2,layer deep mm,stretch p99,squash p01,jitter mm,arm cm2,arm mm,hair %,hair mm,pop mm,pop at,skin where,layer where\n");
        Console.WriteLine($"{"look",-16}{"motion",-12}{"skin cm2",9}{"worst",8}{"deep mm",8} |{"layer",8}{"worst",8}{"deep",6} |{"stretch",8}{"squash",7}{"jitter",7} |{"arm cm2",8}{"mm",5} |{"hair %",7}{"mm",5} |{"pop mm",7}");
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var script in Scripts())
            {
                var m = new Mannequin(parts);
                var r = new Meter(m).WithHair().Measure(script, (int)Val("every", 4));
                Console.WriteLine($"{name,-16}{script.Name,-12}{r.PokeMean,9:0.0}{r.PokeMost,8:0.0}{r.PokeDeep,8:0.0} |{r.LayerMean,8:0.0}{r.LayerMost,8:0.0}{r.LayerDeep,6:0.0} |{r.Stretch,8:0.00}{r.Squash,7:0.00}{r.Jitter,7:0.00} |{r.ArmMost,8:0.0}{r.ArmDeep,5:0} |{r.HairMost,7:0.0}{r.HairDeep,5:0} |{r.Pop,7:0.0}@{r.PopAt:0.00}  {r.DeepAt} {r.LayerAt} arm: {r.ArmWhere}");
                csv.AppendLine($"{name},{script.Name},{r.PokeMean:0.0},{r.PokeMost:0.0},{r.PokeDeep:0.0},{r.LayerMean:0.0},{r.LayerMost:0.0},{r.LayerDeep:0.0},{r.Stretch:0.000},{r.Squash:0.000},{r.Jitter:0.000},{r.ArmMost:0.0},{r.ArmDeep:0.0},{r.HairMost:0.0},{r.HairDeep:0.0},{r.Pop:0.0},{r.PopAt:0.00},{r.DeepAt.Replace(',', ' ')},{r.LayerAt.Replace(',', ' ')}");
            }
        }
        if (opt.TryGetValue("csv", out var file)) File.WriteAllText(file, csv.ToString());
        break;
    }
    case "tips":
    {
        // Where the working ends of things in the fist go: over the top's middle line, or from the lips (mm: across to their left, up, ahead).
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var (move, tool, lips) in new[] { ("stir", "spoon", false), ("chop", "knife", false), ("write", "pen", false), ("fork and plate", "fork", false), ("brush teeth", "toothbrush", true) })
            {
                var (low, high) = Contact.Reach(parts, MotionScript.Find("do " + move), tool, lips);
                Console.WriteLine($"{name,-12} {move,-26} {tool,-10} across {low.X * 1000,4:0}..{high.X * 1000,4:0}  up {low.Y * 1000,4:0}..{high.Y * 1000,4:0}  ahead {low.Z * 1000,4:0}..{high.Z * 1000,4:0}");
            }
            foreach (var (move, tool, length) in new[] { ("stir+taste", "spoon", 2.6f), ("fork and plate+fork bite", "fork", 2.1f), ("pick at plate+fork bite", "fork", 2.1f), ("sip and stand+sip", "cup", 2.4f) })
            {
                float mid = 1.5f + length * 0.46f;
                var (low, high) = Contact.Reach(parts, MotionScript.Find("do " + move), tool, true, mid - 0.05f, mid + 0.05f);
                Console.WriteLine($"{name,-12} {move,-26} {tool,-10} across {low.X * 1000,4:0}..{high.X * 1000,4:0}  up {low.Y * 1000,4:0}..{high.Y * 1000,4:0}  ahead {low.Z * 1000,4:0}..{high.Z * 1000,4:0}");
            }
        }
        break;
    }
    case "marks":
        foreach (var (name, look) in looks) { var p = FigureParts.Of(look).Posing; var m = FigureParts.Of(look).Person.Plan.Marks; Console.WriteLine($"{name,-12} scale {m.Scale:0.000} chest {m.ChestFront:0.000} belly {m.BellyFront:0.000} shoulder {m.ShoulderY:0.000} waist {m.WaistY:0.000}"); }
        break;
    case "contact":
    {
        // ("do pull ups, new": how a beginner does it; only the hands.)
        if (names.Contains(", new"))
        {
            foreach (var (name, look) in looks) { var parts = FigureParts.Of(look).Dress(); foreach (var script in Scripts()) { var (far, where) = Contact.Worst(parts, script); Console.WriteLine($"{name,-12} {script.Name,-24} worst {far * 1000,4:0} {where}"); } }
            break;
        }
        // The hands against what they work with (mm): the mean in the bare pose people were in before acts, the mean and the worst now, and the feet's slide.
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var act in MotionScript.Everyone()) foreach (var move in act.Moves)
            {
                if (names != "all" && !names.Split(';').Contains(move.Clip)) continue;
                var script = MotionScript.At(act, move.Clip, 5);
                Contact.Trace = names == "sweep";
                var (worst, where) = Contact.Worst(parts, script);
                Console.WriteLine($"{name,-12} {act.Id,-18} {move.Clip,-16} bare {Contact.Mean(parts, act, move.Clip, false) * 1000,4:0}  now {Contact.Mean(parts, act, move.Clip, true) * 1000,4:0}  worst {worst * 1000,4:0} {where,-20} feet {Contact.Slid(parts, script) * 1000,4:0}");
            }
        }
        break;
    }
    case "stops":
        // Each hand at each stop of a loop, at the moment it is due there (mm).
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var move in names.Split(';'))
                Console.WriteLine($"{name,-12} {move,-20} " + string.Join("  ", Contact.Stops(parts, MotionScript.Find("do " + move), move).Select(s => $"{(s.Side > 0 ? "L" : "R")}{s.T:0.00}:{s.Off * 1000:0}")));
        }
        break;
    case "holes":
    {
        // Leg seen through a skirt or a dress, from eight sides: the worst side of each frame.
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var script in Scripts())
            {
                // (--after=1.3: that long into a walk first, so that the cloth comes to it swinging.)
                if (Val("after", 0) is > 0 and var lead) { var w = new Mannequin(parts); var walk = MotionScript.All().First(x => x.Name == "run"); for (int f = 0; f < lead * 60; f++) w.Step(walk, f / 60f, 1 / 60f); }
                var r = new Holes(new Mannequin(parts)) { Closed = opt.ContainsKey("closed") }.Look(script, (int)Val("every", 3));
                Console.WriteLine($"{name,-12} {script.Name,-11} holes mean {r.Mean,5:0.00} worst {r.Most,5:0.0} cm² at {r.At,-7} seen in {r.Frames,3:0}% of frames");
                if (opt.ContainsKey("list")) foreach (var (t, yaw, area, where) in r.Seen.OrderByDescending(k => k.Area).Take((int)Val("list", 8))) Console.WriteLine($"      t={t:0.00} yaw={yaw:0.0} {area:0.0} cm² {where}");
            }
        }
        break;
    }
    case "sunk":
    {
        foreach (var (name, look) in looks) foreach (var script in Scripts())
            Console.WriteLine($"{name,-12} {script.Name,-11} {100 * Sunk.Share(new Mannequin(look), script),4:0}% of the hair on the chest and back is in the clothes");
        break;
    }
    case "bared":
    {
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var script in Scripts()) Console.WriteLine($"{name,-12} {script.Name,-11} thigh bared {Bared.Of(new Mannequin(parts), script, Val("at", 2.6f)),5:0} cm²");
        }
        break;
    }
    case "skirt":
    {
        // How the cloth is cut round the leg it is over: each point's distance off the capsules, by row and column (mm).
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            var c = parts.Outfit.Swings.OfType<SkirtCloth>().First();
            Console.WriteLine($"{name}: {c.Rows} rows");
            for (int r = 0; r < c.Rows; r++) Console.WriteLine("  " + string.Join(" ", Enumerable.Range(0, SkirtCloth.Columns).Select(k => { var t = c.Solver.Target[r * SkirtCloth.Columns + k]; float d = 9; foreach (var b in c.Solver.Body) d = MathF.Min(d, b.Distance(t, out _, out _)); return $"{d * 1000,4:0}"; })) + $"   y {c.Solver.Target[r * SkirtCloth.Columns].Y:0.00}");
        }
        break;
    }
    case "aim":
    {
        // The arm turns (a clip's keys, over the standing pose) that put a hand somewhere: --side=1|-1 --at=neck|heart.
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            var p = parts.Posing; var mk = parts.Person.Plan.Marks;
            int side = (int)Val("side", -1);
            int arm = side > 0 ? Bone.ArmL : Bone.ArmR;
            p.Neutral();
            var was = Enumerable.Range(0, 3).Select(i => p.R[arm + i].Q).ToArray();
            if (opt.GetValueOrDefault("at", "neck") == "neck")
                p.PlaceArm(side, new Vector3(mk.NeckRadius + 0.075f, mk.ShoulderY + 0.075f, mk.NeckBase.Z + 0.06f), new Vector3(0.9f, -0.5f, 0.9f), new Vector3(-0.35f, 0.35f, -0.85f), new Vector3(-0.8f, -0.3f, -0.2f));
            else
                p.PlaceArm(side, new Vector3(0.075f, mk.ShoulderY - 0.17f, mk.ChestFront + 0.03f), new Vector3(1, -0.8f, 0.1f), new Vector3(-0.85f, 0.42f, 0.02f), new Vector3(0, 0, -1));
            for (int i = 0; i < 3; i++)
            {
                var e = new Basis(p.R[arm + i].Q * was[i].Inverse()).GetEuler(EulerOrder.Yxz);
                Console.WriteLine($"{name} {Bone.Names[arm + i]} RX {e.X:0.00} RY {e.Y:0.00} RZ {e.Z:0.00}");
            }
        }
        break;
    }
    case "joints":
    {
        // Linear skinning pulls the skin round a bent or twisted joint in toward it: how much is left of its
        // distance from the joint (the tenth of the points that lose most), at the worst moment of a motion.
        int[] joints = [Bone.ForeL, Bone.ForeR, Bone.HandL, Bone.HandR, Bone.ArmL, Bone.ArmR, Bone.LegL, Bone.LegR, Bone.ShinL, Bone.ShinR, Bone.FootL, Bone.FootR, Bone.Neck, Bone.Head];
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            var worst = new Dictionary<int, (float Left, string When)>();
            foreach (var script in Scripts())
            {
                var m = new Mannequin(parts);
                var body = m.Meshes.First(x => x.IsBody);
                for (int f = 0; f < script.Seconds * 60; f++)
                {
                    m.Step(script, f / 60f, 1 / 60f);
                    if (f % 6 != 0) continue;
                    m.Skin();
                    var g = m.Puppet.Posing.Frames(); var world = m.Puppet.Skeleton;
                    foreach (int j in joints)
                    {
                        Vector3 rest = parts.Person.Plan.Joints[j], now = world * g[j].Origin;
                        var left = new List<float>();
                        for (int v = 0; v < body.Rest.Length; v++)
                        {
                            float d = body.Rest[v].DistanceTo(rest);
                            if (d > 0.055f || d < 0.015f) continue;
                            left.Add(body.At[v].DistanceTo(now) / (d * parts.Person.Plan.Marks.Scale));
                        }
                        if (left.Count < 10) continue;
                        left.Sort();
                        float mean = left.Take(Math.Max(1, left.Count / 10)).Average();
                        if (!worst.TryGetValue(j, out var w) || mean < w.Left) worst[j] = (mean, $"{script.Name} t={f / 60f:0.0}");
                    }
                }
            }
            foreach (var (j, w) in worst.OrderBy(k => k.Value.Left)) Console.WriteLine($"{name,-13} {Bone.Names[j],-6} keeps {w.Left * 100,4:0}% at {w.When}");
        }
        break;
    }
    case "shell":
    {
        // How far the legs' and hips' skin stands out of the capsules the cloth is kept off (at rest).
        foreach (var (name, look) in looks)
        {
            var person = FigureParts.Of(look).Person;
            var shell = BodyShell.ForSkirt(person); var caps = new Hearth.Anim.Capsule[shell.Count];
            var g = person.Plan.Joints.Select(q => new Transform3D(Basis.Identity, q)).ToArray();
            shell.Pose(caps, g, 1);
            var P = person.Human.Positions;
            foreach (int bone in new[] { Bone.Hips, Bone.LegL, Bone.ShinL })
            {
                var outs = new List<(float D, Vector3 P)>();
                for (int v = 0; v < person.Human.Asset.Welded; v++)
                {
                    if (person.Major[v] != bone) continue;
                    var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
                    float d = 1;
                    foreach (var c in caps)
                    {
                        var ab = c.B - c.A; var ap = BodyShell.Num(p) - c.A;
                        float t = Math.Clamp(System.Numerics.Vector3.Dot(ap, ab) / ab.LengthSquared(), 0, 1);
                        d = Math.Min(d, (ap - ab * t).Length() - (c.Ra + (c.Rb - c.Ra) * t));
                    }
                    outs.Add((d, p));
                }
                outs.Sort((a, b) => a.D.CompareTo(b.D));
                Console.WriteLine($"{name,-12} {Bone.Names[bone],-6} median {outs[outs.Count / 2].D * 1000,5:0} p90 {outs[(int)(outs.Count * 0.9)].D * 1000,4:0} most {outs[^1].D * 1000,4:0} mm at {outs[^1].P}");
            }
        }
        break;
    }
    case "cost":
    {
        // What one person costs a frame on this thread: the body (pose, arms, feet) and what swings on it; and what it allocates.
        int fps = (int)Val("fps", 60);
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var script in Scripts())
            {
                double body = 0, swing = 0, most = 0; long bytes = 0; int n = 0, clean = 0; double first = 0;
                for (int round = 0; round < 4; round++)
                {
                    var m = new Mannequin(parts);
                    for (int f = 0; f < script.Seconds * fps; f++)
                    {
                        long a0 = GC.GetAllocatedBytesForCurrentThread() - m.Scripted;
                        long t0 = Cpu.Now;
                        m.StepBody(script, f / (float)fps, 1f / fps);
                        long t1 = Cpu.Now;
                        m.StepSwing(script, 1f / fps);
                        long t2 = Cpu.Now;
                        double s = (t2 - t1) / 1e6;
                        if (f == 0) { first = s; continue; }
                        if (round == 0) continue;
                        body += (t1 - t0) / 1e6; swing += s; most = Math.Max(most, s);
                        long now = GC.GetAllocatedBytesForCurrentThread() - m.Scripted - a0; bytes += now; n++; if (now == 0) clean++;
                    }
                }
                Console.WriteLine($"{name,-13}{script.Name,-11} body {body / n:0.000} ms, cloth and hair {swing / n:0.000} ms (most {most:0.000}, first frame {first:0.00}), {bytes / n} bytes a frame ({clean * 100 / n}% of frames none)");
            }
        }
        break;
    }
    case "feet":
    {
        // Each sole against the ground under it: how deep it goes in, how far off the lower one floats,
        // and how fast a foot that is down slides (its slowest sole point, so a roll does not count).
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var script in Scripts())
            {
                var m = new Mannequin(parts);
                var ground = script.Ground ?? ((_, _) => 0f);
                var sets = parts.Posing.Sets!;
                Vector3[][] was = [[], []];
                double sinkMost = 0, sinkSum = 0, floatSum = 0, slideSum = 0, slideMost = 0; int n = 0, down = 0;
                for (int f = 0; f < script.Seconds * 60; f++)
                {
                    m.Step(script, f / 60f, 1 / 60f);
                    var g = m.Puppet.Posing.Frames(); var world = m.Puppet.Skeleton;
                    double low = 1, sink = 0;
                    for (int k = 0; k < 2; k++)
                    {
                        var set = k == 0 ? sets.SoleL : sets.SoleR;
                        var now = new Vector3[set.Points.Length];
                        double gap = 1;
                        for (int i = 0; i < now.Length; i++)
                        {
                            now[i] = world * (g[set.Bones[i]] * (set.Points[i] - parts.Person.Plan.Joints[set.Bones[i]]));
                            double over = now[i].Y - ground(now[i].X, now[i].Z);
                            // (A point past a tread's edge is over the next one down, or against the riser of the next up.)
                            if (over > -0.09) gap = Math.Min(gap, over);
                        }
                        low = Math.Min(low, gap); sink = Math.Max(sink, -gap);
                        if (was[k].Length > 0 && gap < 0.008)
                        {
                            double slow = 1e9;
                            for (int i = 0; i < now.Length; i++) if (now[i].Y - ground(now[i].X, now[i].Z) < 0.012) slow = Math.Min(slow, new Vector2(now[i].X - was[k][i].X, now[i].Z - was[k][i].Z).Length() * 60);
                            if (slow < 1e8) { slideSum += slow; slideMost = Math.Max(slideMost, slow); down++; }
                        }
                        was[k] = now;
                    }
                    if (f < 15) continue;
                    n++; sinkSum += sink; sinkMost = Math.Max(sinkMost, sink); floatSum += Math.Max(0, low);
                }
                Console.WriteLine($"{name,-10} {script.Name,-11} sink mean {sinkSum / n * 1000,5:0.0} worst {sinkMost * 1000,5:0.0} mm | float mean {floatSum / n * 1000,5:0.0} mm | slide mean {slideSum / Math.Max(1, down) * 100,5:0.0} worst {slideMost * 100,5:0.0} cm/s");
            }
        }
        break;
    }
    case "pops":
    {
        // Every frame where a bone's path kinks by more than so many mm: what, when, how far.
        float over = Val("over", 25);
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var script in Scripts())
            {
                var m = new Mannequin(parts);
                Vector3[]? a = null, b = null;
                for (int f = 0; f < script.Seconds * 60; f++)
                {
                    m.Step(script, f / 60f, 1 / 60f);
                    var g = m.Puppet.Posing.Frames(); var world = m.Puppet.Skeleton;
                    var now = new Vector3[Bone.Count + 1];
                    for (int k = 0; k < Bone.Count; k++) now[k] = world * g[k].Origin;
                    now[^1] = new Vector3(0, m.Puppet.Lift, 0);
                    if (a is not null && b is not null)
                    {
                        int worst = 0; float most = 0;
                        for (int k = 0; k <= Bone.Count; k++) { float d = (now[k] - 2 * b[k] + a[k]).Length() * 1000; if (d > most) { most = d; worst = k; } }
                        if (most > over) Console.WriteLine($"{name} {script.Name} t={f / 60f:0.00} {(worst == Bone.Count ? "lift" : Bone.Names[worst])} {most:0} mm; hips {((now[0] - 2 * b[0] + a[0]) * 1000)} lift {(now[^1] - 2 * b[^1] + a[^1]).Y * 1000:0}  kind {m.Puppet.Kind}");
                    }
                    a = b; b = now;
                }
            }
        }
        break;
    }
    case "offset":
    {
        // How far a skirt's drawn points lie from where the grid's surface has them at rest (mm): by row, the most and the middle.
        foreach (var (name, look) in looks)
        {
            var m = new Mannequin(look); var k = m.Meshes.First(k => k.Name is "dress" or "skirt" or "mini"); var c = m.Swings.OfType<SkirtCloth>().First();
            int first = Bone.Count + HalfJoints.Count; var by = new List<float>[c.Rows]; for (int r = 0; r < by.Length; r++) by[r] = new();
            var t = c.Solver.Target;
            foreach (int v in k.Index.Distinct())
            {
                var p = Vector3.Zero; float total = 0; int row = 0; float most = 0;
                for (int w = 0; w < 4; w++) { int b = k.Bones[v * 4 + w] - first; float x = k.Weights[v * 4 + w]; if (b < 0 || b >= c.Solver.Count) continue; total += x; var q = t[b]; p += new Vector3(q.X, q.Y, q.Z) * x; if (x > most) { most = x; row = b / 14; } }
                if (total > 0.99f) by[row].Add((k.Rest[v] - p).Length() * 1000);
            }
            Console.WriteLine($"{name}: " + string.Join("  ", by.Select((l, r) => { l.Sort(); return l.Count == 0 ? "-" : $"row {r}: {l[l.Count / 2]:0}/{l[^1]:0}"; })));
        }
        break;
    }
    case "rest":
    {
        // Which points of a skirt still move at a time, and how (mm a frame).
        foreach (var (name, look) in looks) foreach (var script in Scripts())
        {
            var m = new Mannequin(look); var c = m.Swings.OfType<SkirtCloth>().First().Solver;
            int at = (int)(Val("at", 3) * 60);
            for (int f = 0; f < at; f++) m.Step(script, f / 60f, 1 / 60f);
            for (int f = at; f < at + 4; f++)
            {
                var was = (System.Numerics.Vector3[])c.Out.Clone();
                m.Step(script, f / 60f, 1 / 60f);
                for (int i = 0; i < c.Count; i++) { var d = (c.Out[i] - was[i]) * 1000; if (d.Length() > 2) Console.WriteLine($"{name} {script.Name} f{f} row {i / SkirtCloth.Columns} col {i % SkirtCloth.Columns} at {c.Out[i]:0.000} moved {d:0.0}; seat top {c.Seat.Top:0.00} edge {c.Seat.Edge:0.00}"); }
            }
        }
        break;
    }
    case "trace":
    {
        // How fast what swings moves over the body it hangs on (mm a frame, the fastest point), to see whether it comes to rest.
        foreach (var (name, look) in looks)
            foreach (var script in Scripts())
            {
                var m = new Mannequin(look);
                var hung = m.Swings.Where(s => s is not HalfJoints).ToArray();
                var was = hung.Select(_ => Array.Empty<System.Numerics.Vector3>()).ToArray();
                var line = new StringBuilder($"{name,-10} {script.Name,-10}");
                var most = new float[was.Length];
                int every = (int)Val("every", 15);
                for (int f = 0; f < script.Seconds * 60; f++)
                {
                    m.Step(script, f / 60f, 1 / 60f);
                    for (int k = 0; k < was.Length; k++)
                    {
                        var c = hung[k] is HairStrings h ? h.Solver : ((SkirtCloth)hung[k]).Solver;
                        var now = new System.Numerics.Vector3[c.Count];
                        for (int i = 0; i < now.Length; i++) { now[i] = c.Out[i] - c.Ride[i]; if (was[k].Length > 0) most[k] = MathF.Max(most[k], (now[i] - was[k][i]).Length() * 1000); }
                        was[k] = now;
                    }
                    if (f % every == every - 1) { line.Append(" " + string.Join("/", most.Select(v => v.ToString("0.0")))); Array.Clear(most); }
                }
                Console.WriteLine(line);
            }
        break;
    }
    case "bed":
    {
        // Sleepers in the game's own beds, under their covers: bed --at=0.2,0.6,1.2,3 --beds=... : a row for each bed and look.
        string W(string p) => Path.Combine(root, p);
        var beds = new List<(string Name, string Path, string? Id)> { ("single", W("public/models/props/bedroom/single-bed.glb"), null), ("double", W("public/models/props/bedroom/double-bed.glb"), null), ("kit", W("src/building/assets/bed.glb"), null), ("ash", W("public/models/cinder-lane.glb"), "ash-bed") };
        if (opt.ContainsKey("beds")) beds = beds.Where(b => Get("beds", "").Split(',').Contains(b.Name)).ToList();
        var at = Get("at", "3").Split(',').Select(float.Parse).ToArray();
        var yaws = Get("yaws", "0.9").Split(',').Select(float.Parse).ToArray();
        int w = (int)Val("w", 420), h = (int)Val("h", 330), cols = at.Length * yaws.Length, row = 0;
        var sheet = new byte[cols * w * looks.Count * beds.Count * h * 3];
        var raster = new Raster(w, h);
        foreach (var (name, look) in looks) foreach (var bed in beds)
        {
            var surfaces = Glb.Surfaces(bed.Path, bed.Id);
            var duvet = Duvet.Of(surfaces.Select(s => s.Faces).ToList(), 0);
            Console.WriteLine($"{bed.Name}: {(duvet is null ? "no cover found" : $"cover '{surfaces[duvet.Aside[0]].Material}' top {duvet.Top:0.00} low {duvet.Low:0.00}, {duvet.Left:0.00}..{duvet.Right:0.00}, {duvet.Long:0.00} m long; aside {string.Join(",", duvet.Aside.Select(k => surfaces[k].Material))}; {duvet.Bed}")}");
            if (duvet is null) continue;
            var m = new Mannequin(look); var cover = new Covers(m.Parts.Person);
            var script = MotionScript.InBed(duvet.Bed, 0, 6);
            int shot = 0;
            for (int f = 0; shot < at.Length; f++)
            {
                m.Step(script, f / 60f, 1 / 60f);
                if (f / 60f > 6 && f / 60f <= 6 + 1 / 60f) cover.TurnDown();
                var before = (Vector3[])duvet.At.Clone();
                cover.Lay(duvet, m.Puppet, m.Puppet.Kind == PoseKind.Sleep || f / 60f > 6 ? 1 / 60f : 0, m.Swings.OfType<SkirtCloth>().FirstOrDefault());
                if (opt.ContainsKey("steps") && f > 60)
                {
                    int far = 0;
                    for (int i = 0; i < before.Length; i++) if (before[i].DistanceTo(duvet.At[i]) > before[far].DistanceTo(duvet.At[far])) far = i;
                    if (before[far].DistanceTo(duvet.At[far]) > 0.08f) Console.WriteLine($"  {f / 60f:0.00} s: {before[far].DistanceTo(duvet.At[far]) * 1000:0} mm, {before[far]:0.00} to {duvet.At[far]:0.00}; edge {duvet.Edge:0.00} foot {duvet.Foot:0.00}");
                }
                if (f / 60f + 1e-4f < at[shot]) continue;
                m.Skin();
                if (opt.ContainsKey("bones")) { var g = m.Parts.Posing.Frames(); for (int b = 0; b < Bone.Count; b++) Console.WriteLine($"  {at[shot]:0.0} s {Bone.Names[b],-8} {m.Puppet.Skeleton * g[b].Origin:0.000}"); }
                for (int y = 0; y < yaws.Length; y++)
                {
                    var c = duvet.Bed.Head + new Vector2(MathF.Sin(duvet.Bed.Yaw), MathF.Cos(duvet.Bed.Yaw)) * 0.85f;
                    float yaw = yaws[y] + duvet.Bed.Yaw, dist = 3.6f / Val("zoom", 1.3f), rise = Val("rise", 0.6f);
                    var focus = new Vector3(c.X, 0.5f, c.Y);
                    raster.Look(focus + new Vector3(MathF.Sin(yaw) * dist, rise * dist, MathF.Cos(yaw) * dist), focus);
                    void Solid(IReadOnlyList<Vector3> p, Rgb colour)
                    {
                        var n = new Vector3[p.Count]; var ix = new int[p.Count];
                        for (int k = 0; k < p.Count; k++) { int t = k / 3 * 3; n[k] = (p[t + 2] - p[t]).Cross(p[t + 1] - p[t]).Normalized(); ix[k] = k; }
                        raster.Draw(p.ToArray(), n, ix, _ => colour, true);
                    }
                    for (int s = 0; s < surfaces.Count; s++) if (Array.IndexOf(duvet.Aside, s) < 0 || (opt.ContainsKey("bare") && !opt.ContainsKey("stripped"))) { var k = surfaces[s].Colour; Solid(surfaces[s].Faces, new Rgb(k[0], k[1], k[2])); }
                    foreach (var s in m.Meshes) raster.Draw(s.At, s.Normal, s.Index, v => s.Colour[v], s.TwoSided);
                    if (!opt.ContainsKey("bare") && !opt.ContainsKey("stripped")) raster.Draw(duvet.At, duvet.Normal, duvet.Index, _ => new Rgb(0.62f, 0.36f, 0.33f), true);
                    raster.Into(sheet, cols * w, (shot * yaws.Length + y) * w, row * h);
                }
                shot++;
            }
            row++;
        }
        Raster.Png(Get("out", "bed.png"), sheet, cols * w, looks.Count * beds.Count * h);
        break;
    }
    case "pairs":
    {
        // Two dressed bodies at a touch, of any two heights: a row a pair, from both sides, and what is measured of them.
        // --kinds=kiss,hug --pairs=tall/short,... (names of Pairs.Bodies) --at=1.2,2.2 (seconds from the start) --out=FILE.png
        var kinds = Get("kinds", "kiss").Split(','); var pairs = Get("pairs", "tall/short").Split(',').Select(x => x.Split('/')).ToList();
        var at = Get("at", "0.9,1.6,2.6").Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); float[] yaws = Get("yaws", "0.15,3.3").Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        int side = (int)Val("size", 300), cols = at.Length * yaws.Length, row = 0; var sheet = new byte[cols * side * kinds.Length * pairs.Count * side * 3];
        foreach (var kind in kinds) foreach (var two in pairs)
        {
            var run = new Pairs(kind, two[0], two[1]);
            for (int i = 0; i < at.Length; i++)
            {
                while (run.Time < at[i]) { if (Val("end", -1) is >= 0 and var over && run.Time >= over) run.Touch.End(); run.Step(); }
                run.Skin();
                for (int y = 0; y < yaws.Length; y++)
                {
                    var raster = new Raster(side, side); var focus = new Vector3(0, (float)Val("focus", 0.95f), 0);
                    raster.Look(focus + new Vector3(MathF.Sin(yaws[y]), 0.10f, MathF.Cos(yaws[y])) * 4.4f, focus, (float)Val("fov", 27));
                    foreach (var m in new[] { run.A, run.B }) foreach (var k in m.Meshes) raster.Draw(k.At, k.Normal, k.Index, v => k.Colour[v], k.TwoSided);
                    raster.Into(sheet, cols * side, (i * yaws.Length + y) * side, row * side);
                }
                Console.WriteLine($"{kind,-11}{two[0]}/{two[1],-9} at {at[i]:0.00}: {run.Measure()}");
            }
            row++;
        }
        if (Get("out", "") is { Length: > 0 } to) Raster.Png(to, sheet, cols * side, kinds.Length * pairs.Count * side);
        break;
    }
    case "folds":
        foreach (var script in Scripts()) foreach (var (name, look) in looks)
        {
            var m = new Mannequin(FigureParts.Of(look).Dress()); var said = new StringBuilder();
            for (int f = 0; f < script.Seconds * 60; f++) { m.Step(script, f / 60f, 1 / 60f); var c = Leaps.Skirt(m); if (f % 6 == 0) said.Append($"{f / 60f:0.0}:{c.Folded:0.00}/{c.Stray:0.00} "); }
            Console.WriteLine($"{name} {script.Name} {said}");
        }
        break;
    case "quick":
        // The furthest a hand or a foot goes in one frame of a touch, and the sharpest change of its way: left to end of itself, asked to end, and dropped, at several moments.
        foreach (var kind in Get("kinds", string.Join(",", PairActs.All.Keys)).Split(','))
        {
            var act = PairActs.For(kind)!; float whole = act.In + MathF.Min(act.Seconds, 3) + act.Out;
            foreach (var pair in Get("pairs", kind == "pick up" ? "soren/pia" : "soren/mira,mira/soren,tall/short,short/tall,shortm/tallw").Split(','))
            {
                var who = pair.Split('/'); var line = new System.Text.StringBuilder($"{kind,-11}{pair,-13}");
                void Say(string how, Pairs.Ending end, float at) { var q = Pairs.Quickest(kind, who[0], who[1], end, at); line.Append($" {how} {q.Far * 1000:0}/{q.Jolt * 1000:0}"); if (q.Far > 0.07f || q.Jolt > 0.03f) line.Append($" ({q.What}; {q.Where})"); }
                Say("own", Pairs.Ending.Own, 0);
                foreach (var share in new[] { 0.1f, 0.2f, 0.4f, 0.6f, 0.85f }) { Say($"| end {share * whole:0.0}", Pairs.Ending.Asked, share * whole); Say($"drop", Pairs.Ending.Dropped, share * whole); }
                Console.WriteLine(line);
            }
        }
        break;
    case "breaks":
        // Leaps that are as far at 480 frames a second as at 60: of the drawing, not of the moving.
        foreach (var kind in Get("kinds", string.Join(",", PairActs.All.Keys)).Split(','))
            foreach (var pair in opt.ContainsKey("pairs") ? Get("pairs", "").Split(',') : kind == "pick up" ? new[] { "soren/pia", "tall/tot" } : new[] { "soren/mira", "mira/soren", "tall/short", "short/tall", "shortm/tallw" })
            {
                var who = pair.Split('/'); var act = PairActs.For(kind)!; float whole = act.In + act.Seconds + act.Out; var ends = new List<(Pairs.Ending, float)> { (Pairs.Ending.Own, 0) };
                if (Get("own", "") != "1") foreach (float at in new[] { 0.4f, 0.7f, 1f, 1.3f, 1.8f, 2.5f }) if (at < whole) { ends.Add((Pairs.Ending.Asked, at)); ends.Add((Pairs.Ending.Dropped, at)); }
                foreach (var (how, at) in ends) { var q = Pairs.Quickest(kind, who[0], who[1], how, at, 1 / Val("fps", 480)); if (q.Far > 0.035f) Console.WriteLine($"{kind,-11}{pair,-13}{how} {at}: {q.Far * 1000:0} {q.What}"); }
            }
        break;
    case "sat":
        // Dropped with an order to sit in the same frame: the furthest a foot or a hand goes in a sixtieth of a second.
        foreach (var kind in Get("kinds", string.Join(",", PairActs.All.Keys)).Split(','))
            foreach (var pair in Get("pairs", kind == "pick up" ? "soren/pia,tall/boy" : "soren/mira,short/tall").Split(','))
            {
                var who = pair.Split('/'); var act = PairActs.For(kind)!; foreach (var how in new[] { Pairs.Ending.Sat, Pairs.Ending.Laid }) foreach (float frame in new[] { 1 / 60f, 1 / 30f })
                {
                float most = 0; string what = "";
                for (float at = 0.1f; at < act.In + MathF.Min(act.Seconds, 2) + act.Out; at += 0.1f) { var q = Pairs.Quickest(kind, who[0], who[1], how, at, frame); if (q.Far > most) (most, what) = (q.Far, $"let go at {at:0.0}: {q.What}"); }
                Console.WriteLine($"{kind,-11}{pair,-12} {how,-5} {1 / frame:0} fps {most * 1000,4:0} {what}");
                }
            }
        break;
    case "steps":
        // Feet only, let go of at every fiftieth of a second: a foot in the air when the place it goes to changes.
        foreach (var kind in Get("kinds", "hug,kiss,dance").Split(','))
            foreach (var pair in Get("pairs", "soren/mira,short/tall,tallw/shortm").Split(','))
            {
                var who = pair.Split('/'); float most = 0; string what = ""; foreach (var how in new[] { Pairs.Ending.Asked, Pairs.Ending.Dropped }) for (float at = 0.2f; at < 2.2f; at += 0.02f) { var q = Pairs.Quickest(kind, who[0], who[1], how, at, 1 / 240f, true); if (q.Far > most) (most, what) = (q.Far, $"{how} {at:0.00}: {q.What}"); }
                Console.WriteLine($"{kind,-10}{pair,-14}{most * 1000:0} {what}");
            }
        break;
    case "lift":
        // A pick-up called off: how far up the child is while a hand of the lead is not there yet.
        foreach (var pair in new[] { "soren/pia", "tall/boy", "mira/tot" })
            foreach (float at in Get("at", "-1,0.9,1,1.1,1.2,1.3,1.4,1.5,1.6,1.7,1.8,2").Split(',').Select(float.Parse))
            {
                var who = pair.Split('/'); var path = Pairs.Lift(who[0], who[1], at); var up = path.Where(p => p.Up > 0.02f).ToList(); var apart = up.Where(p => MathF.Min(p.Left, p.Right) > 0.07f).ToList();
                Console.WriteLine($"{pair,-10} called off at {at,4:0.0}: up {path.Max(p => p.Up) * 1000,4:0} mm; off the ground {up.Count / 60f:0.00} s, no hand at them {apart.Count / 60f:0.00} s, and up {(apart.Count > 0 ? apart.Max(p => p.Up) * 1000 : 0):0} mm then");
                if (opt.ContainsKey("line")) Console.WriteLine("   " + string.Join(" ", path.Where((_, i) => i % 6 == 0).Select(p => $"{p.At:0.0}:{p.Up * 1000:0}/{p.Left * 1000:0}/{p.Right * 1000:0}")));
            }
        break;
    case "rates":
        // How far the hands are from where they are at 240 frames a second, at lower and uneven rates: hands/feet in mm.
        foreach (var kind in Get("kinds", string.Join(",", PairActs.All.Keys)).Split(','))
            foreach (var pair in Get("pairs", kind == "pick up" ? "soren/pia" : "soren/mira,short/tall").Split(','))
            {
                var who = pair.Split('/'); var act = PairActs.For(kind)!; float whole = act.In + MathF.Min(act.Seconds, 3) + act.Out;
                foreach (var (how, at) in new[] { (Pairs.Ending.Own, 0f), (Pairs.Ending.Asked, 0.5f * whole), (Pairs.Ending.Dropped, 0.5f * whole) })
                {
                    if (Get("own", "") == "1" && how != Pairs.Ending.Own) continue;
                    Console.WriteLine($"{kind,-11}{pair,-12}{how,-8} " + string.Join(" | ", Pairs.Rates.Select(r => { var a = Pairs.Apart(kind, who[0], who[1], r.Long, how, at, r.Name == "far off" ? 0.03f : 0); return $"{r.Name} {a.Hands * 1000,4:0}/{a.Feet * 1000,3:0}{(a.Hands > 0.1f ? $" ({a.What})" : "")}"; })));
                }
            }
        break;
    case "skirts":
        // How deep a skirt is in who its wearer stands against, all through a touch and as they part.
        foreach (var kind in Get("kinds", "hug,long hug,kiss,dance,comfort").Split(','))
            foreach (var pair in Get("pairs", "short/tallw,tallw/shortm,mira/soren,short/tall,mira/short").Split(','))
            {
                var who = pair.Split('/'); var run = new Pairs(kind, who[0], who[1]); float most = 0, at = 0, sum = 0, own = 0; int n = 0; string into = "";
                float whole = run.Act.In + MathF.Min(run.Act.Seconds, 4) + run.Act.Out + 0.6f; bool asked = false;
                while (run.Time < whole)
                {
                    if (!asked && run.Time > run.Act.In + 4) { asked = true; run.Touch.End(); }
                    if (run.Touch.Done) run.Touch.Release();
                    for (int k = 0; k < 3; k++) run.Step(); run.Skin(); n++; float now = 0; foreach (var m in new[] { run.A, run.B }) foreach (var swing in m.Swings) if (swing is SkirtCloth skirt) own = MathF.Max(own, skirt.Solver.DeepestInside());
                    foreach (var (a, b) in new[] { (run.A, run.B), (run.B, run.A) }) foreach (var (piece, found) in run.Inside(a, b)) if (piece is "skirt" or "dress") { now = MathF.Max(now, found.Deep); if (found.Deep > most) (most, at, into) = (found.Deep, run.Time, found.In); }
                    sum += now;
                }
                Console.WriteLine($"{kind,-10}{pair,-14} most {most,3:0} mm at {at:0.00} of {whole:0.0} s ({into}), mean {sum / n:0.0}; {own * 1000:0.0} mm nearer its own wearer than it is cut");
            }
        break;
    case "leaps":
    {
        // Put into another pose, another place or another direction between two frames: what the cloth, the hair and the cords make of it.
        foreach (var (name, of) in new (string, Func<Mannequin, ClothSolver>)[] { ("skirt", Leaps.Skirt), ("skirt-heavy", Leaps.Skirt), ("mini", Leaps.Skirt), ("dress", Leaps.Skirt), ("dress-slim", Leaps.Skirt), ("cardigan", Leaps.Hair), ("dress", Leaps.Hair), ("hoodie", Leaps.Cords) })
        {
            if (Get("out", "") != "" || (Get("looks", "") is { Length: > 0 } only && !only.Split(',').Contains(name))) continue;
            var parts = FigureParts.Of(Wardrobes.All().First(l => l.Name == name).Look);
            foreach (var c in Leaps.All)
            {
                var r = Leaps.Run(() => new Mannequin(FigureParts.Of(parts.Person.Look).Dress()), c, of, of == Leaps.Skirt);
                Console.WriteLine($"{name,-12}{(of == Leaps.Skirt ? "cloth" : of == Leaps.Hair ? "hair" : "cords"),-6}{c.Name,-22} off {r.First * 1000,5:0} {r.Fifth * 1000,5:0} {r.Last * 1000,5:0} mm  stretch {r.Stretch,5:0.00}  stray {r.Stray,5:0.00}  folded {r.Folded,5:0.00}  bare {r.Bare,5:0} cm2 (fresh {r.BareFresh:0})");
            }
        }
        if (Get("out", "") is { Length: > 0 } file)
        {
            // Before the jump, the frame of it, five frames on and a second and a half on: a row for each look and jump.
            var rows = Get("rows", "skirt/table-to-sofa,dress/stand-to-sit,mini/half-turn,dress-slim/fastest,cardigan/half-turn").Split(',');
            int[] frames = [Leaps.At - 1, Leaps.At, Leaps.At + 5, Leaps.At + Leaps.After]; int side = (int)Val("size", 300);
            var sheet = new byte[frames.Length * side * rows.Length * side * 3];
            for (int row = 0; row < rows.Length; row++)
            {
                var two = rows[row].Split('/'); var look = Wardrobes.All().First(l => l.Name == two[0]).Look;
                Leaps.Run(() => new Mannequin(FigureParts.Of(look).Dress()), Leaps.All.First(c => c.Name == two[1]), two[0] is "cardigan" ? Leaps.Hair : Leaps.Skirt, false, (f, m) =>
                {
                    int col = Array.IndexOf(frames, f); if (col < 0) return;
                    m.Skin();
                    var raster = new Raster(side, side); var g = m.Puppet.Posing.Frames(); var stands = m.Puppet.Space * m.Puppet.Root;
                    var focus = m.Puppet.Skeleton * g[two[0] is "cardigan" ? Bone.Neck : Bone.Hips].Origin; var way = stands.Basis * new Vector3(MathF.Sin(0.7f), 0.35f, MathF.Cos(0.7f));
                    raster.Look(focus + way * 2.6f, focus, two[0] is "cardigan" ? 20 : 30);
                    foreach (var k in m.Meshes) raster.Draw(k.At, k.Normal, k.Index, v => k.Colour[v], k.TwoSided);
                    raster.Into(sheet, frames.Length * side, col * side, row * side);
                });
            }
            Raster.Png(file, sheet, frames.Length * side, rows.Length * side);
            break;
        }
        // And how far it strays in everything a body does by itself.
        foreach (var (name, of) in new (string, Func<Mannequin, ClothSolver>)[] { ("skirt", Leaps.Skirt), ("mini", Leaps.Skirt), ("dress", Leaps.Skirt), ("cardigan", Leaps.Hair), ("hoodie", Leaps.Cords) })
        {
            if (Get("looks", "") is { Length: > 0 }) break;
            var most = new List<(float Stray, float Bend, float Folded, string Where)>();
            foreach (var script in Scripts())
            {
                var m = new Mannequin(FigureParts.Of(Wardrobes.All().First(l => l.Name == name).Look).Dress()); float stray = 0, bend = 0, folded = 0;
                for (int f = 0; f < script.Seconds * 60; f++) { m.Step(script, f / 60f, 1 / 60f); if (f == 0) continue; stray = MathF.Max(stray, of(m).Stray); bend = MathF.Max(bend, of(m).Bend); folded = MathF.Max(folded, of(m).Folded); }
                most.Add((stray, bend, folded, script.Name));
            }
            Console.WriteLine($"{name}: strays " + string.Join(", ", most.OrderByDescending(x => x.Stray).Take(4).Select(x => $"{x.Stray:0.00} {x.Where}")) + "; folded " + string.Join(", ", most.OrderByDescending(x => x.Folded).Take(5).Select(x => $"{x.Folded:0.00} {x.Where}")) + "; bends (mm a frame) " + string.Join(", ", most.OrderByDescending(x => x.Bend).Take(6).Select(x => $"{x.Bend * 1000:0} {x.Where}")));
        }
        break;
    }
    case "layers":
    {
        // Every top over every bottom, on a slight, a middling and a heavy body: how much of the lower garment comes out through the upper one.
        foreach (var script in Scripts())
            foreach (var top in Get("tops", "tee,tank,sweater,croptop,cardigan,collar,hoodie").Split(','))
                foreach (var bottom in Get("bottoms", "skirt,mini,trousers,jeans,shorts,leggings").Split(','))
                {
                    double worst = 0, mean = 0; string where = "";
                    foreach (var (who, weight) in new[] { (0, 0.15), (0, 0.4), (0, 0.9), (1, 0.4), (1, 0.9) })
                    {
                        if (who == 1 && bottom is "skirt" or "mini") continue;
                        var look = Hearth.People.Studio.Row()[who].Clone(); look.TopStyle = top; look.BottomStyle = bottom; look.Weight = weight; look.Hair = "buzz";
                        var r = new Meter(new Mannequin(FigureParts.Of(look).Dress())).Measure(script, (int)Val("every", 6));
                        if (r.LayerMean > mean) mean = r.LayerMean; if (r.LayerMost > worst) (worst, where) = (r.LayerMost, $"{(who == 0 ? "her" : "him")} {weight}: {r.LayerDeep:0} mm {r.LayerAt}");
                    }
                    Console.WriteLine($"{script.Name,-8} {top,-9} {bottom,-9} mean {mean,6:0.0} worst {worst,6:0.0} cm2  {where}");
                }
        break;
    }
    case "build":
    {
        // A whole figure without the engine: the time to shape, dress and prepare it (the best of a few), and what is drawn of it near to.
        foreach (var (name, look) in looks)
        {
            double best = double.PositiveInfinity; FigureParts parts = null!;
            for (int i = 0; i < (int)Val("rounds", 5); i++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                parts = FigureParts.Of(look).Dress(); BodyMesh.Prepare(parts.Person);
                best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            }
            var worn = parts.Outfit.Meshes.Concat(parts.Hair?.Meshes ?? []).Where(p => p.Data is not null).ToList();
            Console.WriteLine($"{name,-12} {best,5:0} ms  {worn.Sum(p => p.Data!.Index.Length / 3),8:n0} triangles worn, {worn.Sum(p => p.Data!.Verts.Length),8:n0} points");
        }
        break;
    }
    case "hair":
    {
        // What each hairstyle is made of and takes: triangles and points of its volume and its locks, megabytes on the card (as
        // FigureMesh.Tally counts them, whole cut only), and the time to build it alone on this machine (the best of a few).
        var styles = Get("styles", "buzz,crop,sidepart,pony,tie,bob,curls,long,waves").Split(',');
        foreach (var style in styles)
        {
            var look = Hearth.People.Studio.Row()[style is "buzz" or "crop" or "sidepart" ? 1 : 0].Clone(); look.Hair = style; look.TopStyle = Get("top", "tee");
            foreach (var worn in Get("with", "").Split(',', StringSplitOptions.RemoveEmptyEntries)) Hearth.People.Studio.Apply(look, worn);
            var parts = FigureParts.Of(look).Dress();
            double best = double.PositiveInfinity;
            for (int i = 0; i < (int)Val("rounds", 5); i++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                HairBuilder.Build(parts.Person, parts.Outfit, Bone.Count + Hearth.People.Outfit.BoneCount(look));
                best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            }
            int tris = 0, points = 0; double bytes = 0; string each = "";
            foreach (var p in parts.Hair!.Meshes.Concat(parts.Outfit!.Meshes.Where(p => p.Name is "beard" or "hat")))
            {
                int t = p.Data!.Index.Length / 3, n = p.Data.Verts.Length;
                tris += t; points += n; bytes += n * 68.0 + t * 3 * (n > 65536 ? 4 : 2); each += $"  {p.Name} {t:n0}"; if (p.Data.Lods is { } far) foreach (var (e, ix) in far) each += $" > {ix.Length / 3:n0} at {e * 1000:0.0} mm";
            }
            Console.WriteLine($"{style,-9} {tris,8:n0} triangles {points,8:n0} points {bytes / 1048576,5:0.0} MB {best,5:0} ms {each}");
        }
        break;
    }
    case "heads":
    {
        // Heads and shoulders from all round, one style a row: how the hair lies, with no hairs cut out of it.
        var styles = Get("styles", "long,waves,bob,curls").Split(',');
        float[] yaws = [0, 0.6f, 1.5f, MathF.PI - 0.5f, MathF.PI];
        int w = (int)Val("w", 330), h = (int)Val("h", 400), row = 0;
        var sheet = new byte[yaws.Length * w * styles.Length * h * 3];
        var raster = new Raster(w, h);
        foreach (var style in styles)
        {
            var look = Hearth.People.Studio.Row()[style is "buzz" or "crop" or "sidepart" ? 1 : 0].Clone(); look.Hair = style; look.TopStyle = Get("top", "tee"); look.HairColor = Get("colour", "#a5703a");
            var m = new Mannequin(look);
            var script = MotionScript.All().First(s => s.Name == Get("motion", "wind"));
            script.Wind = default;
            for (int f = 0; f < (int)Val("frames", 60); f++) m.Step(script, f / 60f, 1 / 60f);
            m.Skin();
            var at = (m.Puppet.Skeleton * m.Puppet.Posing.Frames()[Bone.Head]).Origin;
            for (int i = 0; i < yaws.Length; i++)
            {
                raster.Look(at + new Vector3(0, Val("focus", 0), 0) + new Vector3(MathF.Sin(yaws[i]), 0.08f, MathF.Cos(yaws[i])) * 1.6f, at + new Vector3(0, Val("focus", 0), 0), Val("fov", 22));
                foreach (var s in m.Meshes) raster.Draw(s.At, s.Normal, s.Index, v => s.Colour[v], s.TwoSided);
                raster.Into(sheet, yaws.Length * w, i * w, row * h);
            }
            row++;
        }
        Raster.Png(Get("out", "heads.png"), sheet, yaws.Length * w, styles.Length * h);
        break;
    }
    case "faces":
    {
        // Bare heads in clay, one a tile: "sliders" (every face slider at both its ends, on a man and a woman), "ages", "mixed" (made-up faces).
        var tiles = new List<(string Name, string Json)>(); string kind = Get("of", "sliders");
        string Head(string frame, string head, string more = "") => $"{{\"frame\":\"{frame}\",\"head\":\"{head}\"{more}}}";
        if (kind == "sliders") foreach (var key in Hearth.Core.Sim.Look.ShapeKeys.FACE_KEYS) foreach (var end in new[] { "0", "1" }) { tiles.Add((key + end, Head("feminine", "nia", $",\"{key}\":{end}"))); tiles.Add((key + end, Head("masculine", "jonah", $",\"{key}\":{end}"))); }
        if (kind == "ages") foreach (var (frame, head) in new[] { ("feminine", "mira"), ("masculine", "hugo"), ("feminine", "tess.f4.nia.f2.f1") }) foreach (var years in new[] { "2", "4", "7", "10", "13", "16" }) tiles.Add((years, Head(frame, head, $",\"years\":{years}")));
        if (kind == "ages") foreach (var (frame, head) in new[] { ("feminine", "mira"), ("masculine", "hugo"), ("feminine", "tess.f4.nia.f2.f1") }) foreach (var aged in new[] { "0", "0.22", "0.5", "0.8", "1", "1" }) tiles.Add((aged, Head(frame, head, $",\"aged\":{aged}")));
        if (kind == "mixed") for (int i = 0; i < (int)Val("n", 48); i++) { var frame = i % 2 == 0 ? "feminine" : "masculine"; tiles.Add(($"{i}", Head(frame, Hearth.Core.Sim.Look.Heads.Of($"clay-{i}", frame)))); }
        int w = (int)Val("w", 150), h = (int)Val("h", 170), cols = (int)Val("cols", kind == "ages" ? 6 : 16), rows = (tiles.Count + cols - 1) / cols;
        var sheet = new byte[cols * w * rows * h * 3]; var raster = new Raster(w, h);
        for (int i = 0; i < tiles.Count; i++)
        {
            var person = PersonShape.Shape(Appearance.FromJson(tiles[i].Json), 0); var human = person.Human; var asset = human.Asset; int n = asset.Welded;
            var at = new Vector3[n]; var normal = new Vector3[n];
            for (int v = 0; v < n; v++) { at[v] = new(human.Positions[v * 3], human.Positions[v * 3 + 1], human.Positions[v * 3 + 2]); normal[v] = new(human.Normals[v * 3], human.Normals[v * 3 + 1], human.Normals[v * 3 + 2]); }
            var index = asset.Index.Select(r => (int)asset.Remap[r]).ToArray();
            for (int k = 0; k < index.Length; k += 3) (index[k + 1], index[k + 2]) = (index[k + 2], index[k + 1]);
            var eye = (person.EyeL + person.EyeR) / 2 + new Vector3(0, -0.02f, 0);
            float yaw = Val("yaw", 0.3f);
            raster.Look(eye + new Vector3(MathF.Sin(yaw), 0.05f, MathF.Cos(yaw)) * 1.5f, eye, Val("fov", 11));
            raster.Draw(at, normal, index, _ => new Rgb(0.80f, 0.62f, 0.52f), false);
            foreach (var c in new[] { person.EyeL, person.EyeR })
            {
                var ball = new List<Vector3>(); var out_ = new List<Vector3>(); var tri = new List<int>(); const int N = 28;
                for (int a = 0; a <= N; a++) for (int b = 0; b <= N; b++) { float t = MathF.PI * a / N, u = MathF.Tau * b / N; var d = new Vector3(MathF.Sin(t) * MathF.Cos(u), MathF.Sin(t) * MathF.Sin(u), MathF.Cos(t)); ball.Add(c + d * person.EyeRadius); out_.Add(d); if (a < N && b < N) { int k = a * (N + 1) + b; tri.AddRange([k, k + N + 1, k + 1, k + 1, k + N + 1, k + N + 2]); } }
                raster.Draw(ball.ToArray(), out_.ToArray(), tri.ToArray(), v => { float r = new Vector2(out_[v].X, out_[v].Y).Length(); return out_[v].Z > 0 && r < 0.2f ? new Rgb(0.03f, 0.03f, 0.03f) : out_[v].Z > 0 && r < 0.5f ? new Rgb(0.25f, 0.36f, 0.3f) : new Rgb(0.86f, 0.84f, 0.82f); }, true);
            }
            raster.Into(sheet, cols * w, i % cols * w, i / cols * h);
        }
        Raster.Png(Get("out", "faces.png"), sheet, cols * w, rows * h);
        for (int i = 0; i < tiles.Count; i += cols) Console.WriteLine($"{i / cols}: {string.Join(" ", tiles.Skip(i).Take(cols).Select(t => t.Name))}");
        break;
    }
    case "sheet":
    {
        var scripts = Scripts();
        int cols = (int)Val("cols", 10), rows = looks.Count * scripts.Count;
        int w = (int)Val("w", 190), h = (int)Val("h", 300);
        float yaw = Val("yaw", 0.6f), zoom = Val("zoom", 1), fps = Val("fps", 60);
        var sheet = new byte[cols * w * rows * h * 3];
        var raster = new Raster(w, h);
        int row = 0;
        foreach (var (name, look) in looks)
        {
            var parts = FigureParts.Of(look).Dress();
            foreach (var _ in scripts)
            {
                var script = Scripts()[row % scripts.Count];
                var m = new Mannequin(parts);
                float from = Val("from", script.From), to = Val("to", script.To);
                int shot = 0, frames = (int)(script.Seconds * fps);
                for (int f = 0; f < frames && shot < cols; f++)
                {
                    float t = f / fps;
                    m.Step(script, t, 1 / fps);
                    if (t + 1e-4f < from + (to - from) * shot / Math.Max(1, cols - 1)) continue;
                    m.Skin();
                    var hips = m.Puppet.Skeleton.Origin;
                    var focus = new Vector3(hips.X, Val("focus", 0.86f) + (script.Ground is null ? 0 : hips.Y), hips.Z);
                    float dist = 3.9f / zoom;
                    raster.Look(focus + new Vector3(MathF.Sin(yaw) * dist, Val("rise", 0.12f) * dist, MathF.Cos(yaw) * dist), focus);
                    if (script.Seat is { } seat) raster.Box(new(-0.25f, 0, -0.28f), new(0.25f, seat, 0.18f), new Rgb(0.3f, 0.22f, 0.15f));
                    if (script.Top is > 0.3f and var top && !m.Puppet.Anim.Acts.Move.Contains("drum") && !m.Puppet.Anim.Acts.Move.Contains("dial") && !m.Puppet.Anim.Acts.Move.Contains("in hands")) raster.Box(new(-0.5f, script.Seat is null ? 0 : top - 0.03f, script.Seat is null ? 0.17f : 0.2f), new(0.5f, top, 0.75f), new Rgb(0.42f, 0.36f, 0.28f));
                    if (script.Bed is { } bed) raster.Box(new(-0.45f, 0, -1.15f), new(0.45f, bed, 0.95f), new Rgb(0.6f, 0.58f, 0.52f));
                    if (script.Name == "stairs") for (int k = 0; k < 8; k++) raster.Box(new(-0.4f, 0, 0.6f + k * 0.29f), new(0.4f, (k + 1) * 0.17f, 0.6f + (k + 1) * 0.29f), new Rgb(0.45f, 0.4f, 0.35f));
                    Props.Washroom(raster, script.Name);
                    if (!script.Name.StartsWith("visit ")) Props.Machine(raster, !script.Name.StartsWith("do ") ? "do " + m.Puppet.Anim.Acts.Move : script.Name, m.Puppet.Anim.Acts.Round);
                    foreach (var s in m.Meshes)
                        raster.Draw(s.At, s.Normal, s.Index, v => s.Colour[v], s.TwoSided);
                    if (m.Puppet.Anim.Acts.Has) foreach (var with in m.Puppet.Anim.Acts.With) Props.Draw(raster, m.Puppet.Skeleton * m.Puppet.Posing.ToolAt(Tools.For(with)), Tools.For(with));
                    raster.Into(sheet, cols * w, shot * w, row * h);
                    shot++;
                }
                row++;
            }
        }
        Raster.Png(Get("out", "sheet.png"), sheet, cols * w, rows * h);
        break;
    }
}
