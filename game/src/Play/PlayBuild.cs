using System;
using System.Collections.Generic;
using Godot;
using Hearth.Build;
using Hearth.Core.Sim;
using Hearth.View;
using Hearth.Hud;
using Hearth.Hud.Cloth;
using System.Linq;
using Control = Godot.Control;

namespace Hearth.Play;

/// <summary>
/// Build mode from play (main.ts's B key and the HUD's Build button). Opening holds the sim
/// (<see cref="SimThread.Pace"/> 0), takes a copy of its world between substeps (the save round trip
/// <c>play.sim.replace(serializeWorld(world))</c> makes in the web build), hands the camera to
/// <see cref="BuildMode"/> and quiets play's input and HUD. On <see cref="BuildMode.Closed"/> it calls
/// <see cref="BuildMode.Exit"/>(keep); a changed house (or a laid duty piece) goes back to the sim with
/// <see cref="SimThread.ReplaceWorld"/>, then the sim runs on at its old pace.
/// </summary>
public partial class PlayBuild : Node
{
    readonly PlaySession _session;
    readonly LaneView _view;
    readonly Camera3D _camera;
    readonly Func<IEnumerable<Node>> _quiet;
    readonly List<(Node Node, ProcessModeEnum Mode, bool Visible)> _quieted = new();
    World? _world;
    double _pace = 1;
    bool _opening;

    public BuildMode Build { get; private set; } = null!;
    /// <summary>Build mode is open (or opening: the sim's copy is on its way).</summary>
    public bool Active => _opening || (Build?.Active ?? false);
    /// <summary>Raised when build mode opens (true) and once it is closed and the sim has the house (false).</summary>
    public event Action<bool>? Changed;
    /// <summary>The world build mode edits while it is open.</summary>
    public World? World => _world;

    /// <param name="quiet">Nodes that stop (and, for canvas layers, hide) while build mode is open: play's input, the play HUD, the play camera.</param>
    public PlayBuild(PlaySession session, LaneView view, Camera3D camera, Func<IEnumerable<Node>> quiet)
    {
        _session = session;
        _view = view;
        _camera = camera;
        _quiet = quiet;
        Name = "PlayBuild";
    }

    public override void _Ready()
    {
        Build = new BuildMode();
        // BuildMode is a Node3D: it goes under the lane's 3D root (our parent).
        GetParent().CallDeferred(Node.MethodName.AddChild, Build);
        Build.Closed += Close;
        _session.ViewCommand += HomesCommand;
    }

    public override void _ExitTree() => _session.ViewCommand -= HomesCommand;

    void HomesCommand(HudCommand command)
    {
        if (command is HudCommand.Homes && !Active) ShowHomes();
    }

    HomesModal? _homesModal;

    void ShowHomes()
    {
        if (_homesModal != null && GodotObject.IsInstanceValid(_homesModal))
        {
            _homesModal.QueueFree();
            _homesModal = null;
        }
        _homesModal = new HomesModal(_session, OpenLot, () => { _homesModal = null; });
        AddChild(_homesModal);
    }

    /// <summary>
    /// "Homes on Cinder Lane" in The Thread's kit (<see cref="LinenSheet"/> over <see cref="Dimmer"/>):
    /// buy empty plots, open your plot to build, or move into any available house (buying or renting,
    /// keeping or selling purchased furniture).
    /// </summary>
    sealed partial class HomesModal : CanvasLayer
    {
        readonly PlaySession session;
        readonly Action<string?> openLot;
        readonly System.Action closed;
        Control frame = null!;
        Dimmer dimmer = null!;
        LinenSheet sheet = null!;
        CheckRow buy = null!, sell = null!;
        VBoxContainer rows = null!;
        ScrollContainer scroll = null!;
        int request;

        public HomesModal(PlaySession session, Action<string?> openLot, System.Action closed)
        {
            this.session = session;
            this.openLot = openLot;
            this.closed = closed;
            Name = "HomesModal";
            Layer = 25;
        }

