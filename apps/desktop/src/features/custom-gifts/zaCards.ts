/* SPDX-License-Identifier: GPL-3.0-only */
import { zaGiftLibrarySchema, type ZaGift, type ZaGiftLibrary } from '../../bridge/zaGiftContracts';

export const eventIds = [2004, 2002, 2003];
const known = new Set([101, 102, 103, 104, 105, 603, 1601, 1602, 1603, 1604, 1605, 1607, 1612, 1613, 1615, 1616]);
export const rewardKinds = [1, 2, 4, 5] as const;
export type RewardKind = typeof rewardKinds[number];

export function decodeCard(value: string) {
  const data = Uint8Array.from(atob(value), c => c.charCodeAt(0));
  if (data.length !== 712) throw Error();
  return new DataView(data.buffer);
}

function checksum(view: DataView) {
  let crc = 0xffff;
  for (let i = 0; i < view.byteLength; ++i) {
    if (i !== 0x2c0 && i !== 0x2c1) crc ^= view.getUint8(i) << 8;
    for (let bit = 0; bit < 8; ++bit) crc = (crc << 1 ^ (crc & 0x8000 ? 0x1021 : 0)) & 0xffff;
  }
  return crc;
}

export function encodeCard(view: DataView) {
  view.setUint16(0x2c0, checksum(view), true);
  return btoa(String.fromCharCode(...new Uint8Array(view.buffer)));
}

export function newCard(kind: RewardKind, firstSpecies: number, firstOutfit: number) {
  const card = new DataView(new ArrayBuffer(712));
  card.setUint8(14, 53);
  card.setUint8(16, 1);
  card.setUint8(17, kind);
  card.setUint8(21, ({ 1: 1, 2: 3, 4: 32, 5: 30 })[kind]);
  switch (kind) {
    case 1:
      card.setUint32(0x1c, 52, true);
      card.setUint32(0x24, 4000000002, true);
      card.setUint16(0x25a, 40001, true);
      card.setUint16(0x25c, 4, true);
      card.setUint16(0x270, firstSpecies, true);
      card.setUint8(0x273, 3);
      card.setUint8(0x274, 5);
      card.setUint8(0x276, 255);
      card.setUint8(0x279, 5);
      new Uint8Array(card.buffer).fill(255, 0x27a, 0x2a0);
      card.setUint8(0x2a0, 3);
      card.setUint16(0x2ac, 128, true);
      break;
    case 2:
      card.setUint16(0x18, 4, true);
      card.setUint16(0x1a, 1, true);
      break;
    case 4:
      new Uint8Array(card.buffer).fill(255, 0x18, 0x30);
      card.setUint32(0x18, firstOutfit, true);
      break;
    case 5:
      card.setUint32(0x18, 1000, true);
  }
  return encodeCard(card);
}

export function freeClaims(library: ZaGiftLibrary) {
  const taken = new Set(Object.values(library.reservations));
  return Array.from({ length: 500 }, (_, i) => 1000 + i).filter(id => !taken.has(id));
}

export function appendGift(library: ZaGiftLibrary, name: string, input: string, fromFile = false, requested?: number) {
  const view = decodeCard(input);
  const id = view.getUint32(8, true);
  if (checksum(view) !== view.getUint16(0x2c0, true)) throw Error();
  if (fromFile && eventIds.includes(id)) {
    const preset = library.gifts.find(g => g.claim === id);
    if (!preset || preset.variants[0].card !== input) throw Error();
    return { library, selection: preset.key };
  }
  if (!rewardKinds.some(k => k === view.getUint8(17))) throw Error();
  const official = fromFile && known.has(id);
  const reservations = { ...library.reservations };
  const key = official ? 'import-' + id : crypto.randomUUID();
  let claim = id;
  if (!official) {
    const available = freeClaims(library);
    claim = requested ?? available[0];
    if (!available.includes(claim)) throw Error();
    reservations[key] = claim;
    if (view.getUint8(17) === 1) {
      // Fixed trainer IDs include the card ID in the high decimal digits.
      if (view.getUint8(0x2a0) < 2)
        view.setUint32(0x18, claim * 1000000 + view.getUint32(0x18, true) % 1000000, true);
      // A duplicate starts with the ribbons the player would actually receive.
      if (known.has(id)) setGiftRibbons(view, []);
    }
    view.setUint32(8, claim, true);
    view.setUint8(16, 1);
    view.setUint8(18, 0);
    view.setUint16(19, 0, true);
  }
  const variant = { key: crypto.randomUUID(), card: encodeCard(view), original: fromFile ? input : null };
  const existing = library.gifts.find(g => g.key === key);
  let gifts: ZaGift[];
  if (existing) {
    const variants = existing.variants.some(v => v.card === input) ? existing.variants : [...existing.variants, variant];
    gifts = library.gifts.map(g => g.key === key ? { ...g, variants } : g);
  } else {
    gifts = [...library.gifts, { key, claim, name: name.slice(0, 80), enabled: false, listed: true, code: '',
      selected: 0, variants: [variant] }];
  }
  return { library: zaGiftLibrarySchema.parse({ ...library, gifts, reservations }), selection: key };
}

