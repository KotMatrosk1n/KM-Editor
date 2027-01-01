/* SPDX-License-Identifier: GPL-3.0-only */
import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useEffect, useMemo, useRef, useState, type ComponentProps } from 'react';
import { Copy, Download, Gift, Plus, RefreshCw, Save, Trash2, Upload, X } from 'lucide-react';
import { canStartAfter, getPendingZaGifts, missionLimits, type ZaGift, type ZaGiftChange, type ZaGiftLibrary, type ZaGiftWorkflow } from '../../bridge/zaGiftContracts';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { ContextHelp } from '../../components/ContextHelp';
import { EditorRecordTable } from '../../components/EditorRecordTable';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { EditorRecordHeading, EditorWorkspaceHeader, EditorWorkspaceSection, RecordEditorWorkspace } from '../../components/SectionedEditorWorkspace';
import { WorkflowPanelOutputSections } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';
import type { CustomGiftSection } from './CustomGiftSection';
import {
  appendGift, decodeCard, deliveryInvalid, encodeCard, eventIds, exportLibrary, freeClaims, hasSpewpaSet, importLibrary, invalidReward,
  newCard, readName, removeGift, repairGiftNames, retiredClaims, rewardKinds, type RewardKind
} from './zaCards';
import { rewardSummary, ZaGiftReward } from './ZaGiftReward';
import './ZaMysteryGiftSection.css';

type Props = Omit<ComponentProps<typeof CustomGiftSection>, 'mode' | 'onCheckIntegrity' | 'onStage' | 'renderPokemonFields'> & {
  data: ZaGiftWorkflow; onStage: (change: ZaGiftChange) => Promise<boolean>;
};

function download(name: string, body: BlobPart) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(new Blob([body]));
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 1000);
}

