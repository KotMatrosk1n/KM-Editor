/* SPDX-License-Identifier: GPL-3.0-only */

import type { ApiDiagnostic } from './bridge/contracts';
import { featureDiagnosticKeys } from './featureDiagnosticKeys';
import { projectBridgeErrorCodes } from './errorCodes';

const projectSetupConfirmationCodes: ReadonlySet<string> = new Set([
  projectBridgeErrorCodes.projectRomFsVerified,
  projectBridgeErrorCodes.projectExeFsVerified,
  projectBridgeErrorCodes.projectOutputVerified
]);

export function isProjectSetupConfirmation(diagnostic: ApiDiagnostic) {
  if (diagnostic.domain !== 'project' || diagnostic.severity !== 'info') return false;
  if (diagnostic.code) return projectSetupConfirmationCodes.has(diagnostic.code);

  // Retained diagnostics from earlier versions have no semantic code.
  return /^Base RomFS contains the Trinity archive required for .+\.$/u.test(diagnostic.message)
    || /^Base ExeFS matches selected .+ title id 0x[0-9A-Fa-f]{16}\.$/u.test(diagnostic.message)
    || /^Output root folder matches selected .+ title id 0x[0-9A-Fa-f]{16}\.$/u.test(diagnostic.message);
}

type DiagnosticTranslator = (literal: string) => string;
type DiagnosticKeyTranslator = (key: string) => string;

const identityTranslator: DiagnosticTranslator = (literal) => literal;

const reviewDiagnosticLocalizationKeys: Readonly<Record<string, string>> = {
  'KM-BRIDGE-DATA-TRUNCATED': 'diagnostics.condition.dataTruncated',
  'KM-BRIDGE-STORED-JSON-INVALID': 'diagnostics.condition.storedJsonInvalid',
  'KM-BRIDGE-RESOURCE-BUSY': 'diagnostics.condition.resourceBusy',
  'KM-BRIDGE-STORAGE-FULL': 'diagnostics.condition.storageFull',
  'KM-BRIDGE-PATH-TOO-LONG': 'diagnostics.condition.pathTooLong',

  'KM-BRIDGE-ACCESS-DENIED': 'diagnostics.review.accessDenied',
  'KM-BRIDGE-RESOURCE-MISSING': 'diagnostics.review.resourceMissing',
  'KM-BRIDGE-DATA-INVALID': 'diagnostics.review.dataInvalid',
  'KM-BRIDGE-DATA-LAYOUT-INVALID': 'diagnostics.review.dataLayoutInvalid',
  'KM-BRIDGE-SUPPORT-RUNTIME-UNAVAILABLE': 'diagnostics.review.runtimeUnavailable',
  'KM-BRIDGE-IO-FAILED': 'diagnostics.review.ioFailed',
  'KM-BRIDGE-INTERNAL-FAILURE': 'diagnostics.review.internalFailure'
};

