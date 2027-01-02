using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Creator;

/// <summary>
/// The creator on its own, for screenshots (scenes/CreatorPreview.tscn). User args after <c>--</c>:
/// <list type="bullet">
/// <item><c>--shot=PATH</c> wait for the figure, save a PNG and quit.</item>
/// <item><c>--zone=body|face|hair|skin|makeup|clothes|extras|looks|story</c>, <c>--tab=</c> (e.g. eyes), <c>--framing=</c>.</item>
/// <item><c>--shuffle=SEED</c> shuffle the ticked parts once; <c>--library[=person|outfit|styled]</c> open the saved looks
/// (a few entries are saved first, in memory); <c>--members=N</c> household size (default 3); <c>--filters</c> open the filter panel.</item>
/// <item><c>--frames=N</c> frames to wait after the figure is shown (default 20).</item>
/// <item><c>--live=KEY:VALUE[,KEY:VALUE]</c> once the figure is on show, take these edits in place (a repaint, a
/// height, a live morph) as a drag would, then shoot; with <c>--exact</c> the same edits are cut as a new figure.</item>
/// <item><c>--suggest[=SEED]</c> write a suggested backstory for the first person (see the Story zone).</item>
/// <item><c>--pose=stand|walk|sit|lie</c> the pose on the stage.</item>
/// <item><c>--drawers=ZONE/TAB,ZONE/TAB</c> after the first still, one of each drawer with its picture tiles (PATH-ZONE-TAB.png).</item>
/// <item><c>--turns=DEG,DEG</c> after the first still, one more of the figure turned to each angle (PATH-DEG.png).</item>
/// <item><c>--sculpt</c> shape by hand on; <c>--hover=REGION|HOTSPOT</c> light a region (or a hotspot's chips) as the pointer would.</item>
/// <item><c>--text=1.3</c> letters that much larger; <c>--open=shuffle|add|leave</c> open the shuffle menu, the menu for one more person, or the question on leaving.</item>
/// <item><c>--picture=low|medium|high</c>; <c>--cost</c> what a frame costs at rest, walking and turning, then quit (no still).</item>
/// <item><c>--bench</c> time each kind of edit (rebuild against the fast path) and quit (<see cref="CreatorBench"/>).</item>
/// </list>
/// </summary>
public partial class CreatorPreview : Node
{
    CreatorLayer? layer;
    string? shot;
    int frames = 20, waited, guard;
    string? live, hover;
    bool exact;
    readonly Queue<int> turns = new();
    readonly Queue<string> drawers = new();
    int turned;
    string shotBase = "";

