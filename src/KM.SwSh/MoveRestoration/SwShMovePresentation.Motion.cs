// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using KM.Formats.SwSh;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMovePresentation
{
    // Sword and Shield select a motion per move. Status moves have no single
    // dedicated motion. Use the same families as comparable native sequences.
    private static int AttackMotion(int id, byte category) => category switch
    {
        1 => 33, // Pound, Scratch
        2 => 31, // Water Gun, Thunderbolt, Psychic (including fixed damage specials)
        0 => id switch
        {
            842 or 852 or 908 => 42, // Shelter and barriers like Iron Defense and Protect
            881 or 913 => 39,        // Chilly Reception and Dragon Cheer, like Growl
            672 => 41,               // Toxic Thread, like String Shot
            148 or 171 or 377 or 464 or 671 or 858 => 38, // Directed effects like Thunder Wave
            _ => 31                  // Calm Mind, Recover, Rain Dance
        },
        _ => throw new InvalidDataException($"Unknown category for move {id}.")
    };

    // Older staged and installed sequences used Pound for every move. Keep
    // the exact event timing and all effects, including multi-hit reactions.
    internal static byte[] WithAttackMotion(byte[] sequence, int id, byte category)
    {
        var motion = AttackMotion(id, category);
        var hash = SwShBseqCommandReference.CommandsByName["PokemonAttackMotion"].Hash;
        byte[]? updated = null;
        foreach (var command in SwShBseqFile.Parse(sequence).Commands)
        {
            if (command.Hash != hash) continue;
            var payload = sequence.AsSpan(command.PayloadOffset, command.PayloadLength);
            if (payload.Length != 8) throw new InvalidDataException($"Invalid attack motion for move {id}.");
            if (BinaryPrimitives.ReadInt32LittleEndian(payload) != 0 ||
                BinaryPrimitives.ReadInt32LittleEndian(payload[4..]) == motion) continue;
            updated ??= (byte[])sequence.Clone();
            BinaryPrimitives.WriteInt32LittleEndian(updated.AsSpan(command.PayloadOffset + 4), motion);
        }
        return updated ?? sequence;
    }
}
