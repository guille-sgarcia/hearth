using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.People.LookData;
using PlayWardrobe = Hearth.Core.Sim.Look.PlayWardrobe;

namespace Hearth.People;

/// <summary>
/// Figures on a plain backdrop, like the web studio.html. Command line (after <c>--</c>):
/// <list type="bullet">
/// <item><c>--shot=PATH</c> render a few frames, save a PNG and quit.</item>
/// <item><c>--pose=idle|walk|sit|sleep|talk|work</c>, <c>--phase=</c>, <c>--manner=0..3</c>.</item>
/// <item><c>--view=front|three|side|back|face</c> where the camera stands; <c>--zoom=</c>; <c>--spacing=</c> metres between figures.</item>
/// <item><c>--set=key:value,...</c> slider or style changes on every figure; <c>--only=N</c> one figure of the row.</item>
/// <item><c>--variants=key:value,...;key:value,...</c> one figure of the first look per variant.</item>
/// <item><c>--views=NAME:YAW:RISE:DIST:X:Y:Z;...</c> more stills of the same figures from these places (PATH-NAME.png).</item>
/// <item><c>--express=smile:0.6,jaw:0.3</c>, <c>--live</c> to animate instead of holding the still.</item>
/// <item><c>--age=0,0.3,1</c> how old each figure looks, in turn; <c>--light=sun|shade|lamp</c> what lights them.</item>
/// <item><c>--blinks=SECONDS</c> steps the first figure that long at 60 a second and prints what its eyelids did.</item>
/// <item><c>--lods=off</c> the full cut at any distance; <c>--tier=1|2</c> that lighter copy from any distance.</item>
/// <item><c>--motion=NAME[,NAME...]</c> film a scripted motion (<see cref="MotionScript"/>: walk, run, sit, stairs, lie, wind...)
/// into one contact sheet: a row per motion, <c>--cols=</c> pictures across it. Every figure of the row does it. Use <c>--view=</c>, <c>--yaw=</c>, <c>--zoom=</c>.</item>
/// </list>
/// </summary>
public partial class Studio : Node3D
{
    string? _shot;
    int _frames;
    readonly List<Person> _people = new();
    readonly List<float> _startX = new();
    /// <summary>Frames before the shot (--frames=). A live walk reaches the origin at the shot: run with --fixed-fps 30.</summary>
    int _shotFrames = 12;
    Camera3D _camera = null!;
    // --motion: the motions still to film, the one in hand, its clock and its pictures so far.
    List<MotionScript> _film = new();
    readonly List<Image> _pictures = new();
    int _reel, _cols = 8;
    float _filmTime;
    bool _drawn;
    Vector3 _eye, _aim;
    readonly List<Node3D> _props = new();
    bool _live;
    float _t;
    PoseKind _pose = PoseKind.Idle;
    int _sheet, _sheetStep = 4, _sheetIndex;
    float _speed = 1.3f;
    string? _clip, _lookAt;
    bool _talk;

