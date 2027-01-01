// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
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
    public const string Metadata = ZaGuestMetadata.PathName;
    private const int Capacity = 262144;
    private const int EntrySize = 744;
    private const int LegacyEntrySize = 736;
    private const string RibbonBuild = "1454E9205476F6B7489737CF56306CC361F1F878000000000000000000000000";
    private const int RibbonTemplateSize = 13259;
    private const string RibbonTemplateHash = "7496382B89EC83B7D7459F6F3A4117DCF32B000D88CBB8CE834E43B355677F39";
    private const string PreviousBuild = "FB367310755E55D8812EC0C031DAB561623D4F8F000000000000000000000000";
    private const int PreviousTemplateSize = 12510;
    private const string PreviousTemplateHash = "7E8D2EAA80F529DF1D3F5406D1E5CECF75FDB1AA7B72C6933644D9F9ABD4D40F";
    private const string LegacyBuild = "B058A0BC68B3FDC627DE2676F66A295777073D36000000000000000000000000";
    private const int LegacyTemplateSize = 11812;
    private const string LegacyTemplateHash = "F65737B75DA3366D2641927B6E1CC32FEFB1AB56CDED65F31EB64F63BC630768";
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

    public static byte[]? Write(ZaGiftLibrary library) =>
        Write(library, Template.Value, Offset, legacy: false, repairNames: true, omitOfficialRibbons: true);

    // Compare the inputs to delivery without building two extra receiver modules.
    internal static bool DeliveryChanged(ZaGiftLibrary before, ZaGiftLibrary after) =>
        !DeliveryJson(before).AsSpan().SequenceEqual(DeliveryJson(after));

    private static byte[] DeliveryJson(ZaGiftLibrary library)
    {
        // Event access is encoded by RomFS alone, even for a project without ExeFS.
        var project = library with
        {
            Access = [0, 0, 0],
            Gifts = library.Gifts.Select(g => g with { StartAfterMission = null }).ToArray(),
            Reservations = library.ReleaseIds is { } release
                ? library.Reservations.Where(pair => !release.Contains(pair.Value)).ToDictionary()
                : library.Reservations,
            ReleaseIds = null,
        };
        return JsonSerializer.SerializeToUtf8Bytes(project, ZaGiftCards.Json);
    }

    private static byte[]? Write(ZaGiftLibrary library, NsoFile template, int offset, bool legacy, bool repairNames,
        bool omitOfficialRibbons)
    {
        var json = DeliveryJson(library);
        if (json.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(ZaGiftCards.Empty(), ZaGiftCards.Json))) return null;
        using var compressed = new MemoryStream();
        using (var zip = new BrotliStream(compressed, CompressionLevel.Fastest, true)) zip.Write(json);
        var enabled = library.Gifts.Where(g => g.Enabled).ToArray();
        var size = legacy ? LegacyEntrySize : EntrySize;
        var start = 32 + size * enabled.Length;
        if (start + compressed.Length > Capacity || json.Length > 1_000_000)
            throw new InvalidDataException("The gift library is too large. Remove unused variants.");
        var data = template.Data.DecompressedData.ToArray();
        var payload = data.AsSpan(offset, Capacity);
        payload.Clear();
        (legacy ? "KMZAGF01"u8 : "KMZAGF02"u8).CopyTo(payload);
        BinaryPrimitives.WriteInt32LittleEndian(payload[8..], enabled.Length);
        BinaryPrimitives.WriteInt32LittleEndian(payload[12..], (int)compressed.Length);
        for (int i = 0; i < enabled.Length; ++i)
        {
            var entry = payload.Slice(32 + size * i, size);
            Encoding.ASCII.GetBytes(enabled[i].Code, entry);
            entry[16] = enabled[i].Listed ? (byte)1 : (byte)0;
            if (!legacy)
            {
                entry[17] = (byte)(Array.IndexOf(ZaGiftCards.Events, enabled[i].UnlockEvent) + 1);
                entry[18] = enabled[i].Variants[enabled[i].Selected].RandomForm ? (byte)1 : (byte)0;
                if (enabled[i].AfterMission is { } mission)
                    BinaryPrimitives.WriteUInt64LittleEndian(entry[24..], ZaGiftProgress.Missions[mission].Work);
            }
            ZaGiftCards.Resolve(enabled[i], repairNames, omitOfficialRibbons).CopyTo(entry[^ZaGiftCards.Size..]);
        }
        compressed.ToArray().CopyTo(payload[start..]);
        BinaryPrimitives.WriteUInt64LittleEndian(payload[16..], Digest(payload));
        return template.Write(dataDecompressedData: data);
    }

    public static ZaGiftLibrary Read(byte[] bytes, out bool updateAvailable)
    {
        if (bytes.Length is > 1024 * 1024 or < 96) throw Occupied();
        var build = bytes.AsSpan(0x40, 32);
        var buildId = Convert.ToHexString(build);
        bool legacy = buildId == LegacyBuild;
        bool oldTemplate = legacy || buildId == PreviousBuild;
        bool ribbonTemplate = buildId == RibbonBuild;
        if (!oldTemplate && !ribbonTemplate && !build.SequenceEqual(Template.Value.BuildId)) throw Occupied();
        var module = NsoFile.Parse(bytes);
        var data = module.Data.DecompressedData;
        int offset = oldTemplate || ribbonTemplate ? 0 : Offset;
        if (offset + Capacity > data.Length) throw Occupied();
        var payload = data.AsSpan(offset, Capacity);
        int count = BinaryPrimitives.ReadInt32LittleEndian(payload[8..]);
        int length = BinaryPrimitives.ReadInt32LittleEndian(payload[12..]);
        if (count is < 0 or > 128) throw Occupied();
        int start = 32 + count * (legacy ? LegacyEntrySize : EntrySize);
        if (length <= 0 || length > Capacity - start) throw Occupied();
        var json = new byte[1_000_000];
        if (!BrotliDecoder.TryDecompress(payload.Slice(start, length), json, out var written)) throw Occupied();
        var library = ZaGiftCards.Parse(Encoding.UTF8.GetString(json, 0, written));
        var template = Template.Value;
        if (oldTemplate || ribbonTemplate)
        {
            // Reconstruct the previous clean receiver and authenticate the entire template
            // before checking the exact catalog bytes. Never trust an arbitrary subsdk8.
            if (oldTemplate && library.Gifts.Any(g => g.Variants.Any(v => v.RandomForm))) throw Occupied();
            if (legacy && library.Gifts.Any(g => g.AfterMission != null || g.UnlockEvent != 0)) throw Occupied();
            var clean = data.ToArray();
            clean.AsSpan(0, Capacity).Clear();
            "KMZAGF00"u8.CopyTo(clean);
            var original = module.Write(dataDecompressedData: clean);
            // Rewriting a populated module can append alignment padding. Use the exact
            // original length, then compare the entire regenerated export below.
            var (size, hash) = buildId switch
            {
                LegacyBuild => (LegacyTemplateSize, LegacyTemplateHash),
                PreviousBuild => (PreviousTemplateSize, PreviousTemplateHash),
                RibbonBuild => (RibbonTemplateSize, RibbonTemplateHash),
                _ => throw Occupied(),
            };
            if (original.Length < size ||
                Convert.ToHexString(SHA256.HashData(original.AsSpan(0, size))) != hash)
                throw Occupied();
            template = NsoFile.Parse(original[..size]);
        }
        // Two delivery formats used the same ribbon receiver.
        // Identify its delivery format from the active cards, then require an
        // exact reconstruction of the entire module, including the library.
        bool oldRibbons = false;
        bool needsRelearn = false;
        for (int i = 0; ribbonTemplate && i < count; ++i)
        {
            var card = payload.Slice(32 + i * EntrySize, EntrySize)[^ZaGiftCards.Size..];
            oldRibbons |= ZaGiftCards.HasOfficialRibbons(card);
            needsRelearn |= card[17] == 1 && BinaryPrimitives.ReadUInt64LittleEndian(card[0x268..]) != 0;
        }
        if (!bytes.AsSpan().SequenceEqual(Write(library, template, offset, legacy, repairNames: !oldTemplate,
                omitOfficialRibbons: !oldTemplate && !oldRibbons))) throw Occupied();
        updateAvailable = needsRelearn || oldRibbons || (oldTemplate && library.Gifts.Any(g => g.Enabled && g.Variants[g.Selected].Card[17] == 1));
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
            || Digest(nso.Text.DecompressedData.AsSpan(0x92DDE0, 0xEC)) != 0xBF1921D0772CF18C
            || Digest(nso.Text.DecompressedData.AsSpan(0x9D0114, 0x13C)) != 0x21B073D395723D99
            || Digest(nso.Text.DecompressedData.AsSpan(0xB58C58, 0x6F4)) != 0xDAAC54323BF52EB2
            || Digest(nso.Text.DecompressedData.AsSpan(0x2C65000, 0x10000)) != 0xAC153C5E02D37801
            || Digest(nso.Text.DecompressedData.AsSpan(0x2C751A0, 0x54)) != 0xD24751D7AC466EA8
            || Digest(nso.Text.DecompressedData.AsSpan(0x2DB7000, 0x10000)) != 0x63C42297ADC3F38F
            || Digest(nso.Text.DecompressedData.AsSpan(0x2A54A00, 0x800)) != 0x9678A3BC52D9D6C9)
            throw new InvalidDataException("The Mystery Gift receiver requires matching Z-A 2.0.2 executable code.");
        foreach (var (segment, flag) in new[] { (nso.Text, NsoFlags.CheckHashText), (nso.Ro, NsoFlags.CheckHashRo), (nso.Data, NsoFlags.CheckHashData) })
            if (nso.Flags.HasFlag(flag) && !NsoFile.ComputeHash(segment.DecompressedData).SequenceEqual(segment.Hash))
                throw new InvalidDataException("A Z-A executable checksum is invalid.");
        return ZaGuestMetadata.Required(paths, existing, installed);
    }
}
