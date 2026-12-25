/* SPDX-License-Identifier: GPL-3.0-only */

import * as errorCodes from './errorCodes';
import { localizedDiagnosticCodes } from './diagnostics';
import { restorationFailureReason, restorationRequest, restorationResponse } from './supportRestoration';
import { moveRestorationFailure, moveRestorationRequest } from './supportMoveRestoration';

// Never infer a code from its shape. An arbitrary KM string can contain private data.
const knownCodes = new Set([...localizedDiagnosticCodes, ...Object.entries(errorCodes)
  .filter(([name]) => name.endsWith('Codes'))
  .flatMap(([, group]) => Object.values(group))]);

export function approvedCode(value: unknown): value is string {
  return typeof value === 'string' && knownCodes.has(value);
}

function record(value: unknown): Record<string, unknown> {
  return value && typeof value === 'object' ? value as Record<string, unknown> : {};
}

function choice(value: unknown, allowed: readonly string[]) {
  return typeof value === 'string' && allowed.includes(value) ? value : null;
}

const missionDomains = new Map([
  ['workflow.main-mission-35', 'mainMission35'],
  ['workflow.side-mission-96', 'sideMission96'],
  ['workflow.endgame-scenes', 'endgameScenes'],
  ['workflow.side-mission-103', 'sideMission103'],
  ['workflow.side-mission-104', 'sideMission104'],
  ['workflow.side-mission-111', 'sideMission111']
]);

// Review and Apply carry the staged session instead of a mission selector.
function missionForRequest(mission: unknown, edits: unknown) {
  if (mission !== undefined) return choice(mission, [...missionDomains.values()]);
  if (!Array.isArray(edits) || edits.length === 0 || edits.length > 128) return null;
  const domain = record(edits[0]).domain;
  return typeof domain === 'string' && edits.every(edit => record(edit).domain === domain)
    ? missionDomains.get(domain) ?? null : null;
}

export function requestContext(payload: unknown, command = '') {
  const request = record(payload);
  const paths = record(request.paths ?? record(request.scope).paths);
  const session = record(request.session);
  const game = choice(paths.selectedGame, ['sword', 'shield', 'scarlet', 'violet', 'za', 'pla']);
  const outputMode = choice(request.outputMode ?? record(session.authoringBinding).outputMode,
    ['standalone', 'trinityModManager', 'trinityBypass', 'zaRecomp']);
  const missionId = game === 'za' ? missionForRequest(request.missionId, session.pendingEdits) : null;
  return { game, outputMode, missionId, ...restorationRequest(command, request), ...moveRestorationRequest(command, request, game) };
}

// Only decode the bounded form conflict fields supplied by the restoration service.
// Messages, file paths and arbitrary diagnostic fields must stay out of exported reports.
function formConflict(field: unknown) {
  if (typeof field !== 'string' || field.length > 64) return null;
  const match = /^(personal|learnset|evolution|eggMoves|header):(missing|invalid|unverified|occupied|ownership|diverged):(\d{1,4}):(\d{1,3}):(\d{1,4}):(\d{1,4})$/.exec(field);
  if (!match) return null;
  const species = Number(match[3]);
  const form = Number(match[4]);
  const sourceRow = Number(match[5]);
  const destinationRow = Number(match[6]);
  if (species < 1 || species > 1025 || form > 255 || sourceRow > 4095 || destinationRow > 4095) return null;
  return { resource: match[1], reason: match[2], species, form, sourceRow, destinationRow };
}

export function inspectOperation(value: unknown, failed: boolean, command = '', game: string | null = null) {
  const found = new Set<string>();
  const seen = new Set<object>();
  let budget = 2048;
  let truncated = false;
  let errors = 0;
  let warnings = 0;
  let restorationConflict: ReturnType<typeof formConflict> = null;
  let restorationFailure: string | null = null;
  const moveFailures = new Map<string, NonNullable<ReturnType<typeof moveRestorationFailure>>>();
  let giftKind: string | null = null;
  let hitboxTarget: string | null = null;
  const result = record(value);
  const restoration = restorationResponse(command, result);
  const plan = record(result.changePlan);
  const canApply = typeof plan.canApply === 'boolean' ? plan.canApply : null;
  const transaction = record(record(result.applyResult).outputTransaction);
  const transactionOutcome = choice(transaction.outcome, ['committed', 'rolledBack', 'recoveryRequired']);
  if (approvedCode(transaction.outcomeCode)) found.add(transaction.outcomeCode);

  function visit(node: unknown, depth: number) {
    if (!node || typeof node !== 'object' || seen.has(node)) return;
    if (--budget < 0 || depth > 6) { truncated = true; return; }
    seen.add(node);
    if (Array.isArray(node)) {
      if (node.length > 128) truncated = true;
      for (const entry of node.slice(0, 128)) visit(entry, depth + 1);
      return;
    }
    const item = record(node);
    let duplicate = false;
    if (approvedCode(item.code)) {
      found.add(item.code);
      if (item.code.startsWith('KM-SWSH-RESTORATION-')) {
        restorationFailure ??= restorationFailureReason(item.field);
      }
      if (item.code.startsWith('KM-SWSH-MOVE-RESTORATION-')) {
        const failure = moveRestorationFailure(item.code, item.field, game);
        if (failure) {
          // The workflow and Stage response may contain the same diagnostics.
          const key = item.code + '/' + item.field + '/' + choice(item.severity, ['error', 'warning']);
          duplicate = moveFailures.has(key);
          moveFailures.set(key, failure);
          if (moveFailures.size > 16) truncated = true;
        }
      }
      if (item.code === 'KM-SWSH-RESTORATION-FORM-CONFLICT') {
        restorationConflict ??= formConflict(item.field);
      }
      if (item.code.startsWith('KM-ZA-MYSTERY-GIFT-')) {
        giftKind ??= choice(item.field, ['builtInEvent', 'customGift', 'mixed']);
      }
      if (item.code.startsWith('KM-ZA-MOVES-HITBOX-')) {
        hitboxTarget ??= choice(item.field, ['timeline', 'bullet']);
      }
    }
    if (!duplicate && item.severity === 'error') errors++;
    if (!duplicate && item.severity === 'warning') warnings++;
    for (const key of ['apiError', 'error', 'diagnostics', 'preparation', 'health', 'status', 'workflow', 'payload', 'changePlan', 'applyResult']) {
      visit(item[key], depth + 1);
    }
  }
  visit(value, 0);
  const blocked = errors > 0 || restoration?.restorationPreparation.status === 'failed' || canApply === false || result.isValid === false
    || transactionOutcome === 'rolledBack' || transactionOutcome === 'recoveryRequired';
  const operationOutcome = blocked ? 'failure' : failed || truncated ? 'unknown' : warnings ? 'warning' : 'success';
  return {
    bridgeOutcome: failed ? 'failure' : 'success', operationOutcome,
    errors, warnings, canApply, transactionOutcome, giftKind, hitboxTarget,
    ...restoration,
    ...(restorationFailure ? { restorationFailure } : {}),
    ...(moveFailures.size ? { moveRestorationFailures: [...moveFailures.values()].slice(0, 16) } : {}),
    ...(restorationConflict ? { restorationConflict } : {}),
    codes: [...found], diagnosticsTruncated: Boolean(truncated)
  } as const;
}