    /// <summary>A row of one look with one key varied: --row=hair (every hairstyle), --row=tops, --row=shoes.</summary>
    public static List<Appearance> Rows(string which)
    {
        var a = Row();
        Appearance Fem(int i) => a[i % 2 == 0 ? 0 : 2].Clone();
        var list = new List<Appearance>();
        switch (which)
        {
            case "wardrobe":
                for (int i = 0; i < PlayWardrobe.Collection.Length; i++)
                {
                    var flat = new Hearth.Core.Sim.Appearance { Frame = i is 1 or 4 or 5 or 7 or 8 or 9 or 11 ? "masculine" : "feminine" };
                    PlayWardrobe.Collection[i].Dress(flat);
                    flat.Hair = new[] { "waves", "sidepart", "bob", "curls", "crop", "pony", "tie", "buzz", "bald", "crop", "long", "curls" }[i];
                    var draw = Drawn(flat, stage: i is 4 or 8 ? "elder" : "adult");
                    if (i is 2 or 5 or 9) draw.SetExtra("years", i == 2 ? 6 : i == 5 ? 16 : 9);
                    list.Add(draw);
                }
                break;
            case "hair":
                string[] styles = Hearth.Core.Sim.Appearances.HAIR_STYLES;
                for (int i = 0; i < styles.Length; i++)
                {
                    var l = i >= 6 ? a[1].Clone() : Fem(i);
                    l.Hair = styles[i];
                    if (i >= 10) { l.HairColor = "#38271e"; l.Skin = "#835233"; }
                    list.Add(l);
                }
                break;
            case "cuts":
                foreach (int person in new[] { 0, 1 })
                    foreach (string cut in new[] { "skinny", "straight", "wide" })
                    {
                        var l = a[person].Clone();
                        l.TopStyle = "tee";
                        l.BottomStyle = "trousers";
                        l.Bottom = "#826452";
                        l.SetExtra("bottomCut", cut);
                        list.Add(l);
                    }
                break;
            case "tops":
                // Every top: the masculine frame wears the shirt, the hoodie and the sweater.
                (string style, string top, string accent, string belt, int who)[] tops =
                [
                    ("tee", "#f2a7c0", "#f4f1ec", "brown", 0), ("tank", "#3f8a5c", "#f4f1ec", "none", 2), ("sweater", "#8a5a3c", "#f4f1ec", "none", 1),
                    ("croptop", "#c8202c", "#f4f1ec", "pink", 0), ("cardigan", "#e8d9b0", "#5a7a9a", "none", 2), ("collar", "#dfe8f2", "#2a3a5a", "black", 1),
                    ("hoodie", "#5a6a7a", "#f4f1ec", "none", 1), ("dress", "#2f6f8f", "#f4f1ec", "none", 0),
                ];
                foreach (var (styleName, top, accent, belt, who) in tops)
                {
                    var l = a[who].Clone();
                    l.TopStyle = styleName; l.Top = top; l.TopAccent = accent; l.Belt = belt;
                    if (styleName == "croptop") l.BottomStyle = "jeans";
                    list.Add(l);
                }
                break;
            case "faces":
            {
                // Makeup styles, brows, glasses and jewellery, close up.
                (int who, string set)[] faces =
                [
                    (0, "necklace=pendant,earrings=studs"),
                    (2, "linerStyle=wing,shadowStyle=smoky,shadowAmount=0.8,shadowColor=#6a4a6a,blushColor=#e06a7a,glasses=cat,earrings=hoops,necklace=pearls,browShape=arched"),
                    (1, "glasses=rect,browShape=full"),
                    (0, "skin=#5a3524,linerStyle=graphic,linerColor=#2a5a9a,shadowStyle=cut,shadowAmount=0.7,shadowColor=#c8902a,glasses=aviator,lensShade=0.5,necklace=chain"),
                ];
                foreach (var (who, set) in faces)
                {
                    var l = a[who].Clone();
                    foreach (var kv in set.Split(','))
                    {
                        var kvp = kv.Split('=');
                        var prop = typeof(Appearance).GetProperty(char.ToUpperInvariant(kvp[0][0]) + kvp[0][1..]);
                        if (prop is not null && prop.PropertyType == typeof(string)) prop.SetValue(l, kvp[1]);
                        else if (double.TryParse(kvp[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var num)) l.SetExtra(kvp[0], num);
                        else l.SetExtra(kvp[0], kvp[1]);
                    }
                    list.Add(l);
                }
                break;
            }
            case "ages":
                // One family's worth of growing up: the same two people young, and grown at the end.
                foreach (var (age, who) in new[] { (5, 0), (7, 1), (9, 2), (11, 0), (13, 1), (15, 2), (17, 0), (30, 1) })
                {
                    var l = a[who].Clone();
                    l.SetExtra(Hearth.Core.Sim.Look.YoungLook.YEARS, age);
                    list.Add(l);
                }
                break;
            case "family":
                // A pair with a child of school age between them (with --held=baby,, the first has a little one in arms).
                foreach (var (age, who) in new[] { (30, 0), (8, 2), (33, 1) })
                {
                    var l = a[who].Clone();
                    l.SetExtra(Hearth.Core.Sim.Look.YoungLook.YEARS, age);
                    list.Add(l);
                }
                break;
            case "shoes":
                foreach (var (shoeStyle, color, bottom) in new[] { ("sneakers", "#f4f1ec", "jeans"), ("boots", "#5a3a22", "skirt"), ("flats", "#c8202c", "trousers"), ("heels", "#1c1a1c", "mini"), ("heels", "#c8202c", "skirt") })
                {
                    var l = a[0].Clone();
                    l.ShoeStyle = shoeStyle; l.Shoes = color; l.BottomStyle = bottom;
                    list.Add(l);
                }
                break;
            default:
                return a;
        }
        return list;
    }

    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>A resident's look as play hands it over (LookBridge, which is not here: the motion tools build this file too).</summary>
    static Appearance Drawn(Hearth.Core.Sim.Appearance look, string? id = null, string? stage = null)
    {
        var render = look.ToRender(); var flat = new Dictionary<string, object>();
        foreach (var key in render.Keys) flat[key] = render[key];
        return Individual.Known(Appearance.FromJson(System.Text.Json.JsonSerializer.Serialize(flat)), id, stage);
    }

    /// <summary>The lane's residents by id, each with the face and years they are drawn with in play.</summary>
    static List<Appearance> Residents(string[] ids)
    {
        var world = Hearth.Core.Sim.Worlds.CreateLane(7);
        var agents = world.Agents;
        // (ID@YEARS: them at that age.)
        return ids.Select(id =>
        {
            var part = id.Split('@'); var a = agents.First(a => a.Id == part[0]);
            if (part.Length == 1) return Drawn(a.Appearance, a.Id, Hearth.Core.Sim.LifeStages.Drawn(a));
            var young = Drawn(a.Appearance, a.Id); young.SetExtra(Hearth.Core.Sim.Look.YoungLook.YEARS, F(part[1])); return young;
        }).ToList();
    }

    /// <summary>People made up as the creator's dice make them, one after another (<c>--made=N[@FROM]</c>).</summary>
    static List<Appearance> Made(string ask)
    {
        var part = ask.Split('@'); int from = part.Length > 1 ? int.Parse(part[1]) : 0;
        return Enumerable.Range(from, int.Parse(part[0])).Select(i => Worn(MadeUp(i))).ToList();
    }
    static Hearth.Core.Sim.Look.LookV2 MadeUp(int i)
    {
        var frame = i % 2 == 0 ? "feminine" : "masculine";
        var look = Hearth.Core.Sim.Look.LookRandom.RandomLook(Hearth.Core.Sim.Look.LookData.CATALOGUE, new Hearth.Core.Sim.Look.RngStream((uint)(7001 + i * 97)).Next, frame);
        look = Hearth.Core.Sim.Look.Natural.Settle(look, $"studio-{i}"); look.Person.Head = Hearth.Core.Sim.Look.Heads.New($"studio-{i}", frame);
        return look;
    }
    static Appearance Worn(Hearth.Core.Sim.Look.LookV2 look, float years = 0)
    {
        var worn = Drawn(Hearth.Core.Sim.Look.LookProject.WornLook(look, new Hearth.Core.Sim.Look.Wearing { Occasion = "everyday", Outfit = look.Outfits["everyday"][0].Id }, Hearth.Core.Sim.Look.LookData.CATALOGUE), null, years > 0 ? null : "adult");
        if (years > 0) worn.SetExtra(Hearth.Core.Sim.Look.YoungLook.YEARS, years);
        return worn;
    }
    /// <summary>Two made-up parents and two of their children, the younger seven and the elder thirteen (<c>--family=N</c>).</summary>
    static List<Appearance> FamilyOf(int n)
    {
        var (a, b) = (MadeUp(n * 2), MadeUp(n * 2 + 1));
        Appearance Child(string frame, float years)
        {
            var kid = Hearth.Core.Sim.Look.Genetics.ChildOf(a.Person, b.Person, Hearth.Core.Sim.Look.LookData.CATALOGUE, new Hearth.Core.Sim.Look.RngStream((uint)(500 + n + years)).Next, frame);
            kid.Person.Head = Hearth.Core.Sim.Look.Heads.Child(a.Person.Head!, b.Person.Head!, $"kid-{n}-{years}", frame, true);
            return Worn(kid, years);
        }
        return [Worn(a), Worn(b), Child("feminine", 7), Child("masculine", 13)];
    }

    public static List<Appearance> Row()
    {
        var a = new Appearance { Frame = "feminine", Hair = "long", HairColor = "#3a2619", Skin = "#e2ab85", TopStyle = "tee", Top = "#f2a7c0", BottomStyle = "jeans", Bottom = "#4a5a7a", ShoeStyle = "sneakers", Shoes = "#f4f1ec" };
        var b = new Appearance { Frame = "masculine", Hair = "crop", HairColor = "#17120f", Skin = "#94603c", Eye = "#4a2c17", TopStyle = "tee", Top = "#3f8a5c", BottomStyle = "shorts", Bottom = "#8a7a66", ShoeStyle = "sneakers", Shoes = "#1f1d22", Blush = 0.1, LipTint = 0.05, Liner = 0.1, Weight = 0.5, Muscle = 0.55 };
        var c = new Appearance { Frame = "feminine", Hair = "bob", HairColor = "#b5522a", Skin = "#f6d7c3", Eye = "#4f7fae", TopStyle = "tee", Top = "#f0c94a", BottomStyle = "trousers", Bottom = "#2c3e6b", ShoeStyle = "sneakers", Shoes = "#c8202c", Freckles = 0.6, Height = 0.4 };
        return [a, b, c];
    }

    public override void _Ready()
    {
        try { Setup(); }
        catch (Exception e)
        {
            // A shot run must always end: a failed build quits with an error instead of hanging.
            GD.PrintErr($"studio setup failed: {e}");
            if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--shot"))) { _shot = null; WayOut.Quit(GetTree(), 1); }
            else throw;
        }
    }

    void Setup()
    {
        var args = new Dictionary<string, string>();
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var s = arg.TrimStart('-');
            int eq = s.IndexOf('=');
            if (eq < 0) args[s] = "1"; else args[s[..eq]] = s[(eq + 1)..];
        }
        args.TryGetValue("shot", out _shot);
        _shotPath = _shot;
        if (args.TryGetValue("frames", out var frames)) _shotFrames = int.Parse(frames);
        _live = args.TryGetValue("live", out var liveArg) && !liveArg.Contains('@');
        // --sheet=N,STEP: N shots, STEP frames apart (path gets -00, -01...), for a contact sheet of motion.
        if (args.TryGetValue("sheet", out var sheet) && sheet.Split(',') is [var sn, var ss]) { _sheet = int.Parse(sn); _sheetStep = int.Parse(ss); }
        if (args.TryGetValue("speed", out var sp)) _speed = F(sp);
        args.TryGetValue("clip", out _clip);
        args.TryGetValue("emotion", out var emotion);
        args.TryGetValue("look", out _lookAt);
        _talk = args.ContainsKey("talk");
        if (args.TryGetValue("pose", out var pose)) _pose = Enum.Parse<PoseKind>(pose, true);
        float phase = args.TryGetValue("phase", out var ph) ? F(ph) : 0.6f;
        int manner = args.TryGetValue("manner", out var mn) ? int.Parse(mn) : 0;
        string view = args.TryGetValue("view", out var v) ? v : "front";
        float zoom = args.TryGetValue("zoom", out var z) ? F(z) : 1;

        FigureMesh.NoLods = args.TryGetValue("lods", out var lods) && lods == "off";
        FigureShade.Off = args.TryGetValue("shades", out var shades) && shades == "off";
        if (args.TryGetValue("tier", out var tier)) Figure.Shown = int.Parse(tier);
        Backdrop(args.GetValueOrDefault("light", "studio"));
        HumanAsset.Load();
        SkinRelief.Wait = true;
        var looks = args.TryGetValue("row", out var row) ? Rows(row) : Row();
        // --who=mira,jonah: the lane's own residents, as the game draws them.
        if (args.TryGetValue("who", out var who)) looks = Residents(who.Split(','));
        if (args.TryGetValue("made", out var made)) looks = Made(made);
        if (args.TryGetValue("family", out var family)) looks = FamilyOf(int.Parse(family));
        if (args.TryGetValue("only", out var only)) looks = [looks[int.Parse(only)]];
        // --variants=k:v,k:v;k:v: one figure of the first look per variant, each with its own changes.
        if (args.TryGetValue("variants", out var variants))
            looks = variants.Split(';').Select(v => { var l = looks[0].Clone(); Apply(l, v); return l; }).ToList();
        // --emotions=a,b,c: one figure per emotion (the row's looks taken in turn), each wearing that face.
        string[]? emotions = args.TryGetValue("emotions", out var em) ? em.Split(',') : null;
        if (emotions is not null) looks = emotions.Select((_, i) => looks[i % looks.Count].Clone()).ToList();
        if (args.TryGetValue("set", out var set))
            foreach (var look in looks) Apply(look, set);
        // (years:N on a look draws it at that age.)
        looks = looks.Select(Growth.AsYoung).ToList();
        if (args.TryGetValue("age", out var ages)) for (int i = 0; i < looks.Count; i++) { var each = ages.Split(','); looks[i].SetExtra("aged", F(each[i % each.Length])); }
        float spacing = args.TryGetValue("spacing", out var apart) ? F(apart) : view is "heads" or "feet" ? 0.42f : 0.75f;
        for (int i = 0; i < looks.Count; i++)
        {
            // (--packed: as people in play are built, their meshes' arrays kept packed.)
            Person p;
            if (args.ContainsKey("packed")) using (MeshSource.Packing()) p = Person.Build(looks[i]);
            else p = Person.Build(looks[i]);
            GD.Print($"figure {i} ({looks[i].Frame}, {looks[i].Hair}) built in {Figure.LastBuild["total"]} ms: {string.Join(", ", Figure.LastBuild)}");
            if (args.ContainsKey("stages")) foreach (var (piece, count) in p.Figure!.Counts()) GD.Print($"  {piece}: {count}");
            if (args.ContainsKey("stages")) GD.Print("  stages (summed over threads): " + Prof.Report());
            if (args.ContainsKey("stages")) GD.Print("  so far, " + FigureMesh.Held);
            p.Frozen = !_live;
            p.Phase = phase + i * 0.9f;
            p.Manner = manner;
            p.SetPose(_pose, 0);
            if (emotions is not null) emotion = emotions[i];
            if (emotion is not null)
            {
                var ep = emotion.Split(':');
                // (Also "act-focus", "act-laugh": the faces of what people do, over an easy one.)
                p.Mood = ep[0].StartsWith("act-") && Hearth.Anim.ActFaces.For(ep[0][4..]) is { } acting ? Hearth.Anim.FaceMap.For("content", 0.3f).Over(acting, 1) : Hearth.Anim.FaceMap.For(ep[0], ep.Length > 1 ? F(ep[1]) : 1);
            }
            p.Talking = p.Speaking = _talk;
            p.Position = new Vector3((i - (looks.Count - 1) / 2f) * spacing, 0, 0);
            if (_pose == PoseKind.Sit) AddChild(Bench(p.Position, p.SeatHeight));
            if (_pose == PoseKind.Sleep) AddChild(Bed(p.Position, p.BedHeight));
            if (args.TryGetValue("ground", out var ground)) AddChild(Uneven(p, ground));
            AddChild(p);
            // --held=book,plate,groceries: what each figure has in hand, in turn.
            if (args.TryGetValue("held", out var held)) { var items = held.Split(','); p.HeldOwner = args.GetValueOrDefault("held-owners")?.Split(',') is { } owners ? owners[i % owners.Length] : $"studio-{i}"; p.Held = items[i % items.Length]; }
            p.MoveTo(p.Position.X, _live && _pose == PoseKind.Walk ? -_speed * _shotFrames / 30f : p.Position.Z, 0);
            if (args.TryGetValue("express", out var ex))
                foreach (var kv in ex.Split(','))
                {
                    var parts = kv.Split(':');
                    p.Express(parts[0], F(parts[1]));
                }
            if (view == "play") p.Afar = 0.75f;
            _people.Add(p);
            _startX.Add(p.Position.X);
        }

        if (args.TryGetValue("blinks", out var blinks)) Blinks(_people[0], F(blinks));
        if (args.ContainsKey("stages"))
        {
            // What the surfaces take on the card.
            var face = FacePaint.Paint(_people[0].Figure.Person);
            GD.Print($"surfaces: a face {face.Bytes / 1024} KB, the patterns everyone shares {Surfaces.SurfaceMaps.Bytes / 1024} KB");
        }
        _camera = new Camera3D { Name = "Camera", Fov = 30, Current = true };
        AddChild(_camera);
        float width = Math.Max(1, looks.Count) * spacing;
        float dist = (2.4f + width * 1.1f) / zoom;
        float yaw = view switch { "three" => 0.6f, "side" => MathF.PI / 2, "back" => MathF.PI, _ => 0 };
        var focus = new Vector3(0, _pose == PoseKind.Sit ? 0.7f : _pose == PoseKind.Sleep ? 0.55f : 0.88f, _pose == PoseKind.Sleep ? -0.1f : 0);
        float rise = 0.12f;
        if (view == "heads") { focus = new Vector3(0, 1.4f, 0); dist = (0.7f + width * 1.12f) / zoom; yaw = 0.3f; rise = 0.04f; }
        if (view == "head") { focus = new Vector3(_people[0].Position.X, 1.5f, 0); dist = 1.3f / zoom; yaw = 0.75f; }
        if (view == "face") { focus = new Vector3(_people[0].Position.X, 1.52f, 0); dist = 0.75f / zoom; }
        if (view == "feet") { focus = new Vector3(_people.Count > 1 ? 0 : _people[0].Position.X, 0.1f, 0); dist = (0.7f + (_people.Count > 1 ? width * 0.9f : 0)) / zoom; yaw = 0.6f; rise = 0.25f; }
        // The three distances a style is judged at: a portrait, two people talking (closed in), and the camera the game opens with.
        if (view == "portrait") { focus = new Vector3(0, 1.45f, 0); dist = 0.55f + width * 0.95f; dist /= zoom; yaw = 0.35f; rise = 0.06f; }
        if (view == "talk") { _camera.Fov = 50; focus = new Vector3(0, 1.15f, 0); dist = 2.9f / zoom; yaw = 0.3f; rise = 0.16f; }
        if (view == "play") { _camera.Fov = 50; focus = new Vector3(0, 1f, 0); dist = 6.2f * MathF.Cos(0.62f) / zoom; yaw = 0.4f; rise = MathF.Tan(0.62f); }
        if (args.TryGetValue("focusy", out var fy)) focus.Y = float.Parse(fy, CultureInfo.InvariantCulture);
        if (args.TryGetValue("yaw", out var yawArg)) yaw = float.Parse(yawArg, System.Globalization.CultureInfo.InvariantCulture);
        if (args.TryGetValue("rise", out var riseArg)) rise = F(riseArg);
        _camera.Position = focus + new Vector3(MathF.Sin(yaw) * dist, rise * dist, MathF.Cos(yaw) * dist);
        _camera.LookAt(focus, Vector3.Up);
        _eye = _camera.Position - focus; _aim = focus;
        if (args.TryGetValue("cols", out var cols)) _cols = int.Parse(cols);
        if (args.TryGetValue("motion", out var motion))
        {
            // (Also "act cook", "do stir", "shot taste": what people do, see MotionScript.Find. With ; between names, for some have commas.)
            _film = motion.Split(motion.Contains(';') ? ';' : ',').Select(MotionScript.Find).ToList();
            foreach (var p in _people) p.Frozen = false;
            NextReel();
        }
        // --pair=hug,kiss: the first two figures at each touch (PairActs), a row of pictures each; --apart=1.1 metres they start from.
        if (args.TryGetValue("pair", out var pair))
        {
            _pairs = pair.Split(',').Select(name => Hearth.Anim.PairActs.For(name) ?? throw new ArgumentException($"no touch {name}")).ToList();
            if (args.TryGetValue("apart", out var ap)) _apart = F(ap);
            _film = _pairs.Select(act => new MotionScript { Name = act.Id, Seconds = act.In + act.Seconds + act.Out + 0.6f, From = 0.15f, To = act.In + act.Seconds + act.Out + 0.3f, Seat = act.Beside ? 0.46f : null, Drive = (_, _) => { } }).ToList();
            if (args.TryGetValue("span", out var span)) foreach (var m in _film) (m.From, m.To) = (F(span.Split(',')[0]), F(span.Split(',')[1]));
            foreach (var p in _people) p.Frozen = false;
            for (int i = 0; i < _startX.Count; i++) _startX[i] = 0;
            NextReel();
        }
        // --bed=res://...glb: the first person sits on that bed, lies down in it under its own duvet, and gets up again (with --cols).
        if (args.TryGetValue("bed", out var bedPath))
        {
            var bed = GD.Load<PackedScene>(bedPath).Instantiate<Node3D>();
            AddChild(bed);
            _made = MadeBed.Of(bed);
            GD.Print($"bed: {_made?.Shape}, cover {(_made?.Duvet is { } d ? $"{d.Top:0.00}, {d.Long:0.00} m long" : "none")}");
            if (_made is null) { WayOut.Quit(GetTree(), 1); return; }
            _film = new() { MotionScript.InBed(_made.Shape, 0, 4) };
            _people[0].Frozen = false;
            NextReel();
        }
        // --live=KEY:VALUE@TIME: that change of the look, taken while the film runs (a drag in the creator).
        if (args.TryGetValue("live", out var change) && change.Contains('@')) { _change = change.Split('@')[0]; _changeAt = F(change.Split('@')[1]); _changed = looks[0].Clone(); Apply(_changed, _change); foreach (var p in _people) p.Figure!.WarmLive(); }
        _review = args.ContainsKey("review");
        _facesSheet = args.ContainsKey("faces-sheet");
        _groom = args.ContainsKey("groom");
        // --views=NAME:YAW:RISE:DIST:X:Y:Z;...: more stills of the same figures after the first, each from its own place.
        if (args.TryGetValue("views", out var views))
            foreach (var spec in views.Split(';'))
            {
                var part = spec.Split(':');
                _views.Enqueue((part[0], part[1..].Select(F).ToArray()));
            }
    }

