using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.Play;
using Control = Godot.Control;

namespace Hearth.Hud.Glass;

/// <summary>
/// <c>scenes/KitGallery.tscn</c>: every part of the kit in every state, live, over a still of the lane. 1 and 2 turn
/// the page. After <c>--</c>: <c>--page=N</c>, <c>--shot=PATH</c> (settle, save a PNG of each page as PATH-N.png and quit),
/// <c>--behind=FILE</c> another picture under it, <c>--see=full|less|off</c>, <c>--frames=N</c> before each (40), <c>--cost</c> what the last page costs the graphics card, <c>--faces</c> real portraits instead of letters. <c>--boot=PATH</c>: only a still of the start cover, for <c>ui/boot</c>.
/// </summary>
public partial class Gallery : CanvasLayer
{
    readonly Dictionary<string, string> args = new();
    FakeHudSession session = null!;
    Control frame = null!;
    int page = 1, waited, last = 2;
    string? shot;

    List<string> grown = new();

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var s = arg.TrimStart('-');
            var eq = s.IndexOf('=');
            if (eq < 0) args[s] = "1"; else args[s[..eq]] = s[(eq + 1)..];
        }
        if (args.TryGetValue("boot", out var boot)) { Boot(boot); return; }
        shot = args.GetValueOrDefault("shot");
        if (args.TryGetValue("page", out var p)) page = last = int.Parse(p);
        if (args.TryGetValue("see", out var see)) Menu.Prefs.Now.Glass = see;
        session = new FakeHudSession { Running = false };
        AddChild(session);
        grown = session.World.Agents.Select((a) => a.Id).ToList();
        Hearth.Core.Sim.Town.Ensure(session.World).Rhythm = true;
        Hearth.Core.Sim.Life.Ensure(session.World);
        Hearth.Core.Sim.Family.Pair(session.World, "mira", "soren");
        foreach (var (years, name, body) in new[] { (15.0, "Theo", "masculine"), (8.0, "Wilhelmina-Rosalind", "feminine"), (5.0, "Pia", "feminine") })
            Hearth.Core.Sim.Expect.Give(session.World, "mira", "soren", years, name, body);
        if (args.ContainsKey("faces"))
        {
            var studio = new FaceStudio((id) => session.World.Agents.FirstOrDefault((a) => a.Id == id) is { } a ? new(a.Appearance, Hearth.Core.Sim.LifeStages.Drawn(a), a.Emotion?.Name ?? "content") : null);
            AddChild(studio);
            Faces.Source = studio;
        }
        var back = new TextureRect { Texture = args.TryGetValue("behind", out var file) ? ImageTexture.CreateFromImage(Image.LoadFromFile(file)) : GD.Load<Texture2D>("res://ui/preview/backdrop.jpg"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var under = new CanvasLayer { Layer = -1 };
        under.AddChild(back);
        AddChild(under);
        GetWindow().SizeChanged += Lay;
        AddChild(new Menu.Hints());
        Turn(page);
    }

    /// <summary>The start cover as a picture, for the engine to show before there is a game (<c>application/boot_splash</c>).</summary>
    async void Boot(string path)
    {
        var cover = new Menu.StartCover(() => false);
        AddChild(cover);
        for (var i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"[kit] {path}");
        GetTree().Quit();
    }

    void Lay()
    {
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Kit.ScaleFor(window);
        Kit.Sharpen(scale);
        Pane.Follow();
        Scale = new Vector2(scale, scale);
        frame.Size = window / scale;
    }

    void Turn(int to)
    {
        page = to;
        waited = 0;
        frame?.QueueFree();
        frame = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Kit.Theme() };
        AddChild(frame);
        Lay();
        switch (page) { case 1: States(); break; default: Panels(); break; }
    }

    public override void _Input(InputEvent e)
    {
        Nav.See(e);
        if (e is InputEventKey { Pressed: true, Echo: false } key && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            if (key.Keycode is Key.Key1 or Key.Key2) Turn((int)key.Keycode - (int)Key.Key0);
            else if (key.Keycode is Key.Tab or Key.Down or Key.Right && GetViewport().GuiGetFocusOwner() == null) { Nav.Into(frame); GetViewport().SetInputAsHandled(); }
        }
    }

    public override void _Process(double delta)
    {
        if (costs >= 0) { Cost(); return; }
        if (shot == null || ++waited < (args.TryGetValue("frames", out var f) && page != 1 ? int.Parse(f) : 40)) return;
        var path = shot.EndsWith(".png") ? shot[..^4] : shot;
        GetViewport().GetTexture().GetImage().SavePng($"{path}-{page}.png");
        GD.Print($"[kit] {path}-{page}.png");
        foreach (var fault in HudFit.Check(frame)) GD.Print($"[fit] page {page}: {fault}");
        if (Faces.Source is FaceStudio studio) GD.Print($"[kit] {studio.Made} portraits, {studio.Waited / Math.Max(1, studio.Made):0.00} s each");
        if (page < last) Turn(page + 1);
        else if (args.ContainsKey("cost")) (shot, costs) = (null, 0);
        else GetTree().Quit();
    }

    // ---- What the glass costs the graphics card: this page with it clear, whiter and solid, and without the page.

    readonly GlassPart alone = new();
    int costs = -1, frames;
    double sum;
    static readonly string[] Stages = [Pane.FULL, Pane.LESS, Pane.OFF, "nothing", "one small piece", Pane.FULL];

    void Cost()
    {
        var view = GetViewport().GetViewportRid();
        if (frames == 0)
        {
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            frame.Visible = costs != 3 && costs != 4;
            alone.Visible = costs == 4;
            if (alone.GetParent() == null) { AddChild(alone); (alone.Position, alone.Size) = (new Vector2(40, 40), new Vector2(40, 40)); }
            Menu.Prefs.Now.Glass = costs >= 3 ? Pane.FULL : Stages[costs];
            Pane.Follow();
            sum = 0;
        }
        if (++frames > 60) sum += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view);
        if (frames < 240) return;
        GD.Print($"[cost] {Stages[costs]}: {sum / 180:0.000} ms of the card a frame, {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} draw calls");
        frames = 0;
        if (++costs >= Stages.Length) GetTree().Quit();
    }

    T At<T>(T part, float x, float y, float wide = 0, float high = 0) where T : Control
    {
        frame.AddChild(part);
        part.Position = new Vector2(x, y);
        part.Size = new Vector2(wide, high).Max(part.GetCombinedMinimumSize());
        return part;
    }

    // ---- 1: what is pressed, in each state

    void States()
    {
        At(new Caption(24, 14), 40, 22).AddChild(Kit.Words("The parts, in each state", 27, 760));
        string[] states = ["rest", "hover", "pressed", "focused", "disabled"];
        var ground = At(new GlassSheet(0), 24, 88, 1872, 968);
        for (var i = 0; i < 5; i++) At(Kit.Words(states[i], 20, 620, Kit.Soft), 300 + i * 310, 104);
        var rows = new List<(string Name, float High, Func<string?, KitButton> Make)>
        {
            ("Pill", 56, (s) => new Pill("Watch a film") { Icon = "television", Posed = s, High = 52 }),
            ("Pill, the main answer", 56, (s) => new Pill("Watch the lane news", Kit.Green, 23, 660) { Posed = s, High = 52 }),
            ("Pill, low or wrong", 56, (s) => { var l = new Pill("Sleep", Kit.Low, 21, 700) { Icon = "bed", High = 52, Posed = s }; l.Add(Kit.Icon("warning", 20, l.Words)); return l; }),
            ("Pill with a key", 46, (s) => { var l = new Pill("Sit down") { Note = "Armchair", Posed = s }; l.Add(new KeyCap("E", l.Words), first: true); return l; }),
            ("Pill with small buttons", 46, (s) => { var l = new Pill("Talk") { Icon = "chats", Note = "Jonah", Posed = s }; l.Add("caret-up", "Raise", () => { }); l.Add("x", "Drop", () => { }); return l; }),
            ("Round button", 60, (s) => new RoundButton("users", 58, "People (P)") { Posed = s, Marked = s == null }),
            ("Round button, on", 60, (s) => new RoundButton("heart", 58, "Needs (N)") { On = true, Posed = s }),
            ("Head", 66, (s) => { var h = new HeadRound(64) { Posed = s }.Of("jonah"); if (s == "hover") h.Badge("warning", true); if (s == "pressed") h.On = true; return h; }),
            ("Tick", 46, (s) => new CheckRow("I can pay", true) { Posed = s }),
            ("Card", 78, (s) => { var c = Kit.Column(0); c.AddChild(Kit.Words("A better stove", 20, 680)); c.AddChild(Kit.Words("240 marks · quicker meals", 18, 560, Kit.Soft)); return new GlassCard(c) { Posed = s }; }),
            ("Card, chosen", 78, (s) => { var c = Kit.Column(0); c.AddChild(Kit.Words("A better stove", 20, 680)); c.AddChild(Kit.Words("240 marks · quicker meals", 18, 560, Kit.Ink)); return new GlassCard(c) { Posed = s, On = true }; }),
        };
        var y = 142f;
        foreach (var (name, high, make) in rows)
        {
            At(Kit.Words(name, 20, 620), 48, y + high / 2 - 13);
            for (var i = 0; i < 5; i++)
            {
                var part = make(states[i] is "rest" or "disabled" ? null : states[i]);
                if (i == 4) part.Refuse("Mira is too tired for that");
                At(part, 300 + i * 310, y);
            }
            y += high + 22;
        }
    }

    // ---- 2: what holds other parts, over the picture

    void Panels()
    {
        var right = frame.Size.X - 22;
        var needs = new GlassPanel("Mira’s needs") { Name = "Needs" };
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        foreach (var (id, label, value) in new[] { ("hunger", "Hunger", 82), ("energy", "Energy", 18), ("fun", "Fun", 37), ("hygiene", "Hygiene", 66), ("social", "Social", 24), ("comfort", "Comfort", 91) }) grid.AddChild(new NeedBar(id, label) { Value = value });
        needs.Body.AddChild(grid);
        frame.AddChild(needs);
        needs.Fit(new Vector2(right, frame.Size.Y - 114), 500);

        var tray = new Tray();
        foreach (var (icon, name) in new[] { ("star", "Goals"), ("briefcase", "Work"), ("trophy", "Skills"), ("users", "People"), ("book-open-text", "Journal"), ("smiley", "Mood"), ("heart", "Needs") }) tray.Add(icon, name, name, () => { });
        frame.AddChild(tray);
        tray.Size = tray.GetCombinedMinimumSize();
        tray.Position = new Vector2(right - tray.Size.X, frame.Size.Y - 20 - tray.Size.Y);
        var buttons = tray.GetChild(0).GetChildren().OfType<RoundButton>().ToList();
        buttons[^1].On = true;
        buttons[4].Marked = true;

        // A panel with everything that goes into one: a search, tabs, rows, a scroll, a foot.
        var people = new GlassPanel("People") { Name = "People", Deep = true };
        people.Top.AddChild(new TextField("Search people"));
        people.Top.AddChild(new Segments(["Home", "Friends", "Everyone"], "Friends"));
        foreach (var a in session.World.Agents)
        {
            var row = Kit.Row(12);
            row.AddChild(new HeadRound(46).Of(a.Id).Plain());
            var words = Kit.Column(0);
            words.AddChild(Kit.Words(a.Name, 20, 680, most: 280));
            words.AddChild(Kit.Words("Good friend · reading", 18, 560, Kit.Soft));
            row.AddChild(words);
            people.Body.AddChild(new GlassCard(row));
        }
        people.Foot.AddChild(new Pill("Have people round", Kit.Green, 20, 680) { Icon = "users", High = 48, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter });
        frame.AddChild(people);
        people.Fit(new Vector2(right - 520, frame.Size.Y - 114), 620);

        // A card with a question.
        var card = At(new GlassSheet(16), right - 430, 22, 430);
        var beside = Kit.Row(14);
        card.AddChild(beside);
        beside.AddChild(new HeadRound(72) { SizeFlagsVertical = Control.SizeFlags.ShrinkBegin }.Of("jonah").Plain());
        var says = Kit.Column(6);
        says.AddChild(Kit.Words("Jonah", 22, 740));
        says.AddChild(Kit.Words("Will you come to the harbour with me tonight?", 19, 560, wrap: true, most: 300));
        var answers = Kit.Row(10);
        answers.AddChild(new Pill("Yes", Kit.Green, 20, 680));
        answers.AddChild(new Pill("Not today"));
        says.AddChild(answers);
        beside.AddChild(says);

        // The ring round a thing.
        string[] offers = ["Watch the lane news", "Watch a film", "Cooking show", "Play a game", "Watch with Jonah", "Clean it", "Turn it off", "More…"];
        var pills = offers.Select((o, i) => new Pill(o, i == 0 ? Kit.Green : Kit.Clear, 23, 660) { High = 56, Pad = 26, Icon = i == 0 ? "television" : "" }).ToList();
        foreach (var p in pills) frame.AddChild(p);
        var placed = ChoiceRing.Place(pills.Select((p) => (p.GetCombinedMinimumSize().X, p.GetCombinedMinimumSize().Y)).ToList(), 460, 330, 46, true, [], new ChoiceRing.Box(16, 16, frame.Size.X - 32, frame.Size.Y - 32), (170, 44));
        if (placed is { } ring)
        {
            for (var i = 0; i < pills.Count; i++) (pills[i].Position, pills[i].Size) = (new Vector2(ring.Pills[i].X, ring.Pills[i].Y).Round(), new Vector2(ring.Pills[i].W, ring.Pills[i].H));
            At(new RoundButton("television", 80, "Television"), ring.X - 40, ring.Y - 40);
            At(Kit.Over("Television", 34, 760), ring.Crown.X, ring.Crown.Y);
        }

        // Heads as they come: with a picture or without, on, low.
        float x = 40;
        foreach (var a in session.World.Agents.Take(5))
        {
            At(new HeadRound(72).Of(a.Id), x, 700);
            At(new HeadRound(46).Of(a.Id), x + 84, 713);
            x += 146;
        }
        var bars = At(new GlassSheet(18), 40, 800, 480);
        var column = Kit.Column(10);
        bars.AddChild(column);
        foreach (var (value, plain) in new[] { (0.82f, false), (0.45f, true) })
        {
            var bar = new Bar { Share = value };
            if (plain) bar.Plain();
            column.AddChild(bar);
        }
        column.AddChild(GlassSheet.Divider());
        column.AddChild(new HSlider { Value = 60, CustomMinimumSize = new Vector2(0, 26) });
        column.AddChild(new CheckRow("Show the lines over people", true));
        At(Caption.Of("Ren remembers", "Mira turned them away at the door", "Heard from Adele, so it counts half.", 280), 540, 800);
    }
}
