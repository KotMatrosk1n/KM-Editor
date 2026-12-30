/* SPDX-License-Identifier: GPL-3.0-only */
import { useEffect, useState } from 'react';
import { Check, LoaderCircle } from 'lucide-react';
import type { ProjectPaths } from '../../bridge/contracts';
import type { RestorationProjectBridgeApi } from '../../bridge/restorationProjectBridge';
import { ProjectBridgeError } from '../../bridge/projectBridgeError';
import type { KmErrorCode } from '../../errorCodes';
import { restorationFailureReason } from '../../supportRestoration';
import { usePublishCommonEditorDiagnostics } from '../../components/CommonEditorDiagnostics';
import { useLocalization } from '../../localization';

const missingFiles = new Map([
  ['missingPokemonCatalog', 'bin/pokemon/table/poke_resource_table.trpmcatalog'],
  ['missingPersonalTable', 'bin/pml/personal/personal_data_total.perbin'],
  ['missingTrinityDescriptor', 'arc/data.trpfd'],
  ['missingTrinityFileSystem', 'arc/data.trpfs']
]);

export function RestorationDonorStatus({ donor, path, support, paths, bridge, onPlaMoveReady }: {
  donor: 'ScarletViolet' | 'LegendsZA' | 'LegendsArceus' | 'LegendsArceusMoves'; path: string; support: string; paths: ProjectPaths; bridge: RestorationProjectBridgeApi;
  onPlaMoveReady?: (path: string | null) => void;
}) {
  const { t } = useLocalization();
  const key = JSON.stringify([donor, path.trim(), support.trim(), paths]);
  const [result, setResult] = useState<{ key: string; status: string; reason?: string | null; code?: KmErrorCode } | null>(null);
  const [retry, setRetry] = useState(0);
  const status = result?.key === key ? result.status : 'checking';
  const plaMoves = donor === 'LegendsArceusMoves';
  useEffect(() => {
    onPlaMoveReady?.(status === 'temporary' ? path.trim() : null);
  }, [onPlaMoveReady, path, status]);
  const reason = status === 'failed' ? result?.reason : null;
  const file = missingFiles.get(reason ?? '');
  const message = reason === 'missingCompressionLibrary' ? t('restoration.donorCache.missingSupport')
    : file ? t('restoration.donorCache.missingFile', { file }) : t('restoration.donorCache.failed');
  usePublishCommonEditorDiagnostics(!plaMoves && path.trim() && status === 'failed' ? [{
    domain: 'workflow.restoreMissingPokemon', field: reason ? 'restoration:' + reason : donor,
    severity: 'error', code: result?.code, message
  }] : []);
  useEffect(() => {
    if (!path.trim()) return;
    let canceled = false;
    const timer = window.setTimeout(async () => {
      try {
        const response = await bridge.inspectRestorationDonor({ paths, donor, donorRomFsPath: path.trim(), compressionSupportFolderPath: support.trim() || null });
        if (!canceled) setResult({ key, status: response.mode });
      } catch (error) {
        if (canceled) return;
        const failure = error instanceof ProjectBridgeError ? error : null;
        setResult({ key, status: 'failed', code: failure?.semanticCode ?? undefined,
          reason: restorationFailureReason(failure?.apiError.diagnostics[0]?.field) });
      }
    }, 700);
    return () => { canceled = true; window.clearTimeout(timer); };
    // The complete request identity is encoded in key.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, bridge, retry]);
  if (!path.trim()) return null;
  return <div className="restoration-donor-status" role="status">
    {status === 'checking' ? <LoaderCircle size={14} className="restoration-spin" aria-hidden="true" /> : status !== 'failed' ? <Check size={14} aria-hidden="true" /> : null}
    <span>{plaMoves ? t(status === 'checking' ? 'moveRestoration.plaChecking' : status === 'failed' ? 'moveRestoration.plaMissing' : 'moveRestoration.plaReady')
      : status === 'failed' ? message : t(`restoration.donorCache.${status}`)}</span>
    {status === 'failed' ? <button className="secondary-button" type="button" onClick={() => { setResult(null); setRetry(value => value + 1); }}>{t('restoration.refresh')}</button> : null}
  </div>;
}
