/* SPDX-License-Identifier: GPL-3.0-only */

import { Clapperboard, RotateCcw, Save, X } from 'lucide-react';
import { useEffect, useId, useRef, useState } from 'react';
import type { EditSession } from '../../bridge/contracts';
import type { StageTitleCardRequest, TitleCardWorkflow } from '../../bridge/titleCardContracts';
import { ContextHelp } from '../../components/ContextHelp';
import { EditorDetailGroup, EditorFieldGroup } from '../../components/EditorRecordDetails';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FieldLabel } from '../../components/FieldLabel';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';
import { drawTitleCardText, letteringHeight, letteringWidth, packTitleCardText, readTitleCardMask } from './sceneLettering';
import './titleCardSection.css';

type Props = {
  workflow: TitleCardWorkflow | null;
  session: EditSession | null;
  isEditStarting: boolean;
  isStaging: boolean;
  onStartEditSession: () => void | Promise<void>;
  onCancelEditSession: (discard: () => void) => void;
  onStage: (change: Omit<StageTitleCardRequest, 'paths' | 'session'>) => Promise<boolean>;
  onDirtyStateChange: (dirty: boolean) => void;
  panelOutput: WorkflowPanelOutput;
};

export function TitleCardSection({ workflow, session, isEditStarting, isStaging, onStartEditSession,
  onCancelEditSession, onStage, onDirtyStateChange, panelOutput }: Props) {
  const { t, translateLiteral } = useLocalization();
  const id = useId();
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const [draft, setDraft] = useState<string | null>();
  const [preparing, setPreparing] = useState(false);
  const [previewFailed, setPreviewFailed] = useState(false);
  const [stageFailed, setStageFailed] = useState(false);

  const card = workflow?.card;
  const pending = session?.pendingEdits.find(edit => edit.domain === 'workflow.title-card'
    && edit.recordId === 'opening-title' && edit.owner === card?.revision)?.newValue;
  const split = pending?.indexOf('\n') ?? -1;
  const stagedText = split > 0 ? pending?.slice(0, split) : undefined;
  const safeText = draft?.trim();
  const hasDraft = draft !== undefined;
  const showOriginal = draft === null || (!hasDraft && pending === '');
  const mask = showOriginal ? card?.originalPreview
    : !hasDraft && split > 0 ? pending?.slice(split + 1) : card?.preview;
  const canEdit = workflow?.summary.availability === 'available' && !!card;
  const busy = preparing || isStaging;
  const canStage = Boolean(session && canEdit && hasDraft && (draft === null || safeText));
  const title = t('workbench.section.title-card.label');

  useEffect(() => { onDirtyStateChange(hasDraft); }, [hasDraft, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);

  useEffect(() => {
    const context = canvasRef.current?.getContext('2d');
    if (!context) return;
    let active = true;
    setPreviewFailed(false);
    context.clearRect(0, 0, letteringWidth, letteringHeight);
    if (safeText) {
      drawTitleCardText(context, safeText);
    } else if (mask && (!hasDraft || showOriginal)) {
      void readTitleCardMask(mask).then(image => {
        if (active) context.putImageData(image, 0, 0);
      }, () => {
        if (active) setPreviewFailed(true);
      });
    }
    return () => { active = false; };
  }, [hasDraft, mask, safeText, showOriginal]);

  const updateDraft = (text: string | null) => {
    setStageFailed(false);
    const unchanged = text === null
      ? pending === '' || (pending == null && card?.isOriginal)
      : text.trim() === (stagedText ?? '');
    setDraft(unchanged ? undefined : text);
  };

  const stage = async () => {
    if (!card || !canStage || busy) return;
    setPreparing(true);
    setStageFailed(false);
    try {
      const text = safeText || null;
      const mask = text === null ? null : await packTitleCardText(text);
      if (await onStage({ sourceRevision: card.revision, text, mask })) setDraft(undefined);
    } catch {
      setStageFailed(true);
    } finally {
      setPreparing(false);
    }
  };

  return (
    <FocusedEditorWorkspace>
      <section className="panel wide-panel title-card-panel" aria-labelledby={id + '-heading'}>
        <div className="panel-heading">
          <Clapperboard size={20} aria-hidden="true" />
          <h2 id={id + '-heading'}>{title}</h2>
          <ContextHelp label={title}><p>{t('workbench.section.title-card.description')}</p></ContextHelp>
        </div>
        <EditorSessionBar canEdit={canEdit} isEditing={session !== null} isStarting={isEditStarting}
          label={title} onStart={onStartEditSession} />
        {session ? (
          <EditorSessionBarActions>
            <button type="button" className="primary-button" aria-busy={busy || undefined}
              disabled={!canStage || busy} onClick={() => void stage()}>
              <Save size={16} aria-hidden="true" />
              {translateLiteral(busy ? 'Staging' : 'Stage')}
            </button>
            <button type="button" className="danger-button" disabled={busy}
              onClick={() => onCancelEditSession(() => setDraft(undefined))}>
              <X size={16} aria-hidden="true" />
              {translateLiteral('Cancel')}
            </button>
          </EditorSessionBarActions>
        ) : null}
        {card ? (
          <div className="editor-detail-columns title-card-columns">
            <EditorFieldGroup label={t('titleCard.lettering')}>
              <div className="title-card-fields">
                <div className={'path-field editable-field-control' + (hasDraft ? ' editable-field-changed' : '')}>
                  <FieldLabel htmlFor={id + '-text'} label={t('titleCard.replacement')} />
                  <input type="text" id={id + '-text'} maxLength={64} autoComplete="off" data-localization-ignore="true"
                    aria-describedby={id + '-scope' + (stageFailed ? ' ' + id + '-error' : '')}
                    disabled={!session || !canEdit || busy} value={hasDraft ? draft ?? '' : stagedText ?? ''}
                    onChange={event => updateDraft(event.target.value)} />
                </div>
                <p id={id + '-scope'} className="title-card-scope">{t('titleCard.allLanguages')}</p>
                <button type="button" className="secondary-button title-card-restore"
                  disabled={!session || !canEdit || busy || showOriginal || (!hasDraft && pending == null && card.isOriginal)}
                  onClick={() => updateDraft(null)}>
                  <RotateCcw size={16} aria-hidden="true" />
                  {t('titleCard.restore')}
                </button>
                {stageFailed ? <p role="alert" id={id + '-error'}>{t('titleCard.stageFailed')}</p> : null}
              </div>
            </EditorFieldGroup>
            <EditorDetailGroup label={t('titleCard.preview')} headingValue={
              previewFailed ? <span role="status">{t('titleCard.previewFailed')}</span> : undefined
            }>
              <div className="title-card-preview">
                <canvas ref={canvasRef} width={letteringWidth} height={letteringHeight} role="img"
                  aria-label={t('titleCard.previewImage')} />
              </div>
            </EditorDetailGroup>
          </div>
        ) : null}
      </section>
      <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
    </FocusedEditorWorkspace>
  );
}
