/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useState } from 'react';
import { RefreshCw, RotateCcw, Save, Footprints, X } from 'lucide-react';
import type { EditSession, ProjectPaths } from '../../bridge/contracts';
import type { DesktopServices } from '../../desktopServices';
import type { RestorationProjectBridgeApi } from '../../bridge/restorationProjectBridge';
import { RestorationSourceFolders } from '../restore-missing-pokemon/RestorationSourceFolders';
import { readRestorationSources, rememberRestorationSources } from '../restore-missing-pokemon/restorationSourceSettings';
import { getPokemonFollowersPending, type PokemonFollowersWorkflow } from '../../bridge/pokemonFollowersContracts';
import './PokemonFollowersSection.css';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';

type Props = {
  desktopServices: DesktopServices; paths: ProjectPaths; bridge: RestorationProjectBridgeApi;
  workflow: PokemonFollowersWorkflow | null; session: EditSession | null;
  isEditing: boolean; isEditStarting: boolean; isStaging: boolean; isLoading: boolean;
  onStartEditSession: () => void; onCancelEditSession: (discard: () => void) => void;
  onStage: (enabled: boolean) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void; onRefresh: () => void; panelOutput: WorkflowPanelOutput;
};

export function PokemonFollowersSection({ desktopServices, paths, bridge, workflow, session, isEditing, isEditStarting, isStaging, isLoading,
  onStartEditSession, onCancelEditSession, onStage, onDirtyStateChange, onRefresh, panelOutput }: Props) {
  const { t, translateLiteral } = useLocalization();
  const projectKey = JSON.stringify([paths.selectedGame, paths.baseRomFsPath, paths.outputRootPath]);
  const [sources, setSources] = useState(() => readRestorationSources(projectKey, paths.scarletVioletSupportFolderPath ?? ''));
  const [saveFailed, setSaveFailed] = useState(false);
  const pending = getPokemonFollowersPending(session);
  const clean = pending ?? workflow?.enabled ?? null;
  const [draft, setDraft] = useState<boolean | null>(null);
  const [failed, setFailed] = useState(false);
  const desired = draft ?? clean;
  const dirty = draft !== null && draft !== clean;
  const needsSources = desired === true && workflow?.enabled !== true;
  const missingSources = needsSources && (saveFailed || !sources.donorZa.trim() || !sources.support.trim());
  const canEdit = workflow?.canEdit === true && isEditing && !isLoading && !isStaging;
  const change = (value: boolean | null) => {
    setDraft(value);
    setFailed(false);
  };
  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.pokemonFollowers', field: 'enabled',
    message: failed ? t('pokemonFollowers.failed') : null });
  usePublishCommonEditorError({ domain: 'workflow.pokemonFollowers', field: 'sources',
    message: saveFailed ? t('restoration.sourcesSaveFailed') : null });
  const stage = async () => {
    if (!canEdit || !dirty || missingSources || draft === null) return;
    if (await onStage(draft)) change(null);
    else setFailed(true);
  };

  return <FocusedEditorWorkspace>
    <section className="panel wide-panel" aria-labelledby="pokemon-followers-heading">
      <div className="panel-heading"><Footprints size={18} aria-hidden="true" />
        <h2 id="pokemon-followers-heading">{t('pokemonFollowers.title')}</h2>
        <button className="secondary-button compact-button" type="button" onClick={onRefresh}
          disabled={isLoading || isStaging || dirty} aria-busy={isLoading || undefined}>
          <RefreshCw size={16} aria-hidden="true" /><span>{translateLiteral('Refresh')}</span>
        </button>
      </div>
      <p>{t('pokemonFollowers.subtitle')}</p>
      <EditorSessionBar canEdit={workflow?.canEdit === true} isEditing={isEditing} isStarting={isEditStarting}
        label={t('pokemonFollowers.title')} onStart={onStartEditSession} readOnlyReason={t('pokemonFollowers.readOnly')} />
      {isEditing ? <EditorSessionBarActions>
        <button className="danger-button" type="button" disabled={!canEdit || desired === false}
          onClick={() => change(false)}>
          <RotateCcw size={16} aria-hidden="true" /><span>{translateLiteral('Restore to Vanilla')}</span>
        </button>
        <button className="primary-button" type="button" disabled={!canEdit || !dirty || missingSources || isStaging}
          aria-busy={isStaging || undefined} onClick={() => void stage()}>
          <Save size={16} aria-hidden="true" /><span>{translateLiteral(isStaging ? 'Staging' : 'Stage')}</span>
        </button>
        <button className="danger-button" type="button" disabled={isStaging}
          onClick={() => onCancelEditSession(() => change(null))}>
          <X size={16} aria-hidden="true" /><span>{translateLiteral('Cancel')}</span>
        </button>
        <span className="draft-action-summary">{t(dirty ? 'pokemonFollowers.draft' : pending !== null ? 'pokemonFollowers.staged' : 'pokemonFollowers.clean')}</span>
      </EditorSessionBarActions> : null}
      <div className="party-follower-options" role="radiogroup" aria-label={t('pokemonFollowers.field')}>
        {[false, true].map(value => (
          <label key={String(value)} className="party-follower-option">
            <span>
              <input type="radio" name="party-follower-selection" className="km-choice-control"
                checked={desired === value} disabled={!canEdit} onChange={() => change(value)} />
              {t(value ? 'pokemonFollowers.on' : 'pokemonFollowers.off')}
            </span>
            <span>{t(value ? 'pokemonFollowers.card' : 'pokemonFollowers.original')}</span>
          </label>
        ))}
      </div>
      {needsSources ? <fieldset className="party-follower-sources" disabled={!canEdit}>
        <legend>{t('pokemonFollowers.sources')}</legend>
        <RestorationSourceFolders zaOnly sources={sources} desktop={desktopServices} paths={paths} bridge={bridge}
          onChange={next => {
            setSources(next);
            setSaveFailed(!rememberRestorationSources(projectKey, next));
          }} />
      </fieldset> : null}
      {workflow?.enabled === null && !workflow.diagnostics.some(item => item.severity === 'error')
        ? <p role="status">{t('pokemonFollowers.partial')}</p> : null}
      <p>{t('pokemonFollowers.lead')}</p>
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}
