/* SPDX-License-Identifier: GPL-3.0-only */

import { CatalogOptionInput } from '../../components/CatalogOptionInput';
import { useEffect, useMemo, useState } from 'react';
import { RotateCcw, Save, Target, X } from 'lucide-react';
import { type StarBarrageOption, type StarBarrageRow, type StarBarrageUpdate, type StarBarrageWorkflow } from '../../bridge/starBarrageContracts';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { EditorRecordTable } from '../../components/EditorRecordTable';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { EditorRecordHeading, EditorWorkspaceHeader, EditorWorkspaceSection, RecordEditorWorkspace } from '../../components/SectionedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';

type Props = {
  workflow: StarBarrageWorkflow | null;
  isStaging: boolean;
  sessionId: string | null;
  isEditStarting: boolean;
  onStartEditSession: () => void;
  onCancelEditSession: (onDiscard: () => void) => void;
  onStage: (revision: string, updates: StarBarrageUpdate[]) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void;
  panelOutput: WorkflowPanelOutput;
};

const squads = [
  { id: 1, label: 'starmobiles.boss.dark' },
  { id: 0, label: 'starmobiles.boss.fire' },
  { id: 4, label: 'starmobiles.boss.poison' },
  { id: 2, label: 'starmobiles.boss.fairy' },
  { id: 3, label: 'starmobiles.boss.fighting' },
];

