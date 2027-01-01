/* SPDX-License-Identifier: GPL-3.0-only */
import { X } from 'lucide-react';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { NumberDraftInput } from '../../components/NumberDraftInput';
import { useMemo, useState } from 'react';
import type { ZaGiftWorkflow } from '../../bridge/zaGiftContracts';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { useLocalization } from '../../localization';
import {
  encodeCard, giftLanguages, giftRibbons, originLanguage, readName, setGiftRibbons, setOriginLanguage, writeName
} from './zaCards';

type Labels = Record<string, string>;
type Choices = ZaGiftWorkflow['choices'];

const nameSlots = giftLanguages.map(({ label }, value) => ({ value, label }));
const rows = [0, 1, 2, 3, 4, 5];
const options = (labels: Labels) => Object.entries(labels).map(([value, label]) => ({ value, label: label + ' (' + value + ')' }));

export function rewardSummary(card: DataView, choices: Choices) {
  const word = (offset: number) => card.getUint16(offset, true);
  switch (card.getUint8(17)) {
    case 1:
      return [choices.species[word(0x270)], choices.items[word(0x25e)]].filter(Boolean).join(' + ');
    case 2:
    case 3:
      return rows.map(i => (card.getUint8(17) === 3 ? 0x6c : 0x18) + 4 * i)
        .filter(at => word(at)).map(at => (choices.items[word(at)] ?? word(at)) + ' × ' + word(at + 2)).join(', ');
    case 4:
      return rows.map(i => card.getUint32(0x18 + 4 * i, true)).filter(key => key !== 0xffffffff)
        .map(key => choices.fashion[key]?.split(' ')[0] ?? key).join(', ');
    case 5:
      return card.getUint32(0x18, true).toLocaleString();
    default:
      return choices.titles[64];
  }
}

