/* SPDX-License-Identifier: GPL-3.0-only */

import type { ProjectGame } from '../../bridge/contracts';
import { latinAdvance } from './dialogueMetrics';

// Native layout units of the two body panes. Battle messages share the
// standard width in Z-A. Menus and captions can use different panes.
export function dialogueLayout(
  game: Exclude<ProjectGame, 'pla'>,
  battle: boolean,
  sourceFile = '',
  language = 'English'
) {
  if (game === 'sword' || game === 'shield') {
    // Save confirmations use the small prompt instead of the field dialogue.
    if (!battle && /(?:^|[/\\])report\.dat$/i.test(sourceFile)) {
      return { width: 840, size: 42, za: false };
    }
    return { width: battle ? 1620 : 1080, size: 54, za: false };
  }
  if (game === 'za') {
    const regionalFont = /JPN|Japanese|Chinese|Korean/i.test(language);
    return { width: 840, size: regionalFont ? 42 : 46, za: true };
  }
  return { width: battle ? 1344 : 840, size: 42, za: false };
}

type Layout = ReturnType<typeof dialogueLayout>;
export type DialogueControl = {
  kind: 'lineBreak' | 'tab' | 'waitClear' | 'waitScroll' | 'timedWait' | 'indexedBlank' | 'variable' | 'ruby' | 'literal';
  start: number;
  end: number;
  offset: number;
  length: number;
};
export type DialogueRow = {
  start: number;
  end: number;
  text: string;
  width: number;
  estimated: boolean;
  controls: DialogueControl[];
};
type Page = { start: number; rows: DialogueRow[]; extraLine: boolean };

function measure(text: string, layout: Layout, row: DialogueRow) {
  let total = 0;
  for (const character of text.normalize('NFC')) {
    const advance = latinAdvance(character, layout.za);
    if (advance) {
      // Round each advance at the native size before summing the row.
      total += Math.round(advance * layout.size / 1000);
    } else {
      // Ruby, regional fonts, icons and substituted values can change the fit.
      row.estimated = true;
      if (!/\p{Mark}/u.test(character)) total += layout.size;
    }
  }
  return total;
}

// Offsets are in the textarea's display value. A clear or scroll normally
// includes a trailing line break. The pair advances the dialogue only once.
export function paginateDialogue(value: string, layout: Layout) {
  const pages: Page[] = [];
  const newRow = (start: number): DialogueRow => ({
    start, end: start, text: '', width: 0, estimated: false, controls: []
  });
  let row = newRow(0);
  let page: Page = { start: 0, rows: [row], extraLine: false };
  pages.push(page);

  // Keep the input offsets and their rendered spans together. The icons live
  // outside the text pane. Only what the game draws goes into the measurement.
  function control(kind: DialogueControl['kind'], start: number, end: number, rendered = '') {
    row.controls.push({ kind, start, end, offset: row.text.length, length: rendered.length });
    row.text += rendered;
  }

  const tokens = /\\[cr]\n?|\n|\\[\\[{t]|\{([^{}|\n]+)\|(?:\\[^\n]|[^{}\\\n])*\}|\[(?:WAIT \d+|~ \d+|VAR ([\da-fA-F]{4})(?:\(([\da-fA-F,]*)\))?)\]|./gu;
  let match: RegExpExecArray | null;
  while ((match = tokens.exec(value))) {
    const [token, base, code, args] = match;
    const start = match.index;
    const end = tokens.lastIndex;
    const scroll = token.startsWith('\\r');
    const clear = token.startsWith('\\c');
    if (scroll || clear || token === '\n') {
      if (clear || scroll) control(scroll ? 'waitScroll' : 'waitClear', start, start + 2);
      const newline = token.endsWith('\n');
      if (newline) control('lineBreak', end - 1, end);
      if (!newline && end === value.length) break;
      row.end = newline ? end - 1 : end;
      row.width = measure(row.text, layout, row);
      const next = newRow(end);
      if (clear || scroll || page.rows.length === 2) {
        page = {
          start: end,
          rows: scroll ? [row, next] : [next],
          extraLine: !scroll && !clear
        };
        pages.push(page);
      } else {
        page.rows.push(next);
      }
      row = next;
    } else if (base !== undefined) {
      row.estimated = true;
      control('ruby', start, end, base);
    } else if (code) {
      // Speaker labels and colour changes draw no text inside the box.
      if (code === '0114' || code.toUpperCase() === 'FF00') {
        control('variable', start, end);
        continue;
      }
      row.estimated = true;
      // 1100 stores two literal alternatives after the control. The packed
      // lengths are UTF-16 counts, with the first alternative in the low byte.
      const lengths = args?.split(',')[1];
      if (code === '1100' && lengths?.length === 4) {
        const first = parseInt(lengths.slice(2), 16);
        const second = parseInt(lengths.slice(0, 2), 16);
        const a = value.slice(end, end + first);
        const b = value.slice(end + first, end + first + second);
        if (b.length === second && !/[\n\\[{]/.test(a + b)) {
          tokens.lastIndex += first + second;
          control('variable', start, tokens.lastIndex, measure(a, layout, row) >= measure(b, layout, row) ? a : b);
          continue;
        }
      }
      control('variable', start, end, code.toUpperCase() === 'BD06' ? '' : '◇');
    } else if (token === '\\t' || token === '\t') {
      row.estimated = true;
      control('tab', start, end, '    ');
    } else if (token.length > 1 && token.startsWith('\\')) {
      control('literal', start, end, token.slice(1));
    } else if (token.startsWith('[WAIT ')) {
      control('timedWait', start, end);
    } else if (token.startsWith('[~ ')) {
      control('indexedBlank', start, end);
    } else {
      row.text += token;
    }
  }
  row.end = value.length;
  row.width = measure(row.text, layout, row);
  return pages;
}
