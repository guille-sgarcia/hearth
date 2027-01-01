import re,sys,glob
g=sys.argv[1]
def sub(path,find,rep,must=True):
    s=open(path).read(); n=s.count(find)
    if n==0:
        assert not must,(path,find); print('absent',path,find[:50]); return
    open(path,'w').write(s.replace(find,rep))
open(g+'/src/Build/Probe.cs','w').write('''using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.View;
namespace Hearth.Build
{
    public static class Probe
    {
        static readonly Dictionary<string, double> sums = new();
        static readonly List<string> notes = new();
        public static long Now => Stopwatch.GetTimestamp();
        public static void Add(string name, long from) { sums[name] = sums.GetValueOrDefault(name) + (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency; }
        public static void Note(string what) => notes.Add(what);
        public static void Reset() { sums.Clear(); notes.Clear(); gc0 = System.GC.CollectionCount(0); gc1 = System.GC.CollectionCount(1); gc2 = System.GC.CollectionCount(2); pause = System.GC.GetTotalPauseDuration().TotalMilliseconds; }
        static int gc0, gc1, gc2; static double pause;
        public static string Text() => string.Join(" ", sums.Where((s) => s.Value >= 0.3).OrderByDescending((s) => s.Value).Select((s) => $"{s.Key}={s.Value:0.0}")) + $" gc={System.GC.CollectionCount(0) - gc0}/{System.GC.CollectionCount(1) - gc1}/{System.GC.CollectionCount(2) - gc2} pause={System.GC.GetTotalPauseDuration().TotalMilliseconds - pause:0.0} [{string.Join(",", notes)}]";
    }
    public partial class BuildMode
    {
        public int ProbeSetup()
        {
            var big = Model.CloneModel(_session.Model);
            var card = Cards.Find("lamp")!;
            double cx = big.Walls.Average((w) => (w.A.X + w.B.X) / 2), cz = big.Walls.Average((w) => (w.A.Z + w.B.Z) / 2);
            for (var i = 0; i < 80; i++)
                big.Furniture.Add(new FurniturePiece { Id = $"bench-lamp-{i}", Kind = card.Kind!, Catalog = card.Catalog, Position = new Vec2(cx - 1.6 + i % 10 * 0.35, cz - 1.4 + i / 10 * 0.35), Rotation = 0, Footprint = new Footprint(0.3, 0.3), Story = 0, Paid = 0 });
            _session.Replace(big);
            Household.Sync(big);
            return big.Roofs.Count;
        }
        public string ProbeFlip()
        {
            if (StoryRoof() is not { } roof) return "none";
            var was = roof.Form;
            var form = was == "hip" ? "gable" : "hip";
            Commit(Validate.TrySetStoryRoofForm(_session.Model, _level, form), "Roof is " + form);
            return StoryRoof()?.Form == was ? "SAME" : form;
        }
    }
    public partial class BuildPreview
    {
        async void ProbeRoof(bool late)
        {
            async System.Threading.Tasks.Task Frames(int n) { for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            try
            {
                Hearth.Core.Sim.BuildLife.PursePort(_world).Refund(100000);
                var view = GetNode<LaneView>("LaneView");
                GD.Print($"PROBE {(late ? "late" : "early")} opened in frame {_frame}, batches done {view.Batches.Done}");
                var plot = Hearth.Core.Sim.HomePlots.Sites[0];
                _build.Enter(_world, GetNode<Camera3D>("PlayCamera"), view, new HouseholdModel { ResidencePlaceId = plot.Id, AdoptedStructureId = plot.Id });
                await Frames(5);
                _build.BuildStarter();
                await Frames(3);
                GD.Print($"PROBE roofs {_build.ProbeSetup()}");
                await Frames(3);
                _build.ProbeFlip();
                await Frames(2);
                for (var i = 0; i < 64; i++)
                {
                    Probe.Reset();
                    var t = Stopwatch.StartNew();
                    var form = _build.ProbeFlip();
                    var took = t.Elapsed.TotalMilliseconds;
                    var parts = Probe.Text();
                    Probe.Reset();
                    t.Restart();
                    await Frames(1);
                    GD.Print($"EDIT {i} {took:0.0} {form} {parts} | frame {t.Elapsed.TotalMilliseconds:0.0} {Probe.Text()}");
                }
                GD.Print($"PROBE end, batches done {view.Batches.Done}");
            }
            catch (System.Exception error) { GD.Print($"PROBE failed: {error}"); }
            WayOut.Quit(GetTree(), 0);
        }
    }
}
''')
bp=g+'/src/Build/BuildPreview.cs'
sub(bp,'            if (_frame < 2) return;\n            var view = GetNode<LaneView>("LaneView");\n','            if (_frame < 2) return;\n            var view = GetNode<LaneView>("LaneView");\n            if (System.Environment.GetEnvironmentVariable("PROBE") == "late" && !view.Batches.Done && _frame < 6000) return;\n')
sub(bp,'        if (_script.Step()) return;\n','        if (System.Environment.GetEnvironmentVariable("PROBE") is "early" or "late") { if (!_probing) { _probing = true; ProbeRoof(System.Environment.GetEnvironmentVariable("PROBE") == "late"); } return; }\n        if (_script.Step()) return;\n')
sub(bp,'    bool _entered;\n','    bool _entered, _probing;\n')
parts={'ReleaseLane();':'release','Household.ClearLane();':'clearlane','Household.SyncEdit(model);':'house','SyncPlotOutline();':'outline','_lane?.Batches.Update(':'batches','if (_lane != null) BuiltinDrawing.ApplyAll(':'builtins','BuiltinDrawing.ApplyAll(':'builtins','ResumeSettles();':'settles','PaintRooms(message':'rooms','ApplyCut(force: true);':'cut','RefreshActiveSlip();':'slip','_hud.Paint();':'hud','Checklist = ':'checklist','BuildLife.BeginFacadeEdit(':'facade','if (message != null) Toast(':'toast','else RebuildCutCache();':'cutcache','if (!keep || Household.Replaced.Count != 0)':'front'}
seen=set()
for p in glob.glob(g+'/src/Build/BuildMode*.cs'):
    out=[]
    for l in open(p).read().split('\n'):
        t=l.strip()
        for k,n in parts.items():
            if t.startswith(k) and t.endswith(';'):
                e='else ' if t.startswith('else ') else ''
                l=l[:len(l)-len(l.lstrip())]+e+'{ var probed = Probe.Now; '+t[len(e):]+f' Probe.Add("{n}", probed); }}'; seen.add(n); break
        out.append(l)
    open(p,'w').write('\n'.join(out))
