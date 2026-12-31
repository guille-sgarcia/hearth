using System;
using System.Collections.Generic;
using Godot;
using Hearth.Build;
using Hearth.Core.Sim;
using Hearth.View;
using Hearth.Hud;
using Hearth.Hud.Glass;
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
        AddChild(new MovingScreen(_session));
    }

    public override void _ExitTree() => _session.ViewCommand -= HomesCommand;

    void HomesCommand(HudCommand command)
    {
        if (command is HudCommand.Homes && !Active) ShowHomes();
    }

    HomesModal? _homesModal;

    void ShowHomes()
    {
        _session.Post(new HudCommand.Tried("homes"));
        if (_homesModal != null && GodotObject.IsInstanceValid(_homesModal))
        {
            _homesModal.QueueFree();
            _homesModal = null;
        }
        _homesModal = new HomesModal(_session, OpenLot, () => { _homesModal = null; });
        AddChild(_homesModal);
    }

    /// <summary>
    /// "Homes on Cinder Lane" in The Thread's kit (<see cref="GlassSheet"/> over <see cref="Dimmer"/>):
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
        GlassPanel sheet = null!;
        Label purseLabel = null!;
        CheckRow buy = null!, sell = null!;
        VBoxContainer rows = null!;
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
            frame = new Control { Name = "Frame", MouseFilter = Control.MouseFilterEnum.Stop, MouseForcePassScrollEvents = false, Theme = Kit.Theme() };
            AddChild(frame);
            dimmer = new Dimmer();
            frame.AddChild(dimmer);
            dimmer.Dim(0.45f);

            sheet = new GlassPanel("Homes on Cinder Lane", 800) { Name = "Homes" };
            sheet.Closed += Dismiss;
            purseLabel = Kit.Words("", 19, 680, Kit.White, figures: true);
            Kit.Lit(purseLabel, true);
            sheet.OnHeading(purseLabel);
            frame.AddChild(sheet);

            var options = Kit.Row(20);
            buy = new CheckRow("Buy instead of rent", false, (on) => { _ = Refresh(); });
            sell = new CheckRow("Sell purchased furniture", false, (on) => { _ = Refresh(); });
            options.AddChild(buy);
            options.AddChild(sell);
            sheet.Top.AddChild(options);

            rows = sheet.Body;

            // (The game behind it gets no key while it is up: neither the camera, nor the next person, nor Build.)
            Nav.Alone = this;
            GetViewport().SizeChanged += Relayout;
            Relayout();
            Kit.Show(sheet, true);
            _ = Refresh();
            Nav.Into(sheet);
        }

        public override void _ExitTree()
        {
            GetViewport().SizeChanged -= Relayout;
            Nav.Leave(this);
        }

        public void Dismiss()
        {
            closed();
            QueueFree();
        }

        public override void _Input(InputEvent e)
        {
            // (A question of the menu's stands over it.)
            if (Nav.Alone != this) return;
            Nav.See(e, GetViewport(), open: true);
            if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B })
            {
                Dismiss();
                GetViewport().SetInputAsHandled();
            }
            else if (e is InputEventKey or InputEventJoypadButton)
            {
                // The keys that go round in the sheet and press what they are on; the first of them comes into it. All others end here.
                var goes = e is InputEventKey { Keycode: Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right }
                    or InputEventJoypadButton { ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight };
                var presses = e is InputEventKey { Keycode: Key.Enter or Key.KpEnter or Key.Space } or InputEventJoypadButton { ButtonIndex: JoyButton.A };
                var inside = GetViewport().GuiGetFocusOwner() is { } on && sheet.IsAncestorOf(on);
                if (inside && (goes || presses)) return;
                if (goes && e.IsPressed())
                {
                    Nav.On = true;
                    Nav.Into(sheet.Body, sheet);
                }
                GetViewport().SetInputAsHandled();
            }
            else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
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
            var maxH = frame.Size.Y - 64;
            sheet.Fit(new Vector2(frame.Size.X, maxH), maxH);
            sheet.Position = ((frame.Size - sheet.Size) / 2).Round();
        }

        async System.Threading.Tasks.Task Refresh()
        {
            var serial = ++request;
            var buying = buy.On;
            var selling = sell.On;
            var (offers, plots, green, purseMarks, plotChecks) = await session.Sim.Ask((world) =>
            {
                var player = world.Agents.First((a) => a.Role == "player");
                var id = player.HouseholdId;
                var home = world.Households.First((h) => h.Id == id);
                var purseMarks = world.Economy.Households.FirstOrDefault((h) => h.Id == id)?.Marks ?? player.Money;
                var plotOffers = HomePlots.Offers(world, id);
                var checks = new Dictionary<string, HomeChecklist>();
                foreach (var pl in plotOffers.Where((p) => p.Owned))
                    if (world.Buildings.TryGetValue(pl.Lot, out var b))
                        checks[pl.Lot] = HomePlots.Check(b, home.MemberIds.Count);
                var hasGreen = world.Buildings.TryGetValue("cinder-green", out var lot) && (Hearth.Core.Building.Occupy.Placed(lot) || lot.Furniture.Count > 0);
                return (HomeHousing.Homes(world, id, buying, selling), plotOffers, hasGreen, purseMarks, checks);
            });
            if (!GodotObject.IsInstanceValid(rows) || serial != request) return;
            purseLabel.Text = $"{purseMarks:0} marks";
            using var kept = Nav.Keep(sheet);
            foreach (var child in rows.GetChildren()) { rows.RemoveChild(child); child.QueueFree(); }
            bool primaryUsed = false;

            void Listing(string name, IEnumerable<(string Text, Color Colour)> lines, string? reason, params (string Label, Color Ground, System.Action Press)[] actions)
            {
                var card = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                var box = new StyleBoxFlat
                {
                    BgColor = new Color(Colors.White, 0.90f), BorderColor = new Color(Kit.Ink, 0.14f),
                    ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
                    AntiAliasingSize = 0.7f,
                };
                box.SetBorderWidthAll(1);
                box.SetCornerRadiusAll(16);
                card.AddThemeStyleboxOverride("panel", box);

                var row = Kit.Row(12);
                row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var info = Kit.Column(3);
                info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                info.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                info.AddChild(Kit.Words(name, 21, 720, Kit.Ink));
                foreach (var (text, colour) in lines)
                    info.AddChild(Kit.Words(text, 18, 560, colour, wrap: true, most: 440, figures: true));
                row.AddChild(info);

                var actCol = Kit.Column(6);
                actCol.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                foreach (var (label, ground, press) in actions)
                {
                    var btnGround = ground == Kit.Green && !primaryUsed ? Kit.Green : Kit.Clear;
                    if (btnGround == Kit.Green) primaryUsed = true;
                    var btn = new Pill(label, btnGround, 18, 700, figures: true) { High = 42, Pad = 14 };
                    btn.Pressed += press;
                    actCol.AddChild(btn);
                }
                if (reason != null)
                    actCol.AddChild(Kit.Words(reason, 18, 640, Kit.LowInk, wrap: true, most: 220));
                row.AddChild(actCol);
                card.AddChild(row);
                rows.AddChild(card);
            }

            if (green)
            {
                Listing("Cinder Green", new[] { ("Your earlier build", Kit.Soft) }, null,
                    ("Edit", Kit.Green, () => { Dismiss(); openLot("cinder-green"); }));
            }

            async void RefreshAfterSim()
            {
                try { await session.Sim.Ask((_) => 0); }
                catch (Exception) { }
                if (GodotObject.IsInstanceValid(rows)) await Refresh();
            }

            void ConfirmSell(string lot, string name, double sellFor)
            {
                using var asks = Nav.Keep(sheet);
                HudParts.Clear(rows);
                var card = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                var box = new StyleBoxFlat { BgColor = new Color(Colors.White, 0.94f), BorderColor = new Color(Kit.Ink, 0.16f), ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 16, ContentMarginBottom = 16, AntiAliasingSize = 0.7f };
                box.SetBorderWidthAll(1);
                box.SetCornerRadiusAll(16);
                card.AddThemeStyleboxOverride("panel", box);
                var col = Kit.Column(10);
                card.AddChild(col);
                col.AddChild(Kit.Words($"Sell {name}?", 22, 740, Kit.Ink));
                col.AddChild(Kit.Words($"You will receive +{sellFor:0} marks and give up this plot and anything built on it.", 18, 560, Kit.Soft, wrap: true, most: 540));
                var btns = Kit.Row(10);
                var yes = new Pill($"Sell plot · +{sellFor:0}", Kit.Clear, 18, 680) { High = 44, Pad = 16 };
                yes.Pressed += () => { session.Post(new HudCommand.SellPlot(lot)); Callable.From(RefreshAfterSim).CallDeferred(); };
                var no = new Pill("Keep plot", Kit.Clear, 18, 640) { High = 44, Pad = 16 };
                no.Pressed += () => Callable.From(RefreshAfterSim).CallDeferred();
                btns.AddChild(yes);
                btns.AddChild(no);
                col.AddChild(btns);
                rows.AddChild(card);
                Callable.From(Relayout).CallDeferred();
            }

            var mergedLots = new HashSet<string>();
            foreach (var plot in plots)
            {
                var p = plot;
                var readyOffer = p.Owned ? offers.FirstOrDefault((o) => o.Lot == p.Lot && o.Reason == null) : null;
                var terms = p.Owned ? "Your plot" : p.Renovation ? "For renovation" : "Empty plot";
                var lines = new List<(string, Color)>
                {
                    ($"{terms} · {(readyOffer != null ? "Ready to move in" : p.NextStep)}" + (p.Renovation && !p.Owned ? $" · {p.Cost:0} marks" : ""), Kit.Soft),
                };
                if (p.Owned && plotChecks.TryGetValue(p.Lot, out var ck))
                    lines.Add((ck.Ready ? $"Ready · {ck.BedLabel} ({ck.Total:0} incl. land)" : $"{ck.Missing} ({ck.BedLabel})", ck.Ready ? Kit.Plus : Kit.LowInk));
                else if (!p.Owned)
                    lines.Add(($"Left after plot: {purseMarks - p.Cost:0} marks · Starter cottage total: {p.StarterTotal:0} marks", purseMarks < p.Cost ? Kit.LowInk : Kit.Ink));

                var actions = new List<(string, Color, System.Action)>();
                if (readyOffer != null)
                {
                    mergedLots.Add(p.Lot);
                    var moveDue = Math.Abs(readyOffer.Due) < 0.5 ? "Free" : readyOffer.Due > 0 ? $"Pay {readyOffer.Due:0}" : $"Receive {-readyOffer.Due:0}";
                    actions.Add(($"Move in · {moveDue}", Kit.Green, () => { Dismiss(); session.Post(new HudCommand.MoveHome(readyOffer.Lot, buying, selling)); }));
                    actions.Add(("Build now", Kit.Clear, () => { Dismiss(); openLot(p.Lot); }));
                }
                else if (p.Reason == null)
                {
                    actions.Add((p.Owned ? "Build now" : $"Buy plot · {p.Cost:0}", Kit.Green, () =>
                    {
                        if (p.Owned)
                        {
                            Dismiss();
                            openLot(p.Lot);
                        }
                        else
                        {
                            session.Post(new HudCommand.BuyPlot(p.Lot));
                            Callable.From(RefreshAfterSim).CallDeferred();
                        }
                    }));
                }
                if (p.Owned)
                {
                    actions.Add(($"Sell plot & contents · +{p.SellFor:0}", Kit.Clear, () => ConfirmSell(p.Lot, p.Name, p.SellFor)));
                }
                Listing(p.Name, lines, readyOffer == null ? p.Reason : null, actions.ToArray());
            }

            foreach (var offer in offers)
            {
                if (mergedLots.Contains(offer.Lot)) continue;
                var o = offer;
                var ownedPlot = plots.Any((p) => p.Lot == o.Lot && p.Owned);
                var rate = ownedPlot ? "Owned" : $"Rent {o.Rent:0} a day · {o.Price:0} to buy";
                var lines = new List<(string, Color)> { ($"{o.BedLabel} · {rate}", Kit.Soft) };
                if (o.Fee > 0) lines.Add(($"{(o.Purchase ? "Buy price" : "Moving fee")}: −{o.Fee:0} marks", Kit.Ink));
                if (o.Sale > 0) lines.Add(($"Current home sale: +{o.Sale:0} marks", Kit.Plus));
                if (o.Furniture > 0) lines.Add(($"Furniture sold: +{o.Furniture:0} marks", Kit.Plus));
                var leftAfter = purseMarks - o.Due;
                lines.Add(($"Left after moving: {leftAfter:0} marks", leftAfter < 0 ? Kit.LowInk : Kit.Ink));

                var due = Math.Abs(o.Due) < 0.5 ? "Free" : o.Due > 0 ? $"Pay {o.Due:0}" : $"Receive {-o.Due:0}";
                if (o.Reason == null)
                    Listing(o.Name, lines, null, ($"Move in · {due}", Kit.Green, () => { Dismiss(); session.Post(new HudCommand.MoveHome(o.Lot, buying, selling)); }));
                else
                    Listing(o.Name, lines, o.Reason);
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
        if (Nav.Has(GetViewport()) is Nav.Holder.Field or Nav.Holder.Sheet) return;
        // (Asked whether to keep the changes: that is answered, not passed by.)
        if (Build.Active && Build.Hud.ConfirmOpen) { }
        else if (Build.Active) Build.Done();
        else Open();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Hold the sim, take its world and open build mode on it.</summary>
    public void Open() => OpenLot(null);

    public async void OpenLot(string? lot)
    {
        if (Active || !Build.IsInsideTree()) return;
        // (Build works on a copy of the day: a plot bought in the sheet meanwhile would be gone again at Done.)
        if (_homesModal != null && IsInstanceValid(_homesModal)) _homesModal.Dismiss();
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
            if (changed && Build.Checklist is { Ready: true } && world.PlotOwners.ContainsKey(world.BuildingLot))
                _session.Say("Your new home is ready. Move in from Homes, the house at the top right");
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
