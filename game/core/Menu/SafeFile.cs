using System;
using System.IO;
using System.Threading;

namespace Hearth.Core.Menu;

/// <summary>
/// Writing a file so that a crash or a full disk never leaves half of one: the bytes go to a temporary file
/// beside it, are pushed to the disk, and only then take the name. (A save goes through
/// <see cref="Hearth.Core.Sim.AppSave.WriteSave"/>, which does the same and keeps the one before.)
/// </summary>
public static class SafeFile
{
    public const string TEMP = ".tmp";

    /// <summary>
    /// Do something with a file that another program (a virus scanner, a cloud folder) may be holding just now: tried again for
    /// some two seconds before the refusal is let through. Not for the thread that draws.
    /// </summary>
    public static T Patiently<T>(Func<T> work)
    {
        for (var wait = 30; ; wait *= 2)
        {
            try { return work(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException && error is not (FileNotFoundException or DirectoryNotFoundException) && wait < 1500) { Thread.Sleep(wait); }
        }
    }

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
