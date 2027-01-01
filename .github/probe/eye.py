p='game/src/Play/DrawnHouse.Tests.cs'; s=open(p).read()
a='''        if (_checked) return;
        _checked = true;
'''
assert s.count(a)==1
s=s.replace(a,a+'''        var wide = Geom.CityToLocal(_model!.CityAnchor, new Vec2(_view.Camera.GlobalPosition.X, _view.Camera.GlobalPosition.Z));
        GD.Print($"EYE natural {_view.Camera.GlobalPosition} local {wide.X:0.0},{wide.Z:0.0} bounds {_bounds}");
        if (System.Environment.GetEnvironmentVariable("BAND") == "1")
        {
            var c = Geom.LocalToCity(_model!.CityAnchor, new Vec2(7, 12));
            _view.Camera.GlobalPosition = new Vector3((float)c.X, 5.5f, (float)c.Z);
            GD.Print("EYE forced into the margin");
        }
'''); open(p,'w').write(s)
