using System.Threading.Tasks;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>A viewport's picture read back from the card without holding the game up: it comes a few frames later, on the main thread.</summary>
public static class Snap
{
    /// <summary>Four bytes a pixel, row by row.</summary>
    public readonly record struct Raw(byte[] Data, int Wide, int High)
    {
        public Image ToImage() => Image.CreateFromData(Wide, High, false, Image.Format.Rgba8, Data);
    }

    /// <summary>The picture as it was last drawn; null without a screen. (Nothing comes back while nothing is drawn, as in a minimised window.)</summary>
    public static Task<Raw?> Of(Viewport view)
    {
        if (RenderingServer.GetRenderingDevice() is { } card && view.GetTexture() is { } shown)
        {
            var texture = RenderingServer.TextureGetRdTexture(shown.GetRid());
            if (texture.IsValid && card.TextureGetFormat(texture) is { Format: RenderingDevice.DataFormat.R8G8B8A8Unorm or RenderingDevice.DataFormat.R8G8B8A8Srgb } made)
            {
                var (wide, high) = ((int)made.Width, (int)made.Height);
                var there = new TaskCompletionSource<Raw?>();
                var asked = card.TextureGetDataAsync(texture, 0, Callable.From<byte[]>((data) => { there.TrySetResult(data.Length == wide * high * 4 ? new Raw(data, wide, high) : null); }));
                if (asked == Error.Ok) return there.Task;
            }
        }
        // (Where that is not to be had, at once.)
        using var image = view.GetTexture()?.GetImage();
        if (image == null || image.IsEmpty()) return Task.FromResult<Raw?>(null);
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        return Task.FromResult<Raw?>(new Raw(image.GetData(), image.GetWidth(), image.GetHeight()));
    }
}
