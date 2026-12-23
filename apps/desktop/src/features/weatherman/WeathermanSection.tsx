/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useState } from 'react';
import { RefreshCw, RotateCcw, Save, CloudSun, X } from 'lucide-react';
import { type EditSession } from '../../bridge/contracts';
import { getWeathermanPending, type WeathermanLocation, type WeathermanWorkflow } from '../../bridge/weathermanContracts';
import './WeathermanSection.css';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';

type Props = {
  workflow: WeathermanWorkflow | null; session: EditSession | null;
  isEditing: boolean; isEditStarting: boolean; isStaging: boolean; isLoading: boolean;
  onStartEditSession: () => void; onCancelEditSession: (discard: () => void) => void;
  onStage: (location: WeathermanLocation) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void; onRefresh: () => void; panelOutput: WorkflowPanelOutput;
};

export function WeathermanSection({ workflow, session, isEditing, isEditStarting, isStaging, isLoading,
  onStartEditSession, onCancelEditSession, onStage, onDirtyStateChange, onRefresh, panelOutput }: Props) {
  const { t, translateLiteral } = useLocalization();
  const pending = getWeathermanPending(session);
  const clean = pending ?? workflow?.location ?? null;
  const [draft, setDraft] = useState<WeathermanLocation | null>(null);
  const [failed, setFailed] = useState(false);
  const desired = draft ?? clean;
  const dirty = draft !== null && draft !== clean;
  const canEdit = workflow?.canEdit === true && isEditing && !isLoading && !isStaging;
  const change = (value: WeathermanLocation | null) => {
    setDraft(value);
    setFailed(false);
  };
  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.weatherman', field: 'location',
    message: failed ? t('weatherman.failed') : null });
  const stage = async () => {
    if (!canEdit || !dirty || draft === null) return;
    if (await onStage(draft)) change(null);
    else setFailed(true);
  };

  return <FocusedEditorWorkspace>
    <section className="panel wide-panel weatherman-panel" aria-labelledby="weatherman-heading">
      <div className="panel-heading"><CloudSun size={18} aria-hidden="true" />
        <h2 id="weatherman-heading">{t('weatherman.title')}</h2>
        <button className="secondary-button compact-button" type="button" onClick={onRefresh}
          disabled={isLoading || isStaging || dirty} aria-busy={isLoading || undefined}>
          <RefreshCw size={16} aria-hidden="true" /><span>{translateLiteral('Refresh')}</span>
        </button>
      </div>
      <p>{t('weatherman.subtitle')}</p>
      <EditorSessionBar canEdit={workflow?.canEdit === true} isEditing={isEditing} isStarting={isEditStarting}
        label={t('weatherman.title')} onStart={onStartEditSession} readOnlyReason={t('weatherman.readOnly')} />
      {isEditing ? <EditorSessionBarActions>
        <button className="danger-button" type="button" disabled={!canEdit || desired === 'off'}
          onClick={() => change('off')}>
          <RotateCcw size={16} aria-hidden="true" /><span>{translateLiteral('Restore to Vanilla')}</span>
        </button>
        <button className="primary-button" type="button" disabled={!canEdit || !dirty || isStaging}
          aria-busy={isStaging || undefined} onClick={() => void stage()}>
          <Save size={16} aria-hidden="true" /><span>{translateLiteral(isStaging ? 'Staging' : 'Stage')}</span>
        </button>
        <button className="danger-button" type="button" disabled={isStaging}
          onClick={() => onCancelEditSession(() => change(null))}>
          <X size={16} aria-hidden="true" /><span>{translateLiteral('Cancel')}</span>
        </button>
        <span className="draft-action-summary">{t(dirty ? 'weatherman.draft' : pending !== null ? 'weatherman.staged' : 'weatherman.clean')}</span>
      </EditorSessionBarActions> : null}
      <div className="weatherman-location">
        <h3 id="weatherman-location-label">{t('weatherman.field')}</h3>
        {desired === 'off' ? <span>{t('weatherman.off')}</span> : null}
      </div>
      <div className="weatherman-options" role="radiogroup" aria-labelledby="weatherman-location-label">
        {(['motostoke', 'hammerlocke', 'both'] as const).map(value => (
          <label key={value} className="weatherman-option">
            <span>
              <input type="radio" name="weatherman-selection" className="km-choice-control"
                checked={desired === value} disabled={!canEdit} onChange={() => change(value)} />
              {t(`weatherman.${value}`)}
            </span>
            <span>{t(`weatherman.${value}Info`)}</span>
          </label>
        ))}
      </div>
      {workflow?.location === null && !workflow.diagnostics.some(item => item.severity === 'error')
        ? <p role="status">{t('weatherman.partial')}</p> : null}
      <div className="weatherman-details">
        <div><h3>{t('weatherman.fee')}</h3><p>{t('weatherman.charge')}</p></div>
        <div><h3>{t('weatherman.duration')}</h3><p>{t('weatherman.expiry')}</p></div>
      </div>
      <p>{t('weatherman.scope')}</p>
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}
