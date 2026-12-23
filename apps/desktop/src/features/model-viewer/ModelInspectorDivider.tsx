/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useRef, useState, type RefObject } from 'react';
import { useLocalization } from '../../localization';

export function ModelInspectorDivider({ inspector, onResize, target="model-inspector" }: {
  target?: string;
  inspector: RefObject<HTMLElement | null>;
  onResize: (width: number | null) => void;
}) {
  const { t } = useLocalization();
  const divider = useRef<HTMLDivElement>(null);
  const drag = useRef<{ start: number; width: number } | null>(null);
  const [bounds, setBounds] = useState({ min: 0, max: 0, width: 0 });
  useEffect(() => {
    const handle = divider.current!;
    const stage = handle.parentElement!;
    const panel = inspector.current;
    if (!panel) return;
    const observer = new ResizeObserver(() => {
      const width = stage.clientWidth;
      const rem = parseFloat(getComputedStyle(document.documentElement).fontSize);
      setBounds({
        min: Math.round(Math.min(19 * rem, width * .42)),
        max: Math.round(width * .46),
        width: Math.round(panel.getBoundingClientRect().width),
      });
    });
    observer.observe(stage);
    observer.observe(panel, { box: 'border-box' });
    return () => observer.disconnect();
  }, [inspector]);
  const resize = (width: number) => onResize(Math.max(bounds.min, Math.min(bounds.max, width)));
  return <div ref={divider} className="model-inspector-divider" role="separator" tabIndex={0} aria-orientation="vertical"
    aria-label={t('modelWorkspace.resizeInspector')} title={t('modelWorkspace.resizeInspector')} aria-controls={target}
    aria-valuemin={bounds.min} aria-valuemax={bounds.max} aria-valuenow={bounds.width}
    onPointerDown={event => {
      if (event.button !== 0 || !event.isPrimary || !inspector.current) return;
      event.currentTarget.setPointerCapture(event.pointerId);
      drag.current = { start: event.clientX, width: inspector.current.getBoundingClientRect().width };
    }}
    onPointerMove={event => {
      if (drag.current && event.currentTarget.hasPointerCapture(event.pointerId))
        resize(drag.current.width + drag.current.start - event.clientX);
    }}
    onLostPointerCapture={() => { drag.current = null; }}
    onDoubleClick={() => onResize(null)}
    onKeyDown={event => {
      switch (event.key) {
        case 'ArrowLeft': resize(bounds.width + 16); break;
        case 'ArrowRight': resize(bounds.width - 16); break;
        case 'Home': resize(bounds.min); break;
        case 'End': resize(bounds.max); break;
        case 'Enter': onResize(null); break;
        default: return;
      }
      event.preventDefault();
    }} />;
}
