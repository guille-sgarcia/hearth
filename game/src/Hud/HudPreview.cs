using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// <c>scenes/HudPreview.tscn</c>: the HUD alone over a still of the lane, driven by a
/// <see cref="FakeHudSession"/>, like the web Studio for figures. Command line (after <c>--</c>):
/// <list type="bullet">
/// <item><c>--shot=PATH</c> settle, save a PNG and quit; <c>--frames=N</c> frames first (default 40).</item>
/// <item><c>--open=picture|people|homes|more|view|mood|week|card|journal|recap|family</c> open a pop-up (card: the first object with uses, or <c>--card=ID</c>, or <c>--card=standing</c> for someone with a name on the lane).</item>
/// <item><c>--hour=H</c> set the clock; <c>--advance=S</c> run the sim S real seconds first (<c>--lived</c>: the played person lives it as a resident); <c>--pace=0..3</c>.</item>
/// <item><c>--toast=TEXT</c> show a notice; <c>--queue[=N]</c> give the person N uses to do (3); <c>--scale=F</c> the HUD's scale.</item>
/// <item><c>--keys=Escape@12,Tab@14</c> press keys at those frames (to check focus and Escape).</item>
/// <item><c>--work[=ask]</c> a job, things made and a neighbour's repair, for <c>--open=work --tab=work|skills|trade|home</c>; <c>=ask</c> something come up at work.</item>
/// <item><c>--open=goals</c> the goals panel; <c>--open=purse</c> the purse; <c>--goal=KEY</c> take that goal up first ("cook", "friend:jonah"; "first": the best offer); <c>--guide[=STEP,STEP]</c> the first day's guide, those steps done.</item>
/// <item><c>--pops</c> a few lines over the people of <c>--talk</c>; <c>--alerts</c> a starving member, a thin purse and a guest.</item>
/// <item><c>--needs</c> all seven needs, as in the real game (the stand-in world has four).</item>
/// <item><c>--fit</c> print what does not fit (<see cref="HudFit"/>): off the edge, cut short, one panel over another.</item>
/// <item><c>--tour=FILE --into=DIR</c> many stills from one run: a line each of NAME WIDTHxHEIGHT and flags (<c>tools/hud-tour.txt</c>).</item>
/// <item><c>--family[=ask]</c> a family for the played person, for <c>--open=family</c>; <c>=ask</c> a partner asking for a child.</item>
/// <item><c>--menu=title|pause|new|load|save|settings:PAGE</c> the menus over it instead of the HUD (<c>+title</c> on the end: from the title screen); <c>--ask</c> with a question open; <c>--no-saves</c>; <c>--text=1.3</c> the words' size.</item>
/// <item><c>--menu-rows</c> check that no button of the title or the pause menu comes, goes or moves when the saves are read late (<see cref="Menu.MenuRows"/>); the exit code tells.</item>
/// <item><c>--page=WORDS</c> the loading page over it (<see cref="Menu.LoadingPage"/>; _ for a space), with <c>--note=WORDS</c> under the name and <c>--far=0.4</c> of the bar.</item>
/// <item><c>--write-theme</c> save <see cref="HudTheme.Build"/> to <c>res://ui/hearth.theme</c> and quit.</item>
/// </list>
/// </summary>
public partial class HudPreview : Node
{
    string? shot;
    int frames = 40;
    int frame;
    GameHud hud = null!;
    Menu.LoadingPage? page;
    FakeHudSession session = null!;
    readonly Dictionary<string, string> args = new();
    readonly Queue<string> stops = new();

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var s = arg.TrimStart('-');
            var eq = s.IndexOf('=');
            if (eq < 0) args[s] = "1"; else args[s[..eq]] = s[(eq + 1)..];
        }
        if (args.ContainsKey("write-theme"))
        {
            var error = ResourceSaver.Save(HudTheme.Build(), HudTheme.ThemePath);
            GD.Print($"[hud] wrote {HudTheme.ThemePath}: {error}");
            WayOut.Quit(GetTree(), error == Error.Ok ? 0 : 1);
            return;
        }
        var backdrop = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://ui/preview/backdrop.jpg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var under = new CanvasLayer { Layer = -1 };
        under.AddChild(backdrop);
        AddChild(under);

        if (args.ContainsKey("menu-rows"))
        {
            Menu.Prefs.Apart(ProjectSettings.GlobalizePath("user://preview"));
            SetProcess(false);
            AddChild(new Menu.MenuRows(new FakeHudSession(1)));
            return;
        }
        if (args.TryGetValue("tour", out var tour))
        {
            foreach (var line in System.IO.File.ReadAllLines(tour)) if (line.Trim().Length > 0) stops.Enqueue(line.Trim());
            NextStop();
        }
        else Setup();
    }

    /// <summary>The next line of <c>--tour</c>: a name, a window size and the flags of one still.</summary>
    void NextStop()
    {
        var parts = stops.Dequeue().Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
        var folder = args.GetValueOrDefault("into", ".");
        args.Clear();
        args["into"] = folder;
        args["shot"] = $"{folder}/{parts[0]}.png";
        foreach (var flag in parts.Skip(2))
        {
            var s = flag.TrimStart('-');
            var eq = s.IndexOf('=');
            if (eq < 0) args[s] = "1"; else args[s[..eq]] = s[(eq + 1)..];
        }
        var size = parts[1].Split('x');
        GetWindow().Size = new Vector2I(int.Parse(size[0]), int.Parse(size[1]));
        frame = 0;
        Setup();
    }

    void Setup()
    {
        // (Never the player's own settings, and each still from the defaults.)
        Menu.Prefs.Apart(ProjectSettings.GlobalizePath("user://preview"));
        Menu.Prefs.Now.ReducedMotion = args.ContainsKey("still");
        if (args.TryGetValue("text", out var words)) Menu.Prefs.Now.TextSize = double.Parse(words, CultureInfo.InvariantCulture);
        args.TryGetValue("shot", out shot);
        frames = args.TryGetValue("frames", out var f) ? int.Parse(f) : 40;
        session = new FakeHudSession(args.TryGetValue("seed", out var seed) ? double.Parse(seed, CultureInfo.InvariantCulture) : 1) { Name = "Session" };
        var world = session.World;
        if (args.TryGetValue("hour", out var hour)) world.Clock.Minute = double.Parse(hour, CultureInfo.InvariantCulture) * 60;
        if (args.TryGetValue("advance", out var advance))
        {
            // --lived: the played person runs their own day meanwhile, as a resident, so their life fills in.
            var played = args.ContainsKey("lived") ? world.Agents.FirstOrDefault((a) => a.Role == "player") : null;
            if (played != null) played.Role = "resident";
            session.Advance(double.Parse(advance, CultureInfo.InvariantCulture));
            if (played != null) played.Role = "player";
        }
        if (args.TryGetValue("pace", out var pace)) world.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[int.Parse(pace)];
        if (shot != null) session.Running = false;
        if (args.ContainsKey("talk")) Talk(world);
        if (args.TryGetValue("queue", out var queued)) Queue(world, int.TryParse(queued, out var n) ? n : 3);
        if (args.TryGetValue("goal", out var goal))
        {
            Life.Ensure(world);
            var player = world.Agents.First((a) => a.Role == "player");
            LifeGoals.Choose(world, player, goal == "first" ? LifeGoals.Suggest(world, player)[0].Key : goal);
            LifeGoals.Check(world, player);
        }
        if (args.TryGetValue("guide", out var guided))
        {
            Guide.Begin(world);
            foreach (var step in guided.Split(',')) Guide.Do(world, step);
        }
        if (args.ContainsKey("needs")) Needs.SetNeedSet(world.Agents.First((a) => a.Role == "player"), "wellbeing");
        if (args.ContainsKey("alerts")) Alerts(world);
        if (args.ContainsKey("work")) WorkOf(world, args["work"] == "ask");
        if (args.TryGetValue("story", out var told)) StoryOf(world, told);
        if (args.ContainsKey("family")) FamilyOf(world, args["family"] == "ask");
        if (args.TryGetValue("card", out var example) && example is "created" or "child")
        {
            var owner = world.Agents.First(a => a.Role == "player");
            Town.Ensure(world).Rhythm = true;
            Life.Ensure(world);
            Family.Ensure(world);
            string? id;
            if (example == "created")
            {
                var member = Hearth.Core.Creator.CreatorDraft.MemberOf(owner) with
                {
                    First = "Alexandria-Clementine", Family = "Vale",
                    Look = Hearth.Core.Creator.CreatorDraft.FreshLook("feminine", 412),
                };
                id = Hearth.Core.Creator.CreatorDraft.AddAgent(world, owner.HouseholdId!, member)?.Id;
            }
            else id = Expect.Give(world, owner.Id, null, 8, "Pia", "feminine");
            if (world.Agents.FirstOrDefault(a => a.Id == id) is { } examplePerson)
            {
                (owner.X, owner.Z, examplePerson.X, examplePerson.Z) = (7, 5, 8, 5);
                args["card"] = SocialOffers.PERSON_TARGET + id;
            }
        }
        if (args.ContainsKey("invitation"))
        {
            var owner = world.Agents.First(a => a.Role == "player");
            Life.Ensure(world).Question = new PlayerQuestion
            {
                From = "jonah", To = owner.Id, Kind = "invite", Until = Life.Now(world) + 45,
                Line = "Jonah: “Fancy a walk on the Green tomorrow at six?”",
            };
        }
        if (args.ContainsKey("trouble"))
        {
            Life.Ensure(world);
            var owner = world.Agents.First(a => a.Role == "player");
            owner.Needs.Energy = 12;
            owner.Needs.Hunger = 16;
            session.Preview = s => s with
            {
                Life = (s.Life ?? new HudLife()) with
                {
                    Mood = -31, Emotion = "tired", EmotionLabel = "Tired",
                    AllCauses = [new("−14 Tired", -14, "need"), new("−11 Hungry", -11, "need"),
                        new("−7 Ren looked straight through me", -7, "memory") { Memory = "Day 1 · Ren looked straight through me" },
                        new("−4 Messy home", -4, "place"), new("+5 Laughed with Jonah", 5, "memory")],
                },
                Alerts = [new("rent", "Rent of 70 is due tonight", s.AgentId, 0, 0, 0, true)],
                Town = new TownView { Events = [new("music", "music", "Music under the pavilion", "Pavilion", s.Day,
                    s.Minute + 10, s.Minute + 100, "planned", true, false, 0, 0, 5, null, 0, "In ten minutes")] },
            };
        }
        if (args.TryGetValue("edge", out var edge))
        {
            Life.Ensure(world);
            var person = world.Agents.First(a => a.Id == "jonah");
            var player = world.Agents.First(a => a.Role == "player");
            (person.X, person.Z) = edge switch { "left" => (-6, 5), "right" => (22, 5), "top" => (8, -4), _ => (8, 16) };
            (player.X, player.Z) = (person.X + .35, person.Z + .2);
            session.Preview = s => s.Card is { } c ? s with
            {
                Card = c with { Title = "Jonah Bartholomew Longfellow",
                    Items = [.. c.Items, .. Enumerable.Range(1, 14).Select(i => new HudCardItem($"opening:{i}", $"Mention the reading room {i}", false, "")),
                        new HudCardItem("argue", "Have it out", false, "") { Refusal = "There’s nothing to fight about." }] },
            } : s;
        }
        if (args.ContainsKey("partner"))
        {
            Town.Ensure(world).Rhythm = true;
            Life.Ensure(world);
            Family.Ensure(world);
            var owner = world.Agents.First(a => a.Role == "player");
            var partner = world.Agents.First(a => a.Id == "soren");
            Life.Couple(world, owner, partner, "partners");
            SocialModel.Nudge(world, owner.Id, partner.Id, ("friendship", 80), ("attraction", 70), ("trust", 70));
            (owner.X, owner.Z, partner.X, partner.Z) = (7, 5, 9, 5);
            session.Preview = s => s.Card is { } c ? s with { Card = c with
            {
                Items = [.. c.Items.Where(i => i.Id != "argue"), new HudCardItem("argue", "Have it out", false, "") { Refusal = "There’s nothing to fight about." }]
            } } : s;
        }
        if (args.ContainsKey("refusals"))
        {
            Life.Ensure(world);
            var owner = world.Agents.First(a => a.Role == "player");
            var other = world.Agents.First(a => a.Id == "jonah");
            (owner.X, owner.Z, other.X, other.Z) = (7, 5, 9, 5);
            session.Preview = s => s.Card is { } c ? s with { Card = c with
            {
                Items = [.. c.Items, new HudCardItem("argue", "Have it out", false, "") { Refusal = "There’s nothing to fight about." },
                    new HudCardItem("date", "Ask on a date", false, "") { Refusal = "He’s your brother." }]
            } } : s;
        }
        if (args.TryGetValue("social", out var notice))
        {
            var life = Life.Ensure(world);
            var me = world.Agents.First(a => a.Role == "player");
            var other = world.Agents.First(a => LifeStages.RomanceFits(world, a, me));
            if (notice == "reminder")
            {
                world.Clock.Minute = 1035;
                Autonomy.Set(world, me, "low");
                Life.Couple(world, me, other, "dating");
                Life.BondOf(world, me.Id, other.Id)!.MeetingId = Happenings.HostGathering(world, other.Id, "plan_date",
                    $"Date with {Life.First(other)}", world.Clock.Day, 1080, 1260, "cinder-green", new[] { me.Id })!.Id;
            }
            else life.Question = new PlayerQuestion { From = other.Id, To = me.Id, Kind = "invite", Until = Life.Now(world) + 45,
                Line = $"{Life.First(other)}: “Can we catch up on the Green tomorrow at six?”" };
        }
        HudCapture.Invalidate(world);
        session.Capture();
        AddChild(session);

        hud = new GameHud { Name = "Hud" };
        if (args.TryGetValue("scale", out var scale)) Menu.Prefs.Now.Interface = float.Parse(scale, CultureInfo.InvariantCulture);
        // A plain stand-in for the play camera, so the action card has somewhere to hang.
        hud.Project = (p) =>
        {
            var size = GetViewport().GetVisibleRect().Size;
            var pan = args.ContainsKey("pan") ? Mathf.Clamp(frame - 16, 0, 22) * 3f : 0f;
            if (args.ContainsKey("distant") && p.Y < 1.5f) return new Vector2(size.X * 1.2f + pan, size.Y / 2);
            return new Vector2(size.X * 0.5f + pan + (p.X - 8f) * size.Y * 0.06f, size.Y * 0.55f + (p.Z - 5f) * size.Y * 0.045f - p.Y * size.Y * 0.05f);
        };
        hud.PictureChanged += (settings) => GD.Print($"[hud] picture {settings.Quality} scale {settings.Scale}");
        hud.Spots = (id) => world.Agents.FirstOrDefault((a) => a.Id == id) is { } who ? new Vector3((float)who.X, 0, (float)who.Z) : null;
        AddChild(hud);
        hud.Attach(session);
        AddChild(hints = new Menu.Hints());
        if (args.ContainsKey("menu"))
        {
            hud.Visible = false;
            AddChild(menu = new Menu.MenuLayer(new Menu.FakeMenuHost(session, args.ContainsKey("no-saves"))));
        }
    }

    Menu.MenuLayer? menu;
    Menu.Hints? hints;

    /// <summary><c>--family</c>: the played person with a partner, a baby, a child at school, parents and a niece; <c>--family=ask</c>: a partner asking.</summary>
    static void FamilyOf(World world, bool ask)
    {
        // (Families live by the lane's calendar, which the plain stand-in world leaves off.)
        Town.Ensure(world).Rhythm = true;
        Life.Ensure(world);
        Family.Ensure(world);
        var player = world.Agents.First((a) => a.Role == "player");
        var other = world.Agents.First((a) => a.HouseholdId != player.HouseholdId && LifeStages.RomanceFits(world, player, a));
        Life.Relocate(world, other, player.HouseholdId);
        Life.Couple(world, player, other, "living");
        Family.Pair(world, player.Id, other.Id);
        var state = Family.StateOf(world);
        if (ask)
        {
            state.Ask = new ChildAsk { From = other.Id, To = player.Id, Since = Life.Now(world) };
            return;
        }
        var frames = new[] { ("feminine", "Edda"), ("masculine", "Anton"), ("feminine", "Signe") };
        foreach (var (frame, name) in frames) state.People.Add(new TreePerson { Id = name.ToLowerInvariant(), Name = $"{name} {player.Name.Split(' ')[^1]}", Frame = frame, Died = 1, Aged = 84 });
        state.People.First((one) => one.Id == player.Id).Parents = new() { "edda", "anton" };
        var sister = state.People.First((one) => one.Id == "signe");
        (sister.Parents, sister.Died, sister.Aged) = (new() { "edda", "anton" }, null, null);
        state.People.First((one) => one.Id == "edda").Partners = new() { "anton" };
        Expect.Give(world, player.Id, other.Id, 9);
        Expect.Give(world, player.Id, other.Id, 6);
        Expect.Give(world, player.Id, other.Id, 0.4);
        state.Infants[^1].Crying = Life.Now(world);
        state.Infants[^1].Fed = 20;
        state.People.First((one) => one.Id == other.Id).Parents = new();
    }

    /// <summary><c>--work</c>: a played person some weeks into a job, with things made and neighbours asking; <c>--work=ask</c>: something has come up.</summary>
    /// <summary><c>--story=relative</c>: one of the situations put to the played person, or, where that does not hold for them here, the first that does; <c>--story=goal</c>: a goal at its turning.</summary>
    static void StoryOf(World world, string kind)
    {
        var town = Town.Ensure(world);
        (town.Rhythm, town.Costs) = (true, true);
        Life.Ensure(world);
        var me = world.Agents.First((a) => a.Role == "player");
        if (kind == "goal")
        {
            LifeGoals.Choose(world, me, "write");
            me.Life!.Goals!.Held[^1].Done.AddRange(new double[] { 0, 1 });
            return;
        }
        if (Director.Start(world, kind, me.Id)) return;
        var other = Situations.ALL.FirstOrDefault((def) => Director.Start(world, def.Id, me.Id));
        GD.Print($"[hud] {kind} does not hold for {me.Id}; showing {other?.Id ?? "nothing"}");
    }

    static void WorkOf(World world, bool ask)
    {
        var town = Town.Ensure(world);
        (town.Rhythm, town.Costs) = (true, true);
        Life.Ensure(world);
        var me = world.Agents.First((a) => a.Role == "player");
        Careers.TakeOn(world, me, "print-shop");
        var n = 0;
        foreach (var id in Skills.IDS) Skills.Practice(me, id, 6 + 11 * (n++ % 5));
        var book = me.Life!.Work!;
        (book.Boss, book.Crew) = (18, 40);
        var works = world.Life!.Works ??= new WorksState();
        works.Made.Add(new Made { Id = "made-1", Kind = "painting", Label = "Painting of the ferry at dusk", By = me.Id, Quality = 0.72, Day = System.Math.Floor(world.Clock.Day) });
        works.Made.Add(new Made { Id = "made-2", Kind = "basket", Label = "Basket of herbs", By = me.Id, Quality = 0.4, Day = System.Math.Floor(world.Clock.Day) });
        var other = world.Agents.First((a) => a.HouseholdId != me.HouseholdId);
        works.Repairs.Add(new Repair { Id = "job-3", HomeId = other.HouseholdId, For = other.Id, Label = "television", Marks = 13, Until = Life.Now(world) + 2000 });
        if (ask) (book.At, book.Day, book.Minutes, book.Effort, book.Ask, book.AskUntil) = ("print-shop", System.Math.Floor(world.Clock.Day), 100, 60, "late", Life.Now(world) + 100);
    }

    /// <summary><c>--alerts</c>: someone at home starving, a purse too thin for tonight's rent, a neighbour come round.</summary>
    static void Alerts(World world)
    {
        var player = world.Agents.First((a) => a.Role == "player");
        var member = world.Agents.FirstOrDefault((a) => a.HouseholdId == player.HouseholdId && a != player) ?? player;
        member.Needs.Hunger = 6;
        world.Economy = world.Economy with { Households = world.Economy.Households.Select((h) => h.Id == player.HouseholdId ? h with { Marks = 0, Envelopes = new(), Arrears = 4 } : h).ToList() };
        var guest = world.Agents.First((a) => a.HouseholdId != player.HouseholdId);
        world.Visits.Add(new Visit { GuestId = guest.Id, HostHouseholdId = player.HouseholdId, Since = Life.Now(world) });
    }

    /// <summary><c>--pops</c>: things happening to the household, as the sim would tell them.</summary>
    void Pops()
    {
        var world = session.World;
        var player = world.Agents.First((a) => a.Role == "player");
        Feedback.Goal(world, player.Id, "Cooking level 2", "Tidy cook: cooking leaves hardly any mess", false);
        Feedback.Skill(world, player, "cooking");
        var other = world.Agents.Where((a) => a.Role != "player" && a.Life != null).OrderBy((a) => a.Id, System.StringComparer.Ordinal).First();
        SocialModel.Nudge(world, other.Id, player.Id, ("friendship", 5), ("trust", 2));
        Life.Remember(world, other, "good_talk", $"Laughed with {Life.First(player)}", player.Id, 0.5, 40);
    }

    /// <summary>
    /// <c>--talk</c>: stand the played person and the nearest two residents together under the stand-in
    /// camera and let their conversation run a few beats, so the talk bubbles show.
    /// </summary>
    static void Talk(World world)
    {
        Life.Ensure(world);
        var player = world.Agents.First((a) => a.Role == "player");
        var others = world.Agents.Where((a) => a.Role != "player" && a.Life != null).OrderBy((a) => a.Id, System.StringComparer.Ordinal).Take(2).ToList();
        if (others.Count < 2) return;
        var spots = new[] { (player, 7.2, 5.0), (others[0], 8.6, 5.2), (others[1], 9.6, 4.4) };
        foreach (var (agent, x, z) in spots)
        {
            Actions.StopAction(world, agent);
            agent.Action = null;
            agent.Channels = null;
            agent.Queue = new List<QueuedUse>();
            agent.X = x;
            agent.Z = z;
            agent.Story = 0;
            agent.Needs.Social = 40;
        }
        SocialOffers.PerformSocial(world, others[0], others[1], "chat");
        SocialOffers.PerformSocial(world, others[0], player, "chat");
        // Let them settle into it until a line has just been said.
        for (var i = 0; i < 40; i++)
        {
            foreach (var (agent, _, _) in spots) agent.ThinkAt = Life.Now(world) + 60;
            SimLoop.Simulate(world, 0.5);
            var fresh = world.Society.Groups.Any((g) => g.Chat is { } c && c.Topic.Length > 0 && c.Reactions.Count > 0 && Life.Now(world) - c.At < 0.6);
            if (fresh && i > 8) break;
        }
        GD.Print($"[hud] household: {string.Join(",", world.Households.First((h) => h.Id == player.HouseholdId).MemberIds)}");
        GD.Print($"[hud] talk: {string.Join("; ", world.Society.Groups.Select((g) => $"{string.Join(",", g.MemberIds)} {g.Chat?.Topic} {g.Chat?.Line}"))}");
    }

    /// <summary><c>--card=standing</c>: someone the lane has an opinion of, stood under the stand-in camera.</summary>
    static string? Known(World world)
    {
        var known = world.Agents.Where((a) => a.Role != "player").OrderByDescending((a) => Repute.Of(world, a.Id).Sum((r) => r.Strength)).FirstOrDefault();
        if (known == null) return null;
        (known.X, known.Z, known.Story) = (8.5, 5, 0);
        return SocialOffers.PERSON_TARGET + known.Id;
    }

    /// <summary>Give the person something to do, so the queue pills show.</summary>
    static void Queue(World world, int count)
    {
        var player = world.Agents.First((a) => a.Role == "player");
        foreach (var obj in world.Objects.Where((o) => o.ChunkId == player.HomeChunkId && ObjectActions.OffersFor(o).Count > 0).Take(count))
        {
            Actions.QueueUse(world, player, obj.Id, ObjectActions.OffersFor(obj)[0].Id);
        }
    }

    public override void _Process(double delta)
    {
        frame++;
        if (frame == 3) Open();
        if (frame == 4 && args.TryGetValue("page", out var doing))
        {
            page = Menu.LoadingPage.Up(this, doing == "1" ? "" : doing.Replace('_', ' '), args.GetValueOrDefault("note", "").Replace('_', ' '));
            var far = double.Parse(args.GetValueOrDefault("far", "0"), CultureInfo.InvariantCulture);
            page.Far = () => far;
        }

        if (frame == 14 && args.ContainsKey("refusals")) hud.card.Turn(RingOffers.ROMANCE);
        if (frame == 14 && args.ContainsKey("unfold")) hud.queue.Toggle(true);
        if (frame == 32 && args.ContainsKey("check-press")) CheckPress();
        if (frame == 3 && menu != null) menu.Preview(args["menu"], args.ContainsKey("ask"));
        if (frame == frames - 25 && args.ContainsKey("pops")) Pops();
        if (frame == 4 && args.TryGetValue("toast", out var toast)) hud.Toast(toast);
        if (args.TryGetValue("keys", out var keys))
        {
            foreach (var press in keys.Split(','))
            {
                var at = press.Split('@');
                if (at.Length != 2 || int.Parse(at[1]) != frame) continue;
                var key = OS.FindKeycodeFromString(at[0]);
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
            }
        }
        if (shot != null && frame == frames)
        {
            if (args.ContainsKey("fit")) foreach (var fault in menu?.Fit() ?? hud.Fit()) GD.Print($"OVERFLOW {System.IO.Path.GetFileNameWithoutExtension(shot)}: {fault}");
            var image = GetViewport().GetTexture().GetImage();
            image.SavePng(shot);
            GD.Print($"[hud] saved {shot}");
            if (stops.Count == 0) { GetTree().Quit(); return; }
            foreach (var old in new Node?[] { hud, session, menu, hints, page }) { if (old == null) continue; RemoveChild(old); old.QueueFree(); }
            (menu, page) = (null, null);
            NextStop();
        }
    }

    void CheckPress()
    {
        bool Press(Control root, string pattern)
        {
            if (root.FindChild(pattern, true, false) is not BaseButton b || !b.IsVisibleInTree()) return false;
            b.EmitSignal(BaseButton.SignalName.Pressed);
            return true;
        }
        bool passed;
        if (args.ContainsKey("distant"))
            passed = Press(hud.aside.World, "Need_*") && session.LastCommand is HudCommand.Look;
        else if (args.ContainsKey("refusals"))
            passed = Press(hud.card.Root, "AskAgain") && session.LastCommand is HudCommand.AskAgain;
        else
        {
            passed = hud.aside.Showing && Press(hud.aside, "Decline") && session.LastCommand is HudCommand.SocialReply;
        }
        GD.Print($"PRESS {(passed ? "PASS" : "FAIL")} {shot}");
    }

    void Open()
    {
        if (!args.TryGetValue("open", out var open)) return;
        foreach (var what in open.Split(','))
        {
            switch (what)
            {
                case "picture": hud.picture.Toggle(true); break;
                case "people": hud.menus.TogglePeople(true); break;
                case "homes": hud.homes.Toggle(true); break;
                case "wardrobe": hud.wardrobe.Toggle(true); break;
                case "goals": hud.goals.Toggle(true); break;
                case "work": hud.work.Toggle(true, args.TryGetValue("tab", out var tab) ? tab : null); break;
                case "purse": hud.purse.Toggle(true); break;
                case "more": hud.OpenMore(); break;
                case "needs": hud.needs.Toggle(true); break;
                case "mood": hud.ToggleFeelings(); break;
                case "week": hud.Week.Toggle(true); break;
                case "journal": hud.pages.Toggle(true, args.TryGetValue("person", out var person) ? person : null); break;
                case "family": hud.family.Toggle(true, args.TryGetValue("person", out var kin) ? kin : null); break;
                case "recap": hud.pages.Offer(session.State?.Journal, args.ContainsKey("read")); break;
                case "card":
                    var player = session.World.Agents.First((a) => a.Role == "player");
                    var id = args.TryGetValue("card", out var c) ? c
                        : session.World.Objects.Where((o) => o.ChunkId == player.HomeChunkId && ObjectActions.OffersFor(o).Count > 1).Select((o) => o.Id).FirstOrDefault();
                    if (id == "standing") id = Known(session.World);
                    if (id != null)
                    {
                        hud.OpenCard(id);
                        session.Capture();
                    }
                    break;
            }
        }
    }
}
