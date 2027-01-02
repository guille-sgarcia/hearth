using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Hud;
using Hearth.Hud.Glass;
using static Hearth.Hud.HudParts;
using Action = System.Action;
using Control = Godot.Control;
using Life = Hearth.Core.Sim.Life;

namespace Hearth.Menu;

/// <summary>
/// The page that begins a new game, three ways: a household of Cinder Lane classic, one of a lane of other people (made
/// from a number, and made again as often as asked), or people of the player's own moved into a house on either.
/// </summary>
public sealed partial class MenuLayer
{
    static readonly (string Id, string Label, string Tip)[] STARTS =
    {
        ("classic", "Cinder Lane classic", "The nine people the lane has always had"),
        ("fresh", "A new lane", "The same houses, and other people in them: families, old friends, old quarrels"),
        ("own", "Your own household", "One to eight people of your own, moved in on the first morning"),
    };
    static readonly (string Label, double Marks, string Tip)[] PURSES =
    {
        ("Nothing", 0, "Not a mark. There is food for a day or two in the cupboard"),
        ("Next to nothing", 12, "Two days' food. Somebody had better find work"),
        ("Enough", HouseholdPlan.USUAL_PURSE, "A week or so, with care"),
        ("Comfortable", 150, "Room for a mistake or two"),
        ("Plenty", 400, "Most of a house, or a very good bed"),
    };

    string start = "classic";
    StoryOptions stories = new(Crime.NEW_GAMES, true);
    double freshSeed = Math.Floor(GD.Randf() * 100000) + 1;
    readonly Dictionary<(string Lane, double Seed), (List<StartHome> Homes, List<StartHouse> Houses)> lanes = new();
    /// <summary>The lanes being looked up now: the classic one from the title on, so that the page never opens empty.</summary>
    readonly HashSet<(string Lane, double Seed)> looking = new();
    string? homeId, personId;

    HouseholdPlan? own;
    string ownLane = NewGames.FRESH;
    int opened;

    string LaneNow => start == "own" ? ownLane : start;
    (string, double) LaneKey => (LaneNow, LaneNow == NewGames.FRESH ? freshSeed : NewGames.CLASSIC_SEED);

    void NewPage(string way)
    {
        if (STARTS.Any((one) => one.Id == way)) start = way;
        Head("New game");
        foreach (var (id, label, tip) in STARTS)
        {
            var tab = new Pill(label, Kit.Clear, 19, 660) { Name = $"Start-{id}", High = 44, Pad = 14, Tip = tip, On = id == start };
            tab.Pressed += () => { if (start != id) { start = id; Open("new"); } };
            tabs.AddChild(tab);
        }
        DrawStart();
    }

    /// <summary>What on the page has a name in it that is being typed: told again letter by letter, without anything being drawn anew.</summary>
    readonly List<Action> retell = new();
    void Tell(Action line) { line(); retell.Add(line); }

    void DrawStart()
    {
        retell.Clear();
        Clear(body);
        Clear(sheetFoot);
        if (!lanes.TryGetValue(LaneKey, out var lane))
        {
            status.Text = "Looking up and down the lane…";
            LookUp(LaneKey);
            return;
        }
        status.Text = "";
        // (Their pictures are asked for by names of their own: somebody of the day behind the menu may be called the same.)
        Faces.Guests(start == "own" ? new() : lane.Homes.SelectMany((home) => home.People).GroupBy((one) => one.Id).ToDictionary((one) => FaceOf(one.Key), (one) => new Faces.Guest(one.Key, one.First().Look, one.First().Stage)));
        // (The street behind it is the classic one, and shows who is chosen there; no stranger's house with other people before it.)
        if (title && (start != "classic" || lane.Homes.Count == 0)) host.FocusHome("", null);
        if (start == "own") DrawOwn(lane.Houses);
        else DrawHomes(lane.Homes);
        body.AddChild(GlassSheet.Card(new StoryOptionsRow(stories, change =>
        {
            stories = change.Verb == "dark" ? stories with { Dark = change.Target } : stories with { Petty = change.Target == "on" };
        }).Row));
        Relayout();
    }

