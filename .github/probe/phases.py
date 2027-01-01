# phases.py TREE: prints how long each part of an edit takes (never committed).
import sys
q=sys.argv[1]+'/game/src/Build/BuildMode.cs'; s=open(q).read()
if 'PHASE' not in s:
    sig='    void Sync(string? message = null, string? pieceId = null)\n    {\n'
    assert sig in s
    s=s.replace(sig,'    static readonly System.Diagnostics.Stopwatch PHASE = System.Diagnostics.Stopwatch.StartNew(); static void Lap(string what) { GD.Print($"PHASE {what} {PHASE.Elapsed.TotalMilliseconds:0.0}"); PHASE.Restart(); }\n'+sig,1)
    def after(a,name):
        global s
        if a not in s: print('no',name); return
        s=s.replace(a,a+f' Lap("{name}");')
    after('HomePlots.Check(_session.Model, residents) : null;','check')
    after('            _patches = FieldTerrain.All(_world.Buildings.Values);','all')
    after('.Materials.Land?.Shape(_patches, _lane.Materials.Tufts, _lane.Materials.Flora);','land')
    after('        var covered = _session.Model.FloorFinishes.Count > 0;','original')
    after('Household.SyncEdit(model);','syncedit')
    after('Household.SyncGround(_session.Model);','syncground')
    after('_lane?.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null);','hide+batches')
    after('        if (message != null) Toast(message);','builtins')
    after('        PaintRooms(message != null && _lastRooms.Count > 0);','rooms')
    i=s.index('Lap("rooms");'); j=s.index('_hud.Paint();',i)+len('_hud.Paint();')
    s=s[:j]+' Lap("hud");'+s[j:]
    open(q,'w').write(s)
q=sys.argv[1]+'/game/src/Build/BuildMode.Tools.cs'; s=open(q).read()
if 'PHASE' not in s:
    a='        Sync(message, pieceId);\n        return true;'; assert a in s
    s=s.replace(a,'        Lap("apply");\n'+a)
    b='bool Commit(BuildingResult<HouseholdModel> result, string message, string? pieceId = null)\n    {\n'; assert b in s
    s=s.replace(b,b+'        PHASE.Restart();\n')
    open(q,'w').write(s)
