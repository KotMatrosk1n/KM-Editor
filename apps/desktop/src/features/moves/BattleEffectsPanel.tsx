/* SPDX-License-Identifier: GPL-3.0-only */

import { useState } from 'react';
import { Dices, Globe, RotateCcw, Sparkles, Sun, Undo2, Wind, Zap } from 'lucide-react';
import type { EditSession, MovesWorkflow } from '../../bridge/contracts';
import { useLocalization } from '../../localization';
import {
  abilityRules, battleDomain, battleLabel, battleValue, isAbilityRule, loadedDiceId, moveRuleInfo, typeNames, weatherNames,
  type AbilityRule, type BattleRule, type MoveRuleKey, type SelfConfusionRule
} from './battleEffects';
import './battleEffects.css';

type EditProps = {
  session: EditSession | null;
  busy: boolean;
  onStage: (key: BattleRule, value: string) => void;
};

type Props = EditProps & { workflow: MovesWorkflow };

function Amount({ label, min, value, change }: {
  label: string; min: number; value: number; change: (value: number) => void;
}) {
  const [draft, setDraft] = useState(String(value));
  const valid = /^\d+$/.test(draft) && Number(draft) >= min && Number(draft) <= 100;
  return <label className="battle-amount">{label}
    <input aria-invalid={!valid} inputMode="numeric" type="number" min={min} max={100} value={draft}
      onChange={e => setDraft(e.target.value)}
      onKeyDown={e => {
        if (e.key === 'Enter') { e.preventDefault(); e.currentTarget.blur(); }
        if (e.key === 'Escape') setDraft(String(value));
      }}
      onBlur={() => {
        if (valid && Number(draft) !== value) change(Number(draft));
        setDraft(String(value));
      }} />
    {!valid && <small role="alert">{min}…100</small>}
  </label>;
}

function Choices({ names, mask, change, allowEmpty = false }: {
  names: string[]; mask: number; change: (mask: number) => void; allowEmpty?: boolean;
}) {
  const { translateLiteral: tr } = useLocalization();
  const all = (1 << names.length) - 1;
  return <div className="battle-actions battle-choices">
    {names.map((name, index) => {
      const bit = 1 << index;
      return <button type="button" key={name} className="secondary-button compact-button"
        aria-pressed={!!(mask & bit)} disabled={!allowEmpty && mask === bit}
        onClick={() => change(mask ^ bit)}>{tr(name)}</button>;
    })}
    <button className="secondary-button compact-button" type="button" disabled={mask === all}
      onClick={() => change(all)}>{tr('All')}</button>
  </div>;
}

function BattleControl({ field, baseline, original, session, busy, onStage, accuracy, galar = false }: EditProps & {
  field: BattleRule; baseline: string; original: string; accuracy?: number; galar?: boolean;
}) {
  const { translateLiteral: tr } = useLocalization();
  const pending = session?.pendingEdits.find(edit => edit.domain === battleDomain && edit.field === field);
  const value = pending?.newValue ?? baseline;
  const change = (next: string) => { if (value !== next) onStage(field, next); };
  const rule = moveRuleInfo(field)?.rule;
  const power = rule === 'weatherPower';
  const mask = Number(value) >> 8;
  const amount = Number(value) & 255;
  const bonus = amount || (power ? 50 : 10);
  const toggleLabel = field === 'loadedDice' ? 'Five hits'
    : field === 'petalDanceConfusion' ? 'Confuse the user after Petal Dance.'
    : field === 'outrageConfusion' ? 'Confuse the user after Outrage.'
    : 'Boost this attack by 50% with Mega Launcher.';
  return <fieldset className="battle-rule" disabled={!session || busy} data-staged={!!pending}>
    {isAbilityRule(field) ? <>
      <p>{tr(abilityRules[field][2])}</p>
      {field === 'sereneGrace' ?
        <div className="battle-actions">{['1', '2', '3'].map(n =>
          <button type="button" key={n} className="secondary-button compact-button" aria-pressed={value === n}
            onClick={() => change(n)}>{n}×</button>)}<small>30% → {30 * Number(value)}%</small></div>
        : <Amount key={field + value} label={tr('Chance (%)')} value={Number(value)} min={0} change={n => change(String(n))} />}
    </> : field.startsWith('itemTypes.') ? <>
      <legend>{tr('Boosted types')}</legend>
      <Choices names={galar ? typeNames.slice(0, 18) : typeNames} mask={Number(value)}
        change={next => change(String(next))} />
    </> : power || rule === 'weatherAccuracy' ? <>
      <legend>{power ? <Sun aria-hidden size={15} /> : <Wind aria-hidden size={15} />} {tr(battleLabel(field))}</legend>
      <Choices names={weatherNames(galar)} mask={mask} allowEmpty
        change={next => change(String(next ? (next << 8) | bonus : 0))} />
      {mask ? <div className="battle-actions">
        <Amount key={field + value} label={tr(power ? 'Boost (%)' : 'Points')} value={amount} min={0}
          change={n => change(String(n ? (mask << 8) | n : 0))} />
        <small>{power ? '0 = ' + tr('Off') : accuracy + ' → ' + Math.min(100, (accuracy ?? 0) + amount)}</small>
      </div> : <small>{tr('Select one or more weather conditions.')}</small>}
    </> : <>
      {field === 'loadedDice' && <>
        <legend><Dices aria-hidden size={15} /> {tr('Loaded Dice')}</legend>
        <p>{tr('Use five hits for eligible multi-hit moves. The battle can still end early.')}</p>
      </>}
      {rule === 'megaLauncher' && <legend><Zap aria-hidden size={15} /> {tr('Mega Launcher')}</legend>}
      <label><input type="checkbox" checked={value === '1'} onChange={event => change(event.target.checked ? '1' : '0')} />
        {tr(toggleLabel)}
      </label>
    </>}
    <div className="battle-footer">
      <button type="button" disabled={value === original} onClick={() => change(original)}>
        <RotateCcw size={13} />{tr('Default')} · {battleValue(field, original, tr)}
      </button>
      {pending && <button type="button" onClick={() => change(baseline)}><Undo2 size={14} />{tr('Undo')}</button>}
    </div>
  </fieldset>;
}

