using System;
using System.Collections.Generic;
using System.Globalization;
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
/// good for one look, one step of the style (<see cref="Style"/>), one state of the code that cuts figures (<see cref="FigureCode"/>) and one base body:
/// any of them changed, it is cut again. The lane's first residents come ready-cut with the game (<see cref="Shipped"/>). The oldest go
/// when the folder outgrows <see cref="Most"/>. A file that cannot be read is dropped and the figure cut.
/// <para>
/// A figure is two files: <c>.figure</c> has everything it needs to be seen from a few metres off, and <c>.near</c> the
/// full meshes, most of its size, read only for those the camera comes close to (<see cref="Figure.KeepNear"/>).
/// </para>
/// </summary>
public static partial class FigureCache
{
    /// <summary>The most the folder holds, in bytes.</summary>
    const long Most = 700L << 20;
    /// <summary>Raise when the files' own layout changes (the cut's code is in the key already).</summary>
    const string Layout = "5";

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

    /// <summary>Where the game carries its first residents, cut when it was built (<c>scenes/BakeFigures.tscn</c>).</summary>
    public const string Shipped = "res://figures/";
    /// <summary>Keep them here instead of <c>user://figures</c> (the bake; set before anything is cut).</summary>
    public static string? Elsewhere;
    /// <summary>How hard the files are packed: quick for what is kept as it is played, harder for what is shipped.</summary>
    public static int Quality = 1;

    static readonly Lazy<string> Folder = new(() =>
    {
        var folder = Elsewhere ?? ProjectSettings.GlobalizePath("user://figures");
        Directory.CreateDirectory(folder);
        return folder;
    });
    // (Asked anew for every figure: the step of the style is changed while the game runs, and is another on a thread that cuts for another.)
    static string Version => VersionOf(FigureCode.Hash, FigureCode.Body, FigureMesh.NoLods, Style.Step, true, PlayLook.On, PlayLook.Head);

    /// <summary>What a file's name is made from beside the look: the same on every machine, whatever its language writes 1.06 as.</summary>
    public static string VersionOf(string code, string body, bool noLods, int step, bool sculpted, bool playLook, float head) =>
        string.Create(CultureInfo.InvariantCulture, $"{Layout} {code} {body} {noLods} {step} {sculpted} {playLook} {head}");

    /// <summary>
    /// A look without the last digits of its fractions: a face is reckoned with powers and roots, whose very last digit differs between Windows, Linux
    /// and a Mac. Three of the nine who came with the game had another name on Windows, and three others on a Mac, and were cut again.
    /// </summary>
    public static string Alike(string look) => LongFraction().Replace(look, (one) => (Math.Round(double.Parse(one.Value, CultureInfo.InvariantCulture), 9) + 0.0).ToString("0.#########", CultureInfo.InvariantCulture));
    [System.Text.RegularExpressions.GeneratedRegex(@"(?<![\w.#])-?\d+\.\d+(?:[eE][+-]?\d+)?(?![\w.])")]
    private static partial System.Text.RegularExpressions.Regex LongFraction();

    /// <summary><c>--say-figures</c>: what each name was made from is written to the log, to compare between machines.</summary>
    public static bool Say;

