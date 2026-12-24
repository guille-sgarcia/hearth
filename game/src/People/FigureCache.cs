using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Cut figures kept on disk (<c>user://figures</c>), so the lane's people are cut once and read ever after. A file is
/// good for one look, one build of the game and one base body: any of them changed, it is cut again. The oldest go
/// when the folder outgrows <see cref="Most"/>. A file that cannot be read is dropped and the figure cut.
/// </summary>
public static class FigureCache
{
    /// <summary>The most the folder holds, in bytes.</summary>
    const long Most = 700L << 20;
    /// <summary>Raise when the files' own layout changes (the cut's code is in the key already).</summary>
    const string Layout = "3";

    /// <summary>Off: always cut (<c>--figure-cache=off</c>, for timing).</summary>
    public static bool Off;

    static readonly AsyncLocal<bool> _on = new();
    /// <summary>Figures built in this scope come from the cache, and go into it (the lane's people; not the creator's, which change as you look).</summary>
    public static IDisposable Open() => new Scope();
    sealed class Scope : IDisposable
    {
        readonly bool _was = _on.Value;
        public Scope() => _on.Value = true;
        public void Dispose() => _on.Value = _was;
    }

    static readonly Lazy<string> Folder = new(() =>
    {
        var folder = ProjectSettings.GlobalizePath("user://figures");
        Directory.CreateDirectory(folder);
        return folder;
    });
    static readonly Lazy<string> Version = new(() =>
        $"{Layout} {typeof(FigureCache).Assembly.ManifestModule.ModuleVersionId} {typeof(Hearth.Core.Sim.Appearance).Assembly.ManifestModule.ModuleVersionId} {Godot.FileAccess.GetMd5("res://models/human.bin")} {FigureMesh.NoLods}");

    static string PathOf(Appearance look, bool packed)
    {
        var key = SHA256.HashData(Encoding.UTF8.GetBytes($"{Version.Value} {packed} {look.ToJson()}"));
        return Path.Combine(Folder.Value, Convert.ToHexString(key, 0, 12).ToLowerInvariant() + ".figure");
    }

    /// <summary>The look's cut from disk, or null.</summary>
    public static FigureCut? Take(Appearance look)
    {
        if (Off || !_on.Value) return null;
        var path = PathOf(look, MeshSource.IsPacking);
        if (!File.Exists(path)) return null;
        try
        {
            using var lap = Prof.Lap("cache: read");
            FigureCut cut;
            // (Its meshes come with their packed arrays: not packed again.)
            var bytes = Unpack(path, out int length);
            try { using (MeshSource.Plain()) cut = (FigureCut)Freezer.Thaw(bytes, length)!; }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(bytes); }
            cut.FromDisk = true;
            try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch (IOException) { }
            return cut;
        }
        catch (Exception error)
        {
            GD.Print($"Figures: {Path.GetFileName(path)} could not be read ({error.Message}); cut again");
            try { File.Delete(path); } catch (IOException) { }
            return null;
        }
    }

    static int _told;
    static Task _writing = Task.CompletedTask;

    /// <summary>Keep a cut just made (its bytes are taken now; packed and written behind).</summary>
    public static void Keep(Appearance look, FigureCut cut)
    {
        if (Off || !_on.Value) return;
        try
        {
            var path = PathOf(look, MeshSource.IsPacking);
            byte[] bytes;
            using (Prof.Lap("cache: freeze")) bytes = Freezer.Freeze(cut);
            lock (Folder)
                _writing = _writing.ContinueWith(_ =>
                {
                    var temp = path + ".part";
                    File.WriteAllBytes(temp, Pack(bytes));
                    File.Move(temp, path, true);
                    Trim();
                }).ContinueWith(t => { if (t.Exception != null) GD.Print($"Figures: not kept ({t.Exception.InnerException?.Message})"); });
        }
        catch (Exception error)
        {
            if (Interlocked.Exchange(ref _told, 1) == 0) GD.PushWarning($"Figures: a cut cannot be kept on disk, every launch will make it again ({error.Message})");
        }
    }

    const int Block = 1 << 20;

    /// <summary>In blocks of a megabyte, each on its own, so every core opens some: the length, each block's packed length, the blocks.</summary>
    static byte[] Pack(byte[] bytes)
    {
        var blocks = new byte[(bytes.Length + Block - 1) / Block][];
        Parallel.For(0, blocks.Length, i =>
        {
            var from = bytes.AsSpan(i * Block, Math.Min(Block, bytes.Length - i * Block));
            var to = new byte[BrotliEncoder.GetMaxCompressedLength(from.Length)];
            if (!BrotliEncoder.TryCompress(from, to, out int n, quality: 1, window: 20)) throw new IOException("a block would not pack");
            blocks[i] = to[..n];
        });
        using var output = new MemoryStream();
        output.Write(BitConverter.GetBytes(bytes.Length));
        foreach (var b in blocks) output.Write(BitConverter.GetBytes(b.Length));
        foreach (var b in blocks) output.Write(b);
        return output.ToArray();
    }

    /// <summary>The file's bytes in a borrowed array (longer than <paramref name="length"/>), which the caller gives back.</summary>
    static byte[] Unpack(string path, out int length)
    {
        using var open = File.OpenHandle(path);
        int size = (int)RandomAccess.GetLength(open);
        var file = System.Buffers.ArrayPool<byte>.Shared.Rent(size);
        for (int read = 0; read < size;)
        {
            int n = RandomAccess.Read(open, file.AsSpan(read, size - read), read);
            if (n == 0) throw new EndOfStreamException();
            read += n;
        }
        int all = length = BitConverter.ToInt32(file, 0);
        var bytes = System.Buffers.ArrayPool<byte>.Shared.Rent(all);
        int count = (all + Block - 1) / Block;
        var at = new int[count + 1];
        at[0] = 4 + count * 4;
        for (int i = 0; i < count; i++) at[i + 1] = at[i] + BitConverter.ToInt32(file, 4 + i * 4);
        Parallel.For(0, count, i =>
        {
            Quiet.Here();
            var to = bytes.AsSpan(i * Block, Math.Min(Block, all - i * Block));
            if (!BrotliDecoder.TryDecompress(file.AsSpan(at[i], at[i + 1] - at[i]), to, out int n) || n != to.Length) throw new InvalidDataException("a block would not open");
        });
        System.Buffers.ArrayPool<byte>.Shared.Return(file);
        return bytes;
    }

    /// <summary>Wait for what is still being written (the bench, before it ends the game).</summary>
    public static void Settle()
    {
        Task writing;
        lock (Folder) writing = _writing;
        writing.Wait(20000);
    }

    static void Trim()
    {
        var files = new DirectoryInfo(Folder.Value).GetFiles("*.figure").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        long held = 0;
        foreach (var file in files) if ((held += file.Length) > Most) file.Delete();
    }
}
