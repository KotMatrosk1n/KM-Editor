/* SPDX-License-Identifier: GPL-3.0-only */

import { ListFilter, RotateCcw, X } from 'lucide-react';
import { useId, useMemo, useState } from 'react';
import { createPortal } from 'react-dom';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { useModalDialog } from '../../components/useModalDialog';
import { useLocalization } from '../../localization';
import {
  emptyMoveFilters,
  matchesMoveFilters,
  moveFilterCount,
  rangeKeys,
  type MoveFilterMode,
  type MoveFilterRow,
  type MoveFilters
} from './moveFilters';
import './moveFilters.css';

type Props = {
  mode: MoveFilterMode;
  rows: MoveFilterRow[];
  searchResults: MoveFilterRow[];
  filters: MoveFilters;
  disabled?: boolean;
  onApply: (filters: MoveFilters) => void;
};

export function MoveFilterButton(props: Props) {
  const { t } = useLocalization();
  const [open, setOpen] = useState(false);
  const count = moveFilterCount(props.filters);
  return <>
    <button type="button" className="secondary-button compact-button move-filter-button"
      aria-haspopup="dialog" aria-expanded={open} disabled={props.disabled}
      onClick={() => setOpen(true)}>
      <ListFilter aria-hidden="true" size={16} />
      {t('moves.filter.button')}
      {count > 0 && <span className="move-filter-count">{count}</span>}
    </button>
    {open && createPortal(<MoveFilterDialog {...props} onClose={() => setOpen(false)} />, document.body)}
  </>;
}

function MoveFilterDialog({ mode, rows, searchResults, filters, onApply, onClose }: Props & { onClose: () => void }) {
  const { t, translateLiteral } = useLocalization();
  const [draft, setDraft] = useState(filters);
  const dialogRef = useModalDialog<HTMLFormElement>({ onClose });
  const id = useId();
  const pla = mode === 'pla';
  const runtime = mode === 'za';
  const options = useMemo(() => {
    function choices(values: (string | undefined)[]) {
      return [...new Set(values)].flatMap(value => value ? [{ value, label: translateLiteral(value) }] : [])
        .sort((a, b) => a.label.localeCompare(b.label, undefined, { numeric: true }));
    }
    return {
      type: choices(rows.map(row => row.type)),
      category: choices(rows.map(row => row.category)),
      target: choices(rows.map(row => row.target)),
      flag: choices(rows.flatMap(row => row.flags)),
      priority: choices(rows.map(row => row.priority)).sort((a, b) => Number(a.value) - Number(b.value))
    };
  }, [rows, translateLiteral]);

  const invalid = rangeKeys.filter(key => {
    const min = draft[`${key}Min`];
    const max = draft[`${key}Max`];
    return min && max && Number(min) > Number(max);
  });
  const matches = searchResults.filter(row => matchesMoveFilters(row, draft)).length;
  const rangeLabels = {
    power: translateLiteral('Power'),
    accuracy: translateLiteral('Accuracy') + ' (%)',
    cost: runtime ? t('moves.filter.cooldown') : translateLiteral('PP')
  };

  function choice(key: keyof typeof options, label: string) {
    return <div className="path-field">
      <label htmlFor={id + key}>{label}</label>
      <SearchableOptionInput id={id + key} ariaLabel={label} disabled={false} isFiniteCatalog
        emptyOptionLabel={translateLiteral('Any')} localizeOptions={false} options={options[key]}
        value={draft[key]} onChange={value => setDraft(current => ({ ...current, [key]: value }))} />
    </div>;
  }

  return <div className="km-modal-backdrop" onClick={event => { if (event.target === event.currentTarget) onClose(); }}>
    <form role="dialog" aria-modal="true" aria-labelledby={id} className="km-modal move-filter-dialog"
      ref={dialogRef} tabIndex={-1} onSubmit={event => {
        event.preventDefault();
        if (invalid.length) return;
        onApply(draft);
        onClose();
      }}>
      <header>
        <ListFilter size={20} aria-hidden="true" />
        <h2 id={id}>{t('moves.filter.title')}</h2>
        <button type="button" className="icon-button" aria-label={translateLiteral('Close')} onClick={onClose}>
          <X aria-hidden="true" size={18} />
        </button>
      </header>
      <div className="move-filter-body">
        <div className="move-filter-toggles">
          <label>
            <input type="checkbox" checked={pla || draft.available} disabled={pla}
              onChange={event => setDraft({ ...draft, available: event.target.checked })} />
            {t('moves.filter.available')}
          </label>
          {pla && <label>
            <input type="checkbox" checked={draft.styles}
              onChange={event => setDraft({ ...draft, styles: event.target.checked })} />
            {t('moves.filter.styles')}
          </label>}
          {runtime && <label>
            <input type="checkbox" checked={draft.boss}
              onChange={event => setDraft({ ...draft, boss: event.target.checked })} />
            {t('moves.filter.boss')}
          </label>}
          {!runtime && <label>
            <input type="checkbox" checked={draft.alwaysHits}
              onChange={event => setDraft({ ...draft, alwaysHits: event.target.checked, accuracyMin: '', accuracyMax: '' })} />
            {translateLiteral('Always hits')}
          </label>}
          {pla && <p className="field-note">{t('moves.filter.pla')}</p>}
        </div>
        <div className="move-filter-choices">
          {choice('type', translateLiteral('Type'))}
          {choice('category', translateLiteral('Category'))}
          {!runtime && choice('priority', translateLiteral('Priority'))}
          {mode === 'standard' && choice('target', translateLiteral('Target'))}
          {!pla && choice('flag', translateLiteral('Flag'))}
        </div>
        <div className="move-filter-ranges">
          <div aria-hidden="true"><span /><span>{t('moves.filter.min')}</span><span>{t('moves.filter.max')}</span></div>
          {rangeKeys.map(key => <div key={key} className="path-field">
            <span>{rangeLabels[key]}</span>
            {(['Min', 'Max'] as const).map(bound => {
              const field = `${key}${bound}` as const;
              const label = bound === 'Min' ? t('moves.filter.min') : t('moves.filter.max');
              return <input key={bound} type="number" min="0" step={runtime && key === 'cost' ? 'any' : 1}
                max={key === 'accuracy' && !runtime ? 100 : undefined} disabled={key === 'accuracy' && draft.alwaysHits}
                placeholder={translateLiteral('Any')} aria-label={rangeLabels[key] + ' ' + label}
                aria-invalid={invalid.includes(key) || undefined} value={draft[field]}
                onChange={event => setDraft({ ...draft, [field]: event.target.value })} />;
            })}
          </div>)}
          {invalid.length > 0 && <PublishedInlineEditorError className="editable-field-error" domain="workflow.moves" message={t('moves.filter.invalid')} />}
        </div>
      </div>
      <div className="move-filter-summary">
        <strong role="status">{t('moves.filter.matches', { count: matches, total: rows.length })}</strong>
        <button type="button" className="secondary-button compact-button" onClick={() => setDraft(emptyMoveFilters)}>
          <RotateCcw size={15} aria-hidden="true" />{t('moves.filter.reset')}
        </button>
      </div>
      <footer className="km-modal-actions">
        <button type="button" className="secondary-button" onClick={onClose}>{translateLiteral('Cancel')}</button>
        <button type="submit" className="primary-button" disabled={invalid.length > 0}>{translateLiteral('Apply')}</button>
      </footer>
      <div data-editor-portal-host="" />
    </form>
  </div>;
}
