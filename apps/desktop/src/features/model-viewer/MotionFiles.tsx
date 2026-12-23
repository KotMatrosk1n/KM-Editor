/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useMemo, useRef, useState } from 'react';
import { useLocalization } from '../../localization';
import type { ProjectPaths } from '../../bridge/contracts';
import { editableBone, blankLayer, paths, type Path, type Rig, type Sheet } from './motion';
import { download, exportNative, loadRig, packMotion, unpackMotion, type Project } from './motionBridge';
import { suggestMapping, transfer, worldPose } from './motionRig';
import type { AssetChange } from './modelTextureBridge';

function restLines(rig: Rig, axis: number) {
  const joints = worldPose(rig, (i, path) => rig.bones[i][path], 0)
    .map(m => [m.elements[12 + axis], m.elements[13]]);
  const low = Math.min(...joints.map(p => p[1]));
  const left = Math.min(...joints.map(p => p[0]));
  const right = Math.max(...joints.map(p => p[0]));
  const scale = 128 / Math.max(.00001, right - left, Math.max(...joints.map(p => p[1])) - low);
  const points = joints.map(([x, y]) => [72 + (x - (left + right) / 2) * scale, 136 - (y - low) * scale]);
  return rig.bones.map(({ parent }, i) => parent < 0 ? '' : 'M' + points[parent].join(',') + 'L' + points[i].join(','));
}

function RestComparison({ source, target, pair }: {
  source: Rig; target: Rig; pair?: { source: number; target: number };
}) {
  const { t } = useLocalization();
  const rigs = useMemo(() => [source, target].map(rig => [restLines(rig, 0), restLines(rig, 2)]), [source, target]);
  const colors = ['#6bc2f8', '#ebb550'];
  return <div>
    <svg role="img" aria-label={t('motion.rest')} viewBox="0 0 288 144" width="100%" fill="none">
      {rigs.map((views, r) => views.map((lines, v) => <g key={2 * r + v} transform={'translate(' + 144 * v + ',0)'} stroke={colors[r]}>
        <path d={lines.join('')} strokeWidth="1.3" opacity=".68" strokeDasharray={r ? '3 1' : undefined} />
        {pair && <path d={lines[r ? pair.target : pair.source]} strokeWidth="3.5" strokeLinecap="round" />}
      </g>))}
    </svg>
    {[source, target].map((rig, i) => {
      const b = pair && rig.bones[i ? pair.target : pair.source];
      return <small key={i} style={{ color: colors[i] }}>{rig.clip.id}
        {b && ' · ' + [rig.bones[b.parent]?.name, b.name].filter(Boolean).join(' / ')}</small>;
    })}
  </div>;
}

// A native companion has no editable skeleton. Match every writable key by target and time.
export function matchSignals(source: Project, target: Rig) {
  const { rig, sheet } = source;
  const rows = rig.signals?.rows;
  if (!rows?.length || rows.length !== target.signals?.rows.length || rig.clip.frames !== target.clip.frames ||
      rig.clip.rate !== target.clip.rate) return;
  const edits = new Map(sheet.signals?.map(e => [e.row + '.' + e.index, e.value]));
  const result: NonNullable<Sheet['signals']> = [];
  for (const [i, row] of target.signals.rows.entries()) {
    const from = rows[i];
    if (row.name !== from.name || row.parameter !== from.parameter || row.axis !== from.axis ||
        row.keys.length !== from.keys.length) return;
    for (const [index, key] of row.keys.entries()) {
      const original = from.keys[index];
      if (key.frame !== original.frame) return;
      const value = edits.get(from.row + '.' + index) ?? original.value[0];
      if (value !== key.value[0]) result.push({ row: row.row, index, value });
    }
  }
  return result;
}

