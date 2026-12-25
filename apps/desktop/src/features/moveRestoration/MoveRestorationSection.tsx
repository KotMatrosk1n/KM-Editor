/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useState } from 'react';
import { RefreshCw, Save, ShieldCheck, ShieldAlert, X, Zap } from 'lucide-react';
import type { EditSession, ProjectPaths } from '../../bridge/contracts';
import type { DesktopServices } from '../../desktopServices';
import type { RestorationProjectBridgeApi } from '../../bridge/restorationProjectBridge';
import { RestorationSourceFolders } from '../restore-missing-pokemon/RestorationSourceFolders';
import { readRestorationSources, rememberRestorationSources } from '../restore-missing-pokemon/restorationSourceSettings';
import {
  getMoveRestorationPending, type MoveRestorationSetting, type MoveRestorationWorkflow
} from '../../bridge/moveRestorationContracts';
import './MoveRestorationSection.css';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';

const sourceNames = {
  base: 'Sword / Shield', scarletViolet: 'Scarlet / Violet', legendsArceus: 'Legends Arceus', legendsZA: 'Legends Z-A'
};

type Props = {
  desktopServices: DesktopServices; paths: ProjectPaths; bridge: RestorationProjectBridgeApi;
  workflow: MoveRestorationWorkflow | null; session: EditSession | null;
  isEditing: boolean; isEditStarting: boolean; isStaging: boolean; isLoading: boolean;
  onStartEditSession: () => void; onCancelEditSession: (discard: () => void) => void;
  onStage: (setting: MoveRestorationSetting) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void; onRefresh: () => void; panelOutput: WorkflowPanelOutput;
};