export function ItemBattleControl({ id, settings, error, ...props }: EditProps & {
  id: number; settings?: Record<string, string>; error?: string;
}) {
  const { translateLiteral: tr } = useLocalization();
  if (error) return <p role="status">{tr(error)}</p>;
  const field: BattleRule = id === loadedDiceId ? 'loadedDice' : `itemTypes.${id}`;
  const original = field === 'loadedDice' ? '0' : settings?.[`defaultTypes.${id}`];
  if (!settings?.[field] || !original) return null;
  return <div className="battle-effects item-battle-control">
    <BattleControl {...props} field={field} baseline={settings[field]} original={original} galar={!settings.loadedDice} />
  </div>;
}

export function MoveBattleControl({ field, workflow, accuracy, ...props }: Props & {
  field: SelfConfusionRule | MoveRuleKey; accuracy?: number;
}) {
  const { translateLiteral: tr } = useLocalization();
  if (workflow.battleEffectsError) return <p role="status">{tr(workflow.battleEffectsError)}</p>;
  const info = moveRuleInfo(field);
  return <div className={info ? 'battle-effects move-bonus' : 'battle-effects move-self-confusion'}>
    <BattleControl {...props} field={field} accuracy={accuracy} galar={!workflow.battleEffects?.loadedDice}
      baseline={workflow.battleEffects?.[field] ?? '0'} original={info?.original ?? '1'} />
  </div>;
}

export function AbilityEffectsPanel({ workflow, initialAbility, ...props }: Props & { initialAbility?: AbilityRule }) {
  const { translateLiteral: tr } = useLocalization();
  const [choice, setChoice] = useState<AbilityRule>(initialAbility ?? 'flameBody');
  const settings = workflow.battleEffects;
  if (workflow.battleEffectsError) return <p role="status">{tr(workflow.battleEffectsError)}</p>;
  if (!settings) return null;
  const staged = new Map(props.session?.pendingEdits
    .filter(edit => edit.domain === battleDomain && isAbilityRule(edit.field ?? ''))
    .map(edit => [edit.field, edit.newValue]));
  const abilities = Object.keys(abilityRules).filter(isAbilityRule).filter(key => settings[key] !== undefined)
    .map(key => ({
      key,
      name: tr(key === 'static' ? 'Static (ability)' : abilityRules[key][0]),
      value: staged.get(key) ?? settings[key]
    }))
    .sort((a, b) => a.name.localeCompare(b.name));
  const selected = abilities.some(a => a.key === choice) ? choice : abilities[0]?.key;
  if (!selected) return null;
  return <div className="battle-effects ability-effects" aria-busy={props.busy}>
    <div className="battle-scope">
      <Globe size={15} aria-hidden />
      <span>{tr('These settings apply across the game.')}</span>
      {staged.size > 0 && <strong>{tr('Pending changes')} ({staged.size})</strong>}
    </div>
    {!props.session && <p>{tr('Start editing Moves to change battle effects.')}</p>}
    <label><Sparkles size={15} aria-hidden /> {tr('Ability')}
      <select aria-label={tr('Ability')} value={selected} onChange={event => setChoice(event.target.value as AbilityRule)}>
        {abilities.map(({ key, name, value }) => <option key={key} value={key}>
          {name} ({battleValue(key, value, tr)}){value !== abilityRules[key][1] ? ' *' : ''}
        </option>)}
      </select>
    </label>
    <BattleControl {...props} key={selected} field={selected} baseline={settings[selected]} original={abilityRules[selected][1]} />
  </div>;
}
