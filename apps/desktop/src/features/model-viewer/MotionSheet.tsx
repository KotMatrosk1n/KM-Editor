/* SPDX-License-Identifier: GPL-3.0-only */
import { useMemo, useState, type PointerEvent } from 'react';
import { useLocalization } from '../../localization';
import { curve, groupKeys, keyId, upsert, type Key, type Sheet } from './motion';

type Point = { x: number; y: number };
type Drag = { start: Point; point: Point; move: boolean; copy: boolean; ids: string[] };
export function MotionSheet({ keys, channel, frame, last, selected, markers, disabled, select, change, seek, focus }: {
  keys: Key[]; channel: Key[]; frame: number; last: number; selected: string[]; markers: Sheet['markers']; disabled: boolean;
  select: (ids: string[]) => void; change: (keys: Key[]) => void; seek: (n: number) => void; focus: (key: Key) => void;
}) {
  const { t } = useLocalization();
  const [axis, setAxis] = useState(-1);
  const [drag, setDrag] = useState<Drag>();
  const [zoom, setZoom] = useState(1);
  const visible = axis < 0 ? keys : channel;
  const tracks = useMemo(() => [...groupKeys(visible).values()], [visible]);
  const [windowY, setWindowY] = useState([0, 200]);
  const height = axis < 0 ? Math.max(44, tracks.length * 22) : 88;
  const length = Math.max(last, 1);
  const x = (n: number) => n * 100 / length;
  let min = -1, max = 1;
  if (axis >= 0) for (const k of channel) { min = Math.min(min, k.value[axis]); max = Math.max(max, k.value[axis]); }
  const y = (k: Key, i: number) => axis < 0 ? 11 + i * 22 : 8 + (max - k.value[axis]) * (height - 16) / (max - min);
  const points = useMemo(() => tracks.flatMap((track, i) => track.map(k => ({
    k, x: x(k.frame), y: y(k, i), id: keyId(k)
  }))), [tracks, axis, length, height, min, max]);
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
      if (axis >= 0) value[axis] += (start.y - point.y) * (max - min) / (height - 16);
      return { ...k, value, frame: k.frame + dx };
    });
    if (moved.some(k => k.frame < 0 || k.frame > last)) return;
    change(upsert(drag.copy ? keys : keys.filter(k => !moving.has(keyId(k))), moved));
    select(moved.map(keyId));
  };
  const highlight = new Set(selected);
  const path = axis < 0 || !channel.length ? '' : Array.from({ length: Math.min(length, 600) + 1 }, (_, i) => {
    const f = length * i / Math.min(length, 600);
    return x(f) + ',' + y({ ...channel[0], value: curve(channel, f) }, 0);
  }).join(' ');
  return <section className="motion-sheet">
    <div className="motion-controls">
      {[-1, 0, 1, 2].map(i => <button key={i} type="button" aria-pressed={axis === i}
        onClick={() => { setAxis(i); select([]); }}>{i < 0 ? t('motion.sheet') : t('motion.curve') + ' ' + 'XYZ'[i]}</button>)}
      <input type="range" min={1} max={8} value={zoom} aria-label={t('motion.zoom')} onChange={e => setZoom(+e.target.value)} />
      <small>{selected.length} / {visible.length}</small>
    </div>
    <div className="motion-scroll" onScroll={e => {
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
          {axis < 0 && tracks.map(([k], i) => <small key={keyId(k)} style={{ top: 22 * i }}>{k.bone} · {t('motion.' + k.path)}</small>)}
          {path && <svg viewBox={`0 0 100 ${height}`} preserveAspectRatio="none" width="100%" height={height}>
            <polyline points={path} stroke={['#ec7979','#85ce90','#81bfff'][axis]} vectorEffect="non-scaling-stroke" strokeWidth="2" fill="none" />
          </svg>}
          {markers.map((m, i) => <span className="motion-flag" key={i} style={{ left: x(m.frame) + '%' }} title={m.name} />)}
          <span className="motion-playhead" style={{ left: x(frame) + '%' }} />
          {displayed.map(p => <button type="button" key={p.id} data-key={p.id} aria-pressed={highlight.has(p.id)}
            title={p.k.bone + ' · ' + t('motion.' + p.k.path) + ' · ' + p.k.frame}
            style={{ left: p.x + '%', top: p.y }} onClick={e => { if (!e.detail) { select([p.id]); focus(p.k); seek(p.k.frame); } }} />)}
          {drag && !drag.move && <span className="motion-marquee" style={{
            left: Math.min(drag.start.x, drag.point.x) + '%', top: Math.min(drag.start.y, drag.point.y),
            width: Math.abs(drag.point.x - drag.start.x) + '%', height: Math.abs(drag.start.y - drag.point.y)
          }} />}
        </div>
      </div>
    </div>
  </section>;
}
