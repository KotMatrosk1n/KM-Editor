/* SPDX-License-Identifier: GPL-3.0-only */

import { invoke, isTauri } from '@tauri-apps/api/core';
import { kmCommandNameValues, type KmCommandName } from './bridge/contracts';
import { supportDiagnosticSnapshotSchema } from './bridge/supportDiagnosticContracts';
import { approvedCode, inspectOperation, requestContext } from './supportOperations';
import { moveRestorationChanges } from './supportMoveRestoration';
import tauriConfig from '../src-tauri/tauri.conf.json';
import { collectSupportInventory, observeInventoryScope } from './supportInventory';

type Observation = { id: number; requestId: string; command: KmCommandName; context: ReturnType<typeof requestContext>; started: number; elapsedMs: number | null; outcome: 'pending' | 'success' | 'failure' | 'unknown'; detail?: ReturnType<typeof inspectOperation> };
const requests: Observation[] = [];
function lastMoveFailure() {
  return requests.slice().reverse().find(entry => entry.outcome === 'failure'
    && (entry.command === 'moveRestoration.stage'
      || (entry.context.moveRestorationTargets?.length && entry.detail?.moveRestorationFailures?.length)));
}
const attempts: ReturnType<typeof supportDiagnosticSnapshotSchema.parse>['attempts'] = [];
let nextId = 0;
let omittedRequests = 0;
let backend: { version: string; commit: string | null } | null = null;
let backendStatus = 'not-observed';
const codes = new Set<string>();
const cacheSnapshots = new Map<string, Record<string, unknown>>();
const sessionCommands = new Map<KmCommandName, { success: number; failure: number; unknown: number }>();
const safeCount = (value: unknown) => typeof value === 'number' && Number.isSafeInteger(value) && value >= 0 ? value : null;
let diagnosticCodesTruncated = false;

export function observeBridgeStart(command: KmCommandName, requestId: string, payload?: unknown): number {
  const id = ++nextId;
  if (!kmCommandNameValues.includes(command)) return id;
  observeInventoryScope(payload);
  if (requests.length === 64) {
    // A retry can produce more than 64 successful polls. Retain the most recent
    // failed restoration alongside the retry without increasing the report limit.
    const lastFailure = requests.slice().reverse().find(entry => entry.outcome === 'failure'
      && (entry.command === 'restoreMissingPokemon.prepare' || entry.command === 'restoreMissingPokemon.preparation.get'
        || entry.command === 'restoreMissingPokemon.stage'));
    const moveFailure = lastMoveFailure();
    const moveLoad = requests.slice().reverse().find(entry => entry.outcome === 'failure' && entry.command === 'moveRestoration.load');
    const completed = requests.findIndex((entry) => entry.outcome !== 'pending'
      && entry !== lastFailure && entry !== moveFailure && entry !== moveLoad);
    if (completed < 0) { omittedRequests++; return id; }
    requests.splice(completed, 1);
    omittedRequests++;
  }
  requests.push({ id, requestId, command, context: requestContext(payload, command), started: performance.now(), elapsedMs: null, outcome: 'pending' });
  return id;
}