    /// <summary>--review: a portrait of each figure, then all of them at talking distance and as the game's camera opens, one still each.</summary>
    void Review()
    {
        for (int i = 0; i < _people.Count; i++)
        {
            var at = _people[i].HeadWorld;
            _views.Enqueue(($"p{i}", [0.42f, 0.04f, 1.02f, at.X, at.Y - 0.035f, at.Z, 30]));
        }
        _views.Enqueue(("talk", [0.3f, 0.16f, 2.9f, 0, 1.15f, 0, 50]));
        _views.Enqueue(("play", [0.4f, MathF.Tan(0.62f), 6.2f * MathF.Cos(0.62f), 0, 1, 0, 50]));
        if (OS.GetCmdlineUserArgs().Contains("--steep"))
            _views.Enqueue(("steep", [0.4f, MathF.Tan(Steep), 6.2f * MathF.Cos(Steep), 0, 1, 0, 50]));
    }

    /// <summary>--faces-sheet: every figure's face, from the front and at three quarters, at rest and smiling, and the smile from the side: one still each (n0f, n0q, s0f, s0p...).</summary>
    void FacesSheet()
    {
        foreach (var look in new[] { "n", "s" })
            for (int i = 0; i < _people.Count; i++)
            {
                var at = _people[i].HeadWorld;
                // (A child's head is nearer its neck and smaller: the same share of the picture for everyone.)
                float size = _people[i].Figure.Plan.Marks.Scale * (_people[i].Figure.Plan.Marks.Crown - _people[i].Figure.Plan.Marks.HeadPivot.Y) / 0.27f;
                foreach (var (name, yaw) in new[] { ("f", 0f), ("q", 0.72f), ("p", 1.45f), ("b", 2.7f) })
                    if (name != "b" || look == "s") _views.Enqueue(($"{look}{i}{name}", [yaw, 0.02f, 1.22f * size, at.X, at.Y - 0.012f * size, at.Z - 0.02f, 24, look == "s" ? 1 : 0]));
            }
    }

