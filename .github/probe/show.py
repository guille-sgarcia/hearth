# The house named in SHOWBUILT stays standing after the test measured it (pictures only).
p='game/src/Play/Headroom.Tests.cs'; s=open(p).read()
a='            finally { house.Free(); }'; assert s.count(a)==1
s=s.replace(a,'''            finally { if (System.Environment.GetEnvironmentVariable("SHOWBUILT") == name) GD.Print("SHOWN " + name); else house.Free(); }''')
a='        foreach (var (name, model) in Built(models))\n        {\n'; assert s.count(a)==1
s=s.replace(a,a+'            if (System.Environment.GetEnvironmentVariable("SHOWBUILT") is { Length: > 0 } only && only != name) continue;\n')
open(p,'w').write(s)
s=open(p).read()
a='        foreach (var site in HomePlots.Sites)\n'; assert s.count(a)==1
s=s.replace(a,'''        {
            var lot = Sample.CreateHousehold("headroom", "alder-house");
            lot.AdoptedStructureId = "alder-house";
            yield return ("cottage with a shed", Must(Validate.TrySetStoryRoofForm(Must(StarterHome.Build(lot)), 0, "shed")));
        }
'''+a)
open(p,'w').write(s)
