/* SPDX-License-Identifier: GPL-3.0-only */

import { Save, X } from 'lucide-react';
import { Fragment, useEffect, useId, useState, type ReactNode } from 'react';
import type { EditSession } from '../../bridge/contracts';
import { endgameActorLabel } from '../../bridge/missionPokemonContracts';
import { readMainMission20PendingPokemon, sameMainMission20Pokemon, type MainMission20Pokemon,
  type MainMission20Workflow } from '../../bridge/mainMission20Contracts';
import { ContextHelp } from '../../components/ContextHelp';
import { EditorFieldGroup } from '../../components/EditorRecordDetails';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FieldLabel } from '../../components/FieldLabel';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { SearchableOptionInput } from '../../components/SearchableOptionInput';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';
import { getWorkbenchCapabilityRegistration } from '../../workbench/capabilityRegistry';
import './mainMission20Section.css';

const missionSlugs = {
  mainMission20: 'main-mission-20', mainMission35: 'main-mission-35',
  sideMission70: 'side-mission-70', sideMission96: 'side-mission-96',
  sideMission103: 'side-mission-103', sideMission104: 'side-mission-104',
  sideMission111: 'side-mission-111', endgameScenes: 'endgame-scenes'
} as const;
const sceneStarts = ['gengar', 'kangaskhan', 'scizor', 'falinks', 'blastoise', 'lopunny',
  'salamence', 'houndoom1', 'gardevoir', 'metagross', 'pinsir'];

type MissionSection = keyof typeof missionSlugs;
type MissionUpdate<SlotId extends string> = MainMission20Pokemon & { slotId: SlotId };
type MissionWorkflow<SlotId extends string> = Omit<MainMission20Workflow, 'slots'> & {
  slots: Array<Omit<MainMission20Workflow['slots'][number], 'id'> & { id: SlotId }>;
};

type Props<SlotId extends string> = {
  section: MissionSection;
  renderPokemon?: (species: number, form: number, name: string) => ReactNode;
  workflow: MissionWorkflow<SlotId> | null;
  session: EditSession | null;
  isEditStarting: boolean;
  isStaging: boolean;
  onStartEditSession: () => void | Promise<void>;
  onCancelEditSession: (discard: () => void) => void;
  onStage: (sourceRevision: string, updates: MissionUpdate<SlotId>[]) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void;
  panelOutput: WorkflowPanelOutput;
};

