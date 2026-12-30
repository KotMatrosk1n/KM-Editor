/* SPDX-License-Identifier: GPL-3.0-only */

import { ChevronDown, ExternalLink, Trash2 } from 'lucide-react';
import { useId, useMemo, useState } from 'react';
import type { EditSession, ShopsWorkflow } from '../../bridge/contracts';
import { useLocalization } from '../../localization';
import type { WorkbenchSection } from '../../workbenchStore';
import { pendingEditorDomain } from '../moves/battleEffects';
import { ShopPendingRemovals } from '../shops/ShopPendingRemovals';
import { ChangeList } from './ChangeList';

type Edit = EditSession['pendingEdits'][number];
type Group = { key: string; label: string; section: WorkbenchSection | null; rows: Row[]; files: Set<string> };
type Row = { edit: Edit; index: number };
type Description = {
  summary: string;
  record: string;
  field: string;
  value: string;
  recordKey: string;
  fieldKey: string;
  source: string;
  localizedType: boolean;
};

function usesSource({ edit }: Row, path: string) {
  return edit.sources.some(source => source.relativePath === path);
}

type PendingChangesProps = {
  edits: Edit[];
  editorLabel: (edit: Edit) => string;
  sectionFor: (edit: Edit) => WorkbenchSection | null;
  describe: (edit: Edit) => Description;
  shops: ShopsWorkflow | null;
  disabled: boolean;
  onOpen: (section: WorkbenchSection, edit: Edit) => void;
  onRemove: (index: number, sourceIndex?: number) => void;
};

function PendingRow({ edit, index, info, single, disabled, shops, openRecord, onRemove }:
  Row & Pick<PendingChangesProps, 'disabled' | 'shops' | 'onRemove'> & { info: Description; single: boolean; openRecord?: () => void }) {
  const { t, translateLiteral } = useLocalization();
  const ignore = info.localizedType ? 'true' : undefined;
  return <li>
    <details className="pending-edit-details" open={single || undefined}>
      <summary className="pending-edit-title-row">
        <ChevronDown size={15} aria-hidden="true" />
        <strong data-localization-ignore={ignore}>{info.summary}</strong>
      </summary>
      <dl className="pending-edit-meta pending-edit-summary-meta">
        <div><dt>{translateLiteral('Record')}</dt><dd>{info.record}</dd></div>
        <div><dt>{translateLiteral('Field')}</dt><dd>{info.field}</dd></div>
        <div><dt>{translateLiteral('New value')}</dt><dd data-localization-ignore={ignore}>{info.value}</dd></div>
      </dl>
      {edit.domain === 'workflow.shops' && <ShopPendingRemovals edit={edit} workflow={shops}
        disabled={disabled} onRemove={sourceIndex => onRemove(index, sourceIndex)} />}
      <details className="pending-edit-technical-details">
        <summary>{translateLiteral('Technical details')}</summary>
        <dl className="pending-edit-meta" data-localization-ignore="true">
          <div><dt>{translateLiteral('Record key')}</dt><dd>{info.recordKey}</dd></div>
          <div><dt>{translateLiteral('Field key')}</dt><dd>{info.fieldKey}</dd></div>
          <div><dt>{translateLiteral('Source')}</dt><dd>{info.source}</dd></div>
        </dl>
      </details>
    </details>
    <div className="pending-edit-actions">
      {openRecord && <button type="button" className="secondary-button icon-button"
        title={translateLiteral('Open')} aria-label={`${translateLiteral('Open')} ${info.summary}`}
        disabled={disabled} onClick={openRecord}>
        <ExternalLink aria-hidden="true" size={15} />
      </button>}
      <button type="button" className="danger-button icon-button pending-edit-remove-button"
        aria-label={t('changes.pending.removeAria', { index: index + 1, summary: info.summary })}
        data-localization-ignore={ignore} title={translateLiteral('Remove this pending change')}
        disabled={disabled} onClick={() => onRemove(index)}>
        <Trash2 aria-hidden="true" size={15} />
      </button>
    </div>
  </li>;
}

