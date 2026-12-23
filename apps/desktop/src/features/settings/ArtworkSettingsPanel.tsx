/* SPDX-License-Identifier: GPL-3.0-only */
import { usePublishCommonEditorError } from '../../components/CommonEditorDiagnostics';

import { Channel, convertFileSrc, invoke, isTauri } from '@tauri-apps/api/core';
import { Download, Image, RefreshCw } from 'lucide-react';
import { useEffect, useSyncExternalStore } from 'react';
import { LoadingProgress } from '../../components/LoadingProgress';
import { Metric } from '../../components/workflowPanels';
import { useLocalization } from '../../localization';
import { formatByteSize } from '../../utils/formatByteSize';

const listeners = new Set<() => void>();
type ArtworkProgress = { downloadedBytes: number; totalBytes: number };
type ArtworkSyncResult = {
  downloaded: number;
  pendingBytes: number;
  installedVersion: string | null;
  availableVersion: string | null;
  failed: boolean;
};
type ArtworkStatus =
  | { kind: 'idle' | 'current' | 'updated' }
  | { kind: 'checking' | 'failed'; installing: boolean }
  | { kind: 'available'; pendingBytes: number; version: string }
  | { kind: 'downloading'; progress: ArtworkProgress };
let snapshot: { revision: number; status: ArtworkStatus; installedVersion: string | null } = {
  revision: 0,
  status: { kind: 'idle' },
  installedVersion: null
};
let operation: Promise<void> | undefined;

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}

function getSnapshot() {
  return snapshot;
}

function getRevision() {
  return snapshot.revision;
}

function publish(status: ArtworkStatus, refreshImages = false, installedVersion = snapshot.installedVersion) {
  snapshot = { revision: snapshot.revision + Number(refreshImages), status, installedVersion };
  listeners.forEach((listener) => listener());
}

function synchronize(mode: 'automatic' | 'check' | 'install') {
  if (!usesArtworkCache || operation) return;
  const installing = mode !== 'check';
  publish({ kind: 'checking', installing });
  const progress = new Channel<ArtworkProgress>((update) => {
    if (operation === request) publish({ kind: 'downloading', progress: update });
  });
  const request = invoke<ArtworkSyncResult>('sync_artwork', {
    onlyAfterUpdate: mode === 'automatic',
    checkOnly: !installing,
    progress
  })
    .then(({ downloaded, pendingBytes, installedVersion, availableVersion, failed }) => {
      if (failed) publish({ kind: 'failed', installing }, installing, installedVersion);
      else if (availableVersion) publish({ kind: 'available', pendingBytes, version: availableVersion }, false, installedVersion);
      else publish({ kind: downloaded ? 'updated' : 'current' }, downloaded > 0, installedVersion);
    })
    .catch(() => publish({ kind: 'failed', installing }, installing))
    .finally(() => { operation = undefined; });
  operation = request;
}

export const usesArtworkCache = !import.meta.env.DEV && isTauri();

export function useInitialArtworkSync() {
  useEffect(() => { synchronize('automatic'); }, []);
}

export function useArtworkRevision() {
  return useSyncExternalStore(subscribe, getRevision);
}

export function artworkUrl(path: string, revision: number) {
  if (usesArtworkCache) {
    const prefix = convertFileSrc('', 'km-artwork');
    return prefix + path.split('/').map(encodeURIComponent).join('/') + '?revision=' + revision;
  }
  return import.meta.env.BASE_URL + 'sprites/' + path;
}

export function ArtworkSettingsPanel() {
  const { t, formatLocale, translateLiteral } = useLocalization();
  const { status, installedVersion } = useSyncExternalStore(subscribe, getSnapshot);
  usePublishCommonEditorError({
    domain: 'settings.artwork',
    message: usesArtworkCache && status.kind === 'failed' ? t('settings.artwork.failed') : null
  });
  if (!usesArtworkCache) return null;

  const { kind } = status;
  const busy = kind === 'checking' || kind === 'downloading';
  const installing = kind === 'available' || kind === 'downloading' ||
    ((kind === 'checking' || kind === 'failed') && status.installing);
  const buttonLabel = busy ? translateLiteral(kind === 'checking' ? 'Checking' : 'Downloading') :
    t(installing ? 'settings.artwork.install' : 'settings.artwork.check');
  const ActionIcon = installing ? Download : RefreshCw;
  const statusStyle = kind === 'failed' ? 'error' : kind === 'available' ? 'available' : 'upToDate';
  const progress = kind === 'downloading' ? status.progress : undefined;

  return (
    <section aria-labelledby="artwork-settings-heading" className="settings-subsection">
      <div className="settings-subsection-heading">
        <Image aria-hidden="true" size={18} />
        <div>
          <h3 id="artwork-settings-heading">{t('settings.artwork.title')}</h3>
          <p>{t('settings.artwork.description')}</p>
        </div>
      </div>
      <div className="settings-summary">
        <Metric label="Installed version" value={installedVersion ?? 'Unknown'} valueIsRaw={installedVersion !== null} />
        <button className="primary-button" type="button" disabled={busy}
          onClick={() => synchronize(installing ? 'install' : 'check')}>
          <ActionIcon aria-hidden="true" size={18} />
          <span>{buttonLabel}</span>
        </button>
        {!busy && kind !== 'idle' ? (
          <p className={`update-status update-status-${statusStyle}`} role={kind === 'failed' ? 'alert' : 'status'}>
            {kind === 'available'
              ? t('settings.artwork.available', {
                version: status.version, size: formatByteSize(status.pendingBytes, formatLocale)
              })
              : t(`settings.artwork.${kind}`)}
          </p>
        ) : null}
      </div>
      {busy ? (
        <LoadingProgress className="is-compact"
          label={t(progress ? 'settings.artwork.downloading' : 'settings.artwork.checking')}
          completed={progress?.downloadedBytes} total={progress?.totalBytes}
          countLabel={progress
            ? `${formatByteSize(progress.downloadedBytes, formatLocale)} / ${formatByteSize(progress.totalBytes, formatLocale)}`
            : undefined} />
      ) : null}
    </section>
  );
}
