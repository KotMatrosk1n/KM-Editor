/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useState } from 'react';
import { Clock3, Coins, RefreshCw, RotateCcw, Save, CloudSun, X } from 'lucide-react';
import { type EditSession } from '../../bridge/contracts';
import {
  getWeathermanPending, weathermanDefaultMinutes, weathermanDefaultPrice, weathermanMaximumHours, weathermanMaximumPrice,
  type WeathermanLocation, type WeathermanSetting, type WeathermanWorkflow
} from '../../bridge/weathermanContracts';
import './WeathermanSection.css';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';
import { parseBoundedWholeNumberDraft } from '../gameplayInputDrafts';

type Props = {
  workflow: WeathermanWorkflow | null; session: EditSession | null;
  isEditing: boolean; isEditStarting: boolean; isStaging: boolean; isLoading: boolean;
  onStartEditSession: () => void; onCancelEditSession: (discard: () => void) => void;
  onStage: (setting: WeathermanSetting) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void; onRefresh: () => void; panelOutput: WorkflowPanelOutput;
};

export function WeathermanSection({ workflow, session, isEditing, isEditStarting, isStaging, isLoading,
  onStartEditSession, onCancelEditSession, onStage, onDirtyStateChange, onRefresh, panelOutput }: Props) {
  const { t, translateLiteral, formatLocale } = useLocalization();
  const pending = getWeathermanPending(session);
  const clean = pending?.location ?? workflow?.location ?? null;
  const cleanPrice = pending?.price ?? workflow?.price ?? weathermanDefaultPrice;
  const cleanDuration = pending?.durationMinutes ?? workflow?.durationMinutes ?? weathermanDefaultMinutes;
  const [draft, setDraft] = useState<WeathermanLocation | null>(null);
  const [fields, setFields] = useState<{ price?: string; hours?: string; minutes?: string }>({});
  const [failed, setFailed] = useState(false);
  const desired = draft ?? clean;
  const amount = fields.price ?? String(cleanPrice);
  const hourText = fields.hours ?? String(Math.floor(cleanDuration / 60));
  const minuteText = fields.minutes ?? String(cleanDuration % 60);
  const price = parseBoundedWholeNumberDraft(amount, 0, weathermanMaximumPrice);
  const hours = parseBoundedWholeNumberDraft(hourText, 0, weathermanMaximumHours);
  const minutes = parseBoundedWholeNumberDraft(minuteText, 0, 59);
  const duration = hours === null || minutes === null ? null : hours * 60 + minutes;
  const validDuration = duration !== null && duration >= 1 && duration <= weathermanMaximumHours * 60;
  const valid = price !== null && validDuration;
  const dirty = desired !== clean || (desired !== 'off' && (price !== cleanPrice || duration !== cleanDuration));
  const canUpdate = workflow?.needsUpdate === true && pending === null && desired !== null && desired !== 'off';
  const canStage = dirty || canUpdate;
  const canEdit = workflow?.canEdit === true && isEditing && !isLoading && !isStaging;
  const canConfigure = canEdit && desired !== null && desired !== 'off';
  const update = (values: typeof fields) => {
    setFields(previous => ({ ...previous, ...values }));
    setFailed(false);
  };
  const change = (value: WeathermanLocation | null) => {
    setDraft(value);
    if (value === null || value === 'off') setFields({});
    setFailed(false);
  };
  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.weatherman', field: 'location',
    message: failed ? t('weatherman.failed') : null });
  const stage = async () => {
    if (!canEdit || !canStage || desired === null || !valid) return;
    if (await onStage({
      location: desired,
      price: desired === 'off' ? weathermanDefaultPrice : price,
      durationMinutes: desired === 'off' ? weathermanDefaultMinutes : duration
    })) change(null);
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
      {canUpdate ? <p role="status">{t('weatherman.update')}</p> : null}
      <EditorSessionBar canEdit={workflow?.canEdit === true} isEditing={isEditing} isStarting={isEditStarting}
        label={t('weatherman.title')} onStart={onStartEditSession} readOnlyReason={t('weatherman.readOnly')} />
      {isEditing ? <EditorSessionBarActions>
        <button className="danger-button" type="button" disabled={!canEdit || desired === 'off'}
          onClick={() => change('off')}>
          <RotateCcw size={16} aria-hidden="true" /><span>{translateLiteral('Restore to Vanilla')}</span>
        </button>
        <button className="primary-button" type="button" disabled={!canEdit || !canStage || !valid || desired === null}
          aria-busy={isStaging || undefined} onClick={() => void stage()}>
          <Save size={16} aria-hidden="true" /><span>{translateLiteral(isStaging ? 'Staging' : 'Stage')}</span>
        </button>
        <button className="danger-button" type="button" disabled={isStaging}
          onClick={() => onCancelEditSession(() => change(null))}>
          <X size={16} aria-hidden="true" /><span>{translateLiteral('Cancel')}</span>
        </button>
        <span className="draft-action-summary">{t(canStage ? 'weatherman.draft' : pending !== null ? 'weatherman.staged' : 'weatherman.clean')}</span>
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
        <div>
          <h3><Coins size={17} aria-hidden="true" /><label htmlFor="weatherman-price">{t('weatherman.fee')}</label></h3>
          <div className="weatherman-controls">
            <input id="weatherman-price" type={isEditing ? 'number' : 'text'} inputMode="numeric" disabled={!canConfigure}
              min={0} max={weathermanMaximumPrice} step={1} required
              value={isEditing || price === null ? amount : price.toLocaleString(formatLocale)}
              aria-invalid={price === null} aria-describedby="weatherman-price-help"
              onChange={event => update({ price: event.currentTarget.value })} />
            <button className="secondary-button" type="button"
              disabled={!canConfigure || price === weathermanDefaultPrice}
              onClick={() => update({ price: String(weathermanDefaultPrice) })}>
              <RotateCcw size={15} aria-hidden="true" />
              <span>{t('weatherman.resetPrice', { price: weathermanDefaultPrice.toLocaleString(formatLocale) })}</span>
            </button>
          </div>
          <p id="weatherman-price-help" role={price === null ? 'alert' : undefined}>
            {t(price === null ? 'weatherman.priceInvalid' : canEdit && !canConfigure ? 'weatherman.chooseLocation' : 'weatherman.charge')}
          </p>
        </div>
        <div>
          <h3 id="weatherman-duration"><Clock3 size={17} aria-hidden="true" />{t('weatherman.timer')}</h3>
          <div className="weatherman-controls" role="group" aria-labelledby="weatherman-duration">
            <label>
              {t('weatherman.hours')}
              <input id="weatherman-hours" type="number" inputMode="numeric" min={0} max={weathermanMaximumHours}
                step={1} required disabled={!canConfigure} value={hourText}
                aria-invalid={hours === null || (duration !== null && !validDuration)} aria-describedby="weatherman-time-help"
                onChange={event => update({ hours: event.currentTarget.value })} />
            </label>
            <label>
              {t('weatherman.minutes')}
              <input id="weatherman-minutes" type="number" inputMode="numeric" min={hours === 0 ? 1 : 0}
                max={hours === weathermanMaximumHours ? 0 : 59} step={1} required disabled={!canConfigure} value={minuteText}
                aria-invalid={minutes === null || (duration !== null && !validDuration)} aria-describedby="weatherman-time-help"
                onChange={event => update({ minutes: event.currentTarget.value })} />
            </label>
            <button className="secondary-button" type="button"
              disabled={!canConfigure || duration === weathermanDefaultMinutes}
              onClick={() => update({ hours: '1', minutes: '0' })}>
              <RotateCcw size={15} aria-hidden="true" /><span>{t('weatherman.resetDuration')}</span>
            </button>
          </div>
          <p id="weatherman-time-help" role={validDuration ? undefined : 'alert'}>
            {t(validDuration ? 'weatherman.expiry' : 'weatherman.durationInvalid')}
          </p>
        </div>
      </div>
      <p>{t('weatherman.scope')}</p>
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}
