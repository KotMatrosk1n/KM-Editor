/* SPDX-License-Identifier: GPL-3.0-only */
import { cancelled } from './useModelFailure';
import { invoke, isTauri } from '@tauri-apps/api/core';
import { Box, X } from 'lucide-react';
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { z } from 'zod';
import { kmCommandNames, projectPathsSchema, type EditSession, type ProjectPaths } from '../../bridge/contracts';
import { sendProjectBridgeRequest } from '../../bridge/projectBridgeRequest';
import { restorationRevision } from '../../bridge/restorationRequestContext';
import { usePublishCommonEditorDiagnostics } from '../../components/CommonEditorDiagnostics';
import { LoadingProgress } from '../../components/LoadingProgress';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { useModalDialog } from '../../components/useModalDialog';
import { ContextHelp } from '../../components/ContextHelp';
import { EditorRecordTable } from '../../components/EditorRecordTable';
import { useLocalization } from '../../localization';
import { HeaderMemoryUsage } from '../settings/ProcessMemoryPanel';
import { modelError, useModelViewport, type ModelBackground, type ModelViewOptions } from './useModelViewport';
import { ModelResources } from './ModelResources';
import { ModelProjects } from './ModelProjects';
import { ModelEditHistory, ModelHistoryContext, useProjectSection } from './ModelEditHistory';
import { ModelWorkspaceTools, ModelParts, ModelHistoryPanel } from './ModelWorkspaceTools';
import { ModelInspectorDivider } from './ModelInspectorDivider';
import { lazy, Suspense } from 'react';
import { MotionSequence } from './MotionSequence';
import { MotionEditor } from './MotionEditor';
import { stagedMotions } from './motionBridge';
import { ModelTimeline } from './ModelTimeline';
import { ModelTextureInspector, type ModelUv } from './ModelTextureInspector';
import { ViewerColorPicker } from './ViewerColorPicker';
import { ModelLightControls, useModelLight } from './ModelLightControls';
import { ModelPoseControls } from './ModelPoseControls';
import type { ModelReference } from './useModelViewport';
import { ModelTextureEditor } from './ModelTextureEditor';
import { ModelMaterialEditor } from './ModelMaterialEditor';
import { loadModelProperties, stagedAssetChanges, type AssetChange, type TextureChange, type ModelProperties, type ModelTexture } from './modelTextureBridge';
import './ModelViewerSection.css';
import './ModelWorkspace.css';
import './MeshStudio.css';
import { DockHandle, meshModes, ReviewTarget, useModelDesk, WorkspaceBar } from './ModelDesk';
import { ModelTree } from './ModelTree';
import './ModelDesk.css';

function WorkspaceState<T>({read,load}:{read:()=>T;load:(v:T)=>void}){
  const state=JSON.stringify(read());
  const last=useRef(state);
  useProjectSection('view',read,load,last.current===state?undefined:state);
  useEffect(()=>{last.current=state;},[state]);
  return null;
}
const MeshStudio = lazy(() => import('./MeshStudio'));
const catalogSchema = z.array(z.object({
  id: z.string().max(1024), species: z.number().int(), form: z.number().int(), gender: z.number().int(), name: z.string(),
  formLabel: z.string().nullish(),
  category: z.enum(['pokemon', 'trainers', 'npcs', 'objects', 'environment', 'other']).default('pokemon'), shiny: z.boolean().default(false)
})).max(8192);
type Entry = z.infer<typeof catalogSchema>[number];
function nativeGroup(tab: string) {
  if (tab === 'animation') return 'animation';
  return tab === 'textures' || tab === 'materials' ? 'shading' : 'layout';
}

function modelFamily(entry: Entry) {
  return entry.species > 0 ? `${entry.category}:${entry.species}` : entry.id;
}

// Only defer mesh rebuilds. References, file export and animation changes use the live state.
function useModelPreviewDraft(workspace: string, textures: TextureChange[], assets: AssetChange[]) {
  const [preview, setPreview] = useState({ workspace, textures, assets });
  useEffect(() => {
    if (preview.workspace !== workspace) {
      setPreview({ workspace, textures, assets });
      return;
    }
    if (preview.textures === textures && preview.assets === assets) return;
    const timer = setTimeout(() => setPreview({ workspace, textures, assets }), 300);
    return () => clearTimeout(timer);
  }, [workspace, textures, assets, preview]);
  return preview.workspace === workspace ? preview : { textures, assets };
}

