using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.Play;
using Control = Godot.Control;

namespace Hearth.Hud.Cloth;

/// <summary>
/// <c>scenes/KitGallery.tscn</c>: every part of the kit in every state, live, over a still of the lane. 1, 2 and 3 turn
/// the page. After <c>--</c>: <c>--page=N</c>, <c>--shot=PATH</c> (settle, save a PNG of each page as PATH-N.png and quit),
/// <c>--frames=N</c> before each (40), <c>--faces</c> real portraits instead of letters.
/// </summary>
public partial class Gallery : CanvasLayer
{
    readonly Dictionary<string, string> args = new();
    FakeHudSession session = null!;
    Control frame = null!;
    int page = 1, waited, last = 3;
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
        shot = args.GetValueOrDefault("shot");
        if (args.TryGetValue("page", out var p)) page = last = int.Parse(p);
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
            var studio = new FaceStudio((id) => session.World.Agents.FirstOrDefault((a) => a.Id == id) is { } a ? new(a.Appearance, a.LifeStage, a.Emotion?.Name ?? "content") : null);
            AddChild(studio);
            Faces.Source = studio;
        }
        var back = new TextureRect { Texture = GD.Load<Texture2D>("res://ui/preview/backdrop.jpg"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var under = new CanvasLayer { Layer = -1 };
        under.AddChild(back);
        AddChild(under);
        GetWindow().SizeChanged += Lay;
        AddChild(new Menu.Hints());
        Turn(page);
    }

    void Lay()
    {
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Kit.ScaleFor(window);
        Kit.Sharpen(scale);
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
        switch (page) { case 1: States(); break; case 2: Grounds(); break; default: People(); break; }
    }

    public override void _Input(InputEvent e)
    {
        Nav.See(e);
        if (e is InputEventKey { Pressed: true, Echo: false } key && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            if (key.Keycode is Key.Key1 or Key.Key2 or Key.Key3) Turn((int)key.Keycode - (int)Key.Key0);
            else if (key.Keycode is Key.Tab or Key.Down or Key.Right && GetViewport().GuiGetFocusOwner() == null) { Nav.Into(frame); GetViewport().SetInputAsHandled(); }
        }
    }

    public override void _Process(double delta)
    {
        if (shot == null || ++waited < (args.TryGetValue("frames", out var f) && page != 1 ? int.Parse(f) : 40)) return;
        var path = shot.EndsWith(".png") ? shot[..^4] : shot;
        GetViewport().GetTexture().GetImage().SavePng($"{path}-{page}.png");
        GD.Print($"[kit] {path}-{page}.png");
        foreach (var fault in HudFit.Check(frame)) GD.Print($"[fit] page {page}: {fault}");
        if (Faces.Source is FaceStudio studio) GD.Print($"[kit] {studio.Made} portraits, {studio.Waited / Math.Max(1, studio.Made):0.00} s each");
        if (page >= last) GetTree().Quit(); else Turn(page + 1);
    }

    T At<T>(T part, float x, float y, float wide = 0, float high = 0) where T : Control
    {
        frame.AddChild(part);
        part.Position = new Vector2(x, y);
        part.Size = new Vector2(wide, high).Max(part.GetCombinedMinimumSize());
        return part;
    }

    void Title(string text)
    {
        At(new Caption(28, 18), 40, 24).AddChild(Kit.Words(text, 38, 780, Kit.Cream));
    }

    // ---- 1: what is pressed, in each state

    void States()
    {
        At(new ColorRect { Color = Color.FromHtml("#6f5a47"), MouseFilter = Control.MouseFilterEnum.Ignore }, 0, 0, frame.Size.X, frame.Size.Y);
        At(Kit.Words("The Thread: parts and states", 38, 780, Kit.Cream), 40, 22);
        string[] states = ["rest", "hover", "pressed", "focused", "disabled"];
        for (var i = 0; i < 5; i++) At(Kit.Words(states[i], 20, 620, Kit.Kicker), 270 + i * 302, 84);
        var rows = new List<(string Name, Func<string?, KitButton> Make)>
        {
            ("Woven label (wool)", (s) => new WovenLabel("Share a joke", Kit.Wool("lake")) { Icon = "mask-happy", Posed = s }),
            ("Undyed label", (s) => { var l = new WovenLabel("Sleep", Kit.Undyed) { Posed = s }; l.Add(new KeyCap("E", l.Words), first: true); return l; }),
            ("Main action", (s) => new WovenLabel("Place for 12", Kit.Butter, 22, 700) { High = 52, Posed = s }),
            ("Low need", (s) => { var l = new WovenLabel("Sleep", Kit.Low, 23, 740) { Icon = "bed", IconSize = 26, High = 54, Warn = true, Pad = 24, Posed = s }; l.Add(Kit.Icon("warning", 20, l.Words)); l.Add(Kit.Words("Energy 12", 19, 600, l.Words)); return l; }),
            ("Not now", (s) => new WovenLabel("Not now", Kit.Night) { Icon = "hand-palm", Note = "4", Posed = s }),
            ("Why", (s) => new WovenLabel("Why", Kit.Why, 20, 700) { Icon = "arrow-u-up-left", IconSize = 18, Pad = 12, Posed = s }),
            ("With small buttons", (s) => { var l = new WovenLabel("Talk", Kit.Wool("citron")) { Icon = "chats", Note = "Jonah", Posed = s }; l.Add("caret-up", "Raise", () => { }); l.Add("x", "Drop", () => { }); return l; }),
            ("Button", (s) => new ClothButton("hammer", 50, "Build (B)") { Posed = s }),
            ("Button, on", (s) => new ClothButton("play", 46, "Day pace (1)") { On = true, Posed = s }),
            ("Checkbox", (s) => new CheckRow("I can pay", true) { Posed = s }),
            ("Purse", (s) => new PurseTag { Marks = 240, Posed = s }),
        };
        var y = 122f;
        // (These are for sheets.)
        At(new ColorRect { Color = Kit.Linen, MouseFilter = Control.MouseFilterEnum.Ignore }, 256, 748, 1420, 58);
        foreach (var (name, make) in rows)
        {
            At(Kit.Words(name, 20, 620, Kit.Cream), 40, y + 10);
            for (var i = 0; i < 5; i++)
            {
                if (name == "Why" && i == 4) { At(Kit.Words("not shown", 19, 560, Kit.Cream), 270 + i * 302, y + 10); continue; }
                var part = make(states[i] is "rest" or "disabled" ? null : states[i]);
                if (i == 4) part.Refuse("Mira is too tired for that");
                At(part, 270 + i * 302, y);
            }
            y += name is "Main action" or "Low need" ? 74 : 68;
        }
        var x = 40f;
        foreach (var wool in Wools.ALL)
        {
            At(new WovenLabel(wool.Name, Kit.Wool(wool.Name)), x, 930);
            x += frame.GetChild<Control>(-1).Size.X + 14;
        }
        x = 40;
        foreach (var (name, cloth) in new[] { ("Undyed: things", Kit.Undyed), ("Butter: the main action, on", Kit.Butter), ("Town: time, weather", Kit.Town), ("Low", Kit.Low), ("Why only", Kit.Why), ("Plum", Kit.Plum), ("Waiting, lake", Kit.WoolQueued("lake")) })
        {
            At(new WovenLabel(name, cloth) { Warn = name == "Low" }, x, 1000);
            x += frame.GetChild<Control>(-1).Size.X + 14;
        }
    }

    // ---- 2: what holds, what is typed and scrolled, needs, threads

    void Grounds()
    {
        Title("Grounds, fields, needs, threads");
        var sheet = At(new LinenSheet(), 40, 130, 520);
        var column = Kit.Column(10);
        sheet.AddChild(column);
        column.AddChild(Kit.Words("Uneasy", 34, 760));
        column.AddChild(Kit.Words("mood −31", 20, 640, Kit.Soft));
        column.AddChild(Kit.Words("A linen sheet holds what is read at leisure. Its seam runs 12 in, and nothing goes nearer its edge than 20.", wrap: true, most: 460));
        column.AddChild(LinenSheet.Divider());
        var search = new TextField("Search people");
        column.AddChild(search);
        column.AddChild(new TextField("Search people") { Text = "Mar" });
        column.AddChild(new CheckRow("I can pay", false));
        column.AddChild(new CheckRow("Show it all", true));
        column.AddChild(new Segments(["Full", "Low", "Off"], "Full"));

        var board = At(new LinenSheet { Tint = Kit.Board }, 600, 130, 400);
        var list = Kit.Column(4);
        foreach (var a in session.World.Agents)
        {
            var row = Kit.Row(10);
            row.AddChild(new Hoop(44).Of(a.Id, a.Name, Wools.For(session.World, a).Name).Plain());
            row.AddChild(Kit.Words(a.Name, 21, 720, most: 220));
            list.AddChild(row);
        }
        board.AddChild(Fields.Scroll(list, 300));

        At(Caption.Of("Ren remembers · Monday 20:40", "“Mira turned them away at the door”", "Heard from Adele, so it counts half."), 1040, 130);
        At(new WovenLabel("Not now", Kit.Night) { Icon = "hand-palm", Note = "4" }, 1040, 330);
        At(new WovenLabel("Use something", Kit.Undyed, 20, 720) { Icon = "sun", Note = "Click a chair or a bed", High = 46 }, 1040, 400);
        var long_ = At(new WovenLabel("Reading the letter from Maren again", Kit.Wool("berry")) { Icon = "book-open-text", Note = "Ash House", Most = 204 }, 1040, 470);
        long_.Add("x", "Drop it", () => { });

        At(new NeedsTape(), 1040, 560).Paint([("hunger", "Hunger", 74), ("energy", "Energy", 51), ("fun", "Fun", 33), ("hygiene", "Hygiene", 88)]);
        At(new NeedsTape(), 1040, 620).Paint([("hunger", "Hunger", 16), ("energy", "Energy", 12), ("fun", "Fun", 55), ("hygiene", "Hygiene", 40)]);

        var tape = new ButtonTape();
        tape.Add("book-open-text", "Journal", "What has happened (J)", () => { });
        tape.Add("users", "People", "Who is who (P)", () => { });
        tape.Add("hammer", "Build", "Edit the house (B)", () => { }).On = true;
        tape.Add("eye", "View", "Follow, floor, walls", () => { });
        tape.Add("dots-three-outline", "More", "Work, family, homes", () => { }).Refuse("Not while someone is moving house");
        At(tape, 1500, 560);

        // Threads, with what each says of a bond.
        (string Word, Func<Yarn> Make)[] threads =
        [
            ("A strand", () => new Yarn(Kit.WoolYarn("lake"))),
            ("Why", () => new Yarn(Kit.WhyYarn, 8)),
            ("Journal", () => new Yarn(Kit.Why, 5, Strand.Stitch)),
            ("Not now", () => new Yarn(Kit.Basting, 5, Strand.Basting)),
            ("New", () => new Yarn(Kit.Wool("lake"), 6, Strand.Dots)),
            ("Warm", () => new Yarn(Kit.Wool("lake"), 16, Strand.Twist, Kit.Wool("citron"))),
            ("Dear", () => new Yarn(Kit.Wool("lake"), 22, Strand.Twist, Kit.Wool("berry"))),
            ("Sore", () => new Yarn(Kit.Wool("lake"), 16, Strand.Twist, Kit.Wool("moss"))),
            ("Guarded", () => new Yarn(Kit.Wool("lake"), 16, Strand.Twist, Kit.Wool("heather"))),
        ];
        for (var i = 0; i < threads.Length; i++)
        {
            float x = 60 + i % 3 * 470, y = 740 + i / 3 * 100;
            At(new WovenLabel(threads[i].Word, Kit.Undyed).Plain(), x, y);
            var yarn = At(threads[i].Make(), 0, 0);
            yarn.Hang(new Vector2(x + 116, y + 22), new Vector2(x + 400, y + 30), 0.18f);
            if (threads[i].Word == "Sore") yarn.Knot(Kit.Wool("lake").Lerp(Kit.Wool("moss"), 0.5f));
            if (threads[i].Word == "Guarded") yarn.Fray(Kit.Wool("lake"), Kit.Wool("heather"));
            yarn.DrawOn();
        }
    }

    // ---- 3: people

    void People()
    {
        Title("Hoops: 124, 128, 86, 47, 44; and at 15, 8 and 5");
        float x = 60;
        foreach (var a in session.World.Agents.Where((a) => grown.Contains(a.Id)))
        {
            var wool = Wools.For(session.World, a).Name;
            var first = a.Name.Split(' ')[0];
            At(new Hoop(124).Of(a.Id, first, wool), x, 150);
            At(new WovenLabel(first, Kit.Wool(wool), 24, 750) { High = 52 }, x, 300);
            At(new Hoop(86) { On = a.Role == "player" }.Of(a.Id, first, wool), x, 390);
            At(new Hoop(47).Of(a.Id, first, wool), x, 510);
            At(new Hoop(44).Of(a.Id, first, wool), x + 60, 510);
            x += 196;
        }
        x = 60;
        // (Nobody the studio knows: the letter, as while a picture is made.)
        foreach (var name in new[] { "Nia", "Bo", "Quentin", "Ågot", "Sol" })
        {
            At(new Hoop(124).Of("nobody", name, Wools.ALL[(int)(x / 60) % 12].Name), x, 640);
            At(new Hoop(44).Of("nobody", name, Wools.ALL[(int)(x / 60) % 12].Name), x + 140, 690);
            x += 220;
        }
        x = 60;
        foreach (var a in session.World.Agents.Where((a) => !grown.Contains(a.Id)))
        {
            var wool = Wools.For(session.World, a).Name;
            var first = a.Name.Split(' ')[0];
            At(new Hoop(124).Of(a.Id, first, wool), x, 800);
            At(new WovenLabel(first, Kit.Wool(wool), 24, 750) { High = 52, Most = 200 }, x, 950);
            x += 260;
        }
        At(new Hoop(318).Of(session.World.Agents[0].Id, "Mira", "berry"), 1300, 620);
    }
}