export function observeBridgeFinish(id: number, failed: boolean, value: unknown): void {
  const observation = requests.find((entry) => entry.id === id);
  const detail = inspectOperation(value, failed, observation?.command, observation?.context.game);
  detail.codes.forEach(observeDiagnosticCode);
  if (observation && observation.outcome === 'pending') {
    const context = observation.context;
    if (observation.command === 'moveRestoration.stage' && context.moveRestorationTargets) {
      context.moveRestorationTargets = moveRestorationChanges(context.moveRestorationTargets, value, context.game);
    }
    const counts = sessionCommands.get(observation.command) ?? { success: 0, failure: 0, unknown: 0 };
    observation.outcome = failed || detail.operationOutcome === 'failure' ? 'failure'
      : detail.operationOutcome === 'unknown' ? 'unknown' : 'success';
    counts[observation.outcome]++;
    sessionCommands.set(observation.command, counts);
    observation.elapsedMs = Math.max(0, Math.round(performance.now() - observation.started));
    observation.detail = { ...detail, codes: detail.codes.slice(0, 32),
      diagnosticsTruncated: detail.diagnosticsTruncated || detail.codes.length > 32 };
    if (!failed && /^(?:sv|swsh|za|pla)Cache\./.test(observation.command)) {
      const status = value && typeof value === 'object' ? (value as Record<string, unknown>).status : null;
      if (status && typeof status === 'object') {
        const source = status as Record<string, unknown>;
        const settings = source.settings && typeof source.settings === 'object' ? source.settings as Record<string, unknown> : {};
        const phases = ['Minimal mode', 'Cache ready', 'Checking cache', 'Caching Trinity payloads', 'Indexing Trinity files', 'Preparing cache', 'Ready to cache'];
        cacheSnapshots.set(observation.command.split('.')[0], {
          request: id,
          phase: typeof source.phase === 'string' && phases.includes(source.phase) ? source.phase : 'unknown',
          mode: ['minimal', 'balanced', 'performance'].includes(settings.mode as string) ? settings.mode : 'unknown',
          cacheSizeBytes: safeCount(source.cacheSizeBytes), maxCacheSizeBytes: safeCount(settings.maxCacheSizeBytes),
          warmupCompleted: safeCount(source.warmupCompleted), warmupTotal: safeCount(source.warmupTotal)
        });
      }
    }
  }
}

export function observeDiagnosticCode(code: unknown): void {
  if (!approvedCode(code) || codes.has(code)) return;
  if (codes.size < 64) codes.add(code);
  else diagnosticCodesTruncated = true;
}

export function observeBridgeResponse(value: unknown): void {
  const result = supportDiagnosticSnapshotSchema.safeParse(value && typeof value === 'object'
    ? (value as Record<string, unknown>).supportDiagnostics : undefined);
  if (!result.success) { if (!backend) backendStatus = 'unavailable-or-incompatible'; return; }
  backendStatus = 'available';
  backend = { version: result.data.backendVersion, commit: result.data.backendCommit };
  for (const entry of result.data.attempts) {
    if (!attempts.some((prior) => JSON.stringify(prior) === JSON.stringify(entry))) attempts.push(entry);
  }
  while (attempts.length > 8) {
    const success = attempts.findIndex((entry) => entry.outcome === 'success');
    attempts.splice(success < 0 ? 0 : success, 1);
  }
}

function safeNative(value: unknown) {
  if (!value || typeof value !== 'object') return null;
  const source = value as Record<string, unknown>;
  const version = typeof source.version === 'string' && /^\d+(?:\.\d+){1,3}$/.test(source.version) ? source.version : null;
  const commit = typeof source.commit === 'string' && /^[a-f0-9]{40}$/.test(source.commit) ? source.commit : null;
  const phases = new Set(['request-started', 'request-scheduled', 'permit-wait-started', 'permit-acquired', 'execution-started', 'process-admission-wait-started', 'process-admission-acquired', 'process-io-wait-started', 'process-io-acquired', 'response-read-finished', 'execution-finished', 'request-finished', 'response-restarted', 'transport-step']);
  const nativeRequests = Array.isArray(source.requests) ? source.requests.slice(-64).flatMap((raw: unknown) => {
    if (!raw || typeof raw !== 'object') return [];
    const entry = raw as Record<string, unknown>;
    const local = requests.find((request) => request.requestId === entry.requestId);
    if (!local) return [];
    return [{ request: local.id, phase: typeof entry.phase === 'string' && phases.has(entry.phase) ? entry.phase : 'unknown',
      phaseAtElapsedMs: safeCount(entry.elapsedMs), queueMs: safeCount(entry.queueMs), executionMs: safeCount(entry.executionMs), attempt: safeCount(entry.attempt) }];
  }) : [];
  return { version, commit, modified: source.modified === 'true' ? true : source.modified === 'false' ? false : null,
    requests: nativeRequests, requestsAvailable: Array.isArray(source.requests) };
}

// These failures are detected by the editor after a valid bridge response.
const stageCommands = new Map<string, KmCommandName>([
  ['KM-ZA-MAIN-MISSION-20-STAGE-RESPONSE', 'main-mission-20.fields.stage'],
  ['KM-ZA-SIDE-MISSION-70-STAGE-RESPONSE', 'side-mission-70.fields.stage'],
  ['KM-ZA-MISSION-POKEMON-STAGE-RESPONSE', 'mission-pokemon.fields.stage'],
  ['KM-ZA-TITLE-CARD-STAGE-RESPONSE', 'title-card.fields.stage'],
  ['KM-ZA-MYSTERY-GIFT-STAGE-RESPONSE', 'customGifts.stage']
]);