        public override void _Ready()
        {
            frame = new Control { Name = "Frame", MouseFilter = Control.MouseFilterEnum.Stop, Theme = Kit.Theme() };
            AddChild(frame);
            dimmer = new Dimmer();
            frame.AddChild(dimmer);
            dimmer.Dim(0.53f);

            sheet = new LinenSheet(28) { Name = "Homes" };
            frame.AddChild(sheet);
            var col = Kit.Column(12);
            sheet.AddChild(col);

            var header = Kit.Row(12);
            header.AddChild(Kit.Icon("house-line", 26, Kit.Ink));
            var title = Kit.Words("Homes on Cinder Lane", 30, 760, Kit.Ink);
            title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            header.AddChild(title);
            var close = new MiniButton("x", Kit.Ink) { Name = "Close", Tip = "Close (Esc)" };
            close.Pressed += Dismiss;
            header.AddChild(close);
            col.AddChild(header);

            var options = Kit.Row(20);
            buy = new CheckRow("Buy instead of rent", false, (on) => { _ = Refresh(); });
            sell = new CheckRow("Sell purchased furniture", false, (on) => { _ = Refresh(); });
            options.AddChild(buy);
            options.AddChild(sell);
            col.AddChild(options);
            col.AddChild(LinenSheet.Divider());

            rows = Kit.Column(10);
            scroll = Fields.Scroll(rows, 360);
            col.AddChild(scroll);

            GetViewport().SizeChanged += Relayout;
            Relayout();
            Kit.Show(sheet, true);
            _ = Refresh();
            Nav.Into(sheet);
        }

        public override void _ExitTree() => GetViewport().SizeChanged -= Relayout;

        void Dismiss()
        {
            closed();
            QueueFree();
        }

