// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Concurrency;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.SwSh.Behavior;
using KM.SwSh.BagHook;
using KM.SwSh.BattleCafeRewards;
using KM.SwSh.CatchCap;
using KM.SwSh.DynamaxAdventures;
using KM.SwSh.Editing;
using KM.SwSh.Encounters;
using KM.SwSh.ExeFs;
using KM.SwSh.FairyGymBoosts;
using KM.SwSh.FashionUnlock;
using KM.SwSh.Flagwork;
using KM.SwSh.Gifts;
using KM.SwSh.GymUniformRemoval;
using KM.SwSh.GameModules;
using KM.SwSh.HyperTraining;
using KM.SwSh.Items;
using KM.SwSh.IvScreen;
using KM.SwSh.MarnieBoosts;
using KM.SwSh.DynamicGymLeaders;
using KM.SwSh.Weatherman;
using KM.SwSh.PokemonFollowers;
using KM.SwSh.MoveRestoration;
using KM.SwSh.HeldItemChance;
using KM.SwSh.GameOptions;
using KM.SwSh.Obedience;
using KM.SwSh.ModMerger;
using KM.SwSh.Moves;
using KM.SwSh.NpcItemGift;
using KM.SwSh.Placement;
using KM.SwSh.Pokemon;
using KM.SwSh.Raids;
using KM.SwSh.Rentals;
using KM.SwSh.RoyalCandy;
using KM.SwSh.Shops;
using KM.SwSh.ShinyRate;
using KM.SwSh.SpreadsheetImport;
using KM.SwSh.StartingItems;
using KM.SwSh.StaticEncounters;
using KM.SwSh.Text;
using KM.SwSh.TypeChart;
using KM.SwSh.Trainers;
using KM.SwSh.Trades;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;

namespace KM.SwSh.Workflows;

public sealed class SwShWorkflowService
{
    private const int MaximumSemanticSourceFiles = 20_000;
    private const long MaximumSemanticSourceBytesPerFile = 64L * 1024L * 1024L;
    private const long MaximumSemanticSourceBytes = 512L * 1024L * 1024L;
    private const long MaximumSemanticFingerprintBytesPerFile = 512L * 1024L * 1024L;
    private const long MaximumSemanticFingerprintBytes = 2L * 1024L * 1024L * 1024L;
    private const int MaximumSemanticFingerprintParallelism = 8;
    private static readonly BoundedConcurrencyPolicy SemanticFingerprintPolicy = new(
        "swsh-semantic-fingerprint",
        BoundedWorkloadKind.Hash,
        maximumBytesPerWorker: 2L * 1024L * 1024L,
        maximumDegreeOfParallelism: MaximumSemanticFingerprintParallelism,
        degreeOfParallelismWhenMemoryUnknown: 4);
    private readonly SwShItemsWorkflowService itemsWorkflowService;
    private readonly SwShPokemonWorkflowService pokemonWorkflowService;
    private readonly SwShMovesWorkflowService movesWorkflowService;
    private readonly SwShEncountersWorkflowService encountersWorkflowService;
    private readonly SwShExeFsPatchWorkflowService exeFsPatchWorkflowService;
    private readonly SwShBagHookWorkflowService bagHookWorkflowService;
    private readonly SwShCatchCapWorkflowService catchCapWorkflowService;
    private readonly SwShHyperTrainingWorkflowService hyperTrainingWorkflowService;
    private readonly SwShFairyGymBoostsWorkflowService fairyGymBoostsWorkflowService;
    private readonly SwShMarnieBoostsService marnieBoostsService;
    private readonly SwShDynamicGymLeadersService dynamicGymLeadersService;
    private readonly SwShWeathermanService weathermanService;
    private readonly SwShPokemonFollowersService pokemonFollowersService;
    private readonly SwShMoveRestorationService moveRestorationService;
    private readonly SwShHeldItemChanceService heldItemChanceService;
    private readonly SwShGameOptionsService gameOptionsService;
    private readonly SwShObedienceService obedienceService;
    private readonly SwShGymUniformRemovalWorkflowService gymUniformRemovalWorkflowService;
    private readonly SwShFashionUnlockWorkflowService fashionUnlockWorkflowService;
    private readonly SwShIvScreenWorkflowService ivScreenWorkflowService;
    private readonly SwShShinyRateWorkflowService shinyRateWorkflowService;
    private readonly SwShTypeChartWorkflowService typeChartWorkflowService;
    private readonly SwShFlagworkSaveWorkflowService flagworkSaveWorkflowService;
    private readonly SwShGiftPokemonWorkflowService giftPokemonWorkflowService;
    private readonly SwShTradePokemonWorkflowService tradePokemonWorkflowService;
    private readonly SwShStaticEncountersWorkflowService staticEncountersWorkflowService;
    private readonly SwShRentalPokemonWorkflowService rentalPokemonWorkflowService;
    private readonly SwShDynamaxAdventuresWorkflowService dynamaxAdventuresWorkflowService;
    private readonly SwShPlacementWorkflowService placementWorkflowService;
    private readonly SwShBehaviorWorkflowService behaviorWorkflowService;
    private readonly SwShRaidBattlesWorkflowService raidBattlesWorkflowService;
    private readonly SwShRaidRewardsWorkflowService raidRewardsWorkflowService;
    private readonly SwShRoyalCandyWorkflowService royalCandyWorkflowService;
    private readonly SwShStartingItemsWorkflowService startingItemsWorkflowService;
    private readonly SwShNpcItemGiftWorkflowService npcItemGiftWorkflowService;
    private readonly SwShBattleCafeRewardsWorkflowService battleCafeRewardsWorkflowService;
    private readonly SwShShopsWorkflowService shopsWorkflowService;
    private readonly SwShSpreadsheetImportWorkflowService spreadsheetImportWorkflowService;
    private readonly SwShModMergerWorkflowService modMergerWorkflowService;
    private readonly SwShTextWorkflowService textWorkflowService;
    private readonly SwShTrainersWorkflowService trainersWorkflowService;
    private readonly ProjectWorkspaceService projectWorkspaceService;
    private readonly ProjectWorkspaceService cacheWarmupWorkspaceService = new();
    private readonly SwShParsedDataCache parsedDataCache;
    private readonly SwShCacheManager cacheManager;
    private readonly SwShPlacementWorkflowService cachePlacementWorkflowService;
    private readonly object cacheWarmupSyncRoot = new();
    private readonly HashSet<string> warmedCacheKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> preparedWarmupTargetKeys = new(StringComparer.Ordinal);
    private ProjectId? activeCacheWarmupProjectId;
    private OpenedProject? cacheWarmupSourceProject;
    private OpenedProject? cacheWarmupBaseProject;
    private OpenedProject? cacheWarmupTextTargetsProject;
    private SwShCacheMode cacheWarmupTextTargetsMode;
    private IReadOnlyList<Lazy<CacheWarmupTarget>>? cacheWarmupTextTargets;
    private bool verifyCacheTargetsInBatches;

