/* SPDX-License-Identifier: GPL-3.0-only */

import { z } from "zod";

// Semantic codes are stable machine identifiers. Generated incident fingerprints live in
// errorReporting.ts and intentionally use the separate KM-INCIDENT-* namespace.
export type KmErrorCode = `KM-${Uppercase<string>}`;

export const kmErrorCodePattern = /^KM(?:-[A-Z0-9]+)+$/;

export const kmErrorCodeSchema = z
  .string()
  .regex(
    kmErrorCodePattern,
    "Error codes must use the uppercase KM-prefixed format.",
  );

export const projectBridgeErrorCodes = {
  pokemonHeldItemsInvalid: "KM-SWSH-POKEMON-HELD-ITEMS-INVALID",
  pokemonHeldItemsRepairStaged: "KM-SWSH-POKEMON-HELD-ITEMS-REPAIR-STAGED",
  pokemonHeldItemsRepairFailed: "KM-SWSH-POKEMON-HELD-ITEMS-REPAIR-FAILED",
  plaInvalidData: "KM-PLA-INVALID-DATA",
  plaStaleReview: "KM-PLA-STALE-REVIEW",
  plaApplyFailed: "KM-PLA-APPLY-FAILED",
  staticPresentationSourceInvalid: "KM-SWSH-STATIC-PRESENTATION-SOURCE-INVALID",
  staticPresentationTextPreserved: "KM-SWSH-STATIC-PRESENTATION-TEXT-PRESERVED",
  tradePresentationSourceInvalid: "KM-SWSH-TRADE-PRESENTATION-SOURCE-INVALID",
  tradePresentationTextPreserved: "KM-SWSH-TRADE-PRESENTATION-TEXT-PRESERVED",
  tradeNicknameInvalid: "KM-SWSH-TRADE-NICKNAME-INVALID",

  giftPresentationPlacementPreserved: "KM-SWSH-GIFT-PRESENTATION-PLACEMENT-PRESERVED",
  giftPresentationSourceInvalid: "KM-SWSH-GIFT-PRESENTATION-SOURCE-INVALID",
  giftPresentationTextPreserved: "KM-SWSH-GIFT-PRESENTATION-TEXT-PRESERVED",
  npcGiftMoneyAmountInvalid: "KM-SWSH-NPC-GIFT-MONEY-AMOUNT-INVALID",
  npcGiftMoneySourceInvalid: "KM-SWSH-NPC-GIFT-MONEY-SOURCE-INVALID",
  dumpYamlSyntax: "KM-DUMP-YAML-SYNTAX",
  dumpYamlDuplicate: "KM-DUMP-YAML-DUPLICATE",
  dumpYamlSource: "KM-DUMP-YAML-SOURCE",
  dumpYamlCategory: "KM-DUMP-YAML-CATEGORY",
  dumpYamlHeader: "KM-DUMP-YAML-HEADER",
  dumpYamlRecord: "KM-DUMP-YAML-RECORD",
  dumpYamlField: "KM-DUMP-YAML-FIELD",
  dumpYamlValue: "KM-DUMP-YAML-VALUE",
  dumpYamlReadonly: "KM-DUMP-YAML-READONLY",
  dumpYamlStale: "KM-DUMP-YAML-STALE",
  dumpYamlEditorRejected: "KM-DUMP-YAML-EDITOR-REJECTED",
  svTrainerPartnerSourceInvalid: "KM-SV-TRAINER-PARTNER-SOURCE-INVALID",
  svTrainerPartnerIdentityUnsupported: "KM-SV-TRAINER-PARTNER-IDENTITY-UNSUPPORTED",
  svTrainerPartnerTeraUnsupported: "KM-SV-TRAINER-PARTNER-TERA-UNSUPPORTED",
  svTrainerPartnerSync: "KM-SV-TRAINER-PARTNER-SYNC",
  zaBehaviorSourceUnavailable: "KM-ZA-BEHAVIOR-SOURCE-UNAVAILABLE",
  zaBehaviorSelectionInvalid: "KM-ZA-BEHAVIOR-SELECTION-INVALID",
  zaBehaviorValueInvalid: "KM-ZA-BEHAVIOR-VALUE-INVALID",
  zaBehaviorSessionInvalid: "KM-ZA-BEHAVIOR-SESSION-INVALID",
  zaBehaviorPlanStale: "KM-ZA-BEHAVIOR-PLAN-STALE",
  zaBehaviorApplyFailed: "KM-ZA-BEHAVIOR-APPLY-FAILED",
  mainMission20SourceUnavailable: "KM-ZA-MAIN-MISSION-20-SOURCE-UNAVAILABLE",
  sideMission70SourceUnavailable: "KM-ZA-SIDE-MISSION-70-SOURCE-UNAVAILABLE",
  mainMission20SourceStale: "KM-ZA-MAIN-MISSION-20-SOURCE-STALE",
  sideMission70SourceStale: "KM-ZA-SIDE-MISSION-70-SOURCE-STALE",
  mainMission20SelectionInvalid: "KM-ZA-MAIN-MISSION-20-SELECTION-INVALID",
  sideMission70SelectionInvalid: "KM-ZA-SIDE-MISSION-70-SELECTION-INVALID",
  mainMission20SessionInvalid: "KM-ZA-MAIN-MISSION-20-SESSION-INVALID",
  sideMission70SessionInvalid: "KM-ZA-SIDE-MISSION-70-SESSION-INVALID",
  mainMission20SessionEmpty: "KM-ZA-MAIN-MISSION-20-SESSION-EMPTY",
  sideMission70SessionEmpty: "KM-ZA-SIDE-MISSION-70-SESSION-EMPTY",
  mainMission20PlanStale: "KM-ZA-MAIN-MISSION-20-PLAN-STALE",
  sideMission70PlanStale: "KM-ZA-SIDE-MISSION-70-PLAN-STALE",
  mainMission20ApplyFailed: "KM-ZA-MAIN-MISSION-20-APPLY-FAILED",
  sideMission70ApplyFailed: "KM-ZA-SIDE-MISSION-70-APPLY-FAILED",
  zaPokemonSizeSourceUnavailable: "KM-ZA-POKEMON-SIZE-SOURCE-UNAVAILABLE",
  zaPokemonSizeSelectionInvalid: "KM-ZA-POKEMON-SIZE-SELECTION-INVALID",
  zaPokemonSizeBindingInvalid: "KM-ZA-POKEMON-SIZE-BINDING-INVALID",
  zaPokemonSizeSessionConflict: "KM-ZA-POKEMON-SIZE-SESSION-CONFLICT",
  zaPokemonSizePlanStale: "KM-ZA-POKEMON-SIZE-PLAN-STALE",
  zaPokemonSizeApplyFailed: "KM-ZA-POKEMON-SIZE-APPLY-FAILED",
  dataTruncated: "KM-BRIDGE-DATA-TRUNCATED",
  storedJsonInvalid: "KM-BRIDGE-STORED-JSON-INVALID",
  resourceBusy: "KM-BRIDGE-RESOURCE-BUSY",
  storageFull: "KM-BRIDGE-STORAGE-FULL",
  pathTooLong: "KM-BRIDGE-PATH-TOO-LONG",

  workspaceDraftInvalid: "KM-WORKSPACE-DRAFT-INVALID",
  workspacePersonalStateInvalid: "KM-WORKSPACE-PERSONAL-STATE-INVALID",
  changeSetInvalid: "KM-CHANGE-SET-INVALID",
  editSessionContractInvalid: "KM-EDIT-SESSION-CONTRACT-INVALID",
  outputScopeMismatch: "KM-OUTPUT-SCOPE-MISMATCH",
  outputReviewExpired: "KM-OUTPUT-REVIEW-EXPIRED",
  outputOwnershipConflict: "KM-OUTPUT-OWNERSHIP-CONFLICT",
  outputCheckpointAlreadyCurrent: "KM-OUTPUT-CHECKPOINT-ALREADY-CURRENT",
  outputPreimageChanged: "KM-OUTPUT-PREIMAGE-CHANGED",
  outputReviewStateUnverifiable: "KM-OUTPUT-REVIEW-STATE-UNVERIFIABLE",
  outputStateRevisionChanged: "KM-OUTPUT-STATE-REVISION-CHANGED",
  outputMetadataUnavailable: "KM-OUTPUT-METADATA-UNAVAILABLE",

  heldItemChanceSourceInvalid: "KM-SWSH-HELD-ITEM-SOURCE-INVALID",
  gameOptionsSourceInvalid: "KM-SWSH-GAME-OPTIONS-SOURCE-INVALID",
  hyperTrainingItemsInvalid: "KM-SWSH-HYPER-TRAINING-ITEMS-INVALID",
  obedienceSourceInvalid: "KM-SWSH-OBEDIENCE-SOURCE-INVALID",
  heldItemChanceRatesInvalid: "KM-SWSH-HELD-ITEM-RATES-INVALID",
  gameOptionsSelectionsInvalid: "KM-SWSH-GAME-OPTIONS-SELECTIONS-INVALID",
  obedienceSelectionsInvalid: "KM-SWSH-OBEDIENCE-SELECTIONS-INVALID",
  heldItemChanceSessionInvalid: "KM-SWSH-HELD-ITEM-SESSION-INVALID",
  gameOptionsSessionInvalid: "KM-SWSH-GAME-OPTIONS-SESSION-INVALID",
  obedienceSessionInvalid: "KM-SWSH-OBEDIENCE-SESSION-INVALID",
  heldItemChancePlanStale: "KM-SWSH-HELD-ITEM-PLAN-STALE",
  gameOptionsPlanStale: "KM-SWSH-GAME-OPTIONS-PLAN-STALE",
  obediencePlanStale: "KM-SWSH-OBEDIENCE-PLAN-STALE",
  heldItemChanceApplyFailed: "KM-SWSH-HELD-ITEM-APPLY-FAILED",
  gameOptionsApplyFailed: "KM-SWSH-GAME-OPTIONS-APPLY-FAILED",
  obedienceApplyFailed: "KM-SWSH-OBEDIENCE-APPLY-FAILED",
  marnieBoostsSourceInvalid: "KM-SWSH-MARNIE-SOURCE-INVALID",
  marnieBoostsSelectionInvalid: "KM-SWSH-MARNIE-SELECTION-INVALID",
  marnieBoostsSessionInvalid: "KM-SWSH-MARNIE-SESSION-INVALID",
  marnieBoostsPlanStale: "KM-SWSH-MARNIE-PLAN-STALE",
  marnieBoostsApplyFailed: "KM-SWSH-MARNIE-APPLY-FAILED",
  restorationSourceUnavailable: "KM-SWSH-RESTORATION-SOURCE-UNAVAILABLE",
  restorationConflict: "KM-SWSH-RESTORATION-CONFLICT",
  restorationSessionInvalid: "KM-SWSH-RESTORATION-SESSION-INVALID",
  restorationReference: "KM-SWSH-RESTORATION-REFERENCE",
  restorationPreparedStale: "KM-SWSH-RESTORATION-PREPARED-STALE",
  restorationCleanupPending: "KM-SWSH-RESTORATION-CLEANUP-PENDING",
  shakingTreesSourceInvalid: "KM-SWSH-TREES-SOURCE-INVALID",
  shakingTreesValuesInvalid: "KM-SWSH-TREES-VALUES-INVALID",
  shakingTreesConflict: "KM-SWSH-TREES-CONFLICT",
  shakingTreesSessionInvalid: "KM-SWSH-TREES-SESSION-INVALID",
  shakingTreesPlanStale: "KM-SWSH-TREES-PLAN-STALE",
  shakingTreesApplyFailed: "KM-SWSH-TREES-APPLY-FAILED",
  raidDensInvalid: "KM-SWSH-RAID-DENS-INVALID",
  pokeJobsSourceInvalid: "KM-SWSH-POKE-JOBS-SOURCE-INVALID",
  yCommSourceInvalid: "KM-SWSH-Y-COMM-SOURCE-INVALID",
  customGiftsSourceInvalid: "KM-SWSH-CUSTOM-GIFTS-SOURCE-INVALID",
  customGiftsModuleConflict: "KM-SWSH-CUSTOM-GIFTS-MODULE-CONFLICT",
  customGiftsPresentationInvalid: "KM-SWSH-CUSTOM-GIFTS-PRESENTATION-INVALID",
  customGiftsCatalogInvalid: "KM-SWSH-CUSTOM-GIFTS-CATALOG-INVALID",
  customGiftsCatalogRecovered: "KM-SWSH-CUSTOM-GIFTS-CATALOG-RECOVERED",
  customGiftsSessionInvalid: "KM-SWSH-CUSTOM-GIFTS-SESSION-INVALID",
  customGiftsPlanStale: "KM-SWSH-CUSTOM-GIFTS-PLAN-STALE",
  customGiftsApplyFailed: "KM-SWSH-CUSTOM-GIFTS-APPLY-FAILED",
  pokeJobsSessionInvalid: "KM-SWSH-POKE-JOBS-SESSION-INVALID",
  yCommSessionInvalid: "KM-SWSH-Y-COMM-SESSION-INVALID",
  pokeJobsPlanStale: "KM-SWSH-POKE-JOBS-PLAN-STALE",
  yCommPlanStale: "KM-SWSH-Y-COMM-PLAN-STALE",
  pokeJobsApplyFailed: "KM-SWSH-POKE-JOBS-APPLY-FAILED",
  yCommApplyFailed: "KM-SWSH-Y-COMM-APPLY-FAILED",
  aiFlagsRepairInvalid: "KM-SWSH-AI-FLAGS-REPAIR-INVALID",
  trainerWhiteoutInvalid: "KM-SWSH-TRAINER-WHITEOUT-INVALID",
  trainerDynamaxInvalid: "KM-SWSH-TRAINER-DYNAMAX-INVALID",
  trainerDynamaxReviewStale: "KM-SWSH-TRAINER-DYNAMAX-REVIEW-STALE",
  summaryStatsSourceStale: "KM-SV-SUMMARY-STATS-SOURCE-STALE",
  teraBlastUnavailable: "KM-SV-MOVES-TERA-BLAST-UNAVAILABLE",
  summaryStatsSourceUnavailable: "KM-SV-SUMMARY-STATS-SOURCE-UNAVAILABLE",
  summaryStatsOutputFailed: "KM-SV-SUMMARY-STATS-OUTPUT-FAILED",
  summaryStatsEditInvalid: "KM-SV-SUMMARY-STATS-EDIT-INVALID",
  summaryStatsTextPreserved: "KM-SV-SUMMARY-STATS-TEXT-PRESERVED",
  blueberrySourceStale: "KM-SV-BLUEBERRY-SOURCE-STALE",
  blueberrySourceUnavailable: "KM-SV-BLUEBERRY-SOURCE-UNAVAILABLE",
  blueberryOutputFailed: "KM-SV-BLUEBERRY-OUTPUT-FAILED",
  blueberryEditInvalid: "KM-SV-BLUEBERRY-EDIT-INVALID",
  blueberryTextPreserved: "KM-SV-BLUEBERRY-TEXT-PRESERVED",
  starmobilesSourceStale: "KM-SV-STARMOBILES-SOURCE-STALE",
  titanSwapperSourceStale: "KM-SV-TITAN-SWAPPER-SOURCE-STALE",
  starmobilesSourceUnavailable: "KM-SV-STARMOBILES-SOURCE-UNAVAILABLE",
  titanSwapperSourceUnavailable: "KM-SV-TITAN-SWAPPER-SOURCE-UNAVAILABLE",
  starmobilesOutputFailed: "KM-SV-STARMOBILES-OUTPUT-FAILED",
  titanSwapperOutputFailed: "KM-SV-TITAN-SWAPPER-OUTPUT-FAILED",
  starmobilesEditInvalid: "KM-SV-STARMOBILES-EDIT-INVALID",
  titanSwapperEditInvalid: "KM-SV-TITAN-SWAPPER-EDIT-INVALID",
  svTitanRecoveryPlanned: "KM-SV-TITAN-RECOVERY-PLANNED",
  svTitanRecoverySourceInvalid: "KM-SV-TITAN-RECOVERY-SOURCE-INVALID",
  svTitanRecoveryUnsupported: "KM-SV-TITAN-RECOVERY-UNSUPPORTED",
  svTitanRecoveryStale: "KM-SV-TITAN-RECOVERY-STALE",
  svTitanRecoveryApplyFailed: "KM-SV-TITAN-RECOVERY-APPLY-FAILED",
  audioSourceUnavailable: "KM-AUDIO-SOURCE-UNAVAILABLE",
  audioDecodeUnsupported: "KM-AUDIO-DECODE-UNSUPPORTED",
  audioPlaybackFailed: "KM-AUDIO-PLAYBACK-FAILED",
  modelUnsupported: "KM-MODEL-UNSUPPORTED",
  modelTextureEditInvalid: "KM-MODEL-TEXTURE-EDIT-INVALID",
  modelAssetEditInvalid: "KM-MODEL-ASSET-EDIT-INVALID",
  modelPartial: "KM-MODEL-PARTIAL",
  modelGpuUnavailable: "KM-MODEL-GPU-UNAVAILABLE",
  modelCancelled: "KM-MODEL-CANCELLED",
  modelBusy: "KM-MODEL-BUSY",
  accessDenied: "KM-BRIDGE-ACCESS-DENIED",
  dataInvalid: "KM-BRIDGE-DATA-INVALID",
  dataLayoutInvalid: "KM-BRIDGE-DATA-LAYOUT-INVALID",
  dataSupportUnavailable: "KM-BRIDGE-SUPPORT-RUNTIME-UNAVAILABLE",
  emptyRequest: "KM-BRIDGE-EMPTY-REQUEST",
  gameMismatch: "KM-BRIDGE-GAME-MISMATCH",
  internalFailure: "KM-BRIDGE-INTERNAL-FAILURE",
  invalidJson: "KM-BRIDGE-INVALID-JSON",
  invalidResponseContract: "KM-BRIDGE-RESPONSE-CONTRACT-INVALID",
  invalidResponseJson: "KM-BRIDGE-RESPONSE-JSON-INVALID",
  ioFailed: "KM-BRIDGE-IO-FAILED",
  missingCommand: "KM-BRIDGE-MISSING-COMMAND",
  missingPayload: "KM-BRIDGE-RESPONSE-PAYLOAD-MISSING",
  missingRequestId: "KM-BRIDGE-RESPONSE-REQUEST-ID-MISSING",
  outputCheckpointConflict: "KM-OUTPUT-CHECKPOINT-CONFLICT",
  outputCheckpointNotFound: "KM-OUTPUT-CHECKPOINT-NOT-FOUND",
  outputConcurrentModification: "KM-OUTPUT-CONCURRENT-MODIFICATION",
  outputLimitExceeded: "KM-OUTPUT-LIMIT-EXCEEDED",
  outputOwnershipUnproven: "KM-OUTPUT-OWNERSHIP-UNPROVEN",
  outputRecoveryRequired: "KM-OUTPUT-RECOVERY-REQUIRED",
  outputRootBusy: "KM-OUTPUT-ROOT-BUSY",
  outputUnsafePath: "KM-OUTPUT-UNSAFE-PATH",
  projectOutputMigrationBlocked: "KM-PROJECT-OUTPUT-MIGRATION-BLOCKED",
  projectSupportRequired: "KM-PROJECT-SUPPORT-REQUIRED",
  projectSupportWrongKind: "KM-PROJECT-SUPPORT-WRONG-KIND",
  projectSupportFolderMissing: "KM-PROJECT-SUPPORT-FOLDER-MISSING",
  projectSupportFileMissing: "KM-PROJECT-SUPPORT-FILE-MISSING",
  projectOutputMissing: "KM-PROJECT-OUTPUT-MISSING",
  projectRomFsVerified: "KM-PROJECT-ROMFS-VERIFIED",
  projectExeFsVerified: "KM-PROJECT-EXEFS-VERIFIED",
  projectOutputVerified: "KM-PROJECT-OUTPUT-VERIFIED",
  projectOutputNotConfigured: "KM-PROJECT-OUTPUT-NOT-CONFIGURED",
  projectRelocationConflict: "KM-PROJECT-RELOCATION-CONFLICT",
  projectRelocationMismatch: "KM-PROJECT-RELOCATION-MISMATCH",
  requestTooLarge: "KM-BRIDGE-REQUEST-TOO-LARGE",
  responseTooLarge: "KM-BRIDGE-RESPONSE-TOO-LARGE",
  requestIdMismatch: "KM-BRIDGE-RESPONSE-REQUEST-ID-MISMATCH",
  resourceMissing: "KM-BRIDGE-RESOURCE-MISSING",
  transportFailed: "KM-BRIDGE-TRANSPORT-FAILED",
  unsupportedCommand: "KM-BRIDGE-UNSUPPORTED-COMMAND",
  unexpected: "KM-BRIDGE-UNEXPECTED",
  workspaceConcurrentModification: "KM-WORKSPACE-CONCURRENT-MODIFICATION",
} as const satisfies Record<string, KmErrorCode>;

