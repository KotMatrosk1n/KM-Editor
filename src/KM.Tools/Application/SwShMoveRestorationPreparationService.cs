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
            if (string.IsNullOrWhiteSpace(root))
                throw new InvalidDataException($"Select the {SwShMoveRestoration.SourceLabel(group.First())} RomFS folder.");
            using var session = new SwShRestorationDonorSession(donor, root, support);
            var converter = new SwShMoveConversion(donor, session.Root, path => session.Read(path),
                path => File.ReadAllBytes(Path.Combine(paths.BaseRomFsPath!, path["romfs/".Length..])));
            foreach (var (id, hash) in converter.Stage(paths, group.ToArray()))
                result.Add(id, hash);
            session.VerifySource();
        }
        return result;
    }
}
