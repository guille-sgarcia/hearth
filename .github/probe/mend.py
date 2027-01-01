# glass-in with the terrain branch's merging alone
import sys; g=sys.argv[1]
def sub(p,a,b):
    s=open(g+p).read(); assert s.count(a)==1,(p,a,s.count(a)); open(g+p,'w').write(s.replace(a,b))
L='/src/View/LaneBatches.cs'; B='/src/Build/BuildMode.cs'
sub(L,'string? viewed, string? near)\n    {\n        if (!_begun','string? viewed, string? near, bool merge = true)\n    {\n        if (!_begun')
sub(L,'        if (_waiting.Count > 0 || _flying > 0)\n        {\n            // Merged','        if (merge && (_waiting.Count > 0 || _flying > 0))\n        {\n            // Merged')
sub(B,'        // The lane is paused. Retire any batch containing a wall the editor just hid.\n        _lane?.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null);','        _lane?.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null, merge: false);')
sub(B,'            _lane.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null);\n','')
sub(B,'        ApplyCut(delta: (float)delta);\n','        ApplyCut(delta: (float)delta);\n        _lane?.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null, merge: _drew != Engine.GetProcessFrames());\n')
sub(B,'    void FinishSync(string? message)\n    {\n','    ulong _drew;\n    void FinishSync(string? message)\n    {\n        _drew = Engine.GetProcessFrames();\n')