export const semanticExploreErrorCodes = {
  externalOverlayRejected: "KM-SEMANTIC-EXTERNAL-OVERLAY-REJECTED",
  externalSnapshotUnavailable: "KM-SEMANTIC-EXTERNAL-SNAPSHOT-UNAVAILABLE",
  invalidCursor: "KM-SEMANTIC-INVALID-CURSOR",
  invalidQuery: "KM-SEMANTIC-INVALID-QUERY",
  limitExceeded: "KM-SEMANTIC-LIMIT-EXCEEDED",
  staleRevision: "KM-SEMANTIC-STALE-REVISION",
  unsupported: "KM-SEMANTIC-UNSUPPORTED",
} as const satisfies Record<string, KmErrorCode>;

export const guidedDesignErrorCodes = {
  staleProposal: "KM-GUIDED-DESIGN-STALE-PROPOSAL",
} as const satisfies Record<string, KmErrorCode>;

export const semanticMergeErrorCodes = {
  staleProposal: "KM-SEMANTIC-MERGE-STALE-PROPOSAL",
} as const satisfies Record<string, KmErrorCode>;

export const researchLabErrorCodes = {
  comparisonStale: "KM-RESEARCH-COMPARISON-STALE",
  sourceExpired: "KM-RESEARCH-SOURCE-EXPIRED",
  sourceRejected: "KM-RESEARCH-SOURCE-REJECTED",
} as const satisfies Record<string, KmErrorCode>;

