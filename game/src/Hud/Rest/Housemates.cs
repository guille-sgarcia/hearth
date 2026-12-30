using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The rest of the household over the portrait: small hoops, each with how they feel on a patch (orange when a need is low).
/// Pressing one plays them, and whoever was played takes their place in the row, so nobody else moves.
/// </summary>
public sealed partial class Housemates : Control
{
    const float Across = 54, Apart = 10;
    const int Most = 5;
    readonly GameHud hud;
    readonly Dictionary<string, Hoop> hoops = new();
    readonly WovenLabel more = new("", Kit.Undyed) { Name = "MoreHousemates", Tip = "Everyone in the household" };
    List<string> order = new();
    string played = "";
    ulong pressed;

    public Housemates(GameHud hud)
    {
        this.hud = hud;
        Name = "Housemates";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(more);
        more.Visible = false;
        more.Pressed += () => hud.menus.TogglePeople(true);
    }

    public Housemates() : this(null!) { }

    /// <summary>The parts the keyboard goes through.</summary>
    public IEnumerable<Control> Stops => order.Where(hoops.ContainsKey).Select((id) => (Control)hoops[id]).Append(more);

    public void Paint(HudState s)
    {
        var mates = s.Members.Where((m) => m.Id != s.AgentId).ToList();
        if (played != s.AgentId)
        {
            // Whoever was played stands where the one now played stood.
            var at = order.IndexOf(s.AgentId);
            if (at >= 0 && mates.Exists((m) => m.Id == played)) order[at] = played;
            played = s.AgentId;
        }
        order = order.Where((id) => mates.Exists((m) => m.Id == id)).Concat(mates.Select((m) => m.Id).Where((id) => !order.Contains(id))).ToList();
        foreach (var id in hoops.Keys.Where((id) => order.IndexOf(id) is < 0 or >= Most).ToList())
        {
            hoops[id].QueueFree();
            hoops.Remove(id);
        }
        for (var i = 0; i < Math.Min(order.Count, Most); i++)
        {
            var mate = mates.First((m) => m.Id == order[i]);
            var first = mate.Name.Split(' ')[0];
            if (!hoops.TryGetValue(mate.Id, out var hoop))
            {
                hoops[mate.Id] = hoop = new Hoop(Across) { Name = $"Mate_{mate.Id}" };
                var id = mate.Id;
                hoop.Pressed += () => Play(id);
                AddChild(hoop);
                hoop.Size = hoop.GetCombinedMinimumSize();
            }
            hoop.Position = new Vector2(i * (Across + Apart), 0);
            hoop.Of(mate.Id, first, s.People.TryGetValue(mate.Id, out var person) ? person.Wool : null);
            hoop.Badge(mate.Low.Length > 0 ? "warning" : HudIcons.Emotion(mate.Emotion), mate.Low.Length > 0);
            var low = mate.Low.Length > 0 ? $" · {HudCapture.NeedLabel(mate.Low)} low" : "";
            var tip = $"Play {first} · {HudCapture.EmotionLabel(mate.Emotion)}{low}{(mate.Doing.Length > 0 ? $" · {KitRules.Now(mate.Doing)}" : "")}";
            if (hoop.Tip != tip) hoop.Tip = tip;
        }
        var rest = order.Count - Most;
        if (more.Visible != rest > 0) more.Visible = rest > 0;
        var wide = Math.Min(order.Count, Most) * (Across + Apart) - Apart;
        if (rest > 0)
        {
            more.Text = $"+{rest}";
            more.Position = new Vector2(wide + Apart, 6);
            more.Size = more.GetCombinedMinimumSize();
            wide = more.Position.X + more.Size.X;
        }
        var size = new Vector2(Math.Max(0, wide), order.Count > 0 ? 56 : 0);
        if (size != Size) Size = size;
    }

    void Play(string id)
    {
        // (A double click lands on whoever has just come to stand there.)
        if (Time.GetTicksMsec() - pressed < 450) return;
        pressed = Time.GetTicksMsec();
        hud.Session?.Control(id);
    }
}