    async void LookUp((string Lane, double Seed) key)
    {
        if (!looking.Add(key)) return;
        try { lanes[key] = (await host.Homes(key.Lane, key.Seed), await host.Houses(key.Lane, key.Seed)); }
        catch (Exception error) { if (IsInstanceValid(this) && IsInsideTree() && page == "new" && LaneKey == key) Say(error.Message); return; }
        finally { looking.Remove(key); }
        // (The menu may have been shut, and freed, while the lane was being looked up.)
        if (!IsInstanceValid(this) || !IsInsideTree() || page != "new" || LaneKey != key) return;
        DrawStart();
        if (GetViewport().GuiGetFocusOwner() == null) FocusFirst(body);
    }

    string FaceOf(string id) => $"{Faces.GUEST}{LaneNow}:{LaneKey.Item2:0}:{id}";

    static (string Label, Action? Press) Way(string label, Action press) => (label, press);

    /// <summary>Everything on the page the keyboard can stand on, in order.</summary>
    static List<Control> Stops(Control inside)
    {
        var list = new List<Control>();
        foreach (var child in inside.GetChildren().OfType<Control>())
        {
            if (child.IsQueuedForDeletion()) continue;
            if (child.FocusMode == Control.FocusModeEnum.All) list.Add(child);
            list.AddRange(Stops(child));
        }
        return list;
    }

    /// <summary>Draw again where the page stood, with the keyboard on the same thing: the one named, else the one it was on, else whatever stands there now.</summary>
    void Redraw(string? focus = null)
    {
        var at = scroll.ScrollVertical;
        var held = GetViewport().GuiGetFocusOwner();
        var place = held == null ? -1 : Stops(body).IndexOf(held);
        focus ??= place >= 0 && !held!.Name.ToString().StartsWith('@') ? held.Name.ToString() : null;
        DrawStart();
        Later(scroll, () =>
        {
            scroll.ScrollVertical = at;
            if (!KeyboardNav) return;
            var stops = Stops(body);
            var to = focus == null ? null : stops.FirstOrDefault((one) => one.Name == focus);
            if (to == null && place >= 0 && stops.Count > 0) to = stops[Math.Min(place, stops.Count - 1)];
            to?.GrabFocus();
        });
    }

