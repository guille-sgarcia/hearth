using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// The rest of the household beside the name: their heads, with an orange ring and a mark when a need is low.
/// Pressing one plays them, and whoever was played takes their place in the row, so nobody else moves.
/// </summary>
public sealed partial class Housemates : Control
{
    /// <summary>The height of the row.</summary>
    public const float High = 64;
    // (Three things at their full size; smaller with four or five, the telephone and the word for the rest among them, so that all stay on the card.)
    int Things => Math.Min(order.Count, Most) + (order.Count > Most ? 1 : 0) + (hud.State?.Phone != null ? 1 : 0);
    float Across => Things <= 3 ? 64 : Things == 4 ? 50 : 40;
    float Apart => Things <= 3 ? 10 : Things == 4 ? 6 : 4;
    int Most => order.Count <= 4 ? 4 : 3;
    readonly GameHud hud;
    readonly Dictionary<string, HeadRound> hoops = new();
    readonly Pill more = new("", Kit.Clear) { Name = "MoreHousemates", Tip = "Everyone in the household" };
    readonly RoundButton phone = new("phone", 58, "Telephone") { Name = "TelephoneButton", Visible = false };
    List<string> order = new();
    string played = "";
    ulong pressed;
    string refused = "";

    public Housemates(GameHud hud)
    {
        this.hud = hud;
        Name = "Housemates";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(more);
        more.Visible = false;
        AddChild(phone);
        phone.Size = new Vector2(58, 58);
        phone.Pressed += () => { if (hud.State is { Phone: { } line } s) hud.Post(new HudCommand.Use(s.AgentId, line.ObjectId, line.Offer)); };
        more.Pressed += () => hud.menus.TogglePeople(true);
    }

    public Housemates() : this(null!) { }

    /// <summary>The parts the keyboard goes through.</summary>
    public IEnumerable<Control> Stops => order.Where(hoops.ContainsKey).Select((id) => (Control)hoops[id]).Append(more).Append(phone);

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
        foreach (var id in hoops.Keys.Where((id) => order.IndexOf(id) is var at && (at < 0 || at >= Most) || hoops[id].Size.X != Across).ToList())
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
                hoops[mate.Id] = hoop = new HeadRound(Across) { Name = $"Mate_{mate.Id}" };
                var id = mate.Id;
                hoop.Pressed += () => Play(id);
                AddChild(hoop);
                hoop.Size = hoop.GetCombinedMinimumSize();
            }
            hoop.Position = new Vector2(i * (Across + Apart), (High - Across) / 2);
            hoop.Of(mate.Id, first, s.People.TryGetValue(mate.Id, out var person) ? person.Wool : null);
            hoop.Badge(mate.Low.Length > 0 ? "warning" : "", mate.Low.Length > 0);
            hoop.Feeling = mate.Low.Length > 0 || mate.Emotion is "content" ? "" : mate.Emotion;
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
            more.Size = more.GetCombinedMinimumSize();
            more.Position = new Vector2(wide + Apart, ((High - more.Size.Y) / 2));
            wide = more.Position.X + more.Size.X;
        }
        // The telephone of the house ends the row.
        if (phone.Visible != (s.Phone != null)) phone.Visible = s.Phone != null;
        if (s.Phone is { } line)
        {
            var by = Math.Min(58, Across);
            var at = new Vector2(wide > 0 ? wide + Apart : 0, (High - by) / 2);
            (phone.Position, phone.Scale) = (at, Vector2.One * (by / 58));
            wide = at.X + by;
            if (line.Refusal != refused) phone.Refuse((refused = line.Refusal).Length > 0 ? refused : null);
            if (refused.Length == 0 && phone.Tip != "Telephone · press for a chat") phone.Tip = "Telephone · press for a chat";
        }
        var size = new Vector2(Math.Max(0, wide), order.Count > 0 || s.Phone != null ? High : 0);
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
