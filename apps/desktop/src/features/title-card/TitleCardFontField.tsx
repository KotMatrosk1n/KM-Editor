/* SPDX-License-Identifier: GPL-3.0-only */

import { useEffect, useId, useMemo, useState } from 'react';
import { FieldLabel } from '../../components/FieldLabel';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { useLocalization } from '../../localization';
import { prepareTitleCardFonts, titleCardFontOptions } from './titleCardFaces';

type Props = {
  value: string;
  changed: boolean;
  disabled: boolean;
  invalid: boolean;
  missing: string;
  onChange: (id: string) => void;
};

export function TitleCardFontField({ value, changed, disabled, invalid, missing, onChange }: Props) {
  const id = useId();
  const { t } = useLocalization();
  const [system, setSystem] = useState<'pending' | 'ready' | 'failed'>('pending');
  useEffect(() => {
    let active = true;
    void prepareTitleCardFonts().then(() => {
      if (active) setSystem('ready');
    }, () => {
      if (active) setSystem('failed');
    });
    return () => { active = false; };
  }, []);
  const options = useMemo(() => {
    const { bundled, installed, imported } = titleCardFontOptions();
    const list = [
      { value: 'original', label: t('titleCard.originalFont') },
      ...bundled.map(item => ({ ...item, groupLabel: t('titleCard.bundled') })),
      ...imported.map(item => ({ ...item, groupLabel: t('titleCard.imported') })),
      ...installed.map(item => ({ ...item, groupLabel: t('titleCard.installed') }))
    ];
    if (!list.some(item => item.value === value)) {
      list.push({ value, label: value.startsWith('system:') ? value.slice(7) : t('titleCard.imported') });
    }
    return list;
  }, [invalid, system, t, value]);
  const warning = missing ? t('titleCard.missingGlyphs', { characters: missing })
    : system === 'failed' ? t('titleCard.systemFailed') : null;
  return (
    <div className={'path-field editable-field-control title-card-text'
      + (invalid ? ' editable-field-invalid' : changed ? ' editable-field-changed' : '')}>
      <FieldLabel htmlFor={id} label={t('titleCard.font')} />
      <SearchableOptionInput ariaLabel={t('titleCard.font')} id={id} isFiniteCatalog localizeOptions={false}
        ariaInvalid={invalid || undefined} ariaDescribedBy={warning ? id + '-warning' : undefined}
        disabled={disabled} options={options} value={value} onChange={onChange} />
      {warning ? <small role="status" className="title-card-warning" id={id + '-warning'}>{warning}</small> : null}
    </div>
  );
}
