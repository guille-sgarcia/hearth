using System;

namespace Hearth.Core.View;

/// <summary>
/// When the light the sky lends the scene is worked out anew. The dome itself is drawn every frame; what it lends (the
/// shade's colour, the reflections) is filtered from it over the next few frames, and done for ever if anything of it is said
/// to have changed. So it is done again once the sky has moved by about one step of a screen's 256, and not before.
/// </summary>
public sealed class SkyRefresh
{
    /// <summary>The share of itself a colour may change by.</summary>
    public const float Colour = 0.01f;
    /// <summary>How far the sun or the moon may go (half a degree), and night or cloud come on.</summary>
    public const float Way = 0.01f, Share = 0.01f;
    /// <summary>How far the clouds may drift, in their layer's units (a heap is about one across).</summary>
    public const float Drift = 0.02f;

    float[] _colours = [], _ways = [], _shares = [], _drift = [];

    /// <summary>True, and these are the ones to hold the next against, when the sky has changed enough. Three numbers a colour.</summary>
    public bool Due(ReadOnlySpan<float> colours, ReadOnlySpan<float> ways, ReadOnlySpan<float> shares, ReadOnlySpan<float> drift)
    {
        if (!Coloured(colours) && !Moved(_ways, ways, Way) && !Moved(_shares, shares, Share) && !Moved(_drift, drift, Drift)) return false;
        (_colours, _ways, _shares, _drift) = (colours.ToArray(), ways.ToArray(), shares.ToArray(), drift.ToArray());
        return true;
    }

    /// <summary>Whatever comes next is due.</summary>
    public void Forget() => _colours = [];

    static bool Moved(float[] was, ReadOnlySpan<float> now, float limit)
    {
        if (was.Length != now.Length) return true;
        for (int i = 0; i < was.Length; i++) if (!(MathF.Abs(now[i] - was[i]) <= limit)) return true;
        return false;
    }

    // (Against the colour's strongest part: a red sun's blue is next to nothing, and its share means nothing.)
    bool Coloured(ReadOnlySpan<float> now)
    {
        if (_colours.Length != now.Length) return true;
        for (int i = 0; i + 2 < now.Length; i += 3)
        {
            float limit = Colour * MathF.Max(_colours[i], MathF.Max(_colours[i + 1], _colours[i + 2]));
            for (int k = i; k < i + 3; k++) if (!(MathF.Abs(now[k] - _colours[k]) <= limit)) return true;
        }
        return false;
    }
}