export function removeGift(library: ZaGiftLibrary, selected: ZaGift, applied: ZaGiftLibrary): ZaGiftLibrary {
  if (eventIds.includes(selected.claim)) throw Error();
  const reservations = { ...library.reservations };
  if (!Object.hasOwn(applied.reservations, selected.key)) delete reservations[selected.key];
  return { ...library, gifts: library.gifts.filter(g => g.key !== selected.key), reservations };
}

export function retiredClaims(library: ZaGiftLibrary, applied: ZaGiftLibrary) {
  const used = new Set([...applied.gifts, ...library.gifts].map(g => g.claim));
  return Object.values(applied.reservations).filter(id => !used.has(id)).sort((a, b) => a - b);
}

export function exportLibrary(library: ZaGiftLibrary) {
  // A release is an explicit action for this project, never part of a portable library.
  return JSON.stringify({ ...library, releaseIds: undefined });
}

export function importLibrary(text: string, applied: ZaGiftLibrary) {
  const library = zaGiftLibrarySchema.parse(JSON.parse(text));
  if (library.releaseIds) throw Error();
  for (const [key, id] of Object.entries(applied.reservations)) {
    if (library.reservations[key] !== undefined && library.reservations[key] !== id) throw Error();
    library.reservations[key] = id;
  }
  const ids = Object.values(library.reservations);
  if (new Set(ids).size !== ids.length) throw Error();
  const claims = new Set(library.gifts.map(g => g.claim));
  if (claims.size !== library.gifts.length || eventIds.some(id => !claims.has(id))) throw Error();
  for (const gift of library.gifts) {
    const event = eventIds.includes(gift.claim);
    const imported = known.has(gift.claim);
    if (event ? gift.key !== 'event-' + gift.claim || gift.variants.length !== 1 ||
        gift.variants[0].card !== applied.gifts.find(g => g.claim === gift.claim)?.variants[0].card
        : imported ? gift.key !== 'import-' + gift.claim : library.reservations[gift.key] !== gift.claim) throw Error();
    for (const v of gift.variants) {
      const card = decodeCard(v.card);
      if (checksum(card) !== card.getUint16(0x2c0, true) || card.getUint32(8, true) !== gift.claim ||
          imported && v.card !== v.original || !event && !rewardKinds.some(k => card.getUint8(17) === k)) throw Error();
      if (v.original) {
        const original = decodeCard(v.original);
        if (checksum(original) !== original.getUint16(0x2c0, true)) throw Error();
      }
    }
  }
  return library;
}

export function deliveryInvalid(gift: ZaGift, all: ZaGift[]) {
  return !gift.name.trim() || (!gift.listed && !gift.code) ||
    !!gift.code && (!/^[A-HJ-NP-Z0-9]{5,16}$/.test(gift.code) || all.some(g => g !== gift && g.code === gift.code));
}

// A complete imported set can roll between its original cards without changing any card data.
export function hasSpewpaSet(gift: ZaGift) {
  if (gift.claim !== 1615 || gift.variants.length !== 16) return false;
  const patterns = new Set([0, 1, 2, 3, 5, 7, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18]);
  const first = decodeCard(gift.variants[0].card);
  return first.getUint8(17) === 1 && first.getUint16(0x270, true) === 665 && gift.variants.every(v => {
    const card = new Uint8Array(decodeCard(v.card).buffer);
    return patterns.delete(card[0x272]) && card.every((value, i) =>
      i === 0x272 || i === 0x2c0 || i === 0x2c1 || first.getUint8(i) === value);
  });
}