export function ZaGiftReward({ card, choices, disabled, imported, onChange, randomForm = false }: {
  card: DataView; choices: Choices; disabled: boolean; imported: boolean; randomForm?: boolean;
  onChange: (card: string, randomForm?: boolean) => void;
}) {
  const { t, translateLiteral: tr } = useLocalization();
  const kind = card.getUint8(17);
  const [slot, setSlot] = useState(1);
  const [editingMap, setEditingMap] = useState(false);
  const fixedOwner = card.getUint8(0x2a0) < 2;
  const ownerAt = 0x140 + slot * 28;
  const nicknameAt = 0x28 + slot * 28;
  const labels = useMemo(() => ({
    items: options(choices.items), species: options(choices.species), moves: options(choices.moves),
    outfits: kind === 4 ? options(choices.fashion) : [],
    locations: options(choices.locations), ribbons: options(choices.ribbons),
    balls: options(choices.items).filter(x => +x.value <= 26)
  }), [choices, kind]);
  const word = (offset: number) => card.getUint16(offset, true);
  const update = (action: (next: DataView) => void, rollForm = randomForm) => {
    const next = new DataView(card.buffer.slice(0));
    action(next);
    onChange(encodeCard(next), rollForm && next.getUint16(0x270, true) === 665);
  };
  const picker = (name: string, list: keyof typeof labels, at: number, required = false) => {
    const outfit = list === 'outfits';
    const empty = outfit ? 0xffffffff : 0;
    const value = outfit ? card.getUint32(at, true) : word(at);
    return <div className="za-gift-field"><span>{name}</span>
      <SearchableOptionInput ariaLabel={name} options={labels[list]} disabled={disabled}
        value={value === empty ? '' : String(value)} required={required} isFiniteCatalog localizeOptions={false}
        emptyOptionLabel={required ? undefined : t('customGifts.none')} onChange={raw => update(next => {
          const id = raw ? Number(raw) : empty;
          if (outfit) next.setUint32(at, id, true);
          else next.setUint16(at, id, true);
          if (list === 'species' && id !== value) next.setUint8(0x272, choices.forms[id]?.[0] ?? 0);
          if (kind === 2) next.setUint16(at + 2, id ? word(at + 2) || 1 : 0, true);
        })} />
    </div>;
  };
  const number = (name: string, at: number, min: number, max: number, inactive = false) => {
    const value = at === 0x18 && kind === 1 ? card.getUint32(at, true) % 1000000 :
      max > 65535 ? card.getUint32(at, true) : max > 255 ? word(at) : card.getUint8(at);
    return <label>{name}<NumberDraftInput key={at} integer min={min} max={max} disabled={disabled || inactive}
      value={inactive ? null : value} onChange={n => {
        update(next => {
          if (kind === 1 && at === 0x18) next.setUint32(at, next.getUint32(8, true) * 1000000 + n, true);
          else if (max > 65535) next.setUint32(at, n, true);
          else if (max > 255) next.setUint16(at, n, true);
          else next.setUint8(at, n);
          if (at === 0x274) next.setUint8(0x279, n);
        });
      }} /></label>;
  };
  const select = (name: string, at: number, values: number[], names: Record<number, string> = {}) =>
    <CatalogOptionInput site="za-gift-byte" label={name} showLabel
      value={card.getUint8(at)} disabled={disabled}
      options={[...new Set([...values, card.getUint8(at)])].map(n => ({ value: n, label: names[n] ?? String(n) }))}
      onChange={choiceValue => update(next => next.setUint8(at, Number(choiceValue)))} />;

  if (kind === 5) return <div className="za-gift-grid">{number(tr('Money'), 0x18, 1, 9999999)}</div>;
  if (kind === 2 || kind === 4) return <div className="za-gift-grid">
    {rows.map(i => <div key={i} className="za-gift-reward-row">
      {kind === 4 ? picker(tr('Clothing') + ' ' + (i + 1), 'outfits', 0x18 + 4 * i) : <>
        {picker(tr('Item') + ' ' + (i + 1), 'items', 0x18 + 4 * i)}
        {number(tr('Quantity'), 0x1a + 4 * i, 1, 999, !word(0x18 + 4 * i))}
      </>}
    </div>)}
  </div>;
  if (kind !== 1) return null;
  const species = word(0x270);
  const origins = giftLanguages.map((_, i) => originLanguage(card, i));
  const origin = editingMap && !disabled ? 'custom'
    : origins.every((id, i) => id === giftLanguages[i].value) ? 'player'
    : origins.every(id => id === origins[0]) ? origins[0] : 'custom';
  const ribbons = giftRibbons(card);
  function setRibbons(ids: number[]) {
    update(next => setGiftRibbons(next, ids));
  }
  const marker = rows.map(i => card.getUint8(0x29a + i)).find(v => v >= 252 && v <= 254);
  const randomSize = word(0x2ac) === 256;
  return <>
    <div className="za-gift-grid">
      {picker(tr('Pokemon'), 'species', 0x270, true)}
      <CatalogOptionInput site="za-gift-form" label={tr('Form')} showLabel disabled={disabled}
        options={[...(species === 665 ? [{ value: 'random', label: tr('Random') }] : []),
          ...(choices.forms[species] ?? [0]).map(value => ({ value, label: String(value) }))]}
        value={randomForm ? 'random' : card.getUint8(0x272)}
        onChange={value => value === 'random' ? onChange(encodeCard(card), true)
          : update(next => next.setUint8(0x272, +value), false)} />
      {number(tr('Level'), 0x274, 1, 100)}
      {picker(tr('Ball'), 'balls', 0x25c, true)}
      {picker(tr('Held item'), 'items', 0x25e)}
      {select(tr('Gender'), 0x273, [0, 1, 2, 3], [tr('Male'), tr('Female'), tr('Genderless'), tr('Random')])}
      {select(tr('Nature'), 0x276, [255, ...choices.natures.keys()], { ...choices.natures, 255: tr('Random') })}
      {select(tr('Ability'), 0x277, [0, 1, 2, 3, 4],
        ['1', '2', tr('Hidden'), '1 / 2', '1 / 2 / ' + tr('Hidden')])}
      {select(tr('Shiny'), 0x278, [0, 1, 2, 3], [tr('Never'), tr('Random'), tr('Always') + ' ★', tr('Always') + ' ◇', tr('Fixed')])}
      {select(tr('Alpha'), 0x2ae, [0, 1], [tr('No'), tr('Yes')])}
      <CatalogOptionInput site="za-gift-scale" label={tr('Scale')} showLabel disabled={disabled}
        value={randomSize ? 'random' : 'fixed'}
        options={[{ value: 'fixed', label: tr('Fixed') }, { value: 'random', label: tr('Random') }]}
        onChange={value => update(next => next.setUint16(0x2ac, value === 'random' ? 256 : randomSize ? 128 : word(0x2ac), true))} />
      {!randomSize && <label>{t('zaGifts.fixedScale')}<NumberDraftInput integer min={0} max={255} disabled={disabled}
        value={word(0x2ac)} onChange={value => update(next => next.setUint16(0x2ac, value, true))} /></label>}
    </div>
    {randomForm && <p className="za-gift-gate">{t('zaGifts.rollHelp')}</p>}
    <div className="za-gift-grid">
      {picker(t('zaGifts.location'), 'locations', 0x25a, true)}
      {number(tr('Met level'), 0x279, 1, 100)}
      <CatalogOptionInput site="za-gift-origin" label={t('zaGifts.originLanguage')} showLabel
        disabled={disabled} value={origin}
        options={[{ value: 'player', label: t('zaGifts.matchPlayer') }, { value: 'custom', label: t('zaGifts.perLanguage') },
          ...giftLanguages.map(language => ({ ...language, groupLabel: tr('Fixed') }))]}
        onChange={value => {
          setEditingMap(value === 'custom');
          if (value !== 'custom') update(next => giftLanguages.forEach((language, i) =>
            setOriginLanguage(next, i, value === 'player' ? language.value : +value)));
        }} />
    </div>
    {origin === 'custom' && <div className="za-gift-grid za-gift-origins">
      <p>{t('zaGifts.originHelp')}</p>
      {giftLanguages.map(({ label, value }, i) => <CatalogOptionInput key={value} site="za-gift-origin-row"
        label={label} showLabel value={origins[i]} options={giftLanguages} disabled={disabled}
        onChange={id => {
          setEditingMap(true);
          update(next => setOriginLanguage(next, i, +id));
        }} />)}
    </div>}
    <div className="za-gift-grid">{[0, 1, 2, 3].map(i => <div key={i}>{picker(tr('Move') + ' ' + (i + 1), 'moves', 0x260 + i * 2)}</div>)}</div>
    <details className="za-gift-ribbons"><summary>{t('zaGifts.ribbons')} ({imported ? 0 : ribbons.length}/32)</summary>
      {imported && ribbons.length > 0 ? <p>{t('zaGifts.ignoredRibbons', {
        ribbons: ribbons.map(id => choices.ribbons[id] ?? '#' + id).join(', ')
      })}</p> : <>
        <CatalogOptionInput site="za-gift-ribbon" key={ribbons.join(',')} label={t('zaGifts.addRibbon')} showLabel
          value="" disabled={disabled || ribbons.length >= 32}
          options={labels.ribbons.filter(x => !ribbons.includes(+x.value))}
          onChange={value => { if (value && !ribbons.includes(+value)) setRibbons([...ribbons, +value]); }} />
        <div className="za-gift-tags">
          {ribbons.map((id, i) => <button key={i} type="button" className="secondary-button compact-button"
            aria-label={t('zaGifts.removeRibbon', { name: choices.ribbons[id] ?? String(id) })} disabled={disabled}
            onClick={() => setRibbons(ribbons.filter((_, index) => i !== index))}>
            {choices.ribbons[id] ?? '#' + id}<X size={15} aria-hidden />
          </button>)}
        </div>
      </>}
    </details>
    <details><summary>{t('zaGifts.names')}</summary>
      <div className="za-gift-grid">
        <CatalogOptionInput site="za-gift-language" label={t('zaGifts.namesFor')} showLabel
          value={slot} options={nameSlots}
          onChange={choiceValue => setSlot(+choiceValue)} />
        <label>{tr('Nickname')}<input maxLength={12} disabled={disabled} value={readName(card, nicknameAt)}
          onChange={e => update(next => writeName(next, nicknameAt, e.target.value))} /></label>
        <CatalogOptionInput site="za-gift-owner" label={tr('Original trainer')} showLabel
          value={card.getUint8(0x2a0)} disabled={disabled}
          options={[{ value: 3, label: tr('Player') }, { value: 0, label: tr('Male') }, { value: 1, label: tr('Female') },
            ...(card.getUint8(0x2a0) === 2 ? [{ value: 2, label: tr('Player') + ' (2)' }] : [])]}
          onChange={choiceValue => update(next => {
            const gender = +choiceValue;
            next.setUint8(0x2a0, gender);
            if (gender < 2 && !fixedOwner) next.setUint32(0x18, next.getUint32(8, true) * 1000000, true);
            if (gender >= 2) {
              next.setUint32(0x18, 0, true);
              for (let i = 0; i < giftLanguages.length; ++i) writeName(next, 0x140 + 28 * i, '');
            }
          })} />
        {fixedOwner && <>
          <label>{tr('Trainer name')}<input maxLength={12} disabled={disabled} value={readName(card, ownerAt)}
            onChange={e => update(next => writeName(next, ownerAt, e.target.value))} /></label>
          {number(tr('Trainer ID'), 0x18, 0, 999999)}
        </>}
        <button type="button" className="secondary-button compact-button" disabled={disabled}
          onClick={() => update(next => {
            for (let i = 0; i < giftLanguages.length; i++) {
              writeName(next, 0x28 + 28 * i, readName(card, nicknameAt));
              if (fixedOwner) writeName(next, 0x140 + 28 * i, readName(card, ownerAt));
            }
          })}>{t('zaGifts.copyNames')}</button>
      </div>
      <p>{t('zaGifts.namesHelp')}</p>
    </details>
    <details><summary>{tr('Stats')} / {tr('Relearn moves')}</summary>
      <div className="za-gift-iv">
        <CatalogOptionInput site="za-gift-perfect" label={t('zaGifts.ivMode')} showLabel disabled={disabled}
          value={marker ?? 0} options={[{ value: 0, label: t('zaGifts.byStat') },
            ...[1, 2, 3].map(count => ({ value: 251 + count, label: t('zaGifts.perfect', { count }) }))]}
          onChange={value => update(next => {
            if (+value === (marker ?? 0)) return;
            new Uint8Array(next.buffer, 0x29a, 6).fill(255);
            if (+value) next.setUint8(0x29a, +value);
          })} />
        <p>{t('zaGifts.ivHelp')}</p>
      </div>
      <div className="za-gift-grid">
        {['HP', 'Attack', 'Defense', 'Speed', 'Sp. Atk', 'Sp. Def'].map((stat, i) => <div key={stat}>
          {!marker && select(tr(stat) + ' IV', 0x29a + i, [255, ...Array.from({ length: 32 }, (_, n) => n)], { 255: tr('Random') })}
          {number(tr(stat) + ' EV', 0x2a1 + i, 0, 252)}
        </div>)}
      </div>
      <div className="za-gift-grid">
        {[0, 1, 2, 3].map(i => <div key={i}>{picker(tr('Relearn moves') + ' ' + (i + 1), 'moves', 0x268 + i * 2)}</div>)}
      </div>
    </details>
  </>;
}