export function PendingChanges({
  edits, editorLabel, sectionFor, describe, shops, disabled, onOpen, onRemove
}: PendingChangesProps) {
  const { t, translateLiteral, formatLocale } = useLocalization();
  const [expanded, setExpanded] = useState<string | null>(null);
  const id = useId();
  const groups = useMemo(() => {
    const byEditor = new Map<string, Group>();
    edits.forEach((edit, index) => {
      const label = editorLabel(edit);
      const key = `${pendingEditorDomain(edit)}:${label}`;
      let group = byEditor.get(key);
      if (!group) {
        group = { key, label: translateLiteral(label), section: sectionFor(edit), rows: [], files: new Set() };
        byEditor.set(key, group);
      }
      group.rows.push({ edit, index });
      for (const source of edit.sources) group.files.add(source.relativePath);
    });
    return [...byEditor.values()];
  }, [edits, editorLabel, sectionFor, translateLiteral]);

  // The preview, visible rows and text search share the same localized record lookups.
  const description = useMemo(() => {
    const cache = new WeakMap<Edit, Description>();
    return (edit: Edit) => {
      const previous = cache.get(edit);
      if (previous) return previous;
      const info = describe(edit);
      cache.set(edit, info);
      return info;
    };
  }, [describe]);

  function searchText({ edit }: Row) {
    const info = description(edit);
    return [info.summary, info.record, info.field, info.value, info.recordKey, info.fieldKey, info.source].join('\n');
  }

  return <div className="pending-edit-groups" role="region" aria-label={t('changes.pending.regionAria', { count: edits.length })}>
    <ChangeList items={groups}>
      {visibleGroups => visibleGroups.map(({ key, label, section, rows, files }) => {
        const open = expanded === key;
        const first = rows[0]!;
        const preview = description(first.edit);
        const bodyId = `${id}-pending-${first.index}`;
        return (
          <section className="pending-edit-group" key={key} aria-label={label}>
            <header className="pending-edit-group-heading">
              <h3>
                <button type="button" className="pending-edit-toggle" aria-expanded={open} aria-controls={bodyId}
                  onClick={() => setExpanded(open ? null : key)}>
                  <ChevronDown aria-hidden="true" size={16} />
                  <span className="pending-edit-name">{label}</span>
                  <span className="pending-edit-count">{rows.length.toLocaleString(formatLocale)}</span>
                  <span className="pending-edit-preview" title={preview.summary} data-localization-ignore={preview.localizedType ? 'true' : undefined}>
                    {preview.summary}
                  </span>
                  {files.size > 0 && <span className="pending-edit-files" title={files.size === 1 ? files.values().next().value : undefined}>
                    {t('tmMachineControls.metric.sources')} <b>{files.size.toLocaleString(formatLocale)}</b>
                  </span>}
                </button>
              </h3>
              {section && <button type="button" className="secondary-button compact-button"
                aria-label={`${translateLiteral('Open')} ${label}`} disabled={disabled} onClick={() => onOpen(section, first.edit)}>
                <ExternalLink aria-hidden="true" size={14} />{translateLiteral('Open')}
              </button>}
            </header>
            <div id={bodyId} hidden={!open}>
              {open && <ChangeList items={rows} paths={files} usesSource={usesSource} searchText={searchText} searchLabel={t('changes.pending.search')}>
                {visible => <ul className="pending-edit-list">
                  {visible.map(({ edit, index }) => (
                    <PendingRow key={`${index}:${edit.recordId}:${edit.field}`} edit={edit} index={index}
                      openRecord={rows.length > 1 && (section === 'items' || section === 'moves')
                        ? () => onOpen(section, edit) : undefined}
                      info={description(edit)} single={rows.length === 1}
                      disabled={disabled} shops={shops} onRemove={onRemove} />
                  ))}
                </ul>}
              </ChangeList>}
            </div>
          </section>
        );
      })}
    </ChangeList>
  </div>;
}
