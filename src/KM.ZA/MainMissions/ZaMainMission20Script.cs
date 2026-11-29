// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace KM.ZA.MainMissions;

internal sealed class ZaMainMission20Script
{
    internal const string Path = "script/lua/bin/release/event_ik/event_ik.blua";
    internal const string PostBattleSlot = "post-battle";
    private const string VerifiedBaseHash = "F238160475095B02E8C5302D907ADBD1B48B2FD793A4A8C72EE8C9689FDFD698";
    private const int SignedImmediateBias = 65535;
    private const int InstructionSize = sizeof(uint);
    private const int CallPrefixSize = 10 * InstructionSize;
    private const int CallSuffixSize = 2 * InstructionSize;

    // Each call loads the species and form into two consecutive Lua registers.
    private static readonly (string Id, int Offset, uint SpeciesLoad, uint FormLoad)[] Actors =
    [
        ("left", 0x314E8B, 0x0281, 0x0301),       // dyn_GENGAA_1, LOADI R5/R6
        ("center", 0x314EC3, 0x0281, 0x0301),     // dyn_GENGAA_2, LOADI R5/R6
        ("right", 0x314EFB, 0x0281, 0x0301),      // dyn_GOOSU, LOADI R5/R6
        (PostBattleSlot, 0x315D99, 0x0481, 0x0501) // dyn_GENGAA, LOADI R9/R10
    ];

    private readonly byte[] effectiveBytes;

    internal ZaMainMission20Script(byte[] baseBytes, byte[] effectiveBytes)
    {
        var baseHash = Hash(baseBytes);
        if (baseHash != VerifiedBaseHash || effectiveBytes.Length != baseBytes.Length)
            throw new InvalidDataException("The event script version is unsupported.");

        var slots = new List<ZaMainMission20Slot>(Actors.Length);
        foreach (var (id, offset, speciesLoad, formLoad) in Actors)
        {
            // Keep the actor ID, positioning, other arguments, and call bound to the verified scene.
            var prefix = offset - CallPrefixSize;
            var suffix = offset + 2 * InstructionSize;
            if (!effectiveBytes.AsSpan(prefix, CallPrefixSize).SequenceEqual(baseBytes.AsSpan(prefix, CallPrefixSize))
                || !effectiveBytes.AsSpan(suffix, CallSuffixSize).SequenceEqual(baseBytes.AsSpan(suffix, CallSuffixSize)))
                throw new InvalidDataException("A cutscene actor call has changed.");

            slots.Add(new(id, ReadPokemon(effectiveBytes, offset, speciesLoad, formLoad),
                ReadPokemon(baseBytes, offset, speciesLoad, formLoad)));
        }

        this.effectiveBytes = effectiveBytes;
        Slots = slots;
        SourceRevision = ReferenceEquals(baseBytes, effectiveBytes) ? baseHash : Hash(effectiveBytes);
    }

    internal IReadOnlyList<ZaMainMission20Slot> Slots { get; }
    internal string SourceRevision { get; }

    internal byte[] Write(IReadOnlyDictionary<string, ZaMainMission20Pokemon> changes)
    {
        var output = effectiveBytes.ToArray();
        foreach (var (id, offset, speciesLoad, formLoad) in Actors)
        {
            if (changes.TryGetValue(id, out var pokemon))
            {
                WriteImmediate(output, offset, speciesLoad, pokemon.Species);
                WriteImmediate(output, offset + InstructionSize, formLoad, pokemon.Form);
            }
        }
        return output;
    }

    private static ZaMainMission20Pokemon ReadPokemon(byte[] bytes, int offset, uint speciesLoad, uint formLoad) =>
        new(ReadImmediate(bytes, offset, speciesLoad, 1),
            ReadImmediate(bytes, offset + InstructionSize, formLoad, 0));

    private static int ReadImmediate(byte[] bytes, int offset, uint instruction, int minimum)
    {
        var word = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, InstructionSize));
        var value = (int)(word >> 15) - SignedImmediateBias;
        if ((word & 0x7FFF) != instruction || value < minimum || value > ushort.MaxValue)
            throw new InvalidDataException("A cutscene Pokémon argument is invalid.");
        return value;
    }

    private static void WriteImmediate(byte[] bytes, int offset, uint instruction, int value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, InstructionSize),
            ((uint)(value + SignedImmediateBias) << 15) | instruction);

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
