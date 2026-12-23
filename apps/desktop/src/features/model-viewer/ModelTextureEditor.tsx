/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { DraftReview } from './ModelDesk';
import { LinkedPreview } from './LinkedPreview';
import { ModelLayers } from './ModelLayers';
import { Palette, RotateCcw, Download, Upload, ScanEye } from 'lucide-react';
import { ModelToolButton } from './ModelToolButton';
import { useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import type { EditSession, ProjectPaths } from '../../bridge/contracts';
import { LoadingProgress } from '../../components/LoadingProgress';
import { useLocalization } from '../../localization';
import { cancelled, useModelFailure } from './useModelFailure';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { ViewerColorPicker } from './ViewerColorPicker';
import { useModelDraft, useModelHistory } from './ModelEditHistory';
import { exportTexturePng, importTexturePng, loadTextureImage, loadTextureSample, loadModelTextures, stagedTextureChanges, type ModelTexture, type TextureChange, type TextureRule } from './modelTextureBridge';

type Props = {
  paths: ProjectPaths; model: string; session: EditSession | null; disabled: boolean;
  onPreview: (changes: TextureChange[]) => void; onStage: (model: string, change: TextureChange | TextureChange[]) => Promise<boolean>;
  onDirtyChange: (dirty: boolean) => void;
  highlight?: boolean; onHighlight?: () => void; onMaterial?: (material: string) => void;
  picker?: { current: ((color: string, pixel: number) => void) | null };
  onInspect?: (texture: ModelTexture) => void;
  onTextureChange?: (texture: ModelTexture) => void;
  request?: {id:string}; list?:(items:ModelTexture[])=>void;
  selectedMaterial?: string;
  selectionRevision?: number;
  actionsTarget?: HTMLElement | null;
  actionsVisible?: boolean;
};
function TextureImage({ texture, onColor, disabled }: { texture: ModelTexture; onColor: (color: string, pixel: number) => void; disabled: boolean }) {
  const { t } = useLocalization(); const canvas = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const bytes = Uint8ClampedArray.from(atob(texture.pixels), c => c.charCodeAt(0));
    if (bytes.length !== texture.thumbnailWidth * texture.thumbnailHeight * 4) return;
    canvas.current?.getContext('2d')?.putImageData(new ImageData(bytes, texture.thumbnailWidth, texture.thumbnailHeight), 0, 0);
  }, [texture]);
  return <canvas ref={canvas} width={texture.thumbnailWidth} height={texture.thumbnailHeight} aria-label={t('modelViewer.texture.image')}
    onClick={event => {
      if (disabled) return;
      const area = event.currentTarget.getBoundingClientRect();
      const x = Math.min(texture.thumbnailWidth - 1, Math.max(0, Math.floor((event.clientX - area.left) / area.width * texture.thumbnailWidth)));
      const y = Math.min(texture.thumbnailHeight - 1, Math.max(0, Math.floor((event.clientY - area.top) / area.height * texture.thumbnailHeight)));
      const offset = (y * texture.thumbnailWidth + x) * 4;
      const rgba = Uint8Array.from(atob(texture.pixels).slice(offset, offset + 4), c => c.charCodeAt(0));
      if (rgba[3]) onColor(`#${[...rgba.slice(0, 3)].map(value => value.toString(16).padStart(2, '0')).join('')}`, Math.floor(y * texture.height / texture.thumbnailHeight) * texture.width + Math.floor(x * texture.width / texture.thumbnailWidth));
    }} />;
}
export function ModelTextureEditor({ request, list, paths, model, session, disabled, onPreview, onStage, onDirtyChange, picker, highlight, onHighlight, onMaterial, onInspect, onTextureChange, selectedMaterial, selectionRevision, actionsTarget, actionsVisible = true }: Props) {
  const { t } = useLocalization();
  const [textures, setTextures] = useState<ModelTexture[]>([]);
  const [loading, setLoading] = useState(true); const [busy, setBusy] = useState(false); const [error, setError] = useState<string | null>(null);
  const [state, editState, applyState] = useModelDraft({ drafts: {} as Record<string, TextureRule[]>, selected: '', from: '#ffffff', to: '#ffffff', tolerance: 15, connected: false, links: [] as string[], seed: null as number | null }, 'texture');
  const [fileError, setFileError] = useState(false);
  const file = useRef<HTMLInputElement>(null);
  const { drafts, selected, from, to, tolerance, seed, connected } = state;
  const history = useModelHistory();
  const setFrom = (from: string) => editState(old => ({ ...old, from }), t('modelViewer.texture.from'), 'texture-from');
  const setTo = (to: string) => editState(old => ({ ...old, to }), t('modelViewer.texture.to'), 'texture-to');
  const setTolerance = (tolerance: number) => editState(old => ({ ...old, tolerance }), t('modelViewer.texture.title'), 'texture-tolerance');
  const pathKey = JSON.stringify(paths);
  useEffect(() => {
    let live = true; setLoading(true); setError(null);
    void loadModelTextures(JSON.parse(pathKey) as ProjectPaths, model).then(items => {
      if (live) { setTextures(items); const color = items[0]?.colors[0] ?? '#ffffff'; applyState({ ...state, selected: items[0]?.id ?? '', from: color, to: color }); }
    }).catch(cause => { if (live && !cancelled(cause)) setError('KM-MODEL-TEXTURE-LOAD-FAILED'); }).finally(() => { if (live) setLoading(false); });
    return () => { live = false; };
  }, [pathKey, model]);
  const texture = textures.find(item => item.id === selected);
  useEffect(() => { if (texture) onTextureChange?.(texture); }, [texture, onTextureChange]);
  const staged = useMemo(() => stagedTextureChanges(session, textures.map(item => item.id)), [session, textures]);
  const colorMaps = textures.filter(item => item.editable && /_(?:col|alb|lyc)\.bntx$/i.test(item.id));
  const linked = !connected && state.links.includes(selected) && state.links.length > 1;
  const targets = useMemo(() => linked ? state.links : [selected], [linked, state.links, selected]);
  const baseRules = (id: string) => drafts[id] ?? staged.find(c => c.texture === id)?.changes ?? [];
  const full = targets.some(id => baseRules(id).length >= 32);
  const setSelected = (value: string) => {
    if (value === selected) return;
    const color = textures.find(item => item.id === value)?.colors[0] ?? '#ffffff';
    if (from.toLowerCase() === to.toLowerCase()) { applyState({ ...state, selected: value, seed: null, from: color, to: color }); return; }
    editState(old => ({ ...old, selected: value, seed: null, from: color, to: color,
      drafts: kept() }), t('modelViewer.texture.select'), 'texture-selection');
  };
  const pending = useMemo(() => textures.flatMap(item => {
    const previous = staged.find(change => change.texture === item.id);
    const rules = drafts[item.id] ?? previous?.changes ?? [];
    const current = targets.includes(item.id) && !full && from.toLowerCase() !== to.toLowerCase() ? [...rules, { from, to, tolerance, seed: seed ?? undefined }] : rules;
    return current.length ? [{ texture: item.id, sourceHash: item.sourceHash, changes: current }] : [];
  }), [textures, drafts, staged, targets, full, from, to, tolerance, seed]);
  // Only the active color adjustment is shared. Each map retains its own layer stack.
  const kept = () => from.toLowerCase() === to.toLowerCase() ? drafts : {
    ...drafts, ...Object.fromEntries(pending.filter(c => targets.includes(c.texture)).map(c => [c.texture, c.changes]))
  };
  useEffect(() => {
    const match = textures.find(item => item.materials.includes(selectedMaterial ?? ''));
    if (match) setSelected(match.id);
  }, [selectedMaterial, selectionRevision, textures]);
  useEffect(()=>list?.(textures),[textures,list]);
  useEffect(()=>{if(request && textures.some(item=>item.id===request.id))setSelected(request.id);},[request]);
  const [grid,setGrid]=useState(false);
  const signature = (items: TextureChange[]) => JSON.stringify([...items].sort((a, b) => a.texture.localeCompare(b.texture)));
  const dirty = useMemo(() => signature(pending) !== signature(staged), [pending, staged]);
  const changes = useMemo(() => targets.flatMap(id => {
    const item = textures.find(c => c.id === id);
    const next = pending.find(c => c.texture === id);
    if (!item || JSON.stringify(next) === JSON.stringify(staged.find(c => c.texture === id))) return [];
    return [next ?? { texture: id, sourceHash: item.sourceHash, changes: [] }];
  }), [targets, textures, pending, staged]);
  const locked = busy || disabled || history?.locked === true;
  const rules = drafts[selected] ?? staged.find(item => item.texture === selected)?.changes;
  const layers = rules ?? [];
  // The next color pick operates on the kept layers, before the pending adjustment.
  const [sample, setSample] = useState<{ source: ModelTexture; rules: TextureRule[]; result: ModelTexture }>();
  useEffect(() => {
    if (!texture || !rules?.length) { setSample(undefined); return; }
    if (!actionsVisible) return;
    let live = true;
    const timer = setTimeout(() => {
      void loadTextureSample(JSON.parse(pathKey), model, texture, rules).then(value => {
        if (live) setSample({ source: texture, rules, result: { ...texture, ...value } });
      }).catch(cause => { if (live && !cancelled(cause)) setError('KM-MODEL-TEXTURE-PREVIEW-FAILED'); });
    }, 140);
    return () => { live = false; clearTimeout(timer); };
  }, [pathKey, model, texture, rules, actionsVisible]);
  const thumbnail = sample && sample.source === texture && layers.length ? sample.result : texture;
  const sampling = !!rules?.length && (sample?.source !== texture || sample?.rules !== rules);
  const current = pending.find(item => item.texture === selected)?.changes ?? [];
  const editable = !locked && !!texture?.editable;
  const colorLocked = !editable || full;
  const update = (next: TextureRule[], action: string) => {
    editState(old => ({ ...old, drafts: { ...old.drafts, [selected]: next } }),
      t('modelWorkspace.layers'), selected + action);
  };
  const transfer = async (png?: File) => {
    if (!texture || locked) return;
    setBusy(true); history?.lock(true); setFileError(false); setError(null);
    try {
      if (png) {
        const layer = await importTexturePng(texture, png);
        history?.lock(false);
        const next = current.some(item => item.image)
          ? current.map(item => item.image ? { ...item, image: layer.image, name: layer.name } : item)
          : [...current, layer];
        editState(old => ({ ...old, drafts: { ...kept(), [selected]: next }, from: to, seed: null }),
          t('modelWorkspace.importPng'), selected + '-png');
      } else {
        const image = await loadTextureImage(paths, model, texture, current);
        await exportTexturePng(texture, image.pixels);
      }
    } catch (cause) {
      if (cancelled(cause)) return;
      if (png) setFileError(true);
      else setError('KM-MODEL-TEXTURE-EXPORT-FAILED');
    }
    finally { setBusy(false); history?.lock(false); }
  };
  useEffect(() => setFileError(false), [selected]);
  useEffect(() => { onPreview(pending); }, [pending, onPreview]);
  useEffect(() => { onDirtyChange(dirty); }, [dirty, onDirtyChange]);
  useEffect(() => () => onDirtyChange(false), [onDirtyChange]);
  useModelFailure(error, t('modelViewer.texture.error'));
  useModelFailure(fileError ? 'KM-MODEL-TEXTURE-IMPORT-FAILED' : null,
    t('modelWorkspace.pngError', { width: texture?.width ?? 0, height: texture?.height ?? 0 }));
  const pick = (color: string, pixel?: number) => {
    if (colorLocked || current.length >= 32 || (connected && pixel == null)) return;
    editState(old => ({ ...old, drafts: kept(),
      from: color, to: color, seed: connected ? pixel ?? null : null }), t('modelViewer.texture.keep'), 'texture-pick');
  };
  useEffect(() => {
    if (!picker) return;
    picker.current = pick;
    return () => { picker.current = null; };
  });
  const keep = () => {
    if (!texture || from.toLowerCase() === to.toLowerCase()) return;
    editState(old => ({ ...old, drafts: kept(), from: to, seed: null }), t('modelViewer.texture.keep'), 'texture-keep');
  };
  const stage = async () => {
    if (!texture || !changes.length) return; setBusy(true); setError(null); history?.lock(true);
    try {
      if (await onStage(model, changes.length === 1 ? changes[0] : changes)) {
        const next = { ...drafts };
        for (const id of targets) delete next[id];
        applyState({ ...state, drafts: next, from: to, seed: null });
        history?.clear();
      }
      else setError('KM-MODEL-TEXTURE-STAGE-FAILED');
    } catch (cause) { if (!cancelled(cause)) setError('KM-MODEL-TEXTURE-STAGE-FAILED'); }
    finally { setBusy(false); history?.lock(false); }
  };
  const actions = <div className="model-viewer__toolbar">
    <ModelToolButton icon={Palette} label={t('modelViewer.texture.keep')} showLabel
      disabled={colorLocked || from.toLowerCase() === to.toLowerCase()} onClick={keep} />
    <ModelToolButton icon={RotateCcw} label={t('modelViewer.texture.reset')} showLabel disabled={!editable}
      onClick={() => editState(old => ({ ...old, drafts: { ...old.drafts, [selected]: [] }, to: from, seed: null }), t('modelViewer.texture.reset'), 'texture-reset')} />
    <button type="button" className="primary-button" disabled={locked || !changes.length} onClick={() => void stage()}>{t(busy ? 'modelViewer.texture.encoding' : linked ? 'modelWorkspace.stageLinked' : 'modelViewer.texture.stage')}</button>
    <button type="button" disabled={locked || !dirty} onClick={() => editState(old => ({ ...old, drafts: {}, to: from, seed: null }), t('modelViewer.texture.discard'), 'texture-discard')}>{t('modelViewer.texture.discard')}</button>
  </div>;
  return <section className="model-textures" aria-labelledby="model-textures-title" aria-busy={loading || busy}>
    {dirty && <DraftReview label={t('modelWorkspace.textures')}>
      {textures.map(item=>{
        const before=staged.find(c=>c.texture===item.id)?.changes??[];
        const after=pending.find(c=>c.texture===item.id)?.changes??[];
        if(JSON.stringify(before)===JSON.stringify(after))return null;
        return <div className="desk-change" key={item.id}>
          <strong data-localization-ignore="true">{item.id.split('/').at(-1)}</strong>
          <small>{t('modelWorkspace.layers')} {before.length} → {after.length}</small>
          <small data-localization-ignore="true">{item.materials.join(', ')}</small>
          <button type="button" disabled={locked} onClick={()=>editState(old=>{
            const drafts={...kept()}; delete drafts[item.id];
            return {...old,drafts,to:from,seed:null};
          },t('desk.revert'),'revert'+item.id)}>{t('desk.revert')}</button>
        </div>;
      })}
    </DraftReview>}
    {staged.length>0 && <DraftReview label={t('desk.staged')}>{staged.map(c=><small key={c.texture} data-localization-ignore="true">{c.texture}</small>)}</DraftReview>}
    <h3 id="model-textures-title">{t('modelViewer.texture.title')}</h3>

    {dirty ? <p role="status">{t('modelViewer.texture.dirty')}</p> : null}
    {busy ? <LoadingProgress className="is-compact" label={t('modelViewer.texture.encoding')} /> : null}
    {loading ? <LoadingProgress className="is-compact" operationKey={model} label={t('modelViewer.loading')} /> : textures.length === 0 ? <p>{t('modelViewer.texture.empty')}</p> : <>
      {actionsTarget !== undefined && <details className="desk-gallery" onToggle={e=>setGrid(e.currentTarget.open)}>
        <summary>{t('desk.gallery')} · {textures.length}</summary>
        {grid && <div>{textures.map(item=><button key={item.id} type="button" title={item.id} aria-pressed={item===texture}
          disabled={locked} onClick={()=>setSelected(item.id)}>
          <TextureImage texture={item} disabled onColor={()=>{}}/>
          <span data-localization-ignore="true">{item.id.split('/').at(-1)}</span>
        </button>)}</div>}
      </details>}
      <label htmlFor="model-texture-select">{t('modelViewer.texture.select')}</label>
      <SearchableOptionInput id="model-texture-select" ariaLabel={t('modelViewer.texture.select')} value={selected} disabled={locked}
        isFiniteCatalog localizeOptions={false} onChange={setSelected}
        options={textures.map(item => ({ value: item.id, label: item.id.split('/').at(-1) ?? item.id }))} />
      {texture ? <>
        {!texture.editable ? <p role="status">{t('modelViewer.texture.unsupported')}</p> : null}
        <div className="model-compact-row">
          {onHighlight && <ModelToolButton icon={ScanEye} label={t('modelWorkspace.highlight')} aria-pressed={!!highlight} onClick={onHighlight} disabled={!texture.materials.length} />}
          {texture.materials.map(name => <button type="button" key={name} data-localization-ignore="true" disabled={!onMaterial || locked} onClick={() => onMaterial?.(name)}>{name}</button>)}
        </div>
        <small>{t('modelViewer.texture.shared')}</small>
        <p>{t('modelViewer.texture.size', { width: texture.width, height: texture.height, levels: texture.mipCount })}</p>
        <div className="model-compact-row">
          <input type="file" hidden ref={file} accept=".png,image/png" onChange={event => {
            const png = event.target.files?.[0]; event.target.value = ''; if (png) void transfer(png);
          }} />
          <ModelToolButton icon={Upload} label={t('modelWorkspace.importPng')} showLabel onClick={() => file.current?.click()}
            disabled={!editable || (current.length >= 32 && !current.some(item => item.image))} />
          {onInspect && <ModelToolButton icon={Download} label={t('modelWorkspace.exportTexture')} showLabel onClick={() => void transfer()} disabled={locked} />}
          {onInspect ? <button type="button" disabled={locked} onClick={() => onInspect(texture)}>{t('modelWorkspace.inspectTexture')}</button> : null}
        </div>
        {fileError && <PublishedInlineEditorError domain="workflow.modelTextures" message={t('modelWorkspace.pngError', { width: texture.width, height: texture.height })} />}
        {colorMaps.length > 1 && colorMaps.some(c => c.id === selected) && <details className="model-map-links">
          <summary>{t('modelWorkspace.linked')} · {targets.length}</summary>
          <small>{t('modelWorkspace.linkHint')}</small>
          {colorMaps.filter(item => item.id !== selected).map(item => <label className="model-compact-row" key={item.id}>
            <input type="checkbox" checked={linked && targets.includes(item.id)}
              disabled={!!locked || connected || (!targets.includes(item.id) && (full || baseRules(item.id).length >= 32))}
              onChange={e => {
                const links = e.target.checked ? [...targets, item.id] : targets.filter(id => id !== item.id);
                editState(old => ({ ...old, links }), t('modelWorkspace.linked'));
              }} />
            <span data-localization-ignore="true">{item.id.split('/').at(-1)}</span>
          </label>)}
          {linked && <LinkedPreview paths={paths} model={model} targets={targets} textures={textures} changes={pending}/>}
          {linked && <button type="button" disabled={locked} onClick={() =>
            editState(old => ({ ...old, links: [] }), t('modelWorkspace.unlink'))}>{t('modelWorkspace.unlink')}</button>}
        </details>}
        {texture.editable && <label className="model-compact-row"><input type="checkbox" disabled={colorLocked} checked={connected}
          onChange={e => {
              const checked = e.target.checked;
              editState(old => ({
                ...old, connected: checked, seed: null, from: to,
                drafts: kept()
              }), t('modelWorkspace.connected'), 'texture-connected');
            }} />
          {t('modelWorkspace.connected')}{seed != null ? ' · ' + seed % texture.width + ', ' + Math.floor(seed / texture.width) : null}</label>}
        <div className="model-textures__colors">
          <TextureImage texture={thumbnail ?? texture} onColor={pick} disabled={colorLocked || sampling} />
          <fieldset disabled={colorLocked || (connected && seed == null)}>
            <div className="model-textures__swatches" aria-busy={sampling}>{(thumbnail ?? texture).colors.map(color => <button key={color} type="button"
              aria-label={t('modelViewer.texture.pick', { color })} disabled={busy || connected || sampling} onClick={() => pick(color)}><span aria-hidden="true" style={{ backgroundColor: color }} /></button>)}</div>
            <div className="model-textures__pickers">
              <label htmlFor="model-texture-from">{t('modelViewer.texture.from')}</label>
              <ViewerColorPicker id="model-texture-from" label={t('modelViewer.texture.from')} color={from} onChange={setFrom} />
              <label htmlFor="model-texture-to">{t('modelViewer.texture.to')}</label>
              <ViewerColorPicker id="model-texture-to" label={t('modelViewer.texture.to')} color={to} onChange={setTo} />
            </div>
            <label htmlFor="model-texture-tolerance">{t('modelViewer.texture.tolerance', { value: tolerance })}</label>
            <input id="model-texture-tolerance" type="range" min="0" max="100" step="1" value={tolerance} disabled={busy} onChange={event => setTolerance(Number(event.target.value))} />

          </fieldset>
        </div>
        {!!layers.length && <><strong>{t('modelWorkspace.layers')} · {layers.length}/32</strong>
          <ModelLayers layers={layers} disabled={!editable} onChange={update} /></>}
        <small>{t('modelViewer.texture.preview')}</small>
        {actionsVisible ? actionsTarget ? createPortal(actions, actionsTarget) : actionsTarget === undefined ? actions : null : null}
      </> : null}
    </>}
    {error ? <PublishedInlineEditorError domain="workflow.modelTextures" message={t('modelViewer.texture.error')} code={error} /> : null}
  </section>;
}
