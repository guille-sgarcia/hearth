# station.py TREE: with STATIONPROBE set, the police station gets a reflection probe like any other building.
import sys
p=sys.argv[1]+'/game/src/View/InteriorProbes.cs'; s=open(p).read()
i=s.index('    Color _last;'); j=s.rindex('    }\n',0,i)
s=s[:j]+'''        if (System.Environment.GetEnvironmentVariable("STATIONPROBE") is { Length: > 0 })
        {
            var at = Hearth.Core.Sim.Station.Site;
            float wide = (float)(at.MaxX - at.MinX), deep = (float)(at.MaxZ - at.MinZ);
            var probe = new ReflectionProbe
            {
                Name = "Probe_station", Size = new Vector3(wide + 0.16f, 2.84f, deep + 0.16f), BoxProjection = true, Interior = true,
                AmbientMode = ReflectionProbe.AmbientModeEnum.Color, UpdateMode = ReflectionProbe.UpdateModeEnum.Once, MaxDistance = Mathf.Max(wide, deep) + 2f,
                OriginOffset = new Vector3(0, 0.2f, 0), BlendDistance = 0.12f, Intensity = 0.8f, EnableShadows = true, CullMask = 0xFFFFF, AmbientColorEnergy = 1,
            };
            parent.AddChild(probe);
            probe.GlobalPosition = new Vector3((float)(at.MinX + at.MaxX) / 2, 1.3f, (float)(at.MinZ + at.MaxZ) / 2);
            _probes.Add(probe);
            GD.Print("STATIONPROBE on");
        }
'''+s[j:]
open(p,'w').write(s)