print('timed',sorted(seen))
b=g+'/src/View/LaneBatches.cs'
sub(b,'                Start(batch);\n','                { var probed = Hearth.Build.Probe.Now; Start(batch); Hearth.Build.Probe.Add("batch-start", probed); Hearth.Build.Probe.Note("start " + batch.Name); }\n')
sub(b,'if (ready != null) Finish(ready);','if (ready != null) { var probed = Hearth.Build.Probe.Now; Finish(ready); Hearth.Build.Probe.Add("batch-finish", probed); Hearth.Build.Probe.Note("finish " + ready.Name); }')
sub(b,'                using var arrays = node.Mesh.SurfaceGetArrays(i);\n','                var probed = Hearth.Build.Probe.Now;\n                using var arrays = node.Mesh.SurfaceGetArrays(i);\n                Hearth.Build.Probe.Add("batch-read", probed);\n')
import os
q=g+'/src/Build/BuildPreview.Gate.cs'
if os.path.exists(q):
    sub(q,'                var sw = System.Diagnostics.Stopwatch.StartNew();\n                _build.ToggleRoofForm();\n                sw.Stop();\n','                Probe.Reset();\n                var sw = System.Diagnostics.Stopwatch.StartNew();\n                _build.ToggleRoofForm();\n                sw.Stop();\n                GD.Print($"GATE {i} {sw.Elapsed.TotalMilliseconds:0.0} {Probe.Text()}");\n')