export function MotionFiles({ project, paths: projectPaths, change, library, setLibrary, update, invalid, signalChange, invalidSignals }: {
  project: Project; paths: ProjectPaths; change?: AssetChange; library: Project[]; setLibrary: (value: Project[]) => void;
  update: (sheet: Sheet) => void; invalid: boolean; signalChange?: AssetChange; invalidSignals: boolean;
}) {
  const { t } = useLocalization();
  const { rig, sheet, model, game } = project;
  const separate = rig.signals && rig.signals.id !== rig.id;
  const [format, setFormat] = useState('kmanim');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(false);
  const [item, setItem] = useState<Project>();
  const [mapping, setMapping] = useState<ReturnType<typeof suggestMapping>>([]);
  const [highlight, setHighlight] = useState(-1);
  const [channels, setChannels] = useState<Path[]>(['rotation']);
  const signals = useMemo(() => item && matchSignals(item, rig), [item, rig]);
  const input = useRef<HTMLInputElement>(null);
  const choose = (source: Project) => {
    setItem(source); setMapping(suggestMapping(source.rig, rig)); setError(false);
  };
  const save = (items: Project[]) => {
    const entries=items.map(item=>({...item,libraryId:crypto.randomUUID()}));
    setLibrary([...entries, ...library].slice(0, 24)); choose(entries[0]);
  };
  const run = async (operation: () => Promise<void>) => {
    setBusy(true); setError(false);
    try { await operation(); } catch { setError(true); } finally { setBusy(false); }
  };
  const write = async () => {
    if (format === 'tracm' && rig.signals) return exportNative(projectPaths, model, rig, signalChange, rig.signals);
    if (format === 'native') return exportNative(projectPaths, model, rig, change);
    const blob = format === 'kmanim' ? packMotion(project,library) :
      await (await import('./motionExchange')).exportExchange(rig, sheet, format as 'gltf' | 'glb' | 'bvh' | 'fbx');
    download(rig.clip.id + '.' + format, blob);
  };
  const read = async (file: File) => {
    if (file.size > 32000000) throw new Error('size');
    if (/\.kmanim$/i.test(file.name)) {
      const imported=unpackMotion(JSON.parse(await file.text()));
      imported[0]={...imported[0],libraryId:crypto.randomUUID()};
      setLibrary([...imported,...library].slice(0,24));
      choose(imported[0]);
      return;
    }
    let sources: Rig[];
    if (/\.(tranm|gfbanm|tracm)$/i.test(file.name)) {
      if (file.size > 9000000) throw new Error('size');
      const data = new Uint8Array(await file.arrayBuffer());
      let text = '';
      for (let i = 0; i < data.length; i += 16384) text += String.fromCharCode(...data.subarray(i, i + 16384));
      const companion = /[.]tracm$/i.test(file.name);
      if (companion && !separate) throw new Error('companion');
      const embedded = /[.]gfbanm$/i.test(file.name) && rig.id.endsWith('.gfbanm');
      const source = await loadRig(projectPaths, model, rig.clip.id, btoa(text), companion || embedded);
      if (companion && !source.signals?.rows.length) throw new Error('keys');
      sources = [{ ...source, sourceHash: '', clip: { ...source.clip, id: file.name } }];
    } else sources = await (await import('./motionExchange')).importExchange(file, rig.clip.frames, rig.clip.rate);
    save(sources.map(r => ({ ...project, rig: r, sheet: { layers: [blankLayer(file.name.slice(0, 64))], markers: [] } })));
  };
  const exact = item && item.model === model && item.game === game && item.rig.id === rig.id && item.rig.sourceHash === rig.sourceHash &&
    (!item.sheet.signals?.length || (item.rig.signals?.id === rig.signals?.id && item.rig.signals?.sourceHash === rig.signals?.sourceHash));
  const profile = () => JSON.stringify(['km.motion.map', item?.rig.bones.map(b => b.name), rig.bones.map(b => b.name)]);
  return <details><summary>{t('motion.files')} · {library.length}</summary>
    <fieldset disabled={busy}>
      <div className="motion-controls">
        <input hidden ref={input} type="file" accept=".kmanim,.tranm,.tracm,.gfbanm,.glb,.gltf,.bvh,.fbx" onChange={e => {
          const file = e.target.files?.[0]; e.target.value = '';
          if (file) void run(() => read(file));
        }} />
        <button type="button" onClick={() => input.current?.click()}>{t('motion.import')}</button>
        <CatalogOptionInput site="motion-file-format" label={t('motion.export')}
          value={format}
          options={['kmanim', 'native', ...(separate ? ['tracm'] : []), 'glb', 'gltf', 'bvh', 'fbx']
            .map(value => ({ value, label: value === 'native' ? rig.id.split('.').at(-1) ?? value : value }))}
          onChange={setFormat} />
        <button type="button" disabled={(invalid && format === 'native') || (invalidSignals && format === 'tracm')} onClick={() => void run(write)}>{t('motion.export')}</button>
        <button type="button" onClick={() => save([project])}>{t('motion.keep')}</button>
      </div>
      <small>{t('motion.fileHelp')}</small>
      {library.length > 0 && <div className="motion-controls">
        <CatalogOptionInput site="motion-library" label={t('motion.files')}
          value={item ? library.indexOf(item) : -1}
          options={[{ value: -1, disabled: true, label: t('motion.choose') }, ...library.map((entry, value) => ({
            value, label: [entry.game, entry.rig.clip.id].filter(Boolean).join(' · ')
          }))]}
          onChange={choiceValue => choose(library[+choiceValue])} />
        {item && <button type="button" onClick={() => { setLibrary(library.filter(l => l !== item)); setItem(undefined); }}>{t('motion.delete')}</button>}
      </div>}
      {item && <>
        {exact && <button type="button" onClick={() => update(item.sheet)}>{t('motion.open')}</button>}
        {signals && <button type="button" onClick={() => update({ ...sheet, signals })}>{t('motion.loadTracks')}</button>}
        {!signals && !item.rig.clip.tracks.length && <PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('motion.error')} />}
        {!!item.rig.clip.tracks.length && <>
        <details><summary>{t('motion.map')} · {mapping.length} / {rig.clip.tracks.length}</summary>
          <RestComparison source={item.rig} target={rig} pair={mapping.find(p => p.target === highlight) ?? mapping[0]} />
          <div className="motion-controls">
            <button type="button" onClick={() => void run(async () => { localStorage.setItem(profile(), JSON.stringify(mapping)); })}>{t('motion.saveMap')}</button>
            <button type="button" onClick={() => void run(async () => {
              const pairs = JSON.parse(localStorage.getItem(profile()) ?? 'null');
              if (!Array.isArray(pairs) || pairs.some(p => !item.rig.clip.tracks.some(t => t.bone === p.source)
                || !rig.clip.tracks.some(t => t.bone === p.target) || !editableBone(rig, p.target))) throw new Error('mapping');
              setMapping(pairs);
            })}>{t('motion.loadMap')}</button>
          </div>
          {rig.clip.tracks.filter(k => editableBone(rig, k.bone)).map(({ bone }) => <CatalogOptionInput site="motion-map-bone" label={rig.bones[bone].name} key={bone} className="motion-controls" showLabel
            value={mapping.find(p => p.target === bone)?.source ?? -1}
            options={[{ value: -1, label: t('motion.skip') }, ...item.rig.clip.tracks.map(k => ({
              value: k.bone, label: item.rig.bones[k.bone].name
            }))]}
            onFocus={() => setHighlight(bone)} onChange={choiceValue => {
              const source = +choiceValue;
              setMapping([...mapping.filter(p => p.target !== bone), ...(source === -1 ? [] : [{ target: bone, source }])]);
            }} />)}
        </details>
        <div className="motion-controls">
          {paths.map(p => <label key={p}><input type="checkbox" checked={channels.includes(p)}
            onChange={e => setChannels(e.target.checked ? [...channels, p] : channels.filter(x => x !== p))} />{t('motion.' + p)}</label>)}
          <button type="button" disabled={!mapping.length || !channels.length || sheet.layers.length >= 64} onClick={() => void run(async () => {
            const keys = transfer(item.rig, item.sheet, rig, sheet, mapping, channels);
            update({ ...sheet, layers: [...sheet.layers, { ...blankLayer(item.rig.clip.id.slice(0, 64)), keys }] });
          })}>{t('motion.transfer')}</button>
        </div>
        </>}
      </>}
      {error && <PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('motion.error')} />}
    </fieldset>
  </details>;
}
