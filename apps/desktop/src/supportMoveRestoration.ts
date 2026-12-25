/* SPDX-License-Identifier: GPL-3.0-only */
import { restorationFailureReason } from './supportRestoration';

// Support labels are fixed across UI languages. Never export names from editable
// game text, paths, descriptions, or the hashes in pending edit sources.
type Move = { id: number; name: string; sourceGame: string };
type Target = Move & { action: 'requested' | 'restore' | 'remove' };
const catalog = new Map<number, Move>();
function register(sourceGame: string, names: Record<number, string>) {
  for (const [key, name] of Object.entries(names)) {
    const id = Number(key);
    catalog.set(id, { id, name, sourceGame });
  }
}
register('base', {
  2: 'Karate Chop', 3: 'Double Slap', 49: 'Sonic Boom', 82: 'Dragon Rage', 96: 'Meditate', 125: 'Bone Club',
  128: 'Clamp', 148: 'Flash', 158: 'Hyper Fang', 159: 'Sharpen', 171: 'Nightmare', 228: 'Pursuit',
  671: 'Spotlight'
});
register('legendsArceus', {
  145: 'Bubble', 237: 'Hidden Power', 301: 'Ice Ball', 318: 'Silver Wind', 426: 'Mud Bomb',
  466: 'Ominous Wind'
});
register('legendsZA', {
  4: 'Comet Punch', 13: 'Razor Wind', 377: 'Heal Block', 443: 'Magnet Bomb', 617: 'Light of Ruin',
  920: 'Nihil Light'
});
register('scarletViolet', {
  166: 'Sketch', 294: 'Tail Glow', 354: 'Psycho Boost', 391: 'Heart Swap', 449: 'Judgment', 464: 'Dark Void',
  465: 'Seed Flare', 547: 'Relic Song', 593: 'Hyperspace Hole', 621: 'Hyperspace Fury', 665: 'Ice Hammer',
  672: 'Toxic Thread', 686: 'Revelation Dance', 690: 'Beak Blast', 827: 'Dire Claw', 828: 'Psyshield Bash',
  829: 'Power Shift', 830: 'Stone Axe', 831: 'Springtide Storm', 832: 'Mystical Power', 833: 'Raging Fury',
  834: 'Wave Crash', 835: 'Chloroblast', 836: 'Mountain Gale', 837: 'Victory Dance', 838: 'Headlong Rush',
  839: 'Barb Barrage', 840: 'Esper Wing', 841: 'Bitter Malice', 842: 'Shelter', 843: 'Triple Arrows',
  844: 'Infernal Parade', 845: 'Ceaseless Edge', 846: 'Bleakwind Storm', 847: 'Wildbolt Storm',
  848: 'Sandsear Storm', 849: 'Lunar Blessing', 850: 'Take Heart', 851: 'Tera Blast', 852: 'Silk Trap',
  853: 'Axe Kick', 854: 'Last Respects', 855: 'Lumina Crash', 856: 'Order Up', 857: 'Jet Punch',
  858: 'Spicy Extract', 859: 'Spin Out', 860: 'Population Bomb', 861: 'Ice Spinner', 862: 'Glaive Rush',
  864: 'Salt Cure', 865: 'Triple Dive', 866: 'Mortal Spin', 867: 'Doodle', 868: 'Fillet Away',
  869: 'Kowtow Cleave', 870: 'Flower Trick', 871: 'Torch Song', 872: 'Aqua Step', 873: 'Raging Bull',
  874: 'Make It Rain', 875: 'Psyblade', 876: 'Hydro Steam', 877: 'Ruination', 878: 'Collision Course',
  879: 'Electro Drift', 880: 'Shed Tail', 881: 'Chilly Reception', 882: 'Tidy Up', 883: 'Snowscape',
  884: 'Pounce', 885: 'Trailblaze', 886: 'Chilling Water', 887: 'Hyper Drill', 888: 'Twin Beam',
  889: 'Rage Fist', 890: 'Armor Cannon', 891: 'Bitter Blade', 892: 'Double Shock', 893: 'Gigaton Hammer',
  894: 'Comeuppance', 895: 'Aqua Cutter', 896: 'Blazing Torque', 897: 'Wicked Torque', 898: 'Noxious Torque',
  899: 'Combat Torque', 900: 'Magical Torque', 901: 'Blood Moon', 902: 'Matcha Gotcha', 903: 'Syrup Bomb',
  904: 'Ivy Cudgel', 905: 'Electro Shot', 906: 'Tera Starstorm', 907: 'Fickle Beam', 908: 'Burning Bulwark',
  909: 'Thunderclap', 910: 'Mighty Cleave', 911: 'Tachyon Cutter', 912: 'Hard Press', 913: 'Dragon Cheer',
  914: 'Alluring Voice', 915: 'Temper Flare', 916: 'Supercell Slam', 917: 'Psychic Noise', 918: 'Upper Hand',
  919: 'Malignant Chain'
});

function record(value: unknown): Record<string, unknown> {
  return value && typeof value === 'object' ? value as Record<string, unknown> : {};
}

