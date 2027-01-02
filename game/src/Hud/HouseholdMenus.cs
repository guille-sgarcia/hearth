using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.Hud.Glass;
using Care = Hearth.Core.Sim.Care;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>The household and the lane share one list. The detail view follows an id, never a row number.</summary>
public sealed class HouseholdMenus : InfoPanel
{
    public GlassPanel People => Root;
    readonly TextField search;
    readonly Segments tabs;
    readonly VBoxContainer list = Kit.Column(8), detail = Kit.Column(12), clothes = Kit.Column(8);
    readonly Label empty = Kit.Words("", wrap: true);
    readonly List<PersonRow> rows = new(), visible = new();
    readonly Dictionary<string, PersonRow> byId = new();
    readonly Stack<PersonRow> spare = new();
    readonly Dictionary<string, HudBond> bonds = new();
    readonly HashSet<string> household = new();
    readonly Picture head = new(80);
    readonly Heading heading;
    readonly Label place = Kit.Words("", wrap: true);
    readonly VBoxContainer relation = Kit.Column(9);
    readonly Direction mine = new(), theirs = new();
    readonly Label good = Kit.Words("", wrap: true), bad = Kit.Words("", wrap: true);
    readonly Dictionary<string, Pill> outfits = new();
    readonly Pill changeLook;
    readonly Pill focus = new("Look at them", Kit.Green) { Name = "LookAt", Icon = "eye" };
    string query = "", filter = "Everyone", selected = "";
    /// <summary>The tab asked for from outside, and the player's own, which comes back the next time.</summary>
    string? wanted, before;
    HudBond? shown;
    HudMember? dressed;
    string player = "";

    public HouseholdMenus(GameHud hud) : base(hud, "People", "PeopleMenu")
    {
        search = new TextField("Search people", text => { query = text.Trim(); Filter(); }) { Name = "SearchPeople" };
        tabs = new Segments(["Home", "Friends", "Everyone"], filter, tab => { filter = tab; before = null; Filter(); });
        Root.Top.AddChild(search);
        Root.Top.AddChild(tabs);
        Root.Body.AddChild(list);
        Root.Body.AddChild(detail);
        list.AddChild(empty);
        for (int i = 0; i < 10; i++) AddRow();
        search.TextSubmitted += _ =>
        {
            search.ReleaseFocus();
            Nav.On = true;
            Nav.Into(list, tabs);
        };

        heading = new Heading(head.Head, large: true);
        detail.AddChild(heading.Row);
        detail.AddChild(place);
        detail.AddChild(relation);
        relation.AddChild(GlassSheet.Divider());
        relation.AddChild(Kit.Words("Closeness", 21, 720));
        relation.AddChild(mine.Row);
        relation.AddChild(theirs.Row);
        relation.AddChild(good);
        relation.AddChild(bad);
        changeLook = LifePanel.Button("Change look", "t-shirt", () => Dress(true));
        changeLook.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        detail.AddChild(changeLook);
        detail.AddChild(clothes);
        clothes.AddChild(GlassSheet.Divider());
        var change = Kit.Row(8);
        var label = Kit.Words("Change into", 21, 720);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        change.AddChild(label);
        change.AddChild(LifePanel.Button("Make over", "palette", () =>
        {
            TogglePeople(false);
            hud.Post(new HudCommand.MakeOver(selected));
        }));
        clothes.AddChild(change);
        var choices = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        choices.AddThemeConstantOverride("h_separation", 6);
        choices.AddThemeConstantOverride("v_separation", 6);
        foreach (var occasion in LookSlots.OCCASIONS)
        {
            var pill = new Pill(HudCapture.OccasionLabel(occasion), Kit.Clear, 18, 660) { Pad = 14 };
            pill.Pressed += () => hud.Post(new HudCommand.Dress(selected, occasion));
            choices.AddChild(pill);
            outfits.Add(occasion, pill);
        }
        clothes.AddChild(choices);
        focus.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        focus.Pressed += () => { TogglePeople(false); hud.Post(new HudCommand.Focus(selected)); };
        Root.Foot.AddChild(focus);
    }