export const kmRecipeErrorCodes = {
  staleProposal: "KM-RECIPE-STALE-PROPOSAL",
} as const satisfies Record<string, KmErrorCode>;

export const swshDynamaxAdventuresErrorCodes = {
  ioFailed: "KM-SWSH-DYNAMAX-ADVENTURES-IO-FAILED",
  layoutUnsupported: "KM-SWSH-DYNAMAX-ADVENTURES-LAYOUT-UNSUPPORTED",
  projectUnsupported: "KM-SWSH-DYNAMAX-ADVENTURES-PROJECT-UNSUPPORTED",
  recoveryRequired: "KM-SWSH-DYNAMAX-ADVENTURES-RECOVERY-REQUIRED",
  savePreimageStale: "KM-SWSH-DYNAMAX-ADVENTURES-SAVE-PREIMAGE-STALE",
  seedBoundsInvalid: "KM-SWSH-DYNAMAX-ADVENTURES-SEED-BOUNDS-INVALID",
  seedInvalid: "KM-SWSH-DYNAMAX-ADVENTURES-SEED-INVALID",
  seedLimitInvalid: "KM-SWSH-DYNAMAX-ADVENTURES-SEED-LIMIT-INVALID",
  sourceUnavailable: "KM-SWSH-DYNAMAX-ADVENTURES-SOURCE-UNAVAILABLE",
  sourceUnsupported: "KM-SWSH-DYNAMAX-ADVENTURES-SOURCE-UNSUPPORTED",
  startSeedInvalid: "KM-SWSH-DYNAMAX-ADVENTURES-START-SEED-INVALID",
  verificationFailed: "KM-SWSH-DYNAMAX-ADVENTURES-VERIFICATION-FAILED",
} as const satisfies Record<string, KmErrorCode>;

