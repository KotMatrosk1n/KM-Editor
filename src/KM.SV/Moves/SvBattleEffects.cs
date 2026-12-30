// SPDX-License-Identifier: GPL-3.0-only

using KM.Battle;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.SV.TypeChart;
using KM.SV.Workflows;
using static KM.Battle.BattleEffectsWorkflow;
using static KM.Formats.Executable.BattleEffectsPatch;

namespace KM.SV.Moves;

public static class SvBattleEffects
{
    internal static KM.Formats.Executable.NsoFile Inspect(OpenedProject project)
    {
        var file = SvTypeChartWorkflowService.ResolveWorkflowFile(project, MainPath)
            ?? throw new InvalidDataException(Missing);
        return KM.Formats.Executable.NsoFile.Inspect(File.ReadAllBytes(file.AbsolutePath));
    }

    private static BattleEffectsWorkflow Source(ProjectPaths paths)
    {
        var project = new ProjectWorkspaceService().Open(paths);
        var source = SvTypeChartWorkflowService.ResolveWorkflowFile(project, MainPath)
            ?? throw new InvalidDataException(Missing);
        return new(File.ReadAllBytes(source.AbsolutePath),
            new(source.Entry.LayeredFile is null ? ProjectFileLayer.Base : ProjectFileLayer.Generated, MainPath));
    }

    public static SvEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var plan = Plan(paths, session, SvOutputMode.Standalone);
        return new(session, plan.CanApply, plan.Diagnostics);
    }

    public static ChangePlan Plan(ProjectPaths paths, EditSession session, SvOutputMode mode) =>
        Plan(paths, session, mode, null);

    private static ChangePlan Plan(ProjectPaths paths, EditSession session, SvOutputMode mode,
        Action<Func<byte[]>>? prepare) =>
        SvChangePlanSourceGuard.Capture(paths, session,
            BattleEffectsWorkflow.Plan(paths, session, () => Source(paths),
            () => SvTypeChartWorkflowService.ResolveOutputPath(paths, MainPath), prepare: prepare), mode);

    public static ApplyResult Apply(ProjectPaths paths, EditSession session, ChangePlan reviewed, SvOutputMode mode)
    {
        using var outputLock = SvWorkflowFileSource.AcquireOutputLock(paths);
        Func<byte[]>? render = null;
        var current = Plan(paths, session, mode, prepared => render = prepared);
        return BattleEffectsWorkflow.Apply(current, session, () =>
        {
            var context = new SvOutputApplyContext(OutputReviewFingerprint.FromChangePlan(current),
                new OwnershipOwnerId("workflow.sv.battle-effects"), [new OutputApplyOrigin(OutputApplyOriginKind.Workflow, Domain)])
            { HistoryDetails = OutputHistoryDetails.Capture(session.PendingEdits) };
            return SvWorkflowFileSource.ApplyExecutableOutputBatch(paths, pending =>
                pending is null ? render!() : new BattleEffectsWorkflow(pending,
                    new ProjectFileReference(ProjectFileLayer.Generated, MainPath)).Render(paths, session), mode, context);
        }, reviewed);
    }
}
