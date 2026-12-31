using System;
using Godot;

namespace Hearth.View;

/// <summary>
/// Whether this card can draw the lit mist (volumetric fog), asked in one place by all who would switch it on: the street's air, the
/// picture's presets and the bench. It needs a kind of picture not every card can keep (a virtual Mac's cannot), and Godot goes on without
/// asking, to a crash. <c>--no-mist</c> plays such a card (<c>scripts/mist.txt</c>).
/// </summary>
public static class Mist
{
    static readonly Lazy<bool> can = new(() =>
    {
        var does = Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-mist") < 0 && (RenderingServer.GetRenderingDevice() is not { } card
            || card.TextureIsFormatSupportedForUsage(RenderingDevice.DataFormat.R32Uint, RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.StorageAtomicBit));
        if (!does) GD.Print("Picture: this card cannot draw lit mist, so there is none");
        return does;
    });

    public static bool Can => can.Value;
}
