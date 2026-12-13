/* SPDX-License-Identifier: GPL-3.0-only */

import { titleCardFontIdSchema, titleCardFormatSchema, type TitleCardFormat } from '../../bridge/titleCardContracts';
import type { TitleCardFont } from './titleCardFont';

export const letteringWidth = 1080;
export const letteringHeight = 108;

export function readStagedTitleCard(value: string | null | undefined) {
  if (!value) return null;
  const [text, mask, settings, fontId, extra] = value.split('\n', 5);
  if (fontId !== undefined && !titleCardFontIdSchema.safeParse(fontId).success) return null;
  if (!text || !mask || extra !== undefined) return null;
  // Before formatting was editable all titles used the same fixed values.
  if (settings === undefined) return { text, mask, fontId: 'original', fontSize: 64, letterSpacing: 13 };
  if (!/^\d+,\d+$/u.test(settings)) return null;
  const [fontSize, letterSpacing] = settings.split(',').map(Number);
  const format = titleCardFormatSchema.safeParse({ fontSize, letterSpacing });
  return format.success ? { text, mask, fontId: fontId ?? 'original', ...format.data } : null;
}

export function drawTitleCardText(context: CanvasRenderingContext2D, text: string, format: TitleCardFormat, font: TitleCardFont) {
  context.clearRect(0, 0, letteringWidth, letteringHeight);
  if (font?.(context, text, format)) return;
  context.save();
  context.font = `700 ${format.fontSize}px Arial, sans-serif`;
  context.letterSpacing = `${format.letterSpacing}px`;
  context.textAlign = 'center';
  context.direction = 'ltr';
  context.fillStyle = '#000';
  const { actualBoundingBoxAscent: ascent, actualBoundingBoxDescent: descent } = context.measureText(text);
  // Keep the capitals aligned when an accent extends above the line. Leave
  // room for tall glyphs and descenders at the largest selectable size.
  const scale = Math.min(1, (letteringHeight - 4) / Math.max(1, ascent + descent));
  const capHeight = context.measureText('H').actualBoundingBoxAscent;
  const center = (letteringHeight / scale + Math.min(ascent, capHeight) - descent) / 2;
  const baseline = Math.max(ascent + 2, Math.min(center, letteringHeight / scale - descent - 2));
  context.scale(1, scale);
  context.fillText(text, letteringWidth / 2, baseline, 1010);
  context.restore();
}

export async function packTitleCardText(text: string, format: TitleCardFormat, font: TitleCardFont) {
  const canvas = document.createElement('canvas');
  canvas.width = letteringWidth;
  canvas.height = letteringHeight;
  const context = canvas.getContext('2d');
  if (!context) throw new Error('Could not draw the title card.');
  drawTitleCardText(context, text, format, font);
  const { data } = context.getImageData(0, 0, letteringWidth, letteringHeight);
  const mask = Uint8Array.from({ length: letteringWidth * letteringHeight }, (_, index) => data[index * 4 + 3]);
  const stream = new Blob([mask]).stream().pipeThrough(new CompressionStream('deflate'));
  const compressed = new Uint8Array(await new Response(stream).arrayBuffer());
  return btoa(Array.from(compressed, byte => String.fromCharCode(byte)).join(''));
}

export async function readTitleCardMask(encoded: string) {
  const compressed = Uint8Array.from(atob(encoded), character => character.charCodeAt(0));
  const stream = new Blob([compressed]).stream().pipeThrough(new DecompressionStream('deflate'));
  const mask = new Uint8Array(await new Response(stream).arrayBuffer());
  if (mask.length !== letteringWidth * letteringHeight) throw new Error('The title card mask has the wrong size.');
  const image = new ImageData(letteringWidth, letteringHeight);
  for (let index = 0; index < mask.length; index++) image.data[index * 4 + 3] = mask[index];
  return image;
}