export function ZaMysteryGiftSection({ data, workflow, session, isEditing, isEditStarting, isStaging, isLoading,
  onStartEditSession, onCancelEditSession, onStage, onDirtyStateChange, onRefresh, panelOutput }: Props) {
  const { t, translateLiteral: tr } = useLocalization();
  const pending = useMemo(() => getPendingZaGifts(session), [session]);
  const [draft, setDraft] = useState<ZaGiftLibrary | null>(null);
  const [selection, setSelection] = useState('');
  const [query, setQuery] = useState('');
  const [requested, setRequested] = useState<number>();
  const [kind, setKind] = useState<RewardKind>(2);
  const [error, setError] = useState('');
  const [reading, setReading] = useState(false);
  const file = useRef<HTMLInputElement>(null);
  const baseline = pending ?? data.library;
  const library = draft ?? baseline;
  const repaired = useMemo(() => {
    const fixed = repairGiftNames(library);
    if (fixed === library || library === data.library) return fixed;
    // Leaving delivery untouched must keep a story-only edit usable in RomFS-only projects.
    const deliveryData = (value: ZaGiftLibrary) => JSON.stringify(value, (key, item) =>
      key === 'access' || key === 'startAfterMission' ? undefined : item);
    return deliveryData(library) === deliveryData(data.library) ? library : fixed;
  }, [library, data.library]);
  const available = useMemo(() => freeClaims(library), [library.reservations]);
  const idOptions = useMemo(() => available.map(value => ({ value, label: String(value) })), [available]);
  const nextId = requested && available.includes(requested) ? requested : available[0];
  const dirty = useMemo(() => !!draft && JSON.stringify(draft) !== JSON.stringify(baseline), [draft, baseline]);
  const selected = library.gifts.find(g => g.key === selection) ?? library.gifts[0];
  const variant = selected.variants[selected.selected];
  const card = decodeCard(variant.card);
  const reward = card.getUint8(17);
  const event = eventIds.indexOf(selected.claim);
  const imported = selected.key.startsWith('import-');
  const rollVariants = useMemo(() => imported && hasSpewpaSet(selected), [imported, selected]);
  const editable = isEditing && !reading && !isLoading && !isStaging && !!workflow?.canEdit;
  const delivery = editable && !data.receiverIssue;
  const updateDelivery = delivery && !pending && data.receiverUpdateAvailable;
  const needsRepair = delivery && repaired !== library;
  const invalid = library.gifts.find(g => deliveryInvalid(g, library.gifts));
  const badReward = useMemo(() => library.gifts.find(invalidReward), [library]);
  const eventIssue = data.eventIssues[event];
  const title = t('customGifts.mysteryTitle');
  const kinds = ['', tr('Pokemon'), tr('Items'), t('zaGifts.mission'), tr('Clothing'), tr('Money'), t('zaGifts.distortion')];
  const modes = [tr('Original'), t('zaGifts.open'), t('zaGifts.block')];
  const { choices } = data;
  const [missionKind, missionNumber] = selected.afterMission?.split(':') ?? ['', ''];
  const requirements = {
    main: t('zaGifts.afterMain'), hyperspace: t('zaGifts.afterHyperspace'),
    side: t('zaGifts.afterSide'), extra: t('zaGifts.afterExtra')
  };
  const missionLabel = missionKind ? requirements[missionKind as keyof typeof missionLimits] : '';
  const events = eventIds.map(id => library.gifts.find(g => g.claim === id)!);
  const effect = event >= 0 ? selected.claim : selected.unlockEvent ?? 0;
  const access = library.access[eventIds.indexOf(effect)];
  const summary = rewardSummary(card, choices);
  const rows = library.gifts.filter(g => [g.name, g.claim, g.code].join(' ').toLowerCase().includes(query.trim().toLowerCase()));
  const issue = error || (invalid ? t('zaGifts.invalid', { name: invalid.name || String(invalid.claim) }) :
    badReward ? t('zaGifts.rewardError', { name: badReward.name }) : '');
  const titleOptions = reward === 1 ? [1, 49] : reward === 2 ? [3, 50, 2, 56] : [card.getUint8(21)];
  const displayTitle = (id: number) => (choices.titles[id] || '#' + id)
    .replace(/\[VAR 0100[^\]]*\]/g, readName(card, 0x15c) || '…')
    .replace(/\[VAR 0101[^\]]*\]/g, choices.species[card.getUint16(0x270, true)] ?? '')
    .replace(/\[VAR 0109[^\]]*\]/g, choices.items[card.getUint16(reward === 1 ? 0x25e : 0x18, true)] ?? '')
    .replace(/\[VAR 012F[^\]]*\]/g, selected.name).replace(/\[VAR 1000\]/g, '').replace(/\[VAR [^\]]*\]/g, '…');

  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.customGifts', field: 'library', message: issue || null });

  function edit(next: ZaGiftLibrary, key?: string) {
    setDraft(next);
    setError('');
    if (key) { setSelection(key); setQuery(''); }
  }
  function change(patch: Partial<ZaGift>) {
    edit({ ...library, gifts: library.gifts.map(g => g === selected ? { ...g, ...patch } : g) });
  }
  function missionSelector(field: 'afterMission' | 'startAfterMission') {
    const start = field === 'startAfterMission';
    const value = selected[field];
    const [kind, number] = value?.split(':') ?? ['', ''];
    const disabled = start ? !editable || !!eventIssue : !delivery;
    const missions = Object.entries(choices.missions)
      .filter(([key]) => !start || canStartAfter(selected.claim, key, library.gifts));
    return <>
      <div className="za-gift-grid">
        <CatalogOptionInput site={start ? 'za-gift-start-requirement' : 'za-gift-requirement'} showLabel
          label={t(start ? 'zaGifts.startRequirement' : 'zaGifts.requirement')}
          value={kind} disabled={disabled} emptyOptionLabel={t(start ? 'zaGifts.originalStory' : 'zaGifts.anytime')}
          options={Object.entries(requirements).map(([value, label]) => ({ value, label }))}
          onChange={choice => change({ [field]: missions.find(([key]) => key.startsWith(choice + ':'))?.[0] })} />
        {value && <CatalogOptionInput site={start ? 'za-gift-start-mission' : 'za-gift-mission'}
          label={t('zaGifts.completed')} showLabel value={value} disabled={disabled}
          options={missions.filter(([key]) => key.startsWith(kind + ':'))
            .map(([key, title]) => ({ value: key, label: key.split(':')[1] + ' · ' + title }))}
          onChange={choice => change({ [field]: choice })} />}
      </div>
      {value && <strong>{requirements[kind as keyof typeof missionLimits]} {number} · {choices.missions[value]}</strong>}
    </>;
  }
  function changeCard(value: string, randomForm = !!variant.randomForm) {
    change({ variants: selected.variants.map(v => v === variant
      ? { ...v, card: value, randomForm: randomForm ? true : undefined } : v) });
  }
  function add(copy: boolean) {
    try {
      const input = copy ? variant.card : newCard(kind, Number(Object.keys(choices.species)[0]), Number(Object.keys(choices.fashion)[0]));
      const name = copy ? selected.name + ' 2' : kinds[kind] + ' ' + (library.gifts.length - 2);
      const result = appendGift(library, name, input, false, nextId);
      if (copy) {
        const duplicate = result.library.gifts.find(g => g.key === result.selection)!;
        if (variant.randomForm) duplicate.variants[0].randomForm = true;
        duplicate.afterMission = selected.afterMission;
        duplicate.unlockEvent = selected.unlockEvent;
      }
      setRequested(undefined);
      edit(result.library, result.selection);
    } catch { setError(t('zaGifts.limit')); }
  }
  async function read(files: File[]) {
    if (!files.length) return;
    setReading(true);
    try {
      if (files.length === 1 && files[0].name.toLowerCase().endsWith('.json') && files[0].size <= 1000000) {
        const next = importLibrary(await files[0].text(), data.library);
        edit(next, next.gifts[0].key);
      } else {
        let result = { library, selection };
        if (files.length > 384) throw Error();
        for (const input of files) {
          if (input.size !== 712) throw Error();
          const b64 = btoa(String.fromCharCode(...new Uint8Array(await input.arrayBuffer())));
          const preferred = nextId && !Object.values(result.library.reservations).includes(nextId) ? nextId : undefined;
          result = appendGift(result.library, input.name.replace(/\.wa9$/i, ''), b64, true, preferred);
        }
        edit(result.library, result.selection);
      }
    } catch { setError(t('zaGifts.importError')); }
    finally { setReading(false); }
  }
  async function stage() {
    if (await onStage({ revision: data.revision, library: delivery ? repaired : library })) { setDraft(null); setError(''); }
  }

  return <FocusedEditorWorkspace>
    <section className="panel wide-panel" aria-labelledby="za-gifts-heading">
      <div className="panel-heading"><Gift size={20} aria-hidden /><h2 id="za-gifts-heading">{title}</h2>
        <ContextHelp label={title}><p>{t('zaGifts.help')}</p><p>{t('zaGifts.claims')}</p><p>{t('zaGifts.files')}</p></ContextHelp>
        <button type="button" className="secondary-button compact-button" disabled={isLoading || isEditing} onClick={onRefresh}>
          <RefreshCw size={16} />{tr('Refresh')}</button>
      </div>
      <RecordEditorWorkspace id="zaGifts" className="za-gifts" initialSection="reward" sessionBar={<>
        <EditorSessionBar canEdit={!!workflow?.canEdit} isEditing={isEditing} isStarting={isEditStarting}
          label={title} onStart={onStartEditSession} readOnlyReason={t('zaGifts.readOnly')} />
        {isEditing && <EditorSessionBarActions>
          <button className="primary-button" type="button" disabled={!editable || (!dirty && !needsRepair && !updateDelivery) || !!invalid || !!badReward} onClick={() => void stage()}>
            <Save size={16} />{tr(isStaging ? 'Staging' : 'Stage')}</button>
          <button className="danger-button" type="button" disabled={isStaging || reading} onClick={() => onCancelEditSession(() => { setDraft(null); setError(''); })}>
            <X size={16} />{tr('Cancel')}</button>
          <span className="draft-action-summary">{t(needsRepair ? 'zaGifts.repairNames' : updateDelivery && !dirty ? 'zaGifts.updateDelivery' : dirty ? 'customGifts.draft' : pending ? 'customGifts.staged' : 'customGifts.clean')}</span>
        </EditorSessionBarActions>}
      </>} browserControls={<>
        <div className="za-gift-tools">
          <input type="search" aria-label={tr('Search')} placeholder={tr('Search')} value={query} onChange={e => setQuery(e.target.value)} />
          <CatalogOptionInput site="za-gift-reward" label={t('zaGifts.reward')}
            value={kind} disabled={!delivery}
            options={rewardKinds.map(value => ({ value, label: kinds[value] }))}
            onChange={choiceValue => setKind(Number(choiceValue) as RewardKind)} />
          <CatalogOptionInput site="za-gift-claim" label={t('zaGifts.nextId')} showLabel
            value={nextId ?? ''} disabled={!delivery || !nextId}
            options={idOptions}
            onChange={choiceValue => setRequested(+choiceValue)} />
          <button type="button" className="secondary-button compact-button" disabled={!delivery || !nextId} onClick={() => add(false)}>
            <Plus size={16} />{tr('Add')}</button>
          <input hidden type="file" multiple accept=".wa9,.json" ref={file} onChange={e => {
            void read(Array.from(e.target.files ?? [])); e.target.value = '';
          }} />
          <button type="button" className="secondary-button compact-button" disabled={!delivery} onClick={() => file.current?.click()}>
            <Upload size={16} />{tr('Import')}</button>
          <button type="button" className="secondary-button compact-button" disabled={!workflow?.canEdit}
            onClick={() => download('MysteryGifts.json', exportLibrary(library))}><Download size={16} />{tr('Export')} JSON</button>
        </div>
        {data.receiverIssue && <p className="field-warning">{data.receiverIssue}</p>}
        {issue && <p className="field-warning" role="alert">{issue}</p>}
      </>} browser={<EditorRecordTable label={title} identityLabel={tr('Gift')} rows={rows} rowId={g => g.key}
        identity={g => g.name || '#' + g.claim} onSelect={g => setSelection(g.key)} selection={selected.key} empty={t('customGifts.empty')}
        columns={[
          { id: 'id', label: 'ID', value: g => g.claim, numeric: true },
          { id: 'event', label: t('zaGifts.access'), value: g => data.eventIssues[eventIds.indexOf(g.claim)] ? tr('Unavailable') : modes[library.access[eventIds.indexOf(g.claim)]] ?? '' },
          { id: 'delivery', label: tr('Distribution'), value: g => !g.enabled ? tr('Disabled') :
            [g.listed && t('zaGifts.list'), g.code].filter(Boolean).join(' + ') }
        ]} />}>
        <EditorWorkspaceHeader afterBrowser>
          <div className="editor-record-context">
            <EditorRecordHeading name={selected.name} id={selected.claim} />
            {event < 0 && !imported && <span>{t(Object.hasOwn(data.library.reservations, selected.key)
              ? 'zaGifts.reserved' : 'zaGifts.temporary')}</span>}
            <button type="button" className="secondary-button compact-button" onClick={() =>
              download(selected.claim + '.wa9', card.buffer as ArrayBuffer)}><Download size={16} />.wa9</button>
            {variant.original && variant.original !== variant.card && <button type="button" className="secondary-button compact-button"
              onClick={() => download(selected.claim + '-original.wa9', decodeCard(variant.original ?? variant.card).buffer as ArrayBuffer)}>
              <Download size={16} />{tr('Original')} .wa9</button>}
            {event < 0 && <>
              <button type="button" className="secondary-button compact-button" disabled={!delivery || !nextId} onClick={() => add(true)}>
                <Copy size={16} />{tr('Duplicate')}</button>
              <button type="button" className="danger-button compact-button" disabled={!delivery}
                onClick={() => edit(removeGift(library, selected, data.library), library.gifts.find(g => g !== selected)?.key)}>
                <Trash2 size={16} />{tr('Remove')}</button>
            </>}
          </div>
          <div className="za-gift-preview"><strong>{displayTitle(card.getUint8(21))}</strong>
            {summary && reward !== 6 && <span>{summary}</span>}{selected.afterMission && <strong className="za-gift-gate">{missionLabel} {missionNumber}</strong>}
            <span>{t('customGifts.once')}</span>
          </div>
        </EditorWorkspaceHeader>
        <EditorWorkspaceSection id="reward" label={t('zaGifts.reward')} invalid={!!badReward}>
          <div className="za-gift-body" key={variant.key}>
            {event >= 0 ? <>
              <div className="za-gift-grid">
                <CatalogOptionInput site="za-gift-access" label={t('zaGifts.access')} showLabel
                  value={eventIssue ? -1 : library.access[event]} disabled={!editable || !!eventIssue}
                  options={[...(eventIssue ? [{ value: -1, label: tr('Unavailable'), disabled: true }] : []),
                    ...modes.map((label, value) => ({ value, label }))]}
                  onChange={choiceValue => edit({ ...library, access: library.access.map((m, i) => i === event ? +choiceValue : m) })} />
                <p>{t(event === 0 ? 'zaGifts.garchomp' : 'zaGifts.stones')}</p>
              </div>
              {eventIssue ? <p className="field-warning">{eventIssue}</p> : <>
                <p>{t('zaGifts.accessHelp')}</p>
                {event > 0 && <>
                  <div className="za-gift-start">
                    {missionSelector('startAfterMission')}
                    <p>{t('zaGifts.startHelp')}</p>
                  </div>
                </>}
              </>}
            </> : <>
              <div className="za-gift-grid">
                <label>{t('customGifts.name')}<input disabled={!delivery} maxLength={80} value={selected.name} onChange={e => change({ name: e.target.value })} /></label>
                <CatalogOptionInput site="za-gift-title" label={t('zaGifts.title')} showLabel
                  value={card.getUint8(21)} disabled={!delivery || imported}
                  options={[...new Set([...titleOptions, card.getUint8(21)])].map(value => ({ value, label: displayTitle(value) }))}
                  onChange={choiceValue => { card.setUint8(21, +choiceValue); changeCard(encodeCard(card)); }} />
                {selected.variants.length > 1 && <CatalogOptionInput site="za-gift-variant" label={t('zaGifts.variant')} showLabel
                  value={rollVariants && variant.randomForm ? 'random' : selected.selected} disabled={!delivery}
                  options={[...(rollVariants ? [{ value: 'random', label: tr('Random') }] : []),
                    ...selected.variants.map((v, value) => ({ value, label: (value + 1) + ' · ' + tr('Form') + ' ' + decodeCard(v.card).getUint8(0x272) }))]}
                  onChange={value => {
                    if (value === 'random') changeCard(variant.card, true);
                    else change({ selected: +value, variants: rollVariants
                      ? selected.variants.map(v => ({ ...v, randomForm: undefined })) : selected.variants });
                  }} />}
              </div>
              {imported && <p>{t('zaGifts.copy')}</p>}
              <ZaGiftReward key={variant.key} card={card} randomForm={variant.randomForm} choices={choices}
                imported={imported} disabled={!delivery || imported} onChange={changeCard} />
            </>}
          </div>
        </EditorWorkspaceSection>
        <EditorWorkspaceSection id="delivery" label={tr('Distribution')} invalid={!!invalid}>
          <div className="za-gift-body">
            <p className="field-warning">{t('zaGifts.help')}</p>
            <div className="za-gift-grid">
              <label className="za-gift-switch"><input type="checkbox" disabled={!delivery} checked={selected.enabled}
                onChange={e => change({ enabled: e.target.checked })} />{t('zaGifts.enabled')}</label>
              <label className="za-gift-switch"><input type="checkbox" disabled={!delivery} checked={selected.listed}
                onChange={e => change({ listed: e.target.checked })} />{t('zaGifts.list')}</label>
              <label>{t('customGifts.code')}<input disabled={!delivery} maxLength={16} value={selected.code}
                onChange={e => change({ code: e.target.value.trim().toUpperCase() })} /></label>
            </div>
            <p>{t('zaGifts.code')}</p><p>{t('zaGifts.claims')}</p>
          </div>
        </EditorWorkspaceSection>
        <EditorWorkspaceSection id="progress" label={t('zaGifts.progress')}>
          <div className="za-gift-body za-gift-progress">
            {missionSelector('afterMission')}
            <p>{t('zaGifts.requirementHelp')}</p>
            <div className="za-gift-grid za-gift-effect">
              <CatalogOptionInput site="za-gift-effect" label={t('zaGifts.effect')} showLabel
                value={effect} disabled={!delivery || event >= 0}
                options={[{ value: 0, label: t('zaGifts.noEffect') }, ...events.map(g => ({ value: g.claim, label: g.name }))]}
                onChange={choiceValue => change({ unlockEvent: (+choiceValue || undefined) as ZaGift['unlockEvent'] })} />
              <p>{t(event >= 0 ? 'zaGifts.presetEffect' : 'zaGifts.effectHelp')}</p>
            </div>
            {access > 0 && <p className="field-warning">{t('zaGifts.access')} · {modes[access]}. {t('zaGifts.override')}</p>}
            {!selected.enabled && <p className="field-warning">{t('zaGifts.enableHelp')}</p>}
          </div>
        </EditorWorkspaceSection>
        <EditorWorkspaceSection id="ids" label={t('zaGifts.manageIds')}>
          <GiftIds key={data.revision + isEditing} applied={data.library} library={library} available={available.length}
            disabled={!delivery} onChange={edit} />
        </EditorWorkspaceSection>
      </RecordEditorWorkspace>
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}

