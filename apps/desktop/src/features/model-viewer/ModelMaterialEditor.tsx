/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { useRef } from 'react';
import { DraftReview } from './ModelDesk';
import { Presets } from './ModelProjects';
import { ModelToolButton } from './ModelToolButton';
import { Copy, ListFilter, Pin, PinOff } from 'lucide-react';
import { EditorFieldGroup } from '../../components/EditorRecordDetails';
import { useEffect, useMemo, useState } from 'react';
import { createPortal } from 'react-dom';
import type { EditSession, ProjectPaths } from '../../bridge/contracts';
import { LoadingProgress } from '../../components/LoadingProgress';
import { useLocalization } from '../../localization';
import { cancelled, useModelFailure } from './useModelFailure';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { ViewerColorPicker } from './ViewerColorPicker';
import { useModelDraft, useModelHistory } from './ModelEditHistory';
import { loadModelProperties, stagedAssetChanges, type AssetChange, type MaterialField, type ModelProperties } from './modelTextureBridge';

type Draft = { values: string[]; text: string | null };
const originalValue = (field: MaterialField): Draft => ({ values: field.values.map(String), text: field.text });
const changedFromOriginal = (value: Draft, field: MaterialField) => JSON.stringify(value) !== JSON.stringify(originalValue(field));
type Props = {
  paths: ProjectPaths; model: string; session: EditSession | null; disabled: boolean;
  onDirtyChange: (dirty: boolean) => void; onPreview: (changes: AssetChange[]) => void;
  onStage: (model: string, change: AssetChange | null, restore?: boolean) => Promise<boolean>;
  request?: {id:string};
  selectedMaterial?: string;
  selectionRevision?: number;
  onSelectMaterial: (material: string) => void;
  actionsTarget?: HTMLElement | null;
  actionsVisible?: boolean;
};
// The picker uses sRGB bytes. Material vectors and the GPU use linear light.
function displayChannel(value: number) {
  const v = Math.max(0, Math.min(1, value || 0));
  return Math.round(255 * (v <= .0031308 ? 12.92 * v : 1.055 * v ** (1 / 2.4) - .055));
}

function linearChannel(v: number) {
  return v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4;
}

