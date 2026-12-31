# Temporary: how long the crime part of a tick takes by itself.
p='game/core/Sim/Life/Life.cs'
s=open(p,encoding='utf-8').read(); a='        Crime.Tick(world, minute, halfHour);\n'; assert s.count(a)==1
s=s.replace(a,'        var began = System.Diagnostics.Stopwatch.GetTimestamp(); var gc = GC.CollectionCount(0);\n'+a+'        var took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds; COST += took; COUNT++; if (took > MOST && COUNT > 3000) MOST = took;\n        if (took > 8 && COUNT > 3000) Console.WriteLine($"OUT slow {took:0.0} ms gc {GC.CollectionCount(0) - gc} half {halfHour} minute {minute % 1440:0} plans {world.Life?.Crime?.Plans.Count(p => p.State != "over")} cases {world.Life?.Crime?.Cases.Count}");\n')
i=s.index('public static partial class Life'); j=s.index('{',i)+1
s=s[:j]+'\n    public static double COST, MOST; public static long COUNT;\n'+s[j:]
open(p,'w',encoding='utf-8').write(s)
for p in ('game/tests/Sim/CrimeMeasure.cs','game/tests/Sim/SmallMeasure.cs'):
    s=open(p,encoding='utf-8').read()
    k='Out($"busy ' if 'CrimeMeasure' in p else 'Out($"chance '
    assert s.count(k)==1
    s=s.replace(k,'Out($"cost {Life.COST / Life.COUNT * 1000:0.0} us per sim minute, most {Life.MOST:0.0} ms of {Life.COUNT}");\n            '+k)
    open(p,'w',encoding='utf-8').write(s)
