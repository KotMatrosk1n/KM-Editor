// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.SwSh.MoveRestoration;

namespace KM.Tools.Application;

internal static class SwShRestorationMoveLookup
{
    // Keep the native dump fingerprint separate from the editable move. The
    // restoration plan binds the current files used by the imported learnset.
    internal static bool IsAvailable(ProjectPaths target, int id, Func<string, byte[]> native,
        Func<string, int, byte[]> readPhysical)
    {
        if (id is < 1 or > SwShMoveRestoration.LastId) return false;
        var path = $"{SwShMoveDataFile.MoveDataRelativeDirectory}/waza{id:D4}.wazabin";
        var original = id <= SwShMoveRestoration.LastOriginalId ? native(path[6..]) : null;
        var output = target.OutputRootPath is { Length: > 0 } root ? Path.Combine(root, path) : null;
        var bytes = File.Exists(output) ? readPhysical(output, 1024 * 1024) : original;
        if (bytes is null) return false;
        var move = SwShMoveDataFile.Parse(bytes).Record;
        return move.MoveId == id && move.CanUseMove;
    }
}
