/* SPDX-License-Identifier: GPL-3.0-only */

import type { TitleCardFormat } from '../../bridge/titleCardContracts';

// The card stores a bitmap, with no font metadata. At this setting a capital
// occupies 38 rows and each source pixel maps to one output pixel.
export const originalFormat: TitleCardFormat = { fontSize: 53, letterSpacing: 17 };
const title = 'POKÉMON LEGENDS: Z-A';
const capTop = 36;
const baseline = 74;
export const capHeight = baseline - capTop;
export const capCenter = (capTop + baseline) / 2;
const wordSpace = 33;

type Glyph = { left: number; width: number };
type Sample = Glyph & { character: string; preceding: string; gap: number };

function readSamples(image: ImageData) {
  // Measure solid columns for spacing. Include their antialiased edges when
  // drawing. Keep repeated glyphs separate because their edge pixels differ.
  const columns = new Uint8Array(image.width);
  for (let i = 0; i < image.width * image.height; i++) {
    if (image.data[i * 4 + 3] >= 128) columns[i % image.width] = 1;
  }
  const samples: Sample[] = [];
  let end = 0;
  let previous = 0;
  for (let i = 0; i < title.length; i++) {
    if (title[i] === ' ') continue;
    const left = columns.indexOf(1, end);
    const right = columns.indexOf(0, left);
    const width = right - left;
    const gap = left - end;
    // A modified source might have completely different text.
    if (gap < 3 || width < 8 || width > 42) return null;
    samples.push({ character: title[i], preceding: title.slice(previous, i), left, width, gap });
    end = right;
    previous = i;
  }
  return columns.indexOf(1, end) === -1 ? samples : null;
}

// For pairs absent from the card, use the side bearings of similar shapes.
// The shared title also has a measured 58 px space between S and Z without a colon.
function estimateGap(previous: string, current: string, spaces: number) {
  if (previous === 'S' && current === 'Z' && spaces === 1) return 58;
  const right = 'ATVWY'.includes(previous) ? 0 : 'COQSZ'.includes(previous) ? 1 : 'KPR'.includes(previous) ? 2 : 4;
  const left = 'ATVWY'.includes(current) ? 0 : 'CGOQSZ'.includes(current) ? 1 : 4;
  return originalFormat.letterSpacing + right + left + spaces * wordSpace;
}

// Accents change the top of the letter but leave its side bearings intact.
function pairKey(preceding: string, character: string) {
  return (preceding + character).replaceAll('É', 'E');
}

function layoutLine(line: CanvasRenderingContext2D, text: string, tracking: number,
  letters: Map<string, Glyph>, pairs: Map<string, Sample>) {
  const pieces = [];
  let width = 0;
  let previous = '';
  let spaces = 0;
  for (const character of text) {
    if (character === ' ') {
      spaces++;
      continue;
    }
    const preceding = previous + ' '.repeat(spaces);
    const pair = pairs.get(pairKey(preceding, character));
    const glyph = pair?.character === character ? pair : letters.get(character);
    if (previous) {
      const gap = pair?.gap ?? estimateGap(previous, character, spaces);
      width += Math.max(1, gap + tracking * (spaces + 1));
    }
    const x = Math.round(width) + 1;
    pieces.push({ character, x, glyph, paired: !!pair });
    width += glyph?.width ?? extraWidth(character, line);
    previous = character;
    spaces = 0;
  }
  return { pieces, width: Math.round(width) };
}

export function originalFallbackCharacters(text: string) {
  const unsupported = text.normalize('NFC').replace(/[ -~\p{Script=Latin}’\u2013\u2014]/gu, '');
  return Array.from(new Set(unsupported)).join(' ');
}