export const gameplaySettingsErrorCodes = {
  reviewExpired: "KM-GAMEPLAY-SETTINGS-REVIEW-EXPIRED",
  stateStale: "KM-GAMEPLAY-SETTINGS-STATE-STALE",
  unavailable: "KM-GAMEPLAY-SETTINGS-UNAVAILABLE",
} as const satisfies Record<string, KmErrorCode>;

export const inGameSettingsPackageErrorCodes = {
  cameraCompositionConflict: "KM-SWSH-CAMERA-CONTROL-COMPOSITION-CONFLICT",
  reviewExpired: "KM-IN-GAME-SETTINGS-PACKAGE-REVIEW-EXPIRED",
  stateStale: "KM-IN-GAME-SETTINGS-PACKAGE-STATE-STALE",
  unavailable: "KM-IN-GAME-SETTINGS-PACKAGE-UNAVAILABLE",
} as const satisfies Record<string, KmErrorCode>;

export const swshBattleCafeRewardsDiagnosticCodes = {
  applied: "KM-SWSH-BATTLE-CAFE-APPLIED",
  draftStaged: "KM-SWSH-BATTLE-CAFE-DRAFT-STAGED",
  itemCatalogUnavailable: "KM-SWSH-BATTLE-CAFE-ITEM-CATALOG-UNAVAILABLE",
  noChanges: "KM-SWSH-BATTLE-CAFE-NO-CHANGES",
  outputPreparationFailed: "KM-SWSH-BATTLE-CAFE-OUTPUT-PREPARATION-FAILED",
  outputWriteFailed: "KM-SWSH-BATTLE-CAFE-OUTPUT-WRITE-FAILED",
  projectUnsupported: "KM-SWSH-BATTLE-CAFE-PROJECT-UNSUPPORTED",
  reviewedPlanStale: "KM-SWSH-BATTLE-CAFE-REVIEWED-PLAN-STALE",
  rowInvalid: "KM-SWSH-BATTLE-CAFE-ROW-INVALID",
  sessionInvalid: "KM-SWSH-BATTLE-CAFE-SESSION-INVALID",
  sourceUnavailable: "KM-SWSH-BATTLE-CAFE-SOURCE-UNAVAILABLE",
  sourceUnsupported: "KM-SWSH-BATTLE-CAFE-SOURCE-UNSUPPORTED",
  targetResolutionFailed: "KM-SWSH-BATTLE-CAFE-TARGET-RESOLUTION-FAILED",
  totalsInvalid: "KM-SWSH-BATTLE-CAFE-TOTALS-INVALID",
} as const satisfies Record<string, KmErrorCode>;