    public SwShWorkflowService(
        ProjectWorkspaceService? projectWorkspaceService = null,
        SwShItemsWorkflowService? itemsWorkflowService = null,
        SwShPokemonWorkflowService? pokemonWorkflowService = null,
        SwShMovesWorkflowService? movesWorkflowService = null,
        SwShTextWorkflowService? textWorkflowService = null,
        SwShTrainersWorkflowService? trainersWorkflowService = null,
        SwShShopsWorkflowService? shopsWorkflowService = null,
        SwShEncountersWorkflowService? encountersWorkflowService = null,
        SwShRaidBattlesWorkflowService? raidBattlesWorkflowService = null,
        SwShRaidRewardsWorkflowService? raidRewardsWorkflowService = null,
        SwShPlacementWorkflowService? placementWorkflowService = null,
        SwShBehaviorWorkflowService? behaviorWorkflowService = null,
        SwShFlagworkSaveWorkflowService? flagworkSaveWorkflowService = null,
        SwShGiftPokemonWorkflowService? giftPokemonWorkflowService = null,
        SwShTradePokemonWorkflowService? tradePokemonWorkflowService = null,
        SwShStaticEncountersWorkflowService? staticEncountersWorkflowService = null,
        SwShRentalPokemonWorkflowService? rentalPokemonWorkflowService = null,
        SwShDynamaxAdventuresWorkflowService? dynamaxAdventuresWorkflowService = null,
        SwShExeFsPatchWorkflowService? exeFsPatchWorkflowService = null,
        SwShBagHookWorkflowService? bagHookWorkflowService = null,
        SwShCatchCapWorkflowService? catchCapWorkflowService = null,
        SwShHyperTrainingWorkflowService? hyperTrainingWorkflowService = null,
        SwShFairyGymBoostsWorkflowService? fairyGymBoostsWorkflowService = null,
        SwShGymUniformRemovalWorkflowService? gymUniformRemovalWorkflowService = null,
        SwShFashionUnlockWorkflowService? fashionUnlockWorkflowService = null,
        SwShIvScreenWorkflowService? ivScreenWorkflowService = null,
        SwShShinyRateWorkflowService? shinyRateWorkflowService = null,
        SwShTypeChartWorkflowService? typeChartWorkflowService = null,
        SwShRoyalCandyWorkflowService? royalCandyWorkflowService = null,
        SwShStartingItemsWorkflowService? startingItemsWorkflowService = null,
        SwShNpcItemGiftWorkflowService? npcItemGiftWorkflowService = null,
        SwShBattleCafeRewardsWorkflowService? battleCafeRewardsWorkflowService = null,
        SwShSpreadsheetImportWorkflowService? spreadsheetImportWorkflowService = null,
        SwShModMergerWorkflowService? modMergerWorkflowService = null,
        SwShParsedDataCache? parsedDataCache = null,
        SwShCacheManager? cacheManager = null,
        SwShMarnieBoostsService? marnieBoostsService = null)
    {
        this.parsedDataCache = parsedDataCache ?? new SwShParsedDataCache();
        this.cacheManager = cacheManager ?? new SwShCacheManager();
        this.projectWorkspaceService = projectWorkspaceService ?? new ProjectWorkspaceService();
        this.itemsWorkflowService = itemsWorkflowService ?? new SwShItemsWorkflowService();
        this.pokemonWorkflowService = pokemonWorkflowService ?? new SwShPokemonWorkflowService();
        this.movesWorkflowService = movesWorkflowService ?? new SwShMovesWorkflowService();
        this.encountersWorkflowService = encountersWorkflowService ?? new SwShEncountersWorkflowService();
        this.exeFsPatchWorkflowService = exeFsPatchWorkflowService ?? new SwShExeFsPatchWorkflowService(this.parsedDataCache);
        this.bagHookWorkflowService = bagHookWorkflowService ?? new SwShBagHookWorkflowService(this.itemsWorkflowService);
        this.catchCapWorkflowService = catchCapWorkflowService ?? new SwShCatchCapWorkflowService();
        this.hyperTrainingWorkflowService = hyperTrainingWorkflowService ?? new SwShHyperTrainingWorkflowService();
        this.fairyGymBoostsWorkflowService = fairyGymBoostsWorkflowService ?? new SwShFairyGymBoostsWorkflowService();
        this.marnieBoostsService = marnieBoostsService ?? new SwShMarnieBoostsService(this.projectWorkspaceService);
        this.dynamicGymLeadersService = new SwShDynamicGymLeadersService(this.projectWorkspaceService);
        this.weathermanService = new SwShWeathermanService(this.projectWorkspaceService);
        this.pokemonFollowersService = new SwShPokemonFollowersService(this.projectWorkspaceService);
        this.moveRestorationService = new SwShMoveRestorationService(this.projectWorkspaceService);
        this.heldItemChanceService = new SwShHeldItemChanceService(this.projectWorkspaceService);
        this.gameOptionsService = new SwShGameOptionsService(this.projectWorkspaceService);
        this.obedienceService = new SwShObedienceService(this.projectWorkspaceService);
        this.gymUniformRemovalWorkflowService = gymUniformRemovalWorkflowService ?? new SwShGymUniformRemovalWorkflowService();
        this.fashionUnlockWorkflowService = fashionUnlockWorkflowService ?? new SwShFashionUnlockWorkflowService();
        this.ivScreenWorkflowService = ivScreenWorkflowService ?? new SwShIvScreenWorkflowService();
        this.shinyRateWorkflowService = shinyRateWorkflowService ?? new SwShShinyRateWorkflowService();
        this.typeChartWorkflowService = typeChartWorkflowService ?? new SwShTypeChartWorkflowService();
        this.flagworkSaveWorkflowService = flagworkSaveWorkflowService ?? new SwShFlagworkSaveWorkflowService();
        this.giftPokemonWorkflowService = giftPokemonWorkflowService ?? new SwShGiftPokemonWorkflowService();
        this.tradePokemonWorkflowService = tradePokemonWorkflowService ?? new SwShTradePokemonWorkflowService();
        this.staticEncountersWorkflowService = staticEncountersWorkflowService ?? new SwShStaticEncountersWorkflowService();
        this.rentalPokemonWorkflowService = rentalPokemonWorkflowService ?? new SwShRentalPokemonWorkflowService();
        this.dynamaxAdventuresWorkflowService = dynamaxAdventuresWorkflowService ?? new SwShDynamaxAdventuresWorkflowService();
        this.placementWorkflowService = placementWorkflowService ?? new SwShPlacementWorkflowService(this.cacheManager);
        cachePlacementWorkflowService = new SwShPlacementWorkflowService(this.cacheManager);
        this.behaviorWorkflowService = behaviorWorkflowService ?? new SwShBehaviorWorkflowService();
        this.raidBattlesWorkflowService = raidBattlesWorkflowService ?? new SwShRaidBattlesWorkflowService();
        this.raidRewardsWorkflowService = raidRewardsWorkflowService ?? new SwShRaidRewardsWorkflowService();
        this.royalCandyWorkflowService = royalCandyWorkflowService ?? new SwShRoyalCandyWorkflowService(this.exeFsPatchWorkflowService, this.bagHookWorkflowService);
        this.startingItemsWorkflowService = startingItemsWorkflowService ?? new SwShStartingItemsWorkflowService(this.bagHookWorkflowService, this.itemsWorkflowService);
        this.npcItemGiftWorkflowService = npcItemGiftWorkflowService ?? new SwShNpcItemGiftWorkflowService(this.bagHookWorkflowService, this.itemsWorkflowService);
        this.battleCafeRewardsWorkflowService = battleCafeRewardsWorkflowService ?? new SwShBattleCafeRewardsWorkflowService(this.itemsWorkflowService);
        this.shopsWorkflowService = shopsWorkflowService ?? new SwShShopsWorkflowService();
        this.spreadsheetImportWorkflowService = spreadsheetImportWorkflowService ?? new SwShSpreadsheetImportWorkflowService();
        this.modMergerWorkflowService = modMergerWorkflowService ?? new SwShModMergerWorkflowService(this.projectWorkspaceService);
        this.textWorkflowService = textWorkflowService ?? new SwShTextWorkflowService(this.cacheManager);
        this.trainersWorkflowService = trainersWorkflowService ?? new SwShTrainersWorkflowService();
    }

