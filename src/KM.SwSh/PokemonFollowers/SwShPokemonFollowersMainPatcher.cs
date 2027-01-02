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
            0x17FBEF9E,       // original dispatch: b #0xda01e0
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
            0x7112D01F,       // cmp w0, #0x4b4
            0x54000060,       // b.eq #0xea43b4
            0xA9BD57F6,       // stp x22, x21, [sp, #-0x30]!
            0x17FFF655,       // b #0xea1d04
            0xA9BA7BFD,       // stp x29, x30, [sp, #-0x60]!
            0xB90013FF,       // str wzr, [sp, #0x10]
            0x910043E0,       // add x0, sp, #0x10
            0x94296A08 + sdk, // bl #0x18febe0
            0x2A0003E8,       // mov w8, w0
            0x910083E0,       // add x0, sp, #0x20
            0x910043E1,       // add x1, sp, #0x10
            0x37000168,       // tbnz w8, #0, #0xea43fc
            0x37100188,       // tbnz w8, #2, #0xea4404
            0x52800408,       // mov w8, #0x20
            0xB90013E8,       // str w8, [sp, #0x10]
            0x910043E0,       // add x0, sp, #0x10
            0x942969FF + sdk, // bl #0x18febe0
            0x360801C0,       // tbz w0, #1, #0xea4420
            0x910083E0,       // add x0, sp, #0x20
            0x910043E1,       // add x1, sp, #0x10
            0x94296D57 + sdk, // bl #0x18ff950
            0x14000004,       // b #0xea4408
            0x94296D49 + sdk, // bl #0x18ff920
            0x14000002,       // b #0xea4408
            0x94296D4B + sdk, // bl #0x18ff930
            0xB9402BE8,       // ldr w8, [sp, #0x28]
            0x52841009,       // mov w9, #0x2080
            0x0A090108,       // and w8, w8, w9
            0x6B09011F,       // cmp w8, w9
            0x1A9F17E0,       // cset w0, eq
            0x14000002,       // b #0xea4424
            0x2A1F03E0,       // mov w0, wzr
            0x9000D709,       // adrp x9, #0x2984000
            0x397F812A,       // ldrb w10, [x9, #0xfe0]
            0x0A6A0408,       // bic w8, w0, w10, lsr #1
            0x350000C8,       // cbnz w8, #0xea4448
            0x331F000A,       // bfi w10, w0, #1, #1
            0x393F812A,       // strb w10, [x9, #0xfe0]
            0x12000140,       // and w0, w10, #1
            0xA8C67BFD,       // ldp x29, x30, [sp], #0x60
            0xD65F03C0,       // ret
            0x5200014A,       // eor w10, w10, #1
            0x321E014A,       // orr w10, w10, #4
            0x14000005,       // b #0xea4464
        ];
        // The bitmap covers logical IDs 896..1023. Never use personal table row IDs.
        uint[] extended = new uint[4];
        foreach (var id in Restoration.SwShRestorationSpecies.BaseSpecies.Where(id => id > 898))
        {
            if (id >= 1024) throw new InvalidDataException("Follower species map needs updating.");
            extended[(id - 896) / 32] |= 1u << (id % 32);
        }
        // Bit 2 queues one manual action. Bit 0 selects send (7) or recall (8).
        // Extend IsPlayerRideBicycleType for play, cancel and peek. Ordinary
        // bicycle queries continue through the original dispatch path.
        // Adjacent to the session byte in the reserved BSS padding, store
        // the request time and refresh it when the motion actually starts.
        // Mask left-stick input only, for at most 0.874 s (19.2 MHz).
        // Even an interrupted Lua update cannot leave walking disabled.
        uint[] toss =
        [
            0xD53BE028,       // mrs x8, cntpct_el0
            0xF907F528,       // str x8, [x9, #0xfe8]
            0x17FFFFF2,       // b #0xea4434
            0x5112D42B,       // sub w11, w1, #0x4b5
            0x7100097F,       // cmp w11, #2
            0x54FFF788,       // b.hi #0xea4368
            0x9000D709,       // adrp x9, #0x2984000
            0x397F812A,       // ldrb w10, [x9, #0xfe0]
            0x361005CA,       // tbz w10, #2, #0xea453c
            0x540002E0,       // b.eq #0xea44e4
            0x1200054A,       // and w10, w10, #3
            0x0A2B014A,       // bic w10, w10, w11
            0x393F812A,       // strb w10, [x9, #0xfe0]
            0x3500052B,       // cbnz w11, #0xea453c
            0xD53BE028,       // mrs x8, cntpct_el0
            0xF907F528,       // str x8, [x9, #0xfe8]
            0x7200015F,       // tst w10, #1
            0x528000E2,       // mov w2, #7
            0x1A821442,       // cinc w2, w2, eq
            0xA9BF7BE0,       // stp x0, x30, [sp, #-0x10]!
            0xF9400008,       // ldr x8, [x0]
            0x9000BBE1,       // adrp x1, #0x2620000
            0xF940C908,       // ldr x8, [x8, #0x190]
            0xF9400C21,       // ldr x1, [x1, #0x18]
            0xD63F0100,       // blr x8
            0xF94003E0,       // ldr x0, [sp]
            0xF9400008,       // ldr x8, [x0]
            0x9000BBE1,       // adrp x1, #0x2620000
            0xF940D908,       // ldr x8, [x8, #0x1b0]
            0xF9400421,       // ldr x1, [x1, #8]
            0xD63F0100,       // blr x8
            0xA8C17BFF,       // ldp xzr, x30, [sp], #0x10
            0x14000014,       // b #0xea4534
            // During the throw or recall, ignore left-stick motion and the whistle click only.
            0x9000D708,       // adrp x8, #0x2984000
            0xF947F508,       // ldr x8, [x8, #0xfe8]
            0xD53BE029,       // mrs x9, cntpct_el0
            0xCB080129,       // sub x9, x9, x8
            0xF17FFD3F,       // cmp x9, #0xfff, lsl #12
            0x54000082,       // b.hs #0xea450c
            0xF9400BE8,       // ldr x8, [sp, #0x10]
            0x927BF908,       // and x8, x8, #0xffffffffffffffef
            0xA9017FE8,       // stp x8, xzr, [sp, #0x10]
            0x2D430FE2,       // ldp s2, s3, [sp, #0x18]
            0xD65F03C0,       // ret
        ];
        // Register the release emitter only on follower actors (type 3).
        // Iterating the four original terrain keys for type 0 frees room
        // for the lookup, height and size adjustments inside this routine.
        // The field uses centimeters. Shield shifts the field routines but not the two effect helpers.
        return
        [
            (0xD5E010, [
                0x9400001E, // bl #0xd5e088
            ]),
            (0xD5E038, [
                0x35000568, // cbnz w8, #0xd5e0e4
                0x10000174, // adr x20, #0xd5e068
                0xAA1403E1, // mov x1, x20
                0xAA1303E0, // mov x0, x19
                0x12800002, // mov w2, #-1
                0x97FD89DD, // bl #0xcc07c0
                0x91002294, // add x20, x20, #8
                0x100001A8, // adr x8, #0xd5e088
                0xEB08029F, // cmp x20, x8
                0x54FFFF21, // b.ne #0xd5e040
                0x1400001D, // b #0xd5e0d4
                0x3FCCCCCD, // original upper limit for non-follower effects
                0xCBED6382, // effect key
                0x402411F7, // effect key
                0x7F595F4F, // effect key
                0xE0FCBCAF, // effect key
                0xF5E350DC, // effect key
                0x821EF5E2, // effect key
                0xD544DAF9, // effect key
                0x5946A818, // effect key
                0xB94A9008, // ldr w8, [x0, #0xa90]
                0x71000D1F, // cmp w8, #3
                0x54000040, // b.eq #0xd5e098
                0x14000C97, // b #0xd612f0
                0x58000040, // ldr x0, #0xd5e0a0
                0xD65F03C0, // ret
                0x064B58A2, // effect key
                0x5A3A7B2C, // effect key
                0x52A84908, // mov w8, #0x42480000
                0x1E270100, // fmov s0, w8
                0x14000CE7, // b #0xd6144c
                // Only type 3 follower commands with a reserved negative radius queue a tint.
                // All normal collision radii still take the original path.
                0x7106211F, // cmp w8, #0x188
                0xB94A9008, // ldr w8, [x0, #0xa90]
                0x7A430900, // ccmp w8, #3, #0, eq
                0x54016E01, // b.ne #0xd60e80
                0x9280A321, // mov x1, #-0x51a
                0x17FD589E, // b #0xcb4340
                0x2A1F03E0, // cancel: mov w0, wzr
                0xD65F03C0, // ret
            ]),
            (0xD613F4, [
                0x97FFF325, // bl #0xd5e088
            ]),
            (0xD6143C, [
                0x54FE6360, // b.eq #0xd5e0a8
            ]),
            // Keep wild scales clamped to [1, 1.6]. The converted field flash uses 11.
            // The vector stores leave the original fourth component at +0x13C intact.
            (0xD61478, [
                0xAA0003F4, // mov x20, x0
                0xBD4C2A60, // ldr s0, [x19, #0xc28]
                0x1CFE5F21, // ldr s1, #0xd5e064
                0x1E215800, // fmin s0, s0, s1
                0x1E2E1001, // fmov s1, #1.00000000
                0x1E214800, // fmax s0, s0, s1
                0xB94A9268, // ldr w8, [x19, #0xa90]
                0x71000D1F, // cmp w8, #3
                0x1E24D001, // fmov s1, #11.00000000
                0x1E200C20, // fcsel s0, s1, s0, eq
                0x1E260013, // fmov w19, s0
                0x97E4CC77u - (uint)Delta(game) / 4, // bl #0x694680
                0xAA1403E0, // mov x0, x20
                0x97E4CCB5u - (uint)Delta(game) / 4, // bl #0x694780
                0xB40002C0, // cbz x0, #0xd61508
                0x4E040E60, // dup v0.4s, w19
                0x4E1C1FE0, // mov v0.s[3], wzr
                0x3DC03C01, // ldr q1, [x0, #0xf0]
                0x3D804800, // str q0, [x0, #0x120]
                0x6E20DC21, // fmul v1.4s, v1.4s, v0.4s
                0x3D805001, // str q1, [x0, #0x140]
                0xFD009800, // str d0, [x0, #0x130]
                0xB9013813, // str w19, [x0, #0x138]
                0x1400000D, // b #0xd61508
            ]),
            // Run on the model command queue, after the game validates the actor handle.
            // Skip unloaded models. Expand the packed channels to floats in the caller's
            // scratch space and tail call the game's tint function. Other commands pass through.
            (0xD614D8, [
                0xB114683F, // cmn x1, #0x51a
                0x54FE36A1, // b.ne #0xd5dbb0
                0xF9403C00, // ldr x0, [x0, #0x78]
                0xF9400800, // ldr x0, [x0, #0x10]
                0xB4AA1100, // cbz x0, #0xcb5708
                0x12006C42, // and w2, w2, #0xfffffff
                0x1E270040, // fmov s0, w2
                0x2F08A400, // ushll v0.8h, v0.8b, #0
                0x2F10A400, // ushll v0.4s, v0.4h, #0
                0x6F3EE400, // ucvtf v0.4s, v0.4s, #2
                0x3D8003E0, // str q0, [sp]
                0x14000005, // b #0xd61518
            ]),
            (0xD61518, [
                0x910003E1, // mov x1, sp
                0x140806A5, // b #0xf62fb0
            ]),
            (0xE50124, [
                0x1E260002, // fmov w2, s0
                0x53177C48, // lsr w8, w2, #0x17
                0x17FC37E2, // b #0xd5e0b4
            ]),
            (0xCB5704, [
                0x9402AF75, // bl #0xd614d8
            ]),
            (0xEA1D00, [0x140009A9]), (0xEA1D88, [0x140009BA]), (0xEA4364, [.. body, .. extended, .. toss]),
            // Action result paths in the padding after the stock routine.
            (0xEA4534, [
                0x52800020,       // mov w0, #1
                0xD65F03C0,       // ret
                0x17FAE6E4,       // b #0xd5e0cc
            ]),
            // Full controller, paired Joy-Con and handheld.
            (0xF1F9E8, [0x97FE12C0]),
            (0xF1FD48, [0x97FE11E8]),
            (0xF1FFCC, [0x97FE1147]),
        ];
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
        if (text.Length < 0xF1FFD0 + offset) throw new InvalidDataException("Incomplete follower routines.");
        byte[] routines = [.. text.AsSpan(0xEA1D00 + offset, 0x8C), .. text.AsSpan(0xEA42C0 + offset, 0x274)];
        var hash = Convert.ToHexString(SHA256.HashData(routines));
        var vanilla = game == ProjectGame.Sword
            ? "484C141C7BAF608A0F3518A1FC0E06D5AAA382C32421D7DA785EFA9799460DC1"
            : "16281328DCE448BDD944D1FCAE796C297F87579C7A0634714959129D0C5F5A21";

        var installed = game == ProjectGame.Sword
            ? "1D592BEF5E999045D0E768DF94AB121489916204FCBDB0F64CBA037F7DDDDE24"
            : "D1DF5483637D05EE39DBDF6D59BE548D93053CD1008EDBFCBABFEC34EAC70096";
        var withThrow = game == ProjectGame.Sword
            ? "F26152313DDC2146BAC14A10281049DED0A8D9BF8BB39D355487041CF42CA5EB"
            : "875E5F28BCB2BCBEAF68D1ECC167C37F431F3E63146FAFF33745F73AE6812C15";
        foreach (var (start, words) in Patches(game!.Value))
        {
            if (start < 0xEA4534) continue;
            var original = start == 0xEA4534 ? 0u : 0x2D430FE2u;
            for (var i = 0; i < words.Length; i++)
            {
                var expectedInput = hash == withThrow ? words[i] : original;
                if (BinaryPrimitives.ReadUInt32LittleEndian(text.AsSpan(start + offset + i * sizeof(uint))) != expectedInput)
                    throw new InvalidDataException("Conflicting follower movement controls.");
            }
        }
        byte[] effect =
        [
            .. text.AsSpan(0xD5E000 + offset, 0x100),
            .. text.AsSpan(0xD613E0 + offset, 0x140),
            .. text.AsSpan(0xE50124 + offset, 0xC),
            .. text.AsSpan(0xCB5704 + offset, 4),
        ];
        var expected = (game, hash == withThrow) switch
        {
            (ProjectGame.Sword, false) => "EA424E55193ED9AC7CEE79F63FB5D7C234ACA92A3B43FA23E537E6F91DC73964",
            (ProjectGame.Sword, true) => "180B681281E41451AE1A4843B6D43E9DFEC3A55EB42E5C7A1ECC18E4BED15AF2",
            (ProjectGame.Shield, false) => "ADC681C44B0DD118632F7F52ADCA9D5325BE465AC64830314CB483BA03581059",
            _ => "ABA6569974C6C983E3C69D05356C29823FC9CEC206C98821F561E4F615EB06B3",
        };
        if (Convert.ToHexString(SHA256.HashData(effect)) != expected)
            throw new InvalidDataException("Conflicting follower effect routines.");
        if (hash == vanilla) return (main, false);
        if (hash != installed && hash != withThrow) throw new InvalidDataException("Conflicting follower or input routines.");
        return (main, true);
    }

    internal static bool IsLegacy(NsoFile main, ProjectGame game) =>
        BinaryPrimitives.ReadUInt32LittleEndian(main.Text.DecompressedData.AsSpan(0xEA4440 + Delta(game))) == 0x2A00050A;

    internal static byte[] Apply(byte[] vanilla, byte[] source, ProjectGame? game, bool enabled)
    {
        var baseline = Read(vanilla, game);
        var current = Read(source, game);
        if (baseline.Enabled) throw new InvalidDataException("Pokemon Followers requires the original Base follower routines.");
        SwShExeFsMainComparison.EnsureCompatibleBaseLayout(baseline.Main, current.Main, Owner);
        if (current.Enabled == enabled && (!enabled || !IsLegacy(current.Main, game!.Value))) return source;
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
