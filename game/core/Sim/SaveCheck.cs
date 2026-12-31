using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Hearth.Core.Sim;

/// <summary>
/// A save's own check, in the same file and written with it: <c>{"check":"SHA-256 of all that follows",…,"checked":true}</c>. One
/// changed digit is still JSON and still a world, only not the one that was saved; nothing beside the file can tell that from a card
/// that was not written. Both ends say that there is a check, so a change to one of them does not pass for a save from before there
/// was any: those have neither, and open as they always did. Readers that know nothing of it pass over two more words.
/// </summary>
public static class SaveCheck
{
    public enum State
    {
        /// <summary>From before saves had one, or not a save at all.</summary>
        None,
        Good,
        /// <summary>These are not the bytes that were written.</summary>
        Broken,
    }

    static readonly byte[] Head = Encoding.ASCII.GetBytes("{\"check\":\"");
    static readonly byte[] Tail = Encoding.ASCII.GetBytes(",\"checked\":true}");
    const int DIGITS = 64;

    /// <summary>The save with its check. What is no JSON object is left as it is.</summary>
    public static string Seal(string save)
    {
        if (save.Length < 3 || save[0] != '{' || save[^1] != '}' || Of(Encoding.UTF8.GetBytes(save)) != State.None) return save;
        var rest = string.Concat(save.AsSpan(1, save.Length - 2), Encoding.ASCII.GetString(Tail));
        return $"{{\"check\":\"{Sum(Encoding.UTF8.GetBytes(rest))}\",{rest}";
    }

    public static State Of(ReadOnlySpan<byte> bytes)
    {
        var from = Head.Length + DIGITS + 2;
        if (bytes.StartsWith(Head))
            return bytes.Length > from && bytes[from - 2] == '"' && bytes[from - 1] == ',' && bytes[from..].EndsWith(Tail)
                && Encoding.ASCII.GetString(bytes.Slice(Head.Length, DIGITS)) == Sum(bytes[from..]) ? State.Good : State.Broken;
        return bytes.EndsWith(Tail) ? State.Broken : State.None;
    }

    /// <summary>Throws <see cref="InvalidDataException"/> when a save is not as it was written.</summary>
    public static void Demand(string save)
    {
        if (Of(Encoding.UTF8.GetBytes(save)) == State.Broken) throw new InvalidDataException("This save is damaged: it is not as it was written");
    }

    static string Sum(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