    public void TogglePeopleOrHomes(bool homes)
    {
        if (homes) hud.homes.Toggle(!hud.homes.Open);
        else TogglePeople(!Open);
    }

    public void TogglePeople(bool open) => Toggle(open);

    public void ClickedAt(Vector2 point)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(point) && !hud.PeopleButton.GetGlobalRect().HasPoint(point)) TogglePeople(false);
    }

    protected override Control ButtonOnTray => hud.PeopleButton;
    protected override Control First => list;
    protected override void Reset()
    {
        if (wanted != null)
        {
            before ??= filter;
            tabs.Chosen = filter = wanted;
            if (query.Length > 0) search.Wipe();
        }
        else if (before != null)
        {
            tabs.Chosen = filter = before;
            before = null;
        }
        wanted = null;
        Page("");
    }

    /// <summary>The household's own page (the "+4" at the housemates), whatever was looked at before.</summary>
    internal void ShowHome()
    {
        wanted = "Home";
        if (!Open) { Toggle(true); return; }
        Reset();
        Filter();
        Nav.Into(list, tabs);
    }

    void Dress(bool open)
    {
        clothes.Visible = open;
        Root.Title = open ? "Change look" : "People";
        relation.Visible = !open && shown?.Closeness != null;
        changeLook.Visible = !open;
        Root.Rewind();
        Fit();
        Nav.Into(open ? clothes : changeLook);
    }

    // Stop after five whole rows, fewer when a large font or a long name needs another line.
    protected override float Limit(float available)
    {
        if (Root.Deep || empty.Visible) return available;
        float height = Chrome;
        for (int i = 0; i < Math.Min(5, visible.Count); i++)
        {
            float next = height + (i > 0 ? 8 : 0) + visible[i].Card.GetCombinedMinimumSize().Y;
            if (next > available) return i == 0 ? available : height;
            height = next;
        }
        return height;
    }

    void Page(string id)
    {
        selected = id;
        Root.Title = "People";
        Root.Deep = detail.Visible = id.Length > 0;
        Root.Top.Visible = list.Visible = !Root.Deep;
        Root.Foot.Visible = clothes.Visible = false;
        Root.Rewind();
    }

    void Select(string id)
    {
        Page(id);
        if (hud.State is { } state) Fill(state);
        Fit();
        Nav.Into(focus, changeLook, Root);
    }

    public override bool Back()
    {
        if (!Root.Deep) return false;
        if (clothes.Visible) { Dress(false); return true; }
        var id = selected;
        Page("");
        Filter();
        Nav.Into(byId.GetValueOrDefault(id)?.Card, list, tabs);
        return true;
    }

    /// <summary>The player has just asked for another list: it comes in its own order.</summary>
    bool chosen;
    bool Under() => Open && !Nav.On && list.IsVisibleInTree() && new Rect2(Vector2.Zero, Root.Size).HasPoint(Root.GetLocalMousePosition()) && new Rect2(Vector2.Zero, list.Size).HasPoint(list.GetLocalMousePosition());

    void Filter()
    {
        chosen = true;
        Root.Rewind();
        if (hud.State is { } state) Paint(state);
        Fit();
    }

    protected override void Fill(HudState state)
    {
        bonds.Clear();
        foreach (var bond in state.Bonds) bonds[bond.AgentId] = bond;
        if (Root.Deep)
        {
            var bond = bonds.GetValueOrDefault(selected);
            HudMember? member = null;
            foreach (var m in state.Members) if (m.Id == selected) member = m;
            if (bond != null || member != null) { ShowPerson(state, member, bond); return; }
            Page("");
        }

        household.Clear();
        foreach (var member in state.Members) household.Add(member.Id);
        // Keep each person's control (and focus) as the order changes or a filter hides them.
        foreach (var row in rows)
        {
            if (row.Id.Length == 0 || household.Contains(row.Id) || bonds.ContainsKey(row.Id)) continue;
            byId.Remove(row.Id);
            row.Unbind();
            spare.Push(row);
        }
        visible.Clear();
        // (Under the pointer everybody stays where they are, so that a press meets who was there; who is new comes at the end.)
        var stays = !chosen && Under();
        chosen = false;
        if (stays) foreach (var row in rows.Where((row) => row.Id.Length > 0 && row.Card.Visible).OrderBy((row) => row.Card.GetIndex()).ToList())
            Add(row.Id, household.Contains(row.Id) ? state.Members.First((m) => m.Id == row.Id).Name : NameOf(bonds[row.Id]), state.Members.FirstOrDefault((m) => m.Id == row.Id), bonds.GetValueOrDefault(row.Id));
        var placed = stays ? visible.Select((row) => row.Id).ToHashSet() : null;
        foreach (var member in state.Members)
            if (placed?.Contains(member.Id) != true) Add(member.Id, member.Name, member, bonds.GetValueOrDefault(member.Id));
        foreach (var bond in state.Bonds)
            if (!household.Contains(bond.AgentId) && placed?.Contains(bond.AgentId) != true) Add(bond.AgentId, NameOf(bond), null, bond);
        Say(empty, visible.Count > 0 ? "" : query.Length > 0 ? "No one matches that name." : "No friends yet.");

        void Add(string id, string name, HudMember? member, HudBond? bond)
        {
            if (filter == "Home" && member == null || filter == "Friends" && bond?.Friend != true ||
                !name.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                if (byId.TryGetValue(id, out var hidden)) hidden.Card.Visible = false;
                return;
            }
            if (!byId.TryGetValue(id, out var row))
            {
                if (spare.Count == 0) AddRow();
                byId[id] = row = spare.Pop();
            }
            visible.Add(row);
            if (row.Card.GetIndex() != visible.Count) list.MoveChild(row.Card, visible.Count);
            row.Set(state, id, name, member, bond);
        }
    }

    static string NameOf(HudBond bond) => bond.FullName.Length > 0 ? bond.FullName : bond.FirstName;
    internal static string Doing(string action) => action switch
    {
        Care.FEED => "Feeding the baby",
        Care.COMFORT => "Holding and comforting the baby",
        Care.CHANGE => "Changing and washing the baby",
        Care.BED => "Putting the baby to bed",
        _ => KitRules.Now(action)
    };

    static string Activity(HudBond bond)
    {
        var doing = Doing(bond.Activity);
        var where = bond.Place;
        if (where.Length == 0 || where == bond.Activity) return doing;
        if (doing.Length == 0 || doing == "Free") return $"At {where}";
        return where switch
        {
            "Table" => $"{doing} at the table",
            _ when where.EndsWith(" cot", StringComparison.OrdinalIgnoreCase) => $"{doing} at the cot",
            _ when doing == "Walking" && where.EndsWith(" Lane", StringComparison.Ordinal) => $"Walking along {where}",
            "Chair" or "Sofa" or "Bench" => $"{doing} on the {where.ToLowerInvariant()}",
            _ when doing is "Sleeping" or "Asleep" && where.EndsWith("bed", StringComparison.OrdinalIgnoreCase) => $"{doing} in bed",
            _ => $"{doing} at {where}"
        };
    }
    static string Status(HudBond bond) => bond.Stage.Length > 0 ? bond.Stage : bond.Word;
    static string Relation(string kin, string status) =>
        kin.Length > 0 ? char.ToUpperInvariant(kin[0]) + kin[1..] : status;

    void AddRow()
    {
        var row = new PersonRow();
        row.Card.Pressed += () => Select(row.Id);
        rows.Add(row);
        spare.Push(row);
        list.AddChild(row.Card);
    }

    sealed class PersonRow
    {
        public readonly GlassCard Card;
        public string Id { get; private set; } = "";
        readonly Picture head = new(52);
        readonly Heading heading;
        readonly Bar closeness = new(10) { CustomMinimumSize = new Vector2(110, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        (string Name, string Kin, string Status, string Activity, int? Closeness) last;

        public PersonRow()
        {
            heading = new Heading(head.Head);
            heading.Row.AddChild(closeness);
            heading.Row.AddChild(Kit.Icon("caret-right", 20, Kit.IconInk));
            Card = new GlassCard(heading.Row) { Visible = false };
        }

        public void Unbind()
        {
            Card.Visible = false;
            Card.Name = $"Spare_{Card.GetInstanceId()}";
            Id = "";
        }

        public void Set(HudState state, string id, string name, HudMember? member, HudBond? bond)
        {
            if (Id != id)
            {
                Id = id;
                Card.Name = $"Person_{id}";
            }
            head.Set(state, id);
            closeness.Visible = bond?.Closeness != null;
            if (bond?.Closeness is { } pair) closeness.Share = (float)pair.Mine / 100;
            var kin = bond?.Kin ?? "";
            var status = bond == null ? "You" : Status(bond);
            var doing = member?.Missing ?? bond?.Activity ?? member?.Doing ?? "";
            if (last != (name, kin, status, doing, bond?.Closeness?.Mine))
            {
                last = (name, kin, status, doing, bond?.Closeness?.Mine);
                heading.Set(name, Relation(kin, status));
                Card.Tip = bond?.Closeness is { } c ? $"Closeness {c.Mine}% · {KitRules.Now(doing)}" : KitRules.Now(doing);
            }
            if (!Card.Visible) Card.Visible = true;
        }
    }

    void ShowPerson(HudState state, HudMember? member, HudBond? bond)
    {
        Root.Foot.Visible = bond != null;
        head.Set(state, selected);
        if (bond?.Closeness != null)
        {
            mine.Picture.Set(state, state.AgentId);
            theirs.Picture.Set(state, selected);
        }
        if (member == null && clothes.Visible) Dress(false);
        relation.Visible = !clothes.Visible && bond?.Closeness != null;
        changeLook.Visible = !clothes.Visible && member != null;
        if (shown == bond && dressed == member && player == state.Name) return;
        (shown, dressed, player) = (bond, member, state.Name);
        var name = member?.Name ?? NameOf(bond!);
        heading.Set(name, bond == null ? "You" : Relation(bond.Kin, Status(bond)));
        Say(place, member?.Missing ?? (bond == null ? "" : Activity(bond)));
        if (bond?.Closeness is { } pair)
        {
            mine.Set(state.People.GetValueOrDefault(state.AgentId)?.First ?? state.Name, pair.Mine);
            theirs.Set(bond.FirstName, pair.Theirs);
            Say(good, bond.Memories.Good ?? "");
            Say(bad, bond.Memories.Bad ?? "");
        }
        if (member != null)
            foreach (var (occasion, pill) in outfits) pill.On = occasion == member.Occasion;
    }

    sealed class Direction
    {
        public readonly HBoxContainer Row = Kit.Row(12);
        public readonly Picture Picture = new(46);
        readonly Label name = Kit.Words("", 19, 640, wrap: true);
        readonly Label word = Kit.Words("", 19, 680);
        readonly Bar bar = new(14);

        public Direction()
        {
            Row.AddChild(Picture.Head);
            var column = Kit.Column(4);
            column.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var line = Kit.Row(8);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            line.AddChild(name);
            line.AddChild(word);
            column.AddChild(line);
            column.AddChild(bar);
            Row.AddChild(column);
        }

        (string From, int Value) shown;

        public void Set(string from, int value)
        {
            if (shown == (from, value)) return;
            shown = (from, value);
            Say(name, $"{from} feels");
            Say(word, $"{value}%");
            bar.Share = value / 100f;
        }
    }
}
