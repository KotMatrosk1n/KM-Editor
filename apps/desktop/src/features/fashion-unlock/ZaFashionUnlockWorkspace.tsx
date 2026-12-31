/* SPDX-License-Identifier: GPL-3.0-only */

import { useEffect, useState, type ReactNode } from 'react';
import { Check, ClipboardCheck, LockOpen, RotateCcw, Trash2 } from 'lucide-react';
import {
  zaClothingTypes, zaFashionCategories, zaSalonCategories,
  type FashionUnlockAction, type ZaFashionCategory
} from '../../bridge/fashionUnlockContracts';
import { EditorWorkspaceHeader, EditorWorkspaceSection, RecordEditorWorkspace } from '../../components/SectionedEditorWorkspace';
import { useLocalization } from '../../localization';
import { zaFashionCategoryLabels as labels } from './fashionUnlockPending';
import './zaFashionUnlock.css';

function stagedSelection(
  installed: ZaFashionCategory[],
  action: FashionUnlockAction | null,
  payload: string | null | undefined
): ZaFashionCategory[] {
  if (action === 'uninstall') return [];
  if (action !== 'install' || !payload) return installed;
  // Legacy installs unlocked every clothing type and the quest hairstyles.
  const selected = new Set(payload === 'true' ? [...zaClothingTypes, 'hairstyles', ...installed] : payload.split(','));
  return zaFashionCategories.filter(id => selected.has(id));
}

export function ZaFashionUnlockWorkspace({
  installed, pendingAction, payload, busy, canInstall, canUninstall,
  onDirtyChange, onStageInstall, onStageUninstall, children
}: {
  installed: ZaFashionCategory[];
  pendingAction: FashionUnlockAction | null;
  payload: string | null | undefined;
  busy: boolean;
  canInstall: boolean;
  canUninstall: boolean;
  onDirtyChange?: ((dirty: boolean) => void) | undefined;
  onStageInstall: (selection: ZaFashionCategory[]) => void;
  onStageUninstall: () => void;
  children: ReactNode;
}) {
  const { translateLiteral: tr } = useLocalization();
  const staged = stagedSelection(installed, pendingAction, payload);
  const [selection, setSelection] = useState(staged);
  const dirty = selection.join() !== staged.join();
  const changed = selection.join() !== installed.join();
  const clothingCount = zaClothingTypes.filter(id => selection.includes(id)).length;
  const disabled = busy || !canInstall;
  const remove = selection.length === 0;

  useEffect(() => {
    onDirtyChange?.(dirty);
  }, [dirty, onDirtyChange]);

  function toggle(ids: readonly ZaFashionCategory[], checked: boolean) {
    setSelection(previous => zaFashionCategories.filter(id => ids.includes(id) ? checked : previous.includes(id)));
  }

  function category(id: ZaFashionCategory) {
    const selected = selection.includes(id);
    const label = tr(labels[id]);
    const isClothing = zaClothingTypes.some(type => type === id);
    return (
      <EditorWorkspaceSection key={id} id={id} label={label}
        summary={selected ? <Check size={15} aria-label={tr('Selected')} /> : null}
        modified={selected !== installed.includes(id)}>
        <div className="za-fashion-choice">
          <label>
            <input type="checkbox" checked={selected} disabled={disabled}
              onChange={event => toggle([id], event.currentTarget.checked)} />
            <strong>{label}</strong>
          </label>
          <span>{tr(installed.includes(id) ? 'Installed' : 'Not installed')}</span>
        </div>
        <p className="za-fashion-note">
          {tr(isClothing
            ? 'Show every item of this type in the wardrobe. Unselected types keep their normal ownership checks.'
            : id === 'contacts' || id === 'eyelashColor'
              ? 'Make all options in this category available in makeup.'
              : id === 'eyebrowColor'
                ? 'Make all eyebrow colors available at the salon and in makeup.'
                : 'Make all options in this category available at both salons.')}
        </p>
      </EditorWorkspaceSection>
    );
  }

  return (
    <RecordEditorWorkspace id="za-fashion-unlock" className="za-fashion-unlock" initialSection="clothing">
      <EditorWorkspaceHeader>
        <div className="form-actions">
          <button type="button" className="secondary-button" disabled={disabled || selection.length === zaFashionCategories.length}
            onClick={() => setSelection([...zaFashionCategories])}>
            <LockOpen size={16} aria-hidden="true" />{tr('Unlock All')}
          </button>
          <button type="button" className="secondary-button" disabled={disabled || !selection.length}
            onClick={() => setSelection([])}>{tr('Clear All')}</button>
          <button type="button" className="secondary-button" disabled={disabled || !dirty}
            onClick={() => setSelection(staged)}>
            <RotateCcw size={16} aria-hidden="true" />{tr('Reset Selections')}
          </button>
          <button type="button" className={remove && canUninstall ? 'danger-button' : 'primary-button'}
            disabled={disabled || !dirty || !changed || (remove && !canUninstall)} aria-busy={busy}
            onClick={() => remove ? onStageUninstall() : onStageInstall(selection)}>
            {remove && canUninstall ? <Trash2 size={16} aria-hidden="true" /> : <ClipboardCheck size={16} aria-hidden="true" />}
            {tr(remove && canUninstall ? 'Stage Uninstall' : 'Stage Selection')}
          </button>
          <span role="status">{tr('Selected')} {selection.length} / {zaFashionCategories.length}</span>
        </div>
        <p className="za-fashion-note">
          {tr(pendingAction
            ? dirty
              ? changed ? 'Stage this selection to replace the one in Changes.'
                : 'Discard the staged edit in Changes to keep the installed selection.'
              : 'Selection staged. Review and apply it in Changes.'
            : 'Select categories, then stage your selection. Clearing an installed category restores its normal requirements.')}
        </p>
      </EditorWorkspaceHeader>
      <EditorWorkspaceSection id="clothing" label={tr('Clothing')}
        summary={<span>{clothingCount} / {zaClothingTypes.length}</span>}
        modified={zaClothingTypes.some(id => selection.includes(id) !== installed.includes(id))}>
        <RecordEditorWorkspace id="za-fashion-clothing" className="za-fashion-clothing" initialSection="tops">
          <EditorWorkspaceHeader>
            <div className="form-actions">
              <button type="button" className="secondary-button compact-button" disabled={disabled || clothingCount === zaClothingTypes.length}
                onClick={() => toggle(zaClothingTypes, true)}>{tr('Unlock All Clothing')}</button>
              <button type="button" className="secondary-button compact-button" disabled={disabled || clothingCount === 0}
                onClick={() => toggle(zaClothingTypes, false)}>{tr('Clear Clothing')}</button>
            </div>
          </EditorWorkspaceHeader>
          {zaClothingTypes.map(category)}
        </RecordEditorWorkspace>
      </EditorWorkspaceSection>
      {zaSalonCategories.map(category)}
      {children}
    </RecordEditorWorkspace>
  );
}
