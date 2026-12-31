using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Creator;
using Hearth.Hud;
using static Hearth.Hud.HudParts;
using Action = System.Action;
using Control = Godot.Control;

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
    double freshSeed = Math.Floor(GD.Randf() * 100000) + 1;
    readonly Dictionary<(string Lane, double Seed), (List<StartHome> Homes, List<StartHouse> Houses)> lanes = new();
    string? homeId, personId;

    HouseholdPlan? own;
    string ownLane = NewGames.FRESH;
    int opened;

    string LaneNow => start == "own" ? ownLane : start;
    (string, double) LaneKey => (LaneNow, LaneNow == NewGames.FRESH ? freshSeed : NewGames.CLASSIC_SEED);

    void NewPage(string way)
    {
        if (STARTS.Any((one) => one.Id == way)) start = way;
        Head("house-line", "New game");
        foreach (var (id, label, tip) in STARTS)
        {
            var tab = Button("TopicPill", label, () => { start = id; Open("new"); }, tip, toggle: true);
            tab.SetPressedNoSignal(id == start);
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
        if (start == "own") DrawOwn(lane.Houses);
        else DrawHomes(lane.Homes);
        Relayout();
    }

    async void LookUp((string Lane, double Seed) key)
    {
        try { lanes[key] = (await host.Homes(key.Lane, key.Seed), await host.Houses(key.Lane, key.Seed)); }
        catch (Exception error) { if (IsInstanceValid(this) && IsInsideTree()) Say(error.Message); return; }
        // (The menu may have been shut, and freed, while the lane was being looked up.)
        if (!IsInstanceValid(this) || !IsInsideTree() || page != "new" || LaneKey != key) return;
        DrawStart();
        FocusFirst(body);
    }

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
        var row = Row(8);
        var label = Text("MetaLabel", "Lane number");
        label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(label);
        var number = Line($"{freshSeed:0}");
        number.Name = "LaneNumber";
        number.MaxLength = 9;
        number.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        number.CustomMinimumSize = new Vector2(130, 0);
        number.TooltipText = "The same number is always the same lane";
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
        row.AddChild(Button("SheetButton", "Copy", () => { DisplayServer.ClipboardSet($"{freshSeed:0}"); Say($"Lane {freshSeed:0} copied"); }, "To give to somebody else"));
        return row;
    }

    static HFlowContainer Flow()
    {
        var flow = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 8);
        flow.AddThemeConstantOverride("v_separation", 8);
        return flow;
    }

    // ---- somebody who lives there

    void DrawHomes(List<StartHome> homes)
    {
        var picked = homes.FirstOrDefault((home) => home.Id == homeId) ?? homes[0];
        homeId = picked.Id;
        var person = picked.People.FirstOrDefault((one) => one.Id == personId) ?? picked.People[0];
        personId = person.Id;
        var top = Row(8);
        var asking = Text("SectionLabel", "Who will you play?");
        asking.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        asking.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        top.AddChild(asking);
        if (start == "fresh") top.AddChild(Button("SheetButton", "Other people", () => { freshSeed = Math.Floor(GD.Randf() * 100000) + 1; (homeId, personId) = (null, null); DrawStart(); }, "Another lane altogether"));
        body.AddChild(top);
        if (start == "fresh") body.AddChild(SeedRow());
        foreach (var home in homes)
        {
            var card = Make<PanelContainer>("FlatCard", $"Home-{home.Id}");
            var column = Column(8);
            card.AddChild(column);
            var head = Row(10);
            var name = Text("CardTitle", home.Name);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            head.AddChild(name);
            var facts = Text("MetaLabel", string.Join(" · ", new[] { home.About, home.Tenure, $"{home.Marks:0} marks" }.Where((part) => part.Length > 0)));
            facts.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            head.AddChild(facts);
            column.AddChild(head);
            var people = Flow();
            foreach (var one in home.People) people.AddChild(PersonCard(home, one, one == person));
            column.AddChild(people);
            body.AddChild(card);
        }
        Foot($"{person.Name}, {picked.Name}", null, "Make them my own", "Their looks and clothes first, in the creator; then the first morning");
    }

    Button PersonCard(StartHome home, StartPerson person, bool chosen)
    {
        var face = Row(8);
        var picture = new Portrait { CustomMinimumSize = new Vector2(38, 50), MouseFilter = Control.MouseFilterEnum.Ignore };
        picture.SetLook(person.Look);
        face.AddChild(picture);
        var words = Column(0);
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        words.AddChild(Text("GoalTitle", person.Name));
        words.AddChild(Text("MetaLabel", person.Line));
        face.AddChild(words);
        if (chosen) face.AddChild(HudIcons.Icon("check-circle", 18, HudTheme.Green));
        var button = Composed("CardItem", face, () => { (homeId, personId) = (home.Id, person.Id); Redraw($"Person-{person.Id}"); }, $"Play {person.Name} first");
        button.Name = $"Person-{person.Id}";
        button.ToggleMode = true;
        button.SetPressedNoSignal(chosen);
        return button;
    }

    void Foot(string line, string? problem, string makeOver, string tip) => Foot(() => (line, problem), makeOver, tip);

    void Foot(Func<(string Line, string? Problem)> says, string makeOver, string tip)
    {
        sheetFoot.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        var foot = Row(8);
        var chosen = Text("BodyLabel", "", wrap: true);
        chosen.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chosen.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        foot.AddChild(chosen);
        var dress = Button("SheetButton", makeOver, () => Start(true), tip).With("palette");
        var play = Button("PrimaryButton", "Begin", () => Start(false), "The first morning, as they are");
        play.Name = "Begin";
        dress.Name = "Dress";
        Tell(() =>
        {
            var (line, problem) = says();
            chosen.Text = problem ?? line;
            dress.Disabled = play.Disabled = problem != null;
        });
        foot.AddChild(dress);
        foot.AddChild(play);
        sheetFoot.AddChild(foot);
    }

    void Start(bool makeOver)
    {
        var (lane, seed) = LaneKey;
        var game = new NewGame(lane, seed);
        if (start == "own") game = game with { Own = own, Play = opened };
        else if (homeId != null && personId != null) game = game with { HouseholdId = homeId, AgentId = personId };
        else { Say("That lane has other people in it. Who will you play?"); return; }
        Do("The first morning…", () => host.Begin(game, makeOver));
    }

    // ---- people of one's own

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
        body.AddChild(Text("SectionLabel", "Who lives there?"));
        for (var i = 0; i < plan.People.Count; i++) body.AddChild(i == opened ? OpenCard(plan, i) : ShutCard(plan, i));
        if (plan.People.Count < HouseholdPlan.MOST)
        {
            var add = Button("SheetButton", "Add someone", () => { opened = own!.People.Count; Change(own.Add(Dice())); }, $"Up to {HouseholdPlan.MOST}, of any age. A child under five comes with a cot");
            add.Name = "AddPerson";
            add.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            body.AddChild(add);
        }

        body.AddChild(Text("SectionLabel", "In the purse"));
        var purses = Flow();
        foreach (var (label, marks, tip) in PURSES) purses.AddChild(Pill($"{label} · {marks:0}", plan.Purse == marks, () => Change(own! with { Purse = marks }, $"Purse-{marks:0}"), tip, $"Purse-{marks:0}"));
        body.AddChild(purses);

        body.AddChild(Text("SectionLabel", "Neighbours"));
        var which = Flow();
        foreach (var (id, label, tip) in STARTS.Where((one) => one.Id != "own"))
            which.AddChild(Pill(label, ownLane == id, () => { ownLane = id; own = own! with { House = null }; Redraw($"Lane-{id}"); }, tip, $"Lane-{id}"));
        body.AddChild(which);
        if (ownLane == NewGames.FRESH) body.AddChild(SeedRow());

        body.AddChild(Text("SectionLabel", "Which house?"));
        var beds = plan.People.Count((person) => person.Years >= 5);
        var going = houses.FirstOrDefault((house) => house.Id == plan.House)
            ?? houses.FirstOrDefault((house) => house.Occupants.Length == 0 && house.Sleeps >= beds) ?? houses.FirstOrDefault((house) => house.Sleeps >= beds) ?? houses[0];
        var list = Flow();
        foreach (var house in houses)
        {
            var words = Column(0);
            words.AddChild(Text("GoalTitle", house.Name));
            words.AddChild(Text("MetaLabel", house.Occupants.Length == 0 ? $"Empty · sleeps {house.Sleeps}" : $"Sleeps {house.Sleeps}"));
            var button = Composed("CardItem", words, () => Change(own! with { House = house.Id }, $"House-{house.Id}"),
                house.Occupants.Length == 0 ? "It stands empty" : $"{house.Occupants} would live somewhere else, and never have been here");
            button.Name = $"House-{house.Id}";
            button.ToggleMode = true;
            button.SetPressedNoSignal(house == going);
            list.AddChild(button);
        }
        body.AddChild(list);
        var notes = new List<string>();
        if (going.Occupants.Length > 0) notes.Add($"In this game {going.Occupants} will never have lived at {going.Name}.");
        if (NewGames.Beds(going, plan) is { Length: > 0 } short_) notes.Add(short_);
        if (notes.Count > 0) body.AddChild(Text("NoteLabel", string.Join(" ", notes), wrap: true));

        Foot(() =>
        {
            var first = own!.People.ElementAtOrDefault(opened) is { } now && Grown.Is(now.Years) ? now : own.People.FirstOrDefault((person) => Grown.Is(person.Years));
            return (first != null ? $"{going.Name}, played as {first.First} first" : "", own.Problem());
        }, "Dress them first", "Their looks and clothes, in the creator; then the first morning");
    }

    static Button Pill(string label, bool on, Action press, string tip, string name)
    {
        var pill = Button("TopicPill", label, press, tip, toggle: true);
        pill.Name = name;
        pill.SetPressedNoSignal(on);
        return pill;
    }

    static string Site(string? career) => Workplaces.WORK_SITES.FirstOrDefault((site) => site.CareerId == career)?.Name ?? "No work";

    static string TiesLine(HouseholdPlan plan, int at)
    {
        var parts = new List<string>();
        for (var other = 0; other < plan.People.Count; other++)
            if (other != at && (plan.TieOf(at, other) ?? plan.KinOf(at, other)) is { } kind) parts.Add($"{HouseholdPlan.LabelOf(kind).ToLowerInvariant()} of {plan.People[other].First}");
        return parts.Count == 0 ? "" : char.ToUpperInvariant(parts[0][0]) + string.Join(", ", parts)[1..];
    }

    Button ShutCard(HouseholdPlan plan, int at)
    {
        var person = plan.People[at];
        var words = Column(0);
        words.AddChild(Text("GoalTitle", person.Name.Length > 0 ? person.Name : "Nobody yet"));
        var about = Text("MetaLabel", "");
        words.AddChild(about);
        Tell(() => about.Text = string.Join(" · ", new[] { $"{person.Years:0}", person.Career != null ? Site(person.Career) : "", TiesLine(own!, at) }.Where((part) => part.Length > 0)));
        var card = Composed("CardItem", words, () => { opened = at; Redraw($"Own-{at}"); }, "Change them");
        card.Name = $"Own-{at}";
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return card;
    }

    PanelContainer OpenCard(HouseholdPlan plan, int at)
    {
        var person = plan.People[at];
        var card = Make<PanelContainer>("FlatCard", $"Own-{at}");
        var column = Column(10);
        card.AddChild(column);

        var names = Row(8);
        string First() => own!.People.ElementAtOrDefault(at)?.First ?? "";
        LineEdit Word(string name, string text, string hint, Func<PlanPerson, string, PlanPerson> set)
        {
            var line = Line(text);
            line.Name = name;
            line.MaxLength = 20;
            line.PlaceholderText = hint;
            // (Typed letters go in at once, and what else on the page has the name in it says so at once. Nothing is drawn again, now or on leaving: that took
            // the next click with it, and the keyboard back to the top.)
            line.TextChanged += (typed) => { own = own!.Edit(at, (one) => set(one, typed)); foreach (var tell in retell) tell(); };
            line.TextSubmitted += (_) => line.FindNextValidFocus()?.GrabFocus();
            return line;
        }
        names.AddChild(Word("FirstName", person.First, "First name", (one, text) => one with { First = text }));
        names.AddChild(Word("FamilyName", person.Family, "Family name", (one, text) => one with { Family = text }));
        if (plan.People.Count > 1)
        {
            var away = IconButton("CloseButton", "trash", () => Change(own!.Remove(at)), "");
            away.Name = "TakeOut";
            Tell(() => away.TooltipText = $"Take {First()} out");
            names.AddChild(away);
        }
        column.AddChild(names);

        var facts = Flow();
        Button Years(string label, double by, string tip)
        {
            var step = Button("SheetButton", label, () => Change(own!.Edit(at, (one) => one with { Years = one.Years + by }), $"Years{by:0}"), tip);
            step.Name = $"Years{by:0}";
            return step;
        }
        foreach (var (label, by) in new[] { ("−10", -10.0), ("−1", -1) }) facts.AddChild(Years(label, by, "Younger"));
        var age = Text("CardTitle", person.Years < 1 ? "A baby" : person.Years == 1 ? "1 year old" : $"{person.Years:0} years old");
        age.CustomMinimumSize = new Vector2(120, 0);
        age.HorizontalAlignment = HorizontalAlignment.Center;
        age.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        facts.AddChild(age);
        foreach (var (label, by) in new[] { ("+1", 1.0), ("+10", 10) }) facts.AddChild(Years(label, by, "Older"));
        foreach (var (frame, label) in new[] { ("feminine", CreatorText.FrameFeminine), ("masculine", CreatorText.FrameMasculine) })
            facts.AddChild(Pill(label, person.Frame == frame, () => Change(own!.Edit(at, (one) => one with { Frame = frame }), $"Frame-{frame}"), "The body they begin with; the creator changes all of it", $"Frame-{frame}"));
        if (HouseholdPlan.Hired(person.Years))
        {
            var work = Button("SheetButton", $"Work: {Site(person.Career)}", () => Ask($"Where does {First()} work?", "", Workplaces.WORK_SITES
                .Where((site) => site.CareerId == person.Career || own!.Posts(site.CareerId) < HouseholdPlan.POSTS)
                .Select((site) => Way(site.Name, () => Change(own!.Edit(at, (one) => one with { Career = site.CareerId }), "Work"))).Append(Way("No work", () => Change(own!.Edit(at, (one) => one with { Career = null }), "Work"))).ToArray()), "A first post at one of the lane's workplaces, or none");
            work.Name = "Work";
            facts.AddChild(work);
        }
        else if (Grown.Is(person.Years)) facts.AddChild(Text("MetaLabel", $"Retired: nobody is taken on after {Lodging.RETIRES:0}"));
        column.AddChild(facts);

        if (person.Years >= 5)
        {
            column.AddChild(Text("MetaLabel", "By nature"));
            var nature = Flow();
            foreach (var trait in Life.TRAITS)
            {
                var on = person.Traits.Contains(trait.Id);
                nature.AddChild(Pill(trait.Label, on, () => Change(own!.Edit(at, (one) => one with { Traits = new Backstory { Traits = one.Traits }.WithTrait(trait.Id, !on).Traits }), $"Trait-{trait.Id}"), on ? "Leave it to chance" : "What is not chosen is left to chance", $"Trait-{trait.Id}"));
            }
            column.AddChild(nature);
        }

        if (plan.People.Count > 1)
        {
            var asked = Text("MetaLabel", "");
            Tell(() => asked.Text = $"What is {(First().Length > 0 ? First() : "this one")} to the others?");
            column.AddChild(asked);
            var ties = Flow();
            for (var other = 0; other < plan.People.Count; other++)
            {
                if (other == at) continue;
                var (to, them) = (other, plan.People[other]);
                var tie = Button("SheetButton", $"{them.First}: {HouseholdPlan.LabelOf(plan.TieOf(at, other) ?? plan.KinOf(at, other)).ToLowerInvariant()}", () => Ask($"What is {First()} to {them.First}?", "", plan.Options(at, to)
                    .Select((kind) => Way(HouseholdPlan.LabelOf(kind), () => Change(own!.Relate(at, to, kind), $"Tie-{to}"))).Append(Way(HouseholdPlan.LabelOf(null), () => Change(own!.Relate(at, to, null), $"Tie-{to}"))).ToArray()));
                tie.Name = $"Tie-{to}";
                ties.AddChild(tie);
            }
            column.AddChild(ties);
        }
        return card;
    }
}