export function MissionPokemonSection<SlotId extends string>({ section, renderPokemon, workflow, session, isEditStarting, isStaging,
  onStartEditSession, onCancelEditSession, onStage, onDirtyStateChange, panelOutput }: Props<SlotId>) {
  const { t, translateLiteral } = useLocalization();
  const id = useId();
  const [drafts, setDrafts] = useState<Partial<Record<SlotId, MainMission20Pokemon>>>({});
  const slug = missionSlugs[section];
  const Icon = getWorkbenchCapabilityRegistration(section).icon;
  const title = t('workbench.section.' + slug + '.label');
  const sceneOnly = section === 'sideMission96' || section === 'sideMission104';
  const sceneLabel = t(sceneOnly ? 'sideMissionScene.title' : section + '.scene');
  const speciesLabel = translateLiteral('Species');
  const formLabel = translateLiteral('Form');
  const revision = workflow?.sourceRevision ?? '';
  const canEdit = workflow?.summary.availability === 'available' && Boolean(workflow.slots.length);
  const pending = session?.pendingEdits.filter(edit => edit.domain === 'workflow.' + slug
    && edit.owner === revision) ?? [];
  const slots = (workflow?.slots ?? []).map(slot => {
    const edit = pending.find(edit => edit.recordId === slot.id);
    const staged = edit ? readMainMission20PendingPokemon(edit) : undefined;
    return { ...slot, staged: staged ?? slot, needsSceneSync: slot.needsSceneSync && !staged };
  });
  const options = workflow?.speciesOptions ?? [];
  const updates = slots.flatMap(slot => {
    const pokemon = drafts[slot.id];
    return pokemon && (slot.needsSceneSync || !sameMainMission20Pokemon(pokemon, slot.staged))
      ? [{ slotId: slot.id, species: pokemon.species, form: pokemon.form,
          ...(pokemon.alpha == null ? {} : { alpha: pokemon.alpha }) }] : [];
  });
  const dirty = updates.length > 0;

  useEffect(() => { onDirtyStateChange(dirty); }, [dirty, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);

  const selectPokemon = (slotId: SlotId, pokemon: MainMission20Pokemon, staged: MainMission20Pokemon) => {
    setDrafts(current => {
      const next = { ...current };
      if (!isStaging && sameMainMission20Pokemon(pokemon, staged)) delete next[slotId];
      else next[slotId] = pokemon;
      return next;
    });
  };

  const stage = async () => {
    if (!canEdit || !session || isStaging || !dirty) return;
    if (!await onStage(revision, updates)) return;
    setDrafts(current => {
      const next = { ...current };
      for (const update of updates) {
        if (sameMainMission20Pokemon(next[update.slotId], update)) delete next[update.slotId];
      }
      return next;
    });
  };

  return (
    <FocusedEditorWorkspace>
      <section className="panel wide-panel main-mission-20-panel" aria-labelledby={`${id}-heading`}>
        <div className="panel-heading">
          <Icon size={20} aria-hidden="true" />
          <h2 id={`${id}-heading`}>{title}</h2>
        </div>
        <EditorSessionBar canEdit={canEdit} isEditing={session !== null} isStarting={isEditStarting}
          label={title} onStart={onStartEditSession} />
        {session ? (
          <EditorSessionBarActions>
            <button type="button" className="primary-button" aria-busy={isStaging || undefined}
              disabled={!canEdit || isStaging || !dirty} onClick={() => void stage()}>
              <Save size={16} aria-hidden="true" />
              {translateLiteral(isStaging ? 'Staging' : 'Stage')}
            </button>
            <button type="button" className="danger-button" disabled={isStaging}
              onClick={() => onCancelEditSession(() => setDrafts({}))}>
              <X size={16} aria-hidden="true" />
              {translateLiteral('Cancel')}
            </button>
          </EditorSessionBarActions>
        ) : null}
        {slots.length > 0 ? (
          <EditorFieldGroup label={sceneLabel} headingValue={
            <ContextHelp label={sceneLabel}>
              <p data-localization-ignore="true">{workflow?.missionTitle}</p>
              {section === 'mainMission20' ? <p>{t('mainMission20.sceneHelp')}</p> : null}
            </ContextHelp>
          }>
            {section !== 'mainMission20' ? (
              <p className="mission-pokemon-description">{t(section + '.description')}</p>
            ) : null}
            <div className={'editor-detail-columns main-mission-20-fields ' + slug + '-grid'}>
              {slots.map(slot => {
                const inputId = `${id}-${slot.id}`;
                const label = section === 'endgameScenes' ? endgameActorLabel(workflow, slot.id)
                  : t(`${section}.slot.${slot.id}`);
                const scene = section === 'endgameScenes' ? sceneStarts.indexOf(slot.id) : -1;
                const heading = scene >= 0 ? t('endgameScenes.group', { number: String(scene + 1) })
                  : section === 'mainMission35' && slot.id === 'aegislash' ? t('mainMission35.field')
                  : section === 'mainMission35' && slot.id === 'battle-aegislash' ? t('mainMission35.battle') : null;
                const value = drafts[slot.id] ?? slot.staged;
                const selected = options.find(option => option.value === value.species);
                const forms = selected?.formOptions ?? [];
                const original = options.find(option => option.value === slot.originalSpecies);
                const originalForm = original?.formOptions.find(option => option.value === slot.originalForm)?.label
                  ?? (slot.originalForm === 0 ? 'Base' : `${formLabel} ${slot.originalForm}`);
                const originalLabel = `${original?.label ?? slot.originalSpecies} (${translateLiteral(originalForm)})`;
                return (
                  <Fragment key={slot.id}>
                    {heading ? <h3 className="mission-scene-heading">{heading}</h3> : null}
                    <EditorFieldGroup label={renderPokemon ? (
                      <span className="mission-scene-pokemon">
                        {renderPokemon(value.species, value.form, selected?.spriteName ?? selected?.label ?? '')}
                        {label}
                      </span>
                    ) : label} headingValue={
                      <ContextHelp label={label}><p>{t('mainMission20.original', { pokemon: slot.originalAlpha ? originalLabel + ' (' + translateLiteral('Alpha') + ')' : originalLabel })}</p></ContextHelp>
                    }>
                      <div className="main-mission-20-slot-fields">
                        <div className={`path-field editable-field-control${value.species !== slot.staged.species ? ' editable-field-changed' : ''}`}>
                          <FieldLabel htmlFor={`${inputId}-species`} label={speciesLabel} />
                          <SearchableOptionInput ariaLabel={speciesLabel} id={`${inputId}-species`} disabled={!session || !canEdit}
                            data-km-source-site={slug + '-species'} isFiniteCatalog localizeOptions={false}
                            options={options} value={String(value.species)} wrapSelectedValue
                            onChange={next => {
                              const species = options.find(option => String(option.value) === next);
                              if (!species || species.value === value.species) return;
                              selectPokemon(slot.id, { species: species.value, form: species.formOptions[0].value, alpha: value.alpha }, slot.staged);
                            }} />
                        </div>
                        <div className={`path-field editable-field-control${value.form !== slot.staged.form ? ' editable-field-changed' : ''}`}>
                          <FieldLabel htmlFor={`${inputId}-form`} label={formLabel} />
                          <SearchableOptionInput ariaLabel={formLabel} id={`${inputId}-form`} disabled={!session || !canEdit || !forms.length}
                            data-km-source-site={slug + '-form'} isFiniteCatalog options={forms}
                            value={String(value.form)} wrapSelectedValue onChange={next => {
                              const form = forms.find(option => String(option.value) === next);
                              if (form) selectPokemon(slot.id, { species: value.species, form: form.value, alpha: value.alpha }, slot.staged);
                            }} />
                        </div>
                        {value.alpha != null ? (
                          <label className={`mission-pokemon-alpha editable-field-control${value.alpha !== slot.staged.alpha ? ' editable-field-changed' : ''}`}>
                            <input type="checkbox" checked={value.alpha} disabled={!session || !canEdit}
                              onChange={event => selectPokemon(slot.id, { species: value.species, form: value.form,
                                alpha: event.target.checked }, slot.staged)} />
                            {translateLiteral('Alpha')}
                          </label>
                        ) : null}
                      </div>
                      {slot.needsSceneSync && session ? (
                        <button type="button" className="secondary-button"
                          disabled={!canEdit || isStaging || Boolean(drafts[slot.id])}
                          onClick={() => setDrafts(current => ({ ...current, [slot.id]: slot.staged }))}>
                          {t(section === 'sideMission70' ? 'sideMission70.syncScene' : 'mainMission35.syncScene')}
                        </button>
                      ) : null}
                    </EditorFieldGroup>
                  </Fragment>
                );
              })}
            </div>
          </EditorFieldGroup>
        ) : null}
      </section>
      <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
    </FocusedEditorWorkspace>
  );
}