        public override void _Input(InputEvent e)
        {
            Nav.See(e);
            if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B })
            {
                Dismiss();
                GetViewport().SetInputAsHandled();
            }
            else if (e is InputEventMouseButton { Pressed: true } click)
            {
                var scale = Kit.ScaleFor(GetViewport().GetVisibleRect().Size);
                if (!sheet.GetGlobalRect().HasPoint(click.Position / scale))
                {
                    Dismiss();
                    GetViewport().SetInputAsHandled();
                }
            }
        }

        void Relayout()
        {
            if (frame == null) return;
            var window = GetViewport().GetVisibleRect().Size;
            var scale = Kit.ScaleFor(window);
            Scale = new Vector2(scale, scale);
            frame.Position = Vector2.Zero;
            frame.Size = window / scale;
            dimmer.Size = frame.Size;
            var w = Mathf.Min(760, frame.Size.X - 68);
            var maxH = frame.Size.Y - 68;
            scroll.CustomMinimumSize = Vector2.Zero;
            sheet.Size = new Vector2(w, 0);
            var around = sheet.GetCombinedMinimumSize().Y;
            var scrollH = Mathf.Min(rows.GetCombinedMinimumSize().Y + 10, Mathf.Clamp(maxH - around, 140, 520));
            scroll.CustomMinimumSize = new Vector2(w - 56, scrollH);
            sheet.Size = new Vector2(w, sheet.GetCombinedMinimumSize().Y);
            sheet.Position = ((frame.Size - sheet.Size) / 2).Round();
        }

        async System.Threading.Tasks.Task Refresh()
        {
            var serial = ++request;
            var buying = buy.On;
            var selling = sell.On;
            var (offers, plots) = await session.Sim.Ask((world) =>
            {
                var id = world.Agents.First((a) => a.Role == "player").HouseholdId;
                return (HomeHousing.Homes(world, id, buying, selling), HomePlots.Offers(world, id));
            });
            if (!GodotObject.IsInstanceValid(rows) || serial != request) return;
            foreach (var child in rows.GetChildren()) { rows.RemoveChild(child); child.QueueFree(); }

            void Listing(string name, string terms, string? reason, string? actionLabel, System.Action? press)
            {
                var row = Kit.Row(12);
                row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var info = Kit.Column(2);
                info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                info.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                info.AddChild(Kit.Words(name, 21, 720, Kit.Ink));
                info.AddChild(Kit.Words(terms, 18, 540, Kit.Soft));
                row.AddChild(info);
                if (reason != null)
                {
                    var why = Kit.Words(reason, 18, 640, Kit.LowInk);
                    why.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                    row.AddChild(why);
                }
                else if (actionLabel != null && press != null)
                {
                    var btn = new WovenLabel(actionLabel, Kit.Butter, 19, 700, figures: true) { High = 44, Pad = 16, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                    btn.Pressed += press;
                    row.AddChild(btn);
                }
                rows.AddChild(row);
                rows.AddChild(LinenSheet.Divider());
            }

            foreach (var plot in plots)
            {
                var p = plot;
                var terms = p.Owned ? "Your plot · 12 × 12 m" : p.Renovation ? "For renovation · 12 × 12 m" : "Empty plot · 12 × 12 m";
                Listing(p.Name, terms, p.Reason, p.Owned ? "Build" : $"Buy plot · {p.Cost:0}", () =>
                {
                    Dismiss();
                    if (p.Owned) openLot(p.Lot);
                    else session.Post(new HudCommand.BuyPlot(p.Lot));
                });
            }
            foreach (var offer in offers)
            {
                var o = offer;
                var terms = plots.Any((p) => p.Lot == o.Lot && p.Owned) ? "Owned" : $"{o.Rent:0} rent · {o.Price:0} to buy";
                var beds = o.Beds == 1 ? "1 bed" : $"{o.Beds} beds";
                var due = o.Due >= 0 ? $"Pay {o.Due:0}" : $"Receive {-o.Due:0}";
                Listing(o.Name, $"{beds} · {terms}", o.Reason, $"Move in · {due}", () =>
                {
                    Dismiss();
                    session.Post(new HudCommand.MoveHome(o.Lot, buying, selling));
                });
            }
            Callable.From(Relayout).CallDeferred();
        }
    }

    bool _dutyAsked;

    /// <summary>
    /// A duty that asks for a piece laid out ("Set a piece in the yard") opens build mode by itself, once
    /// per ask: the sim's snapshot says so (<see cref="SimSnapshot.WantsBuild"/>) and closing settles it.
    /// </summary>
    public override void _Process(double delta)
    {
        var wants = _session.Snapshot.WantsBuild;
        if (!wants)
        {
            _dutyAsked = false;
            return;
        }
        if (_dutyAsked || Active || Build == null || !Build.IsInsideTree()) return;
        _dutyAsked = true;
        _session.Say("Lay the piece out, then press Done");
        Open();
    }

    /// <summary>B opens build mode, and B again leaves it keeping the house (main.ts).</summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (!Menu.Prefs.Is(e, "build")) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        if (Build.Active) Build.Done();
        else Open();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Hold the sim, take its world and open build mode on it.</summary>
    public void Open() => OpenLot(null);

    public async void OpenLot(string? lot)
    {
        if (Active || !Build.IsInsideTree()) return;
        _opening = true;
        // (Before the copy is taken, so the guide's mark is in it.)
        _session.Post(new Hearth.Hud.HudCommand.Tried("build"));
        _pace = _session.Sim.Pace;
        _session.Sim.Pace = 0;
        try
        {
            // Between substeps on the sim thread: a copy the view may edit while the sim holds.
            _world = await _session.Sim.Ask((world) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(world)));
        }
        catch (Exception error)
        {
            _opening = false;
            _session.Sim.Pace = _pace;
            _session.Say($"Could not open build mode: {error.Message}");
            return;
        }
        var result = BuildLife.OpenHome(_world, lot);
        if (!result.Ok)
        {
            _session.Say(result.Issues[0].Message);
            _world = null;
            _opening = false;
            _session.Sim.Pace = _pace;
            return;
        }
        Quiet(true);
        _opening = false;
        Changed?.Invoke(true);
        Build.Enter(_world, _camera, _view, result.Value);
    }

    void Close(bool keep)
    {
        var world = _world;
        var changed = Build.Exit(keep);
        Quiet(false);
        if (world != null)
        {
            // A firing that asked for a piece laid out takes it now (main.ts settleLay).
            var lay = world.Duties?.Posts.Exists((post) => post.WantsBuild || (post.Objective == "lay" && post.Choice != "lay")) == true;
            Duties.SettleLay(world);
            if (changed || lay) _session.Sim.ReplaceWorld(world);
        }
        _world = null;
        _session.Sim.Pace = _pace;
        _session.CaptureHud();
        Changed?.Invoke(false);
    }

    void Quiet(bool on)
    {
        if (on)
        {
            _quieted.Clear();
            foreach (var node in _quiet())
            {
                var visible = node is CanvasLayer layer ? layer.Visible : true;
                _quieted.Add((node, node.ProcessMode, visible));
                node.ProcessMode = ProcessModeEnum.Disabled;
                if (node is CanvasLayer canvas) canvas.Visible = false;
            }
            return;
        }
        foreach (var (node, mode, visible) in _quieted)
        {
            if (!GodotObject.IsInstanceValid(node)) continue;
            node.ProcessMode = mode;
            if (node is CanvasLayer canvas) canvas.Visible = visible;
        }
        _quieted.Clear();
    }
}
