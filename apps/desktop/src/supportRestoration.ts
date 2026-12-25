/* SPDX-License-Identifier: GPL-3.0-only */

// Display names can come from edited game text. Only use registered labels and
// bounded numeric identities. Request IDs and job IDs are local lookup keys only.
const labels = new Set(typeof __KM_RESTORATION_NAMES__ === 'undefined' ? [] : __KM_RESTORATION_NAMES__);
labels.add('piplup-family');
const reasons = new Set([
  'accessDenied', 'directoryMissing', 'runtimeMissing', 'runtimeIncompatible', 'truncatedData', 'pathTooLong',
  'fileLocked', 'diskFull', 'ioError', 'invalidJson', 'numericOverflow', 'outOfMemory', 'invalidArgument',
  'unsupported', 'unexpected', 'missingTrinityDescriptor', 'missingTrinityFileSystem', 'missingPokemonCatalog',
  'missingPersonalTable', 'missingCompressionLibrary', 'missingArchiveEntry', 'fileMissing', 'preparationBusy',
  'preparationExpired', 'unsupportedTarget', 'sourceChanged', 'memoryLimit', 'fileSizeLimit', 'wrongEdition',
  'wrongProject', 'invalidArtifact', 'wrongDefinition', 'invalidGameplayIdentity', 'missingNativeResource',
  'invalidArchive', 'decompressionFailed', 'invalidData', 'unsupportedSource', 'invalidSourcePath',
  'missingArtifact', 'artifactChanged', 'unsupportedCampRig', 'missingVoiceBank', 'unavailableCry',
  'occupiedLearnset', 'occupiedDestination', 'evolutionTableFull', 'speciesNameMismatch', 'missingAnimation',
  'invalidState', 'invalidCustomization', 'invalidPokemonCatalog', 'unsupportedConversion',
  'outputLimit', 'outputBusy', 'outputOwnershipConflict', 'unsafeOutputPath', 'outputError', 'invalidProject',
  'invalidSelections', 'selectionChanged', 'installationChanged', 'preparationOutdated', 'removalNotOwned', 'invalidAssetUpdate'
]);

export function restorationFailureReason(field: unknown) {
  if (typeof field !== 'string' || field.length > 64 || !field.startsWith('restoration:')) return null;
  const reason = field.slice('restoration:'.length);
  return reasons.has(reason) ? reason : null;
}

function record(value: unknown): Record<string, unknown> {
  return value && typeof value === 'object' ? value as Record<string, unknown> : {};
}

function choice(value: unknown, allowed: readonly string[]) {
  return typeof value === 'string' && allowed.includes(value) ? value : null;
}

function source(value: unknown) {
  return choice(value, ['ScarletViolet', 'LegendsArceus', 'LegendsZA']);
}

function units(value: unknown) {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 0 && value <= 1_000_000 ? value : null;
}

function target(id: unknown, species: unknown, form: unknown, donor: unknown) {
  const sourceGame = source(donor);
  if (!sourceGame || typeof species !== 'number' || !Number.isInteger(species) || species < 1 || species > 1025
    || typeof form !== 'number' || !Number.isInteger(form) || form < 0 || form > 255) return [];
  const pokemon = typeof id === 'string' && labels.has(id) ? id : null;
  return [{ pokemon, species, form, sourceGame }];
}

type Targets = ReturnType<typeof target>;
const catalog = new Map<string, Targets>();
const jobs = new Map<string, Targets>();

function lookup(index: Map<string, Targets>, key: unknown) {
  return typeof key === 'string' ? index.get(key) ?? [] : [];
}

export function restorationRequest(command: string, request: Record<string, unknown>) {
  if (command === 'restoreMissingPokemon.donor.inspect') {
    const sourceGame = source(request.donor);
    return sourceGame ? { sourceGame } : {};
  }
  if (command === 'restoreMissingPokemon.preparation.get' || command === 'restoreMissingPokemon.preparation.cancel') {
    const restorationTargets = lookup(jobs, request.preparationId);
    return restorationTargets.length ? { restorationTargets } : {};
  }
  if (command !== 'restoreMissingPokemon.prepare' && command !== 'restoreMissingPokemon.stage') return {};
  const entries = Array.isArray(request.selections) ? request.selections : [request];
  const restorationTargets = entries.slice(0, 1020).flatMap(entry => lookup(catalog, record(entry).definitionId));
  return restorationTargets.length ? { restorationTargets } : {};
}

export function restorationResponse(command: string, result: Record<string, unknown>) {
  if (command && !command.startsWith('restoreMissingPokemon.')) return null;
  if (command === 'restoreMissingPokemon.load' || command === 'restoreMissingPokemon.stage') {
    const entries = record(result.workflow).entries;
    if (Array.isArray(entries)) {
      catalog.clear();
      for (const value of entries.slice(0, 1020)) {
        const entry = record(value);
        const id = entry.definitionId;
        if (typeof id !== 'string' || id.length > 64) continue;
        const identity = target(id, entry.speciesId, entry.form, entry.donor);
        if (identity.length) catalog.set(id, identity);
      }
    }
  }
  const job = record(result.preparation);
  const status = choice(job.status, ['preparing', 'prepared', 'failed', 'canceled']);
  if (!status) return null;
  const targets = Array.isArray(job.targets) ? job.targets.slice(0, 16).flatMap(item =>
    target(job.definitionId, record(item).species, record(item).form, job.donor)) : [];
  const restorationTargets = targets.length ? targets : lookup(catalog, job.definitionId);
  if (restorationTargets.length && typeof job.id === 'string' && job.id.length <= 64) {
    if (jobs.size >= 8 && !jobs.has(job.id)) jobs.delete(jobs.keys().next().value!);
    jobs.set(job.id, restorationTargets);
  }
  return {
    ...(restorationTargets.length ? { restorationTargets } : {}),
    restorationPreparation: {
      status,
      phase: choice(job.phase, ['sources', 'models', 'gameplay', 'voices', 'validation', 'saving', 'complete']),
      activity: choice(job.activity, ['reading', 'geometry', 'textures', 'animations', 'packing', 'gameplay', 'voices', 'validation']),
      cacheMode: choice(job.cacheMode, ['temporary', 'existing']),
      activeSpecies: restorationTargets.find(entry => entry.species === job.species)?.species ?? null,
      completedUnits: units(job.completedUnits),
      totalUnits: units(job.totalUnits)
    }
  };
}
