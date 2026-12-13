/* SPDX-License-Identifier: GPL-3.0-only */

import { Clapperboard, RotateCcw, Save, Type, Upload, X } from 'lucide-react';
import { useEffect, useId, useMemo, useRef, useState } from 'react';
import type { EditSession } from '../../bridge/contracts';
import { titleCardFormatLimits, type StageTitleCardRequest, type TitleCardWorkflow } from '../../bridge/titleCardContracts';
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';
import { ContextHelp } from '../../components/ContextHelp';
import { EditorDetailGroup, EditorFieldGroup } from '../../components/EditorRecordDetails';
import { EditorSessionBar, EditorSessionBarActions } from '../../components/EditorSessionBar';
import { FieldLabel } from '../../components/FieldLabel';
import { FocusedEditorWorkspace } from '../../components/FocusedEditorWorkspace';
import { RecordEditorWorkspace } from '../../components/SectionedEditorWorkspace';
import { WorkflowPanelOutputSections, type WorkflowPanelOutput } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';
import { drawTitleCardText, letteringHeight, letteringWidth, packTitleCardText,
  readStagedTitleCard, readTitleCardMask } from './sceneLettering';
import { createTitleCardFont, originalFallbackCharacters, originalFormat, type TitleCardFont } from './titleCardFont';
import { importTitleCardFont, loadTitleCardFace, type Face } from './titleCardFaces';
import { TitleCardFontField } from './TitleCardFontField';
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

type Draft = { text: string; fontId: string; fontSize: string; letterSpacing: string };
const originalSettings = {
  fontId: 'original',
  fontSize: String(originalFormat.fontSize),
  letterSpacing: String(originalFormat.letterSpacing)
};

function validPixels(value: string, { min, max }: { min: number; max: number }) {
  const pixels = Number(value);
  return value !== '' && Number.isInteger(pixels) && pixels >= min && pixels <= max;
}