export const rowClipboardDiagnosticCodes = {
  adapterUnsupported: "KM-ROW-CLIPBOARD-ADAPTER-UNSUPPORTED",
  batchRejected: "KM-ROW-CLIPBOARD-BATCH-REJECTED",
  envelopeInvalid: "KM-ROW-CLIPBOARD-ENVELOPE-INVALID",
  modeUnavailable: "KM-ROW-CLIPBOARD-MODE-UNAVAILABLE",
  operationLimit: "KM-ROW-CLIPBOARD-OPERATION-LIMIT",
  previewMismatch: "KM-ROW-CLIPBOARD-PREVIEW-MISMATCH",
  previewRequired: "KM-ROW-CLIPBOARD-PREVIEW-REQUIRED",
  scopeMismatch: "KM-ROW-CLIPBOARD-SCOPE-MISMATCH",
  sourceStale: "KM-ROW-CLIPBOARD-SOURCE-STALE",
  targetInvalid: "KM-ROW-CLIPBOARD-TARGET-INVALID",
  targetStale: "KM-ROW-CLIPBOARD-TARGET-STALE",
} as const satisfies Record<string, KmErrorCode>;

export const swshPlacementErrorCodes = {
  catalogStale: "KM-SWSH-PLACEMENT-CATALOG-STALE",
} as const satisfies Record<string, KmErrorCode>;

