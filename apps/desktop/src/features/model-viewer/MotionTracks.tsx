/* SPDX-License-Identifier: GPL-3.0-only */
import { TimelinePosition } from './TimelinePosition';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { Presets } from './ModelProjects';
import { createPortal } from 'react-dom';
import { useState } from 'react';
import { useLocalization } from '../../localization';
import { MotionCues } from './MotionCues';
import type { ProjectPaths } from '../../bridge/contracts';
import { NumberDraftInput } from '../../components/NumberDraftInput';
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
        <CatalogOptionInput site="motion-cue-kind" label={t('mesh.cue')}
          value={kind}
          options={['marker', 'effect', 'camera', 'action', 'sound'].map(value => ({ value, label: t('mesh.' + value) }))}
          onChange={choiceValue => setKind(choiceValue as typeof kind)} />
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
      {row.keys.map((k, n) => <TimelinePosition key={n} left={position(k.frame)} top={11}>
        <button type="button" data-key={n} title={t('modelWorkspace.frame') + ' ' + k.frame}
          aria-pressed={index === n} onClick={() => jump(n)} />
      </TimelinePosition>)}
      <span className="motion-playhead" style={{ left: position(frame) }} />
    </div>, timeline)}
    <details onToggle={event => setOpen(event.currentTarget.open)}><summary>{t('motion.tracks')} · {rig.clip.materials.length + rig.clip.visibility.length}</summary>
      {missing.length > 0 && <small role="status">{t('motion.unbound')} {missing.join(', ')}</small>}
      {row && key && <div className="motion-signals">
        <small>{t('motion.sampleHelp')}</small>
        {rig.signals && rig.signals.bindings.length > 1 && <small role="status">{t('motion.shared')} {rig.signals.bindings.join(', ')}</small>}
        <div className="motion-controls">
          <CatalogOptionInput site="motion-track" label={t('motion.tracks')}
            value={target}
            options={rows.map((r, value) => ({ value, label: r.name + ' · ' + r.parameter + (r.axis < 0 ? '' : ' ' + 'XYZW'[r.axis]) }))}
            onChange={choiceValue => setTarget(+choiceValue)} />
        </div>
        <div className="motion-controls">
          <CatalogOptionInput site="motion-track-frame" label={t('modelWorkspace.frame')}
            value={index}
            options={row.keys.map((k, value) => ({ value, label: t('modelWorkspace.frame') + ' ' + +k.frame.toFixed(3) }))}
            onChange={choiceValue => {
            jump(+choiceValue);
          }} />
          <label>{row.axis < 0 ? <input type="checkbox" checked={!!value} onChange={e => change(+e.target.checked)} /> :
            <NumberDraftInput key={row.row + '.' + index} min={-1000000} max={1000000} value={value} step={.01} onChange={change} />}{row.parameter}</label>
          <button type="button" disabled={!active} onClick={() => change(key.value[0])}>{t('motion.reset')}</button>
        </div>
        <Presets kind="expressions" label={t('mesh.expressions')} disabled={playing}
          read={()=>rows.flatMap(r=>{
            const n=r.keys.reduce((last,k,i)=>k.frame<=frame?i:last,-1);
            return n<0?[]:[{name:r.name,parameter:r.parameter,axis:r.axis,
              value:edits.find(e=>e.row===r.row&&e.index===n)?.value??r.keys[n].value[0]}];
          })}
          apply={values=>{
            const next=edits.slice();
            let matched=0;
            for(const r of rows){
              const n=r.keys.reduce((last,k,i)=>k.frame<=frame?i:last,-1);
              const source=values.filter(v=>v.name===r.name&&v.parameter===r.parameter&&v.axis===r.axis);
              if(n<0||source.length!==1)continue;
              matched++;
              const prev=next.findIndex(e=>e.row===r.row&&e.index===n);
              if(prev>=0)next.splice(prev,1);
              if(source[0].value!==r.keys[n].value[0])next.push({row:r.row,index:n,value:source[0].value});
            }
            if(!matched)throw Error();
            update({...sheet,signals:next});
          }}/>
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
