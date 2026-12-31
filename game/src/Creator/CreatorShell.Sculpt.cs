using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Hud;
using Hearth.Hud.Glass;

namespace Hearth.Creator;

/// <summary>
/// Shaping by hand and the figure's hotspots, over the stage. With "Shape by hand" on (body and face
/// zones) the regions of <see cref="Regions"/> show as soft rings on the figure; the one under the
/// pointer lights up with its name and what a drag does, and a drag on it moves its shape keys (the
/// figure morphs live, one key at a time); Alt-click puts a region back. With it off, a hover on the
/// head, a hand, the legs or the feet offers chips to jump to what is worn there. A drag anywhere
/// else turns the figure, as before.
/// </summary>
public partial class CreatorShell
{
    sealed partial class SpotLayer : Control
    {
        public List<CreatorStage.Spot> Spots = new();
        public int Hover = -1;
        public bool Sculpting;
        public bool Dragging;
        public string Hint = "";

        public SpotLayer()
        {
            Name = "Spots";
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsPreset(LayoutPreset.FullRect);
        }

        public override void _Draw()
        {
            var font = GetThemeFont("font", "CrValue");
            var letters = Kit.SizeOf(19);
            for (int i = 0; i < Spots.Count; i++)
            {
                var s = Spots[i];
                bool on = i == Hover || (Hover >= 0 && Spots[Hover].Id == s.Id);
                if (Sculpting)
                {
                    var ring = on ? new Color(CreatorStyle.Green, Dragging ? 0.9f : 0.75f) : new Color(1, 1, 1, 0.45f);
                    if (on) DrawCircle(s.At, s.Radius, new Color(CreatorStyle.Green, Dragging ? 0.22f : 0.14f));
                    DrawArc(s.At, s.Radius, 0, Mathf.Tau, 40, ring, on ? 2.5f : 1.2f, true);
                    DrawCircle(s.At, on ? 3.5f : 2.5f, ring);
                }
                else if (on)
                {
                    DrawArc(s.At, s.Radius, 0, Mathf.Tau, 40, new Color(1, 1, 1, 0.7f), 1.5f, true);
                }
            }
            if (Hover >= 0 && Hover < Spots.Count && Hint != "")
            {
                var s = Spots[Hover];
                var size = font.GetStringSize(Hint, HorizontalAlignment.Left, -1, letters);
                var at = s.At + new Vector2(s.Radius + 12, -s.Radius - 6);
                if (at.X + size.X + 28 > Size.X) at.X = s.At.X - s.Radius - 12 - size.X - 28;
                DrawStyleBox(CreatorStyle.Box(new Color(1, 1, 1, 0.94f), 16), new Rect2(at, size + new Vector2(28, 14)));
                DrawString(font, at + new Vector2(14, 7 + font.GetAscent(letters)), Hint, HorizontalAlignment.Left, -1, letters, CreatorStyle.Ink);
            }
        }
    }

    readonly SpotLayer spots = new();
    GlassSheet? sculptBar;
    Pill? sculptBtn;
    /// <summary>The figure may stand elsewhere, or something else be lit.</summary>
    bool spotsStale = true;
    GlassSheet? hotChips;
    string hotFor = "";
    SculptDrag? sculpt;
    Vector2 sculptFrom;
    bool sculptAlt;

    /// <summary>The "Shape by hand" switch (called once from the layout).</summary>
    void SculptControls(Control bottomRow)
    {
        sculptBtn = Btn(Of.Choice, CreatorText.Sculpt, () =>
        {
            var on = !session.Draft().View.Sculpt;
            Run(new VmAction { View = new ViewPatch { Sculpt = on }, Toast = on ? (session.Draft().View.Zone == "face" ? CreatorText.SculptHintFace : CreatorText.SculptHint) : null });
        }, "sculpt");
        sculptBtn.Icon = "hand";
        sculptBar = OnGlass(sculptBtn);
        bottomRow.AddChild(sculptBar);
    }

    bool SculptOn
    {
        get
        {
            var v = session.Draft().View;
            return v.Sculpt && (v.Zone == "body" || v.Zone == "face");
        }
    }

    string SculptScope => session.Draft().View.Zone == "face" ? "face" : "body";

    /// <summary>Each frame: where the regions or hotspots are now.</summary>
    void UpdateSpots()
    {
        // (Nobody moves and nothing changed: they are where they were.)
        if (!Stage.Awake && !spotsStale) return;
        spotsStale = false;
        var view = session.Draft().View;
        if (sculptBtn != null && sculptBar != null)
        {
            sculptBar.Visible = view.Zone is "body" or "face";
            sculptBtn.On = SculptOn;
        }
        spots.Sculpting = SculptOn;
        var frame = session.Current().Look.Person.Frame;
        List<CreatorStage.Spot> list;
        if (SculptOn)
        {
            var places = Regions.LiveRegions(SculptScope, frame).Select((r) => (r.Id, r.Label, r.Symmetric, r.At));
            list = Stage.Spots(places);
        }
        else
        {
            var places = Regions.HOT_PLACES.Select((h) => (h.Hot, h.Hot, true, h.At));
            list = Stage.Spots(places);
        }
        // (The stage has the window's pixels, and this the interface's units.)
        spots.Spots = list.ConvertAll((s) => s with { At = s.At * Unit, Radius = s.Radius * Unit });
        if (spots.Hover >= list.Count) spots.Hover = -1;
        spots.QueueRedraw();
    }

