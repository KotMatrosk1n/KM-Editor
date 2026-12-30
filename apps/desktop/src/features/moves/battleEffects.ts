/* SPDX-License-Identifier: GPL-3.0-only */

import type { EditSession, MoveRecord } from '../../bridge/contracts';

export const battleDomain = 'workflow.battleEffects';
export const battleEditor = (field?: string | null) => battleItemId(field) !== undefined ? 'items' : 'moves';

// All battle rules write to the same file, but belong to their respective editors.
export function pendingEditorDomain(edit: Pick<EditSession['pendingEdits'][number], 'domain' | 'field'>) {
  return edit.domain === battleDomain ? `workflow.${battleEditor(edit.field)}` : edit.domain;
}

export const abilityChances = {
  stench: ['Stench', '10', 'Make the target flinch on eligible hits.'],
  static: ['Static', '30', 'Paralyze the attacker on contact.'],
  effectSpore: ['Effect Spore', '30', 'Inflict a random status on contact.'],
  poisonPoint: ['Poison Point', '30', 'Poison the attacker on contact.'],
  flameBody: ['Flame Body', '30', 'Burn chance after contact.'],
  cuteCharm: ['Cute Charm', '30', 'Infatuate an eligible attacker on contact.'],
  shedSkin: ['Shed Skin', '33', 'Cure the user’s status at the end of a turn.'],
  cursedBody: ['Cursed Body', '30', 'Disable the move that hit the user.'],
  healer: ['Healer', '30', 'Cure an adjacent ally’s status at turn end.'],
  harvest: ['Harvest', '50', 'Recover a used Berry. Guaranteed in sunlight.'],
  poisonTouch: ['Poison Touch', '30', 'Poison the target when making contact.'],
  quickDraw: ['Quick Draw', '30', 'Act first within the same priority bracket.'],
  toxicChain: ['Toxic Chain', '30', 'Badly poison the target on hit.'],
} as const;
export type AbilityChance = keyof typeof abilityChances;
export const isAbilityChance = (key: string): key is AbilityChance => Object.hasOwn(abilityChances, key);

export const loadedDiceId = 1886;
export function battleItemId(field?: string | null) {
  if (field === 'loadedDice') return loadedDiceId;
  if (field?.startsWith('itemTypes.')) return Number(field.slice(10));
  return undefined;
}

export function weatherNames(galar: boolean) {
  const names = ['Sunlight', 'Rain', galar ? 'Hail' : 'Snow', 'Sandstorm', 'Heavy rain', 'Harsh sunlight', 'Strong winds'];
  return galar ? [...names, 'Snow'] : names;
}

export const typeNames = [
  'Normal', 'Fighting', 'Flying', 'Poison', 'Ground', 'Rock', 'Bug', 'Ghost', 'Steel',
  'Fire', 'Water', 'Grass', 'Electric', 'Psychic', 'Ice', 'Dragon', 'Dark', 'Fairy', 'Stellar'
];
const standardLauncher = new Set([352, 396, 399, 406, 618, 805]);
const moveRules = {
  weatherPower: 'Weather power',
  weatherAccuracy: 'Weather accuracy',
  megaLauncher: 'Mega Launcher'
} as const;
export const abilityRules = {
  ...abilityChances,
  sereneGrace: ['Serene Grace', '2', 'Multiply eligible secondary effect chances.']
} as const;
export type AbilityRule = keyof typeof abilityRules;
export const isAbilityRule = (key: string): key is AbilityRule => Object.hasOwn(abilityRules, key);
const fixedRules = {
  ...abilityRules,
  loadedDice: ['Loaded Dice', '0'],
  petalDanceConfusion: ['Petal Dance', '1'],
  outrageConfusion: ['Outrage', '1']
} as const;
export type MoveRule = keyof typeof moveRules;
export type MoveRuleKey = `${MoveRule}.${number}`;
export type BattleRule = keyof typeof fixedRules | MoveRuleKey | `itemTypes.${number}`;
export type SelfConfusionRule = 'petalDanceConfusion' | 'outrageConfusion';
export const selfConfusionByMove = new Map<number, SelfConfusionRule>([
  [80, 'petalDanceConfusion'],
  [200, 'outrageConfusion']
]);
export const hasBattleEffects = (session: EditSession | null) =>
  session?.pendingEdits.some(edit => edit.domain === battleDomain) ?? false;

export function moveRuleInfo(field: string) {
  const [name, id] = field.split('.');
  if (!Object.hasOwn(moveRules, name) || !id) return undefined;
  const rule = name as MoveRule;
  const moveId = Number(id);
  return { rule, moveId, label: moveRules[rule], original: rule === 'megaLauncher' && standardLauncher.has(moveId) ? '1' : '0' };
}