export function ModelMaterialEditor({ request, paths, model, session, disabled, onDirtyChange, onPreview, onStage, selectedMaterial, selectionRevision, onSelectMaterial, actionsTarget, actionsVisible = true }: Props) {
  const { t } = useLocalization();
  const [properties, setProperties] = useState<ModelProperties | null>(null);
  const [pinned, setPinned] = useState(new Set<string>());
  const [selection, setSelection] = useState(''); const [search, setSearch] = useState('');
  const [changedOnly, setChangedOnly] = useState(false);
  const [drafts, editDrafts, setDrafts] = useModelDraft<Record<string, Draft>>({}, 'material');
  const history = useModelHistory();
  const [busy, setBusy] = useState(false); const [error, setError] = useState<string | null>(null);
  const locked = busy || disabled || history?.locked === true;
  const pathKey = JSON.stringify(paths);
  useEffect(() => {
    let live = true;
    void loadModelProperties(JSON.parse(pathKey) as ProjectPaths, model).then(value => {
      if (live) { setProperties(value); setSelection(value.materials.flatMap(a => a.fields.map(f => `${a.id}|${f.material}`))[0] ?? ''); }
    }).catch(cause => { if (live && !cancelled(cause)) setError('KM-MODEL-MATERIAL-LOAD-FAILED'); });
    return () => { live = false; };
  }, [pathKey, model]);
  useEffect(() => {
    const match = properties?.materials.find(a => a.fields.some(f => f.material === selectedMaterial));
    if (match) { setSelection(`${match.id}|${selectedMaterial}`); setSearch(''); }
  }, [selectedMaterial, selectionRevision, properties]);
  useEffect(()=>{if(request){ setSelection(request.id); setSearch(''); }},[request]);
  const staged = useMemo(() => stagedAssetChanges(session, model), [session, model]);
  const asset = properties?.materials.find(a => selection.startsWith(a.id + '|'));
  const material = asset ? selection.slice(asset.id.length + 1) : '';
  const key = (id: string, field: MaterialField) => `${id}|${field.key}`;
  const baseline = (id: string, field: MaterialField): Draft => {
    const saved = staged.find(a => a.asset === id)?.changes.find(c => c.key === field.key);
    return { values: (saved?.values ?? field.values).map(String), text: saved?.text ?? field.text };
  };
  const current = (id: string, field: MaterialField) => drafts[key(id, field)] ?? baseline(id, field);
  const valid = (field: MaterialField, value: Draft) => value.values.every(v => v.trim() !== '' && Number.isFinite(Number(v)) && Math.abs(Number(v)) <= 1_000_000 && (field.kind !== 'int' || Number.isInteger(Number(v))));
  const invalidValue = properties?.materials.some(a => a.fields.some(f => drafts[key(a.id, f)] && !valid(f, current(a.id, f)))) ?? false;
  const dirty = Object.keys(drafts).length > 0;
  useEffect(() => { onDirtyChange(dirty); }, [dirty, onDirtyChange]);
  useEffect(() => () => onDirtyChange(false), [onDirtyChange]);
  const changes = properties?.materials.flatMap(a => {
    const edits = a.fields.flatMap(field => {
      const value = current(a.id, field);
      if (!field.editable || !valid(field, value)) return [];
      if (!changedFromOriginal(value, field)) return [];
      return [{ key: field.key, values: ['texture', 'textureIndex', 'text'].includes(field.kind) ? [] : value.values.map(Number),
        text: ['texture', 'textureIndex', 'text'].includes(field.kind) ? value.text : null }];
    });
    return edits.length ? [{ asset: a.id, sourceHash: a.sourceHash, changes: edits }] : [];
  }) ?? [];
  const tooMany = changes.some(c => c.changes.length > 512);
  const invalid = invalidValue || tooMany;
  const previewKey = JSON.stringify([...staged.filter(a => a.restore), ...changes.filter(c => !staged.some(a => a.asset === c.asset && a.restore))]);
  useEffect(() => { if (!tooMany) onPreview(JSON.parse(previewKey) as AssetChange[]); }, [previewKey, tooMany, onPreview]);
  useModelFailure(error, t('modelEditor.error'));
  useModelFailure(invalid ? 'KM-MODEL-MATERIAL-VALIDATION-FAILED' : null,
    t(tooMany ? 'modelWorkspace.materialLimit' : 'modelEditor.invalid'));
  const [targets, setTargets] = useState<string[]>([]);
  const [copied, setCopied] = useState<{ field: MaterialField; value: Draft }[]>([]);
  useEffect(() => setTargets([]), [selection]);
  const siblings = [...new Set(asset?.fields.filter(f => f.editable && f.values.length && f.material !== material).map(f => f.material))];
  const numeric = (f: MaterialField) => f.editable && f.values.length > 0 && !['texture', 'textureIndex', 'text'].includes(f.kind);
  const compatible = (field: MaterialField, source: MaterialField, value: Draft) =>
    numeric(field) && field.kind === source.kind && field.name === source.name && field.group === source.group
    && field.values.length === value.values.length && (!field.options.length || field.options.includes(value.values[0]));
  const batch = (updates: { field: MaterialField; value: Draft }[], label: string, group: string) => {
    if (!asset) return;
    editDrafts(previous => {
      const result = { ...previous };
      for (const { field, value } of updates) {
        const id = key(asset.id, field);
        if (JSON.stringify(value) === JSON.stringify(baseline(asset.id, field))) delete result[id]; else result[id] = value;
      }
      return result;
    }, label, selection + group + JSON.stringify(targets));
  };
  const others = asset?.fields.filter(f => targets.includes(f.material)) ?? [];
  const edit = (field: MaterialField, value: Draft, channel?: number | 'reset' | 'rgb') => {
    if (!asset) return;
    const updates = [{ field, value }];
    for (const target of others) {
      if (!compatible(target, field, value)) continue;
      const previous = current(asset.id, target);
      const values = previous.values.map((v, i) => channel === undefined || channel === i || (channel === 'rgb' && i < 3) ? value.values[i] : v);
      updates.push({ field: target, value: channel === 'reset' ? originalValue(target) : { values, text: null } });
    }
    batch(updates, field.name, field.key + channel);
  };
  const matches = (items:typeof copied) => (asset?.fields ?? []).flatMap(field => {
    if (field.material !== material && !targets.includes(field.material)) return [];
    const source = items.find(item => compatible(field, item.field, item.value));
    return source ? [{ field, value: source.value }] : [];
  });
  const paste=matches(copied);
  const save = async () => {
    if (!asset || invalid) return; setBusy(true); setError(null); history?.lock(true);
    try {
      if (await onStage(model, changes.find(c => c.asset === asset.id) ?? { asset: asset.id, sourceHash: asset.sourceHash, changes: [] })) {
        setDrafts(Object.fromEntries(Object.entries(drafts).filter(([id]) => !id.startsWith(asset.id + '|')))); history?.clear();
      }
      else setError('KM-MODEL-MATERIAL-STAGE-FAILED');
    } catch (cause) { if (!cancelled(cause)) setError('KM-MODEL-MATERIAL-STAGE-FAILED'); } finally { setBusy(false); history?.lock(false); }
  };
  const query = search.trim().toLowerCase();
  const fields = asset?.fields.filter(field => field.material === material && (!changedOnly || changedFromOriginal(current(asset.id, field), field))
    && `${field.name} ${field.group}`.toLowerCase().includes(query)) ?? [];
  const pinKey = (field: MaterialField) => JSON.stringify([selection, field.key, field.kind, field.values.length]);
  const groups = new Map<string, MaterialField[]>([['pinned', []]]);
  for (const field of fields) {
    const group = pinned.has(pinKey(field)) ? 'pinned' : field.group;
    if (!groups.has(group)) groups.set(group, []);
    groups.get(group)!.push(field);
  }
  const selectMaterial = (value: string) => {
    setSelection(value); setSearch('');
    const selectedAsset = properties?.materials.find(a => value.startsWith(a.id + '|'));
    if (selectedAsset) onSelectMaterial(value.slice(selectedAsset.id.length + 1));
  };
  const actions = <div className="model-viewer__toolbar">
    <button type="button" className="primary-button" disabled={locked || invalid || !asset || !Object.keys(drafts).some(k => k.startsWith(asset.id + '|'))} onClick={() => void save()}>{t('modelEditor.stageMaterial')}</button>
    <button type="button" disabled={locked || !dirty} onClick={() => editDrafts({}, t('modelViewer.texture.discard'), 'discard-materials')}>{t('modelViewer.texture.discard')}</button>
  </div>;
  return <section className="model-materials" aria-labelledby="model-materials-title" aria-busy={busy || !properties}>
    {dirty && <DraftReview label={t('modelWorkspace.materials')}>
      {properties?.materials.flatMap(a=>a.fields.flatMap(field=>{
        const id=key(a.id,field), draft=drafts[id];
        if(!draft) return [];
        const before=baseline(a.id,field);
        return <div className="desk-change" key={id}>
          <strong data-localization-ignore="true">{field.material} · {field.name}</strong>
          <small data-localization-ignore="true">{before.text??before.values.join(', ')} → {draft.text??draft.values.join(', ')}</small>
          <button type="button" disabled={locked} onClick={()=>editDrafts(old=>{
            const next={...old};delete next[id];return next;
          },t('modelWorkspace.resetProperty'),'revert'+id)}>{t('desk.revert')}</button>
        </div>;
      }))}
    </DraftReview>}
    <h3 className="model-sr" id="model-materials-title">{t('modelEditor.materials')}</h3>
    <details className="model-workspace__help"><summary>{t('modelWorkspace.help')}</summary><p>{t('modelEditor.materialHelp')}</p><p>{t('modelEditor.studioPreview')}</p><p>{t('modelEditor.colorHelp')}</p></details>
    {error ? <PublishedInlineEditorError domain="workflow.modelViewer" message={t('modelEditor.error')} /> : null}
    {!properties && !error ? <LoadingProgress className="is-compact" operationKey={model} label={t('modelViewer.loading')} /> : null}
    {busy ? <LoadingProgress className="is-compact" label={t('modelEditor.stageMaterial')} /> : null}
    {properties ? <>
      <label htmlFor="model-material-select">{t('modelEditor.material')}</label>
      <SearchableOptionInput id="model-material-select" ariaLabel={t('modelEditor.material')} value={selection} disabled={locked}
        isFiniteCatalog localizeOptions={false} onChange={selectMaterial} onReselect={selectMaterial}
        options={properties.materials.flatMap(a => [...new Set(a.fields.map(f => f.material))].map(name => ({ value: `${a.id}|${name}`, label: `${name} (${a.id.split('/').at(-1)})` })))} />
      {asset && <Presets kind="materials" label={t('mesh.presets')}
        disabled={locked||invalid||staged.some(a=>a.asset===asset.id&&a.restore)}
        canSave={fields.some(numeric)} read={()=>fields.filter(numeric).map(field=>({field,value:current(asset.id,field)}))}
        apply={items=>{
          const updates=matches(items);
          if(!updates.length)throw Error();
          batch(updates,t('modelWorkspace.paste'),'preset');
        }}/>}
      {asset && <details className="model-batch">
        <summary>{t('modelWorkspace.batch')} · {targets.length + 1}</summary>
        <small>{t('modelWorkspace.batchHelp')}</small>
        <div className="model-compact-row">
          <button type="button" disabled={locked || !siblings.length} onClick={() => setTargets(targets.length ? [] : siblings)}>{t(targets.length ? 'modelWorkspace.clearTargets' : 'modelWorkspace.allTargets')}</button>
          <button type="button" disabled={invalid || locked || !fields.some(numeric)} onClick={() => setCopied(fields.filter(numeric).map(field => ({ field, value: current(asset.id, field) })))}>{t('modelWorkspace.copyFields')}</button>
          <button type="button" disabled={!paste.length || locked || staged.some(a => a.asset === asset.id && a.restore)}
            onClick={() => batch(paste, t('modelWorkspace.paste'), 'paste')}>{t('modelWorkspace.paste')} ({paste.length})</button>
        </div>
        <div className="model-choices">{siblings.map(name => <label key={name} data-localization-ignore="true"><input type="checkbox" checked={targets.includes(name)} disabled={locked}
          onChange={e => setTargets(e.target.checked ? [...targets, name] : targets.filter(item => item !== name))} />{name}</label>)}</div>
      </details>}
      <div className="model-materials__filters">
        <input id="model-property-search" type="search" placeholder={t('modelEditor.search')} aria-label={t('modelEditor.search')}
          value={search} onChange={event => setSearch(event.target.value)} />
        <button type="button" aria-pressed={changedOnly} onClick={() => setChangedOnly(!changedOnly)}>
          <ListFilter size={15} aria-hidden="true" />{t('modelWorkspace.changedOnly')}
        </button>
      </div>
      {!fields.length && (query || changedOnly) ? <p role="status">{t('modelWorkspace.noMatches')}</p> : null}
      <fieldset disabled={locked}>
        {[...groups].filter(([, items]) => items.length).map(([group, items]) =>
          <details key={group} open={group === 'pinned' || group === 'colors' || !!query || changedOnly}>
          <summary>{group === 'pinned' ? t('modelWorkspace.pinned') : t(`modelEditor.group.${group}`)} ({items.length})</summary>
          {items.map(field => {
            const isPinned = group === 'pinned';
            const value = current(asset!.id, field);
            const selectedRestore = staged.some(a => a.asset === asset?.id && a.restore);
            const mixed = others.some(f => compatible(f, field, value) && JSON.stringify(current(asset!.id, f)) !== JSON.stringify(value));
            const changed = changedFromOriginal(value, field);
            return <EditorFieldGroup key={field.key} className={`model-materials__field${changed ? ' model-materials__field--changed' : ''}`}
              label={<span data-localization-ignore="true">{field.name}</span>}
              headingValue={<div className="model-compact-row">{mixed && <small>{t('modelWorkspace.mixed')}</small>}
                <ModelToolButton icon={isPinned ? PinOff : Pin} aria-pressed={isPinned}
                label={t(isPinned ? 'modelWorkspace.unpinProperty' : 'modelWorkspace.pinProperty', { name: field.name })}
                onClick={() => setPinned(previous => {
                  const next = new Set(previous);
                  if (isPinned) next.delete(pinKey(field)); else next.add(pinKey(field));
                  return next;
                })} />
                {numeric(field) && <ModelToolButton icon={Copy} label={t('modelWorkspace.copyField', { name: field.name })} disabled={locked || invalid} onClick={() => setCopied([{ field, value }])} />}
              </div>}>
              <fieldset disabled={!field.editable || selectedRestore} className="model-materials__body">
                {field.options.length ? <SearchableOptionInput id={`model-property-${field.key}`} ariaLabel={field.name}
                  disabled={!field.editable || selectedRestore || locked} isFiniteCatalog localizeOptions={false}
                  value={field.kind === 'int' ? value.values[0] : value.text ?? ''}
                  onChange={text => edit(field, field.kind === 'int' ? { values: [text], text: null } : { values: [], text })}
                  options={field.options.map(option => ({ value: option, label: option }))} />
                  : field.kind === 'text' ? <span data-localization-ignore="true">{field.text}</span> : <>
                  {field.kind === 'vector' && field.name.toLowerCase().includes('color') ? <ViewerColorPicker id={`material-color-${field.key}`} label={field.name}
                    color={'#' + value.values.slice(0, 3).map(v => displayChannel(Number(v)).toString(16).padStart(2, '0')).join('')}
                    onChange={color => edit(field, { values: [...[1, 3, 5].map(i => String(linearChannel(parseInt(color.slice(i, i + 2), 16) / 255))), ...value.values.slice(3)], text: null }, 'rgb')} /> : null}
                  <div className="model-materials__vector">{value.values.map((v, index) => <label key={index} data-localization-ignore="true">
                    {field.editable && <ValueDrag value={v} integer={field.kind==='int'} disabled={locked || selectedRestore}
                      onChange={next=>edit(field,{values:value.values.map((old,at)=>at===index?next:old),text:null},index)}/>}
                    {value.values.length > 1 ? (field.name.toLowerCase().includes('color') ? 'RGBA' : 'XYZW')[index] : null}
                    <input type="number" step={field.kind === 'int' ? '1' : 'any'} aria-label={`${field.name} ${index + 1}`} value={v} onChange={event => edit(field,
                      { values: value.values.map((old, at) => at === index ? event.target.value : old), text: null }, index)} />
                  </label>)}</div>
                </>}
                {field.editable ? <div className="model-materials__reset"><small>{t('modelWorkspace.originalValue')} <span data-localization-ignore="true">{field.text ?? field.values.join(', ')}</span></small>
                  <button type="button" disabled={!changed && !mixed} onClick={() => edit(field, originalValue(field), 'reset')}>{t('modelWorkspace.resetProperty')}</button></div> : null}
                {!field.editable ? <small>{t('modelEditor.readOnly')}</small> : !field.previewed ? <small>{t('modelEditor.gameOnly')}</small> : null}
              </fieldset>
            </EditorFieldGroup>;
          })}
        </details>)}
      </fieldset>
      {invalid ? <PublishedInlineEditorError domain="workflow.modelViewer" message={t(tooMany ? 'modelWorkspace.materialLimit' : 'modelEditor.invalid')} /> : null}
      {actionsVisible ? actionsTarget ? createPortal(actions, actionsTarget) : actionsTarget === undefined ? actions : null : null}
      <details><summary>{t('modelEditor.assets', { count: properties.assets.length })}</summary>
        <ul className="model-materials__assets">{properties.assets.map(a => <li key={a.id} data-localization-ignore="true" title={a.id}>{a.id.split('/').at(-1)} ({a.size.toLocaleString()} B)</li>)}</ul>
      </details>
    </> : null}
  </section>;
}

