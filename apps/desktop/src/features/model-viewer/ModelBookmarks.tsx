/* SPDX-License-Identifier: GPL-3.0-only */
import { PublishedInlineEditorError } from '../../components/CommonEditorDiagnostics';
import { useEffect, useState } from 'react';
import { Plus, X } from 'lucide-react';
import { useLocalization } from '../../localization';
import { ModelToolButton } from './ModelToolButton';

type Item<T> = { name: string; value: T };

export function useModelBookmarks<T>(scope = '', enabled = true) {
  const [groups, setGroups] = useState(() => new Map<string, Item<T>[]>());
  useEffect(() => {
    if (!enabled) setGroups(new Map());
  }, [enabled]);
  const items = groups.get(scope) ?? [];
  const update = (change: (previous: Item<T>[]) => Item<T>[]) => {
    setGroups(previous => new Map(previous).set(scope, change(previous.get(scope) ?? [])));
  };
  return { items, update };
}

export function ModelBookmarks<T>({ label, items, update, capture, apply, describe, available, disabled }: {
  label: string;
  items: Item<T>[];
  update: (change: (previous: Item<T>[]) => Item<T>[]) => void;
  capture: () => T | Promise<T>;
  apply: (value: T) => void | Promise<void>;
  describe?: (value: T) => string;
  available?: (value: T) => boolean;
  disabled?: boolean;
}) {
  const { t } = useLocalization();
  const [text, setText] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(false);
  const name = text.trim();
  const duplicate = items.some(item => item.name === name);
  const run = async (action: () => Promise<void> | void) => {
    setBusy(true);
    setError(false);
    try { await action(); }
    catch { setError(true); }
    finally { setBusy(false); }
  };
  const save = () => {
    if (busy || disabled || !name || duplicate) return;
    void run(async () => {
      const value = await capture();
      update(previous => [...previous, { name, value }]);
      setText('');
    });
  };
  return <div className="model-bookmarks" role="group" aria-label={label}>
    <div className="model-bookmarks__entry">
      <input aria-label={label} placeholder={label} title={t('modelWorkspace.saveHint')}
        aria-description={t('modelWorkspace.saveHint')} maxLength={48} value={text} disabled={busy}
        onChange={event => setText(event.target.value)}
        onKeyDown={event => { if (event.key === 'Enter' && !event.nativeEvent.isComposing) { event.preventDefault(); save(); } }} />
      <ModelToolButton icon={Plus} label={t('modelWorkspace.saveView')} disabled={busy || disabled || !name || duplicate} onClick={save} />
    </div>
    {items.map(item => <div key={item.name} className="model-bookmarks__item">
      <button type="button" title={item.name} disabled={busy || (available && !available(item.value))}
        onClick={() => void run(() => apply(item.value))} data-localization-ignore="true">
        {describe ? <small>{describe(item.value)}</small> : null}{item.name}
      </button>
      <ModelToolButton icon={X} label={t('modelWorkspace.deleteView', { name: item.name })} disabled={busy}
        onClick={() => update(previous => previous.filter(other => other !== item))} />
    </div>)}
    {duplicate ? <small role="status">{t('modelWorkspace.duplicateName')}</small> : null}
    {error ? <PublishedInlineEditorError as="small" domain="workflow.modelViewer" message={t('modelWorkspace.viewFailed')} /> : null}
  </div>;
}