function target(id: unknown, action: Target['action'], game: string | null): Target[] {
  const move = typeof id === 'number' ? catalog.get(id) : null;
  if (!move) return [];
  const sourceGame = move.sourceGame === 'base' ? baseGame(game) : move.sourceGame;
  return [{ ...move, sourceGame, action }];
}

function baseGame(game: string | null) {
  return game === 'sword' || game === 'shield' ? game : 'swordShield';
}

export function moveRestorationRequest(command: string, request: Record<string, unknown>, game: string | null)
  : { moveRestorationTargets?: Target[] } {
  if (game !== 'sword' && game !== 'shield') return {};
  if (command === 'moveRestoration.stage' && Array.isArray(request.enabledIds)) {
    const enabled = new Set(request.enabledIds.slice(0, catalog.size));
    // The editor supplies its displayed baseline to the report only. A rejected
    // Stage or an interrupted installation scan can still identify removals.
    if (Array.isArray(request.installedIds)) {
      const installed = new Set(request.installedIds.slice(0, catalog.size));
      const changes = [...catalog.keys()].flatMap(id => enabled.has(id) === installed.has(id)
        ? [] : target(id, enabled.has(id) ? 'restore' : 'remove', game));
      return changes.length ? { moveRestorationTargets: changes } : {};
    }
    return { moveRestorationTargets: [...enabled].flatMap(id => target(id, 'requested', game)) };
  }
  if (!['editSession.validate', 'changePlan.create', 'changePlan.apply'].includes(command)) return {};
  const edits = record(request.session).pendingEdits;
  if (!Array.isArray(edits)) return {};
  const changes = new Map<number, Target>();
  for (const value of edits) {
    const { domain, recordId, newValue, field } = record(value);
    if (domain !== 'workflow.moveRestoration' || field !== 'enabled'
      || typeof recordId !== 'string' || !/^[1-9]\d{0,2}$/.test(recordId)) continue;
    if (newValue !== 'true' && newValue !== 'confirmed' && newValue !== 'false') continue;
    const [move] = target(Number(recordId), newValue === 'true' ? 'restore' : 'remove', game);
    if (move) changes.set(move.id, move);
  }
  return changes.size ? { moveRestorationTargets: [...changes.values()] } : {};
}

// Without an editor baseline, compare the desired set only with the matching
// Stage response. Unread rows remain "requested" after an interrupted scan.
export function moveRestorationChanges(requested: Target[], response: unknown, game: string | null) {
  if (requested.some(move => move.action !== 'requested')) return requested;
  const moves = record(record(response).workflow).moves;
  if (!Array.isArray(moves)) return requested;
  const enabled = new Map(requested.map(move => [move.id, move]));
  const changes: Target[] = [];
  for (const value of moves.slice(0, catalog.size)) {
    const { id, installed } = record(value);
    if (typeof id !== 'number' || typeof installed !== 'boolean') continue;
    if (enabled.delete(id) !== installed) changes.push(...target(id, installed ? 'remove' : 'restore', game));
  }
  return [...changes, ...enabled.values()];
}

const steps = new Set([
  'selection', 'project', 'baseText', 'save', 'metadata', 'installedAnimation', 'installedAssets', 'installedRecord',
  'references', 'moveTable',
  'source', 'sourceText', 'verifySource', 'timeline', 'sound', 'effects', 'mechanics', 'animationTemplate',
  'moveTemplate', 'storePackage', 'loadPackage', 'overlay', 'mergeText', 'install', 'remove', 'review', 'apply'
]);
const reasons = new Set([
  'sourceNotSelected', 'effectChanged', 'missingSound', 'unsupportedEffect', 'missingOrDisabled', 'expansionMismatch',
  'outputMismatch', 'invalidSession', 'planChanged', 'additionalAnimationChanged', 'animationChanged', 'soundChanged',
  'disabledExternally', 'saveReference', 'invalidSave', 'confirmationRequired', 'giftReference', 'projectReference',
  'editedMove', 'announcementChanged', 'occupiedSlot', 'customAnimation', 'customSound', 'customEffect',
  'customAdditionalAnimation', 'readOnly', 'missingMoveText', 'emptyMoveText', 'editedText', 'invalidAnimation'
]);

export function moveRestorationFailure(code: string, field: unknown, game: string | null) {
  if (typeof field !== 'string' || field.length > 96) return null;
  const match = /^moveRestoration:([a-zA-Z]+):([a-zA-Z]+):(base|legendsArceus|legendsZA|scarletViolet|shared):(0|[1-9]\d{0,2})$/.exec(field);
  if (!match) return null;
  const [, phase, reason, source, rawId] = match;
  if (!steps.has(phase) || (!reasons.has(reason) && !restorationFailureReason('restoration:' + reason))) return null;
  const id = Number(rawId);
  const move = catalog.get(id);
  if (id && move?.sourceGame !== source) return null;
  const sourceGame = source === 'base' ? baseGame(game) : source === 'shared' ? null : source;
  return { code, phase, reason, sourceGame, ...(move ? { id, name: move.name } : {}) };
}
