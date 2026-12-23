/* SPDX-License-Identifier: GPL-3.0-only */
import { TimelinePosition } from './TimelinePosition';
import { useMemo, useState, type PointerEvent } from 'react';
import { useLocalization } from '../../localization';
import { channelId, curve, groupKeys, keyId, paths, upsert, type Key, type Path, type Rig, type Sheet } from './motion';
import { OriginalCurve, OriginalKeys, originalCurveHeight, type ClipKeys } from './MotionReference';

type Point = { x: number; y: number };
type Drag = { start: Point; point: Point; move: boolean; copy: boolean; ids: string[] };
type Row = { bone: string; path: Path; original?: ClipKeys; edits?: Key[] };
const rowHeight = 22;
const curveHeight = 88;

export function MotionSheet({ keys, channel, frame, last, selected, markers, disabled, select, change, seek, focus,
  rig, bone, transform, showOriginal, setShowOriginal }: {
  keys: Key[]; channel: Key[]; frame: number; last: number; selected: string[]; markers: Sheet['markers']; disabled: boolean;
  rig: Rig; bone?: number; transform: Path; showOriginal: boolean; setShowOriginal: (show: boolean) => void;
  select: (ids: string[]) => void; change: (keys: Key[]) => void; seek: (n: number) => void; focus: (key: Key) => void;
}) {
  const { t } = useLocalization();
  const [axis, setAxis] = useState(-1);
  const [drag, setDrag] = useState<Drag>();
  const [zoom, setZoom] = useState(1);
  const dopeSheet = axis < 0;
  const visible = dopeSheet ? keys : channel;
  const rows = useMemo(() => {
    const rows = new Map<string, Row>();
    if (dopeSheet && showOriginal) {
      for (const track of rig.clip.tracks) {
        const name = rig.bones[track.bone].name;
        for (const path of paths) {
          if (track[path].length) rows.set(channelId(name, path), { bone: name, path, original: track[path] });
        }
      }
    }
    for (const [id, edits] of groupKeys(visible)) {
      const [{ bone, path }] = edits;
      rows.set(id, { bone, path, original: rows.get(id)?.original, edits });
    }
    return [...rows.values()];
  }, [dopeSheet, showOriginal, rig, visible]);
  const [windowY, setWindowY] = useState([0, 200]);
  const hasOriginalCurve = !dopeSheet && showOriginal && bone !== undefined;
  const editTop = hasOriginalCurve ? originalCurveHeight + 18 : 0;
  const height = dopeSheet ? Math.max(rowHeight * 2, rows.length * rowHeight) :
    hasOriginalCurve && !channel.length ? originalCurveHeight : editTop + curveHeight;
  const length = Math.max(last, 1);
  const x = (n: number) => n * 100 / length;
  let min = -1, max = 1;
  if (axis >= 0) for (const k of channel) { min = Math.min(min, k.value[axis]); max = Math.max(max, k.value[axis]); }
  const y = (value: number, row: number) => dopeSheet ? (row + .5) * rowHeight :
    editTop + 8 + (max - value) * (curveHeight - 16) / (max - min);
  const points = useMemo(() => rows.flatMap(({ edits }, i) => (edits ?? []).map(k => ({
    k, x: x(k.frame), y: y(k.value[axis], i), id: keyId(k)
  }))), [rows, axis, length, editTop, min, max]);
  const displayed = useMemo(() => axis >= 0 || points.length < 1500 ? points :
    points.filter(p => p.y >= windowY[0] && p.y <= windowY[1]), [axis, points, windowY]);
  const position = (e: PointerEvent): Point => {
    const box = e.currentTarget.getBoundingClientRect();
    return { x: (e.clientX - box.left) * 100 / box.width, y: e.clientY - box.top };
  };
  const release = (event: PointerEvent) => {
    if (!drag) return;
    setDrag(undefined);
    const { start, ids } = drag, point = position(event);
    const dx = Math.round((point.x - start.x) * length / 100);
    if (!drag.move) {
      if (!dx && Math.abs(point.y - start.y) < 4) {
        select([]); seek(Math.max(0, Math.min(last, Math.round(point.x * length / 100))));
      } else select(points.filter(p => (p.x - point.x) * (p.x - start.x) <= 0 && (p.y - point.y) * (p.y - start.y) <= 0).map(p => p.id));
      return;
    }
    if (disabled || (!dx && (axis < 0 || Math.abs(point.y - start.y) < 2))) return;
    const moving = new Set(ids);
    const moved = keys.filter(k => moving.has(keyId(k))).map(k => {
      const value: Key['value'] = [...k.value];
      if (axis >= 0) value[axis] += (start.y - point.y) * (max - min) / (curveHeight - 16);
      return { ...k, value, frame: k.frame + dx };
    });
    if (moved.some(k => k.frame < 0 || k.frame > last)) return;
    change(upsert(drag.copy ? keys : keys.filter(k => !moving.has(keyId(k))), moved));
    select(moved.map(keyId));
  };
  const highlight = new Set(selected);
  const steps = Math.min(length, 600);
  const editLine = dopeSheet || !channel.length ? '' : Array.from({ length: steps + 1 }, (_, i) => {
    const f = length * i / steps;
    return x(f) + ',' + y(curve(channel, f)[axis], 0);
  }).join(' ');
  return <section className="motion-sheet">
    <div className="motion-controls">
      {[-1, 0, 1, 2].map(i => <button key={i} type="button" aria-pressed={axis === i}
        onClick={() => { setAxis(i); select([]); }}>{i < 0 ? t('motion.sheet') : t('motion.curve') + ' ' + 'XYZ'[i]}</button>)}
      <label><input type="checkbox" checked={showOriginal} onChange={e => setShowOriginal(e.target.checked)} />
        {t('motion.originalAnimation')}</label>
      <input type="range" min={1} max={8} value={zoom} aria-label={t('motion.zoom')} onChange={e => setZoom(+e.target.value)} />
      <small>{t('motion.editKeys')} {selected.length} / {visible.length}</small>
    </div>
    <div className={hasOriginalCurve && channel.length ? "motion-scroll motion-scroll--comparison" : "motion-scroll"} onScroll={e => {
      const { scrollTop, clientHeight } = e.currentTarget;
      setWindowY([scrollTop - 44, scrollTop + clientHeight + 44]);
    }}>
      <div style={{ width: zoom * 100 + '%', paddingInline: 8 }}>
        <div className="motion-grid" style={{ height }}
          onPointerDown={e => {
            if (e.button !== 0) return;
            const point = position(e), hit = (e.target as HTMLElement).closest('button')?.dataset.key;
            const k = points.find(p => p.id === hit)?.k;
            const ids = hit && !e.shiftKey && highlight.has(hit) ? selected : hit ? [...(e.shiftKey ? selected : []), hit] : [];
            e.currentTarget.setPointerCapture(e.pointerId);
            if (k) { focus(k); seek(k.frame); select(ids); }
            setDrag({ start: point, point, move: !!hit, copy: e.altKey, ids });
          }}
          onPointerMove={e => { if (drag) setDrag({ ...drag, point: position(e) }); }}
          onPointerCancel={() => setDrag(undefined)} onPointerUp={release}>
          {dopeSheet && rows.map((row, i) => {
            const top = i * rowHeight;
            if (top + rowHeight < windowY[0] || top > windowY[1]) return null;
            return <div key={channelId(row.bone, row.path)}>
              <small style={{ top }}>{row.bone} · {t('motion.' + row.path)}</small>
              {row.original && <OriginalKeys keys={row.original} length={length} top={top + 16} zoom={zoom} />}
            </div>;
          })}
          {hasOriginalCurve && <OriginalCurve rig={rig} bone={bone} transform={transform} axis={axis}
            length={length} label={t('motion.originalAnimation')} />}
          {editLine && <>
            {hasOriginalCurve && <span className="motion-curve-label motion-curve-label--edits"
              style={{ top: originalCurveHeight }}>{t('motion.editOffsets')}</span>}
            <svg className="motion-edit-curve" aria-hidden="true" viewBox={'0 0 100 ' + height}
              preserveAspectRatio="none" width="100%" height={height}>
              <polyline points={editLine} stroke={['#ec7979','#85ce90','#81bfff'][axis]}
                vectorEffect="non-scaling-stroke" strokeWidth="2" fill="none" />
            </svg>
          </>}
          {markers.map((m, i) => <span className="motion-flag" key={i} style={{ left: x(m.frame) + '%' }} title={m.name} />)}
          <span className="motion-playhead" style={{ left: x(frame) + '%' }} />
          {displayed.map(p => <TimelinePosition key={p.id} left={p.x + '%'} top={p.y}>
            <button type="button" data-key={p.id} aria-pressed={highlight.has(p.id)}
              title={p.k.bone + ' · ' + t('motion.' + p.k.path) + ' · ' + p.k.frame}
              onClick={e => { if (!e.detail) { select([p.id]); focus(p.k); seek(p.k.frame); } }} />
          </TimelinePosition>)}
          {drag && !drag.move && <span className="motion-marquee" style={{
            left: Math.min(drag.start.x, drag.point.x) + '%', top: Math.min(drag.start.y, drag.point.y),
            width: Math.abs(drag.point.x - drag.start.x) + '%', height: Math.abs(drag.start.y - drag.point.y)
          }} />}
        </div>
      </div>
    </div>
  </section>;
}
