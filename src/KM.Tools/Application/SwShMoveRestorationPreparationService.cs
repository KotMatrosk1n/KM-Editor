// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Projects;
using KM.SwSh.MoveRestoration;
using KM.SwSh.Restoration;

namespace KM.Tools.Application;

public static class SwShMoveRestorationPreparationService
{
    public static Dictionary<int, string> Prepare(ProjectPaths paths, IReadOnlyCollection<int> ids,
        string? scarletViolet, string? legendsArceus, string? legendsZA, string? support)
    {
        var result = new Dictionary<int, string>();
        foreach (var group in ids.GroupBy(SwShMoveRestoration.SourceFor))
        {
            if (group.Key is not { } donor) continue;
            var root = donor switch
            {
                SwShRestorationDonor.LegendsArceus => legendsArceus,
                SwShRestorationDonor.ScarletViolet => scarletViolet,
                SwShRestorationDonor.LegendsZA => legendsZA,
                _ => throw new InvalidDataException("Unsupported move donor.")
            };
            var moves = group.ToArray();
            var single = moves.Length == 1 ? moves[0] : 0;
            using var session = SwShMoveRestorationFailure.During("source", single, () =>
            {
                if (string.IsNullOrWhiteSpace(root))
                    throw new InvalidDataException($"Select the {SwShMoveRestoration.SourceLabel(moves[0])} RomFS folder.");
                return SwShRestorationDonorSession.ForMoves(donor, root, support);
            }, donor);
            var converter = new SwShMoveConversion(donor, session.Root, path => session.Read(path),
                path => File.ReadAllBytes(Path.Combine(paths.BaseRomFsPath!, path["romfs/".Length..])));
            var packages = SwShMoveRestorationFailure.During("sourceText", single, () => converter.Stage(paths, moves), donor);
            foreach (var (id, hash) in packages)
                result.Add(id, hash);
            SwShMoveRestorationFailure.During("verifySource", single, session.VerifySource, donor);
        }
        return result;
    }
}
