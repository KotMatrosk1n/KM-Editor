/* SPDX-License-Identifier: GPL-3.0-only */

import { invoke, isTauri } from '@tauri-apps/api/core';
import { bundledTitleCardFonts, titleCardFontIdSchema } from '../../bridge/titleCardContracts';
import { capCenter, capHeight, originalFormat, type TitleCardFont } from './titleCardFont';

export type Face = {
  family: string;
  draw: NonNullable<TitleCardFont>;
  missing: (text: string) => string;
};

const bundled = Object.entries(bundledTitleCardFonts).map(([slug, label]) => ({
  value: 'bundled:' + slug, label, fontFamily: 'KMTitle-' + slug
}));
const installed = new Map<string, string>();
const imported = new Map<string, { label: string; fontFamily: string }>();
const loaded = new Map<string, Promise<Face>>();
let nextFamily = 0;

export function titleCardFontName(id: string) {
  if (id.startsWith('import:')) return imported.get(id)?.label;
  if (id.startsWith('system:')) return id.slice(7);
  return bundled.find(item => item.value === id)?.label;
}

export function titleCardFontOptions() {
  return {
    bundled,
    imported: Array.from(imported, ([value, option]) => ({ value, ...option })),
    installed: Array.from(installed.keys(), value => ({
      value, label: value.slice(7), fontFamily: JSON.stringify(value.slice(7))
    }))
  };
}

export async function prepareTitleCardFonts() {
  for (const item of bundled) void loadTitleCardFace(item.value).catch(() => undefined);
  if (!isTauri()) return;
  const names = await invoke<[string, string][]>('list_system_fonts');
  installed.clear();
  for (const [family, fullName] of names) {
    const key = 'system:' + family;
    if (titleCardFontIdSchema.safeParse(key).success) installed.set(key, fullName);
  }
}

export async function importTitleCardFont(file: File) {
  if (!/\.(ttf|otf|woff2?)$/i.test(file.name) || file.size > 32 * 1024 * 1024) {
    throw new Error('Invalid title card font file.');
  }
  const data = await file.arrayBuffer();
  const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', data));
  const id = 'import:' + Array.from(hash, byte => byte.toString(16).padStart(2, '0')).join('');
  const face = await loadTitleCardFace(id, data);
  imported.set(id, { label: file.name.replace(/\.[^.]+$/, ''), fontFamily: face.family });
  return { id, face };
}

export function loadTitleCardFace(id: string, data?: ArrayBuffer): Promise<Face> {
  const ready = loaded.get(id);
  if (ready) return ready;
  const item = bundled.find(entry => entry.value === id);
  const family = item?.fontFamily ?? 'KMTitleFace' + nextFamily++;
  let source: string | ArrayBuffer;
  if (item) {
    source = 'url("./fonts/title-card/' + id.slice(8) + '.ttf")';
  } else if (id.startsWith('system:')) {
    const name = id.slice(7);
    source = [name, name + ' Regular', installed.get(id)].filter(Boolean)
      .map(value => 'local(' + JSON.stringify(value) + ')').join(',');
  } else if (data) {
    source = data;
  } else {
    return Promise.reject(new Error('Reimport the title card font.'));
  }
  const loading = createFace(family, source).catch(error => {
    loaded.delete(id);
    throw error;
  });
  loaded.set(id, loading);
  return loading;
}

// Font hinting can round a scaled capital up or down by a pixel. Measure
// the rasterized H once per face, using the same alpha threshold as the card.
function measureCap(line: CanvasRenderingContext2D, font: string) {
  line.font = font;
  const cap = line.measureText('H');
  const height = Math.max(1, cap.actualBoundingBoxAscent + cap.actualBoundingBoxDescent);
  const baseline = capHeight * (cap.actualBoundingBoxAscent / height - .5);
  let scale = capHeight / height;
  const width = 128;
  for (let attempt = 0; attempt < 2; attempt++) {
    line.clearRect(0, 0, width, 108);
    line.save();
    line.translate(16, capCenter + baseline);
    line.scale(scale, scale);
    line.fillText('H', 0, 0);
    line.restore();
    const pixels = line.getImageData(0, 0, width, 108).data;
    let first = 108;
    let last = -1;
    for (let i = 3; i < pixels.length; i += 4) {
      if (pixels[i] < 128) continue;
      last = Math.floor(i / (4 * width));
      first = Math.min(first, last);
    }
    const delta = capHeight - (last - first + 1);
    if (delta === 0 || Math.abs(delta) > 2) break;
    scale += delta / (2 * height);
  }
  return { scale, baseline };
}

async function createFace(family: string, source: string | ArrayBuffer): Promise<Face> {
  // Size adjustment affects only glyphs supplied by this face. A character
  // rendered by a fallback retains its metrics in both measurements.
  const probe = family + '-probe';
  const descriptors = { style: 'normal', sizeAdjust: '150%' };
  const fonts = await Promise.all([
    new FontFace(family, source).load(),
    new FontFace(probe, source, descriptors).load()
  ]);
  const line = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
  if (!line) throw new Error('Could not measure the title lettering.');
  for (const font of fonts) document.fonts.add(font);
  const metrics = (name: string, character: string) => {
    line.font = '48px ' + name;
    const box = line.measureText(character);
    return [box.width, box.actualBoundingBoxAscent, box.actualBoundingBoxDescent, box.actualBoundingBoxRight];
  };
  const missing = (text: string) => Array.from(new Set(text.normalize('NFC'))).filter(character => {
    if (/[\s\p{Cf}\p{Variation_Selector}]/u.test(character)) return false;
    const normal = metrics(family, character);
    const adjusted = metrics(probe, character);
    return normal.every((value, i) => value === adjusted[i]);
  }).join(' ');

  const font = '128px ' + family;
  const cap = measureCap(line, font);
  const draw: NonNullable<TitleCardFont> = (context, text, format) => {
    const title = text.normalize('NFC');
    context.save();
    context.font = font;
    context.textAlign = 'left';
    context.direction = 'ltr';
    context.fillStyle = '#000';
    const scale = cap.scale * format.fontSize / originalFormat.fontSize;
    context.letterSpacing = (format.letterSpacing / scale) + 'px';
    const box = context.measureText(title);
    const { actualBoundingBoxAscent: ascent, actualBoundingBoxDescent: descent } = box;
    const width = box.actualBoundingBoxLeft + box.actualBoundingBoxRight;
    const scaleX = Math.min(scale, 1010 / Math.max(1, width));
    const scaleY = Math.min(scale, (context.canvas.height - 4) / Math.max(1, ascent + descent));
    const baseline = capCenter + cap.baseline * scaleY / cap.scale;
    const y = Math.max(2 + ascent * scaleY, Math.min(baseline, context.canvas.height - 2 - descent * scaleY));
    // Align the visible ink to the center of the English title, excluding trailing tracking.
    context.translate(530 + (box.actualBoundingBoxLeft - width / 2) * scaleX, y);
    context.scale(scaleX, scaleY);
    context.fillText(title, 0, 0);
    context.restore();
    return true;
  };
  return { family, draw, missing };
}
