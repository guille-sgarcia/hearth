using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Sim.Look;

namespace Hearth.Creator;

/// <summary>
/// mode.ts's host: a canvas layer over everything, scaled like the HUD (max(1, height / 900)), that
/// holds one <see cref="CreatorShell"/> for a household's members. Done hands the session's
/// committed members to <c>commit</c> (false keeps the creator open); Cancel just closes.
/// </summary>
public partial class CreatorLayer : CanvasLayer
{
    public const int LayerIndex = 20;
    public CreatorShell Shell { get; private set; } = null!;
    public CreatorSession Session { get; private set; } = null!;
    Func<List<Member>, bool> commit = (_) => true;
    /// <summary>Fired once, after Done succeeded (true) or Cancel (false), as the layer frees itself.</summary>
    public event Action<bool>? Closed;
    bool closed;

    public static CreatorLayer Open(Node parent, IReadOnlyList<Member> members, int focus, Func<List<Member>, bool> commit,
        ILibraryStore? store = null, Catalogue? cat = null, CreatorPresets? presets = null, bool dev = false,
        IReadOnlyList<Hearth.Core.Sim.StoryPerson>? neighbours = null)
    {
        var layer = new CreatorLayer { Name = "CreatorLayer", Layer = LayerIndex };
        layer.commit = commit;
        layer.Session = new CreatorSession(members, focus, null, cat);
        layer.Shell = new CreatorShell(layer.Session, layer.Exit, store ?? new FileLibraryStore(), cat, presets, dev);
        layer.Shell.Neighbours = neighbours;
        layer.AddChild(layer.Shell);
        parent.AddChild(layer);
        return layer;
    }

    bool Exit(bool done)
    {
        if (closed) return true;
        if (done)
        {
            bool ok;
            try
            {
                ok = commit(Session.Commit());
            }
            catch (Exception e)
            {
                GD.PushError($"creator: Done failed: {e.Message}");
                ok = false;
            }
            if (!ok) return false;
        }
        closed = true;
        Closed?.Invoke(done);
        QueueFree();
        return true;
    }

    public override void _Ready()
    {
        GetViewport().SizeChanged += Fit;
        Fit();
    }

    public override void _ExitTree()
    {
        if (GetViewport() is { } vp) vp.SizeChanged -= Fit;
    }

    void Fit()
    {
        var size = GetViewport().GetVisibleRect().Size;
        float scale = Math.Max(1f, size.Y / 900f);
        Transform = Transform2D.Identity.Scaled(new Vector2(scale, scale));
        Shell.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        Shell.Position = Vector2.Zero;
        Shell.Size = size / scale;
    }
}
