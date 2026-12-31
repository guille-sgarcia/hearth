using System.IO;

namespace Hearth.Core.View;

/// <summary>The file in which the engine keeps what the driver made of the shaders (Godot 4.7.2, <c>RenderingDeviceDriverVulkan::PipelineCacheHeader</c>).</summary>
public static class ShaderFile
{
    public const uint MAGIC = 0x365;
    public const int HEADER = 48;

    /// <summary>Whether all of it is there: it says at its beginning how long it is, and the engine throws away one that is shorter. A file of another kind is nothing we know of, and is left alone.</summary>
    public static bool Whole(Stream file)
    {
        if (file.Length < HEADER) return false;
        using var reader = new BinaryReader(file, System.Text.Encoding.UTF8, leaveOpen: true);
        file.Position = 0;
        return reader.ReadUInt32() != MAGIC || file.Length >= HEADER + (long)reader.ReadUInt32();
    }
}
