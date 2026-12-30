// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Formats.Executable;
using static KM.Formats.Executable.BattleEffectsPatch;

namespace KM.Battle;

// Shared by the game projects. Each adapter retains its own source resolver,
// reviewed output layout, transaction coordinator and history implementation.
internal sealed record BattleEffectsWorkflow(byte[] Bytes, ProjectFileReference Reference)
{
    internal const string Missing = "Open the matching exefs/main to edit battle effects.";
    private static BattleEffectsPatch Profile(ProjectPaths paths) => new(paths.SelectedGame.ToString() ?? "");

    internal IReadOnlyDictionary<string, string> Read(ProjectPaths paths)
    {
        var patch = Profile(paths);
        return patch.Fields(patch.Read(Bytes));
    }

    private static BattleEffects Update(BattleEffectsPatch patch, BattleEffects current, EditSession session)
    {
        if (session.PendingEdits.Any(e => e.Domain != Domain || e.Field != e.RecordId || e.Sources.Count != 1 ||
            e.Sources[0].RelativePath != MainPath))
            throw new InvalidDataException("Invalid battle effects edit. Stage the change again.");
        return patch.Update(current, session.PendingEdits.Select(e => (e.Field, e.NewValue)));
    }

    internal byte[] Render(ProjectPaths paths, EditSession session)
    {
        var patch = Profile(paths);
        return patch.Apply(Bytes, current => Update(patch, current, session));
    }

    internal static ChangePlan Plan(ProjectPaths paths, EditSession session, Func<BattleEffectsWorkflow> resolve,
        Func<string?> target, string relativePath = MainPath, bool includeBase = false,
        Action<Func<byte[]>>? prepare = null)
    {
        try
        {
            var output = target() ?? throw new InvalidDataException("Select an output folder for battle effects.");
            var source = resolve();
            var patch = Profile(paths);
            if (prepare is null)
                _ = Update(patch, patch.Read(source.Bytes), session);
            else
                prepare(patch.Prepare(source.Bytes, current => Update(patch, current, session)));
            var sources = new List<ProjectFileReference> { source.Reference };
            var original = new ProjectFileReference(ProjectFileLayer.Base, MainPath);
            if (includeBase && !sources.Contains(original)) sources.Add(original);
            return new(session.Id, [new(relativePath, sources, File.Exists(output), "Update battle effects.")], []);
        }
        catch (Exception e) when (IsFailure(e))
        {
            return new(session.Id, [], [Error(e.Message)]);
        }
    }

    internal static bool IsFailure(Exception e) => e is IOException or InvalidDataException or ArgumentException
        or UnauthorizedAccessException or OverflowException;

    private static ValidationDiagnostic Error(string message) => new(DiagnosticSeverity.Error, message, MainPath, Domain)
        { Code = "KM-BATTLE-EFFECTS-INVALID" };

    internal static ApplyResult Apply(ChangePlan current, EditSession session, Func<OutputApplyResult?> write,
        ChangePlan? reviewed = null)
    {
        var id = Guid.NewGuid().ToString("N");
        var time = DateTimeOffset.UtcNow;
        var manifest = new WriteManifest(id, time, current.Writes);
        if (!current.CanApply || current.SessionId != session.Id || current.Writes.Count != 1 ||
            reviewed is not null && !ChangePlanReview.Matches(reviewed, current))
            return new(id, time, [], manifest, [.. current.Diagnostics, Error("Review the current battle effects before applying.")]);
        try
        {
            var transaction = write();
            return new(id, time, [new(ProjectFileLayer.Generated, current.Writes.Single().TargetRelativePath)],
                manifest, [], transaction);
        }
        catch (Exception e) when (IsFailure(e))
        {
            return new(id, time, [], manifest, [Error(e.Message)]);
        }
    }
}
