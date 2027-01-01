// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using KM.Core.Projects;
using KM.Formats.Executable;
using KM.SwSh.ExeFs;

namespace KM.SwSh.PokemonFollowers;

internal static class SwShPokemonFollowersMainPatcher
{
    internal const string Owner = "PokemonFollowers";
    internal const string RelativePath = "exefs/main";
    private static int Delta(ProjectGame game) => game == ProjectGame.Sword ? 0 : 0x30;

    private static (int Offset, uint[] Words)[] Patches(ProjectGame game)
    {
        // Shield moves the field routines by 0x30 and the four HID imports by 0x90.
        var sdk = game == ProjectGame.Sword ? 0u : (0x90u - 0x30u) / 4;
        // Slot one retains the game's egg, HP and identity checks. Use the space
        // freed by the five fallback slots for the controller query and species map.
        uint[] body =
        [
            0x14000004,       // b extended
            0xD503201F,       // nop
            0xAA1F03F4,       // failed: mov x20,xzr
            0x14000069,       // b 0xea4514
            0x710E0C1F,       // extended: cmp w0,#899
            0x54000CEB,       // b.lt 0xea4514
            0x7110001F,       // cmp w0, #1024
            0x54FFFF62,       // b.hs failed
            0x510E0008,       // sub w8,w0,#896
            0x10000669,       // adr x9,bitmap
            0x53037D0A,       // lsr w10,w8,#3
            0x386A692A,       // ldrb w10,[x9,x10]
            0x12000908,       // and w8,w8,#7
            0x1AC8254A,       // lsr w10,w10,w8
            0x37000BCA,       // tbnz w10,#0,0xea4514
            0x17FFFFF3,       // b failed
            0x7112D01F,       // pad: cmp w0,#0x4b4
            0x54000060,       // b.eq input
            0xA9BD57F6,       // stp x22,x21,[sp,#-48]!
            0x17FFF655,       // b 0xea1d04
            0xA9BA7BFD,       // input: stp x29,x30,[sp,#-96]!
            0x910003FD,       // mov x29,sp
            0xB90013FF,       // str wzr,[sp,#16]
            0x910043E0,       // add x0,sp,#16
            0x94296A07 + sdk, // bl 0x18febe0
            0x37000160,       // tbnz w0,#0,full
            0x371001C0,       // tbnz w0,#2,dual
            0x52800408,       // mov w8,#32
            0xB90013E8,       // str w8,[sp,#16]
            0x910043E0,       // add x0,sp,#16
            0x94296A01 + sdk, // bl 0x18febe0
            0x36080240,       // tbz w0,#1,none
            0x910083E0,       // add x0,sp,#32
            0x910043E1,       // add x1,sp,#16
            0x94296D59 + sdk, // bl 0x18ff950
            0x14000008,       // b sample
            0x910083E0,       // full: add x0,sp,#32
            0x910043E1,       // add x1,sp,#16
            0x94296D49 + sdk, // bl 0x18ff920
            0x14000004,       // b sample
            0x910083E0,       // dual: add x0,sp,#32
            0x910043E1,       // add x1,sp,#16
            0x94296D49 + sdk, // bl 0x18ff930
            0xB9402BE8,       // sample: ldr w8,[sp,#40]
            0x52841009,       // mov w9,#0x2080
            0x0A090108,       // and w8,w8,w9
            0x6B09011F,       // cmp w8,w9
            0x1A9F17E0,       // cset w0,eq
            0x14000002,       // b finish
            0x2A1F03E0,       // none: mov w0,wzr
            // Keep the toggle and previous button state across field loads.
            // One byte of mapped padding past MOD0 BSS at 0x2984FE0, separate
            // from Weatherman at 0x2984FF0 and the move table at 0x2985000.
            0x9000D709,       // finish: adrp x9,0x2984000
            0x397F812A,       // ldrb w10,[x9,#0xfe0]
            0x0A6A0408,       // bic w8,w0,w10,lsr #1
            0x4A080148,       // eor w8,w10,w8
            0x12000108,       // and w8,w8,#1
            0x2A00050A,       // orr w10,w8,w0,lsl #1
            0x393F812A,       // strb w10,[x9,#0xfe0]
            0x2A0803E0,       // mov w0,w8
            0xA8C67BFD,       // ldp x29,x30,[sp],#96
            0xD65F03C0,       // ret
        ];
        // The bitmap covers logical IDs 896..1023. Never use personal table row IDs.
        uint[] extended = new uint[4];
        foreach (var id in Restoration.SwShRestorationSpecies.BaseSpecies.Where(id => id > 898))
        {
            if (id >= 1024) throw new InvalidDataException("Follower species map needs updating.");
            extended[(id - 896) / 32] |= 1u << (id % 32);
        }
        return [(0xEA1D00, [0x140009A9]), (0xEA4364, [.. body, .. extended])];
    }