const diagnosticLocalizationKeys: Readonly<Record<string, string>> = {
  ...featureDiagnosticKeys,
  'KM-SWSH-POKE-JOBS-SOURCE-INVALID': 'pokeJobs.diagnostic.source',
  'KM-SWSH-Y-COMM-SOURCE-INVALID': 'yComm.diagnostic.source',
  'KM-SWSH-CUSTOM-GIFTS-SOURCE-INVALID': 'customGifts.diagnostic.source',
  'KM-SWSH-CUSTOM-GIFTS-MODULE-CONFLICT': 'customGifts.diagnostic.moduleConflict',
  'KM-SWSH-CUSTOM-GIFTS-PRESENTATION-INVALID': 'customGifts.diagnostic.presentation',
  'KM-SWSH-CUSTOM-GIFTS-CATALOG-INVALID': 'customGifts.diagnostic.catalog',
  'KM-SWSH-CUSTOM-GIFTS-MOVES-INVALID': 'customGifts.diagnostic.moves',
  'KM-SWSH-CUSTOM-GIFTS-CATALOG-RECOVERED': 'customGifts.diagnostic.recovered',
  'KM-SWSH-CUSTOM-GIFTS-SESSION-INVALID': 'customGifts.diagnostic.session',
  'KM-SWSH-CUSTOM-GIFTS-PLAN-STALE': 'customGifts.diagnostic.stale',
  'KM-SWSH-CUSTOM-GIFTS-APPLY-FAILED': 'customGifts.diagnostic.apply',
  'KM-SWSH-POKE-JOBS-SESSION-INVALID': 'pokeJobs.diagnostic.session',
  'KM-SWSH-Y-COMM-SESSION-INVALID': 'yComm.diagnostic.session',
  'KM-SWSH-POKE-JOBS-PLAN-STALE': 'pokeJobs.diagnostic.stale',
  'KM-SWSH-Y-COMM-PLAN-STALE': 'yComm.diagnostic.stale',
  'KM-SWSH-POKE-JOBS-APPLY-FAILED': 'pokeJobs.diagnostic.apply',
  'KM-SWSH-Y-COMM-APPLY-FAILED': 'yComm.diagnostic.apply',
  'KM-SWSH-POKEMON-HELD-ITEMS-INVALID': 'pokemon.heldItems.invalid',
  'KM-SWSH-POKEMON-HELD-ITEMS-REPAIR-STAGED': 'pokemon.heldItems.repairStaged',
  'KM-SWSH-POKEMON-HELD-ITEMS-REPAIR-FAILED': 'pokemon.heldItems.repairFailed',
  'KM-CATEGORIES-LOAD-FAILED': 'categories.error.load',
  'KM-CATEGORIES-STORED-LAYOUT-INVALID': 'categories.error.invalid',
  'KM-CATEGORIES-VERSION-UNSUPPORTED': 'categories.error.version',
  'KM-CATEGORIES-SAVE-FAILED': 'categories.error.save',
  'KM-CATEGORIES-NAME-INVALID': 'categories.error.name',
  'KM-CATEGORIES-LOCKED': 'categories.error.locked',
  'KM-CATEGORIES-TARGET-STALE': 'categories.error.stale',

  'KM-DUMP-YAML-SYNTAX': 'dumpImporter.yaml.syntax',
  'KM-DUMP-YAML-DUPLICATE': 'dumpImporter.yaml.duplicate',
  'KM-DUMP-YAML-SOURCE': 'dumpImporter.yaml.source',
  'KM-DUMP-YAML-CATEGORY': 'dumpImporter.yaml.category',
  'KM-DUMP-YAML-HEADER': 'dumpImporter.yaml.header',
  'KM-DUMP-YAML-RECORD': 'dumpImporter.yaml.record',
  'KM-DUMP-YAML-FIELD': 'dumpImporter.yaml.field',
  'KM-DUMP-YAML-VALUE': 'dumpImporter.yaml.value',
  'KM-DUMP-YAML-READONLY': 'dumpImporter.yaml.readonly',
  'KM-DUMP-YAML-STALE': 'dumpImporter.yaml.stale',
  'KM-DUMP-YAML-EDITOR-REJECTED': 'dumpImporter.yaml.editorRejected',
  'KM-SV-TRAINER-PARTNER-SOURCE-INVALID': 'trainers.partner.sourceInvalid',
  'KM-SV-TRAINER-PARTNER-IDENTITY-UNSUPPORTED': 'trainers.partner.identityUnsupported',
  'KM-SV-TRAINER-PARTNER-TERA-UNSUPPORTED': 'trainers.partner.teraUnsupported',
  'KM-SV-TRAINER-PARTNER-SYNC': 'trainers.partner.sync',
  'KM-SV-TITAN-SWAPPER-SOURCE-STALE': 'titanSwapper.sourceStale',
  'KM-SV-TITAN-SWAPPER-SOURCE-UNAVAILABLE': 'titanSwapper.sourceUnavailable',
  'KM-SV-TITAN-SWAPPER-OUTPUT-FAILED': 'titanSwapper.outputFailed',
  'KM-SV-TITAN-SWAPPER-EDIT-INVALID': 'titanSwapper.invalid',
  'KM-SV-MOVES-TERA-BLAST-UNAVAILABLE': 'moves.teraBlast.unavailable',
  'KM-SV-TITAN-RECOVERY-PLANNED': 'titanRecovery.planned',
  'KM-SV-TITAN-RECOVERY-SOURCE-INVALID': 'titanRecovery.source',
  'KM-SV-TITAN-RECOVERY-UNSUPPORTED': 'titanRecovery.unsupported',
  'KM-SV-TITAN-RECOVERY-STALE': 'titanRecovery.stale',
  'KM-SV-TITAN-RECOVERY-APPLY-FAILED': 'titanRecovery.apply',
  'KM-SWSH-RESTORATION-SOURCE-UNAVAILABLE': 'restoration.diagnostic.source',
  'KM-SWSH-RESTORATION-CONFLICT': 'restoration.diagnostic.conflict',
  'KM-SWSH-RESTORATION-FORM-CONFLICT': 'restoration.diagnostic.formConflict',
  'KM-SWSH-RESTORATION-SESSION-INVALID': 'restoration.diagnostic.session',
  'KM-SWSH-RESTORATION-REFERENCE': 'restoration.diagnostic.reference',
  'KM-SWSH-RESTORATION-PREPARED-STALE': 'restoration.diagnostic.stale',
  'KM-SWSH-TREES-SOURCE-INVALID': 'shakingTrees.diagnostic.SourceInvalid',
  'KM-SWSH-TREES-VALUES-INVALID': 'shakingTrees.diagnostic.ValuesInvalid',
  'KM-SWSH-TREES-CONFLICT': 'shakingTrees.diagnostic.Conflict',
  'KM-SWSH-TREES-SESSION-INVALID': 'shakingTrees.diagnostic.SessionInvalid',
  'KM-SWSH-TREES-PLAN-STALE': 'shakingTrees.diagnostic.PlanStale',
  'KM-SWSH-TREES-APPLY-FAILED': 'shakingTrees.diagnostic.ApplyFailed',
  'KM-SWSH-HELD-ITEM-SOURCE-INVALID': 'heldItemChance.diagnostic.source',
  'KM-SWSH-GAME-OPTIONS-SOURCE-INVALID': 'gameOptions.diagnostic.source',
  'KM-SWSH-HYPER-TRAINING-ITEMS-INVALID': 'hyperTraining.itemsDiagnostic',
  'KM-SWSH-OBEDIENCE-SOURCE-INVALID': 'obedience.diagnostic.source',
  'KM-SWSH-HELD-ITEM-RATES-INVALID': 'heldItemChance.diagnostic.rates',
  'KM-SWSH-GAME-OPTIONS-SELECTIONS-INVALID': 'gameOptions.diagnostic.selections',
  'KM-SWSH-OBEDIENCE-SELECTIONS-INVALID': 'obedience.diagnostic.selections',
  'KM-SWSH-HELD-ITEM-SESSION-INVALID': 'heldItemChance.diagnostic.session',
  'KM-SWSH-GAME-OPTIONS-SESSION-INVALID': 'gameOptions.diagnostic.session',
  'KM-SWSH-OBEDIENCE-SESSION-INVALID': 'obedience.diagnostic.session',
  'KM-SWSH-HELD-ITEM-PLAN-STALE': 'heldItemChance.diagnostic.stale',
  'KM-SWSH-GAME-OPTIONS-PLAN-STALE': 'gameOptions.diagnostic.stale',
  'KM-SWSH-OBEDIENCE-PLAN-STALE': 'obedience.diagnostic.stale',
  'KM-SWSH-HELD-ITEM-APPLY-FAILED': 'heldItemChance.diagnostic.apply',
  'KM-SWSH-GAME-OPTIONS-APPLY-FAILED': 'gameOptions.diagnostic.apply',
  'KM-SWSH-OBEDIENCE-APPLY-FAILED': 'obedience.diagnostic.apply',
  'KM-SWSH-MARNIE-SOURCE-INVALID': 'marnieBoosts.diagnostic.source',
  'KM-SWSH-DYNAMIC-GYM-SOURCE-INVALID': 'dynamicGymLeaders.diagnostic.source',
  'KM-SWSH-POKEMON-FOLLOWERS-SOURCE-INVALID': 'pokemonFollowers.diagnostic.source',
  'KM-SWSH-MOVE-RESTORATION-CONFLICT': 'moveRestoration.conflict',
  'KM-SWSH-MOVE-RESTORATION-IN-USE': 'moveRestoration.inUseError',
  'KM-SWSH-MOVE-RESTORATION-SAVE': 'moveRestoration.saveRequired',
  'KM-SWSH-MOVE-RESTORATION-SESSION-INVALID': 'moveRestoration.failed',
  'KM-SWSH-MOVE-RESTORATION-DONOR': 'moveRestoration.donor',
  'KM-SWSH-MOVE-RESTORATION-SOURCE-INVALID': 'moveRestoration.source',
  'KM-SWSH-MOVE-RESTORATION-PLAN-STALE': 'moveRestoration.stale',
  'KM-SWSH-MOVE-RESTORATION-APPLY-FAILED': 'moveRestoration.apply',
  'KM-SWSH-WEATHERMAN-LOCATION-OCCUPIED': 'weatherman.diagnostic.occupied',
  'KM-SWSH-WEATHERMAN-PRICE-INVALID': 'weatherman.priceInvalid',
  'KM-SWSH-WEATHERMAN-DURATION-INVALID': 'weatherman.durationInvalid',
  'KM-SWSH-WEATHERMAN-SOURCE-INVALID': 'weatherman.diagnostic.source',
  'KM-SWSH-MARNIE-SELECTION-INVALID': 'marnieBoosts.diagnostic.selection',
  'KM-SWSH-MARNIE-SESSION-INVALID': 'marnieBoosts.diagnostic.session',
  'KM-SWSH-DYNAMIC-GYM-SESSION-INVALID': 'dynamicGymLeaders.diagnostic.session',
  'KM-SWSH-POKEMON-FOLLOWERS-SESSION-INVALID': 'pokemonFollowers.diagnostic.session',
  'KM-SWSH-WEATHERMAN-SESSION-INVALID': 'weatherman.diagnostic.session',
  'KM-SWSH-MARNIE-PLAN-STALE': 'marnieBoosts.diagnostic.stale',
  'KM-SWSH-DYNAMIC-GYM-PLAN-STALE': 'dynamicGymLeaders.diagnostic.stale',
  'KM-SWSH-POKEMON-FOLLOWERS-PLAN-STALE': 'pokemonFollowers.diagnostic.stale',
  'KM-SWSH-WEATHERMAN-PLAN-STALE': 'weatherman.diagnostic.stale',
  'KM-SWSH-MARNIE-APPLY-FAILED': 'marnieBoosts.diagnostic.apply',
  'KM-SWSH-DYNAMIC-GYM-APPLY-FAILED': 'dynamicGymLeaders.diagnostic.apply',
  'KM-SWSH-POKEMON-FOLLOWERS-APPLY-FAILED': 'pokemonFollowers.diagnostic.apply',
  'KM-SWSH-WEATHERMAN-APPLY-FAILED': 'weatherman.diagnostic.apply',

  'KM-ZA-BEHAVIOR-SOURCE-UNAVAILABLE': 'behavior.za.diagnostic.sourceUnavailable',
  'KM-ZA-BEHAVIOR-SELECTION-INVALID': 'behavior.za.diagnostic.selectionInvalid',
  'KM-ZA-BEHAVIOR-VALUE-INVALID': 'behavior.za.diagnostic.valueInvalid',
  'KM-ZA-BEHAVIOR-SESSION-INVALID': 'behavior.za.diagnostic.sessionInvalid',
  'KM-ZA-BEHAVIOR-PLAN-STALE': 'behavior.za.diagnostic.planStale',
  'KM-ZA-BEHAVIOR-APPLY-FAILED': 'behavior.za.diagnostic.applyFailed',
  [projectBridgeErrorCodes.titleCardFontInvalid]: 'titleCard.fontFailed',
  [projectBridgeErrorCodes.titleCardFormatInvalid]: 'titleCard.invalidFormat',
  [projectBridgeErrorCodes.mainMission20SourceUnavailable]: 'mainMission20.diagnostic.sourceUnavailable',
  [projectBridgeErrorCodes.sideMission70SourceUnavailable]: 'sideMission70.diagnostic.sourceUnavailable',
  [projectBridgeErrorCodes.missionPokemonSourceUnavailable]: 'missionPokemon.diagnostic.sourceUnavailable',
  [projectBridgeErrorCodes.mainMission20SourceStale]: 'mainMission20.diagnostic.sourceStale',
  [projectBridgeErrorCodes.sideMission70SourceStale]: 'sideMission70.diagnostic.sourceStale',
  [projectBridgeErrorCodes.missionPokemonSourceStale]: 'missionPokemon.diagnostic.sourceStale',
  [projectBridgeErrorCodes.mainMission20SelectionInvalid]: 'mainMission20.diagnostic.selectionInvalid',
  [projectBridgeErrorCodes.sideMission70SelectionInvalid]: 'sideMission70.diagnostic.selectionInvalid',
  [projectBridgeErrorCodes.missionPokemonSelectionInvalid]: 'missionPokemon.diagnostic.selectionInvalid',
  [projectBridgeErrorCodes.mainMission20SessionInvalid]: 'mainMission20.diagnostic.sessionInvalid',
  [projectBridgeErrorCodes.sideMission70SessionInvalid]: 'sideMission70.diagnostic.sessionInvalid',
  [projectBridgeErrorCodes.missionPokemonSessionInvalid]: 'missionPokemon.diagnostic.sessionInvalid',
  [projectBridgeErrorCodes.mainMission20SessionEmpty]: 'mainMission20.diagnostic.sessionEmpty',
  [projectBridgeErrorCodes.sideMission70SessionEmpty]: 'sideMission70.diagnostic.sessionEmpty',
  [projectBridgeErrorCodes.missionPokemonSessionEmpty]: 'missionPokemon.diagnostic.sessionEmpty',
  [projectBridgeErrorCodes.mainMission20PlanStale]: 'mainMission20.diagnostic.planStale',
  [projectBridgeErrorCodes.sideMission70PlanStale]: 'sideMission70.diagnostic.planStale',
  [projectBridgeErrorCodes.missionPokemonPlanStale]: 'missionPokemon.diagnostic.planStale',
  [projectBridgeErrorCodes.mainMission20ApplyFailed]: 'mainMission20.diagnostic.applyFailed',
  [projectBridgeErrorCodes.sideMission70ApplyFailed]: 'sideMission70.diagnostic.applyFailed',
  [projectBridgeErrorCodes.missionPokemonApplyFailed]: 'missionPokemon.diagnostic.applyFailed',

  'KM-CACHE-PROGRESS-STALLED': 'diagnostics.cache.progressStalled',
  'KM-CACHE-PROGRESS-TOTAL-CHANGED': 'diagnostics.cache.progressTotalChanged',
  'KM-CACHE-PROGRESS-REGRESSED': 'diagnostics.cache.progressRegressed',
  'KM-CACHE-PROGRESS-INVALID': 'diagnostics.cache.progressInvalid',

  'KM-BRIDGE-DATA-TRUNCATED': 'diagnostics.condition.dataTruncated',
  'KM-BRIDGE-STORED-JSON-INVALID': 'diagnostics.condition.storedJsonInvalid',
  'KM-BRIDGE-RESOURCE-BUSY': 'diagnostics.condition.resourceBusy',
  'KM-BRIDGE-STORAGE-FULL': 'diagnostics.condition.storageFull',
  'KM-BRIDGE-PATH-TOO-LONG': 'diagnostics.condition.pathTooLong',

  'KM-WORKSPACE-DRAFT-INVALID': 'diagnostics.condition.workspaceDraftInvalid',
  'KM-WORKSPACE-PERSONAL-STATE-INVALID': 'diagnostics.condition.workspacePersonalStateInvalid',
  'KM-CHANGE-SET-INVALID': 'diagnostics.condition.changeSetInvalid',
  'KM-EDIT-SESSION-CONTRACT-INVALID': 'diagnostics.condition.editSessionContractInvalid',
  'KM-OUTPUT-SCOPE-MISMATCH': 'diagnostics.condition.outputScopeMismatch',
  'KM-OUTPUT-REVIEW-EXPIRED': 'diagnostics.condition.outputReviewExpired',
  'KM-OUTPUT-OWNERSHIP-CONFLICT': 'diagnostics.condition.outputOwnershipConflict',
  'KM-OUTPUT-CHECKPOINT-ALREADY-CURRENT': 'diagnostics.condition.outputCheckpointAlreadyCurrent',
  'KM-OUTPUT-PREIMAGE-CHANGED': 'diagnostics.condition.outputPreimageChanged',
  'KM-OUTPUT-REVIEW-STATE-UNVERIFIABLE': 'diagnostics.condition.outputReviewStateUnverifiable',
  'KM-OUTPUT-STATE-REVISION-CHANGED': 'diagnostics.condition.outputStateRevisionChanged',
  'KM-OUTPUT-METADATA-UNAVAILABLE': 'diagnostics.condition.outputMetadataUnavailable',

  'KM-BRIDGE-ACCESS-DENIED': 'outputSafety.diagnostic.accessDenied',
  'KM-BRIDGE-EMPTY-REQUEST': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-DATA-INVALID': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-DATA-LAYOUT-INVALID': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-GAME-MISMATCH': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-INTERNAL-FAILURE': 'outputSafety.diagnostic.requestFailed',
  'KM-BRIDGE-INVALID-JSON': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-IO-FAILED': 'outputSafety.diagnostic.ioFailed',
  'KM-BRIDGE-MISSING-COMMAND': 'outputSafety.diagnostic.requestFailed',
  'KM-BRIDGE-REQUEST-TOO-LARGE': 'outputSafety.diagnostic.limitExceeded',
  'KM-BRIDGE-RESOURCE-MISSING': 'outputSafety.diagnostic.resourceMissing',
  'KM-BRIDGE-RESPONSE-CONTRACT-INVALID': 'diagnostics.condition.responseContractInvalid',
  'KM-BRIDGE-RESPONSE-JSON-INVALID': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-RESPONSE-PAYLOAD-MISSING': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-RESPONSE-REQUEST-ID-MISMATCH': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-RESPONSE-REQUEST-ID-MISSING': 'outputSafety.diagnostic.dataInvalid',
  'KM-BRIDGE-SUPPORT-RUNTIME-UNAVAILABLE': 'outputSafety.diagnostic.runtimeUnavailable',
  'KM-BRIDGE-TRANSPORT-FAILED': 'outputSafety.diagnostic.requestFailed',
  'KM-BRIDGE-UNEXPECTED': 'outputSafety.diagnostic.requestFailed',
  'KM-BRIDGE-UNSUPPORTED-COMMAND': 'outputSafety.diagnostic.requestFailed',
  'KM-GAMEPLAY-SETTINGS-REVIEW-EXPIRED': 'gameplaySettings.diagnostic.reviewExpired',
  'KM-GAMEPLAY-SETTINGS-STATE-STALE': 'gameplaySettings.diagnostic.stateStale',
  'KM-GAMEPLAY-SETTINGS-UNAVAILABLE': 'gameplaySettings.diagnostic.unavailable',
  'KM-SEMANTIC-EXTERNAL-OVERLAY-REJECTED': 'semanticExplore.query.error.externalRejected',
  'KM-SEMANTIC-EXTERNAL-SNAPSHOT-UNAVAILABLE': 'semanticExplore.query.error.externalRejected',
  'KM-SEMANTIC-INVALID-CURSOR': 'semanticExplore.query.error.cursor',
  'KM-SEMANTIC-INVALID-QUERY': 'semanticExplore.query.error.invalidQuery',
  'KM-SEMANTIC-LIMIT-EXCEEDED': 'semanticExplore.query.error.limit',
  'KM-SEMANTIC-STALE-REVISION': 'semanticExplore.query.error.generic',
  'KM-SEMANTIC-UNSUPPORTED': 'semanticExplore.query.error.unsupported',
  'KM-DESKTOP-FILE-PICKER-FAILED': 'outputSafety.error.relocationPath',
  'KM-DESKTOP-FOLDER-PICKER-FAILED': 'outputSafety.error.relocationPath',
  'KM-DESKTOP-PATH-PICKER-FAILED': 'outputSafety.error.relocationPath',
  'KM-DESKTOP-RUNTIME-UNAVAILABLE': 'outputSafety.diagnostic.runtimeUnavailable',
  'KM-OUTPUT-BACKUP-INVALID': 'outputSafety.diagnostic.recoveryVerificationFailed',
  'KM-OUTPUT-CHECKPOINT-CONFLICT': 'outputSafety.diagnostic.checkpointConflict',
  'KM-OUTPUT-CHECKPOINT-NOT-FOUND': 'outputSafety.diagnostic.checkpointNotFound',
  'KM-OUTPUT-CLEANUP-NOTHING-SAFE': 'outputSafety.diagnostic.cleanupNothingSafe',
  'KM-OUTPUT-COMMIT-FAILED': 'outputSafety.diagnostic.transactionFailed',
  'KM-OUTPUT-CONCURRENT-MODIFICATION': 'outputSafety.diagnostic.concurrentModification',
  'KM-OUTPUT-FINALIZATION-FAILED': 'outputSafety.diagnostic.transactionFailed',
  'KM-OUTPUT-FOREIGN-DATA-PRESENT': 'outputSafety.diagnostic.foreignData',
  'KM-OUTPUT-HISTORY-TRUNCATED': 'outputSafety.diagnostic.displayTruncated',
  'KM-OUTPUT-INTEGRITY-STALE': 'outputSafety.diagnostic.integrityStale',
  'KM-OUTPUT-LIMIT-EXCEEDED': 'outputSafety.diagnostic.limitExceeded',
  'KM-OUTPUT-OWNERSHIP-UNPROVEN': 'outputSafety.diagnostic.ownershipUnproven',
  'KM-OUTPUT-POSTIMAGE-CHANGED': 'outputSafety.diagnostic.outputChanged',
  'KM-OUTPUT-RECOVERY-FINALIZED': 'outputSafety.diagnostic.recoveryFinalized',
  'KM-OUTPUT-RECOVERY-MANUAL-REQUIRED': 'outputSafety.diagnostic.recoveryManual',
  'KM-OUTPUT-RECOVERY-METADATA-UNAVAILABLE': 'outputSafety.diagnostic.recoveryMetadataUnavailable',
  'KM-OUTPUT-RECOVERY-PENDING': 'outputSafety.diagnostic.recoveryPending',
  'KM-OUTPUT-RECOVERY-REQUIRED': 'outputSafety.diagnostic.recoveryRequired',
  'KM-OUTPUT-RECOVERY-ROLLED-BACK': 'outputSafety.diagnostic.recoveryRolledBack',
  'KM-OUTPUT-RECOVERY-STATUS-UNAVAILABLE': 'outputSafety.diagnostic.recoveryStatusUnavailable',
  'KM-OUTPUT-ROLLBACK-FAILED': 'outputSafety.diagnostic.recoveryVerificationFailed',
  'KM-OUTPUT-ROLLBACK-TARGET-CHANGED': 'outputSafety.diagnostic.outputChanged',
  'KM-OUTPUT-ROLLBACK-VERIFICATION-FAILED': 'outputSafety.diagnostic.recoveryVerificationFailed',
  'KM-OUTPUT-ROOT-BUSY': 'outputSafety.diagnostic.rootBusy',
  'KM-OUTPUT-STARTUP-RECOVERY': 'outputSafety.diagnostic.startupRecovery',
  'KM-OUTPUT-SUPPORT-REPORT-REDACTED': 'outputSafety.diagnostic.supportRedacted',
  'KM-OUTPUT-UNKNOWN-TARGET-STATE': 'outputSafety.diagnostic.unknownTarget',
  'KM-OUTPUT-UNSAFE-PATH': 'outputSafety.diagnostic.unsafePath',
  'KM-PROJECT-OUTPUT-MIGRATION-BLOCKED': 'outputSafety.diagnostic.migrationBlocked',
  'KM-PROJECT-SUPPORT-REQUIRED': 'projectPaths.diagnostic.supportRequired',
  'KM-PROJECT-SUPPORT-WRONG-KIND': 'projectPaths.diagnostic.supportWrongKind',
  'KM-PROJECT-SUPPORT-FOLDER-MISSING': 'projectPaths.diagnostic.supportFolderMissing',
  'KM-PROJECT-SUPPORT-FILE-MISSING': 'projectPaths.diagnostic.supportFileMissing',
  'KM-PROJECT-OUTPUT-MISSING': 'outputSafety.diagnostic.outputRootMissing',
  'KM-PROJECT-OUTPUT-NOT-CONFIGURED': 'outputSafety.diagnostic.outputRootNotConfigured',
  'KM-PROJECT-RELOCATION-CONFLICT': 'outputSafety.diagnostic.relocationConflict',
  'KM-PROJECT-RELOCATION-MISMATCH': 'outputSafety.diagnostic.relocationMismatch',
  'KM-PROJECT-RELOCATION-REVIEWED': 'outputSafety.diagnostic.relocationReviewed',
  'KM-SWSH-DYNAMAX-ADVENTURES-IO-FAILED': 'routePlanner.diagnostic.ioFailed',
  'KM-SWSH-DYNAMAX-ADVENTURES-LAYOUT-UNSUPPORTED': 'routePlanner.diagnostic.layoutUnsupported',
  'KM-SWSH-DYNAMAX-ADVENTURES-PROJECT-UNSUPPORTED': 'routePlanner.diagnostic.projectUnsupported',
  'KM-SWSH-DYNAMAX-ADVENTURES-RECOVERY-REQUIRED': 'routePlanner.diagnostic.recoveryRequired',
  'KM-SWSH-DYNAMAX-ADVENTURES-SAVE-PREIMAGE-STALE': 'routePlanner.diagnostic.savePreimageStale',
  'KM-SWSH-DYNAMAX-ADVENTURES-SEED-BOUNDS-INVALID': 'routePlanner.diagnostic.seedBoundsInvalid',
  'KM-SWSH-DYNAMAX-ADVENTURES-SEED-INVALID': 'routePlanner.diagnostic.seedBoundsInvalid',
  'KM-SWSH-DYNAMAX-ADVENTURES-SEED-LIMIT-INVALID': 'routePlanner.diagnostic.seedBoundsInvalid',
  'KM-SWSH-DYNAMAX-ADVENTURES-SOURCE-UNAVAILABLE': 'routePlanner.diagnostic.sourceUnavailable',
  'KM-SWSH-DYNAMAX-ADVENTURES-SOURCE-UNSUPPORTED': 'routePlanner.diagnostic.sourceUnsupported',
  'KM-SWSH-DYNAMAX-ADVENTURES-START-SEED-INVALID': 'routePlanner.diagnostic.seedBoundsInvalid',
  'KM-SWSH-DYNAMAX-ADVENTURES-VERIFICATION-FAILED': 'routePlanner.diagnostic.verificationFailed',
  'KM-SWSH-FPS-COMPONENT-INPUT-INVALID': 'fpsPatch.diagnostic.componentInputInvalid',
  'KM-SWSH-FPS-COMPONENT-INPUT-READ-FAILED': 'fpsPatch.diagnostic.componentInputReadFailed',
  'KM-SWSH-FPS-COMPONENT-INPUT-UNAVAILABLE': 'fpsPatch.diagnostic.componentInputUnavailable',
  'KM-SWSH-FPS-MAIN-INPUT-UNAVAILABLE': 'fpsPatch.diagnostic.mainInputUnavailable',
  'KM-SWSH-FPS-MAIN-RESTORE-BLOCKED': 'fpsPatch.diagnostic.mainRestoreBlocked',
  'KM-SWSH-FPS-MANIFEST-INVALID': 'fpsPatch.diagnostic.manifestInvalid',
  'KM-SWSH-FPS-OUTPUT-ROOT-UNAVAILABLE': 'fpsPatch.diagnostic.outputRootUnavailable',
  'KM-SWSH-FPS-OWNED-OUTPUT-CHANGED': 'fpsPatch.diagnostic.ownedOutputChanged',
  'KM-SWSH-FPS-PROJECT-UNAVAILABLE': 'fpsPatch.diagnostic.projectUnavailable',
  'KM-SWSH-FPS-RESTORE-PREFLIGHT-BLOCKED': 'fpsPatch.diagnostic.restorePreflightBlocked',
  'KM-SWSH-BATTLE-CAFE-APPLIED': 'battleCafeRewards.diagnostic.applied',
  'KM-SWSH-BATTLE-CAFE-DRAFT-STAGED': 'battleCafeRewards.diagnostic.draftStaged',
  'KM-SWSH-BATTLE-CAFE-ITEM-CATALOG-UNAVAILABLE': 'battleCafeRewards.diagnostic.itemCatalogUnavailable',
  'KM-SWSH-BATTLE-CAFE-NO-CHANGES': 'battleCafeRewards.diagnostic.noChanges',
  'KM-SWSH-BATTLE-CAFE-OUTPUT-PREPARATION-FAILED': 'battleCafeRewards.diagnostic.outputPreparationFailed',
  'KM-SWSH-BATTLE-CAFE-OUTPUT-WRITE-FAILED': 'battleCafeRewards.diagnostic.outputWriteFailed',
  'KM-SWSH-BATTLE-CAFE-PROJECT-UNSUPPORTED': 'battleCafeRewards.diagnostic.projectUnsupported',
  'KM-SWSH-BATTLE-CAFE-REVIEWED-PLAN-STALE': 'battleCafeRewards.diagnostic.reviewedPlanStale',
  'KM-SWSH-BATTLE-CAFE-ROW-INVALID': 'battleCafeRewards.diagnostic.rowInvalid',
  'KM-SWSH-BATTLE-CAFE-SESSION-INVALID': 'battleCafeRewards.diagnostic.sessionInvalid',
  'KM-SWSH-BATTLE-CAFE-SOURCE-UNAVAILABLE': 'battleCafeRewards.diagnostic.sourceUnavailable',
  'KM-SWSH-BATTLE-CAFE-SOURCE-UNSUPPORTED': 'battleCafeRewards.diagnostic.sourceUnsupported',
  'KM-SWSH-BATTLE-CAFE-TARGET-RESOLUTION-FAILED': 'battleCafeRewards.diagnostic.targetResolutionFailed',
  'KM-SWSH-BATTLE-CAFE-TOTALS-INVALID': 'battleCafeRewards.diagnostic.totalsInvalid',
  'KM-ZA-FASHION-CATALOG-EDIT-SAFETY': 'fashionCatalog.diagnostics.editSafety',
  'KM-ZA-FASHION-CATALOG-REVIEWED-STATE': 'fashionCatalog.diagnostics.reviewedState',
  'KM-ZA-FASHION-CATALOG-SAFETY': 'fashionCatalog.diagnostics.safety',
  'KM-ZA-TRAINER-POOLS-APPLY-FAILED': 'trainerPools.diagnostic.applyFailed',
  'KM-ZA-TRAINER-POOLS-EDIT-SAFETY': 'trainerPools.diagnostic.editSafety',
  'KM-ZA-TRAINER-POOLS-INCOMPATIBLE': 'trainerPools.diagnostic.poolsIncompatible',
  'KM-ZA-TRAINER-POOLS-MIRROR-SHAPE-UNSUPPORTED':
    'trainerPools.diagnostic.unsupportedMirrorShape',
  'KM-ZA-TRAINER-POOLS-PLAN-STALE': 'trainerPools.diagnostic.planStale',
  'KM-ZA-TRAINER-POOLS-REVIEWED-STATE': 'trainerPools.diagnostic.reviewedState',
  'KM-ZA-TRAINER-POOLS-SAFETY': 'trainerPools.diagnostic.safety',
  'KM-ZA-TRAINER-POOLS-SELECTION-INVALID': 'trainerPools.diagnostic.selectionInvalid',
  'KM-ZA-TRAINER-POOLS-SESSION-CONFLICT': 'trainerPools.diagnostic.sessionConflict',
  'KM-ZA-TRAINER-POOLS-SOURCE-CHANGED': 'trainerPools.diagnostic.sourceChanged',
  'KM-ZA-TRAINER-POOLS-SWAP-ALREADY-STAGED':
    'trainerPools.diagnostic.swapAlreadyStaged',
  'KM-ZA-TRAINER-POOLS-VERIFICATION-FAILED':
    'trainerPools.diagnostic.verificationFailed',
  'KM-SV-HABITAT-PROJECT-UNSUPPORTED': 'habitatCoordinates.diagnostic.projectUnsupported',
  'KM-SV-HABITAT-BUILD-UNSUPPORTED': 'habitatCoordinates.diagnostic.buildUnsupported',
  'KM-SV-HABITAT-REGION-SOURCE-UNAVAILABLE': 'habitatCoordinates.diagnostic.regionSourceUnavailable',
  'KM-SV-HABITAT-REGION-SOURCE-UNSUPPORTED': 'habitatCoordinates.diagnostic.regionSourceUnsupported',
  'KM-SV-HABITAT-QUERY-INVALID': 'habitatCoordinates.diagnostic.queryInvalid',
  'KM-SV-HABITAT-EDIT-SESSION-INVALID': 'habitatCoordinates.diagnostic.editSessionInvalid',
  'KM-SV-HABITAT-ROW-BINDING-STALE': 'habitatCoordinates.diagnostic.rowBindingStale',
  'KM-SV-HABITAT-COORDINATE-UNOBSERVED': 'habitatCoordinates.diagnostic.coordinateUnobserved',
  'KM-SV-HABITAT-REVIEWED-PLAN-STALE': 'habitatCoordinates.diagnostic.reviewedPlanStale',
  'KM-SV-HABITAT-TARGET-RESOLUTION-FAILED': 'habitatCoordinates.diagnostic.targetResolutionFailed',
  'KM-SV-HABITAT-OUTPUT-PREPARATION-FAILED': 'habitatCoordinates.diagnostic.outputPreparationFailed',
  'KM-SV-SOURCE-COMPARISON-DUAL-LOOSE-DIVERGENT': 'gameModules.diagnostic.svSourceComparisonDualLooseDivergent',
  'KM-SV-HABITAT-OUTPUT-PREIMAGE-CAPTURE-FAILED': 'habitatCoordinates.diagnostic.outputPreimageCaptureFailed',
  'KM-SV-HABITAT-OUTPUT-COMMIT-FAILED': 'habitatCoordinates.diagnostic.outputCommitFailed',
  'KM-SV-HABITAT-OUTPUT-VERIFICATION-FAILED': 'habitatCoordinates.diagnostic.outputVerificationFailed',
  'KM-SV-HABITAT-OUTPUT-ROLLBACK-RESTORED': 'habitatCoordinates.diagnostic.outputRollbackRestored',
  'KM-SV-HABITAT-OUTPUT-ROLLBACK-FAILED': 'habitatCoordinates.diagnostic.outputRollbackFailed'
};

