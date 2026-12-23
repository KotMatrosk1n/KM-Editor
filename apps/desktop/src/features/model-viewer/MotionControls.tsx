/* SPDX-License-Identifier: GPL-3.0-only */
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { Quaternion } from 'three';
import { useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { useLocalization } from '../../localization';
import type { MotionProps } from './MotionEditor';
import { MotionSheet } from './MotionSheet';
import { degrees, bake, editableBone, blankLayer, curve, evaluator, keyId, loopErrors, mirror, modes, paths, upsert,
  type Key, type Layer, type Path, type Rig, type Sheet, type XYZ } from './motion';
import { offset, pin } from './motionRig';
import { NumberDraftInput } from '../../components/NumberDraftInput';
import { MotionTracks } from './MotionTracks';

export function MotionControls({ rig, sheet, update, preview, timeline, disabled, options, onOptions, viewer, paths: projectPaths,
  showOriginal, setShowOriginal }: MotionProps & {
  preview: (change?: ReturnType<typeof bake>) => void;
  showOriginal: boolean; setShowOriginal: (show: boolean) => void;
  rig: Rig; sheet: Sheet; update: (s: Sheet, group?: string) => void;
}) {
  const { t } = useLocalization();
  const [level, setLevel] = useState(0);
  const [selected, select] = useState<string[]>([]);
  const [path, setPath] = useState<Path>('rotation');
  const [mode, setMode] = useState<Key['mode']>('bezier');
  const [auto, setAuto] = useState(false);
  const [factor, setFactor] = useState(1);
  const [follow, setFollow] = useState(-1);
  const [residual, setResidual] = useState<number>();
  const [end, setEnd] = useState(rig.clip.frames - 1);
  const axes = useRef<(HTMLInputElement | null)[]>([]);
  const [pending, setPending] = useState<{ id: string; value: XYZ }>();
  const last = rig.clip.frames - 1;
  const frame = Math.max(0, Math.min(last, Math.round(viewer.position * rig.clip.rate)));
  const index = Math.min(sheet.layers.length - 1, level);
  const layer = sheet.layers[index];
  const targets = useMemo(() => {
    const present=new Set(rig.clip.tracks.map(track=>track.bone));
    // Keep the usual initial selection. Unanimated bones follow the existing tracks.
    const extra=rig.bones.flatMap((b,i)=>!present.has(i)&&rig.bones.filter(n=>n.name===b.name).length===1?[i]:[]);
    return [...present,...extra].filter(i=>sheet.root||editableBone(rig,i));
  },[rig,sheet.root]);
  const bone = targets.includes(options.bone ?? -1) ? options.bone! : targets[0];
  const name = rig.bones[bone]?.name;
  const channel = useMemo(() => layer.keys.filter(k => k.bone === name && k.path === path), [layer.keys, name, path]);
  const current = channel.find(k => k.frame === frame);
  const id = JSON.stringify([level, name, frame, path]);
  const trying = !!pending && pending.id === id;
  const value = trying ? pending.value : curve(channel, frame);
  useEffect(() => {
    if (pending && !trying) setPending(undefined);
  }, [pending, trying]);
  useEffect(() => {
    if (!trying || !name) return;
    const timer = window.setTimeout(() => {
      try {
        const key = { bone: name, path, frame, value: pending.value, mode };
        const layers = sheet.layers.map((l, i) => i !== index ? l : { ...l, keys: upsert(l.keys, [key]) });
        preview(bake(rig, { ...sheet, layers, signals: rig.id === rig.signals?.id ? sheet.signals : undefined }));
      } catch { preview(); }
    }, 120);
    return () => { window.clearTimeout(timer); preview(); };
  }, [trying, pending, rig, name, path, frame, mode, index, sheet.layers, sheet.signals, preview]);
  const chosen = useMemo(() => new Set(selected), [selected]);
  const picked = useMemo(() => layer.keys.filter(k => chosen.has(keyId(k))), [layer.keys, chosen]);
  const setBone = (i: number) => onOptions({ ...options, bone: i, skeleton: true });
  const seek = async (n: number) => {
    if (viewer.playing) await viewer.playback('pause');
    await viewer.playback('seek', n / rig.clip.rate);
  };
  const revise = (changes: Partial<Layer>, group?: string) => {
    update({ ...sheet, layers: sheet.layers.map((l, i) => i === index ? { ...layer, ...changes } : l) }, group);
    setPending(undefined);
  };
  const add = (keys: Key[], group?: string) => {
    revise({ keys: upsert(layer.keys, keys) }, group);
    select(keys.map(keyId));
  };
  const insert = (v = value, p = path, group?: string) => {
    if (name) add([{ ...(p === path ? current : undefined), bone: name, frame, value: v, path: p, mode: p === path && current ? current.mode : mode }], group);
  };
  const changeValue = (axis: number, number: number) => {
    if (!Number.isFinite(number)) return;
    const next: XYZ = [...value]; next[axis] = number;
    if (auto || current) insert(next, path, id + axis);
    else setPending({ id, value: next });
  };
  const editSelection = (operation: string) => {
    if (!picked.length) return;
    const first = picked[0].frame, final = picked[picked.length - 1].frame;
    const rest = layer.keys.filter(k => !chosen.has(keyId(k)));
    const keys = operation === 'delete' ? [] : operation === 'mirror' ? mirror(picked, targets.map(i => rig.bones[i].name)) :
      picked.map(k => ({ ...k, frame: operation === 'duplicate' ? k.frame + (frame === first ? 1 : frame - first) :
        operation === 'reverse' ? final + first - k.frame : Math.round(first + (k.frame - first) * factor) }));
    if (keys.some(k => k.frame < 0 || k.frame > last) || new Set(keys.map(keyId)).size !== keys.length) return;
    revise({ keys: upsert(operation === 'duplicate' ? layer.keys : rest, keys) });
    select(keys.map(keyId));
  };
  const closeLoop = () => {
    const start = evaluator(rig, sheet)(bone, path, 0);
    const final = evaluator(rig, { ...sheet, layers: sheet.layers.map((l, i) => i === index ? { ...l, muted: true } : l) })(bone, path, last);
    add([{ bone: name, frame: 0, path, mode, value: curve(channel, 0) },
      { bone: name, frame: last, path, mode, value: offset(path, final, start) }]);
  };
  const solve = (contact: NonNullable<Layer['contact']>, refresh = false) => {
    try {
      const { tip, start, end, follow } = contact;
      const input = refresh ? { ...sheet, layers: sheet.layers.slice(0, index) } : sheet;
      const result = pin(rig, input, tip, start, end, follow);
      if (refresh) revise({ keys: result.keys });
      else append({ ...blankLayer((t('motion.pin') + ' · ' + name).slice(0, 64)), contact, keys: result.keys });
      setResidual(result.residual);
    } catch { setResidual(-1); }
  };
  const errors = useMemo(() => name ? loopErrors(rig, sheet, bone, path) : [], [rig, sheet.layers, bone, path, name]);

  useEffect(() => {
    const shortcut = (e: KeyboardEvent) => {
      if (disabled || e.ctrlKey || e.metaKey || e.defaultPrevented || e.repeat ||
        (e.target instanceof HTMLElement && e.target.closest('input, textarea, select, [contenteditable=true], [role=dialog]'))) return;
      const key = e.key.toLowerCase();
      if (key === 'i') insert();
      else if (key === 'd' && e.shiftKey) editSelection('duplicate');
      else if (key === 'delete') editSelection('delete');
      else if (key === 'r' && e.altKey) insert([0, 0, 0], 'rotation');
      else if (key === 'g' || key === 'r' || key === 's') setPath(key === 'g' ? 'translation' : key === 'r' ? 'rotation' : 'scale');
      else if (['x','y','z'].includes(key)) axes.current['xyz'.indexOf(key)]?.select();
      else if (key === ' ' && !(e.target instanceof HTMLButtonElement)) void viewer.playback(viewer.playing ? 'pause' : 'play');
      else return;
      e.preventDefault();
    };
    window.addEventListener('keydown', shortcut);
    return () => window.removeEventListener('keydown', shortcut);
  });
  const motionSheet = timeline && createPortal(<MotionSheet keys={layer.keys} channel={channel} frame={frame} last={last} selected={selected}
    rig={rig} bone={bone ?? rig.clip.tracks[0]?.bone} transform={path} showOriginal={showOriginal} setShowOriginal={setShowOriginal}
    markers={sheet.markers} disabled={disabled || !name} select={select} change={keys => revise({ keys })} seek={seek}
    focus={k => { setPath(k.path); setBone(rig.bones.findIndex(b => b.name === k.bone)); }} />, timeline);
  const timing=sheet.timing??rig.clip;
  const retime=!rig.signals&&!rig.clip.materials.length&&!rig.clip.visibility.length;
  const sourceKeys=sheet.original?.filter(k=>k.bone===name&&k.path===path)??[];
  const source=rig.clip.tracks.find(t=>t.bone===bone)?.[path]??[];
  const toValue=(v:number[])=>path==='rotation'?degrees(new Quaternion().fromArray(v)):v.slice(0,3) as XYZ;
  const absolute=name?toValue(evaluator(rig,{...sheet,layers:[]})(bone,path,frame)):[0,0,0] as XYZ;
  function setOriginal(axis:number,n:number){
    if(!Number.isFinite(n))return;
    const keys=sourceKeys.length||sheet.fresh?[]:source.map(k=>({bone:name,path,frame:Math.round(k.frame),
      mode:k.step?'hold' as const:'linear' as const,value:toValue(k.value)}));
    const next:XYZ=[...absolute];next[axis]=n;
    update({...sheet,original:upsert(sheet.original??[],[...keys,{bone:name,path,frame,mode,value:next}])});
  }
  if (!name) return <>{motionSheet}<small>{t('motion.choose')}</small></>;
  const append = (l: Layer) => { setLevel(sheet.layers.length); select([]); update({ ...sheet, layers: [...sheet.layers, l] }); };
  return <>
    {motionSheet}
    <div className="motion-controls">
      <CatalogOptionInput site="motion-bone" label={t('modelWorkspace.findBone')}
        value={bone}
        options={targets.map(value => ({ value, label: rig.bones[value].name + (rig.clip.tracks.some(track => track.bone === value) ? '' : ' +') }))}
        onChange={choiceValue => { setBone(+choiceValue); select([]); }} />
      <label><input type="checkbox" checked={!!options.skeleton} onChange={e => onOptions({ ...options, skeleton: e.target.checked, bone })} />{t('modelWorkspace.showBones')}</label>
    </div>
    <label className="motion-controls">{t('motion.onion')}
      <input type="range" min={0} max={Math.min(120, last)} value={options.onion ?? 0}
        onChange={e => onOptions({ ...options, bone, skeleton: true, onion: +e.target.value })} />
      <output>{options.onion ?? 0}</output>
    </label>
    <div className="motion-controls">{paths.map(p => <button key={p} type="button" aria-pressed={path === p}
      title={['R','G','S'][paths.indexOf(p)]} onClick={() => { setPath(p); select([]); }}>{t('motion.' + p)}</button>)}</div>
    <div className="motion-axes" key={id}>
      {value.map((v, i) => <label key={i}>{'XYZ'[i]}<NumberDraftInput min={-1000000} max={1000000} step={path === 'rotation' ? 1 : .01}
        inputRef={node => { axes.current[i] = node; }} value={v} onChange={number => changeValue(i, number)} /></label>)}
    </div>
    <div className="motion-controls">
      <button type="button" title="I" aria-pressed={!!current} onClick={() => insert()}>{t('motion.key')} · {frame}</button>
      <label><input type="checkbox" checked={auto} onChange={e => setAuto(e.target.checked)} />{t('motion.auto')}</label>
      <CatalogOptionInput site="motion-interpolation" label={t('motion.curve')}
        value={picked[0]?.mode ?? current?.mode ?? mode}
        options={modes.map(value => ({ value, label: t('motion.' + value) }))}
        onChange={choiceValue => {
        const interpolation = choiceValue as Key['mode']; setMode(interpolation);
        if (picked.length || current) revise({ keys: layer.keys.map(k => (picked.length ? chosen.has(keyId(k)) : k === current) ? { ...k, mode: interpolation } : k) });
      }} />
    </div>
    {picked[0]?.mode === 'bezier' && <div className="motion-controls">{(['in','out'] as const).map(side =>
      <label key={side}>{t('motion.' + side)}<NumberDraftInput step={.1} value={picked[0][side] ?? (side === 'in' ? 1 : 0)}
        onChange={v => revise({ keys: layer.keys.map(k => chosen.has(keyId(k)) ? { ...k, [side]: v } : k) }, id + side)} /></label>)}</div>}
    <small role={trying ? 'status' : undefined}>{t(trying ? 'motion.trial' : 'motion.offsets')}</small>
    {!!options.pose?.length && <button type="button" onClick={() => {
      const keys = (options.pose ?? []).filter(([i]) => targets.includes(i)).map(([i, v]) => ({ bone: rig.bones[i].name, frame, mode, value: v, path: 'rotation' as const }));
      if (keys.length) { add(keys); onOptions({ ...options, pose: options.pose?.filter(([i]) => !targets.includes(i)) }); }
    }}>{t('motion.pose')}</button>}
    <details><summary>{t('mesh.sourceKeys')} · {sourceKeys.length||source.length}</summary>
      <div className="motion-controls">
        {absolute.map((n,i)=><label key={i}>{'XYZ'[i]}<NumberDraftInput step={path==='rotation'?1:.01}
          value={+n.toFixed(5)} onChange={v=>setOriginal(i,v)}/></label>)}
        <button type="button" disabled={!sourceKeys.length} onClick={()=>update({...sheet,original:sheet.original?.filter(k=>k.path!==path||k.bone!==name)})}>{t('mesh.reset')}</button>
      </div>
      <div className="motion-controls">
        <label><input type="checkbox" checked={!!sheet.root} onChange={e=>update({...sheet,root:e.target.checked})}/>{t('mesh.rootMotion')}</label>
        <label><input type="checkbox" checked={!!sheet.fresh} onChange={e=>update({...sheet,fresh:e.target.checked})}/>{t('mesh.rest')}</label>
      </div>
      <fieldset className="motion-controls">
        {(['frames','rate'] as const).map(k=><label key={k}>{k==='frames'?t('mesh.frames'):'FPS'}
          <NumberDraftInput integer min={1} disabled={k==='frames'&&!retime} max={k==='frames'?18000:240} value={timing[k]}
            onChange={v=>update({...sheet,timing:{frames:timing.frames,rate:timing.rate,loop:timing.loop,[k]:v}})}/></label>)}
        <label><input type="checkbox" checked={timing.loop} onChange={e=>update({...sheet,timing:{frames:timing.frames,rate:timing.rate,loop:e.target.checked}})}/>{t('modelViewer.loop')}</label>
        <button type="button" disabled={!sheet.timing} onClick={()=>update({...sheet,timing:undefined})}>{t('mesh.reset')}</button>
      </fieldset>
      {!retime&&<small>{t('mesh.tied')}</small>}
      <div className="motion-controls">{targets.filter(i=>/eye|mouth|lid|jaw|lip|brow/i.test(rig.bones[i].name)).map(i=>
        <button type="button" key={i} onClick={()=>setBone(i)}>{rig.bones[i].name}</button>)}</div>
    </details>
    <details open={!!picked.length}><summary>{t('motion.selection')} · {picked.length}</summary>
      <div className="motion-controls">
        <button type="button" onClick={() => select(channel.map(keyId))}>{t('motion.channel')}</button>
        {['duplicate','mirror','reverse','delete'].map(op => <button type="button" key={op} disabled={!picked.length} onClick={() => editSelection(op)}>{t('motion.' + op)}</button>)}
        <NumberDraftInput min={.01} max={100} step={.1} aria-label={t('motion.retime')} value={factor} onChange={setFactor} />
        <button type="button" disabled={picked.length < 2 || factor <= 0} onClick={() => editSelection('retime')}>{t('motion.retime')}</button>
      </div>
    </details>
    <details><summary>{t('motion.layer')} · {layer.name}</summary>
      <div className="motion-controls">
        <CatalogOptionInput site="motion-layer" label={t('motion.layer')}
          value={index}
          options={sheet.layers.map((l, value) => ({ value, label: l.name + ' (' + l.keys.length + ')' }))}
          onChange={choiceValue => { setLevel(+choiceValue); select([]); }} />
        <button type="button" disabled={sheet.layers.length >= 64} onClick={() => append(blankLayer(t('motion.layer') + ' ' + (sheet.layers.length + 1)))}>+ {t('motion.layer')}</button>
        <button type="button" disabled={sheet.layers.length === 1} onClick={() => { update({ ...sheet, layers: sheet.layers.filter((_, i) => i !== index) }); select([]); }}>{t('modelWorkspace.deleteLayer')}</button>
        <input aria-label={t('motion.layer')} value={layer.name} maxLength={64} onChange={e => revise({ name: e.target.value }, 'name' + index)} />
        <label><input type="checkbox" checked={layer.muted} onChange={e => revise({ muted: e.target.checked })} />{t('motion.mute')}</label>
        <label>{t('motion.weight')}<input type="range" min={0} max={1} step={.01} value={layer.weight} onChange={e => revise({ weight: +e.target.value }, 'weight' + index)} /></label>
      </div>
    </details>
    <details><summary>{t('modelViewer.loop')} · {t('motion.gap')} {errors[0]}</summary>
      <small>{t('motion.speed')} {errors[1]}</small>
      <button type="button" disabled={!last || layer.muted || layer.weight !== 1 || index !== sheet.layers.length - 1} onClick={closeLoop}>{t('motion.close')}</button>
    </details>
    <details><summary>{t('motion.pin')}</summary><div className="motion-controls">
      <CatalogOptionInput site="motion-follow" label={t('motion.follow')}
        value={follow}
        options={[{ value: -1, label: t('motion.world') }, ...rig.bones.map((b, value) => ({ value, label: b.name }))]}
        onChange={choiceValue => setFollow(+choiceValue)} />
      <label>{t('modelWorkspace.rangeEnd')}<NumberDraftInput integer min={frame} max={last} value={end} onChange={setEnd} /></label>
      <button type="button" disabled={end < frame || end > last || sheet.layers.length >= 64} onClick={() => {
        solve({ tip: bone, start: frame, end, follow: follow < 0 ? undefined : follow });
      }}>{t('motion.pin')} · {frame}</button>
      {layer.contact && <button type="button" onClick={() => solve(layer.contact!, true)}>
        {t('motion.repin')} · {rig.bones[layer.contact.tip]?.name} · {layer.contact.start} / {layer.contact.end}
      </button>}
      {residual !== undefined && <small role="status">{residual < 0 ? t('motion.chain') : t('motion.gap') + ' ' + residual.toFixed(5)}</small>}
    </div></details>
    <MotionTracks paths={projectPaths} playing={viewer.playing} timeline={timeline} parts={viewer.info?.parts} rig={rig} sheet={sheet} update={update} frame={frame} seek={seek} />
  </>;
}
