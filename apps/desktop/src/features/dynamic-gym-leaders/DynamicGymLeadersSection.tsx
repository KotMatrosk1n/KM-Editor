/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useState } from 'react';
import { RefreshCw, RotateCcw, Save, Signpost, X } from 'lucide-react';
import { type EditSession } from '../../bridge/contracts';
import { getDynamicGymLeadersPending, type DynamicGymLeadersWorkflow } from '../../bridge/dynamicGymLeadersContracts';
import './DynamicGymLeadersSection.css';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';

type Props = {
  workflow: DynamicGymLeadersWorkflow | null; session: EditSession | null;
  isEditing: boolean; isEditStarting: boolean; isStaging: boolean; isLoading: boolean;
  onStartEditSession: () => void; onCancelEditSession: (discard: () => void) => void;
  onStage: (enabled: boolean) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void; onRefresh: () => void; panelOutput: WorkflowPanelOutput;
};

export function DynamicGymLeadersSection({ workflow, session, isEditing, isEditStarting, isStaging, isLoading,
  onStartEditSession, onCancelEditSession, onStage, onDirtyStateChange, onRefresh, panelOutput }: Props) {
  const { t, translateLiteral } = useLocalization();
  const pending = getDynamicGymLeadersPending(session);
  const clean = pending ?? workflow?.enabled ?? null;
  const [draft, setDraft] = useState<boolean | null>(null);
  const [failed, setFailed] = useState(false);
  const desired = draft ?? clean;
  const dirty = draft !== null && draft !== clean;
  const canEdit = workflow?.canEdit === true && isEditing && !isLoading && !isStaging;
  const change = (value: boolean | null) => {
    setDraft(value);
    setFailed(false);
  };
  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.dynamicGymLeaders', field: 'enabled',
    message: failed ? t('dynamicGymLeaders.failed') : null });
  const stage = async () => {
    if (!canEdit || !dirty || draft === null) return;
    if (await onStage(draft)) change(null);
    else setFailed(true);
  };

  return <FocusedEditorWorkspace>
    <section className="panel wide-panel" aria-labelledby="dynamic-gym-leaders-heading">
      <div className="panel-heading"><Signpost size={18} aria-hidden="true" />
        <h2 id="dynamic-gym-leaders-heading">{t('dynamicGymLeaders.title')}</h2>
        <button className="secondary-button compact-button" type="button" onClick={onRefresh}
          disabled={isLoading || isStaging || dirty} aria-busy={isLoading || undefined}>
          <RefreshCw size={16} aria-hidden="true" /><span>{translateLiteral('Refresh')}</span>
        </button>
      </div>
      <p>{t('dynamicGymLeaders.subtitle')}</p>
      <EditorSessionBar canEdit={workflow?.canEdit === true} isEditing={isEditing} isStarting={isEditStarting}
        label={t('dynamicGymLeaders.title')} onStart={onStartEditSession} readOnlyReason={t('dynamicGymLeaders.readOnly')} />
      {isEditing ? <EditorSessionBarActions>
        <button className="danger-button" type="button" disabled={!canEdit || desired === false}
          onClick={() => change(false)}>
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
        <span className="draft-action-summary">{t(dirty ? 'dynamicGymLeaders.draft' : pending !== null ? 'dynamicGymLeaders.staged' : 'dynamicGymLeaders.clean')}</span>
      </EditorSessionBarActions> : null}
      <div className="gym-leader-options" role="radiogroup" aria-label={t('dynamicGymLeaders.field')}>
        {[false, true].map(value => (
          <label key={String(value)} className="gym-leader-option">
            <span>
              <input type="radio" name="gym-leader-selection" className="km-choice-control"
                checked={desired === value} disabled={!canEdit} onChange={() => change(value)} />
              {t(value ? 'dynamicGymLeaders.on' : 'dynamicGymLeaders.off')}
            </span>
            <span>{t(value ? 'dynamicGymLeaders.card' : workflow?.detectedGame === 'shield'
              ? 'dynamicGymLeaders.shield' : 'dynamicGymLeaders.sword')}</span>
          </label>
        ))}
      </div>
      {workflow?.enabled === null && !workflow.diagnostics.some(item => item.severity === 'error')
        ? <p role="status">{t('dynamicGymLeaders.partial')}</p> : null}
      <div className="gym-leader-towns">
        <div><h3>{t('dynamicGymLeaders.stow')}</h3><p>{t('dynamicGymLeaders.opal')}</p></div>
        <div><h3>{t('dynamicGymLeaders.circhester')}</h3><p>{t('dynamicGymLeaders.hop')}</p></div>
      </div>
      <p>{t('dynamicGymLeaders.fallback')}</p>
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}