export const localizedDiagnosticCodes: ReadonlySet<string> = new Set([
  ...Object.keys(reviewDiagnosticLocalizationKeys), ...Object.keys(diagnosticLocalizationKeys)
]);

export function formatDiagnosticMessage(
  diagnostic: ApiDiagnostic,
  translateLiteral: DiagnosticTranslator = identityTranslator,
  translateKey?: DiagnosticKeyTranslator
) {
  const localizedCodeMessage = localizedDiagnosticCodeMessage(diagnostic, translateKey);
  const message = formatDiagnosticSummary(diagnostic, translateLiteral, translateKey);

  if (isChangePlanReviewDiagnostic(diagnostic)) {
    return message;
  }

  // Stable output and relocation codes intentionally replace raw backend prose in normal UI.
  // The code itself remains visible in Diagnostics for technical support.
  if (localizedCodeMessage !== null && !diagnostic.code?.startsWith('KM-SWSH-RESTORATION-')) {
    return message;
  }

  if (diagnostic.severity === 'info') {
    return message;
  }

  const valueDetails = [
    formatLabeledDetail('File', diagnostic.file, translateLiteral),
    formatLabeledDetail('Field', formatFieldName(diagnostic.field), translateLiteral),
    formatLabeledDetail('Expected', diagnostic.expected, translateLiteral)
  ].filter((detail): detail is string => detail !== null);

  if (valueDetails.length === 0) {
    return message;
  }

  const details = [
    formatDomainDetail(diagnostic.domain, translateLiteral),
    ...valueDetails
  ].filter((detail): detail is string => detail !== null);

  return `${message} ${details.join(' ')}`;
}