export function MoveRestorationSection({ desktopServices, paths, bridge, workflow, session, isEditing, isEditStarting, isStaging, isLoading,
  onStartEditSession, onCancelEditSession, onStage, onDirtyStateChange, onRefresh, panelOutput }: Props) {
  const { t, translateLiteral } = useLocalization();
  const projectKey = JSON.stringify([paths.selectedGame, paths.baseRomFsPath, paths.outputRootPath]);
  const [sources, setSources] = useState(() => readRestorationSources(projectKey, paths.scarletVioletSupportFolderPath ?? ''));
  const moves = workflow?.moves ?? [];
  const pending = workflow ? getMoveRestorationPending(session, workflow) : null;
  const [draft, setDraft] = useState<number[] | null>(null);
  const [confirmed, setConfirmed] = useState(false);
  const [failed, setFailed] = useState(false);
  const selected = draft ?? pending ?? [];
  const dirty = moves.some(move => selected.includes(move.id) !== !!pending?.includes(move.id));
  const removing = moves.filter(move => move.installed && !selected.includes(move.id));
  const blocked = removing.some(move => move.saveReferences > 0 || workflow?.saveStatus === 'invalid');
  const needsConfirmation = removing.length > 0 && workflow?.saveStatus === 'missing';
  const canEdit = workflow?.canEdit === true && pending !== null && isEditing && !isLoading && !isStaging;
  const folders = { scarletViolet: sources.donor.trim(), legendsArceus: sources.donorPla.trim(), legendsZA: sources.donorZa.trim() };
  const missing = new Set(moves.filter(move => !move.installed && selected.includes(move.id)
    && move.source !== 'base' && !folders[move.source]).map(move => sourceNames[move.source]));
  const valid = !blocked && (!needsConfirmation || confirmed) && !missing.size;
  const change = (ids: number[] | null) => {
    setDraft(ids);
    setConfirmed(false);
    setFailed(false);
  };
  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.moveRestoration', field: 'enabled',
    message: failed || (workflow && pending === null) ? t('moveRestoration.failed') : null });
  const stage = async () => {
    if (!canEdit || !dirty || !valid) return;
    if (await onStage({
      enabledIds: selected, confirmRemovalWithoutSave: needsConfirmation && confirmed,
      ...folders, support: sources.support.trim() || null
    })) change(null);
    else setFailed(true);
  };

  return <FocusedEditorWorkspace>
    <section className="panel wide-panel moveRestoration-panel" aria-labelledby="moveRestoration-heading">
      <div className="panel-heading"><Zap size={18} aria-hidden="true" />
        <h2 id="moveRestoration-heading">{t('moveRestoration.title')}</h2>
        <button className="secondary-button compact-button" type="button" onClick={onRefresh}
          disabled={isLoading || isStaging || dirty} aria-busy={isLoading || undefined}>
          <RefreshCw size={16} aria-hidden="true" /><span>{translateLiteral('Refresh')}</span>
        </button>
      </div>
      <p>{t('moveRestoration.subtitle')}</p>
      <EditorSessionBar canEdit={workflow?.canEdit === true} isEditing={isEditing} isStarting={isEditStarting}
        label={t('moveRestoration.title')} onStart={onStartEditSession} readOnlyReason={t('moveRestoration.readOnly')} />
      {isEditing ? <EditorSessionBarActions>
        <button className="secondary-button" type="button" disabled={!canEdit || selected.length === moves.length}
          onClick={() => change(moves.map(move => move.id))}>{t('moveRestoration.all')}</button>
        <button className="secondary-button" type="button" disabled={!canEdit || !dirty}
          onClick={() => change(null)}>{t('moveRestoration.reset')}</button>
        <button className="primary-button" type="button" disabled={!canEdit || !dirty || !valid}
          aria-busy={isStaging || undefined} onClick={() => void stage()}>
          <Save size={16} aria-hidden="true" /><span>{translateLiteral(isStaging ? 'Staging' : 'Stage')}</span>
        </button>
        <button className="danger-button" type="button" disabled={isStaging}
          onClick={() => onCancelEditSession(() => change(null))}>
          <X size={16} aria-hidden="true" /><span>{translateLiteral('Cancel')}</span>
        </button>
      </EditorSessionBarActions> : null}
      {workflow && <>
        <RestorationSourceFolders sources={sources} desktop={desktopServices} paths={paths} bridge={bridge} onChange={next => {
          setSources(next);
          rememberRestorationSources(projectKey, next);
        }} />
        <div className="move-restore-info" role="status">
          {workflow.saveStatus === 'checked' ? <ShieldCheck size={18} /> : <ShieldAlert size={18} />}
          <span>{t('moveRestoration.' + workflow.saveStatus)}</span>
          <strong>{t('moveRestoration.selected')} {selected.length} / {moves.length}</strong>
        </div>
        {dirty && missing.size > 0 && <div className="move-restore-confirm" role="status">
          <span>{t('moveRestoration.required')} <strong>{[...missing].join(', ')}</strong></span>
        </div>}
        {needsConfirmation && dirty && <label className="move-restore-confirm">
          <input type="checkbox" checked={confirmed} disabled={!canEdit} onChange={event => setConfirmed(event.target.checked)} />
          {t('moveRestoration.confirm')}
        </label>}
        {workflow.unavailable.length > 0 && <details className="move-restore-unavailable">
          <summary>{t('moveRestoration.unavailable')} ({workflow.unavailable.length})</summary>
          {(['projectile', 'audio', 'revive', 'assets'] as const).map(reason => {
            const group = workflow.unavailable.filter(move => move.reason === reason);
            return group.length > 0 && <div key={reason}>
              <strong>{t('moveRestoration.' + reason)}</strong>
              <ul>{group.map(move => <li key={move.id}><small>#{move.id}</small> {move.name}</li>)}</ul>
            </div>;
          })}
        </details>}
        <div className="move-restore-list">
          {moves.map(move => {
            const checked = selected.includes(move.id);
            const locked = move.installed && (move.saveReferences > 0 || workflow.saveStatus === 'invalid');
            return <label key={move.id} className="move-restore-row">
              <input type="checkbox" aria-label={move.name} checked={checked} disabled={!canEdit || (checked && locked)}
                onChange={() => change(checked ? selected.filter(id => id !== move.id) : [...selected, move.id])} />
              <span className="move-restore-name"><small>#{move.id}</small><strong>{move.name}</strong></span>
              <span className="move-restore-description">{move.description.replace(/\\n/g, ' ')}</span>
              <span className="move-restore-animation"><small>{t('moveRestoration.animation')}</small>{sourceNames[move.source]}</span>
              <span className="move-restore-state">
                {t(move.installed ? 'moveRestoration.installed' : 'moveRestoration.available')}
                {move.saveReferences > 0 && <small>{t('moveRestoration.inUse')} {move.saveReferences}</small>}
              </span>
            </label>;
          })}
        </div>
      </>}
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}