    static Dictionary<string, string> Args()
    {
        var args = new Dictionary<string, string>();
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            var s = a.TrimStart('-');
            var eq = s.IndexOf('=');
            if (eq < 0) args[s] = "";
            else args[s[..eq]] = s[(eq + 1)..];
        }
        return args;
    }

    static Member Fresh(string first, string family, string frame, double seed)
    {
        var look = CreatorDraft.FreshLook(frame, seed);
        var wearing = new Wearing { Occasion = "everyday", Outfit = look.Outfits["everyday"][0].Id };
        return new Member { AgentId = null, First = first, Family = family, Look = look, Wearing = wearing };
    }

    public override void _Ready()
    {
        var args = Args();
        args.TryGetValue("shot", out shot);
        args.TryGetValue("live", out live);
        costs = args.ContainsKey("cost");
        if (args.TryGetValue("picture", out var picture) && Hearth.View.PictureSettings.TryParse(picture, out var quality))
            new Hearth.View.PictureSettings { Quality = quality }.Apply(GetViewport(), new Godot.Environment(), null);
        if (args.TryGetValue("text", out var letters)) Hearth.Menu.Prefs.Now.TextSize = double.Parse(letters, System.Globalization.CultureInfo.InvariantCulture);
        shotBase = shot is { } sp && sp.EndsWith(".png") ? sp[..^4] : shot ?? "";
        if (args.TryGetValue("turns", out var many)) foreach (var t in many.Split(',')) turns.Enqueue(int.Parse(t));
        if (args.TryGetValue("drawers", out var named)) foreach (var d in named.Split(',')) drawers.Enqueue(d);
        args.TryGetValue("hover", out hover);
        exact = args.ContainsKey("exact");
        if (args.TryGetValue("frames", out var f)) frames = int.Parse(f);
        int n = args.TryGetValue("members", out var m) ? int.Parse(m) : 3;
        var people = new List<Member>
        {
            Fresh("Ada", "Marsh", "feminine", 11), Fresh("Tom", "Marsh", "masculine", 23), Fresh("Lily", "Marsh", "feminine", 37),
            Fresh("Sam", "Marsh", "masculine", 41), Fresh("Wilhelmina", "Marsh", "feminine", 53), Fresh("Noah", "Marsh", "masculine", 67),
            Fresh("Ines", "Marsh", "feminine", 71), Fresh("Otto", "Marsh", "masculine", 83),
        }.Take(Math.Clamp(n, 1, 8)).ToList();

        var memory = new Dictionary<string, string>();
        var store = new StorageStore(memory);
        if (args.ContainsKey("library"))
        {
            var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
            LookLibrary.SaveToLibrary(store, SavedLook.Person("Ada for the wedding", JsJson.CloneExact(people[0].Look), "Ada Marsh"), now);
            LookLibrary.SaveToLibrary(store, SavedLook.Person("Gran Edie", Fresh("Edie", "Marsh", "feminine", 77).Look, "Edie Marsh"), now.AddDays(2));
            LookLibrary.SaveToLibrary(store, SavedLook.Person("Uncle Pete", Fresh("Pete", "Marsh", "masculine", 91).Look, "Pete Marsh"), now.AddDays(5));
            var at = people[0].Wearing;
            LookLibrary.SaveToLibrary(store, SavedLook.OfOutfit("Everyday: Saturday", "everyday", OutfitPart.Of(LookProject.OutfitOf(people[0].Look, at))), now);
            LookLibrary.SaveToLibrary(store, SavedLook.OfStyled("Ada, style", LookLibrary.StyledFrom(people[0].Look, at)), now);
        }

        // A few neighbours on the lane, for the Story zone.
        var lane = new List<Hearth.Core.Sim.StoryPerson>
        {
            new("hugo", "Hugo", "Bell", "No. 4", 34, false), new("rosa", "Rosa", "Vance", "No. 7", 29, false),
            new("ines", "Ines", "Okafor", "No. 2", 62, false), new("theo", "Theo", "Lind", "No. 9", 31, false),
        };
        // (Theirs are nobody in the world: every picture comes from the draft.)
        var studio = new Hearth.Play.FaceStudio((_) => null);
        AddChild(studio);
        Hearth.Hud.Glass.Faces.Source = studio;
        layer = CreatorLayer.Open(this, people, 0, (_) => { GD.Print("creator: done"); return true; }, store, neighbours: lane);
        layer.Closed += (done) => { GD.Print($"creator closed ({(done ? "done" : "cancel")})"); if (shot == null) Leave(); };
        var shell = layer.Shell;
        Callable.From(() =>
        {
            var vm = shell.Vm!;
            if (args.TryGetValue("zone", out var zone)) shell.Run(vm.GoZone(zone));
            if (args.TryGetValue("tab", out var tab)) shell.Run(shell.Vm!.GoTab(tab));
            if (args.TryGetValue("framing", out var framing)) shell.Run(new VmAction { View = new ViewPatch { Framing = framing } });
            if (args.TryGetValue("shuffle", out var seed)) shell.Run(shell.Vm!.Shuffle.Run(double.Parse(seed)));
            if (args.TryGetValue("library", out var kind)) shell.ShowLibrary(kind == "" ? "person" : kind);
            if (args.ContainsKey("filters")) shell.OpenFilters();
            if (args.TryGetValue("open", out var what)) shell.OpenUp(what);
            if (args.TryGetValue("pose", out var pose)) shell.Stage.SetPose(pose);
            if (args.ContainsKey("sculpt")) shell.Run(new VmAction { View = new ViewPatch { Sculpt = true } });
            if (args.TryGetValue("suggest", out var story))
                shell.Run(new VmAction { Ops = new Op[] { new Op.Story(CreatorVM.SuggestStory(layer.Session.Draft(), 0, lane, story == "" ? 1 : double.Parse(story))) } });
            if (args.TryGetValue("bench", out var benchOnly)) { _ = Bench(layer.Session.Current().Render, benchOnly, args.TryGetValue("repeats", out var rep) ? int.Parse(rep) : 5); return; }
            if (args.ContainsKey("dump")) { GD.Print("DUMP " + Hearth.Core.Js.JsJson.Stringify(layer.Session.Current().Render)); Leave(); }
        }).CallDeferred();
    }

    async System.Threading.Tasks.Task Bench(Hearth.Core.Sim.Appearance look, string only, int repeats)
    {
        await CreatorBench.Run(this, look, repeats, only);
        Leave();
    }

    bool costs;

    /// <summary>Medians and the slowest of a hundred, over six seconds each: at rest, walking, and turned a little on every frame.</summary>
    async System.Threading.Tasks.Task Cost()
    {
        var (stage, tree) = (layer!.Shell.Stage, GetTree());
        async System.Threading.Tasks.Task For(double seconds, Action<double>? each = null, List<double[]>? into = null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (double had = 0; clock.Elapsed.TotalSeconds < seconds;)
            {
                await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                double now = clock.Elapsed.TotalMilliseconds, took = now - had;
                had = now;
                each?.Invoke(took / 1000);
                Rid window = GetViewport().GetViewportRid(), other = stage.GetViewportRid();
                // (A stage that was not drawn on this frame still tells what its last picture took.)
                var drawn = stage.RenderTargetUpdateMode != SubViewport.UpdateMode.Disabled;
                into?.Add([took, RenderingServer.ViewportGetMeasuredRenderTimeGpu(window) + (drawn ? RenderingServer.ViewportGetMeasuredRenderTimeGpu(other) : 0),
                    RenderingServer.ViewportGetMeasuredRenderTimeCpu(window) + (drawn ? RenderingServer.ViewportGetMeasuredRenderTimeCpu(other) : 0), Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000]);
            }
        }
        foreach (var rid in new[] { GetViewport().GetViewportRid(), stage.GetViewportRid() }) RenderingServer.ViewportSetMeasureRenderTime(rid, true);
        await For(6);
        foreach (var what in new[] { "rest", "walk", "turn" })
        {
            stage.SetPose(what == "walk" ? "walk" : "stand");
            await For(2);
            var all = new List<double[]>();
            await For(6, what == "turn" ? (dt) => stage.Turn(dt) : null, all);
            var line = "";
            foreach (var (name, i) in new[] { ("frame", 0), ("gpu", 1), ("render cpu", 2), ("process", 3) })
            {
                var row = all.Skip(1).Select((a) => a[i]).Order().ToList();
                line += $"  {name} {row.Average():0.00} mean {row[row.Count / 2]:0.00} p50 {row[row.Count * 99 / 100]:0.00} p99";
            }
            GD.Print($"COST {what}{line}  video {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1e6:0} MB, {all.Count} frames");
        }
        Leave();
    }

    public override void _Process(double delta)
    {
        if (costs && layer is { Shell.Stage: { Builds: > 0, Fitting: false } } && layer.Shell.Pictures.Idle) { costs = false; _ = Cost(); }
        if (shot == null || layer == null) return;
        var stage = layer.Shell.Stage;
        // A shot run always ends: give up on the figure after a while and take what is there.
        if (++guard > 3000) { Take(); return; }
        if (stage.Builds == 0 || stage.Fitting || stage.Settling) { waited = 0; return; }
        // (A still of the drawer waits for its picture tiles, up to the guard.)
        if (!layer.Shell.Pictures.Idle && guard < 2900) { waited = 0; return; }
        if (live != null && waited >= frames / 2)
        {
            var look = Hearth.Core.Sim.Appearance.FromRender(layer.Session.Current().Render.ToRender());
            foreach (var pair in live.Split(','))
            {
                var kv = pair.Split(':');
                look.Set(kv[0], double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : kv[1]);
            }
            live = null;
            if (exact) stage.Show(look);
            else GD.Print($"live edit in place: {stage.Preview(look)}");
            waited = 0;
            return;
        }
        if (hover != null && waited >= frames - 3) layer.Shell.HoverSpot(hover);
        if (++waited >= frames) Take();
    }

    /// <summary>Figures may still be cut on other threads, and the engine must not go from under them.</summary>
    void Leave(int code = 0)
    {
        WayOut.Begin();
        WayOut.Settle(() => true);
        WayOut.Quit(GetTree(), code);
    }

    void Take()
    {
        var path = shot!;
        shot = null;
        Image? image = null;
        if (DisplayServer.GetName() != "headless") image = GetViewport().GetTexture()?.GetImage();
        if (image == null) { GD.Print($"no image in this display mode: {path} not written"); Leave(); return; }
        var err = image.SavePng(path);
        GD.Print(err == Error.Ok ? $"saved {path}" : $"could not save {path}: {err}");
        if (err == Error.Ok && drawers.TryDequeue(out var next))
        {
            var at = next.Split('/');
            var shell = layer!.Shell;
            if (at[0] == "library") shell.ShowLibrary(at[1]);
            else
            {
                shell.Run(shell.Vm!.GoZone(at[0]));
                if (at.Length > 1) shell.Run(shell.Vm!.GoTab(at[1]));
            }
            shot = $"{shotBase}-{next.Replace('/', '-')}.png";
            waited = 0;
            guard = 0;
            return;
        }
        // (--turns: the same figure from its other sides, PATH-DEGREES.png.)
        if (err == Error.Ok && turns.TryDequeue(out var to))
        {
            layer!.Shell.Stage.Turn((to - turned) * Math.PI / 180);
            turned = to;
            shot = $"{shotBase}-{to}.png";
            waited = 0;
            guard = 0;
            return;
        }
        Leave(err == Error.Ok ? 0 : 1);
    }
}