    const float Steep = 50 * MathF.PI / 180;
    bool _review, _facesSheet, _groom;
    List<Hearth.Anim.PairAct>? _pairs;
    float _apart = 1.1f;
    Touch? _touch;

    /// <summary>One sixtieth of a second of two people at a touch.</summary>
    void FilmPair(Hearth.Anim.PairAct act)
    {
        const float dt = 1 / 60f;
        Person a = _people[0], b = _people[1];
        var kind = act.Beside ? PoseKind.Sit : PoseKind.Idle;
        float off = act.Beside ? 0.36f : _apart / 2;
        // (Beside: the other on the lead's left; both face the camera.)
        Vector2 ha = act.Beside ? new(-off, 0) : new(-off, 0), hb = new(off, 0);
        float ya = act.Beside ? 0 : MathF.PI / 2, yb = act.Beside ? 0 : -MathF.PI / 2;
        if (_filmTime < 1e-4f) { _touch?.Release(); _touch = null; foreach (var p in new[] { a, b }) { p.Mood = Hearth.Anim.FaceMap.For("content", 0.3f); p.Puppet.Ground = (_, _) => 0; p.Puppet.Grown = Growth.Grown(p.Look); p.SetPose(kind, 0); p.Motion.Primed = false; } }
        if (_touch is null && _filmTime >= 0.3f && _filmTime < 0.4f) _touch = new Touch(act, a.Puppet, b.Puppet);
        if (_touch is { } t)
        {
            t.Step(dt);
            if (t.Done) { t.Release(); _touch = null; }
        }
        foreach (var (p, home, yaw, other) in new[] { (a, ha, ya, hb), (b, hb, yb, ha) })
        {
            var (at, turn, rise, pose) = (home, yaw, 0f, kind);
            if (_touch is { } on)
            {
                (at, turn) = on.Place(p.Puppet, home, yaw, other);
                var (r, sat, seat) = on.Carried(p.Puppet);
                rise = r; if (sat) { pose = PoseKind.Sit; p.SeatHeight = seat; }
                p.LookTarget = on.Mien(p.Puppet).Look;
            }
            else p.LookTarget = null;
            float floor = rise;
            p.Ground = (_, _) => floor;
            if (p.Kind != pose && !(p.Kind == PoseKind.Walk && pose == PoseKind.Idle)) p.SetPose(pose, 0.3f);
            p.MoveTo(at.X, at.Y, turn);
            p.Film(dt, new Vector3(0.6f, 0, 0.3f), 0);
        }
    }

