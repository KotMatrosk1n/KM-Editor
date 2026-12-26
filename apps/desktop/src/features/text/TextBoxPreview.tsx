/* SPDX-License-Identifier: GPL-3.0-only */

import {
  useLayoutEffect, useMemo, useRef, useState, type ComponentProps, type PointerEvent, type RefObject
} from 'react';
import {
  ArrowRightToLine, ArrowUpFromLine, Braces, ChevronLeft, ChevronRight, CodeXml,
  CornerDownLeft, Eraser, Languages, MessageSquareText, SquareDashed, Timer
} from 'lucide-react';
import type { ProjectGame } from '../../bridge/contracts';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { useLocalization } from '../../localization';
import { dialogueLayout, paginateDialogue, type DialogueRow } from './dialogueLayout';
import {
  alignSelection, controlStep, displayOffset, glyphX, hitTest, selectionAnchor, selectionCaret, setRange, sourceOffset
} from './dialogueSelection';
import './textBoxPreview.css';

export const textControlIcons = {
  lineBreak: CornerDownLeft, tab: ArrowRightToLine, waitClear: Eraser, waitScroll: ArrowUpFromLine,
  timedWait: Timer, indexedBlank: SquareDashed, variable: Braces, ruby: Languages, literal: CodeXml
};

type PreviewProps = {
  game: Exclude<ProjectGame, 'pla'>;
  language: string;
  sourceFile: string;
  input: ComponentProps<'textarea'> & {
    ref: RefObject<HTMLTextAreaElement | null>;
    value: string;
  };
};

export function TextBoxPreview({ originalValue, ...props }: PreviewProps & { originalValue: string }) {
  const { t } = useLocalization();
  const [compare, setCompare] = useState(false);
  // Descriptions and other multi-line panels have their own layout. Only use
  // the dialogue ruler for these when the user asks for it.
  const comparisonOnly = useMemo(() => {
    if (/(?:^|[/\\])(?:\w*info|zukan_comment_\w+|(?:load_)?tips|questlist_\w+)\.dat$/i.test(props.sourceFile)) {
      return true;
    }
    return originalValue.split(/\\[cr](?:\\n)?/).some((part) => part.split('\\n', 3).length === 3);
  }, [props.sourceFile, originalValue]);

  if (!comparisonOnly) return <DialoguePreview {...props} />;
  return (
    <>
      <label className="text-box-compare">
        <input type="checkbox" checked={compare} onChange={(event) => setCompare(event.target.checked)} />
        {t('text.box.compare')}
      </label>
      {compare ? <DialoguePreview {...props} /> : <textarea {...props.input} rows={4} />}
    </>
  );
}