    static string PathOf(Appearance look, bool packed)
    {
        var text = $"{Version} {packed} {Alike(look.ToJson())}";
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 12).ToLowerInvariant();
        if (Say) GD.Print($"Figures: {name} is {text}");
        return Path.Combine(Folder.Value, name + ".figure");
    }

    /// <summary>The look's cut from disk, or null.</summary>
    public static FigureCut? Take(Appearance look)
    {
        if (Off || !_on.Value) return null;
        var path = PathOf(look, MeshSource.IsPacking);
        var near = Path.ChangeExtension(path, ".near");
        var here = File.Exists(path) && File.Exists(near);
        if (!here && !Unship(path, near)) return null;
        try
        {
            using var lap = Prof.Lap("cache: read");
            FigureCut cut;
            // (Its meshes come with their packed arrays: not packed again.)
            var bytes = Unpack(path, out int length);
            try { using (MeshSource.Plain()) cut = (FigureCut)Freezer.Thaw(bytes, length)!; }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(bytes); }
            cut.Origin = here ? Origin.Kept : Origin.Shipped;
            cut.NearPath = near;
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

    /// <summary>One that came with the game is put with the rest, where it is read a piece at a time: true once it is there.</summary>
    static readonly object Shelf = new();
    static bool Unship(string path, string near)
    {
        // (What is baked to be shipped is cut, not copied from what was shipped before.)
        if (Elsewhere != null) return false;
        // (One at a time, and not while the folder is being tidied: a .near still without its .figure was taken for a leftover and thrown away.)
        lock (Shelf) try
        {
            if (File.Exists(path) && File.Exists(near)) return true;
            // (The .figure last: with it there, both are.)
            foreach (var to in new[] { near, path })
            {
                var from = Shipped + Path.GetFileName(to);
                if (!Godot.FileAccess.FileExists(from)) return false;
                var bytes = Godot.FileAccess.GetFileAsBytes(from);
                if (bytes.Length == 0) return false;
                File.WriteAllBytes(to + ".part", bytes);
                File.Move(to + ".part", to, true);
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.Print($"Figures: {Path.GetFileName(path)} came with the game but could not be put on disk ({error.Message}); cut instead");
            return false;
        }
    }

    /// <summary>
    /// The full meshes in a figure's <c>.near</c> file, by their number in <see cref="FigureCut.Whole"/>, made on this
    /// thread and its helpers. Null when they cannot be read: both files are dropped, so the figure is cut again.
    /// </summary>
    public static ArrayMesh?[]? TakeNear(string near)
    {
        try
        {
            FigureMesh?[] all;
            var bytes = Unpack(near, out int length);
            try { all = (FigureMesh?[])Freezer.Thaw(bytes, length)!; }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(bytes); }
            var made = new ArrayMesh?[all.Length];
            using (MeshSource.Plain()) Parallel.For(0, all.Length, i => made[i] = all[i]?.Make());
            return made;
        }
        catch (Exception error)
        {
            GD.Print($"Figures: {Path.GetFileName(near)} could not be read ({error.Message}); cut again");
            foreach (var file in new[] { near, Path.ChangeExtension(near, ".figure") }) try { File.Delete(file); } catch (IOException) { }
            return null;
        }
    }

    static int _told;
    static Task _writing = Task.CompletedTask;

    /// <summary>Keep a cut just made (what may change is written down now; the meshes' arrays, the packing and the file come behind).</summary>
    public static void Keep(Appearance look, FigureCut cut)
    {
        if (Off || !_on.Value) return;
        try
        {
            var path = PathOf(look, MeshSource.IsPacking);
            var near = Path.ChangeExtension(path, ".near");
            Freezer.Frozen bytes, full;
            using (Prof.Lap("cache: freeze"))
            {
                var whole = cut.Whole().ToArray();
                var apart = new HashSet<ArrayMesh>();
                var meshes = new FigureMesh?[whole.Length];
                for (int i = 0; i < whole.Length; i++)
                    if (i < cut.Light.Length && cut.Light[i][0] is not null && FigureMesh.Of(whole[i]) is { } data) { meshes[i] = data; apart.Add(whole[i]); }
                bytes = Freezer.Freeze(cut, apart);
                full = Freezer.Freeze(meshes);
            }
            cut.NearPath = near;
            lock (Folder)
                _writing = Beside.Run(_writing.ContinueWith(_ =>
                {
                    foreach (var (to, what) in new[] { (near, full), (path, bytes) })
                    {
                        var temp = to + ".part";
                        Pack(temp, what);
                        File.Move(temp, to, true);
                    }
                    lock (Shelf) Trim();
                }).ContinueWith(t => { if (t.Exception != null) GD.Print($"Figures: not kept ({t.Exception.InnerException?.Message})"); }));
        }
        catch (Exception error)
        {
            if (Interlocked.Exchange(ref _told, 1) == 0) GD.PushWarning($"Figures: a cut cannot be kept on disk, every launch will make it again ({error.Message})");
        }
    }

    const int Block = 1 << 20;

    /// <summary>In blocks of a megabyte, each on its own, so every core opens some: the length, each block's packed length, the blocks.</summary>
    static void Pack(string path, Freezer.Frozen frozen)
    {
        var pool = System.Buffers.ArrayPool<byte>.Shared;
        int length = frozen.Length;
        var bytes = pool.Rent(length);
        try
        {
            frozen.CopyTo(bytes.AsMemory(0, length));
            using var output = File.Create(path);
            int count = (length + Block - 1) / Block;
            var packed = new (byte[] Bytes, int Length)[count];
            // (One core only: this goes on while others are being cut.)
            for (int i = 0; i < count; i++)
            {
                var from = bytes.AsSpan(i * Block, Math.Min(Block, length - i * Block));
                var to = pool.Rent(BrotliEncoder.GetMaxCompressedLength(from.Length));
                if (!BrotliEncoder.TryCompress(from, to, out int n, quality: Quality, window: 20)) throw new IOException("a block would not pack");
                packed[i] = (to, n);
            }
            output.Write(BitConverter.GetBytes(length));
            foreach (var (_, n) in packed) output.Write(BitConverter.GetBytes(n));
            foreach (var (b, n) in packed) { output.Write(b, 0, n); pool.Return(b); }
        }
        finally { pool.Return(bytes); }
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
        foreach (var file in files)
        {
            var near = new FileInfo(Path.ChangeExtension(file.FullName, ".near"));
            held += file.Length + (near.Exists ? near.Length : 0);
            if (held <= Most) continue;
            file.Delete();
            if (near.Exists) near.Delete();
        }
        foreach (var near in new DirectoryInfo(Folder.Value).GetFiles("*.near"))
            if (!File.Exists(Path.ChangeExtension(near.FullName, ".figure"))) near.Delete();
    }
}
