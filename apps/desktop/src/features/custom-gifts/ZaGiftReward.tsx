/* SPDX-License-Identifier: GPL-3.0-only */
import { useMemo, useState } from 'react';
import type { ZaGiftWorkflow } from '../../bridge/zaGiftContracts';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { useLocalization } from '../../localization';
import { encodeCard, readName, writeName } from './zaCards';

type Labels = Record<string, string>;
type Choices = ZaGiftWorkflow['choices'];

const languages = ['日本語', 'English', 'Français', 'Italiano', 'Deutsch', 'Español', '한국어', '简体中文', '繁體中文', 'Español (LATAM)'];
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

export function ZaGiftReward({ card, choices, disabled, onChange }: {
  card: DataView; choices: Choices; disabled: boolean; onChange: (card: string) => void;
}) {
  const { t, translateLiteral: tr } = useLocalization();
  const kind = card.getUint8(17);
  const [cleared, setCleared] = useState<number | null>(null);
  const [slot, setSlot] = useState(1);
  const fixedOwner = card.getUint8(0x2a0) < 2;
  const ownerAt = 0x140 + slot * 28;
  const nicknameAt = 0x28 + slot * 28;
  const labels = useMemo(() => ({
    items: options(choices.items), species: options(choices.species), moves: options(choices.moves),
    outfits: kind === 4 ? options(choices.fashion) : [],
    balls: options(choices.items).filter(x => +x.value <= 26)
  }), [choices, kind]);
  const word = (offset: number) => card.getUint16(offset, true);
  const update = (action: (next: DataView) => void) => {
    const next = new DataView(card.buffer.slice(0));
    action(next);
    onChange(encodeCard(next));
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
          if (list === 'species') next.setUint8(0x272, choices.forms[id]?.[0] ?? 0);
          if (kind === 2) next.setUint16(at + 2, id ? word(at + 2) || 1 : 0, true);
        })} />
    </div>;
  };
  const number = (name: string, at: number, min: number, max: number, inactive = false) => {
    const value = at === 0x18 && kind === 1 ? card.getUint32(at, true) % 1000000 :
      max > 65535 ? card.getUint32(at, true) : max > 255 ? word(at) : card.getUint8(at);
    return <label>{name}<input type="number" min={min} max={max} disabled={disabled || inactive}
      value={inactive || cleared === at ? '' : value} onBlur={() => setCleared(null)} onChange={e => {
        if (!e.target.value) { setCleared(at); return; }
        setCleared(null);
        const n = Math.min(max, Math.max(min, Math.trunc(Number(e.target.value))));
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
    <label>{name}<select disabled={disabled} value={card.getUint8(at)}
      onChange={e => update(next => next.setUint8(at, Number(e.target.value)))}>
      {[...new Set([...values, card.getUint8(at)])].map(n => <option value={n} key={n}>{names[n] ?? n}</option>)}
    </select></label>;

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
  return <>
    <div className="za-gift-grid">
      {picker(tr('Pokemon'), 'species', 0x270, true)}
      {select(tr('Form'), 0x272, choices.forms[word(0x270)] ?? [0])}
      {number(tr('Level'), 0x274, 1, 100)}
      {picker(tr('Ball'), 'balls', 0x25c, true)}
      {picker(tr('Held item'), 'items', 0x25e)}
      {select(tr('Gender'), 0x273, [0, 1, 2, 3], [tr('Male'), tr('Female'), tr('Genderless'), tr('Random')])}
      {select(tr('Nature'), 0x276, [255, ...choices.natures.keys()], { ...choices.natures, 255: tr('Random') })}
      {select(tr('Ability'), 0x277, [0, 1, 2, 3, 4],
        ['1', '2', tr('Hidden'), '1 / 2', '1 / 2 / ' + tr('Hidden')])}
      {select(tr('Shiny'), 0x278, [0, 1, 2, 3], [tr('Never'), tr('Random'), tr('Always') + ' ★', tr('Always') + ' ◇', tr('Fixed')])}
      {select(tr('Alpha'), 0x2ae, [0, 1], [tr('No'), tr('Yes')])}
      {number(tr('Scale'), 0x2ac, 0, 256)}
      {number(tr('Met level'), 0x279, 1, 100)}
    </div>
    <div className="za-gift-grid">{[0, 1, 2, 3].map(i => <div key={i}>{picker(tr('Move') + ' ' + (i + 1), 'moves', 0x260 + i * 2)}</div>)}</div>
    <details><summary>{t('zaGifts.names')}</summary>
      <div className="za-gift-grid">
        <label>{tr('Language')}<select value={slot} onChange={e => setSlot(+e.target.value)}>
          {languages.map((language, i) => <option value={i} key={i}>{language}</option>)}
        </select></label>
        <label>{tr('Nickname')}<input maxLength={12} disabled={disabled} value={readName(card, nicknameAt)}
          onChange={e => update(next => writeName(next, nicknameAt, e.target.value))} /></label>
        <label>{tr('Original trainer')}<select value={card.getUint8(0x2a0)} disabled={disabled}
          onChange={e => update(next => {
            const gender = +e.target.value;
            next.setUint8(0x2a0, gender);
            if (gender < 2 && !fixedOwner) next.setUint32(0x18, next.getUint32(8, true) * 1000000, true);
            if (gender >= 2) {
              next.setUint32(0x18, 0, true);
              for (let i = 0; i < 10; ++i) {
                writeName(next, 0x140 + 28 * i, '');
                next.setUint8(0x15a + 28 * i, 0);
              }
            }
          })}>
          <option value={3}>{tr('Player')}</option>
          <option value={0}>{tr('Male')}</option><option value={1}>{tr('Female')}</option>
          {card.getUint8(0x2a0) === 2 && <option value={2}>{tr('Player')} (2)</option>}
        </select></label>
        {fixedOwner && <>
          <label>{tr('Trainer name')}<input maxLength={12} disabled={disabled} value={readName(card, ownerAt)}
            onChange={e => update(next => writeName(next, ownerAt, e.target.value))} /></label>
          {number(tr('Trainer ID'), 0x18, 0, 999999)}
        </>}
        <button type="button" className="secondary-button compact-button" disabled={disabled}
          onClick={() => update(next => {
            for (let i = 0; i < 10; i++) {
              writeName(next, 0x28 + 28 * i, readName(card, nicknameAt));
              if (fixedOwner) writeName(next, 0x140 + 28 * i, readName(card, ownerAt));
            }
          })}>{t('zaGifts.copyNames')}</button>
      </div>
      <p>{t('zaGifts.namesHelp')}</p>
    </details>
    <details><summary>{tr('Stats')} / {tr('Relearn moves')}</summary>
      <div className="za-gift-grid">
        {['HP', 'Attack', 'Defense', 'Speed', 'Sp. Atk', 'Sp. Def'].map((stat, i) => <div key={stat}>
          {select(tr(stat) + ' IV', 0x29a + i, [255, ...Array.from({ length: 32 }, (_, n) => n)], { 255: tr('Random'), 252: '1 × 31', 253: '2 × 31', 254: '3 × 31' })}
          {number(tr(stat) + ' EV', 0x2a1 + i, 0, 252)}
        </div>)}
        {[0, 1, 2, 3].map(i => <div key={i}>{picker(tr('Relearn moves') + ' ' + (i + 1), 'moves', 0x268 + i * 2)}</div>)}
      </div>
    </details>
  </>;
}
