using System.Threading.Tasks;
using Godot;

namespace Hearth.View;

/// <summary>
/// The one texture every surface of the look reads: four seamless noises made in code, one a channel. Red is fine
/// fibres and grit, green blades and pebbles (cells), blue broad soft patches, alpha cracks (bright along them).
/// Sampled at several scales it is grass, asphalt, plaster and weather, and its mipmaps keep it quiet far away.
/// </summary>
public static class Grain
{
    const int Size = 256;
    static ImageTexture? _made;

    public static Texture2D Texture => _made ??= Make();

    static ImageTexture Make()
    {
        var noises = new[]
        {
            new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.09f, Seed = 11, FractalOctaves = 4, FractalGain = 0.6f },
            new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.075f, Seed = 7, FractalOctaves = 2, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance },
            new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.016f, Seed = 3, FractalOctaves = 3, FractalGain = 0.42f },
            new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.02f, Seed = 23, FractalType = FastNoiseLite.FractalTypeEnum.None, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance2Sub, DomainWarpEnabled = true, DomainWarpAmplitude = 14f, DomainWarpFrequency = 0.03f },
        };
        var channels = new byte[4][];
        for (var c = 0; c < 4; c++)
        {
            using var image = noises[c].GetSeamlessImage(Size, Size);
            image.Convert(Image.Format.L8);
            channels[c] = image.GetData();
        }
        var data = new byte[Size * Size * 4];
        for (var i = 0; i < Size * Size; i++) for (var c = 0; c < 4; c++) data[i * 4 + c] = channels[c][i];
        // (The gap between two cells is dark: a crack is where it is nearly closed.)
        for (var i = 0; i < Size * Size; i++) data[i * 4 + 3] = (byte)Mathf.Clamp(255 - data[i * 4 + 3] * 9, 0, 255);
        using var packed = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, data);
        packed.GenerateMipmaps();
        return ImageTexture.CreateFromImage(packed);
    }
}
