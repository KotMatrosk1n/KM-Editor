/* SPDX-License-Identifier: GPL-3.0-only */

import { useEffect, useState } from 'react';
import { Cpu, FileCode2, FolderOpen } from 'lucide-react';
import type { EditSession } from '../../bridge/contracts';
import type { InGameSettingsPackageOperation, InGameSettingsPackageSnapshot } from '../../bridge/inGameSettingsPackageContracts';
import type { OutputSafetyScope } from '../../bridge/outputSafetyContracts';
import type { ProjectBridge } from '../../bridge/projectBridge';
import { toProjectBridgeDiagnostics } from '../../uiErrorDiagnostics';
import { ContextHelp } from '../../components/ContextHelp';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';
import './SvGameplaySettingsSection.css';

export const svGameplaySettingsDomain = 'workflow.svGameplaySettings';
export const svGameplaySettingsOperationKeys = {
  install: 'gameplaySettings.sv.enable',
  upgrade: 'gameplaySettings.sv.update',
  remove: 'gameplaySettings.sv.disable'
} as const;

const fileGroups = [
  { name: 'ExeFS', icon: Cpu, files: [
    ['main', 'gameplaySettings.sv.fileExecutable'],
    ['main.npdm', 'gameplaySettings.sv.fileMetadata'],
    ['subsdk8 / subsdk9', 'gameplaySettings.sv.fileRuntime']
  ] },
  { name: 'RomFS', icon: FolderOpen, files: [
    ['main.blua', 'gameplaySettings.sv.fileScript'],
    ['option.dat', 'gameplaySettings.sv.fileText'],
    ['option.tbl', 'gameplaySettings.sv.fileTextKeys'],
    ['arc/data.trpfd', 'gameplaySettings.sv.fileDescriptor']
  ] }
] as const;

type Props = {
  bridge: Pick<ProjectBridge, 'inspectInGameSettingsPackage'>;
  scope: OutputSafetyScope | null;
  session: EditSession | null;
  anotherSessionIsActive: boolean;
  isBusy: boolean;
  isStaging: boolean;
  onStage: (revision: string, operation: InGameSettingsPackageOperation) => Promise<void>;
  panelOutput: WorkflowPanelOutput;
};

export function SvGameplaySettingsSection({
  bridge, scope, session, anotherSessionIsActive, isBusy, isStaging, onStage, panelOutput
}: Props) {
  const { t, translateLiteral } = useLocalization();
  const [lastInspection, setInspection] = useState<{
    scope: OutputSafetyScope;
    snapshot: InGameSettingsPackageSnapshot | null;
    diagnostics: ReturnType<typeof toProjectBridgeDiagnostics>;
  } | null>(null);
  const inspection = lastInspection?.scope === scope ? lastInspection : null;
  const snapshot = inspection?.snapshot;
  const descriptor = snapshot?.installedPackage ?? snapshot?.availablePackage;
  const pending = session?.pendingEdits.find(edit => edit.domain === svGameplaySettingsDomain);
  const stale = !!(pending && snapshot && pending.newValue !== snapshot.revision);
  const installed = Boolean(snapshot?.installedPackage);
  const operation = installed ? 'remove' : 'install';
  const available = snapshot && (installed
    ? ['installed', 'upgradeAvailable', 'coexistenceConflict'].includes(snapshot.state)
    : snapshot.packageAvailable && snapshot.state === 'notInstalled');
  const staged = pending?.field === operation && pending.newValue === snapshot?.revision;

  useEffect(() => {
    if (!scope) return;
    let current = true;
    void bridge.inspectInGameSettingsPackage({ scope, installationTarget: 'atmosphere', useSharedOutput: true }).then(
      ({ snapshot: result }) => { if (current) setInspection({ scope, snapshot: result, diagnostics: [] }); },
      (error: unknown) => {
        if (current) setInspection({ scope, snapshot: null, diagnostics: toProjectBridgeDiagnostics(error, 'Project bridge request failed.') });
      }
    );
    return () => { current = false; };
  }, [bridge, scope]);

  const title = t('gameplaySettings.title');
  const status = installed ? t('gameplaySettings.sv.enabledStatus')
    : available ? t('gameplaySettings.sv.disabledStatus')
      : scope && inspection === null ? t('gameplaySettings.sv.loading') : translateLiteral('Unavailable');
  const readOnlyReason = !scope ? t('gameplaySettings.sv.setupHelp')
    : anotherSessionIsActive ? t('gameplaySettings.sv.finishEditing')
      : inspection === null ? t('gameplaySettings.sv.loading')
        : snapshot?.executableInput.reasonCode === 'legacy-package-present' ? t('gameplaySettings.sv.legacyHelp')
          : !available ? snapshot?.detail ?? null : null;

  return <FocusedEditorWorkspace className="sv-gameplay-settings-editor">
    <section className="panel wide-panel sv-gameplay-package" aria-labelledby="sv-gameplay-settings-heading">
      <div className="sv-gameplay-package-header">
        <div className="panel-heading">
          <FileCode2 size={20} aria-hidden="true" />
          <h2 id="sv-gameplay-settings-heading">{title}</h2>
          <ContextHelp label={title}><p>{t('gameplaySettings.sv.stageHelp')}</p></ContextHelp>
        </div>
        <div className="sv-gameplay-package-controls">
          <span className="sv-gameplay-package-status" data-enabled={installed} role="status">{status}</span>
          <button type="button" className={installed ? 'danger-button' : 'primary-button'}
            aria-busy={isStaging || undefined} disabled={!available || anotherSessionIsActive || isBusy || staged}
            onClick={() => { if (snapshot) void onStage(snapshot.revision, operation); }}>
            {t(svGameplaySettingsOperationKeys[operation])}
          </button>
        </div>
      </div>
      {readOnlyReason || stale || staged ? <p className="field-note" role="status">
        {readOnlyReason ?? t(stale ? 'gameplaySettings.sv.restage' : 'gameplaySettings.sv.staged')}
      </p> : null}
      <dl className="sv-gameplay-package-metadata">
        <div>
          <dt>{translateLiteral('Game version')}</dt>
          <dd>{descriptor?.supportedGameVersion ?? '-'}</dd>
        </div>
        <div>
          <dt>{t('gameplaySettings.inGamePackage.buildId')}</dt>
          <dd>{descriptor ? <code title={descriptor.buildId}>{descriptor.buildId.slice(0, 16)}</code> : '-'}</dd>
        </div>
        <div>
          <dt>{translateLiteral('Source')}</dt>
          <dd>{descriptor ? t('gameplaySettings.sv.projectSource') : '-'}</dd>
        </div>
      </dl>
      <div className="sv-gameplay-package-files">
        {fileGroups.map(({ name, icon: Icon, files }) => <section key={name} className="sv-gameplay-file-group">
          <h3><Icon size={17} aria-hidden="true" />{name}</h3>
          <dl>
            {files.map(([file, label]) => <div key={file}>
              <dt><code>{file}</code></dt>
              <dd>{t(label)}</dd>
            </div>)}
          </dl>
        </section>)}
      </div>
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={inspection?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}
