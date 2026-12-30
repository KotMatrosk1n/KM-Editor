/* SPDX-License-Identifier: GPL-3.0-only */
import type { ReactNode } from 'react';
import { RefreshCw } from 'lucide-react';
import { ContextHelp } from '../../components/ContextHelp';
import { useLocalization } from '../../localization';
import './RestoreMissingPokemonSection.css';

type Props = {
  title: string; label: string; searchLabel: string; search: string; onSearch: (value: string) => void;
  onRefresh: () => void; disabled: boolean; browseOnly?: boolean; visible: number; total: number; children: ReactNode;
};

export function RestorationBrowserControls({ title, label, searchLabel, search, onSearch, onRefresh, disabled, browseOnly, visible, total, children }: Props) {
  const { t } = useLocalization();
  return <div className="editor-record-context restoration-browser-controls">
    <input className="items-search" type="search" aria-label={searchLabel} placeholder={searchLabel}
      value={search} onChange={event => onSearch(event.currentTarget.value)} />
    <div className="editor-record-action-rail">
      <button className="secondary-button compact-button" type="button" onClick={onRefresh} disabled={disabled}>
        <RefreshCw size={16} aria-hidden="true" /> {t(browseOnly ? 'restoration.verifyFiles' : 'restoration.refresh')}</button>
      <ContextHelp label={title}>
        {children}
      </ContextHelp>
    </div>
    <span className="restoration-browser-count">{label} {visible} / {total}</span>
  </div>;
}
