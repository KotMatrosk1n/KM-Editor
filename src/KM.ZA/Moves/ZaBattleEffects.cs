// SPDX-License-Identifier: GPL-3.0-only

using KM.Battle;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.ZA.ExeFs;
using KM.ZA.TypeChart;
using KM.ZA.Workflows;
using static KM.Battle.BattleEffectsWorkflow;
using static KM.Formats.Executable.BattleEffectsPatch;

namespace KM.ZA.Moves;

public static class ZaBattleEffects
{
    private static BattleEffectsWorkflow Source(ProjectPaths paths)
    {
        var project = new ProjectWorkspaceService().Open(paths);
        var source = ZaExeFsMainFileResolver.ResolveEffective(project)
            ?? throw new InvalidDataException(Missing);
        return new(source.ReadBytes(), source.Reference);
    }

    public static IReadOnlyDictionary<string, string> Load(ProjectPaths paths) => Source(paths).Read(paths);

    public static ZaEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var plan = Plan(paths, session, ZaOutputMode.Standalone);
        return new(session, plan.CanApply, plan.Diagnostics);
    }

    public static ChangePlan Plan(ProjectPaths paths, EditSession session, ZaOutputMode mode) =>
        Plan(paths, session, mode, null);

    private static ChangePlan Plan(ProjectPaths paths, EditSession session, ZaOutputMode mode,
        Action<Func<byte[]>>? prepare) =>
        ZaChangePlanSourceGuard.Capture(paths, session,
            () => BattleEffectsWorkflow.Plan(paths, session, () => Source(paths),
                () => ZaExeFsMainFileResolver.ResolveOutputPath(paths, mode),
                ZaExeFsMainFileResolver.OutputRelativePath(mode), mode == ZaOutputMode.ZaRecomp, prepare), mode);

    public static ApplyResult Apply(ProjectPaths paths, EditSession session, ChangePlan reviewed, ZaOutputMode mode)
    {
        using var outputLock = ZaWorkflowFileSource.AcquireOutputLock(paths);
        Func<byte[]>? render = null;
        var current = Plan(paths, session, mode, prepared => render = prepared);
        return BattleEffectsWorkflow.Apply(current, session, () =>
        {
            var context = new ZaOutputApplyContext(OutputReviewFingerprint.FromChangePlan(current),
                new OwnershipOwnerId("workflow.za.battle-effects"), [new OutputApplyOrigin(OutputApplyOriginKind.Workflow, Domain)])
            { HistoryDetails = OutputHistoryDetails.Capture(session.PendingEdits) };
            return ZaWorkflowFileSource.ApplyHybridMixedBatch(paths, mode, isolateTrinityModManagerRomFs: false,
                () =>
                {
                    var output = render!();
                    var original = mode == ZaOutputMode.ZaRecomp
                        ? ZaExeFsMainFileResolver.ResolveBase(new ProjectWorkspaceService().Open(paths))?.ReadBytes()
                        : null;
                    return new ZaStandaloneMixedBatch([], [],
                        [ZaExeFsMainFileResolver.CreateMutation(paths, mode, output, original, context)]);
                }, revalidateReviewedState: () => ChangePlanReview.Matches(reviewed, Plan(paths, session, mode)));
        }, reviewed);
    }
}