export function TitleCardSection({ workflow, session, isEditStarting, isStaging, onStartEditSession,
  onCancelEditSession, onStage, onDirtyStateChange, panelOutput }: Props) {
  const { t, translateLiteral } = useLocalization();
  const id = useId();
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const fileRef = useRef<HTMLInputElement>(null);
  const [importing, setImporting] = useState(false);
  const [importFailed, setImportFailed] = useState(false);
  const [selection, setSelection] = useState<{ id: string; face: Face | null }>();
  const [draft, setDraft] = useState<Draft | null>();
  const [preparing, setPreparing] = useState(false);
  const [previewFailed, setPreviewFailed] = useState(false);
  const [stageFailed, setStageFailed] = useState(false);

  const card = workflow?.card;
  const original = card?.originalPreview;
  const loadOriginal = useMemo(() => {
    let font: Promise<TitleCardFont> | undefined;
    return () => font ??= original ? readTitleCardMask(original).then(createTitleCardFont) : Promise.resolve(null);
  }, [original]);
  const pending = session?.pendingEdits.find(edit => edit.domain === 'workflow.title-card'
    && edit.recordId === 'opening-title' && edit.owner === card?.revision)?.newValue;
  const staged = useMemo(() => readStagedTitleCard(pending), [pending]);
  const initial = {
    text: staged?.text ?? '',
    fontId: staged?.fontId ?? originalSettings.fontId,
    fontSize: String(staged?.fontSize ?? originalFormat.fontSize),
    letterSpacing: String(staged?.letterSpacing ?? originalFormat.letterSpacing)
  };
  const restoring = draft === null;
  const fields = restoring ? { text: '', ...originalSettings } : draft ?? initial;
  const { fontId } = fields;
  const originalFont = fontId === originalSettings.fontId;
  const face = selection?.id === fontId ? selection.face : undefined;
  const text = fields.text.trim();
  const missing = useMemo(() => originalFont ? originalFallbackCharacters(text) : face?.missing(text) ?? '',
    [face, originalFont, text]);
  const fontSize = Number(fields.fontSize);
  const letterSpacing = Number(fields.letterSpacing);
  const valid = validPixels(fields.fontSize, titleCardFormatLimits.fontSize)
    && validPixels(fields.letterSpacing, titleCardFormatLimits.letterSpacing);
  const hasDraft = restoring || text !== initial.text || (text !== '' && (
    !valid || fontId !== initial.fontId || fontSize !== Number(initial.fontSize) || letterSpacing !== Number(initial.letterSpacing)));
  const showOriginal = restoring || (!hasDraft && pending === '');
  const mask = showOriginal ? card?.originalPreview : !hasDraft && staged ? staged.mask : card?.preview;
  const canEdit = workflow?.summary.availability === 'available' && !!card;
  const busy = preparing || isStaging;
  const editable = !!session && canEdit && !busy && !importing;
  const canStage = editable && hasDraft && (restoring || (text !== '' && valid && (originalFont || !!face)));
  const title = t('workbench.section.title-card.label');
  const error = importFailed ? t('titleCard.importFailed') : face === null ? t('titleCard.fontFailed')
    : text && !valid ? t('titleCard.invalidFormat') : stageFailed ? t('titleCard.stageFailed') : null;

  useEffect(() => { onDirtyStateChange(hasDraft); }, [hasDraft, onDirtyStateChange]);
  useEffect(() => () => onDirtyStateChange(false), [onDirtyStateChange]);
  usePublishCommonEditorError({ domain: 'workflow.title-card', field: 'lettering', message: error });

  useEffect(() => {
    if (originalFont) return;
    let active = true;
    void loadTitleCardFace(fontId).then(loaded => {
      if (active) setSelection({ id: fontId, face: loaded });
    }, () => {
      if (active) setSelection({ id: fontId, face: null });
    });
    return () => { active = false; };
  }, [fontId, originalFont]);

  useEffect(() => {
    const context = canvasRef.current?.getContext('2d');
    if (!context) return;
    let active = true;
    setPreviewFailed(false);
    context.clearRect(0, 0, letteringWidth, letteringHeight);
    async function preview(target: CanvasRenderingContext2D) {
      if (hasDraft && text && valid) {
        if (!originalFont && !face) return;
        const font = face?.draw ?? await loadOriginal();
        if (active) drawTitleCardText(target, text, { fontSize, letterSpacing }, font);
      } else if (mask && (!hasDraft || showOriginal)) {
        const image = await readTitleCardMask(mask);
        if (active) target.putImageData(image, 0, 0);
      }
    }
    void preview(context).catch(() => {
      if (active) setPreviewFailed(true);
    });
    return () => { active = false; };
  }, [hasDraft, mask, text, showOriginal, valid, fontSize, letterSpacing, loadOriginal, originalFont, face]);

  const updateDraft = (values: Partial<Draft>) => {
    setStageFailed(false);
    setImportFailed(false);
    setDraft({ ...fields, ...values });
  };

  const importFont = async (file: File) => {
    setImporting(true);
    try {
      const selection = await importTitleCardFont(file);
      setSelection(selection);
      updateDraft({ fontId: selection.id });
    } catch {
      setImportFailed(true);
    } finally {
      setImporting(false);
    }
  };

  const restore = () => {
    setImportFailed(false);
    setStageFailed(false);
    setDraft(pending === '' || (pending == null && card?.isOriginal) ? undefined : null);
  };

  const stage = async () => {
    if (!card || !canStage) return;
    setPreparing(true);
    setStageFailed(false);
    try {
      const format = { fontSize, letterSpacing, ...(!originalFont && { fontId }) };
      const change = restoring ? { text: null, mask: null }
        : { text, mask: await packTitleCardText(text, format, face?.draw ?? await loadOriginal()), ...format };
      if (await onStage({ sourceRevision: card.revision, ...change })) setDraft(undefined);
    } catch {
      setStageFailed(true);
    } finally {
      setPreparing(false);
    }
  };

  const pixelField = (name: keyof typeof titleCardFormatLimits, label: string) => {
    const limits = titleCardFormatLimits[name];
    const invalid = !!text && !validPixels(fields[name], limits);
    const changed = !restoring && Number(fields[name]) !== Number(initial[name]);
    return (
      <div className={'path-field editable-field-control' + (invalid ? ' editable-field-invalid'
        : changed ? ' editable-field-changed' : '')}>
        <FieldLabel htmlFor={id + name} label={label} />
        <input id={id + name} type="number" step={1} {...limits} value={fields[name]}
          disabled={!editable || !text} aria-invalid={invalid || undefined}
          aria-describedby={invalid ? id + '-error' : undefined}
          onChange={event => updateDraft({ [name]: event.target.value })} />
      </div>
    );
  };

  return (
    <FocusedEditorWorkspace>
      <section className="panel wide-panel title-card-panel" aria-labelledby={id + '-heading'}>
        <div className="panel-heading">
          <Clapperboard size={20} aria-hidden="true" />
          <h2 id={id + '-heading'}>{title}</h2>
          <ContextHelp label={title}><p>{t('workbench.section.title-card.description')}</p></ContextHelp>
        </div>
        <RecordEditorWorkspace id="title-card" className="title-card-layout" sessionBar={<>
          <EditorSessionBar canEdit={canEdit} isEditing={session !== null} isStarting={isEditStarting}
            label={title} onStart={onStartEditSession} />
          {session ? (
            <EditorSessionBarActions>
              <button type="button" className="primary-button" aria-busy={busy || undefined}
                disabled={!canStage || busy} onClick={() => void stage()}>
                <Save size={16} aria-hidden="true" />
                {translateLiteral(busy ? 'Staging' : 'Stage')}
              </button>
              <button type="button" className="danger-button" disabled={busy || importing}
                onClick={() => onCancelEditSession(() => { setImportFailed(false); setDraft(undefined); })}>
                <X size={16} aria-hidden="true" />
                {translateLiteral('Cancel')}
              </button>
            </EditorSessionBarActions>
          ) : null}
        </>}>
          {card ? (
            <div className="editor-detail-columns title-card-columns">
              <div className="title-card-fields">
                <EditorFieldGroup className="editable-field-group" label={t('titleCard.lettering')}
                  headingValue={<span className="editor-detail-total">{fields.text.length} / 64</span>}>
                  <div className={'path-field editable-field-control title-card-text'
                    + (text !== initial.text || restoring ? ' editable-field-changed' : '')}>
                    <FieldLabel htmlFor={id + '-text'} label={t('titleCard.replacement')} />
                    <input type="text" id={id + '-text'} maxLength={64} autoComplete="off" data-localization-ignore="true"
                      aria-describedby={id + '-scope'} disabled={!editable} value={fields.text}
                      onChange={event => updateDraft({ text: event.target.value })} />
                  </div>
                  <p id={id + '-scope'} className="title-card-scope">{t('titleCard.allLanguages')}</p>
                  <div className="field-group-action-row">
                    <button type="button" className="secondary-button compact-button title-card-restore"
                      disabled={!editable || showOriginal || (!draft && pending == null && card.isOriginal)}
                      onClick={restore}>
                      <RotateCcw size={16} aria-hidden="true" />
                      {t('titleCard.restore')}
                    </button>
                  </div>
                </EditorFieldGroup>
                <EditorFieldGroup className="editable-field-group" label={t('titleCard.typography')} headingValue={
                  <ContextHelp label={t('titleCard.typography')}><p>{t('titleCard.formatHelp')}</p></ContextHelp>
                }>
                  <TitleCardFontField value={fontId} changed={!restoring && fontId !== initial.fontId}
                    disabled={!editable} invalid={face === null} missing={missing}
                    onChange={value => updateDraft({ fontId: value })} />
                  <div className="editable-field-grid">
                    {pixelField('fontSize', t('titleCard.fontSize'))}
                    {pixelField('letterSpacing', t('titleCard.letterSpacing'))}
                  </div>
                  {error ? <p className="editable-field-error" role="alert" id={id + '-error'}>{error}</p> : null}
                  <div className="field-group-action-row">
                    <button type="button" className="secondary-button compact-button"
                      disabled={!editable || (!text && originalFont)}
                      onClick={() => updateDraft(originalSettings)}>
                      <Type size={16} aria-hidden="true" />
                      {t('titleCard.assignOriginal')}
                    </button>
                    <input ref={fileRef} type="file" hidden accept=".ttf,.otf,.woff,.woff2"
                      onChange={event => {
                        const file = event.target.files?.[0];
                        event.target.value = '';
                        if (file) void importFont(file);
                      }} />
                    <button type="button" className="secondary-button compact-button" disabled={!editable}
                      aria-busy={importing || undefined} onClick={() => fileRef.current?.click()}>
                      <Upload size={16} aria-hidden="true" />
                      {t('titleCard.importFont')}
                    </button>
                  </div>
                </EditorFieldGroup>
              </div>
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
        </RecordEditorWorkspace>
      </section>
      <WorkflowPanelOutputSections output={panelOutput} workflowDiagnostics={workflow?.diagnostics ?? []} />
    </FocusedEditorWorkspace>
  );
}
