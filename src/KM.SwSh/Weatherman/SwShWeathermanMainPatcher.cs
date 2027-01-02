// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using KM.Core.Projects;
using KM.Formats.Executable;
using KM.SwSh.ExeFs;
using KM.SwSh.MoveRestoration;

namespace KM.SwSh.Weatherman;

internal static class SwShWeathermanMainPatcher
{
    internal const string Owner = "Weatherman";
    internal const string RelativePath = "exefs/main";
    internal const int DefaultMinutes = 60;
    internal const int MaximumMinutes = 24 * 60;
    private const long TicksPerMinute = 19_200_000L * 60;
    private const int TimerOffset = 0xDCEB20 + 14 * sizeof(uint);
    private const int LegacyTimerOffset = 0xDCEB20 + 28 * sizeof(uint);
    private const uint ImmediateMask = 0xFFFFu << 5;
    private static int Delta(ProjectGame game) => game == ProjectGame.Sword ? 0 : 0x30;

    // The second weather update is identical to the first except for its final call.
    // Reuse the first body, carrying the selector in an unused stack slot. Both entry
    // points keep their own call target. All branch distances match across editions.
    private static readonly (int Offset, uint[] Words)[] Patches =
    [
        // First weather update
        (0xDCE6F0, [0x1400010E]),
        // Dispatch original weather call
        (0xDCE7A4, [0x940527A5]),
        // Second weather update
        (0xDCEB20, [
            0x52800028, // mov w8,#1
            0x14000002, // b common
            0x52800008, // mov w8,#0
            0xD10183FF, // common: sub sp,sp,#0x60
            0xF9001BE8, // str x8,[sp,#0x30]
            0x17FFFEF0, // b 0xdce6f4

            // Only reserved request IDs 0..8 and the probe (9) bypass normal lookup.
            0xD2AAE9A9, // mov x9,#0x574d0000
            0xCB09010A, // sub x10,x8,x9
            0xF100255F, // cmp x10,#9
            0x54000180, // b.eq ready
            0x54000063, // b.lo apply
            0xD284C8A9, // mov x9,#0x2645
            0x141BBFB0, // b 0x14bea10

            // Pack the deadline and weather ID in one aligned word. Only the three
            // x12 immediates at TimerOffset vary from the original one-hour patch.
            // Use the last padding page after MOD0 BSS, inside the mapped data extent.
            0xD53BE02B, // apply: mrs x11,cntpct_el0
            0xD290000C, // movz x12,#0x8000
            0xF2A2FBEC, // movk x12,#0x17df,lsl #16
            0xF2C0020C, // movk x12,#0x10,lsl #32
            0x8B0C016B, // add x11,x11,x12
            0xAA0B114A, // orr x10,x10,x11,lsl #4
            0xD000DDA9, // adrp x9,0x2984000
            0xF907F92A, // str x10,[x9,#0xff0]
            0x528447A0, // ready: mov w0,#8765
            0xA8C17BFD, // ldp x29,x30,[sp],#16
            0xD65F03C0, // ret

            // ListMenuStart holds the menu at caller sp+8. Its reset routine
            // uses a 0x40-byte frame. Only our first row ID enables native Back.
            0xF94027E8, // ldr x8,[sp,#0x48]
            0xB941A508, // ldr w8,[x8,#0x1a4]
            0x52AAE9A1, // mov w1,#0x574d0000
            0x6B01011F, // cmp w8,w1
            0x1A9F17E1, // cset w1,eq
            0x140374A7, // b 0xeabe30

            // Both callers have already obtained the ordinary forecast in w0.
            // Leave it and the zone pointer in x1 intact for the stock restrictions
            // at DCE7E0 unless a paid timer and an outdoor mainland zone both match.
            0xD000DDA9, // adrp x9,0x2984000
            0xF947F92A, // ldr x10,[x9,#0xff0]
            0xD53BE02B, // mrs x11,cntpct_el0
            0xEB4A117F, // cmp x11,x10,lsr #4
            0x54FFE1C2, // b.hs 0xdce7e0
            0x5800022B, // ldr x11,prefix
            0xD280366C, // mov x12,#0x1b3
            0xF2C0200C, // movk x12,#0x100,lsl #32
            0xF940002D, // ldr x13,[x1]
            0x100001EE, // adr x14,suffix
            0x384015CF, // next: ldrb w15,[x14],#1
            0x34FFE0EF, // cbz w15,0xdce7e0
            0xCA4F1170, // eor x16,x11,x15,lsr #4
            0x9B0C7E10, // mul x16,x16,x12
            0x12000DEF, // and w15,w15,#15
            0xD27C0610, // eor x16,x16,#0x30
            0xCA0F0210, // eor x16,x16,x15
            0x9B0C7E10, // mul x16,x16,x12
            0xEB0D021F, // cmp x16,x13
            0x54FFFEE1, // b.ne next
            0x12000D40, // and w0,w10,#15
            0xD65F03C0, // ret

            // Compute FNV-1a for z_wr01 plus two ASCII digits. Each byte stores
            // the tens and units in separate nibbles. Fold the first digit's 0x30
            // into the prefix hash. The zero terminator falls back to the game.
            0x95A35828, 0xF26F08AB, // FNV-1a64("z_wr01") ^ 0x30
            0x04030201, 0x08070605, 0x22211009, 0x34333231, 0x00003635, // 01..10, 21..22, 31..36
        ]),
        // List reset normally passes false to the native Back handler.
        (0xEABE2C, [0x17FC8B55]),
        // Restore the shared zone lookup when upgrading the previous hook.
        (0xF18610, [0x39401113]),
        // Dispatch in the padding before the first routine. Fall through to
        // F18640 for the first update or branch to F18670 for the second.
        (0xF18638, [0xB94033E8, 0x350001A8]),
        // GetNowWeather script native
        (0x14BEA0C, [0x17E4404B]),
        // Bypass forecast restrictions only for a valid paid result
        (0xDCE7AC, [0x940000FB]),
    ];

