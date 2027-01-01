# rowsproof.py GAME : for the proof only: delay the saves, say when they come and what each click did; the step "sweep FROM TO STEP" opens the pause menu and clicks Save game with each delay
import sys,re
g=sys.argv[1]
def edit(p,pairs):
    s=open(g+p).read()
    for a,b in pairs:
        assert s.count(a)==1,(p,s.count(a),a); s=s.replace(a,b)
    open(g+p,'w').write(s)
p='/src/Menu/MenuLayer.Saves.cs'; s=open(g+p).read()
if 'internal static Action? Before;' not in s:
    s=s.replace('    int looks;\n','    int looks;\n    internal static Action? Before;\n    public bool Reading => shelf == null;\n',1)
    s=s.replace('                var all = slots.List','                Before?.Invoke();\n                var all = slots.List',1)
s=s.replace('        var mine = ++looks;\n','        var mine = ++looks; asked = Time.GetTicksMsec();\n',1).replace('    int looks;\n','    int looks; ulong asked;\n',1)
a='        shelf = found;\n        Shelved();\n'; assert s.count(a)==1
s=s.replace(a,'        string Save() => choices.GetChildren().OfType<Button>().FirstOrDefault((b) => b.Name == "Savegame") is { } b ? $"{b.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, b.Size)}" : "none";\n        var was = Save();\n'+a+'        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);\n        GD.Print($"PROOF the saves came {Time.GetTicksMsec() - asked} ms after they were asked for, frame {Engine.GetProcessFrames()}; Save game was at {was}, is at {Save()}");\n')
open(g+p,'w').write(s)
p='/src/Play/PlayScript.cs'; s=open(g+p).read()
m=re.compile(r'        Push\(MouseButton\.Left\);\n        await Frames\(2\);\n(        // .*\n)?        if \(button == null'); assert len(m.findall(s))==1
s=m.sub(lambda _: '''        string Rect() => button != null && IsInstanceValid(button) && button.IsInsideTree() ? $"{button.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, button.Size)}" : "gone";
        var (aimed, at0) = (Rect(), Engine.GetProcessFrames());
        Push(MouseButton.Left);
        await Frames(2);
        if (button != null && rest == "Savegame") GD.Print($"PROOF click {rest}: took {took}, pointer {_mouse}, button when pressed {aimed}, after {Rect()}, frame {at0}");
        Took = took;
        if (button == null''',s)
s=s.replace('            case "stall"','            case "stall"',1)
a='            case "wait" when rest is "seconds" or'; assert s.count(a)==1
s=s.replace(a,'''            case "late": { var ms = (int)Num(kind); Hearth.Menu.MenuLayer.Before = () => System.Threading.Thread.Sleep(ms); return null; }
            case "sweep":
            {
                var (lost, all) = (0, 0);
                for (var (ms, to, by) = (int.Parse(kind), int.Parse(rest.Split(' ')[0]), int.Parse(rest.Split(' ')[1])); ms <= to; ms += by)
                {
                    var late = ms;
                    Hearth.Menu.MenuLayer.Before = () => System.Threading.Thread.Sleep(late);
                    await Press("Escape");
                    var said = await Click("hud", "Savegame", true);
                    await Frames(20);
                    var open = Find("Page/Save") != null;
                    all++; if (!open) lost++;
                    GD.Print($"PROOF delay {ms}: step {(said == null ? "PASS" : "FAIL: " + said)}, took {Took}, Save page {(open ? "open" : "NOT OPEN")}");
                    await Frames(30);
                    for (var i = 0; i < 4 && Find("Savegame") != null; i++) { await Press("Escape"); await Frames(15); }
                    await Frames(30);
                }
                GD.Print($"PROOF {lost} of {all} clicks opened no page");
                return null;
            }
'''+a,1)
s=s.replace('    Vector2 _mouse;\n','    Vector2 _mouse;\n    bool Took;\n',1)
open(g+p,'w').write(s)

p='/src/Hud/GameHud.cs'; s=open(g+p).read()
a='            var top = popups.Latest;\n            if (top == duty.Root)'; assert s.count(a)==1
s=s.replace(a,'            var top = popups.Latest;\n            GD.Print($"PROOF the HUD took Escape: {top?.Name} {top?.GetType().Name}, card {card.Expanded}, duty {duty.Expanded}");\n            if (top == duty.Root)')
open(g+p,'w').write(s)
edit('/src/Menu/GameMenus.cs',[('is { } held) held.ReleaseFocus();','is { } held) { GD.Print($"PROOF Escape let go of {held.Name}"); held.ReleaseFocus(); }')])
