using System; using System.Linq; using Hearth.Core.Sim; using Hearth.Core.Js; using Xunit;
namespace Hearth.Core.Tests.Sim;
[Collection("Walk field")]
public class ZzDebug {
  static string S(object? o) { if (o==null) return "-"; var t=JsJson.Stringify(o); return t[..Math.Min(230,t.Length)]; }
  [Fact] public void Go() {
    foreach (var spec in (Environment.GetEnvironmentVariable("ZZ")??"").Split(' ',StringSplitOptions.RemoveEmptyEntries)) { var p=spec.Split('/');
    var w=SituationsTests.Set(p[0], out var id); Director.Start(w,p[0],id); var c=Director.Waiting(w)!; Console.WriteLine($"ZZ0 {spec}: {Director.Answer(w,c.Id,p[1])}"); double last=-99; var n=0;
    SituationsTests.Until(w, 2.2, () => { var e=w.Life!.Story!.Errands.FirstOrDefault(); if (e==null) return true; if (Life.Now(w)-last<double.Parse(p[2])||Life.Now(w)<e.From-2) return false; last=Life.Now(w); n++;
      Console.WriteLine($"ZZ {spec} {n:000} d{w.Clock.Day} {Hearth.Core.Sim.Time.FormatClock(w.Clock.Minute)} [{e.Key} {e.At} met {e.Met} later {e.Later} until {e.Until-Life.Now(w):0}] " + string.Join(" | ", e.Who.Append(e.At.StartsWith("person:")?e.At[7..]:"").Distinct().Select(q=>w.Agents.FirstOrDefault(a=>a.Id==q)).Where(a=>a!=null).Select(a=>$"{a!.Id}{(a.Role=="player"?"*":"")} {a.X:0.0},{a.Z:0.0} s{a.Story} {a.Action?.Type} {a.Action?.Label}{a.Action?.Next?.Label} {a.Action?.ObjectId} wp{a.Action?.Waypoints?.Count} st{a.Action?.Stuck}"))); return false; });
    var past=w.Life!.Story!.Past.LastOrDefault(x=>x.Id==c.Id); Console.WriteLine($"ZZ9 {spec}: done {past?.Done} {past?.Line}"); }
  } }