    MadeBed? _made;
    DuvetView? _duvet;
    string? _change;
    float _changeAt;
    Appearance? _changed;
    readonly Queue<(string Name, float[] At)> _views = new();
    string? _viewBase;

    /// <summary>Move to the next of --views, a few frames before its still; false when there are no more.</summary>
    bool NextView()
    {
        if (_review && _views.Count == 0) { _review = false; Review(); }
        // --row=hair --groom: isolate each style at play elevation, then show the roots.
        if (_groom && _views.Count == 0)
        {
            _groom = false;
            for (int i = 0; i < _people.Count; i++)
            {
                var p = _people[i].HeadWorld;
                _views.Enqueue(($"top{i}", [0.74f, MathF.Tan(Steep), 6.2f * MathF.Cos(Steep), p.X, p.Y, p.Z - 0.035f, 4.6f]));
                _views.Enqueue(($"side{i}", [1.32f, MathF.Tan(Steep), 6.2f * MathF.Cos(Steep), p.X, p.Y, p.Z - 0.055f, 4.6f]));
                _views.Enqueue(($"near{i}", [0.5f, 0.05f, 1.1f, p.X, p.Y - 0.025f, p.Z - 0.02f, 24]));
            }
        }
        if (_facesSheet && _views.Count == 0) { _facesSheet = false; FacesSheet(); }
        if (!_views.TryDequeue(out var v)) return false;
        _viewBase ??= _shotPath!.EndsWith(".png") ? _shotPath[..^4] : _shotPath;
        var a = v.At;
        var focus = new Vector3(a[3], a[4], a[5]);
        if (a.Length > 6) _camera.Fov = a[6];
        if (a.Length > 7) foreach (var p in _people) p.Mood = a[7] > 0 ? Hearth.Anim.FaceMap.For("cheerful", 0.8f) : Hearth.Anim.Expression.Neutral;
        _camera.Position = focus + new Vector3(MathF.Sin(a[0]) * a[2], a[1] * a[2], MathF.Cos(a[0]) * a[2]);
        _camera.LookAt(focus, Vector3.Up);
        _shot = _shotPath = $"{_viewBase}-{v.Name}.png";
        _frames = _shotFrames - 4;
        return true;
    }
    string? _shotPath;