    public SwShWorkflowList List(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        if (!ProjectGameMetadata.IsSwordShield(paths.SelectedGame))
        {
            return new SwShWorkflowList([]);
        }

        var project = projectWorkspaceService.Open(paths);

        var summaries = new[]
        {
            itemsWorkflowService.CreateSummary(project),
            pokemonWorkflowService.CreateSummary(project),
            movesWorkflowService.CreateSummary(project),
            textWorkflowService.CreateSummary(project),
            trainersWorkflowService.CreateSummary(project),
            giftPokemonWorkflowService.CreateSummary(project),
            tradePokemonWorkflowService.CreateSummary(project),
            staticEncountersWorkflowService.CreateSummary(project),
            rentalPokemonWorkflowService.CreateSummary(project),
            dynamaxAdventuresWorkflowService.CreateSummary(project),
            shopsWorkflowService.CreateSummary(project),
            encountersWorkflowService.CreateSummary(project),
            raidBattlesWorkflowService.CreateSummary(project),
            raidRewardsWorkflowService.CreateSummary(project),
            raidRewardsWorkflowService.CreateBonusSummary(project),
            placementWorkflowService.CreateSummary(project),
            behaviorWorkflowService.CreateSummary(project),
            flagworkSaveWorkflowService.CreateSummary(project),
            exeFsPatchWorkflowService.CreateSummary(project),
            bagHookWorkflowService.CreateSummary(project),
            catchCapWorkflowService.CreateSummary(project),
            obedienceService.CreateSummary(project),
            hyperTrainingWorkflowService.CreateSummary(project),
            shinyRateWorkflowService.CreateSummary(project),
            typeChartWorkflowService.CreateSummary(project),
            fairyGymBoostsWorkflowService.CreateSummary(project),
            marnieBoostsService.CreateSummary(project),
            dynamicGymLeadersService.CreateSummary(project),
            weathermanService.CreateSummary(project),
            pokemonFollowersService.CreateSummary(project),
            moveRestorationService.CreateSummary(project),
            KM.SwSh.ShakingTrees.SwShShakingTreesService.CreateSummary(project),
            new(SwShWorkflowIds.RestoreMissingPokemon, "Restore Missing Pokemon", "Restore supported missing families from local game sources.",
                !ProjectGameMetadata.IsSwordShield(project.Paths.SelectedGame) || !project.Health.CanOpenReadOnlyWorkflows
                    ? SwShWorkflowAvailability.Disabled : project.Health.CanOpenEditableWorkflows ? SwShWorkflowAvailability.Available : SwShWorkflowAvailability.ReadOnly, []),
            heldItemChanceService.CreateSummary(project),
            gameOptionsService.CreateSummary(project),
            fashionUnlockWorkflowService.CreateSummary(project),
            gymUniformRemovalWorkflowService.CreateSummary(project),
            ivScreenWorkflowService.CreateSummary(project),
            royalCandyWorkflowService.CreateSummary(project),
            startingItemsWorkflowService.CreateSummary(project),
            npcItemGiftWorkflowService.CreateSummary(project),
            battleCafeRewardsWorkflowService.CreateSummary(project),
            spreadsheetImportWorkflowService.CreateSummary(project),
            modMergerWorkflowService.CreateSummary(project),
        };

        return new SwShWorkflowList(
            summaries
                .Select(summary => SwShWorkflowDependencyValidator.Apply(project, summary))
                .ToArray());
    }

    public SwShItemsWorkflow LoadItems(ProjectPaths paths, IReadOnlyList<int>? recordIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (recordIndices is not null && (recordIndices.Count is < 1 or > 10000 || recordIndices.Any(index => index < 0)))
            throw new ArgumentException("Record indices must contain between one and 10000 nonnegative indices.", nameof(recordIndices));
        return recordIndices is null ? itemsWorkflowService.Load(project)
            : itemsWorkflowService.LoadForEditing(project, recordIndices.ToHashSet());
    }

    public SwShPokemonWorkflow LoadPokemon(ProjectPaths paths, IReadOnlyList<int>? recordIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (recordIndices is not null && (recordIndices.Count is < 1 or > 10000 || recordIndices.Any(index => index < 0)))
            throw new ArgumentException("Record indices must contain between one and 10000 nonnegative indices.", nameof(recordIndices));
        return recordIndices is null ? pokemonWorkflowService.Load(project)
            : pokemonWorkflowService.LoadForEditing(project, recordIndices.ToHashSet());
    }

    public SwShPokemonWorkflowService SharedPokemonWorkflowService => pokemonWorkflowService;

    public SwShPlacementWorkflowService SharedPlacementWorkflowService => placementWorkflowService;

    public SwShTextWorkflowService SharedTextWorkflowService => textWorkflowService;

    public SwShCacheManager SharedCacheManager => cacheManager;