export const zaFashionCatalogDiagnosticCodes = {
  editSafety: "KM-ZA-FASHION-CATALOG-EDIT-SAFETY",
  reviewedState: "KM-ZA-FASHION-CATALOG-REVIEWED-STATE",
  safety: "KM-ZA-FASHION-CATALOG-SAFETY",
} as const satisfies Record<string, KmErrorCode>;

export const zaTrainerPoolsDiagnosticCodes = {
  applyFailed: "KM-ZA-TRAINER-POOLS-APPLY-FAILED",
  editSafety: "KM-ZA-TRAINER-POOLS-EDIT-SAFETY",
  poolsIncompatible: "KM-ZA-TRAINER-POOLS-INCOMPATIBLE",
  planStale: "KM-ZA-TRAINER-POOLS-PLAN-STALE",
  reviewedState: "KM-ZA-TRAINER-POOLS-REVIEWED-STATE",
  safety: "KM-ZA-TRAINER-POOLS-SAFETY",
  selectionInvalid: "KM-ZA-TRAINER-POOLS-SELECTION-INVALID",
  sessionConflict: "KM-ZA-TRAINER-POOLS-SESSION-CONFLICT",
  sourceChanged: "KM-ZA-TRAINER-POOLS-SOURCE-CHANGED",
  swapAlreadyStaged: "KM-ZA-TRAINER-POOLS-SWAP-ALREADY-STAGED",
  unsupportedMirrorShape: "KM-ZA-TRAINER-POOLS-MIRROR-SHAPE-UNSUPPORTED",
  verificationFailed: "KM-ZA-TRAINER-POOLS-VERIFICATION-FAILED",
} as const satisfies Record<string, KmErrorCode>;