export async function createBugReport(selected: readonly unknown[] = []): Promise<string> {
  // This command reads an in-memory native snapshot and bypasses the managed queue.
  // The local report remains usable if the native layer is absent or unresponsive.
  let timer: ReturnType<typeof setTimeout> | undefined;
  let native = null;
  const inventoryPromise = collectSupportInventory();
  try {
    native = safeNative(await Promise.race([
      invoke<unknown>('get_support_diagnostics'),
      new Promise<null>((resolve) => { timer = setTimeout(() => resolve(null), 1000); })
    ]));
  } catch { /* Explicitly unavailable below. Never include exception text. */ }
  finally { clearTimeout(timer); }
  const inventory = await inventoryPromise;
  const requested = [...new Set(selected.filter(approvedCode))];
  const selectedDiagnostics = requested.slice(0, 8).map((code) => {
    const matches = requests.filter((entry) => entry.detail?.codes.includes(code));
    const commands = new Set(matches.map(match => match.command));
    const command = commands.size === 1 ? matches[0]!.command : stageCommands.get(code) ?? null;
    return { code, command, request: matches.length === 1 ? matches[0]!.id : null };
  });
  const combined = [...new Set([...requested, ...codes])];
  // A stage request can contain the entire catalog. Keep every selection in the latest
  // failed batch and bound the history to stay within the native report size limit.
  const failedBatch = requests.slice().reverse().find(entry => entry.command === 'restoreMissingPokemon.stage'
    && entry.outcome === 'failure' && entry.context.restorationTargets?.length);
  const failedMoves = lastMoveFailure();
  const report = {
    schemaVersion: 2, privacy: 'allowlisted-session-data',
    frontend: { version: tauriConfig.version, commit: __KM_BUILD_COMMIT__, modified: __KM_BUILD_MODIFIED__ },
    native: native ?? { status: 'unavailable' },
    backend: { status: backendStatus, ...backend },
    diagnosticCodes: combined.slice(0, 64), diagnosticCodesTruncated: diagnosticCodesTruncated || combined.length > 64,
    selectedDiagnostics, selectedDiagnosticsTruncated: requested.length > selectedDiagnostics.length,
    outputAttempts: attempts,
    caches: Object.fromEntries(cacheSnapshots),
    inventory, omittedRequests,
    sessionCommands: [...sessionCommands].sort(([a], [b]) => a.localeCompare(b)).map(([command, counts]) => ({ command, ...counts })),
    requests: requests.map(({ id, command, context, started, elapsedMs, outcome, detail }) => ({
      request: id, command, ...context,
      ...(failedMoves?.id !== id && context.moveRestorationTargets && context.moveRestorationTargets.length > 16 ? {
        moveRestorationTargets: context.moveRestorationTargets.slice(0, 16),
        moveSelectionsOmitted: context.moveRestorationTargets.length - 16
      } : {}),
      ...(failedBatch?.id !== id && context.restorationTargets && context.restorationTargets.length > 16 ? {
        restorationTargets: context.restorationTargets.slice(0, 16),
        restorationSelectionsOmitted: context.restorationTargets.length - 16
      } : {}),
      elapsedMs: elapsedMs ?? Math.max(0, Math.round(performance.now() - started)), outcome,
      ...(detail ?? { bridgeOutcome: 'pending', operationOutcome: 'unknown', codes: [] })
    }))
  };
  return JSON.stringify(report, null, 2);
}

export async function saveBugReport(report: string): Promise<string | null> {
  if (isTauri()) {
    return await invoke<string>('save_support_report', { report });
  }
  const url = URL.createObjectURL(new Blob([report], { type: 'application/json' }));
  try {
    const link = document.createElement('a');
    link.href = url;
    link.download = 'KMEditor-bug-report.json';
    link.click();
  } finally { setTimeout(() => URL.revokeObjectURL(url), 1000); }
  return null;
}

export async function openBugReport(fileName: string): Promise<void> {
  await invoke('open_support_report', { fileName });
}
