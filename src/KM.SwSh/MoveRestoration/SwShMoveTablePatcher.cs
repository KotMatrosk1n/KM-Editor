// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using KM.Core.Projects;
using KM.Formats.Executable;
using KM.SwSh.ExeFs;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    internal const int LastOriginalId = 826;
    internal const int LastId = 920;
    private const int RecordSize = 0x110;
    private const int TableSize = (LastId + 1) * RecordSize;
    private const uint OriginalBss = 0x34F0C8;
    private const int EventCapacity = 128;
    private const int StorageSize = TableSize + EventCapacity * 16;
    // Include the gap from the original MOD0 end to the next page.
    private const int AlignmentGap = (int)ExpandedAddress - (0x29844C0 + 8);
    private const uint ExpandedBss = OriginalBss + ((AlignmentGap + StorageSize + 0xFFF) & ~0xFFF);
    private const int Relocation = 0x1994820 - 0x1901000;
    private const ulong OriginalAddress = 0x28F6140;
    private const ulong ExpandedAddress = 0x2985000;

    // The original table ends immediately before live data. Relocate its sole
    // pointer into new pages after the existing BSS, keeping the sentinel at 0.
    // MOD0 end is relative to MOD0 at +8. Both editions use these same sites.
    private static readonly (int Offset, uint Original, uint Installed)[] Expansion =
    [
        (0x14, 0x029844C0, (uint)ExpandedAddress + StorageSize - 8),
        // Destructor record offsets and constructor end.
        (0x7810C4, 0x528DB415, 0x529A3015),
        (0x7810D4, 0x928DD5F9, 0x929A51F9),
        (0x7810DC, 0x528DB516, 0x529A3116),
        (0x7810E4, 0x528DC717, 0x529A4317),
        (0x7810EC, 0x528DB718, 0x529A3318),
        (0x78114C, 0x528DC909, 0x529A4509),
        (0x781158, 0x528DC809, 0x529A4409),
        (0x781164, 0x528DCA09, 0x529A4609),
        (0x781170, 0x528DC609, 0x529A4209),
        (0x78118C, 0x528DB909, 0x529A3509),
        (0x781198, 0x528DB809, 0x529A3409),
        (0x7811A4, 0x528DBA09, 0x529A3609),
        (0x7811B0, 0x528DB609, 0x529A3209),
        (0x781218, 0x528DB409, 0x529A3009),
        // Loader stop, unload count and ID validation.
        (0x7813BC, 0xF10CEE9F, 0xF10E669F),
        (0x7813F4, 0x52806774, 0x52807334),
        (0x781490, 0x710CE83F, 0x710E603F),
        .. ExtendedDispatch(),
    ];

    // Only the no-handler branch changes. For Ice Ball use Rollout's six
    // callbacks at factory index 33 while retaining the original move ID.
    // The two short stubs fit in verified padding between move routines.
    private static readonly (int Offset, uint Original, uint Installed)[] IceBall =
    [
        (0x8708E0, 0x1400002F, 0x17FC42E5),
        (0x781474, 0x00000000, 0x7104B69F),
        (0x781478, 0x00000000, 0x5477A921),
        (0x78147C, 0x00000000, 0x17FFFFFB),
        (0x781468, 0x00000000, 0x5280043A),
        (0x78146C, 0x00000000, 0x1403BD1F),
    ];

    internal static (bool Expanded, bool IceBall) Read(byte[] bytes, ProjectGame game)
    {
        Validate(NsoFile.Inspect(bytes), game, out var expanded, out var iceBall);
        return (expanded, iceBall);
    }

    internal static bool HasInstalledHook(byte[] bytes)
    {
        var main = NsoFile.Inspect(bytes);
        if (SwShExecutableMergeSupport.GameForBuild(Convert.ToHexString(main.BuildId)) is not { } game) return false;
        Validate(main, game, out var expanded, out var iceBall);
        return expanded || iceBall;
    }

    internal static void CheckOverlap(uint address, int length)
    {
        foreach (var (offset, _, _) in Expansion.Concat(IceBall))
            Check(offset + 0x100L, sizeof(uint));
        Check(0x3C, sizeof(uint));
        Check(0x1901000L + Relocation + 16 + 0x100, sizeof(ulong));

        void Check(long start, int size)
        {
            if (address < start + size && address + (long)length > start)
                throw new InvalidDataException("An executable patch overlaps move restoration.");
        }
    }

    internal static byte[] Install(byte[] source, ProjectGame game, bool expanded, bool iceBall) =>
        Configure(source, game, expanded, iceBall, preserveInstalled: true);

    internal static byte[] Configure(byte[] source, ProjectGame game, bool expanded, bool iceBall, bool preserveInstalled = false)
    {
        var main = NsoFile.Parse(source);
        Validate(main, game, out var wasExpanded, out var hadIceBall);
        if (preserveInstalled)
        {
            expanded |= wasExpanded;
            iceBall |= hadIceBall;
        }
        if (expanded == wasExpanded && iceBall == hadIceBall)
            return source;

        var text = main.Text.DecompressedData.ToArray();
        var ro = main.Ro.DecompressedData.ToArray();
        foreach (var (offset, original, installed) in Expansion)
            BinaryPrimitives.WriteUInt32LittleEndian(text.AsSpan(offset), expanded ? installed : original);
        foreach (var (offset, original, installed) in IceBall)
            BinaryPrimitives.WriteUInt32LittleEndian(text.AsSpan(offset), iceBall ? installed : original);
        BinaryPrimitives.WriteUInt64LittleEndian(ro.AsSpan(Relocation + 16), expanded ? ExpandedAddress : OriginalAddress);

        var output = main.Write(text, ro);
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(0x3C), expanded ? ExpandedBss : OriginalBss);
        Validate(NsoFile.Inspect(output), game, out var nowExpanded, out var hasIceBall);
        if (nowExpanded != expanded || hasIceBall != iceBall)
            throw new InvalidDataException("Move table output verification failed.");
        return output;
    }

    internal static IEnumerable<SwShExeFsReservedRegion> Reservations()
    {
        const string owner = "Restore Missing Moves";
        const string path = SwShExeFsReservedRegionLedger.ExeFsMainPath;
        foreach (var (start, _, _) in Expansion.Concat(IceBall))
            yield return new(owner, $"restore-moves-{start:X}", path, "main.text", start,
                sizeof(uint), "Move table and battle routines", "do-not-overwrite");
        yield return new(owner, "restore-moves-relocation", path, "main.ro", Relocation + 16,
            sizeof(ulong), "Move table relocation", "do-not-overwrite");
    }

    // For layout comparison only. Leave all other fields, raw output and
    // semantic equality checks intact, including the expanded BSS length.
    internal static byte[] ComparisonHeader(NsoFile main)
    {
        if (!HasVerifiedExpansion(main))
            return main.RawHeader;
        var header = main.RawHeader.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x3C), OriginalBss);
        return header;
    }

    internal static bool HasVerifiedExpansion(NsoFile main)
    {
        if (BssSize(main) != ExpandedBss ||
            SwShExecutableMergeSupport.GameForBuild(Convert.ToHexString(main.BuildId)) is not { } game)
            return false;

        Validate(main, game, out var expanded, out _);
        return expanded;
    }

    private static uint BssSize(NsoFile main) =>
        BinaryPrimitives.ReadUInt32LittleEndian(main.RawHeader.AsSpan(0x3C));

    private static void Validate(NsoFile main, ProjectGame game, out bool expanded, out bool iceBall)
    {
        var text = main.Text.DecompressedData;
        var ro = main.Ro.DecompressedData;
        var data = main.Data.DecompressedData;
        if (game is not (ProjectGame.Sword or ProjectGame.Shield) ||
            SwShExecutableMergeSupport.GameForBuild(Convert.ToHexString(main.BuildId)) != game ||
            main.Text.Header.MemoryOffset != 0 || main.Ro.Header.MemoryOffset != 0x1901000 ||
            main.Data.Header.MemoryOffset != 0x24DB000 || text.Length < 0xA7E5DC ||
            ro.Length < Relocation + 24 || data.Length != 0x15AF38)
            throw new InvalidDataException("Move restoration requires the selected game's 1.3.2 executable.");

        foreach (var (segment, flag) in new[] { (main.Text, NsoFlags.CheckHashText), (main.Ro, NsoFlags.CheckHashRo), (main.Data, NsoFlags.CheckHashData) })
            if (main.Flags.HasFlag(flag) && !NsoFile.ComputeHash(segment.DecompressedData).SequenceEqual(segment.Hash))
                throw new InvalidDataException("The executable segment checksum is invalid.");

        expanded = BssSize(main) == ExpandedBss;
        if ((!expanded && BssSize(main) != OriginalBss) ||
            BinaryPrimitives.ReadUInt64LittleEndian(ro.AsSpan(Relocation)) != 0x26173F8 ||
            BinaryPrimitives.ReadUInt64LittleEndian(ro.AsSpan(Relocation + 8)) != 0x403 ||
            BinaryPrimitives.ReadUInt64LittleEndian(ro.AsSpan(Relocation + 16)) != (expanded ? ExpandedAddress : OriginalAddress))
            throw new InvalidDataException("Conflicting move table storage or relocation.");

        iceBall = BinaryPrimitives.ReadUInt32LittleEndian(text.AsSpan(IceBall[0].Offset)) == IceBall[0].Installed;
        var loader = text.AsSpan(0x7810A0, 0x400).ToArray();
        var handlers = text.AsSpan(0x8709C0, 0x887400 - 0x8709C0).ToArray();
        var dispatcher = text.AsSpan(0x870880, 0x140).ToArray();
        foreach (var (offset, original, installed) in Expansion)
            CheckWord(offset, original, expanded ? installed : original);
        foreach (var (offset, original, installed) in IceBall)
            CheckWord(offset, original, iceBall ? installed : original);

        foreach (var (offset, _, _) in Expansion)
            if (offset % 16 == 4 && BattleCode.Blocks.Contains(offset) &&
                BinaryPrimitives.ReadUInt32LittleEndian(text.AsSpan(offset - 4)) != 0xD65F03C0)
                throw new InvalidDataException("Move battle routine padding is no longer safe.");

        // Normalize only exact installed instructions in the small hash inputs.
        CheckHash(loader, game == ProjectGame.Sword
            ? "A2770B212219BAA76073ACEB324DFD2EFF754E63980B864FEB94BF40AA595D3A"
            : "24AA5C27B897D7C1FE39AF909F282DB13BF3AF84B1D2A1E7C2852AA2D175F5B2");
        CheckHash(dispatcher, "4B00BA3652F118CAA6C6523AB416CE7810264BD005301D03A276FF295BAFFD5A");
        CheckHash(handlers, game == ProjectGame.Sword
            ? "92268AFBD8A3B705A36F1DA81B71A39FE678F9402A361744E5A5DD4D8075D70D"
            : "8B916895D748A40A0184DBC4286CCF0CA6A025E5F0239C157B4E5D469006F818");
        CheckHash(data.AsSpan(0x2520258 - 0x24DB000, 336 * 16), "21BBA9A8426584F3DE215966472322302B9AEAAA3CB23205596A853FE9F757BC");

        void CheckWord(int offset, uint original, uint expected)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(text.AsSpan(offset)) != expected)
                throw new InvalidDataException($"Conflicting move table instruction at 0x{offset:X}.");
            if (offset >= 0x870880 && offset < 0x870880 + dispatcher.Length)
                BinaryPrimitives.WriteUInt32LittleEndian(dispatcher.AsSpan(offset - 0x870880), original);
            else if (offset >= 0x8709C0 && offset < 0x887400)
                BinaryPrimitives.WriteUInt32LittleEndian(handlers.AsSpan(offset - 0x8709C0), original);
            else if (offset >= 0x7810A0 && offset < 0x7810A0 + loader.Length)
                BinaryPrimitives.WriteUInt32LittleEndian(loader.AsSpan(offset - 0x7810A0), original);
        }
    }

    private static void CheckHash(ReadOnlySpan<byte> bytes, string expected)
    {
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException("Conflicting move loader or battle handler data.");
    }
}
