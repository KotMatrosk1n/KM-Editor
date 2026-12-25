// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text.Json;
using KM.SwSh.FpsPatch;
using static KM.SwSh.MoveRestoration.SwShMoveRestoration;

namespace KM.SwSh.MoveRestoration;

public sealed partial class SwShMoveRestorationService
{
    // Keep ownership tied to the original sequence. A retimed sequence is owned
    // only if reversing it recovers that hash and replaying it matches every byte.
    private static bool TryOriginalTiming(byte[] current, string hash, out byte[] original)
    {
        original = current;
        if (Convert.ToHexString(SHA256.HashData(current)) == hash) return true;
        original = SwShFpsBseqPatcher.Convert(current, 1d / SwShFpsBseqPatcher.MoveEffectTimelineScale, out _);
        return Convert.ToHexString(SHA256.HashData(original)) == hash &&
            AtDoubleRate(original).AsSpan().SequenceEqual(current);
    }

    private static byte[] AtDoubleRate(byte[] original) =>
        SwShFpsBseqPatcher.Convert(original, SwShFpsBseqPatcher.MoveEffectTimelineScale, out _);

    internal static IEnumerable<(string Path, string Hash)> OwnedSequences(int id, byte[] marker)
    {
        var entry = JsonSerializer.Deserialize<Installation>(marker, MetadataOptions);
        if (entry is not { Version: 3 } || entry.Id != id || (id is 13 or 128) != (entry.TurnAnimationHash is not null))
            throw new InvalidDataException("Invalid restored move installation.");
        if (entry.AddedAnimation) yield return (SequencePath(id), entry.AnimationHash);
        if (entry.TurnAnimationHash is string turn) yield return (AuxiliaryPath(id), turn);
    }

    internal static byte[] WithBattleTiming(byte[] current, string hash, bool doubled)
    {
        if (!TryOriginalTiming(current, hash, out var original))
            throw new InvalidDataException("The restored move sequence has been edited.");
        return doubled ? AtDoubleRate(original) : original;
    }
}
