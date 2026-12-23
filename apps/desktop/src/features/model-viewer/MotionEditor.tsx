/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { DraftReview } from './ModelDesk';
import { cancelled, useModelFailure } from './useModelFailure';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { createPortal } from 'react-dom';
import { useEffect, useMemo, useState, useSyncExternalStore } from 'react';
import { useLocalization } from '../../localization';
import type { ProjectPaths } from '../../bridge/contracts';
import { useModelDraft, useModelHistory } from './ModelEditHistory';
import { MotionStudio, useStudioControls, type StudioProps } from './MotionStudio';
import type { AssetChange, ModelProperties } from './modelTextureBridge';
import type { ModelViewOptions, useModelViewport } from './useModelViewport';
import { assignMotion, bake, blankLayer, type Rig, type Sheet } from './motion';
import { storage } from './ModelProjects';
import { loadRig, readSheet, projectSchema, type Project } from './motionBridge';
import { MotionWorkshop } from './MotionWorkshopPanel';
import { MotionCompose } from './MotionCompose';
import type { Segment } from './motionTools';
import { MotionGround } from './MotionGround';
import { MotionControls } from './MotionControls';
import { MotionFiles } from './MotionFiles';
import './MotionEditor.css';

// Keep the shelf available across models, games and restarts.
let shelf: Project[] = [];
const subscribers = new Set<() => void>();
function subscribe(listener: () => void) {
  subscribers.add(listener);
  return () => { subscribers.delete(listener); };
}
if(typeof indexedDB!=='undefined')void storage<Project[]>('motion').then(items=>{
  if(items&&!shelf.length){setLibrary(items.map(item=>projectSchema.parse(item)));}
}).catch(()=>{});
function setLibrary(items: Project[]) {
  items=items.map(item=>item.libraryId?item:{...item,libraryId:crypto.randomUUID()});
  void storage('motion',items).catch(()=>{});
  shelf = items;
  subscribers.forEach(fn => fn());
}

type Draft = { rig: Rig; sheet: Sheet };
export type MotionProps = StudioProps & {
  properties?: ModelProperties|null; revealInspector?:()=>void;
  paths: ProjectPaths; model: string; saved: AssetChange[]; assets?: AssetChange[]; viewer: ReturnType<typeof useModelViewport>;
  active: boolean; options: ModelViewOptions; onOptions: (value: ModelViewOptions) => void;
  disabled: boolean; onStage: (model: string, change: AssetChange | AssetChange[]) => Promise<boolean>;
  onPreview: (changes: AssetChange[]) => void; onDirty: (dirty: boolean) => void;
  actions: HTMLElement | null; timeline: HTMLElement | null; onAnimation: (id: string) => void;
};