export function formatDiagnosticSummary(
  diagnostic: ApiDiagnostic,
  translateLiteral: DiagnosticTranslator = identityTranslator,
  translateKey?: DiagnosticKeyTranslator
) {
  const message = normalizeSentence(
    localizedDiagnosticCodeMessage(diagnostic, translateKey) ??
      translateLiteral(diagnostic.message)
  );
  if (diagnostic.code === 'KM-PROJECT-OUTPUT-MIGRATION-BLOCKED' ||
      diagnostic.code === 'KM-OUTPUT-RECOVERY-STATUS-UNAVAILABLE') {
    const prefix = diagnostic.code === 'KM-PROJECT-OUTPUT-MIGRATION-BLOCKED'
      ? 'Output metadata could not be migrated safely.'
      : 'Output recovery status could not be verified. Applying changes remains blocked until it can be checked.';
    const reason = diagnostic.message.startsWith(prefix)
      ? diagnostic.message.slice(prefix.length).trim()
      : diagnostic.message;
    // These failures must retain their specific cause in Setup, Workbench, and
    // Diagnostics. Translate the controlled reason separately from its category.
    const detail = reason ? normalizeSentence(translateLiteral(reason)) : '';
    const summary = translateKey ? message : normalizeSentence(translateLiteral(prefix));
    return !detail || summary === detail ? summary : `${summary} ${detail}`;
  }
  if ((diagnostic.code === 'KM-OUTPUT-LIMIT-EXCEEDED' && diagnostic.field === 'restorationStore') ||
      (diagnostic.code?.startsWith('KM-SWSH-RESTORATION-') && !Object.hasOwn(featureDiagnosticKeys, diagnostic.code))) {
    const reason = normalizeSentence(translateLiteral(diagnostic.message));
    return message === reason ? message : `${message} ${reason}`;
  }
  if (diagnostic.sourceLine != null && diagnostic.code?.startsWith('KM-DUMP-YAML-')) {
    const template = translateKey?.('dumpImporter.yamlLocation') ?? '{file}, line {line}, column {column}, field {field}';
    const location = template.replace('{file}', () => diagnostic.file ?? '')
      .replace('{line}', () => String(diagnostic.sourceLine))
      .replace('{column}', () => String(diagnostic.sourceColumn ?? 1))
      .replace('{field}', () => diagnostic.field ?? '');
    // Retain the precise backend reason as well as the translated category and location.
    const prefix = `${diagnostic.file}, line ${diagnostic.sourceLine}, column ${diagnostic.sourceColumn ?? 1}, field '${diagnostic.field}': `;
    const reason = diagnostic.message.startsWith(prefix) ? diagnostic.message.slice(prefix.length) : diagnostic.message;
    const localizedReason = normalizeSentence(translateLiteral(reason));
    return localizedReason === message || diagnostic.code === 'KM-DUMP-YAML-CATEGORY'
      ? `${location}: ${message}` : `${location}: ${message} ${localizedReason}`;
  }
  if (!isChangePlanReviewDiagnostic(diagnostic)) {
    return message;
  }

  // Review failures need their safe resource and corrective context in the
  // visible summary; grouping and a collapsed technical panel must not hide it.
  const details = [
    formatDomainDetail(diagnostic.domain, translateLiteral),
    formatLabeledDetail('File', diagnostic.file, translateLiteral),
    formatReviewExpectedDetail(diagnostic, translateLiteral)
  ].filter((detail): detail is string => detail !== null);
  return details.length === 0 ? message : `${message} ${details.join(' ')}`;
}