const backgroundKey = 'km-editor.model-viewer.background';
const defaultBackgroundColor = '#343b44';
const backgroundSchema = z.object({ color: z.string().regex(/^#[0-9a-f]{6}$/i), grid: z.boolean() });
function readBackground(): ModelBackground {
  try { return backgroundSchema.parse(JSON.parse(localStorage.getItem(backgroundKey) ?? 'null')); }
  catch { return { color: defaultBackgroundColor, grid: false }; }
}
export default function ModelViewerSection({ paths, session, disabled, onStage, onStageAsset, onDirtyChange, catalogRevision = '' }: {
  paths: ProjectPaths; session: EditSession | null; disabled: boolean;
    catalogRevision?: string;
  onStage: (model: string, change: TextureChange | TextureChange[]) => Promise<boolean>;
  onStageAsset: (model: string, change: AssetChange | AssetChange[] | null, restore?: boolean, textures?: TextureChange[]) => Promise<boolean>;
  onDirtyChange: (section: 'modelViewer', dirty: boolean) => void;
}) {
  const { t, translateLiteral } = useLocalization();
  const [catalog, setCatalog] = useState<Entry[]>([]);
  const [selected, setSelected] = useState('');
  const [animation, setAnimation] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [catalogError, setCatalogError] = useState<string | null>(null);
  const [revision, setRevision] = useState(0);
  const [query, setQuery] = useState('');
  const [category, setCategory] = useState('all');
  const [background, setBackground] = useState(readBackground);
  const [light, setLight] = useModelLight();
  const [textureChanges, setTextureChanges] = useState<TextureChange[]>([]);
  const [textureDirty, setTextureDirty] = useState(false);
  const [motions, setMotions] = useState<AssetChange[]>([]);
  const [motionDirty, setMotionDirty] = useState(false);
  const [studioTarget,setStudioTarget]=useState<HTMLDivElement|null>(null);
  const [studio,setStudio]=useState(false);
  const [sheetTarget, setSheetTarget] = useState<HTMLDivElement | null>(null);
  const [materialDirty, setMaterialDirty] = useState(false);
  const [editing, setEditing] = useState(false);
  const [closePrompt, setClosePrompt] = useState(false);
  const [actionsTarget, setActionsTarget] = useState<HTMLDivElement | null>(null);
  const [assetChanges, setAssetChanges] = useState<AssetChange[] | null>(null);
  const [restoreRevision, setRestoreRevision] = useState(0);
  const [restoring, setRestoring] = useState(false);
  const [restoreError, setRestoreError] = useState(false);
  const pathKey = JSON.stringify(paths);
  const history = useMemo(() => new ModelEditHistory(), [selected, pathKey, restoreRevision, editing]);
  const [tab, setTab] = useState('materials');
  const inspector = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => { inspector.current?.scrollTo(0, 0); }, [tab, editing]);
  const [original, setOriginal] = useState(false);
  const [properties, setProperties] = useState<ModelProperties | null>(null);
  const [options, setOptions] = useState<ModelViewOptions>({ display: 0, wireframe: false, hidden: [], selected: null });
  const [selectionRevision, setSelectionRevision] = useState(0);
  const selectPart = (part: number | null) => {
    setOptions(old => ({ ...old, selected: part }));
    setSelectionRevision(value => value + 1);
  };
  const [statistics, setStatistics] = useState(false);
  const [inGame, setInGame] = useState(true);
  const [compare, setCompare] = useState(0);
  const [divider, setDivider] = useState(0.5);
  const [blink, setBlink] = useState(false);
  const [reference, setReference] = useState<ModelReference>();
  const [highlight, setHighlight] = useState(false);
  const [usage, setUsage] = useState<string[]>([]);
  const picker = useRef<((color: string, pixel: number) => void) | null>(null);
  useEffect(() => {
    if (compare !== 4) return;
    const timer = window.setInterval(() => setBlink(old => !old), 850);
    return () => window.clearInterval(timer);
  }, [compare]);
  const [image, setImage] = useState<ModelTexture | null>(null);
  const [uv, setUv] = useState<ModelUv[]>([]);
  const [split, setSplit] = useState(true);
  const followTexture = useCallback((texture: ModelTexture) => {
    setUsage(texture.materials); setTextureName(texture.id);
    setImage(current => current ? texture : null);
  }, []);
  useEffect(() => { history.clear(); if (!editing) { setOriginal(false); setImage(null); } }, [editing, history]);
  const [mode, setMode] = useState('');
  const [meshDirty, setMeshDirty] = useState(false);
  const [paintDirty, setPaintDirty] = useState(false);
  const meshActive = editing && meshModes.includes(mode);
  const room = meshActive ? mode : nativeGroup(tab);
  const desk = useModelDesk(room, editing);
  const inspectorOpen = desk.inspector;
  const inspectorWidth = desk.docks.right ?? null;
  const setInspectorOpen = (inspector: boolean) => desk.update({inspector});
  const inspectTab = (next: string) => {
    setTab(next);
    desk.update({ inspector: true }, nativeGroup(next));
  };
  const setInspectorWidth = (right: number|null) => desk.update({right});
  const [review,setReview] = useState<HTMLDivElement|null>(null);
  const [tree,setTree] = useState<HTMLDivElement|null>(null);
  const [textures,setTextures] = useState<ModelTexture[]>([]);
  const [textureRequest,requestTexture] = useState<{id:string}>();
  const [materialRequest,requestMaterial] = useState<{id:string}>();
  const [textureName,setTextureName] = useState('');
  const locked = restoring || original || paintDirty || disabled;
  const go = (next:string) => {
    if (meshModes.includes(next)) setMode(next);
    else {
      setMode(mode ? 'paused' : '');
      setTab(next === 'layout' ? 'parts' : next === 'shading' ? 'materials' : next);
    }
  };
  const dirty = textureDirty || materialDirty || motionDirty || meshDirty || paintDirty;
  const savedMotions = useMemo(() => stagedMotions(session, selected), [session, selected]);
  const stagedAssets = useMemo(() => stagedAssetChanges(session, selected), [session, selected]);
  const pendingRestore = stagedAssets.some(change => change.restore);
  const dirtyChange = useCallback((value: boolean) => setTextureDirty(value), []);
  const materialDirtyChange = useCallback((value: boolean) => setMaterialDirty(value), []);
  const closeEditor = () => {
    setClosePrompt(false);
    if (dirty) {
      setTextureChanges([]); setAssetChanges(null);
      setTextureDirty(false); setMaterialDirty(false); setMotionDirty(false); setMotions([]);
      setRestoreRevision(value => value + 1);
    }
    setMode(''); setMeshDirty(false); setPaintDirty(false); setEditing(false);
  };
  const requestClose = () => {
    if (dirty || restoring || history.locked || (session?.pendingEdits.length ?? 0) > 0) setClosePrompt(true);
    else closeEditor();
  };
  const dialog = useModalDialog<HTMLElement>({ enabled: editing, onClose: requestClose });
  useEffect(() => { onDirtyChange('modelViewer', dirty); }, [dirty, onDirtyChange]);
  useEffect(() => () => onDirtyChange('modelViewer', false), [onDirtyChange]);
  useEffect(() => {
    try { localStorage.setItem(backgroundKey, JSON.stringify(background)); } catch { /* Session controls remain usable when storage is unavailable. */ }
  }, [background]);
  const supported = ['sword', 'shield', 'scarlet', 'violet', 'za', 'pla'].some(game => game === paths.selectedGame);
  const vanillaAssets = useMemo(() => (properties?.vanillaAssets ?? properties?.assets ?? []).map(a => ({ asset: a.id, sourceHash: a.sourceHash, changes: [], restore: true })), [properties]);
  const workspaceKey = JSON.stringify([pathKey, selected, restoreRevision]);
  const currentAssets = useMemo(() => {
    const changes = assetChanges ?? stagedAssets;
    if (pendingRestore) return changes;
    const clips = new Map(savedMotions.map(change => [change.asset, change]));
    for (const change of motions) {
      if (change.motion) clips.set(change.asset, change);
      else clips.delete(change.asset);
    }
    const combined = new Map(changes.map(c => [c.asset, c]));
    for (const c of [...stagedAssets, ...savedMotions]) {
      if (c.geometry || c.structure) combined.set(c.asset, { ...c, ...combined.get(c.asset), motion:undefined, geometry:c.geometry, structure:c.structure });
    }
    for (const c of clips.values()) combined.set(c.asset, { ...c, structure:combined.get(c.asset)?.structure ?? c.structure });
    return [...combined.values()];
  }, [assetChanges, stagedAssets, pendingRestore, savedMotions, motions]);
  useEffect(() => {
    setCompare(0); setReference(undefined); setHighlight(false);
    setOptions(old => ({ ...old, pose: [], skeleton: false, onion: 0, bone: 0 }));
  }, [workspaceKey, editing]);
  const preview = useModelPreviewDraft(workspaceKey, textureChanges, currentAssets);
  const splitView = editing && !meshActive && room==='shading' && !!image;
  const inspectFrame=useRef<{name:string;frame:number}|null>(null);
  const viewer = useModelViewport(paths, selected, animation, revision, studio || meshActive || (splitView && !split), background, original ? [] : preview.textures,
    original ? vanillaAssets : preview.assets, light,
    editing ? { ...options, statistics, inGame, divider, compare: compare === 4 && blink ? 5 : compare,
      highlight: highlight && tab === 'textures' ? usage : [] } : { display: 0, wireframe: false, hidden: [], selected: null, statistics: false, inGame: true },
    selectPart, redo => { if (!original && !disabled && !restoring) { if (redo) history.redo(); else history.undo(); } },
    compare ? reference ?? { textures: [], assets: vanillaAssets } : undefined,
    bone => { setOptions(old => ({ ...old, bone })); inspectTab(tab === 'animation' ? 'animation' : 'parts'); });
  const views = useRef(new Map<string, Pick<ModelViewOptions,'display'|'wireframe'|'hidden'>>());
  const lastGroup = useRef(desk.group);
  useLayoutEffect(() => {
    if (!editing) { views.current.clear(); lastGroup.current=desk.group; return; }
    if (lastGroup.current===desk.group) return;
    const {display,wireframe,hidden}=options;
    views.current.set(lastGroup.current,{display,wireframe,hidden});
    const saved=views.current.get(desk.group);
    lastGroup.current=desk.group;
    if(saved) setOptions(old=>({...old,...saved}));
  },[desk.group,editing]);
  useEffect(() => {
    if(!editing || meshActive || !desk.settings.frame || options.selected===null) return;
    const timer=window.setTimeout(()=>void viewer.camera('selection'),70);
    return ()=>clearTimeout(timer);
  },[editing,meshActive,options.selected,selectionRevision,desk.settings.frame]);
  useEffect(()=>{
    const request=inspectFrame.current;
    if(!request || viewer.info?.clip!==request.name || meshActive)return;
    inspectFrame.current=null;
    const time=request.frame/viewer.info.frameRate;
    void viewer.playback('pause').then(()=>viewer.playback('seek',time));
  },[viewer.info,meshActive,viewer.playback]);
  useEffect(() => {
    views.current.clear(); requestTexture(undefined); requestMaterial(undefined);
    history.clear(); setOriginal(false); setProperties(null); setImage(null); setUv([]);
    setOptions({ display: 0, wireframe: false, hidden: [], selected: null });
  }, [selected, pathKey, restoreRevision, history]);
  useEffect(() => {
    if (!selected || !editing) return;
    let live = true;
    void loadModelProperties(paths, selected).then(value => { if (live) setProperties(value); }).catch(() => { if (live) setProperties(null); });
    return () => { live = false; };
  }, [selected, pathKey, editing, restoreRevision]);
  useEffect(() => {
    if (!editing || meshActive) return;
    const shortcut = (event: KeyboardEvent) => {
      if ((!event.ctrlKey && !event.metaKey) || !['z','y'].includes(event.key.toLowerCase()) || disabled || restoring || original) return;
      if (event.target instanceof Element && event.target.closest('input, textarea, [contenteditable="true"]')) return;
      event.preventDefault(); if (event.shiftKey || event.key.toLowerCase() === 'y') history.redo(); else history.undo();
    };
    window.addEventListener('keydown', shortcut);
    return () => window.removeEventListener('keydown', shortcut);
  }, [editing, history, disabled, restoring, original, meshActive]);
  useEffect(() => {
    setUv([]);
    if (!image || !viewer.info) return;
    let live = true;
    const parts = viewer.info.parts.filter(part => image.materials.includes(part.material));
    void (async () => {
      const values: ModelUv[] = [];
      for (const part of parts) {
        if (!live) return;
        try {
          const mesh = await viewer.inspect(part.id);
          if (mesh.indices.length >= 3 && mesh.vertices.length) values.push(mesh);
        } catch { /* Some parts have no inspectable UV data. */ }
      }
      if (live) setUv(values);
    })();
    return () => { live = false; };
  }, [image, viewer.info]);
  const error = catalogError ?? viewer.error;
  const speciesRevision = restorationRevision(session);
  useEffect(() => { setCatalog([]); setSelected(''); setAnimation(null); }, [pathKey]);
  useEffect(() => {
    setCatalogError(null); setLoading(false);
    if (!supported || !isTauri()) return;
    let active = true; setLoading(true);
    void (async () => {
      try {
        const entries = await sendProjectBridgeRequest(
          requestJson => invoke<string>('project_bridge', { requestJson }),
          kmCommandNames.modelCatalog, { paths: projectPathsSchema.parse(JSON.parse(pathKey)) }, catalogSchema
        );
        if (active) setCatalog(entries);
      } catch (cause) { if (active) setCatalogError(modelError(cause)); }
      finally { if (active) setLoading(false); }
    })();
    return () => { active = false; };
  }, [pathKey, supported, revision, speciesRevision, catalogRevision]);
  useEffect(() => { setQuery(''); setCategory('all'); }, [pathKey]);
  const categories = useMemo(() => [...new Set(catalog.map(entry => entry.category))], [catalog]);
  const groups = useMemo(() => {
    const results = new Map<string, Entry[]>();
    const search = query.trim().toLocaleLowerCase();
    for (const entry of catalog) {
      if (category !== 'all' && entry.category !== category) continue;
      if (search) {
        const terms = [`${entry.name} ${entry.species || ''} ${entry.id}`];
        if (entry.formLabel) {
          terms.push(`${entry.name} ${entry.formLabel}`, `${entry.formLabel} ${entry.name}`, `${entry.name} (${entry.formLabel})`);
          if (entry.formLabel.startsWith('Mega ')) terms.push(`Mega ${entry.name}${entry.formLabel.slice(4)}`);
        }
        if (!terms.some(term => term.toLocaleLowerCase().includes(search))) continue;
      }
      const key = modelFamily(entry);
      const group = results.get(key) ?? [];
      group.push(entry);
      results.set(key, group);
    }
    return [...results.values()];
  }, [catalog, category, query]);
  const entry = catalog.find(value => value.id === selected);
  const modelName = entry?.formLabel ? `${entry.name} (${entry.formLabel})` : entry?.name;
  const message = error === 'KM-MODEL-GPU-UNAVAILABLE' ? 'modelViewer.gpuError' : error === 'KM-MODEL-BUSY' ? 'modelViewer.busyError' : 'modelViewer.loadError';
  usePublishCommonEditorDiagnostics(restoreError ? [{ code: 'KM-MODEL-ASSET-RESTORE-FAILED', domain: 'workflow.modelTextures', message: t('modelEditor.error'), severity: 'error' }] : error ? [{ code: error, domain: 'workflow.modelViewer', message: t(message), severity: 'error' }] :
    (viewer.info?.warnings ?? []).map(warning => ({ code: 'KM-MODEL-PARTIAL', domain: 'workflow.modelViewer', message: t(`modelViewer.warning.${warning}`), severity: 'warning' })));
  const select = (id: string) => {
    if (id === selected) return;
    setTextureChanges([]);
    setAssetChanges(null);
    setSelected(id);
    setAnimation(null);
  };
  const family = entry ? modelFamily(entry) : undefined;
  const variants = useMemo(() => family ? catalog.filter(item => modelFamily(item) === family) : [], [catalog, family]);
  const restore = async () => {
    if (history.locked) return;
    history.lock(true);
    setRestoring(true); setRestoreError(false);
    try {
      if (await onStageAsset(selected, null, true)) { setTextureChanges([]); setAssetChanges(null); setRestoreRevision(value => value + 1); }
      else setRestoreError(true);
    } catch (cause) { if (!cancelled(cause)) setRestoreError(true); } finally { setRestoring(false); history.lock(false); }
  };
  return <ModelHistoryContext.Provider value={history}><ReviewTarget.Provider value={review}>
    <section ref={dialog} style={editing ? desk.style : undefined} data-focus={editing && desk.focus}
      data-density={desk.settings.comfortable?'comfortable':'compact'} className={`panel wide-panel model-viewer${editing ? ' model-viewer--editing' : ''}`} role={editing ? 'dialog' : undefined} aria-modal={editing || undefined} aria-labelledby="model-viewer-title" tabIndex={editing ? -1 : undefined}>
    {editing&&<WorkspaceState key={workspaceKey} read={()=>({mode,animation,options,tab,light,background,inspectorOpen,inspectorWidth,inGame,statistics})}
      load={v=>{
        setMeshDirty(false);setPaintDirty(false);
        setMode(v.mode);setAnimation(v.animation);setOptions(v.options);setTab(v.tab);setLight(v.light);setBackground(v.background);
        desk.update({inspector:v.inspectorOpen??true,right:v.inspectorWidth??null});
        setInGame(v.inGame??true);setStatistics(!!v.statistics);
      }}/>}
    <div data-editor-portal-host className="editor-portal-host" />
    <header className="model-viewer__header">
      <div className="model-viewer__header-status"><Box aria-hidden="true" size={22} />{editing ? <HeaderMemoryUsage /> : null}</div>
      <div className="model-viewer__heading">
        <h2 id="model-viewer-title">{t(editing ? 'modelEditor.title' : 'modelViewer.title')}</h2>
        {editing && modelName ? <p data-localization-ignore="true" title={modelName}>{modelName}</p> : null}
      </div>
      {editing && <ModelProjects key={workspaceKey} dirty={dirty} scope={'model/'+paths.selectedGame+'/'+selected+'/'} history={history}
        source={properties?JSON.stringify(properties.assets.map(a=>[a.id,a.sourceHash])):''}
        disabled={disabled||restoring||pendingRestore||original}/>}
      {editing ? <button type="button" className="model-workspace__close" aria-label={t('modelEditor.close')} onClick={requestClose}><X size={16} aria-hidden="true" /><span>{t('modelEditor.close')}</span></button> : null}
      {editing ? <div className="model-workspace__actions" hidden={meshActive} ref={setActionsTarget} /> : null}
      <ContextHelp label={t('modelViewer.title')}>
        <p>{t('modelViewer.description')}</p>
        <p>{t('modelViewer.scope')}</p>
        {paths.selectedGame === 'pla' ? <p>{t('modelViewer.plaScope')}</p> : null}
      </ContextHelp>
    </header>
    {editing && <WorkspaceBar desk={desk} disabled={locked||pendingRestore} go={go} dirty={dirty}/>}
    {!supported ? <p role="status">{t('modelViewer.unsupportedGame')}</p> : !isTauri() ? <p role="status">{t('modelViewer.desktopRequired')}</p> :
      <div className="model-viewer__workspace">
        <aside className="model-viewer__browser" aria-label={t('modelViewer.models', { count: catalog.length })}>
          <div className="model-viewer__toolbar"><strong>{t('modelViewer.models', { count: catalog.length })}</strong>
            <button type="button" onClick={() => { setTextureChanges([]); setAssetChanges(null); setRevision(value => value + 1); }} disabled={loading || dirty || disabled}>{t('modelViewer.reload')}</button>
          </div>
          <div className="model-viewer__filters">
            <div className="model-viewer__filter">
              <label htmlFor="model-category">{t('modelViewer.category')}</label>
              <SearchableOptionInput id="model-category" ariaLabel={t('modelViewer.category')} disabled={false} isFiniteCatalog localizeOptions={false}
                value={category} onChange={setCategory} options={[{ value: 'all', label: t('modelViewer.all') }, ...categories.map(value => ({ value, label: t(`modelViewer.category.${value}`) }))]} />
            </div>
            <div className="model-viewer__filter">
              <label htmlFor="model-search">{t('modelViewer.search')}</label>
              <input id="model-search" type="search" value={query} onChange={event => setQuery(event.target.value)} />
            </div>
          </div>
          <div className="model-viewer__catalog" aria-busy={loading}>
            {loading ? <LoadingProgress label={t('modelViewer.loading')} /> :
              <EditorRecordTable label={t('modelViewer.models', { count: catalog.length })}
                identityLabel={translateLiteral('Model')} rows={groups} rowId={group => modelFamily(group[0])}
                identity={([model]) => <span data-localization-ignore="true">{model.species > 0 ? `#${model.species} ` : ''}{model.name}</span>}
                columns={[{ id: 'variants', label: t('modelViewer.variantCount'), numeric: true, value: group => group.length }]}
                selection={family} disabled={dirty || disabled} empty={t('modelViewer.empty')}
                onSelect={group => select(group.find(item => item.id === selected)?.id ?? group[0].id)} />}
          </div>
        </aside>
        {editing && desk.panel && <aside className="desk-side">
          <DockHandle update={desk.update}/>
          <div className="desk-scroll">
            <h3>{t(desk.panel==='tree'?'desk.tree':'workbench.section.changes.label')}</h3>
            <strong className="desk-root" data-localization-ignore="true">{modelName}</strong>
            {desk.panel==='tree' ? meshActive ? <div ref={setTree}/> :
              <ModelTree viewer={viewer} options={options} setOptions={setOptions} selectPart={selectPart}
                properties={properties} textures={textures} current={textureName} assets={currentAssets} changes={textureChanges}
                onMaterial={(id,name)=>{
                  selectPart(viewer.info?.parts.find(p=>p.material===name)?.id??null);
                  desk.update({panel:'tree',inspector:true},'shading');requestMaterial({id}); setTab('materials');
                }}
                onTexture={id=>{desk.update({panel:'tree',inspector:true},'shading');requestTexture({id});setTab('textures');}}
                onBone={bone=>{desk.update({panel:'tree',inspector:true},tab==='animation'?'animation':'layout');setOptions(old=>({...old,bone,skeleton:true}));if(tab!=='animation')setTab('parts');}}
                onClip={id=>{desk.update({panel:'tree',inspector:true},'animation');setAnimation(id);setTab('animation');}}/> :
              <>
                {!dirty && <p>{t('desk.clean')}</p>}
                <div ref={setReview} className="desk-drafts"/>
                {!!(stagedAssets.length+savedMotions.length) && <details><summary>{t('desk.staged')}</summary>
                  {[...stagedAssets,...savedMotions].map((item,i)=><p key={i} data-localization-ignore="true">{item.asset}</p>)}
                </details>}
              </>}
          </div>
        </aside>}
        {editing && mode && <Suspense fallback={<p>{t('mesh.loading')}</p>}>
          <MeshStudio key={workspaceKey} desk={desk} tree={tree}
            clips={viewer.info?.clips} variants={variants} switchVariant={!dirty?select:undefined}
            inspect={(next,frame,name)=>{
              if(name){
                inspectFrame.current={name,frame:frame??0};
                setAnimation(name);
              }
              setMode('paused');inspectTab(next);
              if(!name&&frame!==undefined&&viewer.info){
                const time=frame/viewer.info.frameRate;
                void viewer.playback('pause').then(()=>viewer.playback('seek',time));
              }
            }} regular={entry?.shiny?variants.find(v=>!v.shiny && v.form===entry.form && v.gender===entry.gender)?.id:undefined} mode={mode} paths={paths} model={selected} properties={properties} assets={currentAssets}
            clip={viewer.info?.clip ?? animation ?? viewer.info?.clips[0]} textures={textureChanges} blocked={textureDirty}
            disabled={disabled || restoring || pendingRestore} onStage={onStage} onAsset={onStageAsset}
            onDirty={setMeshDirty} onPaint={setPaintDirty}/>
        </Suspense>}
        <div className="model-viewer__stage" data-mesh={meshActive} data-inspector={editing && inspectorOpen}>
          {editing ? <div className="model-workspace__top"><ModelWorkspaceTools key={workspaceKey} ready={!!viewer.info && !!properties} disabled={disabled || restoring}
            original={original} comparing={!!compare} onModes={() => { setCompare(compare ? 0 : 1); if (image) setSplit(true); }}
            onCompare={() => { setCompare(0); void viewer.playback('pause'); setOriginal(!original); }} options={options} onOptions={setOptions}
            camera={viewer.camera} bookmark={viewer.bookmark} projection={viewer.projection} stats={statistics} onStats={setStatistics} inGame={inGame} onLighting={setInGame} orientation={viewer.stats}
            historyOpen={inspectorOpen && tab === 'history'} onHistory={() => {
              inspectTab(inspectorOpen && tab === 'history' ? 'materials' : 'history');
            }} />
            {!!compare && <div className="model-compact-row model-comparison">
              {['wipe', 'side', 'difference', 'blink'].map((mode, i) => <button type="button" key={mode} aria-pressed={i+1 === compare}
                onClick={() => setCompare(i+1)}>{t('modelWorkspace.' + mode)}</button>)}
              {compare === 1 && <input type="range" aria-label={t('modelWorkspace.wipe')} min={0} max={1} step={.01} value={divider} onChange={e => setDivider(Number(e.target.value))} />}
              <button type="button" aria-pressed={!!reference} onClick={() => setReference(reference ? undefined : { textures: textureChanges, assets: currentAssets })}>
                {t(reference ? 'modelWorkspace.clearReference' : 'modelWorkspace.setReference')}</button>
              <small role="status">{viewer.referenceState === 'loading' ? t('modelViewer.loading') : viewer.referenceState === 'error' ? t('modelWorkspace.referenceError') :
                t(reference ? 'modelWorkspace.pinnedReference' : 'modelWorkspace.originalReference')}</small>
            </div>}
            {original ? <p className="model-workspace__comparison" role="status">{t('modelWorkspace.comparing')}</p> : null}
            {viewer.loading ? <LoadingProgress className="is-compact" operationKey={selected} label={t('modelViewer.opening')} /> : null}
          </div> : null}
          <div className="model-viewer__properties model-viewer__properties--primary">
          <div className="model-viewer__toolbar">
            <strong data-localization-ignore="true">{modelName ?? t('modelViewer.selectModel')}</strong>
            {!editing ? <button type="button" className="primary-button model-viewer__edit" disabled={!selected || disabled} onClick={() => setEditing(true)}>{t('modelEditor.edit')}</button> : null}
            <button type="button" disabled={!viewer.info} onClick={() => void viewer.camera('reset')}>{t('modelViewer.resetCamera')}</button>
          </div>
          {!editing && variants.length > 1 ? <div className="model-viewer__variant">
            <label htmlFor="model-variant">{translateLiteral('Model variant')}</label>
            <SearchableOptionInput id="model-variant" ariaLabel={translateLiteral('Model variant')} disabled={dirty || disabled} isFiniteCatalog localizeOptions={false}
              value={selected} onChange={select} options={variants.map(item => ({
                value: item.id,
                label: [item.formLabel, t('modelViewer.variant', { form: item.form, gender: item.gender }), item.shiny ? t('modelViewer.shiny') : ''].filter(Boolean).join(' · '),
              }))} />
          </div> : null}
          <details className="model-viewer__appearance">
            <summary>{t('modelViewer.backgroundStyle')}</summary>
            <div className="model-viewer__background">
            <label htmlFor="model-background-style">{t('modelViewer.backgroundStyle')}</label>
            <SearchableOptionInput id="model-background-style" ariaLabel={t('modelViewer.backgroundStyle')} disabled={false} isFiniteCatalog localizeOptions={false}
              value={background.grid ? 'grid' : 'solid'} onChange={value => setBackground(current => ({ ...current, grid: value === 'grid' }))}
              options={[{ value: 'solid', label: t('modelViewer.backgroundSolid') }, { value: 'grid', label: t('modelViewer.backgroundGrid') }]} />
            <label htmlFor="model-background-color">{t('modelViewer.backgroundColor')}</label>
            <ViewerColorPicker color={background.color} onChange={color => setBackground(current => ({ ...current, color }))} />
            <button type="button" disabled={background.color.toLowerCase() === defaultBackgroundColor}
              onClick={() => setBackground(current => ({ ...current, color: defaultBackgroundColor }))}>{t('modelViewer.resetBackground')}</button>
            </div>
          </details>
          {viewer.loading && !editing ? <LoadingProgress className="is-compact" operationKey={selected}
            label={t('modelViewer.opening')} onCancel={!editing && !dirty ? () => select('') : undefined}
            cancelLabel={t('modelViewer.cancel')} /> : null}
          </div>
          <div className="model-workspace__surface" data-mode={splitView && image ? split ? 'split' : 'image' : 'model'}>
            <div ref={viewer.viewport} className="model-viewer__viewport" tabIndex={0} role="region" aria-label={t('modelViewer.viewport')}
              style={{ backgroundColor: background.color }}
              onFocus={() => { if (viewer.info) void viewer.camera('focus'); }} onContextMenu={event => event.preventDefault()}>
              <div className="motion-surface" hidden={!studio} ref={setStudioTarget} />
              <p role="status">{!selected ? t('modelViewer.selectModel') : error ? t(message) : ''}</p>
            </div>
            {splitView && image ? <ModelTextureInspector onPick={(color, pixel) => picker.current?.(color, pixel)} paths={paths} model={selected} texture={image}
              changes={original ? [] : textureChanges.find(change => change.texture === image.id)?.changes ?? []} original={original} uv={uv} split={split} onSplit={() => setSplit(!split)}
              onClose={() => setImage(null)} /> : null}
          </div>
          {!editing ? <div className="model-viewer__controls"><ContextHelp label={t('modelViewer.viewport')}>{t('modelViewer.controls')}</ContextHelp></div> : null}
          {editing && statistics && viewer.info ? <div className="model-workspace__statistics">
            <span>{viewer.stats.fps.toFixed(0)} FPS</span>
            <span>{t('modelWorkspace.triangles', { count: viewer.info.parts.reduce((sum, part) => sum + part.triangles, 0) })}</span>
            <span>{t('modelWorkspace.textureMemory', { value: (viewer.info.textureBytes / 1048576).toFixed(1) })}</span>
            <span>{t('modelWorkspace.renderTime', { value: viewer.frameMs.toFixed(1) })}</span>
            <span>{t('modelWorkspace.textureDimensions')} <span data-localization-ignore="true">{[...new Set(viewer.info.textures.map(size => size.join(' × ')))].join(', ')}</span></span>
          </div> : null}
          <span role="status">{viewer.info ? t('modelViewer.adapter', { adapter: viewer.info.adapter }) : ''}</span>
          {entry ? <small className="model-viewer__identifier" data-localization-ignore="true">{entry.id}</small> : null}
          <ModelTimeline desk={editing?desk:undefined} key={workspaceKey} viewer={viewer} editing={editing} onAnimation={setAnimation} sheetTarget={setSheetTarget} />
          {editing && !meshActive && inspectorOpen ? <ModelInspectorDivider inspector={inspector} onResize={setInspectorWidth} /> : null}
          <div ref={inspector} id="model-inspector" className="model-viewer__properties model-viewer__properties--secondary" hidden={!editing || !inspectorOpen}>
          {editing ? <nav className="model-workspace__tabs" aria-label={t('modelWorkspace.inspector')}>
            {['parts','materials','textures','scene','animation'].map(value => <button className="editor-section-choice" type="button" key={value}
              data-dirty={(value === 'animation' && motionDirty) || (value === 'materials' && materialDirty) || (value === 'textures' && textureDirty) || undefined}
              aria-pressed={tab === value} onClick={() => inspectTab(value)}>{value === 'animation' ? t('motion.animate') : t(`modelWorkspace.${value}`)}</button>)}
          </nav> : null}
          {editing && properties?.structures && <ModelResources key={workspaceKey} tab={tab} paths={paths} model={selected}
            properties={properties} catalog={catalog} staged={[...stagedAssets,...savedMotions]} onStage={onStageAsset}
            disabled={disabled || restoring || pendingRestore || original || dirty} />}
          {editing && <div hidden={tab !== 'animation'}>
            <div className="motion-editor"><MotionSequence key={workspaceKey} viewer={viewer} onAnimation={setAnimation} /></div>
            <MotionEditor key={workspaceKey} properties={properties} revealInspector={()=>setInspectorOpen(true)} surface={studioTarget} show={setStudio} catalog={catalog} textures={textureChanges} paths={paths} model={selected} saved={savedMotions} assets={currentAssets} viewer={viewer}
              active={tab === 'animation' && !meshActive} options={options} onOptions={setOptions}
              disabled={disabled || restoring || pendingRestore || original} onStage={onStageAsset}
              onPreview={setMotions} onDirty={setMotionDirty} actions={actionsTarget} timeline={sheetTarget} onAnimation={setAnimation} />
          </div>}
          {editing && tab === 'history' ? <ModelHistoryPanel /> : null}
          <div hidden={editing && tab !== 'parts'}>
            {editing && <ModelPoseControls key={"pose-" + workspaceKey} bones={viewer.info?.bones ?? []} options={options} onOptions={setOptions} />}
            {editing ? <ModelParts key={workspaceKey} parts={viewer.info?.parts ?? []} options={options} onOptions={setOptions} onSelect={selectPart}
            onMaterial={() => { setSelectionRevision(value => value + 1); inspectTab('materials'); }} /> : null}</div>
          <div hidden={editing && tab !== 'scene'}>
            {editing && !inGame ? <ModelLightControls light={light} onChange={setLight} /> : editing ? <p className="model-workspace__lighting-help">{t('modelWorkspace.inGameHelp')}</p> : null}
            {editing ? <div className="model-workspace__scene-background">
              <h3>{t('modelViewer.backgroundStyle')}</h3>
              <label><input type="checkbox" checked={background.grid} onChange={event => setBackground(old => ({ ...old, grid: event.target.checked }))} />{t('modelViewer.backgroundGrid')}</label>
              <ViewerColorPicker id="model-scene-background" label={t('modelViewer.backgroundColor')} color={background.color} onChange={color => setBackground(old => ({ ...old, color }))} />
              <button type="button" disabled={background.color === defaultBackgroundColor} onClick={() => setBackground(old => ({ ...old, color: defaultBackgroundColor }))}>{t('modelViewer.resetBackground')}</button>
            </div> : null}
          </div>
          {selected ? <div hidden={!editing}>
            {editing ? <>
              <details className="model-workspace__restore"><summary>{t('modelEditor.restore')}</summary><p>{t('modelEditor.restoreHelp')}</p>
              <button type="button" disabled={disabled || restoring} onClick={() => void restore()}>{t(restoring ? 'modelEditor.restoring' : 'modelEditor.restore')}</button>
              </details>
              {restoreError ? <p role="alert">{t('modelEditor.error')}</p> : null}
              {dirty ? <p role="status">{t('modelEditor.dirty')}</p> : null}
              {pendingRestore ? <p role="status">{t('modelEditor.pendingRestore')}</p> : null}
              <div hidden={tab !== 'materials'}><ModelMaterialEditor request={materialRequest} key={workspaceKey} paths={paths} model={selected} session={session} disabled={disabled || restoring || pendingRestore || original}
                actionsTarget={actionsTarget} actionsVisible={tab === 'materials'}
                selectedMaterial={viewer.info?.parts.find(p => p.id === options.selected)?.material}
                selectionRevision={selectionRevision}
                onSelectMaterial={material => selectPart(viewer.info?.parts.find(p => p.material === material)?.id ?? null)}
                onDirtyChange={materialDirtyChange} onStage={onStageAsset} onPreview={setAssetChanges} /></div>
            </> : null}
            <div hidden={editing && tab !== 'textures'}><ModelTextureEditor list={setTextures} request={textureRequest} key={workspaceKey} paths={paths} model={selected} session={session} disabled={disabled || restoring || pendingRestore || original}
              actionsTarget={editing ? actionsTarget : undefined} actionsVisible={!editing || tab === 'textures'}
              selectedMaterial={viewer.info?.parts.find(p => p.id === options.selected)?.material} picker={picker} highlight={highlight} onHighlight={() => setHighlight(old => !old)}
              onMaterial={name => { selectPart(viewer.info?.parts.find(p => p.material === name)?.id ?? null); inspectTab('materials'); }}
              onTextureChange={followTexture} onInspect={image ? undefined : setImage}
              selectionRevision={selectionRevision}
              onPreview={setTextureChanges} onStage={onStage} onDirtyChange={dirtyChange} /></div>
          </div> : null}
          </div>
        </div>
      </div>}
    {error ? <p className="model-viewer__error" role="alert">{t(message)} <code>{error}</code></p> : null}
    {closePrompt ? <ModelClosePrompt onStay={() => setClosePrompt(false)} onClose={closeEditor} /> : null}
  </section></ReviewTarget.Provider></ModelHistoryContext.Provider>;
}

function ModelClosePrompt({ onStay, onClose }: { onStay: () => void; onClose: () => void }) {
  const { t, translateLiteral } = useLocalization();
  const dialog = useModalDialog({ onClose: onStay });
  return <div className="modal-backdrop model-workspace__close-prompt" role="presentation">
    <section className="modal-panel" role="dialog" aria-modal="true" aria-labelledby="model-close-title" aria-describedby="model-close-description" ref={dialog} tabIndex={-1}>
      <h2 id="model-close-title">{t('modelEditor.closeTitle')}</h2>
      <p className="modal-copy" id="model-close-description">{t('modelEditor.closeDescription')}</p>
      <div className="modal-actions">
        <button type="button" className="secondary-button" onClick={onStay}>{translateLiteral('Stay Here')}</button>
        <button type="button" className="danger-button" onClick={onClose}>{t('modelEditor.close')}</button>
      </div>
    </section>
  </div>;
}
