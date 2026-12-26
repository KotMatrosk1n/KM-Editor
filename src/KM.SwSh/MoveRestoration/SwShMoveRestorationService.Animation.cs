// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using static KM.SwSh.MoveRestoration.SwShMoveRestoration;

namespace KM.SwSh.MoveRestoration;

public sealed partial class SwShMoveRestorationService
{
    public SwShMoveRestorationResult StageIntegrity(ProjectPaths paths, EditSession? session)
    {
        var current = session ?? EditSession.Start();
        var state = Read(paths);
        var diagnostics = RequireEditable(state);
        if (!HasErrors(diagnostics))
        {
            // Keep pending selections and skip moves already staged for removal or repair.
            var pending = current.PendingEdits.Where(edit => edit.Domain == Domain).Select(edit => edit.RecordId).ToHashSet();
            var repairs = state.Workflow.Moves.Where(row => row.AnimationUpdate &&
                !pending.Contains(row.Id.ToString(CultureInfo.InvariantCulture))).Select(row => CreateAnimationEdit(row.Id));
            current = current with { PendingEdits = [.. current.PendingEdits, .. repairs] };
        }
        return new(state.Workflow, current, diagnostics);
    }

    private static PendingEdit CreateAnimationEdit(int id)
    {
        var record = id.ToString(CultureInfo.InvariantCulture);
        return new(Domain, $"Update animation for move {record}.",
            [new(ProjectFileLayer.Pending, $"pending/moveRestoration/{record}/update")], record, "animation", "update");
    }

    private static bool CheckAnimation(Installation entry, byte category, Func<string, Input> fileAt,
        List<ValidationDiagnostic> diagnostics, Action<string, byte[]?>? update)
    {
        var id = entry.Id;
        var sequence = fileAt(SequencePath(id));
        if (!sequence.Layered || !TryOriginalTiming(sequence.Required, entry.AnimationHash, out var original))
        {
            diagnostics.Add(Error(Code + "CONFLICT", $"The animation for move {id} has changed. Check its output before continuing.",
                sequence.Path, SwShMoveRestorationFailure.Field("installedAnimation", "animationChanged", id)));
            return false;
        }
        if (entry.TurnAnimationHash is { } turnHash)
        {
            var turn = fileAt(AuxiliaryPath(id));
            if (!turn.Layered || !TryOriginalTiming(turn.Required, turnHash, out var originalTurn))
            {
                diagnostics.Add(Error(Code + "CONFLICT", $"The additional animation for move {id} has changed. Check its output before continuing.",
                    turn.Path, SwShMoveRestorationFailure.Field("installedAnimation", "additionalAnimationChanged", id)));
                return false;
            }
            // Razor Wind attacks on its second turn. Clamp only attacks on its first.
            if (id == 13) (sequence, original) = (turn, originalTurn);
        }
        if (!entry.AddedAnimation && id != 13) return false;
        var adjusted = SwShMovePresentation.WithAttackMotion(original, id, category);
        if (ReferenceEquals(original, adjusted)) return false;
        if (update is not null)
        {
            var hash = Convert.ToHexString(SHA256.HashData(adjusted));
            var revised = id == 13 ? entry with { TurnAnimationHash = hash } : entry with { AnimationHash = hash };
            update(sequence.Path, ReferenceEquals(original, sequence.Required) ? adjusted : AtDoubleRate(adjusted));
            update(Metadata(id), JsonSerializer.SerializeToUtf8Bytes(revised, MetadataOptions));
        }
        return true;
    }
}