export function invalidReward(gift: ZaGift) {
  return gift.variants.some(variant => {
    const view = decodeCard(variant.card);
    const type = view.getUint8(17);
    if (variant.randomForm && (type !== 1 || view.getUint16(0x270, true) !== 665 ||
      (gift.key.startsWith('import-') && (variant !== gift.variants[gift.selected] || !hasSpewpaSet(gift))))) return true;
    if (type === 1) {
      let total = 0;
      for (let i = 0; i < 6; i++) total += view.getUint8(0x2a1 + i);
      return total > 510 || !view.getUint16(0x270, true) || !view.getUint16(0x25c, true);
    }
    if (type !== 2 && type !== 4) return false;
    const ids = new Set<number>();
    for (let at = 0x18; at < 0x30; at += 4) {
      const id = type === 2 ? view.getUint16(at, true) : view.getUint32(at, true);
      if (id === (type === 2 ? 0 : 0xffffffff)) continue;
      if (ids.has(id)) return true;
      ids.add(id);
    }
    return ids.size === 0;
  });
}

export function giftRibbons(card: DataView) {
  return Array.from(new Uint8Array(card.buffer, 0x27a, 32)).filter(id => id !== 255);
}

export function setGiftRibbons(card: DataView, ids: number[]) {
  new Uint8Array(card.buffer, 0x27a, 32).fill(255).set(ids);
}

export function readName(card: DataView, at: number) {
  let result = '';
  for (let i = 0; i < 12; i++) {
    const code = card.getUint16(at + i * 2, true);
    if (code === 0) break;
    result += String.fromCharCode(code);
  }
  return result;
}

// Card rows are indexed by the receiving game's language. The stored ID
// describes the Pokemon's origin language and skips the unused ID 6.
export const giftLanguages = [
  { value: 1, label: '日本語' }, { value: 2, label: 'English' }, { value: 3, label: 'Français' },
  { value: 4, label: 'Italiano' }, { value: 5, label: 'Deutsch' }, { value: 7, label: 'Español' },
  { value: 8, label: '한국어' }, { value: 9, label: '简体中文' }, { value: 10, label: '繁體中文' },
  { value: 11, label: 'Español (LATAM)' }
];

export function originLanguage(card: DataView, slot: number) {
  return card.getUint8(0x15a + 28 * slot) || giftLanguages[slot].value;
}

export function setOriginLanguage(card: DataView, slot: number, language: number) {
  const at = 0x140 + 28 * slot;
  // Zero follows the player, but a named trainer requires an explicit language.
  const implicit = language === giftLanguages[slot].value && !card.getUint16(at, true);
  card.setUint8(at + 26, implicit ? 0 : language);
}

function setTrainerLanguage(card: DataView, slot: number) {
  const at = 0x140 + slot * 28;
  if (!card.getUint16(at, true) || card.getUint8(at + 26)) return false;
  card.setUint8(at + 26, giftLanguages[slot].value);
  return true;
}

// Run only on validated drafts. Keep original files and locked imports byte-for-byte.
export function repairGiftNames(library: ZaGiftLibrary) {
  let changed = false;
  const gifts = library.gifts.map(gift => {
    if (gift.key.startsWith('import-')) return gift;
    const variants = gift.variants.map(variant => {
      const card = decodeCard(variant.card);
      if (card.getUint8(17) !== 1) return variant;
      let repaired = false;
      for (let i = 0; i < giftLanguages.length; ++i) if (setTrainerLanguage(card, i)) repaired = true;
      if (!repaired) return variant;
      changed = true;
      return { ...variant, card: encodeCard(card) };
    });
    return { ...gift, variants };
  });
  return changed ? { ...library, gifts } : library;
}

export function writeName(card: DataView, at: number, text: string) {
  for (let i = 0; i <= 12; i++) card.setUint16(at + i * 2, i < 12 ? text.charCodeAt(i) || 0 : 0, true);
  if (at >= 0x140) {
    const slot = (at - 0x140) / 28;
    setOriginLanguage(card, slot, originLanguage(card, slot));
  }
}
