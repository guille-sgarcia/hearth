using System;
using System.IO;

namespace Hearth.Core.Menu;

/// <summary>
/// Writing a file so that a crash or a full disk never leaves half of one: the bytes go to a temporary file
/// beside it, are pushed to the disk, and only then take the name. (A save goes through
/// <see cref="Hearth.Core.Sim.AppSave.WriteSave"/>, which does the same and keeps the one before.)
/// </summary>
public static class SafeFile
{
    public const string TEMP = ".tmp";

    public static void Write(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = $"{path}.{Guid.NewGuid():N}{TEMP}";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(data);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