function formatReviewExpectedDetail(
  diagnostic: ApiDiagnostic,
  translateLiteral: DiagnosticTranslator
) {
  const expected = diagnostic.expected?.trim();
  if (!expected) return null;

  // The safe file classifier composes recovery, operation and selected-copy
  // sentences. Translate those stable literals without losing their context.
  const translated = diagnostic.field === 'changePlanSourceFingerprint'
    ? translateLiteral(expected)
    : expected.split(/(?<=\.)\s+/u).map(translateLiteral).join(' ');
  return `${translateLiteral('Expected')}: ${normalizeSentence(translated)}`;
}

function localizedDiagnosticCodeMessage(
  diagnostic: ApiDiagnostic,
  translateKey?: DiagnosticKeyTranslator
) {
  if (translateKey && diagnostic.code === 'KM-SWSH-MOVE-RESTORATION-DONOR' &&
      diagnostic.field?.startsWith('moveRestoration:source:') && diagnostic.field.includes(':legendsArceus:')) {
    return translateKey('moveRestoration.plaMissing');
  }
  if (translateKey && isChangePlanReviewDiagnostic(diagnostic)) {
    const key = diagnostic.field === 'changePlanSourceFingerprint'
      ? 'diagnostics.review.sourceFingerprintInvalid'
      : reviewDiagnosticLocalizationKeys[diagnostic.code!];
    return translateKey(key!);
  }
  return translateKey && diagnostic.code
    ? translateDiagnosticCode(diagnostic.code, translateKey)
    : null;
}

