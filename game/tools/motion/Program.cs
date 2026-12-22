// The motion meter. Bodies and clothes in motion, skinned, measured and drawn on the CPU.
//   dotnet run -c Release -- meter [--looks=a,b] [--motions=walk,sit] [--every=4] [--csv=FILE]
//   dotnet run -c Release -- sheet --out=FILE.png [--looks=...] [--motions=...] [--cols=10] [--yaw=0.6] [--zoom=1] [--focus=Y] [--fps=60]
//   dotnet run -c Release -- list
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.MotionTool;
using Hearth.People;
using Hearth.People.LookData;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var opt = args.Skip(1).Select(a => a.TrimStart('-').Split('=', 2)).ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : "1");
string Get(string k, string d) => opt.TryGetValue(k, out var v) ? v : d;
float Val(string k, float d) => opt.TryGetValue(k, out var v) ? float.Parse(v) : d;

string root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "public/models/human.bin"))) root = Path.GetDirectoryName(root) ?? throw new Exception("no public/models/human.bin above " + AppContext.BaseDirectory);
HumanAsset.Load(Path.Combine(root, "public/models/human.bin"));

var all = Wardrobes.All();
var looks = Get("looks", "all") is "all" ? all : Get("looks", "").Split(',').Select(n => all.First(l => l.Name == n)).ToList();
var names = Get("motions", "all");
List<MotionScript> Scripts() => MotionScript.All().Where(s => names == "all" || names.Split(',').Contains(s.Name)).ToList();

switch (args.FirstOrDefault())
{
    case "list":
        Console.WriteLine("looks: " + string.Join(", ", all.Select(l => l.Name)));
        Console.WriteLine("motions: " + string.Join(", ", MotionScript.All().Select(m => m.Name)));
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
                Console.WriteLine($"{name,-16}{script.Name,-12}{r.PokeMean,9:0.0}{r.PokeMost,8:0.0}{r.PokeDeep,8:0.0} |{r.LayerMean,8:0.0}{r.LayerMost,8:0.0}{r.LayerDeep,6:0.0} |{r.Stretch,8:0.00}{r.Squash,7:0.00}{r.Jitter,7:0.00} |{r.ArmMost,8:0.0}{r.ArmDeep,5:0} |{r.HairMost,7:0.0}{r.HairDeep,5:0} |{r.Pop,7:0.0}@{r.PopAt:0.00}  {r.DeepAt} {r.LayerAt}");
                csv.AppendLine($"{name},{script.Name},{r.PokeMean:0.0},{r.PokeMost:0.0},{r.PokeDeep:0.0},{r.LayerMean:0.0},{r.LayerMost:0.0},{r.LayerDeep:0.0},{r.Stretch:0.000},{r.Squash:0.000},{r.Jitter:0.000},{r.ArmMost:0.0},{r.ArmDeep:0.0},{r.HairMost:0.0},{r.HairDeep:0.0},{r.Pop:0.0},{r.PopAt:0.00},{r.DeepAt.Replace(',', ' ')},{r.LayerAt.Replace(',', ' ')}");
            }
        }
        if (opt.TryGetValue("csv", out var file)) File.WriteAllText(file, csv.ToString());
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
    case "trace":
    {
        // How fast what swings moves over the body it hangs on (mm a frame, the fastest point), to see whether it comes to rest.
        foreach (var (name, look) in looks)
            foreach (var script in Scripts())
            {
                var m = new Mannequin(look);
                var was = m.Swings.Select(_ => Array.Empty<System.Numerics.Vector3>()).ToArray();
                var line = new StringBuilder($"{name,-10} {script.Name,-10}");
                var most = new float[was.Length];
                int every = (int)Val("every", 15);
                for (int f = 0; f < script.Seconds * 60; f++)
                {
                    m.Step(script, f / 60f, 1 / 60f);
                    for (int k = 0; k < was.Length; k++)
                    {
                        var c = m.Swings[k] is HairStrings h ? h.Solver : ((SkirtCloth)m.Swings[k]).Solver;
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
                    if (script.Bed is { } bed) raster.Box(new(-0.45f, 0, -1.15f), new(0.45f, bed, 0.95f), new Rgb(0.6f, 0.58f, 0.52f));
                    if (script.Name == "stairs") for (int k = 0; k < 8; k++) raster.Box(new(-0.4f, 0, 0.6f + k * 0.29f), new(0.4f, (k + 1) * 0.17f, 0.6f + (k + 1) * 0.29f), new Rgb(0.45f, 0.4f, 0.35f));
                    foreach (var s in m.Meshes)
                        raster.Draw(s.At, s.Normal, s.Index, v => s.Colour[v], s.TwoSided);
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

/// <summary>The people the meter looks at: every top and bottom, slim and heavy, short and tall.</summary>
public static class Wardrobes
{
    public static List<(string Name, Appearance Look)> All()
    {
        var a = Studio.Row();
        (string, Appearance) Of(string name, int who, string set)
        {
            var l = a[who].Clone();
            foreach (var kv in set.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = kv.Split(':');
                var prop = typeof(Appearance).GetProperty(char.ToUpperInvariant(p[0][0]) + p[0][1..]);
                if (prop is null) l.SetExtra(p[0], p[1]);
                else prop.SetValue(l, prop.PropertyType == typeof(double) ? double.Parse(p[1]) : p[1]);
            }
            return (name, l);
        }
        return
        [
            Of("skirt", 0, "bottomStyle:skirt bottom:#8a3a4a"),
            Of("mini", 2, "bottomStyle:mini topStyle:tank hair:pony"),
            Of("dress", 0, "topStyle:dress top:#2f6f8f hair:waves"),
            Of("dress-heavy", 2, "topStyle:dress top:#2f6f8f weight:0.95 hair:bob"),
            Of("dress-slim", 0, "topStyle:dress top:#2f6f8f weight:0.08 height:0.9 hair:tie"),
            Of("skirt-heavy", 0, "topStyle:sweater bottomStyle:skirt bottom:#8a3a4a weight:0.95 height:0.15 hair:curls"),
            Of("jeans", 0, "topStyle:tee bottomStyle:jeans hair:bob"),
            Of("cardigan", 2, "topStyle:cardigan top:#e8d9b0 topAccent:#5a7a9a bottomStyle:leggings hair:long"),
            Of("croptop", 0, "topStyle:croptop top:#c8202c bottomStyle:jeans hair:pony"),
            Of("shorts", 0, "topStyle:tank bottomStyle:shorts bottom:#8a7a66 hair:tie"),
            Of("hoodie", 1, "topStyle:hoodie top:#5a6a7a bottomStyle:jeans bottom:#3a4a6a"),
            Of("shirt", 1, "topStyle:collar top:#dfe8f2 bottomStyle:trousers hair:sidepart"),
            Of("sweater-heavy", 1, "topStyle:sweater top:#8a5a3c bottomStyle:trousers weight:0.95 height:0.9"),
            Of("tee-slim", 1, "topStyle:tee bottomStyle:shorts weight:0.08 height:0.1 hair:buzz"),
        ];
    }
}