function GiftIds({ applied, library, available, disabled, onChange }: {
  applied: ZaGiftLibrary; library: ZaGiftLibrary; available: number; disabled: boolean; onChange: (library: ZaGiftLibrary) => void;
}) {
  const { t } = useLocalization();
  const [selected, setSelected] = useState<number>();
  const [confirmed, setConfirmed] = useState<number>();
  const retired = retiredClaims(library, applied);
  const queued = library.releaseIds ?? [];
  const choices = retired.filter(id => !queued.includes(id));
  const id = selected && choices.includes(selected) ? selected : choices[0];

  function update(releaseIds: number[]) {
    setConfirmed(undefined);
    setSelected(undefined);
    onChange({ ...library, releaseIds: releaseIds.length ? releaseIds : undefined });
  }
  return <div className="za-gift-body">
    <strong>{t('zaGifts.idCounts', { available, retired: retired.length })}</strong>
    <p>{t('zaGifts.idHelp')}</p>
    {id !== undefined && <>
      <div className="za-gift-grid">
        <CatalogOptionInput site="za-gift-retired-id" label={t('zaGifts.retiredId')} showLabel value={id} disabled={disabled}
          options={choices.map(value => ({ value, label: String(value) }))}
          onChange={value => { setSelected(+value); setConfirmed(undefined); }} />
        <p className="field-warning">{t('zaGifts.releaseRisk')}</p>
      </div>
      <div className="za-gift-grid">
        <label className="za-gift-switch"><input type="checkbox" disabled={disabled} checked={confirmed === id}
          onChange={e => setConfirmed(e.target.checked ? id : undefined)} />{t('zaGifts.confirmRelease', { id })}</label>
        <button type="button" className="danger-button compact-button" disabled={disabled || confirmed !== id}
          onClick={() => update([...queued, id])}>{t('zaGifts.release', { id })}</button>
      </div>
    </>}
    {queued.length > 0 && <>
      <p>{t('zaGifts.releasePending')}</p>
      <div className="za-gift-reward-row">
        {queued.map(value => <button type="button" key={value} className="secondary-button compact-button" disabled={disabled}
          onClick={() => update(queued.filter(item => item !== value))}>{t('zaGifts.undoRelease', { id: value })}</button>)}
      </div>
    </>}
  </div>;
}
