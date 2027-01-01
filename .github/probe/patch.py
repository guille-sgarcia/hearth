# Adds the edit clock to a tree's BuildScript (never committed): "mark:NAME" prints the longest frame since the last mark, and the frames over 30 ms.
import sys
p=sys.argv[1]+'/game/src/Build/BuildScript.cs'; s=open(p).read()
if 'MARKS(' in s: sys.exit()
s=s.replace('''    public bool Step()
    {
''','''    readonly System.Diagnostics.Stopwatch PROBE = System.Diagnostics.Stopwatch.StartNew(); readonly List<double> _frames = new();
    public bool Step()
    {
        _frames.Add(PROBE.Elapsed.TotalMilliseconds); PROBE.Restart();
''')
s=s.replace('''            case "tool": _build''','''            case "mark": GD.Print($"MARK {value} longest {_frames.Skip(1).DefaultIfEmpty().Max():0.0} over30 {_frames.Count(f => f > 30)} median {_frames.Order().ElementAt(_frames.Count / 2):0.00} mean {_frames.Skip(1).DefaultIfEmpty().Average():0.00} frames {_frames.Count} draws {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} first {string.Join(' ', _frames.Take(9).Select(f => f.ToString("0")))}"); _frames.Clear(); break;
            case "marks": _build.MARKS(400); break;
            case "undo": { var t = System.Diagnostics.Stopwatch.StartNew(); _build.Undo(); GD.Print($"DID undo {t.Elapsed.TotalMilliseconds:0.0}"); break; }
            case "redo": { var t = System.Diagnostics.Stopwatch.StartNew(); _build.Redo(); GD.Print($"DID redo {t.Elapsed.TotalMilliseconds:0.0}"); break; }
            case "tool": _build''')
open(p,'w').write(s)

p=sys.argv[1]+'/game/src/Build/BuildMode.cs'; s=open(p).read()
s=s.replace('    public bool CanUndo =>','    public void MARKS(double n) => BuildLife.RefundPurse(_world, n);\n    public bool CanUndo =>',1)
open(p,'w').write(s)
# Scenes for pictures: "plot" opens the alder plot, "hill:kind,x,z,r,h" shapes ground as an old save could.
p=sys.argv[1]+'/game/src/Build/BuildMode.cs'; s=open(p).read()
s=s.replace('    public bool CanUndo =>','''    public void PLOT() { var (w, c, l) = (_world, _playCamera, _lane); Exit(); GD.Print(HomePlots.Buy(w, "ash", "alder-house").Ok); Enter(w, c!, l, BuildLife.OpenHome(w, "alder-house").Value); }
    public void HILL(string[] v) { double N(int i) => double.Parse(v[i], System.Globalization.CultureInfo.InvariantCulture); var next = Model.CloneModel(_session.Model); next.Terrain = (next.Terrain ?? new()).Append(new TerrainPatch { Id = $"old{next.Terrain?.Count ?? 0}", Kind = v[0], X = N(1), Z = N(2), Radius = N(3), Height = N(4) }).ToList(); _session.Remember(); _session.Replace(next); Sync(); }
    public bool CanUndo =>''',1)
open(p,'w').write(s)
p=sys.argv[1]+'/game/src/Build/BuildScript.cs'; s=open(p).read()
s=s.replace('            case "marks":','            case "plot": _build.PLOT(); break;\n            case "hill": _build.HILL(value.Split(\',\')); break;\n            case "ground": _build.SetGround(value); break;\n            case "marks":',1)
open(p,'w').write(s)
# The lot rule is worked out as always and then let through: the scripted edits lie in the open field beside Ash.
p=sys.argv[1]+'/game/core/Sim/BuildLife.cs'; s=open(p).read()
a='    public static bool OutsideLot(HouseholdModel model, HouseholdModel? before = null)\n'; assert s.count(a)==1
s=s.replace(a,'    public static bool OutsideLot(HouseholdModel model, HouseholdModel? before = null) { OutsideLot0(model, before); return false; }\n    static bool OutsideLot0(HouseholdModel model, HouseholdModel? before = null)\n')
open(p,'w').write(s)
# FIXED set: the picture keeps its preset's own scale, whatever the frame rate.
p=sys.argv[1]+'/game/src/View/FrameKeeper.cs'; s=open(p).read()
a='if (!PictureSettings.Following) return;'; assert s.count(a)==1
open(p,'w').write(s.replace(a,'if (!PictureSettings.Following || System.Environment.GetEnvironmentVariable("FIXED") != null) return;'))