    internal static (NsoFile Main, bool Enabled) Read(byte[] bytes, ProjectGame? game)
    {
        var main = NsoFile.Parse(bytes);
        var build = game == ProjectGame.Sword ? "A3B75BCD3311385AEED67FBEEB79CBB7BF02F471000000000000000000000000"
            : game == ProjectGame.Shield ? "A16802625E7826BF83B6F9708E475B912A9AB7DF000000000000000000000000" : "";
        if (build.Length == 0 || Convert.ToHexString(main.BuildId) != build || main.Text.Header.MemoryOffset != 0
            || main.Ro.Header.MemoryOffset != 0x1901000 || main.Data.Header.MemoryOffset != 0x24DB000)
            throw new InvalidDataException("Pokemon Followers requires the selected game's supported 1.3.2 executable.");
        foreach (var (segment, flag) in new[] { (main.Text, NsoFlags.CheckHashText), (main.Ro, NsoFlags.CheckHashRo), (main.Data, NsoFlags.CheckHashData) })
            if (main.Flags.HasFlag(flag) && !NsoFile.ComputeHash(segment.DecompressedData).SequenceEqual(segment.Hash))
                throw new InvalidDataException("The executable segment checksum is invalid.");
        var text = main.Text.DecompressedData;
        var offset = Delta(game!.Value);
        if (text.Length < 0xEA4534 + offset) throw new InvalidDataException("Incomplete follower routines.");
        byte[] routines = [.. text.AsSpan(0xEA1D00 + offset, 0x8C), .. text.AsSpan(0xEA42C0 + offset, 0x274)];
        var hash = Convert.ToHexString(SHA256.HashData(routines));
        var vanilla = game == ProjectGame.Sword
            ? "484C141C7BAF608A0F3518A1FC0E06D5AAA382C32421D7DA785EFA9799460DC1"
            : "16281328DCE448BDD944D1FCAE796C297F87579C7A0634714959129D0C5F5A21";
        if (hash == vanilla) return (main, false);
        var installed = game == ProjectGame.Sword
            ? "1D592BEF5E999045D0E768DF94AB121489916204FCBDB0F64CBA037F7DDDDE24"
            : "D1DF5483637D05EE39DBDF6D59BE548D93053CD1008EDBFCBABFEC34EAC70096";
        if (hash != installed) throw new InvalidDataException("Conflicting follower or input routines.");
        return (main, true);
    }

    internal static byte[] Apply(byte[] vanilla, byte[] source, ProjectGame? game, bool enabled)
    {
        var baseline = Read(vanilla, game);
        var current = Read(source, game);
        if (baseline.Enabled) throw new InvalidDataException("Pokemon Followers requires the original Base follower routines.");
        SwShExeFsMainComparison.EnsureCompatibleBaseLayout(baseline.Main, current.Main, Owner);
        if (current.Enabled == enabled) return source;
        var text = current.Main.Text.DecompressedData.ToArray();
        foreach (var (start, words) in Patches(game!.Value))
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
        var output = current.Main.Write(textDecompressedData: text);
        var verified = Read(output, game);
        if (verified.Enabled != enabled)
            throw new InvalidDataException("Pokemon Followers output verification failed.");
        return !enabled && SwShExeFsMainComparison.IsSemanticallyEquivalentToBase(output, vanilla) ? vanilla : output;
    }

    internal static void CheckOverlap(ProjectGame game, uint address, int length)
    {
        foreach (var (start, words) in Patches(game))
        {
            var at = start + Delta(game) + 0x100L;
            if (address < at + words.Length * sizeof(uint) && address + (long)length > at)
                throw new InvalidDataException("An executable patch conflicts with the follower routines.");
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
            foreach (var (start, words) in Patches(game))
                yield return new(Owner, $"pokemon-followers-{edition}-{start:X}", RelativePath, "main.text",
                    start + Delta(game), words.Length * sizeof(uint), "Party leader and field controls", "do-not-overwrite");
        }
    }
}