    private static void WriteDuration(Span<byte> timer, int minutes)
    {
        if (minutes is < 1 or > MaximumMinutes)
            throw new InvalidDataException("Invalid Weatherman duration.");
        var ticks = minutes * TicksPerMinute;
        for (var i = 0; i < 3; i++)
        {
            var instruction = timer[(i * sizeof(uint))..];
            var opcode = BinaryPrimitives.ReadUInt32LittleEndian(instruction) & ~ImmediateMask;
            var part = (uint)((ticks >> (16 * i)) & 0xFFFF);
            BinaryPrimitives.WriteUInt32LittleEndian(instruction, opcode | (part << 5));
        }
    }

    internal static (NsoFile Main, bool Enabled, int DurationMinutes, bool NeedsUpdate) Read(byte[] bytes, ProjectGame? game)
    {
        var main = NsoFile.Parse(bytes);
        var build = game == ProjectGame.Sword ? "A3B75BCD3311385AEED67FBEEB79CBB7BF02F471000000000000000000000000"
            : game == ProjectGame.Shield ? "A16802625E7826BF83B6F9708E475B912A9AB7DF000000000000000000000000" : "";
        if (build.Length == 0 || Convert.ToHexString(main.BuildId) != build || main.Text.Header.MemoryOffset != 0
            || main.Ro.Header.MemoryOffset != 0x1901000 || main.Data.Header.MemoryOffset != 0x24DB000)
            throw new InvalidDataException("Weatherman requires the selected game's supported 1.3.2 executable.");
        foreach (var (segment, flag) in new[] { (main.Text, NsoFlags.CheckHashText), (main.Ro, NsoFlags.CheckHashRo), (main.Data, NsoFlags.CheckHashData) })
            if (main.Flags.HasFlag(flag) && !NsoFile.ComputeHash(segment.DecompressedData).SequenceEqual(segment.Hash))
                throw new InvalidDataException("The executable segment checksum is invalid.");
        var text = main.Text.DecompressedData;
        var offset = Delta(game!.Value);
        if (text.Length < 0x14CEEB0 + offset || main.Data.DecompressedData.Length != 0x15AF38
            || (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x3C)) != 0x34F0C8
                && !SwShMoveTablePatcher.HasVerifiedExpansion(main)))
            throw new InvalidDataException("Unsupported Weatherman memory layout.");

        // Validate the complete unmodified image first. For installed timers, only
        // normalize the three immediate fields in the hash input, never the opcodes.
        byte[] routines = [
            .. text.AsSpan(0xDCE6F0 + offset, 0x520),
            .. text.AsSpan(0xF18430 + offset, 0x260),
            .. text.AsSpan(0x14BEA00 + offset, 0x40),
            .. text.AsSpan(0xEABDB0 + offset, 0x94),
            .. text.AsSpan(0x14CEDC0 + offset, 0xF0)];
        var vanilla = game == ProjectGame.Sword
            ? "19015E1197A28221C118FD8F7415628FFF94FED02A1CB3A9B929DF5CCA6B655A"
            : "39E2BA9596181BA7DC474DB6A1F74D4E03522B3983F999451A65AD529991847E";
        if (Convert.ToHexString(SHA256.HashData(routines)) == vanilla) return (main, false, DefaultMinutes, false);

        // This instruction selects the timer layout only. The full normalized
        // routine hash still has to match the exact installation for this game.
        var legacy = BinaryPrimitives.ReadUInt32LittleEndian(text.AsSpan(0xF18610 + offset)) == 0x17FAD94E;
        var timer = routines.AsSpan((legacy ? LegacyTimerOffset : TimerOffset) - 0xDCE6F0, 3 * sizeof(uint));
        long ticks = 0;
        for (var i = 0; i < 3; i++)
        {
            var word = BinaryPrimitives.ReadUInt32LittleEndian(timer[(i * sizeof(uint))..]);
            ticks |= (long)((word & ImmediateMask) >> 5) << (16 * i);
        }
        if (ticks % TicksPerMinute != 0 || ticks is < TicksPerMinute or > MaximumMinutes * TicksPerMinute)
            throw new InvalidDataException("The weather timer contains conflicting changes.");
        WriteDuration(timer, DefaultMinutes);
        var legacyHash = game == ProjectGame.Sword
            ? "ECD8F5984133457A06A655D3F2AEC51D831AED1B447A109C3BC656F7012C26B6"
            : "106A4FD5301FE676D2EAA2ADFA34530AF8A93812C2E25BE69A5E5F3444B0393D";
        var installed = legacy ? legacyHash : game == ProjectGame.Sword
            ? "8E0334F79B1F5DF268687EF8B74D5D8646AC4CA3A5E9D8B1E24CC6CB22BB2904"
            : "7175A1EAA9BD2E6EB9F3FAAB762D1909E5C7E10A9312EBC1C2CD978B46943E20";
        if (Convert.ToHexString(SHA256.HashData(routines)) != installed)
            throw new InvalidDataException("The weather or menu routines contain conflicting changes.");
        return (main, true, (int)(ticks / TicksPerMinute), legacy);
    }

    internal static byte[] Apply(byte[] vanilla, byte[] source, ProjectGame? game, bool enabled, int durationMinutes = DefaultMinutes, bool upgrade = true)
    {
        var baseline = Read(vanilla, game);
        var current = Read(source, game);
        if (baseline.Enabled) throw new InvalidDataException("Weatherman requires the original Base weather routines.");
        SwShExeFsMainComparison.EnsureCompatibleBaseLayout(baseline.Main, current.Main, Owner);
        if (current.Enabled == enabled && (!enabled || current.DurationMinutes == durationMinutes && (!current.NeedsUpdate || !upgrade))) return source;
        var text = current.Main.Text.DecompressedData.ToArray();
        foreach (var (start, words) in Patches)
        {
            var at = start + Delta(game!.Value);
            if (enabled)
            {
                foreach (var word in words)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(text.AsSpan(at), word);
                    at += sizeof(uint);
                }
            }
            else
            {
                baseline.Main.Text.DecompressedData.AsSpan(at, words.Length * sizeof(uint)).CopyTo(text.AsSpan(at));
            }
        }
        if (enabled) WriteDuration(text.AsSpan(TimerOffset + Delta(game!.Value), 3 * sizeof(uint)), durationMinutes);
        var output = current.Main.Write(textDecompressedData: text);
        var verified = Read(output, game);
        if (verified.Enabled != enabled || verified.NeedsUpdate || (enabled && verified.DurationMinutes != durationMinutes))
            throw new InvalidDataException("Weatherman output verification failed.");
        return !enabled && SwShExeFsMainComparison.IsSemanticallyEquivalentToBase(output, vanilla) ? vanilla : output;
    }

    internal static void CheckOverlap(ProjectGame game, uint address, int length)
    {
        foreach (var (start, words) in Patches)
        {
            var at = start + Delta(game) + 0x100L;
            if (address < at + words.Length * sizeof(uint) && address + (long)length > at)
                throw new InvalidDataException("An executable patch conflicts with the weather routines.");
        }
    }

    internal static bool HasInstalledHook(byte[] bytes)
    {
        try { return Read(bytes, SwShExecutableMergeSupport.GameForBuild(Convert.ToHexString(NsoFile.Inspect(bytes).BuildId))).Enabled; }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or OverflowException) { return false; }
    }

    internal static IEnumerable<SwShExeFsReservedRegion> Reservations()
    {
        foreach (var game in new[] { ProjectGame.Sword, ProjectGame.Shield })
        {
            var edition = game == ProjectGame.Sword ? "sword" : "shield";
            foreach (var (start, words) in Patches)
                yield return new(Owner, $"weatherman-{edition}-{start:X}", RelativePath, "main.text",
                    start + Delta(game), words.Length * sizeof(uint), "Weatherman weather routines", "do-not-overwrite");
        }
    }
}
