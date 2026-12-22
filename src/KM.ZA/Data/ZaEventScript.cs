// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace KM.ZA.Data;

internal sealed class ZaEventScript
{
    internal const string Path = "script/lua/bin/release/event_ik/event_ik.blua";
    private const string VerifiedBaseHash = "F238160475095B02E8C5302D907ADBD1B48B2FD793A4A8C72EE8C9689FDFD698";
    private const int SignedImmediateBias = 65535;
    private const int InstructionSize = sizeof(uint);

    private readonly byte[] baseBytes;
    private readonly byte[] effectiveBytes;

    internal ZaEventScript(byte[] baseBytes, byte[] effectiveBytes)
    {
        if (Convert.ToHexString(SHA256.HashData(baseBytes)) != VerifiedBaseHash
            || effectiveBytes.Length != baseBytes.Length)
            throw new InvalidDataException("The event script version is unsupported.");

        this.baseBytes = baseBytes;
        this.effectiveBytes = effectiveBytes;
    }

    internal ((int Species, int Form) Current, (int Species, int Form) Original) ReadActor(ActorCall call)
    {
        // Keep the actor ID, positioning, other arguments, and call bound to the verified scene.
        var prefixSize = call.PrefixInstructions * InstructionSize;
        var suffixSize = call.SuffixInstructions * InstructionSize;
        var prefix = call.Offset - prefixSize;
        var suffix = call.Offset + 2 * InstructionSize;
        if (!effectiveBytes.AsSpan(prefix, prefixSize).SequenceEqual(baseBytes.AsSpan(prefix, prefixSize))
            || !effectiveBytes.AsSpan(suffix, suffixSize).SequenceEqual(baseBytes.AsSpan(suffix, suffixSize)))
            throw new InvalidDataException("A cutscene actor call has changed.");

        return (ReadPokemon(effectiveBytes, call), ReadPokemon(baseBytes, call));
    }

    internal byte[] CopyBytes() => effectiveBytes.ToArray();

    internal static void WriteActor(byte[] output, ActorCall call, int species, int form)
    {
        WriteImmediate(output, call.Offset, call.SpeciesLoad, species);
        WriteImmediate(output, call.Offset + InstructionSize, call.FormLoad, form);
    }

    private static (int Species, int Form) ReadPokemon(byte[] bytes, ActorCall call) =>
        (ReadImmediate(bytes, call.Offset, call.SpeciesLoad, 1),
            ReadImmediate(bytes, call.Offset + InstructionSize, call.FormLoad, 0));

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

    internal readonly record struct ActorCall(int Offset, uint SpeciesLoad, uint FormLoad,
        int PrefixInstructions = 10, int SuffixInstructions = 2);
}