export function MotionEditor(props: MotionProps) {
  const { active, model, paths, saved, viewer, onDirty, onPreview, actions, onStage } = props;
  const { t } = useLocalization();
  const controls = useStudioControls(props);
  const history = useModelHistory();
  const [drafts, edit, replace] = useModelDraft<Record<string, Draft>>({}, 'motion');
  const [sourceClip, setSourceClip] = useState('');
  const [segment, setSegment] = useState<Segment>();
  const [loaded, setLoaded] = useState<Rig>();
  const [failure, setFailure] = useState('');
  const [trial, setTrial] = useState<AssetChange>();
  const [busy, setBusy] = useState(false);
  const [showOriginal, setShowOriginal] = useState(true);
  const library = useSyncExternalStore(subscribe, () => shelf);
  const clip = viewer.info?.clip;
  const rig = loaded?.clip.id === clip ? loaded : undefined;
  const locked = props.disabled || busy || !!history?.locked;
  useEffect(() => {
    if (!active || !clip || rig) return;
    let live = true;
    setFailure('');
    void loadRig(paths, model, clip).then(value => { if (live) setLoaded(value); })
      .catch(cause => { if (live && !cancelled(cause)) setFailure('KM-MODEL-MOTION-LOAD-FAILED'); });
    return () => { live = false; };
  }, [active, clip, rig, model, paths]);

  const prepared = useMemo(() => Object.entries(drafts).map(([asset, draft]) => {
    try {
      const change = bake(draft.rig, draft.sheet, asset !== draft.rig.id);
      return { asset, change, error: false };
    } catch { return { asset, error: true, change: undefined }; }
  }), [drafts]);
  useEffect(() => {
    onDirty(prepared.length > 0);
    const previews = prepared.filter(p => !p.error && p.asset !== trial?.asset).map(p =>
      p.change ?? { asset: p.asset, sourceHash: drafts[p.asset].rig.sourceHash, changes: [] });
    onPreview(trial ? [...previews, trial] : previews);
  }, [prepared, drafts, onDirty, onPreview, trial]);
  const empty = useMemo(() => ({ layers: [blankLayer(t('motion.layer') + ' 1')], markers: [] }), [rig, t]);
  const staged = useMemo(() => {
    try { return readSheet(saved.find(c => c.asset === rig?.id)); } catch { return null; }
  }, [saved, rig]);
  const companion = rig?.signals && rig.signals.id !== rig.id ? rig.signals : undefined;
  const savedCompanion = useMemo(() => {
    if (!companion) return;
    try { return readSheet(saved.find(c => c.asset === companion.id)); } catch { return null; }
  }, [saved, companion]);
  const invalidMotion = staged === null || savedCompanion === null || prepared.some(entry => entry.error);
  useModelFailure(active && clip && failure || null, t('motion.error'));
  useModelFailure(active && invalidMotion ? 'KM-MODEL-MOTION-VALIDATION-FAILED' : null, t('motion.limit'));
  const review=prepared.length>0 ? <DraftReview label={t('mesh.animation')}>
    {[...new Set(Object.values(drafts).map(d=>d.rig.id))].map(id=>{
      const {rig}=Object.values(drafts).find(d=>d.rig.id===id)!;
      const group=prepared.filter(p=>drafts[p.asset].rig.id===id);
      return <div key={id} className="desk-change">
        <strong data-localization-ignore="true">{rig.clip.id}</strong>
        {group.map(p=><small key={p.asset} data-localization-ignore="true">{p.asset}</small>)}
        {rig.bindings.length>1 && <small>{t('motion.shared')}</small>}
        <button type="button" disabled={locked} onClick={()=>edit(old=>Object.fromEntries(
          Object.entries(old).filter(([,d])=>d.rig.id!==id)),t('motion.discard'),'revert'+id)}>{t('motion.discard')}</button>
      </div>;
    })}
  </DraftReview> : null;
  if (!active) return review;
  if (!clip || !rig || staged === null || savedCompanion === null) return <>{review}<small role="status">{t(!clip ? 'motion.choose' : staged === null || savedCompanion === null ? 'motion.error' : failure ? 'motion.error' : 'modelViewer.loading')}</small></>;
  const current = prepared.find(p => p.asset === rig.id);
  const extra = prepared.find(p => p.asset === companion?.id);
  const primary: Sheet = drafts[rig.id]?.sheet ?? staged ?? empty;
  const sheet: Sheet = companion ? { ...primary, signals: drafts[companion.id]?.sheet.signals ?? savedCompanion?.signals } : primary;
  const update = (value: Sheet, group?: string) => {
    if (locked) return;
    setFailure('');
    const next = { ...drafts };
    if (!companion || sheet.shots !== value.shots || sheet.effects !== value.effects || sheet.strips !== value.strips || sheet.controls !== value.controls || sheet.layers !== value.layers || sheet.markers !== value.markers || sheet.original !== value.original || sheet.timing !== value.timing || sheet.fresh !== value.fresh || sheet.root !== value.root)
      next[rig.id] = { rig, sheet: companion ? { ...value, signals: undefined } : value };
    if (companion && (sheet.signals !== value.signals || sheet.timing?.rate !== value.timing?.rate))
      next[companion.id] = { rig, sheet: { ...empty, signals: value.signals ?? [],
        timing: value.timing?.rate !== rig.clip.rate ? value.timing : undefined } };
    edit(next, t('modelViewer.animation') + ' · ' + clip,
      JSON.stringify([rig.id, group ?? crypto.randomUUID()]));
  };
  const without = (...ids: (string | undefined)[]) => Object.fromEntries(Object.entries(drafts).filter(([name]) => !ids.includes(name)));
  const { frames, rate, loop } = rig.clip;
  const change = current?.change ?? (current && !current.error && staged ? {
    asset: rig.id, sourceHash: rig.sourceHash, changes: [], motion: JSON.stringify({ frames, rate, loop, channels: [] })
  } : undefined);
  const signalChange = extra?.change ?? (extra && !extra.error && savedCompanion && companion ? {
    asset: companion.id, sourceHash: companion.sourceHash, changes: [], motion: JSON.stringify({ frames, rate, loop, channels: [] })
  } : undefined);
  const linkedTiming = !!companion && (sheet.timing?.rate ?? rate) !== (staged?.timing?.rate ?? rate);
  const stage = async (asset?: AssetChange) => {
    if (locked || !asset) return;
    setFailure(''); setBusy(true); history?.lock(true);
    try {
      const batch = (linkedTiming && signalChange ? [asset, signalChange] : [asset]).map(item => {
        const prior = (props.assets ?? saved).find(c => c.asset === item.asset);
        if (prior?.restore || prior && prior.sourceHash !== item.sourceHash) throw Error('source');
        return prior?.structure ? {...item,structure:prior.structure} : item;
      });
      if (await onStage(model, batch.length === 1 ? batch[0] : batch)) {
        replace(without(...batch.map(item => item.asset))); history?.clear();
      }
      else setFailure('KM-MODEL-MOTION-STAGE-FAILED');
    } catch (cause) { if (!cancelled(cause)) setFailure('KM-MODEL-MOTION-STAGE-FAILED'); }
    finally { setBusy(false); history?.lock(false); }
  };
  async function copyAction(target: Rig) {
    if (locked || !sourceClip) return;
    setBusy(true);
    history?.lock(true);
    let copied: Sheet;
    try {
      const source = await loadRig(paths, model, sourceClip);
      const authored = drafts[source.id]?.sheet ?? readSheet(saved.find(c => c.asset === source.id)) ?? empty;
      copied = assignMotion(source, authored, target, sheet);
    } catch (cause) {
      if (!cancelled(cause)) setFailure('KM-MODEL-MOTION-COPY-FAILED');
      return;
    } finally {
      history?.lock(false);
      setBusy(false);
    }
    // Recording the edit requires an unlocked history.
    update(copied);
  }
  const project: Project = { version: 1, rig, game: paths.selectedGame ?? "", model, sheet };
  return <div className="motion-editor">
    {actions && createPortal(<>
      <button type="button" disabled={locked || !change || !!trial || (linkedTiming && (!signalChange || !!extra?.error))} onClick={() => void stage(change)}>{t('motion.stage')}</button>
      <button type="button" disabled={locked || (!current && !extra)} onClick={() => edit(without(rig.id, companion?.id), t('motion.discard'))}>{t('motion.discard')}</button>
    </>, actions)}
    <div className="motion-controls"><strong data-localization-ignore="true">{rig.clip.id}</strong>
      <small>{rig.clip.rate} Hz · {rig.clip.frames} {t('motion.samples')}</small></div>
    <details><summary>{t('motion.links')} · {rig.bindings.length}</summary>
      <small data-localization-ignore="true">{paths.selectedGame} · {model}<br />{rig.id}<br />{rig.material}</small>
      {rig.bindings.map(name => <button type="button" key={name} onClick={() => props.onAnimation(name)}>{name}</button>)}
      <small>{t('motion.timing')}</small>
    </details>
    {rig.bindings.length > 1 && <small role="status">{t('motion.shared')}</small>}
    {companion && extra && !linkedTiming && <button type="button" disabled={locked || !signalChange} onClick={() => void stage(signalChange)}>{t('motion.stageTracks')}</button>}
    {prepared.some(p => p.asset !== rig.id && p.asset !== companion?.id) && <div className="motion-controls">{prepared.map(p =>
      <button type="button" key={p.asset} onClick={() => props.onAnimation(drafts[p.asset].rig.clip.id)}>{drafts[p.asset].rig.clip.id}</button>)}</div>}
    {(failure || current?.error || extra?.error) && <PublishedInlineEditorError domain="workflow.modelViewer" message={t(current?.error || extra?.error ? 'motion.limit' : 'motion.error')} />}
    <fieldset disabled={locked}>
      {review}
      <MotionStudio {...props} controls={controls} rig={rig} sheet={sheet} update={update} disabled={locked} />
      <MotionGround {...props} rig={rig} sheet={sheet} update={update} />
      <MotionWorkshop key={'workshop'+rig.id} studio={controls} {...props} project={project} update={update} library={library} change={current ? change : saved.find(c => c.asset === rig.id)} />
      <MotionCompose key={'compose'+rig.id} rig={rig} sheet={sheet} update={update} clip={segment} copy={setSegment}
        frame={Math.min(frames-1, Math.round(viewer.position*rate))} bone={props.options.bone ?? -1} />
      <MotionControls key={rig.id} {...props} disabled={locked} rig={rig} sheet={sheet} update={update} preview={setTrial}
        showOriginal={showOriginal} setShowOriginal={setShowOriginal} />
      <details><summary>{t('mesh.assignMotion')}</summary>
        <small>{t('mesh.assignHelp')}</small>
        <div className="motion-controls"><SearchableOptionInput id="motion-source" value={sourceClip}
          ariaLabel={t('mesh.assignMotion')} disabled={locked} onChange={setSourceClip} isFiniteCatalog localizeOptions={false}
          options={(viewer.info?.clips ?? []).filter(id => !rig.bindings.includes(id) && id !== clip)
            .map(id => ({ value: id, label: id }))} />
        <button type="button" disabled={!sourceClip || sourceClip === clip || rig.bindings.includes(sourceClip)}
          onClick={() => void copyAction(rig)}>{t('mesh.assignMotion')}</button></div>
      </details>
      <MotionFiles key={'files' + rig.id} project={project} paths={paths} library={library} setLibrary={setLibrary}
        update={update} invalid={!!current?.error} invalidSignals={!!extra?.error}
        signalChange={extra ? extra.change : saved.find(c => c.asset === companion?.id)} change={current ? current.change : saved.find(c => c.asset === rig.id)} />
    </fieldset>
  </div>;
}