export const zaTrainerIdentityDiagnosticCodes = {
  classPairUnchanged: "KM-ZA-TRAINER-IDENTITY-CLASS-PAIR-UNCHANGED",
  classPairUnverified: "KM-ZA-TRAINER-IDENTITY-CLASS-PAIR-UNVERIFIED",
  pendingEditInvalid: "KM-ZA-TRAINER-IDENTITY-PENDING-EDIT-INVALID",
  planStale: "KM-ZA-TRAINER-IDENTITY-PLAN-STALE",
  reassignmentBlocked: "KM-ZA-TRAINER-IDENTITY-REASSIGNMENT-BLOCKED",
} as const satisfies Record<string, KmErrorCode>;

export const diagnosticErrorCodes = {
  swshBehaviorLegacyOutputRecovered: "KM-SWSH-BEHAVIOR-LEGACY-OUTPUT-RECOVERED",
  swshDynamaxAdventuresHiddenRowChanged:
    "KM-SWSH-DYNAMAX-ADVENTURES-HIDDEN-ROW-CHANGED",
  swshDynamaxAdventuresRowApiDomainInvalid:
    "KM-SWSH-DYNAMAX-ADVENTURES-ROW-API-DOMAIN-INVALID",
  swshDynamaxAdventuresRowFormUnresolved:
    "KM-SWSH-DYNAMAX-ADVENTURES-ROW-FORM-UNRESOLVED",
  swshDynamaxAdventuresTableLayoutMismatch:
    "KM-SWSH-DYNAMAX-ADVENTURES-TABLE-LAYOUT-MISMATCH",
  swshRoyalCandyPreflightBlocked: "KM-SWSH-ROYAL-CANDY-PREFLIGHT-BLOCKED",
  zaItemsTmLegacyNumbering: "KM-ZA-ITEMS-TM-LEGACY-NUMBERING",
  zaItemsTmLegacyPickupLayout: "KM-ZA-ITEMS-TM-LEGACY-PICKUP-LAYOUT",
} as const satisfies Record<string, KmErrorCode>;

export const desktopErrorCodes = {
  appExitFailed: "KM-DESKTOP-APP-EXIT-FAILED",
  appRelaunchFailed: "KM-DESKTOP-APP-RELAUNCH-FAILED",
  bridgeRecycleFailed: "KM-DESKTOP-BRIDGE-RECYCLE-FAILED",
  closeRequestListenerFailed: "KM-DESKTOP-CLOSE-REQUEST-LISTENER-FAILED",
  closeGuardUpdateFailed: "KM-DESKTOP-CLOSE-GUARD-UPDATE-FAILED",
  directoryCreateFailed: "KM-DESKTOP-DIRECTORY-CREATE-FAILED",
  emulatorFolderSearchFailed: "KM-DESKTOP-EMULATOR-FOLDER-SEARCH-FAILED",
  externalUrlOpenFailed: "KM-DESKTOP-EXTERNAL-URL-OPEN-FAILED",
  filePickerFailed: "KM-DESKTOP-FILE-PICKER-FAILED",
  folderPickerFailed: "KM-DESKTOP-FOLDER-PICKER-FAILED",
  pathOpenFailed: "KM-DESKTOP-PATH-OPEN-FAILED",
  pathPickerFailed: "KM-DESKTOP-PATH-PICKER-FAILED",
  runtimeUnavailable: "KM-DESKTOP-RUNTIME-UNAVAILABLE",
  supportFileSearchCancelFailed: "KM-DESKTOP-SUPPORT-FILE-SEARCH-CANCEL-FAILED",
  supportFileSearchCanceled: "KM-DESKTOP-SUPPORT-FILE-SEARCH-CANCELED",
  supportFileSearchFailed: "KM-DESKTOP-SUPPORT-FILE-SEARCH-FAILED",
  unexpected: "KM-DESKTOP-UNEXPECTED",
  updateCheckFailed: "KM-DESKTOP-UPDATE-CHECK-FAILED",
  updateCloseFailed: "KM-DESKTOP-UPDATE-CLOSE-FAILED",
  updateInstallFailed: "KM-DESKTOP-UPDATE-INSTALL-FAILED",
} as const satisfies Record<string, KmErrorCode>;