    internal static void Apply(Appearance look, string set)
    {
        foreach (var kv in set.Split(','))
        {
            var parts = kv.Split(':');
            if (parts.Length != 2) continue;
            var prop = typeof(Appearance).GetProperty(char.ToUpperInvariant(parts[0][0]) + parts[0][1..]);
            if (prop is null)
            {
                if (double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) look.SetExtra(parts[0], number);
                else look.SetExtra(parts[0], parts[1]);
                continue;
            }
            if (prop.PropertyType == typeof(double)) prop.SetValue(look, double.Parse(parts[1], CultureInfo.InvariantCulture));
            else prop.SetValue(look, parts[1]);
        }
    }

    /// <summary>A mattress on a low frame, its top <paramref name="height"/> up, the pillow at the head (toward -z).</summary>
    static Node3D Bed(Vector3 at, float height)
    {
        var bed = new Node3D { Name = "Bed", Position = at };
        var cloth = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.84f, 0.8f), Roughness = 0.95f };
        bed.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.7f, height, 2.05f) }, Position = new Vector3(0, height / 2, -0.12f), MaterialOverride = cloth });
        bed.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.06f, 0.32f) }, Position = new Vector3(0, height + 0.02f, -0.98f), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.93f, 0.93f, 0.95f), Roughness = 0.95f } });
        return bed;
    }

    /// <summary>
    /// Uneven ground under a standing person, to test planting the feet: <c>step:h</c> (a step h metres up
    /// under the figure's left foot) or <c>slope:s</c> (the ground rising s metres a metre toward its left).
    /// </summary>
    static Node3D Uneven(Person p, string spec)
    {
        var parts = spec.Split(':');
        float v = parts.Length > 1 ? float.Parse(parts[1], CultureInfo.InvariantCulture) : 0.08f;
        float px = p.Position.X;
        var stone = new StandardMaterial3D { AlbedoColor = new Color(0.6f, 0.58f, 0.55f), Roughness = 0.85f };
        if (parts[0] == "slope")
        {
            p.Ground = (x, _) => (x - px) * v;
            float tilt = MathF.Atan(v);
            return new MeshInstance3D
            {
                Name = "Slope", Mesh = new BoxMesh { Size = new Vector3(0.7f, 0.04f, 0.6f) }, MaterialOverride = stone,
                Position = new Vector3(px + MathF.Sin(tilt) * 0.02f, -MathF.Cos(tilt) * 0.02f, 0), Rotation = new Vector3(0, 0, tilt),
            };
        }
        p.Ground = (x, _) => x > px ? v : 0;
        return new MeshInstance3D { Name = "Step", Mesh = new BoxMesh { Size = new Vector3(0.3f, v, 0.6f) }, Position = new Vector3(px + 0.15f, v / 2, 0), MaterialOverride = stone };
    }

    /// <summary>The next motion of --motion: its furniture, and its clock at nought.</summary>
    void NextReel()
    {
        foreach (var n in _props) n.QueueFree();
        _props.Clear();
        _filmTime = 0; _drawn = false;
        var m = _film[_reel];
        void Block(Vector3 size, Vector3 at, Color c)
        {
            var n = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = new StandardMaterial3D { AlbedoColor = c, Roughness = 0.9f } };
            AddChild(n); _props.Add(n);
        }
        for (int i = 0; i < _people.Count; i++)
        {
            float x = _startX[i];
            if (m.Seat is { } seat) Block(new(0.5f, seat, 0.38f), new(x, seat / 2, -0.09f), new Color(0.45f, 0.36f, 0.28f));
            if (m.Top is > 0.3f and var top) Block(new(0.9f, m.Seat is null ? top : 0.03f, 0.55f), new(x, m.Seat is null ? top / 2 : top - 0.015f, 0.45f), new Color(0.62f, 0.55f, 0.45f));
            if (m.Bed is { } bed && _made is null) Block(new(0.7f, bed, 2.1f), new(x, bed / 2, -0.1f), new Color(0.86f, 0.84f, 0.8f));
            if (m.Name == "stairs") for (int k = 0; k < 8; k++) Block(new(0.7f, (k + 1) * 0.17f, 0.29f), new(x, (k + 1) * 0.085f, 0.745f + k * 0.29f), new Color(0.6f, 0.58f, 0.55f));
        }
    }

    /// <summary>What the drawn eyelids do over a while: the blink's weight on the body's mesh at each sixtieth of a second, and how far the lid goes at a weight of 1.</summary>
    static void Blinks(Person p, float seconds)
    {
        bool frozen = p.Frozen;
        p.Frozen = false;
        int shape = (int)HumanMove.Blink, frames = (int)(seconds * 60), since = 0, held = 0, half = 0;
        float peak = 0, rest = 1;
        var gaps = new List<float>(); var lengths = new List<float>(); var peaks = new List<float>(); var first = new List<string>();
        for (int f = 0; f < frames; f++)
        {
            p.Film(1 / 60f, Vector3.Zero, 0);
            float w = p.Figure!.Body.GetBlendShapeValue(shape);
            rest = MathF.Min(rest, w);
            if (w > rest + 0.1f)
            {
                if (held++ == 0 && peaks.Count > 0) gaps.Add(since / 60f);
                peak = MathF.Max(peak, w); if (w > 0.5f) half++;
                if (peaks.Count == 0) first.Add($"{f / 60f:0.000}s {w:0.00}");
                since = 0;
            }
            else
            {
                if (held > 0) { peaks.Add(peak); lengths.Add(held / 60f); held = 0; peak = 0; }
                since++;
            }
        }
        float far = 0;
        foreach (var v in p.Figure!.Body.Mesh.SurfaceGetBlendShapeArrays(0)[shape][(int)Mesh.ArrayType.Vertex].AsVector3Array()) far = MathF.Max(far, v.Length());
        GD.Print($"blinks: {peaks.Count} in {seconds:0} s ({peaks.Count * 60 / seconds:0.0} a minute); resting weight {rest:0.00}, peak {(peaks.Count > 0 ? peaks.Average() : 0):0.00} (least {(peaks.Count > 0 ? peaks.Min() : 0):0.00}); "
            + $"lasting {(lengths.Count > 0 ? lengths.Average() * 1000 : 0):0} ms; {(gaps.Count > 0 ? gaps.Min() : 0):0.0} to {(gaps.Count > 0 ? gaps.Max() : 0):0.0} s between; more than half shut {100f * half / frames:0.0}% of the time; the lid moves {far * 1000:0.0} mm at a weight of 1");
        GD.Print("  the first: " + string.Join(", ", first));
        p.Frozen = frozen;
    }

    /// <summary>One frame of --motion, sixty to the second whatever the machine does; a picture when its time has come.</summary>
    int _waited;
    void Film()
    {
        var m = _film[_reel];
        float from = m.From, to = m.To, due = from + (to - from) * (_pictures.Count - _reel * _cols) / Math.Max(1, _cols - 1);
        // (A picture shows what the frame before it set; a reel's first is given two more, for it could still be the frame from before the film.)
        if (_drawn && _pictures.Count == _reel * _cols && ++_waited < 3) return;
        _waited = 0;
        if (_drawn && GetViewport().GetTexture()?.GetImage() is { } image)
        {
            image.Resize(image.GetWidth() / 2, image.GetHeight() / 2, Image.Interpolation.Lanczos);
            int side = Math.Min(image.GetWidth(), image.GetHeight() * 3 / 4);
            _pictures.Add(image.GetRegion(new Rect2I((image.GetWidth() - side) / 2, 0, side, image.GetHeight())));
            _drawn = false;
            if (_pictures.Count == (_reel + 1) * _cols)
            {
                if (++_reel == _film.Count) { Splice(); return; }
                NextReel(); return;
            }
            due = from + (to - from) * (_pictures.Count - _reel * _cols) / Math.Max(1, _cols - 1);
        }
        while (!_drawn)
        {
            if (_pairs is not null) FilmPair(_pairs[_reel]);
            else foreach (var p in _people)
            {
                var q = p.Puppet;
                q.SeatHeight = m.Seat ?? 0.46f; q.BedHeight = m.Bed ?? 0.5f; q.Ground = m.Ground ?? ((_, _) => 0);
                m.Drive(q, _filmTime);
                p.Film(1 / 60f, m.Wind, _startX[_people.IndexOf(p)]);
            }
            if (_made?.Duvet is not null && (_duvet is not null || _people[0].Kind == PoseKind.Sleep))
            {
                if (_duvet is null) AddChild(_duvet = new DuvetView(_made, _people[0], false));
                if (IsInstanceValid(_duvet) && !_duvet.IsQueuedForDeletion() && !_duvet.Step(_people[0], _people[0].Kind == PoseKind.Sleep, 1 / 60f, _people[0].Kind == PoseKind.Sit)) _duvet.Release();
            }
            if (_changed is not null && _filmTime >= _changeAt)
            {
                // (Its ends are shaped on a worker: asked again until they are there.)
                var took = _people[0].Edit(_changed);
                if (took == Figure.Edited.Waiting) { System.Threading.Thread.Sleep(20); }
                else { GD.Print($"live change {_change} at {_filmTime:0.00}: {took}"); _changed = null; }
            }
            _drawn = _filmTime + 1e-4f >= due;
            _filmTime += 1 / 60f;
        }
        var at = _pairs is null ? _people[0].GlobalPosition : Vector3.Zero;
        var move = new Vector3(0, m.Ground is null ? 0 : at.Y, at.Z);
        _camera.Position = _aim + move + _eye;
        _camera.LookAt(_aim + move, Vector3.Up);
    }

    void Splice()
    {
        int w = _pictures[0].GetWidth(), h = _pictures[0].GetHeight();
        var sheet = Image.CreateEmpty(w * _cols, h * _film.Count, false, _pictures[0].GetFormat());
        for (int i = 0; i < _pictures.Count; i++) sheet.BlitRect(_pictures[i], new Rect2I(0, 0, w, h), new Vector2I(i % _cols * w, i / _cols * h));
        if (_shot is not null) { sheet.SavePng(_shot); GD.Print($"saved {_shot}"); }
        _film.Clear(); _shot = null;
        WayOut.Quit(GetTree(), 0);
    }

    static Node3D Bench(Vector3 at, float height)
    {
        var bench = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.5f, height, 0.45f) },
            Position = at + new Vector3(0, height / 2, -0.05f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.36f, 0.28f), Roughness = 0.7f },
        };
        return bench;
    }

    void Backdrop(string light)
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.78f, 0.79f, 0.8f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.62f, 0.66f, 0.72f),
            AmbientLightEnergy = 0.55f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.0f,
            SsaoEnabled = true,
            SsaoRadius = 0.25f,
            SsaoIntensity = 1.2f,
        };
        AddChild(new WorldEnvironment { Environment = env });
        var key = new DirectionalLight3D { Name = "Key", LightEnergy = 2.4f, LightColor = new Color(1, 0.96f, 0.9f), ShadowEnabled = true, ShadowBlur = 1.5f };
        key.RotationDegrees = new Vector3(-38, 28, 0);
        AddChild(key);
        var fill = new DirectionalLight3D { Name = "Fill", LightEnergy = 0.6f, LightColor = new Color(0.8f, 0.86f, 1f) };
        fill.RotationDegrees = new Vector3(-15, -130, 0);
        AddChild(fill);
        if (light == "sun") { key.LightEnergy = 3.4f; key.RotationDegrees = new Vector3(-52, 50, 0); fill.Visible = false; env.AmbientLightColor = new Color(0.55f, 0.66f, 0.85f); }
        if (light == "shade") { key.Visible = fill.Visible = false; env.AmbientLightColor = new Color(0.68f, 0.78f, 0.92f); env.AmbientLightEnergy = 1.1f; }
        if (light == "lamp")
        {
            key.Visible = fill.Visible = false;
            env.BackgroundColor = new Color(0.07f, 0.065f, 0.06f); env.AmbientLightColor = new Color(0.5f, 0.42f, 0.36f); env.AmbientLightEnergy = 0.18f;
            AddChild(new OmniLight3D { Name = "Lamp", Position = new Vector3(1.1f, 1.95f, 1.5f), LightColor = new Color(1, 0.78f, 0.52f), LightEnergy = 3, OmniRange = 7, LightSize = 0.12f, ShadowEnabled = true });
        }
        var floor = new MeshInstance3D
        {
            Name = "Floor", Mesh = new PlaneMesh { Size = new Vector2(30, 30) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.72f, 0.7f), Roughness = 0.9f },
        };
        if (OS.GetCmdlineUserArgs().Contains("--groom"))
        {
            env.BackgroundColor = new Color(0, 1, 0.2f);
            floor.Free();
        }
        else AddChild(floor);
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        if (_film.Count > 0) { if (++_frames > 3) Film(); return; }
        if (_live)
            foreach (var p in _people)
            {
                p.MoveTo(_startX[_people.IndexOf(p)], _pose == PoseKind.Walk ? _speed * (_t - _shotFrames / 30f) : 0, 0);
                if (_lookAt is not null)
                {
                    var c = _lookAt.Split(',');
                    p.LookTarget = new Vector3(float.Parse(c[0], CultureInfo.InvariantCulture), float.Parse(c[1], CultureInfo.InvariantCulture), float.Parse(c[2], CultureInfo.InvariantCulture));
                }
                if (_clip is not null && _frames == 2)
                    foreach (var clip in Hearth.Anim.Clips.All())
                        if (clip.Name == _clip.Replace('_', ' ')) p.Anim.Gesture(clip);
            }
        if (_shot is null) return;
        if (_live && _pose == PoseKind.Walk && _people.Count > 0 && OS.GetCmdlineUserArgs().Contains("--feet"))
        {
            // Each ankle's world (z, height): the standing one should hold its z.
            var f = _people[0].Figure;
            var l = f.GlobalTransform * f.Ankle(1); var r = f.GlobalTransform * f.Ankle(-1);
            GD.Print($"feet {_frames} L {l.Z:0.000} {l.Y:0.000} R {r.Z:0.000} {r.Y:0.000}");
        }
        _frames++;
        if (_frames < _shotFrames) return;
        string path = _shot;
        if (_sheet > 0)
        {
            if ((_frames - _shotFrames) % _sheetStep != 0) return;
            var img = GetViewport().GetTexture()?.GetImage();
            var at = path.EndsWith(".png") ? path[..^4] : path;
            img?.SavePng($"{at}-{_sheetIndex:00}.png");
            GD.Print($"sheet {_sheetIndex} at frame {_frames}");
            if (++_sheetIndex < _sheet) return;
            WayOut.Quit(GetTree(), 0);
            _shot = null;
            return;
        }
        _shot = null;
        if (_pose != PoseKind.Sleep && _pose != PoseKind.Sit)
            foreach (var p in _people)
            {
                var (l, r) = p.SoleGaps();
                GD.Print($"soles off the ground under them (mm): left {l * 1000:0.0}, right {r * 1000:0.0}");
            }
        // With no renderer (--headless) the viewport has no texture to read: say so and quit all the same.
        Image? image = null;
        if (DisplayServer.GetName() != "headless" && RenderingServer.GetCurrentRenderingDriverName() != "dummy")
        {
            try { image = GetViewport().GetTexture()?.GetImage(); }
            catch (Exception e) { GD.PushWarning($"no image: {e.Message}"); }
        }
        int code = 0;
        // Headless is a known no-image mode (a build-only run): not an error.
        if (image is null) { GD.Print($"no image in this display mode ({DisplayServer.GetName()}): {path} not written"); code = DisplayServer.GetName() == "headless" ? 0 : 1; }
        else
        {
            var err = image.SavePng(path);
            if (err == Error.Ok) GD.Print($"saved {path}");
            else { GD.PrintErr($"could not save {path}: {err}"); code = 1; }
        }
        if (code == 0 && NextView()) return;
        WayOut.Quit(GetTree(), code);
    }
}
