/* SPDX-License-Identifier: GPL-3.0-only */


import { EditorWorkspaceSection, RecordEditorWorkspace } from '../../components/SectionedEditorWorkspace';
import { ClipboardCheck, Save, Shirt, Trash2, Wrench } from 'lucide-react';
import {
  Metric,
  WorkflowPanelOutputSections,
  type WorkflowPanelOutput
} from '../../components/workflowPanels';
import { ContextHelp } from '../../components/ContextHelp';
import {
  type EditSession,
  type ProjectGame
} from '../../bridge/contracts';
import { type FashionUnlockAction, type FashionUnlockWorkflow, type ZaFashionCategory } from '../../bridge/fashionUnlockContracts';
import { useLocalization } from '../../localization';
import { formatBagHookStatus, formatFileState, formatSourceLayer } from '../../utils/workflowFormatters';
import { ZaFashionUnlockWorkspace } from './ZaFashionUnlockWorkspace';
import { getCanonicalFashionUnlockPendingAction } from './fashionUnlockPending';

export function FashionUnlockSection({
  editSession,
  isChangePlanApplying,
  isChangePlanCreating,
  onApplyChangePlan,
  onCreateChangePlan,
  onDirtyChange,
  onStageInstall,
  onStageUninstall,
  panelOutput,
  selectedGame,
  stagingAction,
  workflow
}: {
  editSession: EditSession | null;
  isChangePlanApplying: boolean;
  isChangePlanCreating: boolean;
  onApplyChangePlan?: () => void;
  onCreateChangePlan?: () => void;
  onDirtyChange?: (dirty: boolean) => void;
  onStageInstall: (categories?: ZaFashionCategory[]) => void;
  onStageUninstall: () => void;
  panelOutput: WorkflowPanelOutput;
  selectedGame: ProjectGame | null;
  stagingAction: FashionUnlockAction | null;
  workflow: FashionUnlockWorkflow | null;
}) {
  const { t, translateLiteral } = useLocalization();
  const pendingAction = getCanonicalFashionUnlockPendingAction(editSession, workflow);
  const isInstallStaged = pendingAction === 'install';
  const isUninstallStaged = pendingAction === 'uninstall';
  const isScarletViolet = workflow?.editorFamily === 'sv';
  const isZa = workflow?.editorFamily === 'za';
  const hasOwnershipCheck = isScarletViolet || isZa;
  const expectedFamily = selectedGame === 'scarlet' || selectedGame === 'violet'
    ? 'sv'
    : selectedGame === 'sword' || selectedGame === 'shield'
      ? 'swsh'
      : selectedGame === 'za'
        ? 'za'
        : null;
  const isMatchingGame =
    workflow !== null &&
    expectedFamily !== null &&
    workflow.editorFamily === expectedFamily &&
    workflow.detectedGame === selectedGame;
  const hasConflictingPendingState = editSession !== null && pendingAction === null;
  const isBusy =
    stagingAction !== null || isChangePlanCreating || isChangePlanApplying;
  const hasStagedChange = pendingAction !== null;
  const canStageInstall =
    isMatchingGame &&
    !hasConflictingPendingState &&
    workflow?.summary.availability === 'available' &&
    (workflow.installStatus === 'available' || workflow.installStatus === 'installed');
  const canStageUninstall =
    isMatchingGame &&
    !hasConflictingPendingState &&
    workflow?.summary.availability === 'available' &&
    (workflow.installStatus === 'installed' || (isZa && workflow.installStatus === 'available')) &&
    workflow.canUninstall;
  const canReviewPlan = hasStagedChange && !isBusy;
  const canApplyPlan =
    hasStagedChange &&
    panelOutput.changePlan !== null &&
    panelOutput.changePlan.canApply &&
    panelOutput.changePlan.writes.length > 0 &&
    !isBusy;
  const installLabel = workflow?.installStatus === 'installed' ? 'Stage Reinstall' : 'Stage Install';
  const primaryOffsetLabel = hasOwnershipCheck ? 'Ownership check' : 'Direct getter';
  const primaryOffsetValue = hasOwnershipCheck
    ? workflow?.ownershipCheckOffsetHex
    : workflow?.directGetterOffsetHex;
  const unlockHelp = isZa
    ? 'Unlock clothing, hairstyles, colors, and contacts in Z-A.'
    : isScarletViolet
      ? 'Fashion Unlock makes Scarlet/Violet dress-up ownership checks return unlocked at runtime, without editing the save file.'
      : 'Fashion Unlock makes Sword/Shield fashion ownership checks return unlocked at runtime, without importing a PKHeX save block.';
  const removalHelp = isZa
    ? 'Removing Fashion Unlock restores normal requirements. Your save file stays untouched.'
    : isScarletViolet
      ? 'KM edits only the verified dress-up ownership check bytes in exefs/main; acquired clothing data in the save file stays untouched.'
      : 'KM edits only the verified ownership getter bytes in exefs/main; gender is not selected because the check result is forced after the save has already loaded.';

  const technical = workflow && (
    <EditorWorkspaceSection id="technical" label={translateLiteral('Technical')}>
      <div className="editor-task-groups">
        <dl className="item-provenance-list">
          <div><dt>Install status</dt><dd>{formatBagHookStatus(workflow.installStatus)}</dd></div>
          <div><dt>Game</dt><dd>{formatProjectGame(workflow.detectedGame, translateLiteral)}</dd></div>
          <div><dt>Build ID</dt><dd data-localization-ignore="true">{workflow.buildId}</dd></div>
          {hasOwnershipCheck ? (
            <div><dt>Ownership check</dt><dd data-localization-ignore="true">{workflow.ownershipCheckOffsetHex}</dd></div>
          ) : (
            <>
              <div><dt>Direct getter</dt><dd data-localization-ignore="true">{workflow.directGetterOffsetHex}</dd></div>
              <div><dt>Mapped getter</dt><dd data-localization-ignore="true">{workflow.mappedGetterOffsetHex}</dd></div>
            </>
          )}
          <div><dt>Stub</dt><dd>{translateLiteral(workflow.stubKind)}</dd></div>
          <div><dt>Source file</dt><dd data-localization-ignore="true">{workflow.provenance.sourceFile}</dd></div>
          <div><dt>Layer</dt><dd>{formatSourceLayer(workflow.provenance.sourceLayer)}</dd></div>
          <div><dt>File state</dt><dd>{formatFileState(workflow.provenance.fileState)}</dd></div>
        </dl>
        <div className="exefs-table iv-screen-range-table" role="table" aria-label="Fashion Unlock reserved ranges">
          <div className="exefs-row iv-screen-range-row exefs-row-heading" role="row">
            <span role="columnheader">Region</span>
            <span role="columnheader">Range</span>
          </div>
          {workflow.reservedRegions.map((region) => (
            <div className="exefs-row iv-screen-range-row iv-screen-range-row-static" key={region.regionId} role="row">
              <span role="cell">{translateLiteral(region.label)}</span>
              <span data-localization-ignore="true" role="cell">{region.offsetLabel}</span>
            </div>
          ))}
        </div>
      </div>
    </EditorWorkspaceSection>
  );
  const payload = editSession?.pendingEdits[0]?.newValue;

  return (
    <>
      <section aria-labelledby="fashion-unlock-heading" className="panel wide-panel advanced-editor-workspace">
        <div className="panel-heading">
          <Shirt aria-hidden="true" size={18} />
          <h2 id="fashion-unlock-heading">Fashion Unlock</h2>
          <ContextHelp label={translateLiteral('Fashion Unlock')}>
            <p>{translateLiteral(unlockHelp)}</p>
            <p>{translateLiteral(removalHelp)}</p>
          </ContextHelp>
        </div>

        {!isZa && <div className="items-toolbar exefs-toolbar">
          <Metric
            help={translateLiteral(unlockHelp)}
            label="Install"
            value={workflow ? formatBagHookStatus(workflow.installStatus) : 'Not loaded'}
          />
          <Metric
            help={translateLiteral(removalHelp)}
            label={primaryOffsetLabel}
            value={primaryOffsetValue ?? 'Not loaded'}
            valueIsRaw={primaryOffsetValue !== undefined}
          />
          <Metric
            help={t('advancedWorkflows.reservedRegionsHelp')}
            label="Reserved regions"
            value={workflow ? workflow.stats.reservedMainTextRegionCount.toString() : '0'}
          />
        </div>}

        {isZa ? (
          <ZaFashionUnlockWorkspace
            key={[workflow.unlockedCategories.join(), pendingAction, payload, editSession?.sessionId].join('|')}
            installed={workflow.unlockedCategories}
            onDirtyChange={onDirtyChange}
            pendingAction={pendingAction}
            payload={payload}
            busy={isBusy}
            canInstall={canStageInstall}
            canUninstall={canStageUninstall}
            onStageInstall={onStageInstall}
            onStageUninstall={onStageUninstall}
          >
            {technical}
          </ZaFashionUnlockWorkspace>
        ) : workflow ? (
          <RecordEditorWorkspace id="fashion-unlock" className="fashion-unlock-layout" initialSection="install">
            <EditorWorkspaceSection id="install" label={translateLiteral('Install')}>
              <div className="form-actions">
                <button
                  className="primary-button"
                  aria-busy={stagingAction === 'install'}
                  disabled={!canStageInstall || isBusy || isInstallStaged}
                  onClick={() => onStageInstall()}
                  type="button"
                >
                  <Wrench aria-hidden="true" size={16} />
                  <span>{stagingAction === 'install' ? 'Staging install' : installLabel}</span>
                </button>
                <button
                  className="danger-button"
                  aria-busy={stagingAction === 'uninstall'}
                  disabled={!canStageUninstall || isBusy || isUninstallStaged}
                  onClick={onStageUninstall}
                  type="button"
                >
                  <Trash2 aria-hidden="true" size={16} />
                  <span>{stagingAction === 'uninstall' ? 'Staging uninstall' : 'Stage Uninstall'}</span>
                </button>
                {onCreateChangePlan && onApplyChangePlan ? (
                  <>
                    <button className="secondary-button" disabled={!canReviewPlan} onClick={onCreateChangePlan} type="button">
                      <ClipboardCheck aria-hidden="true" size={16} />
                      <span>{isChangePlanCreating ? 'Reviewing' : 'Review'}</span>
                    </button>
                    <button className="primary-button" disabled={!canApplyPlan} onClick={onApplyChangePlan} type="button">
                      <Save aria-hidden="true" size={16} />
                      <span>{isChangePlanApplying ? 'Applying' : 'Apply'}</span>
                    </button>
                  </>
                ) : null}
              </div>

              <dl className="encounter-slot-detail">
                <div><dt>Install message</dt><dd>{translateLiteral(workflow.installMessage)}</dd></div>
                <div>
                  <dt>Staged change</dt>
                  <dd>{isInstallStaged ? 'Install or refresh' : isUninstallStaged ? 'Uninstall' : 'None'}</dd>
                </div>
                <div>
                  <dt>Uninstall</dt>
                  <dd>
                    {isScarletViolet
                      ? 'Restores only the Fashion Unlock-owned dress-up ownership bytes and keeps other exefs/main edits.'
                      : 'Restores only Fashion Unlock-owned bytes and keeps other exefs/main edits.'}
                  </dd>
                </div>
              </dl>
            </EditorWorkspaceSection>
            {technical}
          </RecordEditorWorkspace>
        ) : (
          <p className="empty-copy">Open Fashion Unlock from Advanced Editors to inspect ownership getter sites.</p>
        )}
      </section>

      <WorkflowPanelOutputSections
        output={panelOutput}
        workflowDiagnostics={workflow?.diagnostics ?? []}
      />
    </>
  );
}

function formatProjectGame(game: ProjectGame | null, translateLiteral: (literal: string) => string) {
  switch (game) {
    case 'sword': return translateLiteral('Pokemon Sword');
    case 'shield': return translateLiteral('Pokemon Shield');
    case 'scarlet': return translateLiteral('Pokemon Scarlet');
    case 'violet': return translateLiteral('Pokemon Violet');
    case 'za': return translateLiteral('Pokemon Legends Z-A');
    default: return translateLiteral('Unknown');
  }
}
