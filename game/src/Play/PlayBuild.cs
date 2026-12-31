using System;
using System.Collections.Generic;
using Godot;
using Hearth.Build;
using Hearth.Core.Sim;
using Hearth.View;
using Hearth.Hud;
using System.Linq;
using static Hearth.Hud.HudParts;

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

    async void ShowHomes()
    {
        _session.Post(new HudCommand.Tried("homes"));
        var popup = new PopupPanel { Name = "Homes", Theme = BuildTheme.Get() };
        AddChild(popup);
        var list = Column(10);
        popup.AddChild(list);
        var header = Row(12);
        list.AddChild(header);
        var title = Text("PanelTitle", "Homes on Cinder Lane");
        title.SizeFlagsHorizontal = Godot.Control.SizeFlags.ExpandFill;
        header.AddChild(title);
        header.AddChild(Button("CloseButton", "Close", popup.Hide));
        var options = Row(8);
        list.AddChild(options);
        var buy = new CheckButton { Text = "Buy instead of rent" };
        var sell = new CheckButton { Text = "Sell purchased furniture" };
        options.AddChild(buy);
        options.AddChild(sell);
        var rows = Column(7);
        list.AddChild(rows);
        static HBoxContainer Listing(VBoxContainer parent, string name, string terms, string? reason)
        {
            var row = Row(12);
            row.CustomMinimumSize = new Vector2(0, 32);
            parent.AddChild(row);
            var heading = Text("MenuHeading", name);
            heading.CustomMinimumSize = new Vector2(122, 0);
            row.AddChild(heading);
            var description = Text("BodyLabel", terms);
            description.SizeFlagsHorizontal = Godot.Control.SizeFlags.ExpandFill;
            row.AddChild(description);
            if (reason != null) row.AddChild(Text("SectionLabel", reason));
            return row;
        }
        var request = 0;
        async System.Threading.Tasks.Task Refresh()
        {
            var serial = ++request;
            var buying = buy.ButtonPressed;
            var selling = sell.ButtonPressed;
            var (offers, plots, green) = await _session.Sim.Ask(world =>
            {
                var id = world.Agents.First(a => a.Role == "player").HouseholdId;
                return (HomeHousing.Homes(world, id, buying, selling), HomePlots.Offers(world, id),
                    world.Buildings.TryGetValue("cinder-green", out var lot) && (Hearth.Core.Building.Occupy.Placed(lot) || lot.Furniture.Count > 0));
            });
            if (!GodotObject.IsInstanceValid(rows) || serial != request) return;
            foreach (var child in rows.GetChildren()) { rows.RemoveChild(child); child.QueueFree(); }
            if (green)
            {
                var row = Listing(rows, "Cinder Green", "Your earlier build", null);
                row.AddChild(Button("PrimaryButton", "Edit", () => { popup.Hide(); OpenLot("cinder-green"); }));
            }
            foreach (var plot in plots)
            {
                var terms = plot.Owned ? "Your plot" : plot.Renovation ? "For renovation" : "Empty plot";
                var row = Listing(rows, plot.Name, $"{terms}   ·   {plot.NextStep}" +
                    (plot.Renovation && !plot.Owned ? $" · {plot.Cost} marks" : ""), plot.Reason);
                if (plot.Owned)
                {
                    var sale = Button("CloseButton", $"Sell plot & contents · {plot.SellFor}");
                    var confirm = false;
                    sale.Pressed += () =>
                    {
                        if (!confirm)
                        {
                            confirm = true;
                            sale.Text = $"Confirm sale of {plot.Name} & contents · {plot.SellFor}";
                            return;
                        }
                        popup.Hide();
                        _session.Post(new HudCommand.SellPlot(plot.Lot));
                    };
                    row.AddChild(sale);
                }
                if (plot.Reason != null) continue;
                var button = Button("PrimaryButton", plot.Owned ? "Build" : $"Buy plot · {plot.Cost}", () =>
                {
                    popup.Hide();
                    if (plot.Owned) OpenLot(plot.Lot);
                    else _session.Post(new HudCommand.BuyPlot(plot.Lot));
                });
                row.AddChild(button);
            }
            foreach (var offer in offers)
            {
                var terms = plots.Any(p => p.Lot == offer.Lot && p.Owned) ? "Owned" : $"{offer.Rent} rent   ·   {offer.Price} to buy";
                var termsLine = $"{offer.BedLabel}   ·   {terms}";
                if (offer.Reason == null || offer.Reason.StartsWith("Need "))
                    termsLine += "\n" + offer.Breakdown + (offer.Reason == null ? "" : $"   ·   Pay {offer.Due}");
                var row = Listing(rows, offer.Name, termsLine, offer.Reason);
                if (offer.Reason != null) continue;
                var due = offer.Due >= 0 ? $"Pay {offer.Due}" : $"Receive {-offer.Due}";
                var button = Button("PrimaryButton", $"Move in · {due}", () =>
                {
                    popup.Hide();
                    _session.Post(new HudCommand.MoveHome(offer.Lot, buying, selling));
                });
                row.AddChild(button);
            }
        }
        buy.Toggled += async _ => await Refresh();
        sell.Toggled += async _ => await Refresh();
        popup.PopupHide += popup.QueueFree;
        await Refresh();
        if (GodotObject.IsInstanceValid(popup)) popup.PopupCentered(new Vector2I(660, 0));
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
            if (changed && Build.Checklist is { Ready: true } && world.PlotOwners.ContainsKey(world.BuildingLot))
                _session.Say("Your new home is ready. Open Move to move in");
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
