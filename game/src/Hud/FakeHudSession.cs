using System;
using Godot;
using Hearth.Core.Sim;
using System.Linq;

namespace Hearth.Hud;

/// <summary>
/// An <see cref="IHudSession"/> that runs a <see cref="World"/> in-process on the main thread, for
/// <c>scenes/HudPreview.tscn</c> and for checking the HUD without the game. The real game uses
/// <c>Play.PlaySession</c>, which keeps the world on the sim thread.
/// </summary>
public partial class FakeHudSession : Node, IHudSession
{
    public World World { get; private set; }
    public HudState? State { get; private set; }
    public string? CardTarget { get; set; }
    public event Action<string>? Notice;
    public event Action<Pop>? Popped;
    double clock;

    /// <summary>Seconds between captures (the game would capture a few times a second).</summary>
    public double CaptureEvery { get; set; } = 0.1;
    /// <summary>When false the world is held (for stills).</summary>
    public bool Running { get; set; } = true;
    double since;

    const string SavePath = "user://hud-preview-save.json";

    public FakeHudSession() : this(1) { }

    public FakeHudSession(double seed)
    {
        World = Worlds.CreateWorld(seed);
        Capture();
    }

    /// <summary>Run the sim forward by real seconds at its pace (in 50 ms substeps).</summary>
    public void Advance(double realSeconds)
    {
        SimLoop.Simulate(World, realSeconds);
        foreach (var line in Actions.TakeNotices(World)) Notice?.Invoke(line);
        Capture();
    }

    public void Control(string agentId)
    {
        var current = World.Agents.FirstOrDefault(a => a.Role == "player");
        var next = World.Agents.FirstOrDefault(a => a.Id == agentId);
        if (current == null || next == null || current.HouseholdId != next.HouseholdId) return;
        current.Role = "resident";
        next.Role = "player";
        Capture();
    }

    public Func<HudState, HudState>? Preview { get; set; }

    public void Capture()
    {
        State = HudCapture.Capture(World, null, CardTarget);
        if (State != null && Preview != null) State = Preview(State);
    }

    public override void _Process(double delta)
    {
        if (Running) SimLoop.Simulate(World, Math.Min(delta, 0.1));
        foreach (var line in Actions.TakeNotices(World)) Notice?.Invoke(line);
        clock += delta;
        foreach (var pop in Feedback.Take(World, clock)) Popped?.Invoke(pop);
        since += delta;
        if (since >= CaptureEvery)
        {
            since = 0;
            Capture();
        }
    }

    public HudCommand? LastCommand { get; private set; }

    public void Post(HudCommand command)
    {
        LastCommand = command;
        if (command.IsSim)
        {
            HudSimCommands.Apply(World, command, (line) => Notice?.Invoke(line));
            Capture();
            return;
        }
        switch (command)
        {
            case HudCommand.Save:
                using (var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write))
                {
                    if (file == null) { Notice?.Invoke("Could not save"); break; }
                    file.StoreString(SaveFormat.SaveWorld(World));
                }
                Notice?.Invoke("Saved");
                break;
            case HudCommand.Load:
                if (!FileAccess.FileExists(SavePath)) { Notice?.Invoke("No saved day yet"); break; }
                try
                {
                    using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
                    World = SaveFormat.LoadWorld(file.GetAsText());
                    Capture();
                    Notice?.Invoke("Loaded");
                }
                catch (Exception error)
                {
                    Notice?.Invoke(error.Message);
                }
                break;
            case HudCommand.MakeOver makeOver:
                Notice?.Invoke("The creator opens here in the game");
                break;
            default:
                GD.Print($"[hud] {command}");
                break;
        }
    }
}
