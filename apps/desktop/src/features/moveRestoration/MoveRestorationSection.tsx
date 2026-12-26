/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useState } from 'react';
import { Save, ShieldCheck, ShieldAlert, X } from 'lucide-react';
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
import { RestorationBrowserControls } from '../restore-missing-pokemon/RestorationBrowserControls';
import { EditorDetailGroup } from '../../components/EditorRecordDetails';
import { EditorRecordTable } from '../../components/EditorRecordTable';
import { EditorRecordHeading, EditorWorkspaceHeader, EditorWorkspaceSection, RecordEditorWorkspace } from '../../components/SectionedEditorWorkspace';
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
  const [search, setSearch] = useState('');
  const [focusedId, setFocusedId] = useState<number | null>(null);
  const term = search.trim().toLocaleLowerCase();
  const visibleMoves = moves.filter(move => ('#' + move.id + ' ' + move.name + ' ' + sourceNames[move.source]).toLocaleLowerCase().includes(term));
  const focused = visibleMoves.find(move => move.id === focusedId) ?? visibleMoves[0];
  const [sourcesSaveFailed, setSourcesSaveFailed] = useState(false);
  const pending = workflow ? getMoveRestorationPending(session, workflow) : null;
  const [draft, setDraft] = useState<number[] | null>(null);
  const [confirmed, setConfirmed] = useState(false);
  const [verifiedPlaFolder, setVerifiedPlaFolder] = useState<string | null>(null);
  const selected = draft ?? pending ?? [];
  const dirty = moves.some(move => selected.includes(move.id) !== !!pending?.includes(move.id));
  const removing = moves.filter(move => move.installed && !selected.includes(move.id));
  const blocked = removing.some(move => move.saveReferences > 0 || workflow?.saveStatus === 'invalid');
  const needsConfirmation = removing.length > 0 && workflow?.saveStatus === 'missing';
  const canEdit = workflow?.canEdit === true && pending !== null && isEditing && !isLoading && !isStaging;
  const folders = { scarletViolet: sources.donor.trim(), legendsArceus: sources.donorPla.trim(), legendsZA: sources.donorZa.trim() };
  const required = new Set<string>();
  for (const move of moves) {
    if (move.installed || !selected.includes(move.id) || move.source === 'base') continue;
    if (!folders[move.source] || (move.source === 'legendsArceus' && verifiedPlaFolder !== folders.legendsArceus)) {
      required.add(sourceNames[move.source]);
    }
  }
  const valid = !blocked && (!needsConfirmation || confirmed) && !required.size;
  const change = (ids: number[] | null) => {
    setDraft(ids);
    setConfirmed(false);
  };
  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.moveRestoration', field: 'enabled',
    message: workflow && pending === null ? t('moveRestoration.failed') : null });
  usePublishCommonEditorError({ domain: 'workflow.moveRestoration', field: 'sources',
    message: sourcesSaveFailed ? t('restoration.sourcesSaveFailed') : null });
  const stage = async () => {
    if (!canEdit || !dirty || !valid) return;
    if (await onStage({
      enabledIds: selected, confirmRemovalWithoutSave: needsConfirmation && confirmed,
      ...folders, support: sources.support.trim() || null
    })) change(null);
  };

  const enabled = focused && selected.includes(focused.id);
  const locked = focused?.installed && (focused.saveReferences > 0 || workflow?.saveStatus === 'invalid');
  const unavailable = workflow?.unavailable ?? [];
  const label = translateLiteral('Moves');
  const title = t('moveRestoration.title');

  return <section className="wide-panel restoration-panel" aria-label={title}>
    <RecordEditorWorkspace id="moveRestoration" className="restoration-workspace" initialSection="catalog"
      browserVisibleRows={8} browserResizeToViewport
      sessionBar={<>
        <EditorSessionBar canEdit={workflow?.canEdit === true} isEditing={isEditing} isStarting={isEditStarting}
          label={title} onStart={onStartEditSession} readOnlyReason={t('moveRestoration.readOnly')} />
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
          <span>{t('moveRestoration.selected')} {selected.length} / {moves.length}</span>
        </EditorSessionBarActions> : null}
        {dirty && required.size > 0 ? <div className="move-restore-confirm" role="status">
          <span>{t('moveRestoration.required')} <strong>{[...required].join(', ')}</strong></span>
        </div> : null}
        {needsConfirmation && dirty && <label className="move-restore-confirm">
          <input type="checkbox" checked={confirmed} disabled={!canEdit} onChange={event => setConfirmed(event.target.checked)} />
          {t('moveRestoration.confirm')}
        </label>}
      </>}
      browserControls={<RestorationBrowserControls title={title} label={label} searchLabel={translateLiteral('Search moves')}
        search={search} onSearch={setSearch} onRefresh={onRefresh} disabled={isLoading || isStaging || dirty}
        visible={visibleMoves.length} total={moves.length}>
        <p>{t('moveRestoration.subtitle')}</p>
      </RestorationBrowserControls>}
      browser={<EditorRecordTable label={label} identityLabel={label}
        rows={visibleMoves} rowId={move => String(move.id)} selection={focused?.id.toString()}
        onSelect={move => setFocusedId(move.id)}
        identity={move => <><span className="editor-record-id">#{move.id}</span><span>{move.name}</span></>}
        columns={[
          { id: 'status', label: t('restoration.availability'), value: move =>
            t(move.installed ? 'moveRestoration.installed' : 'moveRestoration.available') },
          { id: 'donor', label: t('moveRestoration.animation'), value: move => sourceNames[move.source] },
          { id: 'enabled', label: t('restoration.enabled'), value: move => selected.includes(move.id) ? '✓' : '-' }
        ]} />}>
      {focused ? <EditorWorkspaceHeader afterBrowser><EditorRecordHeading name={focused.name} id={focused.id} /></EditorWorkspaceHeader> : null}
      <EditorWorkspaceSection id="catalog" label={label} modified={dirty}>
        {focused ? <div className="editor-task-groups restoration-record-details">
          <EditorDetailGroup label={t('restoration.availability')}>
            <div className="restoration-record-status">
              <div>{t(focused.installed ? 'moveRestoration.installed' : 'moveRestoration.available')}
                <small>{t('moveRestoration.animation')} {sourceNames[focused.source]}</small>
                {focused.saveReferences > 0 && <small>{t('moveRestoration.inUse')} {focused.saveReferences}</small>}
              </div>
              <p>{focused.description.replace(/\\n/g, ' ')}</p>
            </div>
          </EditorDetailGroup>
          <EditorDetailGroup label={t('restoration.actions')}>
            <div className="restoration-record-actions">
              <label className="editor-task-field-name">
                <input type="checkbox" aria-label={t('restoration.enabled') + ' ' + focused.name} checked={enabled}
                  disabled={!canEdit || (enabled && locked)}
                  onChange={() => change(enabled ? selected.filter(id => id !== focused.id) : [...selected, focused.id])} />
                {t('restoration.enabled')}
              </label>
              {locked && focused.saveReferences > 0 ? <p>{t('moveRestoration.inUseError')}</p> : null}
            </div>
          </EditorDetailGroup>
        </div> : <p className="muted">{translateLiteral('No matching records.')}</p>}
        {workflow && <div className="move-restore-info" role="status">
          {workflow.saveStatus === 'checked' ? <ShieldCheck size={18} /> : <ShieldAlert size={18} />}
          <span>{t('moveRestoration.' + workflow.saveStatus)}</span>
          {!isEditing && <strong>{t('moveRestoration.selected')} {selected.length} / {moves.length}</strong>}
        </div>}
      </EditorWorkspaceSection>
      <EditorWorkspaceSection id="sources" label={translateLiteral('Source Folders')}
        summary={dirty && required.size > 0 ? <span>{required.size}</span> : undefined}>
        <RestorationSourceFolders sources={sources} desktop={desktopServices} paths={paths} bridge={bridge}
          onPlaMoveReady={setVerifiedPlaFolder} onChange={next => {
            setSources(next);
            setSourcesSaveFailed(!rememberRestorationSources(projectKey, next));
          }} />
      </EditorWorkspaceSection>
      {unavailable.length > 0 ? <EditorWorkspaceSection id="unavailable" label={t('moveRestoration.unavailable')}
        summary={<span>{unavailable.length}</span>}>
        <div className="move-restore-unavailable">
          {(['projectile', 'audio', 'revive', 'assets'] as const).map(reason => {
            const group = unavailable.filter(move => move.reason === reason);
            return group.length > 0 && <div key={reason}>
              <strong>{t('moveRestoration.' + reason)}</strong>
              <ul>{group.map(move => <li key={move.id}><small>#{move.id}</small> {move.name}</li>)}</ul>
            </div>;
          })}
        </div>
      </EditorWorkspaceSection> : null}
    </RecordEditorWorkspace>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </section>;
}