export function StarBarrageSection({ workflow, isStaging, sessionId, isEditStarting, onStartEditSession,
  onCancelEditSession, onStage, onDirtyStateChange, panelOutput }: Props) {
  const { t, translateLiteral } = useLocalization();
  const [squad, setSquad] = useState(squads[0]!.id);
  const [rematch, setRematch] = useState(false);
  const [selectedId, setSelectedId] = useState('');
  const [draft, setDraft] = useState<{ sessionId: string; revision: string; updates: Record<string, StarBarrageUpdate> }>();
  const [failedSession, setFailedSession] = useState<string | null>(null);
  const revision = workflow?.sourceRevision ?? '';
  const available = workflow?.summary.availability === 'available';
  const rows = workflow?.rows.filter(row => row.squad === squad && row.rematch === rematch) ?? [];
  const selected = rows.find(row => row.id === selectedId) ?? rows[0];
  const isEditing = sessionId !== null;
  const updates = draft?.sessionId === sessionId && draft.revision === revision ? draft.updates : undefined;
  const count = Object.keys(updates ?? {}).length;

  useEffect(() => onDirtyStateChange(count > 0), [count, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  const localError = isEditing && failedSession === sessionId ? t('starBarrage.failed') : null;
  usePublishCommonEditorError({ domain: 'workflow.starBarrage', field: 'pokemon', message: localError });

  const formsBySpecies = useMemo(() => {
    const result = new Map<number, StarBarrageOption[]>();
    for (const option of workflow?.options ?? []) {
      const forms = result.get(option.speciesId);
      if (forms) forms.push(option);
      else result.set(option.speciesId, [option]);
    }
    return result;
  }, [workflow?.options]);
  const speciesOptions = useMemo(() => [...formsBySpecies].map(([value, forms]) => ({
    value, label: forms[0]!.speciesLabel
  })), [formsBySpecies]);
  const currentPokemon = (row: StarBarrageRow) => updates?.[row.id] ?? row;
  const pokemonLabel = ({ speciesId, formId }: { speciesId: number; formId: number }) => {
    const forms = formsBySpecies.get(speciesId);
    const species = forms?.[0]?.speciesLabel ?? String(speciesId);
    const form = forms?.find(option => option.formId === formId)?.formLabel ?? String(formId);
    return formId === 0 ? species : `${species} (${translateLiteral(form)})`;
  };

  const canEdit = available && isEditing && !isStaging;
  const replace = (row: StarBarrageRow, speciesId: number, formId: number) => {
    if (!sessionId || !canEdit || !formsBySpecies.get(speciesId)?.some(option => option.formId === formId)) return;
    setFailedSession(null);
    setDraft(current => {
      const next = current?.sessionId === sessionId && current.revision === revision ? { ...current.updates } : {};
      if (speciesId === row.speciesId && formId === row.formId) delete next[row.id];
      else next[row.id] = { rowId: row.id, speciesId, formId };
      return { sessionId, revision, updates: next };
    });
  };
  const stage = async () => {
    if (!canEdit || !updates || count === 0) return;
    const succeeded = await onStage(revision, Object.values(updates));
    setFailedSession(succeeded ? null : sessionId);
    if (succeeded) setDraft(undefined);
  };

  const pokemon = selected ? currentPokemon(selected) : undefined;
  const formOptions = pokemon ? (formsBySpecies.get(pokemon.speciesId) ?? []).map(option => ({
    value: option.formId, label: option.formLabel
  })) : [];
  const title = t('workbench.section.star-barrage.label');

  return <FocusedEditorWorkspace className="star-barrage-editor">
    <section className="panel wide-panel" aria-labelledby="star-barrage-heading">
      <div className="panel-heading"><Target size={20} aria-hidden="true" /><h2 id="star-barrage-heading">{title}</h2></div>
      <RecordEditorWorkspace id="starBarrage" className="star-barrage-layout" initialSection="pokemon"
        browserVisibleRows={6}
        sessionBar={<>
          <EditorSessionBar canEdit={available && rows.length > 0} isEditing={isEditing} isStarting={isEditStarting}
            label={title} onStart={onStartEditSession} />
          {isEditing ? <EditorSessionBarActions>
            <button className="primary-button" type="button" disabled={!canEdit || count === 0}
              aria-busy={isStaging || undefined} onClick={() => void stage()}>
              {isStaging ? <RotateCcw className="button-busy-icon" size={16} aria-hidden="true" /> : <Save size={16} aria-hidden="true" />}
              <span>{translateLiteral(isStaging ? 'Staging' : 'Stage')}</span>
            </button>
            <button className="danger-button" type="button" disabled={isStaging}
              onClick={() => onCancelEditSession(() => { setDraft(undefined); setFailedSession(null); })}>
              <X size={16} aria-hidden="true" /><span>{translateLiteral('Cancel')}</span>
            </button>
          </EditorSessionBarActions> : null}
        </>}
        browserControls={<div className="editor-record-context">
          <CatalogOptionInput site="star-barrage-squad" label={t('starBarrage.squad')} className="field" showLabel
            value={squad}
            options={squads.map(option => ({ value: option.id, label: t(option.label) }))}
            onChange={choiceValue => setSquad(Number(choiceValue))} />
          <CatalogOptionInput site="star-barrage-roster" label={t('starBarrage.roster')} className="field" showLabel
            value={rematch ? 'rematch' : 'original'}
            options={['original', 'rematch'].map(value => ({ value, label: t('starBarrage.' + value) }))}
            onChange={choiceValue => setRematch(choiceValue === 'rematch')} />
        </div>}
        browser={<EditorRecordTable label={title} identityLabel={translateLiteral('Pokémon')}
          rows={rows} rowId={row => row.id} selection={selected?.id} onSelect={row => setSelectedId(row.id)}
          empty={t('starBarrage.empty')} identity={row => <span data-localization-ignore="true">{pokemonLabel(currentPokemon(row))}</span>}
          columns={[{ id: 'slots', label: t('starBarrage.slots'), numeric: true, value: row => row.slotCount }]} />}
        browserFooter={localError ? <p className="editor-task-status validation-message" role="alert">{localError}</p> : undefined}>
        {selected && pokemon ? <>
          <EditorWorkspaceHeader afterBrowser>
            <div className="editor-record-context">
              <EditorRecordHeading name={pokemonLabel(pokemon)} />
            </div>
          </EditorWorkspaceHeader>
          <EditorWorkspaceSection id="pokemon" label={translateLiteral('Pokémon')} modified={Boolean(updates?.[selected.id])}>
            <div className="editable-field-grid">
              <div className="field">
                <span>{translateLiteral('Species')}</span>
                <SearchableOptionInput ariaLabel={translateLiteral('Species')} isFiniteCatalog localizeOptions={false}
                  disabled={!canEdit} options={speciesOptions} value={String(pokemon.speciesId)}
                  onChange={value => {
                    const speciesId = Number(value);
                    if (speciesId === pokemon.speciesId) return;
                    const forms = formsBySpecies.get(speciesId);
                    const form = forms?.find(option => option.formId === 0) ?? forms?.[0];
                    if (form) replace(selected, speciesId, form.formId);
                  }} />
              </div>
              <div className="field">
                <span>{translateLiteral('Form')}</span>
                <SearchableOptionInput ariaLabel={translateLiteral('Form')} isFiniteCatalog
                  disabled={!canEdit || formOptions.length < 2} options={formOptions} value={String(pokemon.formId)}
                  onChange={value => replace(selected, pokemon.speciesId, Number(value))} />
              </div>
            </div>
          </EditorWorkspaceSection>
        </> : null}
      </RecordEditorWorkspace>
    </section>
    <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
  </FocusedEditorWorkspace>;
}