    public string CaptureSemanticExploreSourceFingerprint(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var graph = new ProjectFileGraphBuilder(new ProjectFileGraphBuilderOptions
        {
            MaximumFileSystemEntries = 500_000,
            MaximumDirectories = 100_000,
            MaximumTraversalDepth = 128,
            MaximumGraphEntries = 250_000,
        }).Build(paths);
        var buildIdentity = SemanticProjectBuildIdentity.Capture(paths);
        var gameTextLanguage = SwShGameTextLanguage.Resolve(paths);
        var sourceCount = 0;
        long plannedSourceBytes = 0;
        var reads = new List<SemanticFingerprintRead>();
        var entries = new List<SemanticFingerprintEntry>();
        foreach (var entry in graph.Entries
                     .Where(entry => IsSemanticExploreSource(entry.RelativePath)
                         || SwShGameModuleWorkflowService.IsKnownSourcePath(entry.RelativePath))
                     .OrderBy(entry => entry.RelativePath, StringComparer.Ordinal))
        {
            var baseSource = PrepareSemanticFingerprintSource(
                paths,
                entry.RelativePath,
                entry.BaseFile is not null,
                layered: false,
                ref sourceCount,
                ref plannedSourceBytes,
                reads);
            var layeredSource = PrepareSemanticFingerprintSource(
                paths,
                entry.RelativePath,
                entry.LayeredFile is not null,
                layered: true,
                ref sourceCount,
                ref plannedSourceBytes,
                reads);
            entries.Add(new SemanticFingerprintEntry(entry.RelativePath, baseSource, layeredSource));
        }

        var observations = CaptureSemanticFingerprintObservations(reads);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendSemanticSourceHash(hash, "swsh-semantic-source-v4");
        AppendSemanticSourceHash(hash, buildIdentity);
        AppendSemanticSourceHash(hash, gameTextLanguage);
        long sourceBytes = 0;
        foreach (var entry in entries)
        {
            AppendSemanticSourceHash(hash, entry.RelativePath);
            AppendSemanticGraphSource(
                hash,
                entry.Base,
                observations,
                ref sourceBytes);
            AppendSemanticGraphSource(
                hash,
                entry.Layered,
                observations,
                ref sourceBytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    public SwShItemsWorkflow LoadSemanticExploreItems(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var project = new ProjectWorkspaceService().Open(paths, DateTimeOffset.UtcNow);
        return new SwShItemsWorkflowService(ReadSemanticSourceBytes).Load(project);
    }

    public SwShPokemonWorkflow LoadSemanticExplorePokemon(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var project = new ProjectWorkspaceService().Open(paths, DateTimeOffset.UtcNow);
        return new SwShPokemonWorkflowService(ReadSemanticSourceBytes).Load(project);
    }

    public SwShMovesWorkflow LoadSemanticExploreMoves(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var project = new ProjectWorkspaceService().Open(paths, DateTimeOffset.UtcNow);
        return new SwShMovesWorkflowService(ReadSemanticSourceBytes).Load(project);
    }

    public SwShTrainersWorkflow LoadBalanceLabTrainers(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var project = new ProjectWorkspaceService().Open(paths, DateTimeOffset.UtcNow);
        return SwShTrainersWorkflowService.CreateBounded(ReadSemanticSourceBytes).Load(project);
    }

    public SwShEncountersWorkflow LoadBalanceLabEncounters(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var project = new ProjectWorkspaceService().Open(paths, DateTimeOffset.UtcNow);
        return SwShEncountersWorkflowService.CreateBounded(
            ReadSemanticSourceBytes,
            checked((int)MaximumSemanticSourceBytesPerFile)).Load(project);
    }

    public SwShItemsEditResult UpdateItemFieldsFreshBounded(
        ProjectPaths paths,
        EditSession? session,
        IReadOnlyList<SwShItemFieldUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(updates);
        var workspace = new ProjectWorkspaceService();
        var workflow = new SwShItemsWorkflowService(ReadSemanticSourceBytes);
        return new SwShItemsEditSessionService(workspace, workflow)
            .UpdateFields(paths, session, updates);
    }

    public SwShPokemonEditResult UpdatePokemonFieldsFreshBounded(
        ProjectPaths paths,
        EditSession? session,
        IReadOnlyList<SwShPokemonFieldUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(updates);
        var workspace = new ProjectWorkspaceService();
        var workflow = new SwShPokemonWorkflowService(ReadSemanticSourceBytes);
        return new SwShPokemonEditSessionService(workspace, workflow)
            .UpdateFields(paths, session, updates);
    }

    public SwShMovesEditResult UpdateMoveFieldsFreshBounded(
        ProjectPaths paths,
        EditSession? session,
        IReadOnlyList<SwShMoveFieldUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(updates);
        var workspace = new ProjectWorkspaceService();
        var workflow = new SwShMovesWorkflowService(ReadSemanticSourceBytes);
        return new SwShMovesEditSessionService(workspace, workflow)
            .UpdateFields(paths, session, updates);
    }

    public SwShEncountersEditResult UpdateEncounterSlotFieldsFreshBounded(
        ProjectPaths paths,
        EditSession? session,
        IReadOnlyList<SwShEncounterSlotFieldUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(updates);
        var workspace = new ProjectWorkspaceService();
        var workflow = SwShEncountersWorkflowService.CreateBounded(
            ReadSemanticSourceBytes,
            checked((int)MaximumSemanticSourceBytesPerFile));
        return new SwShEncountersEditSessionService(workspace, workflow)
            .UpdateSlotFields(paths, session, updates);
    }

    public SwShGameModuleWorkflowBatch LoadGameModuleSourcesFreshBounded(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new SwShGameModuleWorkflowService().LoadFreshBounded(paths);
    }

    public SwShPokemonEditResult ReadPokemonEffectiveFreshBounded(
        ProjectPaths paths,
        EditSession? session)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var workspace = new ProjectWorkspaceService();
        var workflow = new SwShPokemonWorkflowService(ReadSemanticSourceBytes);
        return new SwShPokemonEditSessionService(workspace, workflow)
            .ReadEffective(paths, session);
    }

    public SwShPokemonEditResult UpdatePokemonLearnsetFreshBounded(
        ProjectPaths paths,
        EditSession? session,
        int personalId,
        string action,
        int? slot,
        int? moveId,
        int? level)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var workspace = new ProjectWorkspaceService();
        var workflow = new SwShPokemonWorkflowService(ReadSemanticSourceBytes);
        return new SwShPokemonEditSessionService(workspace, workflow)
            .UpdateLearnset(paths, session, personalId, action, slot, moveId, level);
    }

    public SwShTrainersEditResult ReadTrainersEffectiveFreshBounded(
        ProjectPaths paths,
        EditSession? session)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var workspace = new ProjectWorkspaceService();
        var workflow = SwShTrainersWorkflowService.CreateBounded(ReadSemanticSourceBytes);
        return new SwShTrainersEditSessionService(workspace, workflow)
            .ReadEffective(paths, session);
    }

    public SwShTrainersEditResult UpdateTrainerFieldsFreshBounded(
        ProjectPaths paths,
        EditSession? session,
        IReadOnlyList<SwShTrainerFieldUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(updates);
        var workspace = new ProjectWorkspaceService();
        var workflow = SwShTrainersWorkflowService.CreateBounded(ReadSemanticSourceBytes);
        return new SwShTrainersEditSessionService(workspace, workflow)
            .UpdateFields(paths, session, updates);
    }

