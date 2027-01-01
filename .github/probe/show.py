# The house named in SHOWBUILT stays standing after the test measured it (pictures only).
p='game/src/Play/Headroom.Tests.cs'; s=open(p).read()
a='            finally { house.Free(); }'; assert s.count(a)==1
s=s.replace(a,'''            finally { if (System.Environment.GetEnvironmentVariable("SHOWBUILT") == name) GD.Print("SHOWN " + name); else house.Free(); }''')
a='        foreach (var (name, model) in Built(models))\n        {\n'; assert s.count(a)==1
s=s.replace(a,a+'            if (System.Environment.GetEnvironmentVariable("SHOWBUILT") is { Length: > 0 } only && only != name) continue;\n')
open(p,'w').write(s)
