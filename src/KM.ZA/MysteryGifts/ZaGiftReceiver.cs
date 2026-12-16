// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using KM.Core.Projects;
using KM.Formats.Executable;
using KM.ZA.ExeFs;
using KM.ZA.Workflows;

namespace KM.ZA.MysteryGifts;

internal static class ZaGiftReceiver
{
    public const string Slot = "exefs/subsdk8";
    public const string Metadata = "exefs/main.npdm";
    private const int Capacity = 262144;
    private const int EntrySize = 736;
    private static readonly Lazy<NsoFile> Template = new(() =>
    {
        using var resource = typeof(ZaGiftReceiver).Assembly.GetManifestResourceStream("KM.ZA.Resources.km-za-gifts.nso")
            ?? throw new InvalidDataException("The Z-A Mystery Gift receiver is missing.");
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return NsoFile.Parse(copy.ToArray());
    });

    private static int Offset
    {
        get
        {
            var data = Template.Value.Data.DecompressedData;
            var offset = data.AsSpan().IndexOf("KMZAGF00"u8);
            if (offset < 0 || offset + Capacity > data.Length) throw new InvalidDataException("Missing gift storage.");
            return offset;
        }
    }

    private static ulong Digest(ReadOnlySpan<byte> bytes)
    {
        ulong hash = 14695981039346656037;
        foreach (byte b in bytes) hash = unchecked((hash ^ b) * 1099511628211);
        return hash;
    }

    public static byte[]? Write(ZaGiftLibrary library)
    {
        // Event access is encoded by RomFS alone, even for a project without ExeFS.
        var project = library with { Access = [0, 0, 0] };
        var json = JsonSerializer.SerializeToUtf8Bytes(project, ZaGiftCards.Json);
        if (json.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(ZaGiftCards.Empty(), ZaGiftCards.Json))) return null;
        using var compressed = new MemoryStream();
        using (var zip = new BrotliStream(compressed, CompressionLevel.Fastest, true)) zip.Write(json);
        var enabled = library.Gifts.Where(g => g.Enabled).ToArray();
        var start = 32 + EntrySize * enabled.Length;
        if (start + compressed.Length > Capacity || json.Length > 1_000_000)
            throw new InvalidDataException("The gift library is too large. Remove unused variants.");
        var data = Template.Value.Data.DecompressedData.ToArray();
        var payload = data.AsSpan(Offset, Capacity);
        payload.Clear();
        "KMZAGF01"u8.CopyTo(payload);
        BinaryPrimitives.WriteInt32LittleEndian(payload[8..], enabled.Length);
        BinaryPrimitives.WriteInt32LittleEndian(payload[12..], (int)compressed.Length);
        for (int i = 0; i < enabled.Length; ++i)
        {
            var entry = payload.Slice(32 + EntrySize * i, EntrySize);
            Encoding.ASCII.GetBytes(enabled[i].Code, entry);
            entry[16] = enabled[i].Listed ? (byte)1 : (byte)0;
            ZaGiftCards.Resolve(enabled[i]).CopyTo(entry[24..]);
        }
        compressed.ToArray().CopyTo(payload[start..]);
        BinaryPrimitives.WriteUInt64LittleEndian(payload[16..], Digest(payload));
        return Template.Value.Write(dataDecompressedData: data);
    }

    public static ZaGiftLibrary Read(byte[] bytes)
    {
        if (bytes.Length > 1024 * 1024 || bytes.Length < 96 ||
            !bytes.AsSpan(0x40, 32).SequenceEqual(Template.Value.BuildId)) throw Occupied();
        var data = NsoFile.Parse(bytes).Data.DecompressedData;
        var payload = data.AsSpan(Offset, Capacity);
        int count = BinaryPrimitives.ReadInt32LittleEndian(payload[8..]);
        int length = BinaryPrimitives.ReadInt32LittleEndian(payload[12..]);
        if (count is < 0 or > 128 || length is <= 0 or > Capacity) throw Occupied();
        var json = new byte[1_000_000];
        if (!BrotliDecoder.TryDecompress(payload.Slice(32 + count * EntrySize, length), json, out var written)) throw Occupied();
        var library = ZaGiftCards.Parse(Encoding.UTF8.GetString(json, 0, written));
        if (!bytes.AsSpan().SequenceEqual(Write(library))) throw Occupied();
        return library;
    }

    public static InvalidDataException Occupied() => new("Another module or unsupported changes occupy exefs/subsdk8.");

    public static byte[] Check(OpenedProject project, byte[]? existing, bool installed)
    {
        var paths = project.Paths;
        if (string.IsNullOrWhiteSpace(paths.BaseExeFsPath) ||
            ZaExeFsMainFileResolver.ResolveEffective(project) is not { } main || ZaExeFsMainFileResolver.IsPatchPath(main.Reference.RelativePath))
            throw new InvalidDataException("Local gifts require Z-A 2.0.2 ExeFS. Event access is available separately.");
        if (File.Exists(Path.Combine(paths.BaseExeFsPath, "subsdk8"))) throw Occupied();
        var nso = NsoFile.Inspect(main.ReadBytes());
        if (Convert.ToHexString(nso.BuildId) != "B1F12FD919EAE86AB8A978317677E64BCE443D1F000000000000000000000000"
            || nso.Text.Header.MemoryOffset != 0 || nso.Ro.Header.MemoryOffset != 0x3164000 || nso.Data.Header.MemoryOffset != 0x3BC2000
            || Digest(nso.Text.DecompressedData.AsSpan(0x2C65000, 0x10000)) != 0xAC153C5E02D37801
            || Digest(nso.Text.DecompressedData.AsSpan(0x2C751A0, 0x54)) != 0xD24751D7AC466EA8
            || Digest(nso.Text.DecompressedData.AsSpan(0x2DB7000, 0x10000)) != 0x63C42297ADC3F38F
            || Digest(nso.Text.DecompressedData.AsSpan(0x2A54A00, 0x800)) != 0x9678A3BC52D9D6C9)
            throw new InvalidDataException("The Mystery Gift receiver requires matching Z-A 2.0.2 executable code.");
        foreach (var (segment, flag) in new[] { (nso.Text, NsoFlags.CheckHashText), (nso.Ro, NsoFlags.CheckHashRo), (nso.Data, NsoFlags.CheckHashData) })
            if (nso.Flags.HasFlag(flag) && !NsoFile.ComputeHash(segment.DecompressedData).SequenceEqual(segment.Hash))
                throw new InvalidDataException("A Z-A executable checksum is invalid.");
        var file = new FileInfo(Path.Combine(paths.BaseExeFsPath, "main.npdm"));
        if (!file.Exists || file.Length > NpdmRuntimeCapabilityPatcher.MaximumNpdmBytes)
            throw new InvalidDataException("The Z-A game metadata is unavailable.");
        var original = File.ReadAllBytes(file.FullName);
        var derived = NpdmRuntimeCapabilityPatcher.AddGuestRuntimeCapabilities(original, needsSdCard: false);
        if (existing != null && (!installed || !existing.AsSpan().SequenceEqual(derived)))
        {
            if (existing.AsSpan().SequenceEqual(NpdmRuntimeCapabilityPatcher.AddGuestRuntimeCapabilities(original)))
                return existing;
            throw new InvalidDataException("The existing main.npdm belongs to another mod. Keep the event controls or resolve the conflict.");
        }
        return derived;
    }
}