type PendingTarget =
  | { section: 'items'; id: number; sectionId: 'itemData' }
  | { section: 'moves'; id: number | null; sectionId?: string; ability?: AbilityRule };

export function pendingBattleTarget(edit: Pick<EditSession['pendingEdits'][number], 'domain' | 'field' | 'recordId'>): PendingTarget | undefined {
  const key = edit.field ?? '';
  if (edit.domain === battleDomain) {
    const item = battleItemId(key);
    if (item !== undefined) return { section: 'items', id: item, sectionId: 'itemData' };
    if (isAbilityRule(key)) return { section: 'moves', id: null, sectionId: 'battleEffects', ability: key };
    const id = moveRuleInfo(key)?.moveId ?? [...selfConfusionByMove].find(([, field]) => field === key)?.[0];
    if (id) return { section: 'moves', id, sectionId: 'effects' };
    return undefined;
  }
  const id = Number(edit.recordId);
  if (!Number.isInteger(id) || id <= 0) return undefined;
  if (edit.domain === 'workflow.items') return { section: 'items', id, sectionId: 'itemData' };
  if (edit.domain === 'workflow.moves') return { section: 'moves', id };
  return undefined;
}

export function battleLabel(field: BattleRule) {
  if (field.startsWith('itemTypes.')) return 'Boosted types';
  return moveRuleInfo(field)?.label ?? fixedRules[field as keyof typeof fixedRules]?.[0] ?? field;
}

export function battleBaseline(key: BattleRule, settings?: Record<string, string>, items?: Record<string, string>) {
  if (battleEditor(key) === 'items') return items?.[key];
  return settings?.[key] ?? (settings && moveRuleInfo(key) ? '0' : undefined);
}

export function battleValue(key: string, value: string, translate = (text: string) => text, galar = false) {
  const selected = (names: string[], mask: number) =>
    names.filter((_, index) => mask & (1 << index)).map(name => translate(name)).join(', ');
  if (key.startsWith('itemTypes.')) return selected(typeNames, Number(value));
  if (isAbilityChance(key)) return value + '%';
  switch (moveRuleInfo(key)?.rule ?? key) {
    case 'weatherPower':
    case 'weatherAccuracy': {
      if (value === '0') return translate('Off');
      const unit = key.startsWith('weatherPower.') ? '%' : ' ' + translate('Points');
      return '+' + (Number(value) & 255) + unit + ' · ' + selected(weatherNames(galar), Number(value) >> 8);
    }
    case 'megaLauncher': return translate(value === '1' ? 'Enabled' : 'Disabled');
    case 'sereneGrace': return value + '×';
    case 'loadedDice': return translate(value === '1' ? 'Five hits' : 'Normal');
    default: return translate(value === '1' ? 'Self-confusion' : 'No self-confusion');
  }
}

export function stageBattleRule(session: EditSession, key: BattleRule, value: string, baseline: string, galar = false) {
  const pendingEdits = session.pendingEdits.filter(edit => edit.domain !== battleDomain || edit.field !== key);
  if (value !== baseline) {
    const id = moveRuleInfo(key)?.moveId ?? battleItemId(key);
    pendingEdits.push({
      domain: battleDomain, field: key, recordId: key, newValue: value,
      sources: [{ layer: 'base', relativePath: 'exefs/main' }],
      summary: (id ? '#' + id + ' · ' : '') + battleLabel(key) + ' · ' + battleValue(key, value, undefined, galar)
    });
  }
  return { ...session, pendingEdits, hasPendingChanges: pendingEdits.length > 0 };
}

export function selectedMoveRules(move: MoveRecord, session: EditSession | null, settings: Record<string, string>) {
  const id = move.moveId;
  if (id <= 0 || id >= 1024) return [];
  let { canUseMove, category, accuracy } = move;
  const pending = new Set<string>();
  for (const edit of session?.pendingEdits ?? []) {
    if (edit.domain === battleDomain) pending.add(edit.field ?? '');
    if (edit.domain !== 'workflow.moves' || Number(edit.recordId) !== id) continue;
    if (edit.field === 'canUseMove') canUseMove = edit.newValue === '1' || edit.newValue?.toLowerCase() === 'true';
    if (edit.field === 'category') category = Number(edit.newValue);
    if (edit.field === 'accuracy') accuracy = Number(edit.newValue);
  }
  // Keep existing assignments reachable if a staged move edit changes eligibility.
  const damaging = canUseMove && category !== 0;
  return (Object.keys(moveRules) as MoveRule[]).flatMap(rule => {
    const key: MoveRuleKey = `${rule}.${id}`;
    const eligible = rule === 'weatherAccuracy' ? canUseMove && accuracy > 0 && accuracy < 100 : damaging;
    if (!eligible && !pending.has(key) && !settings[key]) return [];
    return [{ key, rule, accuracy, changed: pending.has(key) }];
  });
}
