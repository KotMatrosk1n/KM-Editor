// SPDX-License-Identifier: GPL-3.0-only

using KM.SwSh.PokemonFollowers;

namespace KM.SwSh.FpsPatch;

internal static class SwShFpsSharedFiles
{
    private static bool IsField(string path) =>
        string.Equals(path, SwShFpsFieldAnimationPatcher.RelativePath, StringComparison.OrdinalIgnoreCase);

    internal static bool ContainsPath(string path) => IsField(path) || SwShFpsBattleBoostComposition.ContainsPath(path);

    internal static bool TrySeparate(string path, byte[] vanilla, byte[] current, out byte[] timing) =>
        IsField(path) ? SwShFollowerScript.TrySeparate(vanilla, current, out timing)
            : SwShFpsBattleBoostComposition.TryRestoreOutcomes(path, vanilla, current, out timing);

    internal static byte[] Preserve(string path, byte[] vanilla, byte[] desired, byte[] current)
    {
        if (!IsField(path)) return SwShFpsBattleBoostComposition.PreserveOutcomes(path, desired, current);
        if (!SwShFollowerScript.TrySeparate(vanilla, current, out var timing, out var revision))
            throw new InvalidDataException("Unknown field behavior script.");
        return timing == current ? desired : SwShFollowerScript.Install(desired, !desired.AsSpan().SequenceEqual(vanilla), revision);
    }
}
