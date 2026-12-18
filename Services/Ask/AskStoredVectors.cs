using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// Help's passages and the phrasings, already read by the larger model the matching model is aligned to
/// (snowflake-arctic-embed-m-v1.5), so a user's PC only reads what is typed. Worked out while TrayTrigger is built
/// (Debug: --screenshot-ask-vectors) and kept in the app as AskStoredVectors.bin: per text, the first 16 bytes of its
/// SHA-256 and <see cref="AskModel.Dimensions"/> half-precision numbers. Text it doesn't have is read by the small model.
/// </summary>
internal static class AskStoredVectors
{
    internal const string ResourceName = "AskStoredVectors.bin";
    private const int Magic = 0x31565454; // "TTV1"

    private static readonly Lazy<(Dictionary<UInt128, float[]> Vectors, string Tag)> Loaded = new(Load);

    /// <summary>What the stored numbers are: a short hash of the file, or "none" when the build has none.</summary>
    internal static string Tag => Loaded.Value.Tag;


    /// <summary>The stored numbers for exactly this text, or null.</summary>
    internal static float[]? Find(string text) => Loaded.Value.Vectors.GetValueOrDefault(Key(text));

    internal static UInt128 Key(string text)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(text), hash);
        return new UInt128(BitConverter.ToUInt64(hash[..8]), BitConverter.ToUInt64(hash[8..16]));
    }

    private static (Dictionary<UInt128, float[]>, string) Load()
    {
        try
        {
            using var stream = typeof(AskStoredVectors).Assembly.GetManifestResourceStream(ResourceName);
            if (stream == null) return ([], "none");
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            var bytes = copy.ToArray();
            return (Read(bytes), Convert.ToHexString(SHA256.HashData(bytes))[..16]);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Ask", $"The stored numbers for Help couldn't be read; the matching model reads Help itself: {ex.Message}");
            return ([], "none");
        }
    }

    internal static Dictionary<UInt128, float[]> Read(byte[] bytes)
    {
        using var reader = new BinaryReader(new MemoryStream(bytes));
        if (reader.ReadInt32() != Magic) throw new InvalidDataException("Not a stored-vectors file.");
        int dims = reader.ReadInt32(), count = reader.ReadInt32();
        if (dims != AskModel.Dimensions) throw new InvalidDataException($"Stored numbers have {dims} per text, not {AskModel.Dimensions}.");
        var vectors = new Dictionary<UInt128, float[]>(count);
        for (int i = 0; i < count; i++)
        {
            ulong lower = reader.ReadUInt64(), upper = reader.ReadUInt64();
            var vector = new float[dims];
            for (int d = 0; d < dims; d++) vector[d] = (float)BitConverter.UInt16BitsToHalf(reader.ReadUInt16());
            vectors[new UInt128(upper, lower)] = vector;
        }
        return vectors;
    }

    /// <summary>Writes the file: each distinct text once, its numbers already scaled to length 1.</summary>
    internal static void Write(string path, IEnumerable<(string Text, float[] Vector)> entries)
    {
        var distinct = entries.GroupBy(e => Key(e.Text)).Select(g => (Key: g.Key, g.First().Vector)).OrderBy(e => e.Key).ToList();
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(Magic);
        writer.Write(AskModel.Dimensions);
        writer.Write(distinct.Count);
        foreach (var (key, vector) in distinct)
        {
            if (vector.Length != AskModel.Dimensions) throw new ArgumentException("Wrong number of numbers.");
            writer.Write((ulong)key);
            writer.Write((ulong)(key >> 64));
            foreach (float v in vector) writer.Write(BitConverter.HalfToUInt16Bits((Half)v));
        }
    }
}