    public ChangePlan CreateGuidedChangePlanFreshBounded(
        ProjectPaths paths,
        EditSession session)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(session);
        var domain = session.PendingEdits
            .Select(edit => edit.Domain)
            .Distinct(StringComparer.Ordinal)
            .SingleOrDefault();
        var workspace = new ProjectWorkspaceService();
        var plan = domain switch
        {
            "workflow.items" => new SwShItemsEditSessionService(
                    workspace,
                    new SwShItemsWorkflowService(ReadSemanticSourceBytes))
                .CreateChangePlan(paths, session),
            "workflow.pokemon" => new SwShPokemonEditSessionService(
                    workspace,
                    new SwShPokemonWorkflowService(ReadSemanticSourceBytes))
                .CreateChangePlan(paths, session),
            "workflow.moves" => new SwShMovesEditSessionService(
                    workspace,
                    new SwShMovesWorkflowService(ReadSemanticSourceBytes))
                .CreateChangePlan(paths, session),
            "workflow.encounters" => new SwShEncountersEditSessionService(
                    workspace,
                    SwShEncountersWorkflowService.CreateBounded(
                        ReadSemanticSourceBytes,
                        checked((int)MaximumSemanticSourceBytesPerFile)))
                .CreateChangePlan(paths, session),
            _ => throw new InvalidOperationException(
                "Generated review supports exactly one verified Sword/Shield workflow domain per plan."),
        };
        return SwShChangePlanSourceGuard.CaptureBounded(
            paths,
            plan,
            MaximumSemanticSourceBytesPerFile,
            MaximumSemanticSourceBytes);
    }

    private static bool IsSemanticExploreSource(string relativePath)
    {
        return string.Equals(relativePath, SwShItemsWorkflowService.ItemDataPath, StringComparison.OrdinalIgnoreCase)
            || string.Equals(relativePath, SwShPokemonWorkflowService.PersonalDataPath, StringComparison.OrdinalIgnoreCase)
            || string.Equals(relativePath, SwShPokemonWorkflowService.LearnsetDataPath, StringComparison.OrdinalIgnoreCase)
            || relativePath.StartsWith(
                SwShPokemonWorkflowService.EvolutionDataDirectory.TrimEnd('/') + '/',
                StringComparison.OrdinalIgnoreCase)
            || relativePath.StartsWith(
                SwShMovesWorkflowService.MoveDataDirectory.TrimEnd('/') + '/',
                StringComparison.OrdinalIgnoreCase)
            || relativePath.StartsWith(
                SwShTrainersWorkflowService.TrainerDataRootPath.TrimEnd('/') + '/',
                StringComparison.OrdinalIgnoreCase)
            || relativePath.StartsWith(
                SwShTrainersWorkflowService.TrainerPokeRootPath.TrimEnd('/') + '/',
                StringComparison.OrdinalIgnoreCase)
            || relativePath.StartsWith(
                SwShTrainersWorkflowService.TrainerClassRootPath.TrimEnd('/') + '/',
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                relativePath,
                SwShEncountersWorkflowService.WildDataPath,
                StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/itemname.dat", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/wazaname.dat", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/wazainfo.dat", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/monsname.dat", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/tokusei.dat", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/typename.dat", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/trname.dat", StringComparison.OrdinalIgnoreCase)
            || relativePath.EndsWith("/common/trtype.dat", StringComparison.OrdinalIgnoreCase);
    }

    private static SemanticFingerprintSource PrepareSemanticFingerprintSource(
        ProjectPaths paths,
        string relativePath,
        bool exists,
        bool layered,
        ref int sourceCount,
        ref long sourceBytes,
        List<SemanticFingerprintRead> reads)
    {
        if (!exists)
        {
            return new SemanticFingerprintSource(layered, Exists: false, ReadIndex: -1, PreparationError: null);
        }

        if (++sourceCount > MaximumSemanticSourceFiles)
        {
            return new SemanticFingerprintSource(
                layered,
                Exists: true,
                ReadIndex: -1,
                ExceptionDispatchInfo.Capture(new InvalidDataException(
                    "The semantic source file count exceeds its bounded limit.")));
        }

        try
        {
            var root = layered
                ? paths.OutputRootPath
                : relativePath.StartsWith("romfs/", StringComparison.OrdinalIgnoreCase)
                    ? paths.BaseRomFsPath
                    : relativePath.StartsWith("exefs/", StringComparison.OrdinalIgnoreCase)
                        ? paths.BaseExeFsPath
                        : throw new InvalidDataException("A semantic base source path is outside a configured source root.");
            var child = layered
                ? relativePath
                : relativePath.StartsWith("romfs/", StringComparison.OrdinalIgnoreCase)
                    ? relativePath["romfs/".Length..]
                    : relativePath.StartsWith("exefs/", StringComparison.OrdinalIgnoreCase)
                        ? relativePath["exefs/".Length..]
                        : throw new InvalidDataException("A semantic base source path is outside a configured source root.");
            if (string.IsNullOrWhiteSpace(root))
            {
                throw new InvalidDataException("A semantic source root is unavailable.");
            }

            var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            var fullPath = Path.GetFullPath(Path.Combine(
                normalizedRoot,
                child.Replace('/', Path.DirectorySeparatorChar)));
            var relative = Path.GetRelativePath(normalizedRoot, fullPath);
            if (Path.IsPathRooted(relative)
                || relative == ".."
                || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                throw new InvalidDataException("A semantic source path escapes its configured root.");
            }

            var file = new FileInfo(fullPath);
            file.Refresh();
            if (!file.Exists
                || (file.Attributes & FileAttributes.ReparsePoint) != 0
                || !string.IsNullOrEmpty(file.LinkTarget))
            {
                throw new InvalidDataException("A semantic source file is missing or linked.");
            }

            var observedLength = file.Length;
            if (observedLength < 0
                || observedLength > MaximumSemanticFingerprintBytesPerFile
                || observedLength > MaximumSemanticFingerprintBytes - sourceBytes)
            {
                throw new InvalidDataException("The semantic source bytes exceed their bounded limit.");
            }

            var readIndex = reads.Count;
            reads.Add(new SemanticFingerprintRead(fullPath, observedLength));
            sourceBytes = checked(sourceBytes + observedLength);
            return new SemanticFingerprintSource(layered, Exists: true, readIndex, PreparationError: null);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new SemanticFingerprintSource(
                layered,
                Exists: true,
                ReadIndex: -1,
                ExceptionDispatchInfo.Capture(exception));
        }
    }

    private static SemanticFingerprintObservation[] CaptureSemanticFingerprintObservations(
        IReadOnlyList<SemanticFingerprintRead> reads)
    {
        var observations = new SemanticFingerprintObservation[reads.Count];
        if (reads.Count == 0)
        {
            return observations;
        }

        _ = BoundedParallel.For(
            reads.Count,
            SemanticFingerprintPolicy,
            readIndex => observations[readIndex] = CaptureSemanticFingerprintObservation(reads[readIndex]));
        return observations;
    }

    private static SemanticFingerprintObservation CaptureSemanticFingerprintObservation(
        SemanticFingerprintRead read)
    {
        try
        {
            var file = new FileInfo(read.FullPath);
            file.Refresh();
            if (!file.Exists
                || (file.Attributes & FileAttributes.ReparsePoint) != 0
                || !string.IsNullOrEmpty(file.LinkTarget))
            {
                throw new InvalidDataException("A semantic source file is missing or linked.");
            }

            using var stream = new FileStream(
                read.FullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 128 * 1_024,
                FileOptions.SequentialScan);
            var observedLength = stream.Length;
            if (observedLength < 0 || observedLength > MaximumSemanticFingerprintBytesPerFile)
            {
                throw new InvalidDataException("The semantic source bytes exceed their bounded limit.");
            }

            if (observedLength != read.ExpectedLength)
            {
                throw new InvalidDataException("The semantic source changed while it was observed.");
            }

            var digest = Convert.ToHexStringLower(SHA256.HashData(stream));
            if (stream.Length != observedLength)
            {
                throw new InvalidDataException("The semantic source changed while it was observed.");
            }

            return new SemanticFingerprintObservation(observedLength, digest, Error: null);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new SemanticFingerprintObservation(
                Length: 0,
                Digest: string.Empty,
                ExceptionDispatchInfo.Capture(exception));
        }
    }

    private static void AppendSemanticGraphSource(
        IncrementalHash hash,
        SemanticFingerprintSource source,
        IReadOnlyList<SemanticFingerprintObservation> observations,
        ref long sourceBytes)
    {
        AppendSemanticSourceHash(hash, source.Layered ? "layered" : "base");
        if (!source.Exists)
        {
            AppendSemanticSourceHash(hash, "missing");
            return;
        }

        source.PreparationError?.Throw();
        var observation = observations[source.ReadIndex];
        observation.Error?.Throw();
        if (observation.Length > MaximumSemanticFingerprintBytes - sourceBytes)
        {
            throw new InvalidDataException("The semantic source bytes exceed their bounded limit.");
        }

        AppendSemanticSourceHash(hash, observation.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        AppendSemanticSourceHash(hash, observation.Digest);
        sourceBytes = checked(sourceBytes + observation.Length);
    }

    private static byte[] ReadSemanticSourceBytes(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 128 * 1_024,
            FileOptions.SequentialScan);
        var observedLength = stream.Length;
        if (observedLength < 0 || observedLength > MaximumSemanticSourceBytesPerFile)
        {
            throw new InvalidDataException("The semantic source file exceeds its bounded limit.");
        }

        var bytes = new byte[checked((int)observedLength)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || stream.Length != observedLength)
        {
            throw new InvalidDataException("The semantic source file changed while it was read.");
        }

        return bytes;
    }

    private static void AppendSemanticSourceHash(IncrementalHash hash, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        hash.AppendData(Encoding.UTF8.GetBytes(
            bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        hash.AppendData("\n"u8);
        hash.AppendData(bytes);
        hash.AppendData("\n"u8);
    }

    private sealed record SemanticFingerprintEntry(
        string RelativePath,
        SemanticFingerprintSource Base,
        SemanticFingerprintSource Layered);

    private sealed record SemanticFingerprintSource(
        bool Layered,
        bool Exists,
        int ReadIndex,
        ExceptionDispatchInfo? PreparationError);

    private sealed record SemanticFingerprintRead(string FullPath, long ExpectedLength);

    private sealed record SemanticFingerprintObservation(
        long Length,
        string Digest,
        ExceptionDispatchInfo? Error);

    public SwShCacheStatus GetCacheStatus(ProjectPaths? paths = null, bool beginWarmup = false)
    {
        var project = paths is null ? null : OpenCacheWarmupProject(paths);
        var activeSource = CapturePlacementCacheSourceIdentity(project);
        var status = cacheManager.GetStatus(activeSource);
        if (beginWarmup && project is not null && status.Settings.Mode != SwShCacheMode.Minimal)
        {
            // Project Setup needs the work count before hashing any text categories.
            // A full status query still verifies every artifact before returning.
            EnsureCacheWarmupProject(project);
            var targets = CreateCacheWarmupTargets(project, activeSource, status.Settings.Mode);
            lock (cacheWarmupSyncRoot)
            {
                warmedCacheKeys.Clear();
                preparedWarmupTargetKeys.Clear();
                verifyCacheTargetsInBatches = targets.Count > 0;
            }
            return WithCacheWarmupCounts(status, 0, targets.Count);
        }
        return AddCacheWarmupStatus(status, project, activeSource, refreshPrepared: true);
    }

    public SwShCacheStatus UpdateCacheSettings(
        SwShCacheMode mode,
        long maxCacheSizeBytes,
        ProjectPaths? activePaths = null)
    {
        var project = activePaths is null ? null : OpenCacheWarmupProject(activePaths);
        var activeSource = CapturePlacementCacheSourceIdentity(project);
        var previousSettings = cacheManager.GetSettings();
        var status = cacheManager.UpdateSettings(mode, maxCacheSizeBytes, activeSource);
        if (previousSettings.Mode != status.Settings.Mode)
        {
            ClearMemoryCaches(clearReusableDataCaches: true);
            ClearCacheWarmupState();
        }
        else if (previousSettings.MaxCacheSizeBytes != status.Settings.MaxCacheSizeBytes)
        {
            ClearCacheWarmupState();
        }

        return AddCacheWarmupStatus(status, project, activeSource);
    }

    public SwShCacheStatus ClearCache(ProjectPaths? activePaths = null)
    {
        var project = activePaths is null ? null : OpenCacheWarmupProject(activePaths);
        var activeSource = CapturePlacementCacheSourceIdentity(project);
        var status = cacheManager.Clear(activeSource);
        ClearMemoryCaches(clearReusableDataCaches: true);
        ClearCacheWarmupState();
        return AddCacheWarmupStatus(status, project, activeSource);
    }

    public SwShCacheStatus WarmupCacheStep(ProjectPaths paths, int stepIndex)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var status = cacheManager.GetStatus();
        if (status.Settings.Mode == SwShCacheMode.Minimal)
        {
            return AddCacheWarmupStatus(status, project: null, activeSource: null);
        }

        var project = OpenCacheWarmupProject(paths);
        EnsureCacheWarmupProject(project);
        var activeSource = cachePlacementWorkflowService.CaptureCatalogCacheSourceIdentity(project);
        var targets = CreateCacheWarmupTargets(project, activeSource, status.Settings.Mode);
        if (stepIndex < 0 || stepIndex >= targets.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stepIndex),
                stepIndex,
                $"Sword/Shield cache warmup step must be between 0 and {Math.Max(0, targets.Count - 1)}.");
        }

        bool incremental;
        lock (cacheWarmupSyncRoot)
        {
            incremental = verifyCacheTargetsInBatches;
        }
        if (incremental)
        {
            // Validation and output writes may have discarded the lazy source identities.
            // Reconnect the completed prefix to its verified keys before counting this
            // batch. Unvisited categories still wait for their own step.
            for (var i = 0; i < stepIndex; i++)
            {
                _ = targets[i].Value;
            }
        }
        else
        {
            RefreshPreparedTargets(targets.Select(target => target.Value).ToArray());
        }

        // Include source hashing and disk verification in the batch budget, even on a
        // fully cached restart. Give the ordered bridge back to foreground work regularly.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var performance = status.Settings.Mode == SwShCacheMode.Performance;
        var timeBudget = performance ? 250 : 100;
        var batchLimit = incremental && !performance ? 2 : 8;
        var processed = 0;
        for (var offset = 0; offset < targets.Count; offset++)
        {
            var target = targets[(stepIndex + offset) % targets.Count].Value;
            lock (cacheWarmupSyncRoot)
            {
                if (warmedCacheKeys.Contains(target.Key)) continue;
            }
            if (incremental && IsCacheTargetPrepared(target))
            {
                MarkCacheTargetWarmed(target.Key);
            }
            else if (target.TextTarget is null)
            {
                cachePlacementWorkflowService.OpenCatalog(project);
                MarkCacheTargetWarmed(target.Key);
            }
            else if (textWorkflowService.WarmupCache(project, target.TextTarget))
            {
                MarkCacheTargetWarmed(target.Key);
            }

            if (++processed >= batchLimit || stopwatch.ElapsedMilliseconds >= timeBudget) break;
        }

        var updated = cacheManager.GetStatus(activeSource);
        lock (cacheWarmupSyncRoot)
        {
            var completed = targets.Count(target => target.IsValueCreated && warmedCacheKeys.Contains(target.Value.Key));
            if (completed == targets.Count)
            {
                verifyCacheTargetsInBatches = false;
                preparedWarmupTargetKeys.Clear();
                preparedWarmupTargetKeys.UnionWith(targets.Select(target => target.Value.Key));
            }
            return WithCacheWarmupCounts(updated, completed, targets.Count);
        }
    }

    public SwShPlacementCatalog OpenPlacementCatalog(OpenedProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return placementWorkflowService.OpenCatalog(project);
    }

    public void ClearMemoryCaches(bool clearReusableDataCaches = true)
    {
        projectWorkspaceService.ClearMemoryCache();
        cacheWarmupWorkspaceService.ClearMemoryCache();
        pokemonWorkflowService.ClearMemoryCache();
        placementWorkflowService.ClearMemoryCache(clearReusableDataCaches);
        cachePlacementWorkflowService.ClearMemoryCache(clearReusableDataCaches);
        textWorkflowService.ClearMemoryCache();
        if (clearReusableDataCaches)
        {
            parsedDataCache.Clear();
        }

        // Editor snapshots are disposable independently of completed cache preparation.
        // Review, apply and project refresh must not restart an active warmup run.
        lock (cacheWarmupSyncRoot)
        {
            cacheWarmupSourceProject = null;
            cacheWarmupBaseProject = null;
            cacheWarmupTextTargetsProject = null;
            cacheWarmupTextTargets = null;
        }
    }

    private SwShCacheSourceIdentity? CapturePlacementCacheSourceIdentity(OpenedProject? project)
    {
        return project is null ? null : cachePlacementWorkflowService.CaptureCatalogCacheSourceIdentity(project);
    }

    private OpenedProject CreateCacheWarmupProject(OpenedProject project)
    {
        // Persistent preparation is derived from vanilla sources. Output overrides stay
        // live in editor workflows and do not replace the background cache work plan.
        lock (cacheWarmupSyncRoot)
        {
            if (ReferenceEquals(cacheWarmupSourceProject, project) && cacheWarmupBaseProject is not null)
            {
                return cacheWarmupBaseProject;
            }

            var entries = project.FileGraph.Entries
                .Where(entry => entry.BaseFile is not null)
                .Select(entry => entry with { LayeredFile = null, State = ProjectFileGraphEntryState.BaseOnly })
                .ToArray();
            cacheWarmupSourceProject = project;
            cacheWarmupBaseProject = project with { FileGraph = new ProjectFileGraph(entries) };
            return cacheWarmupBaseProject;
        }
    }

    private OpenedProject OpenCacheWarmupProject(ProjectPaths paths) =>
        CreateCacheWarmupProject(cacheWarmupWorkspaceService.Open(paths with { OutputRootPath = null }));

    private bool IsCacheTargetPrepared(CacheWarmupTarget target) =>
        target.TextTarget is null
            ? cachePlacementWorkflowService.IsCachePrepared(target.Source)
            : textWorkflowService.IsCachePrepared(target.Source, target.TextTarget);

    private void RefreshPreparedTargets(IReadOnlyList<CacheWarmupTarget> targets, bool force = false)
    {
        lock (cacheWarmupSyncRoot)
        {
            if (!force && preparedWarmupTargetKeys.SetEquals(targets.Select(target => target.Key))) return;
        }
        foreach (var target in targets)
        {
            var ready = IsCacheTargetPrepared(target);
            lock (cacheWarmupSyncRoot)
            {
                if (ready) warmedCacheKeys.Add(target.Key);
                else warmedCacheKeys.Remove(target.Key);
            }
        }
        lock (cacheWarmupSyncRoot)
        {
            preparedWarmupTargetKeys.Clear();
            preparedWarmupTargetKeys.UnionWith(targets.Select(target => target.Key));
        }
    }

    private SwShCacheStatus AddCacheWarmupStatus(
        SwShCacheStatus status,
        OpenedProject? project,
        SwShCacheSourceIdentity? activeSource,
        bool refreshPrepared = false)
    {
        if (status.Settings.Mode == SwShCacheMode.Minimal || project is null)
        {
            return status with
            {
                WarmupCompleted = 0,
                WarmupTotal = 0,
                ProgressPercent = 0,
            };
        }

        EnsureCacheWarmupProject(project);
        var targets = CreateCacheWarmupTargets(project, activeSource, status.Settings.Mode)
            .Select(target => target.Value).ToArray();
        RefreshPreparedTargets(targets, force: refreshPrepared);
        int completed;
        lock (cacheWarmupSyncRoot)
        {
            warmedCacheKeys.IntersectWith(targets.Select(target => target.Key));
            completed = targets.Count(target => warmedCacheKeys.Contains(target.Key));
        }

        return WithCacheWarmupCounts(status, completed, targets.Length);
    }

    private static SwShCacheStatus WithCacheWarmupCounts(SwShCacheStatus status, int completed, int total)
    {
        var isWarmed = total > 0 && completed >= total;
        var progressPercent = total == 0 ? 0 : (int)Math.Clamp(completed * 100L / total, 0, 100);

        return status with
        {
            WarmupCompleted = completed,
            WarmupTotal = total,
            ProgressPercent = progressPercent,
            Phase = isWarmed ? "Cache ready" : "Ready to cache",
            Message = isWarmed
                ? "Sword/Shield Placement and Text cache is ready."
                : "Sword/Shield Placement and Text cache is ready to warm.",
        };
    }

    private IReadOnlyList<Lazy<CacheWarmupTarget>> CreateCacheWarmupTargets(
        OpenedProject project,
        SwShCacheSourceIdentity? placementSource,
        SwShCacheMode mode)
    {
        var targets = new List<Lazy<CacheWarmupTarget>>();

        lock (cacheWarmupSyncRoot)
        {
            // Reuse verified text identities for this source snapshot. Rebuilding every
            // category before and after each item makes preparation scale quadratically.
            if (!ReferenceEquals(cacheWarmupTextTargetsProject, project)
                || cacheWarmupTextTargetsMode != mode
                || cacheWarmupTextTargets is null)
            {
                cacheWarmupTextTargets = textWorkflowService
                    .CreateCacheWarmupTargets(project, mode)
                    .Select(target => new Lazy<CacheWarmupTarget>(() =>
                    {
                        var source = textWorkflowService.GetCacheWarmupSourceIdentity(project, target);
                        return new CacheWarmupTarget(CreateTextWarmupKey(project, target, source), target, source);
                    }, LazyThreadSafetyMode.PublicationOnly))
                    .ToArray();
                cacheWarmupTextTargetsProject = project;
                cacheWarmupTextTargetsMode = mode;
            }

            targets.AddRange(cacheWarmupTextTargets);
            if (placementSource is not null)
            {
                // Let the smaller categories report progress before the large catalog build.
                var placement = new CacheWarmupTarget(
                    CreatePlacementWarmupKey(project, placementSource), TextTarget: null, placementSource);
                targets.Insert(verifyCacheTargetsInBatches ? targets.Count : 0, new Lazy<CacheWarmupTarget>(placement));
            }
        }
        return targets;
    }

    private void MarkCacheTargetWarmed(string key)
    {
        lock (cacheWarmupSyncRoot)
        {
            warmedCacheKeys.Add(key);
        }
    }

    private void ClearCacheWarmupState()
    {
        lock (cacheWarmupSyncRoot)
        {
            warmedCacheKeys.Clear();
            preparedWarmupTargetKeys.Clear();
            verifyCacheTargetsInBatches = false;
            activeCacheWarmupProjectId = null;
            cacheWarmupTextTargetsProject = null;
            cacheWarmupTextTargets = null;
        }
    }

    private void EnsureCacheWarmupProject(OpenedProject project)
    {
        lock (cacheWarmupSyncRoot)
        {
            if (activeCacheWarmupProjectId == project.Id)
            {
                return;
            }

            warmedCacheKeys.Clear();
            preparedWarmupTargetKeys.Clear();
            verifyCacheTargetsInBatches = false;
            activeCacheWarmupProjectId = project.Id;
        }
    }

    private static string CreatePlacementWarmupKey(
        OpenedProject project,
        SwShCacheSourceIdentity source)
    {
        return $"{project.Id}:placement:{CreateCacheIdentityKey(source)}";
    }

    private static string CreateTextWarmupKey(
        OpenedProject project,
        SwShTextWorkflowService.SwShTextCacheWarmupTarget target,
        SwShCacheSourceIdentity source)
    {
        return $"{project.Id}:text:{target.Language}:{target.CategoryId}:{CreateCacheIdentityKey(source)}";
    }

    private sealed record CacheWarmupTarget(
        string Key,
        SwShTextWorkflowService.SwShTextCacheWarmupTarget? TextTarget,
        SwShCacheSourceIdentity Source);

    private static string CreateCacheIdentityKey(SwShCacheSourceIdentity source)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendCacheIdentityValue(hash, source.CacheSchemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        AppendCacheIdentityValue(hash, source.ParserVersion);
        AppendCacheIdentityValue(hash, ((int)source.SelectedGame).ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var file in source.Sources)
        {
            AppendCacheIdentityValue(hash, file.FullPath);
            AppendCacheIdentityValue(hash, ((int)file.SourceLayer).ToString(System.Globalization.CultureInfo.InvariantCulture));
            AppendCacheIdentityValue(hash, file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            AppendCacheIdentityValue(hash, file.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            AppendCacheIdentityValue(hash, file.Sha256);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void AppendCacheIdentityValue(IncrementalHash hash, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        hash.AppendData(BitConverter.GetBytes(bytes.Length));
        hash.AppendData(bytes);
    }

    public SwShMovesWorkflow LoadMoves(ProjectPaths paths, IReadOnlyList<int>? recordIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (recordIndices is not null && (recordIndices.Count is < 1 or > 10000 || recordIndices.Any(index => index < 0)))
            throw new ArgumentException("Record indices must contain between one and 10000 nonnegative indices.", nameof(recordIndices));
        return recordIndices is null ? movesWorkflowService.Load(project)
            : movesWorkflowService.LoadForEditing(project, recordIndices.ToHashSet());
    }

    public SwShTextWorkflow LoadText(
        ProjectPaths paths,
        SwShTextWorkflowQuery? query = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return textWorkflowService.Load(project, query);
    }

    public SwShTrainersWorkflow LoadTrainers(ProjectPaths paths, IReadOnlyList<int>? trainerIds = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (trainerIds is not null && (trainerIds.Count == 0 || trainerIds.Any(id => id < 0)))
            throw new ArgumentException("Trainer IDs must be a nonempty list of nonnegative IDs.", nameof(trainerIds));

        return trainerIds is null
            ? trainersWorkflowService.Load(project)
            : trainersWorkflowService.LoadForEditing(project, trainerIds.ToHashSet(),
                includeClassOwnership: false, includeMoveOptions: false);
    }

    public SwShGiftPokemonWorkflow LoadGiftPokemon(ProjectPaths paths, IReadOnlyList<int>? recordIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (recordIndices is not null && (recordIndices.Count is < 1 or > 10000 || recordIndices.Any(index => index < 0)))
            throw new ArgumentException("Record indices must contain between one and 10000 nonnegative indices.", nameof(recordIndices));
        return recordIndices is null ? giftPokemonWorkflowService.Load(project)
            : giftPokemonWorkflowService.LoadForEditing(project, recordIndices.ToHashSet());
    }

    public SwShStaticEncountersWorkflow LoadStaticEncounters(ProjectPaths paths, IReadOnlyList<int>? recordIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (recordIndices is not null && (recordIndices.Count is < 1 or > 10000 || recordIndices.Any(index => index < 0)))
            throw new ArgumentException("Record indices must contain between one and 10000 nonnegative indices.", nameof(recordIndices));
        return recordIndices is null ? staticEncountersWorkflowService.Load(project)
            : staticEncountersWorkflowService.LoadForEditing(project, recordIndices.ToHashSet());
    }

    public SwShTradePokemonWorkflow LoadTradePokemon(ProjectPaths paths, IReadOnlyList<int>? recordIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (recordIndices is not null && (recordIndices.Count is < 1 or > 10000 || recordIndices.Any(index => index < 0)))
            throw new ArgumentException("Record indices must contain between one and 10000 nonnegative indices.", nameof(recordIndices));
        return recordIndices is null ? tradePokemonWorkflowService.Load(project)
            : tradePokemonWorkflowService.LoadForEditing(project, recordIndices.ToHashSet());
    }

    public SwShRentalPokemonWorkflow LoadRentalPokemon(ProjectPaths paths, IReadOnlyList<int>? recordIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (recordIndices is not null && (recordIndices.Count is < 1 or > 10000 || recordIndices.Any(index => index < 0)))
            throw new ArgumentException("Record indices must contain between one and 10000 nonnegative indices.", nameof(recordIndices));
        return recordIndices is null ? rentalPokemonWorkflowService.Load(project)
            : rentalPokemonWorkflowService.LoadForEditing(project, recordIndices.ToHashSet());
    }

    public SwShDynamaxAdventuresWorkflow LoadDynamaxAdventures(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return dynamaxAdventuresWorkflowService.Load(project);
    }

    public SwShShopsWorkflow LoadShops(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return shopsWorkflowService.Load(project);
    }

    public SwShEncountersWorkflow LoadEncounters(ProjectPaths paths, IReadOnlyList<string>? tableIds = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (tableIds is not null && (tableIds.Count is < 1 or > 10000 || tableIds.Any(string.IsNullOrWhiteSpace)))
            throw new ArgumentException("Table IDs must contain between one and 10000 nonempty IDs.", nameof(tableIds));
        return tableIds is null ? encountersWorkflowService.Load(project)
            : encountersWorkflowService.LoadForEditing(project, tableIds.ToHashSet(StringComparer.Ordinal));
    }

    public SwShRaidRewardsWorkflow LoadRaidRewards(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return raidRewardsWorkflowService.Load(project);
    }

    public SwShRaidRewardsWorkflow LoadRaidBonusRewards(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return raidRewardsWorkflowService.LoadBonus(project);
    }

    public SwShRaidBattlesWorkflow LoadRaidBattles(ProjectPaths paths, IReadOnlyList<string>? tableIds = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        if (tableIds is { Count: 0 or > 10000 } || tableIds?.Any(string.IsNullOrWhiteSpace) == true)
            throw new ArgumentException("Selected table IDs must contain between 1 and 10000 nonempty IDs.", nameof(tableIds));
        return tableIds is null ? raidBattlesWorkflowService.Load(project)
            : raidBattlesWorkflowService.LoadForEditing(project, tableIds.ToHashSet(StringComparer.Ordinal));
    }

    public SwShPlacementWorkflow LoadPlacement(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return placementWorkflowService.Load(project);
    }

    public SwShBehaviorWorkflow LoadBehavior(ProjectPaths paths, IReadOnlyList<int>? entryIndices = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return entryIndices is null ? behaviorWorkflowService.Load(project) : behaviorWorkflowService.LoadForEditing(project, entryIndices.ToHashSet());
    }

    public SwShFlagworkSaveWorkflow LoadFlagworkSave(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return flagworkSaveWorkflowService.Load(project);
    }

    public SwShExeFsPatchWorkflow LoadExeFsPatches(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return exeFsPatchWorkflowService.Load(project);
    }

    public SwShBagHookWorkflow LoadBagHook(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return bagHookWorkflowService.Load(project);
    }

    public SwShCatchCapWorkflow LoadCatchCap(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return catchCapWorkflowService.Load(project);
    }

    public SwShHyperTrainingWorkflow LoadHyperTraining(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return hyperTrainingWorkflowService.Load(project);
    }

    public SwShIvScreenWorkflow LoadIvScreen(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return ivScreenWorkflowService.Load(project);
    }

    public SwShTypeChartWorkflow LoadTypeChart(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return typeChartWorkflowService.Load(project);
    }

    public SwShShinyRateWorkflow LoadShinyRate(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return shinyRateWorkflowService.Load(project);
    }

    public SwShFairyGymBoostsWorkflow LoadFairyGymBoosts(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return fairyGymBoostsWorkflowService.Load(project);
    }

    public SwShGymUniformRemovalWorkflow LoadGymUniformRemoval(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return gymUniformRemovalWorkflowService.Load(project);
    }

    public SwShFashionUnlockWorkflow LoadFashionUnlock(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return fashionUnlockWorkflowService.Load(project);
    }

    public SwShRoyalCandyWorkflow LoadRoyalCandy(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return royalCandyWorkflowService.Load(project);
    }

    public SwShStartingItemsWorkflow LoadStartingItems(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return startingItemsWorkflowService.Load(project);
    }

    public SwShNpcItemGiftWorkflow LoadNpcItemGift(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return npcItemGiftWorkflowService.Load(project);
    }

    public SwShBattleCafeRewardsWorkflow LoadBattleCafeRewards(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return battleCafeRewardsWorkflowService.Load(project);
    }

    public SwShSpreadsheetImportWorkflow LoadSpreadsheetImport(ProjectPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var project = projectWorkspaceService.Open(paths);

        return spreadsheetImportWorkflowService.Load(project);
    }

    public SwShModMergerWorkflow LoadModMerger(
        ProjectPaths paths,
        string? modDirectory1,
        string? modDirectory2)
    {
        ArgumentNullException.ThrowIfNull(paths);

        return modMergerWorkflowService.Load(paths, modDirectory1, modDirectory2);
    }
}