function ValueDrag({value,integer,disabled,onChange}:{value:string;integer:boolean;disabled:boolean;onChange:(value:string)=>void}) {
  const {t}=useLocalization();
  const drag=useRef<{x:number;value:number}|undefined>(undefined);
  const label=t('desk.drag');
  return <button type="button" className="desk-drag" title={label} aria-label={label}
    disabled={disabled||!value.trim()||!Number.isFinite(+value)}
    onPointerDown={e=>{
      if(e.button!==0 || !e.isPrimary)return;
      e.currentTarget.setPointerCapture(e.pointerId);
      drag.current={x:e.clientX,value:+value};
    }}
    onPointerMove={e=>{
      if(!drag.current || !e.currentTarget.hasPointerCapture(e.pointerId))return;
      const delta=(e.clientX-drag.current.x)*(integer?.2:e.shiftKey?.001:.01);
      onChange(String(Number((drag.current.value+delta).toFixed(integer?0:5))));
    }}
    onLostPointerCapture={()=>{drag.current=undefined;}}
    onKeyDown={e=>{
      if(e.key!=='ArrowLeft'&&e.key!=='ArrowRight')return;
      e.preventDefault(); onChange(String(Number((+value+(e.key==='ArrowLeft'?-1:1)*(integer?1:e.shiftKey?.001:.01)).toFixed(5))));
    }}>↔</button>;
}