function isChangePlanReviewDiagnostic(diagnostic: ApiDiagnostic) {
  return (diagnostic.field === 'changePlanReview' ||
    (diagnostic.field === 'changePlanSourceFingerprint' &&
      diagnostic.code === 'KM-BRIDGE-DATA-INVALID')) &&
    diagnostic.code !== null && diagnostic.code !== undefined &&
    Object.hasOwn(reviewDiagnosticLocalizationKeys, diagnostic.code);
}

function translateDiagnosticCode(code: string, translateKey: DiagnosticKeyTranslator) {
  const key = getDiagnosticLocalizationKey(code);
  return key ? translateKey(key) : null;
}

export function getDiagnosticLocalizationKey(code: string) {
  if (Object.hasOwn(diagnosticLocalizationKeys, code)) return diagnosticLocalizationKeys[code];
  if (code.startsWith('KM-OUTPUT-')) {
    return 'outputSafety.diagnostic.genericOutput';
  }
  if (code.startsWith('KM-PROJECT-RELOCATION-')) {
    return 'outputSafety.diagnostic.genericRelocation';
  }
  if (code.startsWith('KM-BRIDGE-') || code.startsWith('KM-DESKTOP-')) {
    return 'outputSafety.diagnostic.requestFailed';
  }
  return null;
}

