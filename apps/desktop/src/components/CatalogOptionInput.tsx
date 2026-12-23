/* SPDX-License-Identifier: GPL-3.0-only */
import { useId } from 'react';
import { SearchableOptionInput, type SearchableOptionInputOption } from './SearchableOptionInput';

type CatalogOptionProps = {
  label: string;
  showLabel?: boolean;
  className?: string;
  site: string;
  disabled?: boolean;
  value: string | number;
  options: readonly SearchableOptionInputOption[];
  emptyOptionLabel?: string;
  onChange: (value: string) => void;
  onFocus?: () => void;
};

/** A finite picker for game data and labels already translated by the editor. */
export function CatalogOptionInput({
  label, showLabel, className, site, disabled = false, value, options, emptyOptionLabel, onChange, onFocus
}: CatalogOptionProps) {
  const id = useId();
  const picker = <SearchableOptionInput
    id={id}
    ariaLabel={label}
    className={showLabel ? undefined : className}
    data-km-source-site={site}
    disabled={disabled}
    isFiniteCatalog
    localizeOptions={false}
    virtualize={options.length > 500}
    menuMinimumWidth={240}
    emptyOptionLabel={emptyOptionLabel}
    options={options}
    value={String(value)}
    onChange={onChange}
    onFocus={onFocus}
  />;
  return showLabel ? (
    <div className={className ? `catalog-field ${className}` : 'catalog-field'}>
      <label htmlFor={id}>{label}</label>
      {picker}
    </div>
  ) : picker;
}