function DialoguePreview({ game, language, sourceFile, input }: PreviewProps) {
  const { t } = useLocalization();
  const { value, ref: textarea } = input;
  const paper = useRef<HTMLDivElement>(null);
  const dragAnchor = useRef(0);
  const sourceButton = useRef<HTMLButtonElement>(null);
  const [source, setSource] = useState(false);
  const [selection, setSelection] = useState({ start: 0, end: 0 });
  const [battle, setBattle] = useState(() =>
    game !== 'za' && /(?:^|[/\\])btl_(?:std|attack)\.dat$/i.test(sourceFile)
  );
  const [index, setIndex] = useState(0);
  const layouts = useMemo(() => [
    { value: 'dialogue', label: t('text.box.dialogue') },
    { value: 'battle', label: t('text.box.battle') }
  ], [t]);
  const layout = useMemo(
    () => dialogueLayout(game, battle, sourceFile, language),
    [game, battle, sourceFile, language]
  );
  const pages = useMemo(() => paginateDialogue(value, layout), [value, layout]);
  // A scroll carries the preceding row forward. Index its controls only once.
  const controls = useMemo(() => pages.flatMap((item) =>
    item.rows.flatMap((row) => row.start < item.start ? [] : row.controls)
  ), [pages]);
  const current = Math.min(index, pages.length - 1);
  const page = pages[current];
  // At a scroll with no following newline the carried row ends exactly
  // where the new row starts. The caret belongs to the new row.
  const activeLine = page.rows[1] && selection.start >= page.rows[1].start ? 1 : 0;
  const cursor = selection.start === selection.end ? selection.start : null;
  // The game sets one horizontal scale for the whole message, including
  // pages after a wait. A short first page can still look compressed.
  const { scale, widestPage, extraPage } = useMemo(() => {
    let widest = layout.width;
    let widestPage = -1;
    let extraPage = -1;
    pages.forEach((item, position) => {
      if (item.extraLine && extraPage === -1) extraPage = position;
      for (const row of item.rows) {
        if (row.width > widest) {
          widest = row.width;
          widestPage = position;
        }
      }
    });
    return { scale: layout.width / widest, widestPage, extraPage };
  }, [pages, layout.width]);

  // One native field lets selections, undo and paste cross page boundaries.
  // Keep a carried line on screen when editing the top row after a scroll.
  useLayoutEffect(() => {
    const field = textarea.current;
    if (!field) return;
    function followCaret() {
      if (!field || field !== document.activeElement) return;
      if (!source) alignSelection(field, controls);
      const caret = selectionCaret(field);
      const { selectionStart: start, selectionEnd: end } = field;
      setSelection((old) => old.start === start && old.end === end ? old : { start, end });
      setIndex((previous) => {
        const visible = pages[previous];
        if (visible && caret >= visible.rows[0].start && caret < (pages[previous + 1]?.start ?? Infinity)) {
          return previous;
        }
        let position = 0;
        while (position + 1 < pages.length && pages[position + 1].start <= caret) position++;
        return position;
      });
    }
    if (document.activeElement === sourceButton.current) {
      field.focus({ preventScroll: true });
    }
    followCaret();
    field.addEventListener('focus', followCaret);
    field.addEventListener('selectionchange', followCaret);
    field.addEventListener('select', followCaret);
    return () => {
      field.removeEventListener('focus', followCaret);
      field.removeEventListener('selectionchange', followCaret);
      field.removeEventListener('select', followCaret);
    };
  }, [pages, textarea, source, controls]);

  function point(event: PointerEvent<HTMLTextAreaElement>) {
    const lines = paper.current!.querySelectorAll<SVGSVGElement>('.text-box-line svg');
    const line = event.clientY < lines[1].getBoundingClientRect().top ? 0 : 1;
    const row = page.rows[line];
    return row ? hitTest(row, lines[line], event.clientX) : page.rows[0].end;
  }

  const previewEvents: ComponentProps<'textarea'> = {
    onPointerDown(event) {
      if (event.button !== 0) return;
      event.preventDefault();
      const field = event.currentTarget;
      const position = point(event);
      field.setPointerCapture(event.pointerId);
      dragAnchor.current = event.shiftKey ? selectionAnchor(field) : position;
      select(dragAnchor.current, position);
    },
    onPointerMove(event) {
      const field = event.currentTarget;
      if (event.buttons === 1 && field.hasPointerCapture(event.pointerId)) {
        setRange(field, dragAnchor.current, point(event));
      }
    },
    onClick(event) {
      if (event.detail < 2) return;
      const position = selectionCaret(event.currentTarget);
      const row = page.rows[1] && position >= page.rows[1].start ? page.rows[1] : page.rows[0];
      if (event.detail >= 3) return select(row.start, row.end);
      const word = new Intl.Segmenter(undefined, { granularity: 'word' })
        .segment(row.text).containing(displayOffset(row, position));
      if (word) select(sourceOffset(row, word.index), sourceOffset(row, word.index + word.segment.length, true));
    },
    onKeyDown(event) {
      if (event.nativeEvent.isComposing || event.altKey || event.metaKey) return;
      const field = event.currentTarget;
      const deleting = event.key === 'Backspace' || event.key === 'Delete';
      if (!deleting && event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;
      if ((deleting || !event.shiftKey) && field.selectionStart !== field.selectionEnd) return;

      const backward = event.key === 'ArrowLeft' || event.key === 'Backspace';
      const target = controlStep(field, controls, backward, event.ctrlKey);
      if (target === undefined) return;
      // Let the native delete command remove the range so undo still works.
      if (!deleting) event.preventDefault();
      setRange(field, deleting || event.shiftKey ? selectionAnchor(field) : target, target);
    }
  };

  function goToPage(position: number, edit = false) {
    const start = pages[position].start;
    setIndex(position);
    if (edit) {
      select(start);
    } else {
      // Let the browser finish blurring the old page before positioning
      // toolbar insertions. Keep keyboard focus on the page controls.
      const field = textarea.current;
      window.requestAnimationFrame(() => {
        if (field && field === textarea.current && field !== document.activeElement) {
          field.setSelectionRange(start, start);
        }
      });
    }
  }

  function select(anchor: number, caret = anchor) {
    const field = textarea.current;
    if (!field || field.disabled) return;
    setRange(field, anchor, caret);
    field.focus({ preventScroll: true });
  }

  return (
    <section className="text-box-preview" aria-label={t('text.box.title')}>
      <div className="text-box-heading">
        <MessageSquareText size={16} aria-hidden="true" />
        {game === 'za' ? <strong>{t('text.box.dialogue')}</strong> : (
          <SearchableOptionInput
            ariaLabel={t('text.box.title')}
            disabled={false}
            isFiniteCatalog
            localizeOptions={false}
            options={layouts}
            value={battle ? 'battle' : 'dialogue'}
            onChange={(value) => setBattle(value === 'battle')}
          />
        )}
        <span>{layout.width} × 2</span>
        <button type="button" ref={sourceButton} className="text-box-source" aria-pressed={source}
          title={t('text.box.source')} aria-label={t('text.box.source')}
          onClick={() => setSource(!source)}><CodeXml size={16} /></button>
        {!source && pages.length > 1 && (
          <div className="text-box-pages">
            <button type="button" aria-label={t('text.box.previous')} disabled={current === 0}
              onClick={() => goToPage(current - 1)}><ChevronLeft size={15} /></button>
            <span>{current + 1} / {pages.length}</span>
            <button type="button" aria-label={t('text.box.next')} disabled={current === pages.length - 1}
              onClick={() => goToPage(current + 1)}><ChevronRight size={15} /></button>
          </div>
        )}
      </div>
      <div className="text-box-paper" data-source={source} ref={paper} data-localization-ignore="true">
        {!source && [0, 1].map((line) => {
          const row = page.rows[line];
          return (
            <PreviewLine
              key={line}
              row={row}
              layout={layout}
              scale={scale}
              selection={selection}
              over={(row?.width ?? 0) > layout.width || (page.extraLine && line === 0)}
              active={line === activeLine}
            />
          );
        })}
        <textarea
          {...input}
          {...(source ? {} : previewEvents)}
          rows={source ? 5 : 2}
          wrap={source ? 'soft' : 'off'}
          data-preserve-selection=""
          className="text-box-input"
        />
      </div>
      {!source && (
        <div className="text-box-meters">
          {[0, 1].map((line) => {
            const row = page.rows[line];
            const width = row?.width ?? 0;
            return (
              <div key={line} className="text-box-meter" data-over={width > layout.width}>
                <span className="text-box-index">0{line + 1}</span>
                <span className="text-box-track">
                  <span style={{ width: Math.min(100, width / layout.width * 100) + '%' }} />
                </span>
                <span className="text-box-count">{row?.estimated && '≈'}{width} / {layout.width}</span>
                {row?.controls.map((token) => {
                  const Icon = textControlIcons[token.kind];
                  const code = token.kind === 'lineBreak' ? '\\n' : value.slice(token.start, token.end);
                  const label = t(`text.controls.${token.kind}.label`) + ' (' + code + ')';
                  return (
                    <button type="button" className="text-box-token" key={token.start}
                      title={label} aria-label={label} disabled={input.disabled}
                      data-selected={selection.start <= token.start && selection.end >= token.end}
                      data-cursor={cursor === token.start ? 'before' : cursor === token.end ? 'after' : undefined}
                      onClick={() => select(token.end, token.start)}>
                      <Icon size={15} aria-hidden="true" />
                    </button>
                  );
                })}
              </div>
            );
          })}
        </div>
      )}
      <div className="text-box-notes">
        {extraPage >= 0 && (
          <button type="button" onClick={() => goToPage(extraPage, true)}>
            {t('text.box.rows', { page: extraPage + 1 })}
          </button>
        )}
        {widestPage >= 0 && (
          <button type="button" onClick={() => goToPage(widestPage, true)}>
            {t('text.box.over', {
              page: widestPage + 1,
              percent: Math.max(0.1, Math.round(scale * 1000) / 10)
            })}
          </button>
        )}
        {!source && <span>{t('text.box.guide')}</span>}
        {page.rows.some((row) => row.estimated) && <span>{t('text.box.variable')}</span>}
      </div>
    </section>
  );
}

function PreviewLine({ row, layout, scale, selection, over, active }: {
  row?: DialogueRow;
  layout: ReturnType<typeof dialogueLayout>;
  scale: number;
  selection: { start: number; end: number };
  over: boolean;
  active: boolean;
}) {
  const line = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const element = line.current;
    if (!element || !row) return;
    const text = element.querySelector('text');
    const x = (position: number) => glyphX(text, displayOffset(row, position)) * 100 / layout.width;
    element.style.setProperty('--selection-start', x(selection.start) + '%');
    element.style.setProperty('--selection-end', x(selection.end) + '%');
  }, [row, layout, scale, selection]);

  return (
    <div className="text-box-line" ref={line} aria-hidden="true"
      data-over={over}
      data-caret={active && !!row && selection.start >= row.start && selection.start <= row.end &&
        (selection.start === selection.end || displayOffset(row, selection.start) === displayOffset(row, selection.end))}>
      <svg viewBox={'0 0 ' + layout.width + ' ' + layout.size * 1.35}>
        {row && row.width > 0 && (
          <text x="0" y={layout.size} fontSize={layout.size}
            textLength={row.width * scale} lengthAdjust="spacingAndGlyphs">{row.text}</text>
        )}
      </svg>
    </div>
  );
}
