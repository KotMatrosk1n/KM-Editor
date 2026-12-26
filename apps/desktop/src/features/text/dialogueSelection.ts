/* SPDX-License-Identifier: GPL-3.0-only */

import type { DialogueControl, DialogueRow } from './dialogueLayout';

// Both the native selection API and SVG character positions use UTF-16.
// Only controls change the correspondence between the two strings.
export function displayOffset(row: DialogueRow, position: number) {
  let offset = position - row.start;
  for (const token of row.controls) {
    if (position <= token.start) break;
    if (position < token.end) return token.offset;
    offset += token.length - (token.end - token.start);
  }
  return Math.max(0, Math.min(row.text.length, offset));
}

export function sourceOffset(row: DialogueRow, offset: number, rangeEnd = false) {
  let position = row.start + offset;
  for (const token of row.controls) {
    if (offset < token.offset) break;
    // Leave terminal waits and line breaks to the right of the caret.
    if (offset === token.offset && (rangeEnd || offset === row.text.length)) return token.start;
    if (offset < token.offset + token.length) {
      return offset - token.offset < token.length / 2 ? token.start : token.end;
    }
    position += token.end - token.start - token.length;
  }
  return Math.min(row.end, position);
}

export function setRange(field: HTMLTextAreaElement, anchor: number, caret = anchor) {
  field.setSelectionRange(Math.min(anchor, caret), Math.max(anchor, caret), caret < anchor ? 'backward' : 'forward');
}

export function selectionAnchor(field: HTMLTextAreaElement) {
  return field.selectionDirection === 'backward' ? field.selectionEnd : field.selectionStart;
}

export function selectionCaret(field: HTMLTextAreaElement) {
  return field.selectionDirection === 'backward' ? field.selectionStart : field.selectionEnd;
}

// A word jump or a selection carried over from source mode may have an
// endpoint inside a code. Keep both ends on editable boundaries.
export function alignSelection(field: HTMLTextAreaElement, tokens: DialogueControl[]) {
  const { selectionStart: start, selectionEnd: end, selectionDirection } = field;
  const inside = (offset: number) => tokens.find((token) => token.start < offset && offset < token.end);
  const first = inside(start);
  if (start === end) {
    if (first) setRange(field, start - first.start < first.end - start ? first.start : first.end);
    return;
  }
  const last = inside(end);
  if (first || last) field.setSelectionRange(first?.start ?? start, last?.end ?? end, selectionDirection);
}

// The browser treats the c in "\cNext" as part of the word "cNext".
// Stop a word shortcut at the near edge, then cross the code in one step.
// Leave movement through ordinary text to the native field.
export function controlStep(
  field: HTMLTextAreaElement, tokens: DialogueControl[], backward: boolean, byWord: boolean
) {
  const caret = selectionCaret(field);
  const next = tokens.findIndex((item) => item.start >= caret);
  const split = next === -1 ? tokens.length : next;
  const token = tokens[backward ? split - 1 : split];
  if (!token) return;

  const edge = backward ? token.end : token.start;
  if (edge === caret) return backward ? token.start : token.end;
  if (!byWord) return;

  const gap = backward
    ? field.value.slice(edge, caret).trimEnd()
    : field.value.slice(caret, edge).trimStart();
  if (!gap) return edge;
  const words = new Intl.Segmenter(undefined, { granularity: 'word' });
  return words.segment(gap).containing(0)?.segment === gap ? edge : undefined;
}

export function glyphX(text: SVGTextElement | null, index: number) {
  if (!text || index <= 0) return 0;
  if (index >= text.getNumberOfChars()) return text.textLength.baseVal.value;
  return text.getStartPositionOfChar(index).x;
}

// Hit test the same adjusted glyphs the user sees, including compressed pages.
export function hitTest(row: DialogueRow, svg: SVGSVGElement, clientX: number) {
  const text = svg.querySelector('text');
  if (!text) return row.start;
  const bounds = svg.getBoundingClientRect();
  const x = (clientX - bounds.left) * svg.viewBox.baseVal.width / bounds.width;
  let low = 0;
  let high = row.text.length;
  while (low < high) {
    const mid = (low + high) >>> 1;
    if (glyphX(text, mid) < x) low = mid + 1;
    else high = mid;
  }
  if (low > 0 && x - glyphX(text, low - 1) < glyphX(text, low) - x) low--;
  // A cluster can have several UTF-16 units at the same glyph origin.
  while (low > 0 && glyphX(text, low - 1) === glyphX(text, low)) low--;
  return sourceOffset(row, low);
}