export const uiErrorCodes = {
  renderUnexpected: "KM-UI-RENDER-UNEXPECTED",
  unhandled: "KM-UI-UNHANDLED",
  unhandledPromise: "KM-UI-PROMISE-UNHANDLED",
} as const satisfies Record<string, KmErrorCode>;

export function isKmErrorCode(value: unknown): value is KmErrorCode {
  return typeof value === "string" && kmErrorCodePattern.test(value);
}

export const cacheDiagnosticCodes = {
  progressStalled: "KM-CACHE-PROGRESS-STALLED",
  progressTotalChanged: "KM-CACHE-PROGRESS-TOTAL-CHANGED",
  progressRegressed: "KM-CACHE-PROGRESS-REGRESSED",
  progressInvalid: "KM-CACHE-PROGRESS-INVALID",
} as const satisfies Record<string, KmErrorCode>;

export const mergeWorkspaceErrorCodes = {
  archiveUnreadable: "KM-MERGE-ARCHIVE-UNREADABLE",
  baseMissing: "KM-MERGE-BASE-MISSING",
  descriptorMismatch: "KM-MERGE-DESCRIPTOR-MISMATCH",
  descriptorRequired: "KM-MERGE-DESCRIPTOR-REQUIRED",
  duplicatePath: "KM-MERGE-DUPLICATE-PATH",
  packagesRequired: "KM-MERGE-PACKAGES-REQUIRED",
  packagesStale: "KM-MERGE-PACKAGES-STALE",
  packageManifestInvalid: "KM-MERGE-PACKAGE-MANIFEST-INVALID",
  packageSelectionInvalid: "KM-MERGE-PACKAGE-SELECTION-INVALID",
  exportFailed: "KM-MERGE-EXPORT-FAILED",
  formatOpaque: "KM-MERGE-FORMAT-OPAQUE",
  semanticInvalid: "KM-MERGE-SEMANTIC-INVALID",
  patchInvalid: "KM-MERGE-PATCH-INVALID",
  executableBaseRequired: "KM-MERGE-EXECUTABLE-BASE-REQUIRED",
  gameMismatch: "KM-MERGE-GAME-MISMATCH",
  gameUnknown: "KM-MERGE-GAME-UNKNOWN",
  limitExceeded: "KM-MERGE-LIMIT-EXCEEDED",
  mixedGames: "KM-MERGE-MIXED-GAMES",
  outputConflict: "KM-MERGE-OUTPUT-CONFLICT",
  outputRecovery: "KM-MERGE-OUTPUT-RECOVERY",
  outputUnavailable: "KM-MERGE-OUTPUT-UNAVAILABLE",
  packedLayout: "KM-MERGE-PACKED-LAYOUT",
  packedOverlap: "KM-MERGE-PACKED-OVERLAP",
  pathUnsafe: "KM-MERGE-PATH-UNSAFE",
  pickerFailed: "KM-MERGE-PICKER-FAILED",
  requestInvalid: "KM-MERGE-REQUEST-INVALID",
  reviewStale: "KM-MERGE-REVIEW-STALE",
  supportRequired: "KM-MERGE-SUPPORT-REQUIRED",
  vanillaRequired: "KM-MERGE-VANILLA-REQUIRED",
} as const;

export const categoryErrorCodes = {
  load: "KM-CATEGORIES-LOAD-FAILED",
  invalid: "KM-CATEGORIES-STORED-LAYOUT-INVALID",
  version: "KM-CATEGORIES-VERSION-UNSUPPORTED",
  save: "KM-CATEGORIES-SAVE-FAILED",
  name: "KM-CATEGORIES-NAME-INVALID",
  locked: "KM-CATEGORIES-LOCKED",
  stale: "KM-CATEGORIES-TARGET-STALE",
} as const satisfies Record<string, KmErrorCode>;
