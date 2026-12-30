// SPDX-License-Identifier: GPL-3.0-only

using KM.Battle;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.SwSh.Editing;
using KM.SwSh.Items;
using KM.SwSh.TypeChart;
using KM.SwSh.Workflows;
using static KM.Battle.BattleEffectsWorkflow;
using static KM.Formats.Executable.BattleEffectsPatch;

namespace KM.SwSh.Moves;

public static class SwShBattleEffects
{
    private static BattleEffectsWorkflow Source(ProjectPaths paths)
    {
        var project = new ProjectWorkspaceService().Open(paths);
        var source = SwShTypeChartWorkflowService.ResolveWorkflowFile(project, MainPath)
            ?? throw new InvalidDataException(Missing);
        return new(File.ReadAllBytes(source.AbsolutePath),
            new(source.Entry.LayeredFile is null ? ProjectFileLayer.Base : ProjectFileLayer.Layered, MainPath));
    }

    public static IReadOnlyDictionary<string, string> Load(ProjectPaths paths) => Source(paths).Read(paths);

    public static SwShEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var plan = Plan(paths, session);
        return new(session, plan.CanApply, plan.Diagnostics);
    }

    public static ChangePlan Plan(ProjectPaths paths, EditSession session)
    {
        var plan = SwShChangePlanSourceGuard.CaptureWithAssignmentSources(paths,
            BattleEffectsWorkflow.Plan(paths, session, () => Source(paths),
                () => SwShTypeChartWorkflowService.ResolveOutputPath(paths, MainPath)));
        if (!plan.CanApply || plan.Writes.Count != 1) return plan;

        // The Sword/Shield guard fingerprints only the source files. All fields
        // were validated by Plan and share the same executable for this review.
        var write = plan.Writes[0];
        return plan with
        {
            EffectivePendingEdits = session.PendingEdits,
            Writes = [write with { SourceBindingFingerprint = write.SourceFingerprint }]
        };
    }

    public static ApplyResult ApplyPrepared(ProjectPaths paths, EditSession session, ChangePlan reviewed)
    {
        // The dispatcher supplies a private, source-verified apply snapshot.
        // It owns rollback, output verification, history and the final commit.
        return BattleEffectsWorkflow.Apply(reviewed, session, () =>
        {
            var output = Source(paths).Render(paths, session);
            var target = SwShTypeChartWorkflowService.ResolveOutputPath(paths, MainPath)
                ?? throw new IOException("Missing battle effects output folder.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, output);
            return null;
        });
    }
}