export function createTitleCardFont(image: ImageData) {
  const samples = readSamples(image);
  if (!samples) return null;
  const first = samples[0];
  const last = samples[samples.length - 1];
  const center = (first.left + last.left + last.width) / 2;
  const sheet = document.createElement('canvas');
  sheet.width = image.width;
  sheet.height = image.height;
  const source = sheet.getContext('2d');
  if (!source) throw new Error('Could not read the title lettering.');
  source.putImageData(image, 0, 0);

  const letters = new Map<string, Glyph>();
  const pairs = new Map<string, Sample>();
  for (const sample of samples) {
    if (!letters.has(sample.character)) letters.set(sample.character, sample);
    if (sample.preceding) pairs.set(pairKey(sample.preceding, sample.character), sample);
  }
  const stem = letters.get('L')!;
  const bowl = letters.get('P')!;
  const bar = letters.get('E')!;

  return (context: CanvasRenderingContext2D, text: string, format: TitleCardFormat) => {
    // Leave complex scripts and combining sequences to the browser's text shaper.
    const normalized = text.normalize('NFC');
    if (originalFallbackCharacters(normalized)) return false;
    const scale = format.fontSize / originalFormat.fontSize;
    const tracking = format.letterSpacing / scale - originalFormat.letterSpacing;
    const row = document.createElement('canvas');
    const line = row.getContext('2d');
    if (!line) throw new Error('Could not draw the title lettering.');
    const font = '700 52px Arial, sans-serif';
    line.font = font;
    const { pieces, width } = layoutLine(line, normalized, tracking, letters, pairs);
    if (!pieces.length) return false;
    row.width = width + 2;
    row.height = image.height;
    line.font = font;
    const scaleX = Math.min(scale, 1010 / width);
    const left = Math.round(center - width * scaleX / 2);
    const copy = (glyph: Glyph, x: number) => line.drawImage(sheet, glyph.left - 1, 0, glyph.width + 2,
      image.height, x - 1, 0, glyph.width + 2, image.height);
    let top = normalized.includes('É') ? 26 : 35;
    let bottom = baseline;
    for (const { character, x, glyph, paired } of pieces) {
      if (glyph) {
        // BC4 compresses 4x4 blocks. For new pairs, prefer a variant aligned
        // to the same block boundary so edge pixels survive re-encoding.
        const aligned = !paired && scale === 1 && scaleX === 1 && samples.find(sample =>
          sample.character === character && sample.width === glyph.width && (left + x - 1 - sample.left) % 4 === 0);
        copy(aligned || glyph, x);
      } else if (character === 'T') {
        // Use the stem of L and the top stroke of E.
        line.drawImage(sheet, stem.left - 1, 44, 11, 22, x + 10, 44, 11, 30);
        line.drawImage(sheet, bar.left - 1, capTop, bar.width + 2, 8, x - 1, capTop, 33, 8);
      } else if (character === 'R') {
        copy(bowl, x);
        line.fill(new Path2D('M' + (x + 13) + ' 58h10l10 16h-10z'));
      } else {
        const bounds = drawExtra(line, character, x);
        top = Math.min(top, bounds.top);
        bottom = Math.max(bottom, bounds.bottom);
      }
    }
    context.save();
    context.imageSmoothingQuality = 'high';
    const scaleY = Math.min(scale, (image.height - 4) / (bottom - top));
    const offset = Math.min(capCenter * (1 - scaleY), image.height - 2 - bottom * scaleY);
    context.translate(left, Math.max(2 - top * scaleY, offset));
    context.scale(scaleX, scaleY);
    context.drawImage(row, -1, 0);
    context.restore();
    return true;
  };
}

export type TitleCardFont = ReturnType<typeof createTitleCardFont>;

function extraWidth(character: string, line: CanvasRenderingContext2D) {
  if (character === 'T') return 31;
  if (character === 'R') return 33;
  const metrics = line.measureText(character);
  return Math.ceil(metrics.actualBoundingBoxLeft + metrics.actualBoundingBoxRight + 2);
}

function drawExtra(line: CanvasRenderingContext2D, character: string, x: number) {
  const metrics = line.measureText(character);
  const scale = (baseline - capTop - 2) / line.measureText('H').actualBoundingBoxAscent;
  line.save();
  line.translate(x + metrics.actualBoundingBoxLeft + 1, baseline - 1);
  line.scale(1, scale);
  line.lineWidth = 2;
  line.lineJoin = 'round';
  line.strokeText(character, 0, 0);
  line.fillText(character, 0, 0);
  line.restore();
  return {
    top: baseline - 2 - Math.ceil(metrics.actualBoundingBoxAscent * scale),
    bottom: baseline + Math.ceil(metrics.actualBoundingBoxDescent * scale)
  };
}
