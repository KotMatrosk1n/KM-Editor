/* SPDX-License-Identifier: GPL-3.0-only */

import { ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight, Search } from 'lucide-react';
import { type ReactNode, useMemo, useState } from 'react';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { useLocalization } from '../../localization';
import './changes.css';

const pageSize = 8;

export function ChangeList<T>({ items, paths, usesSource, searchText, searchLabel, children }: {
  items: readonly T[];
  paths?: ReadonlySet<string>;
  usesSource?: (item: T, path: string) => boolean;
  searchText?: (item: T) => string;
  searchLabel?: string;
  children: (visible: readonly T[]) => ReactNode;
}) {
  const { t, formatLocale } = useLocalization();
  const [query, setQuery] = useState('');
  const [selected, setSelected] = useState('');
  const [page, setPage] = useState(0);
  const options = useMemo(() => paths && paths.size > 1
    ? Array.from(paths, path => ({ label: path, value: path }))
    : [], [paths]);

  const needle = query.trim().toLocaleLowerCase(formatLocale);
  const searching = Boolean(needle);
  // Large edits can require translating and looking up many records. Only index
  // them for a search, and reuse that index while typing and paging.
  const index = useMemo(() => searching && searchText
    ? items.map(item => searchText(item).toLocaleLowerCase(formatLocale))
    : null, [items, searchText, formatLocale, searching]);
  const active = options.length > 0 && paths?.has(selected) ? selected : '';
  const filtered = Boolean(active || searching);
  const matches = useMemo(() => filtered
    ? items.filter((item, i) => (!active || usesSource?.(item, active)) && (!index || index[i]!.includes(needle)))
    : items, [items, filtered, usesSource, active, index, needle]);
  const count = matches.length;
  const last = Math.max(0, Math.ceil(count / pageSize) - 1);
  const current = active === selected ? Math.min(page, last) : 0;
  // A removal can empty the current file or the last page.
  if (selected !== active) setSelected(active);
  if (current !== page) setPage(current);
  const start = current * pageSize;
  const showControls = items.length > pageSize || options.length > 0 || query !== '' || selected !== '';
  const pageLabel = (value: number) => t('history.page', { page: value + 1, total: last + 1 });

  return <>
    {showControls && <div className="change-list-controls">
      {searchText && <label className="change-list-search">
        <Search aria-hidden="true" size={15} />
        <input type="search" aria-label={searchLabel} placeholder={searchLabel} value={query}
          onChange={event => { setQuery(event.target.value); setPage(0); }} />
      </label>}
      {options.length > 0 && <SearchableOptionInput
        ariaLabel={t('tmMachineControls.source.file')}
        disabled={false}
        emptyOptionLabel={t('changes.pending.allSources')}
        localizeOptions={false}
        options={options}
        showValueTooltip
        value={active}
        virtualize
        onChange={value => { setSelected(value); setPage(0); }}
      />}
      {filtered && <button type="button" className="secondary-button compact-button"
        onClick={() => { setQuery(''); setSelected(''); setPage(0); }}>{t('moves.filter.reset')}</button>}
      <div className="change-list-pages">
        <span role="status">{count > 0 ? t('placement.showingResults', {
          start: start + 1, end: Math.min(start + pageSize, count), total: count
        }) : t('analysisPresentation.controls.noMatches')}</span>
        {last > 0 && <>
          {last > 1 && <button type="button" className="secondary-button icon-button" disabled={!current}
            aria-label={pageLabel(0)} title={pageLabel(0)} onClick={() => setPage(0)}>
            <ChevronsLeft aria-hidden="true" size={16} />
          </button>}
          <button type="button" className="secondary-button icon-button" disabled={!current}
            aria-label={t('fashionCatalog.pagination.previous')} title={t('fashionCatalog.pagination.previous')}
            onClick={() => setPage(current - 1)}><ChevronLeft aria-hidden="true" size={16} /></button>
          <button type="button" className="secondary-button icon-button" disabled={current === last}
            aria-label={t('fashionCatalog.pagination.next')} title={t('fashionCatalog.pagination.next')}
            onClick={() => setPage(current + 1)}><ChevronRight aria-hidden="true" size={16} /></button>
          {last > 1 && <button type="button" className="secondary-button icon-button" disabled={current === last}
            aria-label={pageLabel(last)} title={pageLabel(last)} onClick={() => setPage(last)}>
            <ChevronsRight aria-hidden="true" size={16} />
          </button>}
        </>}
      </div>
    </div>}
    {paths && filtered && <p className="change-list-scope">{t('changes.pending.scope')}</p>}
    {count > 0 && children(matches.slice(start, start + pageSize))}
  </>;
}