function formatDomainDetail(
  domain: string | null | undefined,
  translateLiteral: DiagnosticTranslator
) {
  if (!domain) {
    return null;
  }

  const readableDomain = formatDomainName(domain);

  return readableDomain
    ? `${translateLiteral('Area')}: ${translateLiteral(readableDomain)}.`
    : null;
}

function formatLabeledDetail(
  label: string,
  value: string | null | undefined,
  translateLiteral: DiagnosticTranslator
) {
  if (!value) {
    return null;
  }

  const trimmed = value.trim();

  return trimmed.length > 0
    ? `${translateLiteral(label)}: ${normalizeSentence(
        translateDiagnosticDetail(label, trimmed, translateLiteral)
      )}`
    : null;
}

function translateDiagnosticDetail(
  label: string,
  value: string,
  translateLiteral: DiagnosticTranslator
) {
  if (label === 'Field' || label === 'Expected') {
    return translateLiteral(value);
  }

  return value;
}

function formatDomainName(domain: string) {
  const trimmed = domain.trim();

  if (trimmed.length === 0) {
    return '';
  }

  const withoutPrefix = trimmed
    .replace(/^workflow[._-]/i, '')
    .replace(/^project[._-]/i, 'project ')
    .replace(/^desktop[._-]/i, 'desktop ')
    .replace(/^bridge[._-]/i, 'bridge ');

  return humanizeIdentifier(withoutPrefix);
}

function formatFieldName(field: string | null | undefined) {
  if (!field) {
    return null;
  }

  const trimmed = field.trim();

  if (trimmed.length === 0) {
    return null;
  }

  return humanizeIdentifier(trimmed);
}

function humanizeIdentifier(value: string) {
  const spaced = value
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/[._/-]+/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();

  if (spaced.length === 0) {
    return value;
  }

  return spaced
    .split(' ')
    .map((part) => {
      if (/^[A-Z0-9]+$/.test(part)) {
        return part;
      }

      return part.charAt(0).toUpperCase() + part.slice(1);
    })
    .join(' ');
}

function normalizeSentence(value: string) {
  const trimmed = value.trim();

  if (trimmed.length === 0 || /[.!?。！？]$/u.test(trimmed)) {
    return trimmed;
  }

  return `${trimmed}.`;
}
