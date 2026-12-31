using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// hud.ts createPeopleMenu and createHomesMenu. People: every member of the played household, each
/// with "Change look" (the creator) and "Change into" an occasion's outfit now. Homes: every household
/// on the lane; choosing one plays it, in the same street.
/// </summary>
public sealed class HouseholdMenus
{
    readonly GameHud hud;
    public PanelContainer People { get; }
    public PanelContainer Homes { get; }
    readonly VBoxContainer peopleList, homesList;
    string peopleKey = "", homesKey = "";
    HudState? last;

    public HouseholdMenus(GameHud hud)
    {
        this.hud = hud;
        People = Make<PanelContainer>("MenuPanel", "PeopleMenu");
        Homes = Make<PanelContainer>("MenuPanel", "HomesMenu");
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        peopleList = Column(14);
        peopleList.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(peopleList);
        People.AddChild(scroll);
        homesList = Column(6);
        Homes.AddChild(homesList);
        People.Visible = Homes.Visible = false;
    }

    public void TogglePeopleOrHomes(bool homes)
    {
        if (homes) ToggleHomes(!Homes.Visible || Homes.Modulate.A < 1);
        else TogglePeople(!People.Visible || People.Modulate.A < 1);
    }

    public void TogglePeople(bool open)
    {
        if (open) hud.ClosePopups(People);
        if (open && last != null) DrawPeople(last);
        Show(People, open, new Vector2(People.Size.X, People.Size.Y));
        if (open) Focus(People);
        else Return(People, hud.PeopleButton);
    }

    public void ToggleHomes(bool open)
    {
        if (open) hud.ClosePopups(Homes);
        if (open && last != null) DrawHomes(last);
        Show(Homes, open, new Vector2(Homes.Size.X, Homes.Size.Y));
        if (open) Focus(Homes);
        else Return(Homes, hud.HomesButton);
    }

    /// <summary>Keyboard users land on the menu's first button.</summary>
    static void Focus(Control menu) { if (KeyboardNav) Callable.From(() => FirstFocus(menu)?.GrabFocus()).CallDeferred(); }

    static void Return(Control menu, Control opener)
    {
        var owner = menu.GetViewport()?.GuiGetFocusOwner();
        if (owner != null && menu.IsAncestorOf(owner)) opener.GrabFocus();
    }

    public void Refresh(HudState s)
    {
        last = s;
        if (People.Visible && Key(s) != peopleKey) DrawPeople(s);
        if (Homes.Visible && HomesKeyOf(s) != homesKey) DrawHomes(s);
    }

    static string Key(HudState s) => string.Join("|", s.Members.Select((m) => $"{m.Id}:{m.Name}:{m.Occasion}:{m.Missing}")) + string.Join("|", s.Bonds.Select((b) => $"{b.AgentId}:{b.Word}:{b.Stage}"));
    static string HomesKeyOf(HudState s) => string.Join("|", s.Homes.Select((h) => $"{h.Id}:{h.Played}"));

    void DrawPeople(HudState s)
    {
        peopleKey = Key(s);
        Clear(peopleList);
        foreach (var member in s.Members)
        {
            var id = member.Id;
            var section = Column(6);
            var head = Row(6);
            head.AddChild(Text("MenuHeading", member.Name));
            if (member.Occasion != null) head.AddChild(Text("FaintLabel", "· " + HudCapture.OccasionLabel(member.Occasion)));
            section.AddChild(head);
            // (Nobody can dress somebody who is not there.)
            if (member.Missing != null)
            {
                section.AddChild(Text("FaintLabel", member.Missing));
                peopleList.AddChild(section);
                continue;
            }
            var look = Button("MenuPill", "Change look", () =>
            {
                TogglePeople(false);
                hud.Post(new HudCommand.MakeOver(id));
            });
            look.With("t-shirt").SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            section.AddChild(look);
            var into = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            into.AddThemeConstantOverride("h_separation", 4);
            into.AddThemeConstantOverride("v_separation", 4);
            var label = Text("FaintLabel", "Change into");
            label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            into.AddChild(label);
            foreach (var occasion in LookSlots.OCCASIONS)
            {
                var o = occasion;
                var pill = Button("MenuPill", HudCapture.OccasionLabel(o), () => hud.Post(new HudCommand.Dress(id, o)), toggle: true);
                pill.SetPressedNoSignal(member.Occasion == o);
                into.AddChild(pill);
            }
            section.AddChild(into);
            peopleList.AddChild(section);
        }
        if (s.Bonds.Count == 0) return;
        // (Who is what to the played person, which the shelf used to say.)
        var known = Column(4);
        known.AddChild(Text("MenuHeading", "Friends and neighbours"));
        foreach (var bond in s.Bonds)
        {
            var id = bond.AgentId;
            var button = Button("MenuPill", $"{bond.FirstName} · {(bond.Stage.Length > 0 ? bond.Stage : bond.Word)}", () => { TogglePeople(false); hud.Post(new HudCommand.Focus(id)); }, bond.Title.Length > 0 ? bond.Title : "Look at them");
            button.Alignment = HorizontalAlignment.Left;
            known.AddChild(button);
        }
        peopleList.AddChild(known);
    }

    void DrawHomes(HudState s)
    {
        homesKey = HomesKeyOf(s);
        Clear(homesList);
        foreach (var home in s.Homes)
        {
            var id = home.Id;
            var button = Button("MenuPill", home.Name, () =>
            {
                ToggleHomes(false);
                if (!home.Played) hud.Post(new HudCommand.SwitchHome(id));
            }, home.Played ? "You play this household" : $"Play {home.Name}", toggle: true);
            button.SetPressedNoSignal(home.Played);
            button.With("house-line").Alignment = HorizontalAlignment.Left;
            homesList.AddChild(button);
        }
        homesList.AddChild(Button("PillButton", "Move house or buy a plot", () => { ToggleHomes(false); hud.Post(new HudCommand.Homes()); }));
    }

    /// <summary>A click outside an open menu (and its button) closes it, as the page's click did.</summary>
    public void ClickedAt(Vector2 point)
    {
        if (People.Visible && !People.GetGlobalRect().HasPoint(point) && !hud.PeopleButton.GetGlobalRect().HasPoint(point)) TogglePeople(false);
        if (Homes.Visible && !Homes.GetGlobalRect().HasPoint(point) && !hud.HomesButton.GetGlobalRect().HasPoint(point)) ToggleHomes(false);
    }

    public void Layout(Vector2 size, float shelf)
    {
        foreach (var (menu, width) in new[] { (People, 330f), (Homes, 220f) })
        {
            var w = Mathf.Min(width, size.X - 32);
            menu.Size = new Vector2(w, 0);
            var h = Mathf.Min(menu.GetCombinedMinimumSize().Y, size.Y * 0.6f);
            if (menu == People)
            {
                var content = peopleList.GetCombinedMinimumSize().Y + 24;
                h = Mathf.Min(content, size.Y * 0.6f);
            }
            menu.Size = new Vector2(w, h);
            menu.Position = new Vector2(size.X - 16 - w, size.Y - shelf - 12 - h);
        }
    }
}
