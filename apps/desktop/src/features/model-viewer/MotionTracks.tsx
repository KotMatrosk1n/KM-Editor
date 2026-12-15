/* SPDX-License-Identifier: GPL-3.0-only */
import { createPortal } from 'react-dom';
import { useState } from 'react';
import { useLocalization } from '../../localization';
import { MotionCues } from './MotionCues';
import type { ProjectPaths } from '../../bridge/contracts';
import { MotionNumber } from './MotionNumber';
import { sample, type Rig, type Sheet } from './motion';

export function MotionTracks({ paths, playing, rig, timeline, parts, sheet, frame, seek, update }: {
  paths: ProjectPaths; playing: boolean; timeline: HTMLElement | null; rig: Rig; parts?: { material: string }[]; sheet: Sheet; frame: number; seek: (n: number) => void; update: (s: Sheet, group?: string) => void;
}) {
  const { t } = useLocalization();
  const [open, setOpen] = useState(false);
  const [name, setName] = useState('');
  const [kind,setKind] = useState<NonNullable<Sheet['markers'][number]['kind']>>('marker');
  const add = (marker: Sheet['markers'][number]) => update({ ...sheet, markers: [...sheet.markers,marker].sort((a,b)=>a.frame-b.frame) });
  const [target, setTarget] = useState(0);
  const missing = parts?.length ? [...new Set(rig.clip.materials.map(t => t.material).filter(m =>
    !parts.some(p => p.material === m)))] : [];
  const rows = rig.signals?.rows ?? [];
  const row = rows[target];
  const [picked, setPicked] = useState<{ frame: number; target: number; index: number }>();
  const index = picked?.frame === frame && picked.target === target ? picked.index :
    row?.keys.reduce((found, k, n) => k.frame <= frame ? n : found, 0) ?? 0;
  const key = row?.keys[index];
  const edits = sheet.signals ?? [];
  const active = edits.find(e => e.row === row?.row && e.index === index);
  const value = active?.value ?? key?.value[0];
  const jump = (index: number) => {
    const time = row.keys[index].frame;
    setPicked({ frame: Math.min(rig.clip.frames - 1, Math.round(time)), target, index });
    seek(time);
  };
  const position = (n: number) => Math.max(0, Math.min(100, n * 100 / Math.max(1, rig.clip.frames - 1))) + '%';
  const change = (v: number) => {
    const rest = edits.filter(e => e !== active);
    update({ ...sheet, signals: v === key.value[0] ? rest : [...rest, { row: row.row, index, value: v }] },
      JSON.stringify(['signals', row.row, index]));
  };
  return <>
    <details><summary>{t('modelWorkspace.markers')} · {sheet.markers.length}</summary>
      <div className="motion-controls">
        <select aria-label={t('mesh.cue')} value={kind} onChange={e=>setKind(e.target.value as typeof kind)}>
          {['marker','effect','camera','action','sound'].map(k=><option key={k} value={k}>{t('mesh.'+k)}</option>)}
        </select>
        <input type="text" maxLength={128} aria-label={t('modelWorkspace.markers')} value={name} onChange={e => setName(e.target.value)} />
        <button type="button" disabled={!name.trim() || sheet.markers.length >= 1024} onClick={() => {
          add({ kind, name: name.trim(), frame }); setName('');
        }}>+ {frame}</button>
      </div>
      <MotionCues paths={paths} markers={sheet.markers} frame={frame} playing={playing} add={add}/>
      <small>{t('mesh.cueHelp')}</small>
      {sheet.markers.map((m, i) => <div className="motion-controls" key={i}>
        <button type="button" onClick={() => seek(m.frame)}>{m.kind && t('mesh.'+m.kind)+' / '}{m.name} · {m.frame}</button>
        <button type="button" onClick={() => update({ ...sheet, markers: sheet.markers.filter((_, n) => n !== i) })}>{t('motion.delete')}</button>
      </div>)}
      <small>{t('motion.timing')}</small>
    </details>
    {open && row && timeline && createPortal(<div className="motion-grid motion-samples">
      <small>{row.name} · {row.parameter} {row.axis < 0 ? '' : 'XYZW'[row.axis]}</small>
      {row.keys.map((k, n) => <button type="button" key={n} data-key={n}
        title={t('modelWorkspace.frame') + ' ' + k.frame} aria-pressed={index === n}
        style={{ left: position(k.frame), top: 11 }} onClick={() => jump(n)} />)}
      <span className="motion-playhead" style={{ left: position(frame) }} />
    </div>, timeline)}
    <details onToggle={event => setOpen(event.currentTarget.open)}><summary>{t('motion.tracks')} · {rig.clip.materials.length + rig.clip.visibility.length}</summary>
      {missing.length > 0 && <small role="status">{t('motion.unbound')} {missing.join(', ')}</small>}
      {row && key && <div className="motion-signals">
        <small>{t('motion.sampleHelp')}</small>
        {rig.signals && rig.signals.bindings.length > 1 && <small role="status">{t('motion.shared')} {rig.signals.bindings.join(', ')}</small>}
        <div className="motion-controls">
          <select aria-label={t('motion.tracks')} value={target} onChange={e => setTarget(+e.target.value)}>
            {rows.map((r, i) => <option key={r.row} value={i}>{r.name} · {r.parameter} {r.axis < 0 ? '' : 'XYZW'[r.axis]}</option>)}
          </select>
        </div>
        <div className="motion-controls">
          <select aria-label={t('modelWorkspace.frame')} value={index} onChange={e => {
            jump(+e.target.value);
          }}>
            {row.keys.map((k, n) => <option key={n} value={n}>{t('modelWorkspace.frame')} {+k.frame.toFixed(3)}</option>)}
          </select>
          <label>{row.axis < 0 ? <input type="checkbox" checked={!!value} onChange={e => change(+e.target.checked)} /> :
            <MotionNumber key={row.row + '.' + index} value={value} step={.01} onChange={change} />}{row.parameter}</label>
          <button type="button" disabled={!active} onClick={() => change(key.value[0])}>{t('motion.reset')}</button>
        </div>
      </div>}
      {rig.clip.materials.map((track, i) => <div key={i} className="motion-controls">
        <strong>{track.material} · {track.parameter}</strong>
        <output>{track.channels.map(keys => keys.length ? +sample(keys, frame, false, [0])[0].toFixed(4) : '·').join(' ')}</output>
      </div>)}
      {rig.clip.visibility.map((v, i) => <div key={i} className="motion-controls"><strong>{v.name}</strong>
        <output>{v.keys.filter(k => k.frame <= frame).at(-1)?.value[0] ?? v.keys[0]?.value[0]}</output></div>)}
    </details>
  </>;
}