    /// <summary>When the mouse button that is down has come up again, and what it was on has heard of it: a page drawn anew under a click loses the click.</summary>
    async void AfterClick(Action what)
    {
        do await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        while (IsInstanceValid(this) && IsInsideTree() && Input.IsMouseButtonPressed(MouseButton.Left));
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(this) && IsInsideTree() && page == "new" && !busy) what();
    }

    /// <summary>The number the lane is made from: to read, to copy for somebody, and to type in one that was given. The same number is the same people.</summary>
    HBoxContainer SeedRow()
    {
        var row = Kit.Row(8);
        var label = Kit.Words("Lane number", 18, 560, Kit.Soft);
        label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(label);
        var number = new TextField("", wide: 150) { Name = "LaneNumber", Text = $"{freshSeed:0}", MaxLength = 9, Clears = false, TooltipText = "The same number is always the same lane" };
        void Take(string typed)
        {
            var digits = new string(typed.Where(char.IsAsciiDigit).ToArray());
            if (!double.TryParse(digits, out var seed) || seed < 1 || seed == freshSeed) { number.Text = $"{freshSeed:0}"; return; }
            (freshSeed, homeId, personId) = (seed, null, null);
            if (own != null) own = own with { House = null };
            AfterClick(() => Redraw());
        }
        number.TextSubmitted += Take;
        number.FocusExited += () => Later(number, () => { if (IsInstanceValid(this) && number.IsInsideTree()) Take(number.Text); });
        row.AddChild(number);
        // (It says so itself: a line under the page would push what is on it about.)
        var copy = Small("Copy", "To give to somebody else", "Copy");
        copy.Pressed += () => { DisplayServer.ClipboardSet($"{freshSeed:0}"); copy.Text = "Copied"; };
        row.AddChild(copy);
        return row;
    }

    /// <summary>A button among the rest of the page; <paramref name="on"/>: the one of several that is chosen.</summary>
    static Pill Small(string label, string tip, string name, Action? press = null, bool on = false)
    {
        var pill = new Pill(label, Kit.Clear, 19, 640) { Name = name, High = 44, Pad = 16, Tip = tip, On = on };
        if (press != null) pill.Pressed += press;
        return pill;
    }

    static Label Section(string text) => Kit.Words(text, 21, 720, Kit.Ink);
    static Label Small(string text) => Kit.Words(text, 18, 560, Kit.Soft);

    static HFlowContainer Flow()
    {
        var flow = Kit.Flow(8);
        flow.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return flow;
    }

    // ---- somebody who lives there

    void DrawHomes(List<StartHome> homes)
    {
        var picked = homes.FirstOrDefault((home) => home.Id == homeId) ?? homes[0];
        homeId = picked.Id;
        var person = picked.People.FirstOrDefault((one) => one.Id == personId) ?? picked.People[0];
        personId = person.Id;
        if (start == "classic") host.FocusHome(picked.Id, person.Id);
        var top = Kit.Row(8);
        var asking = Section("Who will you play?");
        asking.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        asking.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        top.AddChild(asking);
        if (start == "fresh") top.AddChild(Small("Other people", "Another lane altogether", "OtherPeople", () => { freshSeed = Math.Floor(GD.Randf() * 100000) + 1; (homeId, personId) = (null, null); Redraw("OtherPeople"); }));
        body.AddChild(top);
        if (start == "fresh") body.AddChild(SeedRow());
        foreach (var home in homes)
        {
            var column = Kit.Column(10);
            var card = GlassSheet.Card(column, 14, 12);
            card.Name = $"Home-{home.Id}";
            var head = Kit.Row(10);
            var name = Kit.Words(home.Name, 24, 750, Kit.Ink);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            head.AddChild(name);
            var facts = Kit.Words($"{home.Tenure} · {home.Marks:0} marks", 18, 600, Kit.Soft, figures: true);
            facts.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            head.AddChild(facts);
            column.AddChild(head);
            if (home.About.Length > 0) column.AddChild(Small(home.About));
            var people = Kit.Flow(10);
            foreach (var one in home.People) people.AddChild(PersonCard(home, one, one == person));
            column.AddChild(people);
            body.AddChild(card);
        }
        Foot(() => ($"{person.Name}, {picked.Name}", null), "Make them my own", "Their looks and clothes first, in the creator; then the first morning");
    }

    GlassCard PersonCard(StartHome home, StartPerson person, bool chosen)
    {
        var face = Kit.Row(10);
        face.AddChild(new HeadRound(52).Of(FaceOf(person.Id), person.Name, person.Wool).Plain());
        var words = Kit.Column(2);
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        words.AddChild(Kit.Words(person.Name, 20, 700, Kit.Ink));
        words.AddChild(Kit.Words(person.Line, 18, 540, Kit.Soft));
        face.AddChild(words);
        if (chosen) face.AddChild(Kit.Icon("check-circle", 20, Kit.Plus));
        return new GlassCard(face, () => { (homeId, personId) = (home.Id, person.Id); Redraw($"Person-{person.Id}"); }, $"Play {person.Name} first") { Name = $"Person-{person.Id}", On = chosen };
    }

    void Foot(Func<(string Line, string? Problem)> says, string makeOver, string tip)
    {
        var foot = Kit.Row(10);
        var chosen = Kit.Words("", 18, 660, Kit.Ink, wrap: true, most: 200);
        chosen.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chosen.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        // (Room for the longest thing it says, so that the buttons beside it stay where they are as it changes.)
        chosen.CustomMinimumSize = new Vector2(200, start == "own" ? 72 * (float)Prefs.Now.TextSize : 0);
        foot.AddChild(chosen);
        var dress = new Pill(makeOver, Kit.Clear, 19, 640) { Name = "Dress", Icon = "palette", High = 46, Pad = 16, Tip = tip, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        dress.Pressed += () => Start(true);
        var play = new Pill("Begin", Kit.Green, 20, 740) { Name = "Begin", Icon = "play", High = 46, Tip = "The first morning, as they are", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        play.Pressed += () => Start(false);
        Tell(() =>
        {
            var (line, problem) = says();
            chosen.Text = problem ?? line;
            dress.Refuse(problem);
            play.Refuse(problem);
        });
        foot.AddChild(dress);
        foot.AddChild(play);
        sheetFoot.AddChild(foot);
    }

    void Start(bool makeOver)
    {
        var (lane, seed) = LaneKey;
        var game = new NewGame(lane, seed) { Dark = stories.Dark, Petty = stories.Petty };
        if (start == "own") game = game with { Own = own, Play = opened };
        else if (homeId != null && personId != null) game = game with { HouseholdId = homeId, AgentId = personId };
        else { Say("That lane has other people in it. Who will you play?"); return; }
        Do("The first morning…", () => host.Begin(game, makeOver), day: true);
    }

    // ---- people of one's own

    /// <summary>One of several answers, with the one that holds now marked.</summary>
    void Among(string heading, string now, (string Label, Action? Press)[] answers)
    {
        Ask(heading, "", answers);
        foreach (var pill in askBody.FindChildren("*", "", true, false).OfType<Pill>()) (pill.Ground, pill.On) = (Kit.Clear, pill.Text == now);
    }

    static double Dice() => Math.Floor(GD.Randf() * 1e6);

    void Change(HouseholdPlan next, string? focus = null)
    {
        own = next;
        opened = Math.Clamp(opened, 0, Math.Max(0, next.People.Count - 1));
        Redraw(focus);
    }

    void DrawOwn(List<StartHouse> houses)
    {
        own ??= HouseholdPlan.Fresh(Dice());
        var plan = own;
        body.AddChild(Section("Who lives there?"));
        for (var i = 0; i < plan.People.Count; i++) body.AddChild(i == opened ? OpenCard(plan, i) : ShutCard(plan, i));
        if (plan.People.Count < HouseholdPlan.MOST)
        {
            var add = Small("Add someone", $"Up to {HouseholdPlan.MOST}, of any age. A child under five comes with a cot", "AddPerson", () => { opened = own!.People.Count; Change(own.Add(Dice())); });
            add.Icon = "plus";
            add.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            body.AddChild(add);
        }

        body.AddChild(Section("In the purse"));
        var purses = Flow();
        foreach (var (label, marks, tip) in PURSES) purses.AddChild(Small($"{label} · {marks:0}", tip, $"Purse-{marks:0}", () => Change(own! with { Purse = marks }, $"Purse-{marks:0}"), plan.Purse == marks));
        body.AddChild(purses);

        body.AddChild(Section("Neighbours"));
        var which = Flow();
        foreach (var (id, label, tip) in STARTS.Where((one) => one.Id != "own"))
            which.AddChild(Small(label, tip, $"Lane-{id}", () => { ownLane = id; own = own! with { House = null }; Redraw($"Lane-{id}"); }, ownLane == id));
        body.AddChild(which);
        if (ownLane == NewGames.FRESH) body.AddChild(SeedRow());

        body.AddChild(Section("Which house?"));
        var beds = plan.People.Count((person) => person.Years >= 5);
        var going = houses.FirstOrDefault((house) => house.Id == plan.House)
            ?? houses.FirstOrDefault((house) => house.Occupants.Length == 0 && house.Sleeps >= beds) ?? houses.FirstOrDefault((house) => house.Sleeps >= beds) ?? houses[0];
        var list = Flow();
        foreach (var house in houses)
        {
            var words = Kit.Column(0);
            words.AddChild(Kit.Words(house.Name, 20, 700, Kit.Ink));
            words.AddChild(Small(house.Occupants.Length == 0 ? $"Empty · sleeps {house.Sleeps}" : $"Sleeps {house.Sleeps}"));
            list.AddChild(new GlassCard(words, () => Change(own! with { House = house.Id }, $"House-{house.Id}"),
                house.Occupants.Length == 0 ? "It stands empty" : $"{house.Occupants} would live somewhere else, and never have been here") { Name = $"House-{house.Id}", On = house == going });
        }
        body.AddChild(list);
        var notes = new List<string>();
        if (going.Occupants.Length > 0) notes.Add($"In this game {going.Occupants} will never have lived at {going.Name}.");
        if (NewGames.Beds(going, plan) is { Length: > 0 } short_) notes.Add(short_);
        if (notes.Count > 0) body.AddChild(Kit.Words(string.Join(" ", notes), 18, 560, Kit.Soft, wrap: true, most: 300));

        Foot(() =>
        {
            var first = own!.People.ElementAtOrDefault(opened) is { } now && Grown.Is(now.Years) ? now : own.People.FirstOrDefault((person) => Grown.Is(person.Years));
            return (first != null ? $"{going.Name}, played as {first.First} first" : "", own.Problem());
        }, "Dress them first", "Their looks and clothes, in the creator; then the first morning");
    }

    static string Site(string? career) => Workplaces.WORK_SITES.FirstOrDefault((site) => site.CareerId == career)?.Name ?? "No work";

    static string TiesLine(HouseholdPlan plan, int at)
    {
        var parts = new List<string>();
        for (var other = 0; other < plan.People.Count; other++)
            if (other != at && (plan.TieOf(at, other) ?? plan.KinOf(at, other)) is { } kind) parts.Add($"{HouseholdPlan.LabelOf(kind).ToLowerInvariant()} of {plan.People[other].First}");
        return parts.Count == 0 ? "" : char.ToUpperInvariant(parts[0][0]) + string.Join(", ", parts)[1..];
    }

    GlassCard ShutCard(HouseholdPlan plan, int at)
    {
        var person = plan.People[at];
        var words = Kit.Column(0);
        words.AddChild(Kit.Words(person.Name.Length > 0 ? person.Name : "Nobody yet", 20, 700, Kit.Ink));
        var about = Kit.Words("", 18, 560, Kit.Soft, wrap: true, most: 300);
        words.AddChild(about);
        Tell(() => about.Text = string.Join(" · ", new[] { $"{person.Years:0}", person.Career != null ? Site(person.Career) : "", TiesLine(own!, at) }.Where((part) => part.Length > 0)));
        return new GlassCard(words, () => { opened = at; Redraw($"Own-{at}"); }, "Change them") { Name = $"Own-{at}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    }

    GlassSheet OpenCard(HouseholdPlan plan, int at)
    {
        var person = plan.People[at];
        var column = Kit.Column(12);
        var card = GlassSheet.Card(column, 14, 12);
        card.Name = $"Own-{at}";

        var names = Kit.Row(8);
        string First() => own!.People.ElementAtOrDefault(at)?.First ?? "";
        TextField Word(string name, string text, string hint, Func<PlanPerson, string, PlanPerson> set)
        {
            // (Typed letters go in at once, and what else on the page has the name in it says so at once. Nothing is drawn again, now or on leaving: that took
            // the next click with it, and the keyboard back to the top.)
            var line = new TextField(hint, (typed) => { own = own!.Edit(at, (one) => set(one, typed)); foreach (var tell in retell) tell(); }, wide: 120) { Name = name, Text = text, MaxLength = 20, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            line.TextSubmitted += (_) => line.FindNextValidFocus()?.GrabFocus();
            return line;
        }
        names.AddChild(Word("FirstName", person.First, "First name", (one, text) => one with { First = text }));
        names.AddChild(Word("FamilyName", person.Family, "Family name", (one, text) => one with { Family = text }));
        if (plan.People.Count > 1)
        {
            var away = new MiniButton("trash", Kit.Ink) { Name = "TakeOut" };
            away.Pressed += () => Change(own!.Remove(at));
            Tell(() => away.Tip = $"Take {First()} out");
            names.AddChild(away);
        }
        column.AddChild(names);

        var facts = Flow();
        Pill Years(string label, double by, string tip) => Small(label, tip, $"Years{by:0}", () => Change(own!.Edit(at, (one) => one with { Years = one.Years + by }), $"Years{by:0}"));
        foreach (var (label, by) in new[] { ("−10", -10.0), ("−1", -1) }) facts.AddChild(Years(label, by, "Younger"));
        var age = Kit.Words(person.Years < 1 ? "A baby" : person.Years == 1 ? "1 year old" : $"{person.Years:0} years old", 20, 700, Kit.Ink);
        age.CustomMinimumSize = new Vector2(128 * (float)Prefs.Now.TextSize, 0);
        age.HorizontalAlignment = HorizontalAlignment.Center;
        age.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        facts.AddChild(age);
        foreach (var (label, by) in new[] { ("+1", 1.0), ("+10", 10) }) facts.AddChild(Years(label, by, "Older"));
        column.AddChild(facts);
        facts = Flow();
        foreach (var (frame, label) in new[] { ("feminine", CreatorText.FrameFeminine), ("masculine", CreatorText.FrameMasculine) })
            facts.AddChild(Small(label, "The body they begin with; the creator changes all of it", $"Frame-{frame}", () => Change(own!.Edit(at, (one) => one with { Frame = frame }), $"Frame-{frame}"), person.Frame == frame));
        if (HouseholdPlan.Hired(person.Years))
        {
            var work = Small($"Work: {Site(person.Career)}", "A first post at one of the lane's workplaces, or none", "Work", () => Among($"Where does {First()} work?", Site(own!.People[at].Career), Workplaces.WORK_SITES
                .Where((site) => site.CareerId == person.Career || own!.Posts(site.CareerId) < HouseholdPlan.POSTS)
                .Select((site) => Way(site.Name, () => Change(own!.Edit(at, (one) => one with { Career = site.CareerId }), "Work"))).Append(Way("No work", () => Change(own!.Edit(at, (one) => one with { Career = null }), "Work"))).ToArray()));
            facts.AddChild(work);
        }
        else if (Grown.Is(person.Years)) facts.AddChild(Small($"Retired: nobody is taken on after {Lodging.RETIRES:0}"));
        column.AddChild(facts);

        if (person.Years >= 5)
        {
            column.AddChild(Small("By nature"));
            var nature = Flow();
            foreach (var trait in Life.TRAITS)
            {
                var on = person.Traits.Contains(trait.Id);
                nature.AddChild(Small(trait.Label, on ? "Leave it to chance" : "What is not chosen is left to chance", $"Trait-{trait.Id}", () => Change(own!.Edit(at, (one) => one with { Traits = new Backstory { Traits = one.Traits }.WithTrait(trait.Id, !on).Traits }), $"Trait-{trait.Id}"), on));
            }
            column.AddChild(nature);
        }

        if (plan.People.Count > 1)
        {
            var asked = Small("");
            Tell(() => asked.Text = $"What is {(First().Length > 0 ? First() : "this one")} to the others?");
            column.AddChild(asked);
            var ties = Flow();
            for (var other = 0; other < plan.People.Count; other++)
            {
                if (other == at) continue;
                var (to, them) = (other, plan.People[other]);
                var now = HouseholdPlan.LabelOf(plan.TieOf(at, other) ?? plan.KinOf(at, other));
                var tie = Small($"{them.First}: {now.ToLowerInvariant()}", "", $"Tie-{to}", () => Among($"What is {First()} to {them.First}?", now, plan.Options(at, to)
                    .Select((kind) => Way(HouseholdPlan.LabelOf(kind), () => Change(own!.Relate(at, to, kind), $"Tie-{to}"))).Append(Way(HouseholdPlan.LabelOf(null), () => Change(own!.Relate(at, to, null), $"Tie-{to}"))).ToArray()));
                ties.AddChild(tie);
            }
            column.AddChild(ties);
        }
        return card;
    }
}