    float Unit => Size.X / Math.Max(1, Stage.Size.X);

    int SpotAt(Vector2 p)
    {
        int best = -1;
        float bestD = float.PositiveInfinity;
        for (int i = 0; i < spots.Spots.Count; i++)
        {
            var s = spots.Spots[i];
            float d = s.At.DistanceTo(p) / s.Radius;
            if (d < 1.15f && d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    void SetHover(int i)
    {
        spotsStale = true;
        spots.Hover = i;
        if (i < 0) { spots.Hint = ""; return; }
        var s = spots.Spots[i];
        if (spots.Sculpting)
        {
            var axes = Regions.RegionAxes(s.Id, session.Draft().View.Profile, session.Current().Look.Person.Frame);
            var more = axes?.H != null ? CreatorText.SculptOut : CreatorText.SculptUp;
            spots.Hint = $"{s.Label}: {more}";
        }
        else spots.Hint = "";
    }

    /// <summary>The stage's pointer, first offered here: true when a sculpt drag or a hotspot took it.</summary>
    bool SpotInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion m when sculpt != null:
            {
                var d = m.Position - sculptFrom;
                var look = sculpt.Move(d.X, d.Y);
                session.Preview(look);
                spots.Dragging = true;
                var keys = string.Join(", ", sculpt.Patch.Select((kv) => $"{Core.Sim.Look.ShapeKeys.SHAPE_DEF[kv.Key].Label} {kv.Value * 100:0}"));
                spots.Hint = keys;
                spotsStale = true;
                return true;
            }
            case InputEventMouseMotion m when (m.ButtonMask & MouseButtonMask.Left) == 0:
            {
                var i = SpotAt(m.Position);
                if (i != spots.Hover) SetHover(i);
                if (!spots.Sculpting) ShowHotChips(i);
                return false;
            }
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } b when spots.Sculpting:
            {
                var i = SpotAt(b.Position);
                if (i < 0) return false;
                var s = spots.Spots[i];
                var view = session.Draft().View;
                var axes = Regions.RegionAxes(s.Id, view.Profile, session.Current().Look.Person.Frame);
                if (axes == null) return false;
                if (b.AltPressed)
                {
                    Run(SculptDrag.Reset(axes) with { Toast = CreatorText.Fmt(CreatorText.SculptReset, s.Label) });
                    return true;
                }
                // Outward is more: the side of the figure's middle the region is on.
                var side = s.At.X >= Stage.Middle.X * Unit ? 1 : -1;
                sculpt = new SculptDrag(session.Current().Look, s.Id, axes, side);
                sculptFrom = b.Position;
                sliderDrag = true;
                SetHover(i);
                return true;
            }
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when sculpt != null:
            {
                var done = sculpt.Commit();
                sculpt = null;
                sliderDrag = false;
                spots.Dragging = false;
                if (done.IsEmpty)
                {
                    session.Preview(null);
                    Render();
                }
                else
                {
                    Run(done, "sculpt");
                    session.EndGroup();
                }
                SetHover(spots.Hover);
                return true;
            }
        }
        return false;
    }

    /// <summary>For screenshots: light the first spot with this id as a hover would (false while it is not on screen).</summary>
    public bool HoverSpot(string id)
    {
        var i = spots.Spots.FindIndex((s) => s.Id == id);
        if (i < 0) return false;
        SetHover(i);
        if (!spots.Sculpting) ShowHotChips(i);
        spots.QueueRedraw();
        return true;
    }

    /// <summary>Chips for what is worn at a hotspot (hair, hat, top, shoes...), next to it.</summary>
    void ShowHotChips(int i)
    {
        var id = i >= 0 ? spots.Spots[i].Id : "";
        if (id == hotFor) return;
        // (Leaving the spot for its chips keeps them.)
        if (id == "" && hotChips != null && hotChips.GetGlobalRect().Grow(12).HasPoint(GetGlobalMousePosition())) return;
        hotFor = id;
        hotChips?.QueueFree();
        hotChips = null;
        if (id == "" || !Regions.HOTSPOT_CHIPS.TryGetValue(id, out var chips)) return;
        var row = Kit.Row(2);
        foreach (var c in chips)
        {
            var chip = c;
            row.AddChild(Btn(Of.Tab, chip.Label, () =>
            {
                if (lastVm == null) return;
                var go = lastVm.GoZone(chip.Zone);
                Run(go with { View = (go.View ?? new ViewPatch()) with { Zone = chip.Zone, Tab = chip.Tab, Framing = CreatorVM.FramingFor(chip.Zone, chip.Tab) } });
                hotChips?.QueueFree();
                hotChips = null;
                hotFor = "";
            }, $"hot:{id}:{chip.Zone}:{chip.Tab}"));
        }
        hotChips = OnGlass(row);
        hotChips.Name = "HotChips";
        AddChild(hotChips);
        MoveChild(hotChips, stageArea.GetIndex() + 1);
        var s = spots.Spots[i];
        hotChips.Position = s.At + new Vector2(s.Radius + 8, -18);
    }
}
