// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Projects;
using KM.Formats.Executable;
using KM.SwSh.GymUniformRemoval;
using KM.SwSh.HyperTraining;
using KM.SwSh.ShinyRate;
using KM.SwSh.HeldItemChance;
using KM.SwSh.GameOptions;

namespace KM.SwSh.ExeFs;

public sealed record SwShExecutableMergeRegion(string Owner, int Offset, int Length);

/// <summary>Game owned settings and reservations used by executable composition.</summary>
public static class SwShExecutableMergeSupport
{
    public static byte[] UpgradeKnownPatch(byte[] baseline, byte[] patch)
    {
        if (GameForBuild(Convert.ToHexString(NsoFile.Parse(baseline).BuildId)) is not { } game) return patch;
        try
        {
            return SwShGymUniformRemovalMainPatcher.AnalyzeIpsArtifact(patch, baseline, game).Kind == SwShGymUniformRemovalIpsArtifactKind.Legacy
                ? SwShGymUniformRemovalMainPatcher.CreateIpsPatch(baseline, game)
                : patch;
        }
        catch (InvalidDataException)
        {
            return patch;
        }
    }

    public static byte[] UpgradeKnownGymUniformRemoval(byte[] baseline, byte[] image, ProjectGame game)
    {
        var repaired = SwShGymUniformRemovalMainPatcher.RestoreMisplacedStubFromBase(image, baseline, game);
        return ReferenceEquals(repaired, image)
            ? image
            : SwShGymUniformRemovalMainPatcher.Apply(repaired, game);
    }

    public const string HyperScript = "romfs/bin/script/amx/hyper_training.amx";
    public const string HyperDialogue = "romfs/bin/message/English/script/sub_event_007.dat";

    public static ProjectGame? GameForBuild(string build) => build.TrimEnd('0').ToUpperInvariant() switch
    {
        "A3B75BCD3311385AEED67FBEEB79CBB7BF02F471" => ProjectGame.Sword,
        "A16802625E7826BF83B6F9708E475B912A9AB7DF" => ProjectGame.Shield,
        _ => null,
    };

    public static IReadOnlyList<SwShExecutableMergeRegion> Regions(string build)
    {
        var detected = GameForBuild(build);
        if (detected is null && build.Length is >= 16 and < 40 && build.Length % 2 == 0)
        {
            var matches = new[] { "A3B75BCD3311385AEED67FBEEB79CBB7BF02F471", "A16802625E7826BF83B6F9708E475B912A9AB7DF" }
                .Where(id => id.StartsWith(build, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length == 1) detected = GameForBuild(matches[0]);
        }
        if (detected is not { } game) return [];
        return SwShExeFsReservedRegionLedger.Regions.Select(r => r.Owner).Distinct()
            .SelectMany(owner => SwShExeFsReservedRegionLedger.MainTextRegionsForOwner(owner, game))
            .Where(r => !r.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Where(r => r.Rule != "requires-vanilla")
            .Select(r => new SwShExecutableMergeRegion(r.Owner, r.StartOffset!.Value, r.Length!.Value)).ToArray();
    }

    public static IReadOnlyList<SwShExecutableMergeRegion> RoRegions(string build) => GameForBuild(build) is not { } game ? [] :
        [new("Held Item Chance", SwShHeldItemChancePatcher.RateOffset, 6),
         new("Game Options", SwShGameOptionsPatcher.DescriptorsOffset, 16 * 56),
         .. ModelMemoryRegions(game, "main.ro")];

    public static IReadOnlyList<SwShExecutableMergeRegion> DataRegions(string build) => GameForBuild(build) is not { } game ? [] :
        [.. KM.SwSh.Restoration.SwShRestorationSoundMemoryPatcher.Reservations().Where(r => r.Area == "main.data")
            .Select(r => new SwShExecutableMergeRegion(r.Owner, r.StartOffset!.Value, r.Length!.Value)),
         .. ModelMemoryRegions(game, "main.data")];

    private static IEnumerable<SwShExecutableMergeRegion> ModelMemoryRegions(ProjectGame game, string area) =>
        KM.SwSh.Restoration.SwShRestorationModelMemoryPatcher.Reservations(game).Where(r => r.Area == area)
            .Select(r => new SwShExecutableMergeRegion(r.Owner, r.StartOffset!.Value, r.Length!.Value));

    public static int? HyperLevel(string path, byte[] bytes)
    {
        if (path.Equals("exefs/main", StringComparison.OrdinalIgnoreCase))
        {
            var state = SwShHyperTrainingMainPatcher.Analyze(bytes);
            return state.Kind is SwShHyperTrainingMainKind.NotInstalled or SwShHyperTrainingMainKind.CustomMinimumLevel ? state.MinimumLevel : null;
        }
        if (path.Equals(HyperScript, StringComparison.OrdinalIgnoreCase))
        {
            var state = SwShHyperTrainingAmxPatcher.Analyze(bytes);
            return state.Kind is SwShHyperTrainingScriptKind.NotInstalled or SwShHyperTrainingScriptKind.CustomMinimumLevel ? state.MinimumLevel : null;
        }
        if (path.Equals(HyperDialogue, StringComparison.OrdinalIgnoreCase))
        {
            var state = SwShHyperTrainingDialoguePatcher.Analyze(bytes);
            return state.Kind is SwShHyperTrainingDialogueKind.NotInstalled or SwShHyperTrainingDialogueKind.CustomMinimumLevel ? state.MinimumLevel : null;
        }
        return null;
    }

    public static byte[] SetHyperLevel(string path, byte[] bytes, int level) => path switch
    {
        "exefs/main" => SwShHyperTrainingMainPatcher.ApplyMinimumLevel(bytes, level, GameForBuild(Convert.ToHexString(NsoFile.Parse(bytes).BuildId))),
        HyperScript => SwShHyperTrainingAmxPatcher.ApplyMinimumLevel(bytes, level),
        HyperDialogue => SwShHyperTrainingDialoguePatcher.ApplyMinimumLevel(bytes, level),
        _ => throw new ArgumentException("Not a Hyper Training resource."),
    };

    // Only a complete, verified move expansion can change the BSS length.
    // All other header fields still go through the normal layout comparison.
    public static bool HasVerifiedMoveExpansion(NsoFile image) =>
        KM.SwSh.MoveRestoration.SwShMoveTablePatcher.HasVerifiedExpansion(image);

    public static bool IsValid(byte[] original, byte[] merged)
    {
        if (GameForBuild(Convert.ToHexString(NsoFile.Parse(original).BuildId)) is not { } game) return true;
        var beforeOptions = NsoFile.Parse(original);
        var afterOptions = NsoFile.Parse(merged);
        try
        {
            SwShItemEvolutionLevelPatcher.ValidateChanges(beforeOptions, afterOptions, game);
            if (!KM.SwSh.Restoration.SwShRestorationBattleHeapPatcher.ValidateChanges(beforeOptions, afterOptions, merged, game))
                return false;
        }
        catch (InvalidDataException) { return false; }
        if (KM.SwSh.Restoration.SwShRestorationModelMemoryPatcher.Reservations(game).Any(region =>
            !Segment(beforeOptions, region.Area).AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(Segment(afterOptions, region.Area).AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.Restoration.SwShRestorationModelMemoryPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.Restoration.SwShRestorationTableMemoryPatcher.Reservations().Any(region =>
            !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value))))
        {
            try { _ = KM.SwSh.Restoration.SwShRestorationTableMemoryPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.Restoration.SwShRestorationSpeciesPatcher.Reservations().Any(region =>
            !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.Restoration.SwShRestorationSpeciesPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.Restoration.SwShRestorationMegaItemProtection.Reservations().Any(region =>
            !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.Restoration.SwShRestorationMegaItemProtection.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.Restoration.SwShRestorationSoundMemoryPatcher.Reservations()
            .Where(region => game == ProjectGame.Sword || !region.FeatureId.Contains("-sword-", StringComparison.Ordinal))
            .Any(region => !(region.Area == "main.data" ? beforeOptions.Data : beforeOptions.Text).DecompressedData
                .AsSpan(region.StartOffset!.Value, region.Length!.Value).SequenceEqual(
                    (region.Area == "main.data" ? afterOptions.Data : afterOptions.Text).DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try
            {
                if (KM.SwSh.Restoration.SwShRestorationSoundMemoryPatcher.Read(merged, game).State
                    == KM.SwSh.Restoration.SwShRestorationSoundMemoryPatcher.Kind.Legacy256) return false;
            }
            catch (InvalidDataException) { return false; }
        }
        if (SwShGameOptionsPatcher.CreateReservations().Where(region =>
                !region.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Any(region => !(region.Area == "main.ro" ? beforeOptions.Ro : beforeOptions.Text).DecompressedData
                .AsSpan(region.StartOffset!.Value, region.Length!.Value).SequenceEqual(
                    (region.Area == "main.ro" ? afterOptions.Ro : afterOptions.Text).DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = SwShGameOptionsPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.Obedience.SwShObediencePatcher.CreateReservations()
            .Where(region => !region.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Any(region => !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.Obedience.SwShObediencePatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.ShakingTrees.SwShTreeQuantityPatcher.Reservations()
            .Where(region => !region.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Any(region => !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.ShakingTrees.SwShTreeQuantityPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        var originalRates = SwShHeldItemChancePatcher.Rates(NsoFile.Parse(original));
        if (KM.SwSh.YComm.SwShYCommMainPatcher.Reservations()
            .Where(region => !region.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Any(region => !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.YComm.SwShYCommMainPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.Weatherman.SwShWeathermanMainPatcher.Reservations()
            .Where(region => !region.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Any(region => !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.Weatherman.SwShWeathermanMainPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.PokemonFollowers.SwShPokemonFollowersMainPatcher.Reservations()
            .Where(region => !region.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Any(region => !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = KM.SwSh.PokemonFollowers.SwShPokemonFollowersMainPatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        if (KM.SwSh.MoveRestoration.SwShMoveTablePatcher.Reservations().Any(region =>
            {
                var before = region.Area == "main.ro" ? beforeOptions.Ro : beforeOptions.Text;
                var after = region.Area == "main.ro" ? afterOptions.Ro : afterOptions.Text;
                var offset = region.StartOffset!.Value;
                var length = region.Length!.Value;
                return !before.DecompressedData.AsSpan(offset, length).SequenceEqual(after.DecompressedData.AsSpan(offset, length));
            }))
        {
            try { _ = KM.SwSh.MoveRestoration.SwShMoveTablePatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        var mergedRates = SwShHeldItemChancePatcher.Rates(NsoFile.Parse(merged));
        if (!originalRates.SequenceEqual(mergedRates) || SwShHeldItemChancePatcher.CreateReservations()
            .Where(region => !region.FeatureId.Contains(game == ProjectGame.Sword ? "-shield-" : "-sword-", StringComparison.Ordinal))
            .Any(region => !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            if (!SwShHeldItemChancePatcher.AreValid(mergedRates)) return false;
            try { _ = SwShHeldItemChancePatcher.Read(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        var shinyBase = SwShShinyRateMainPatcher.Analyze(original, game);
        var shiny = SwShShinyRateMainPatcher.Analyze(merged, game);
        if (shinyBase.Kind is SwShShinyRateMainKind.Default or SwShShinyRateMainKind.FixedRolls or SwShShinyRateMainKind.AlwaysShiny
            && shiny.Kind is not (SwShShinyRateMainKind.Default or SwShShinyRateMainKind.FixedRolls or SwShShinyRateMainKind.AlwaysShiny)) return false;
        if (SwShExeFsReservedRegionLedger.MainTextRegionsForOwner(SwShHyperTrainingItemsPatcher.Owner, game)
            .Any(region => !beforeOptions.Text.DecompressedData.AsSpan(region.StartOffset!.Value, region.Length!.Value)
                .SequenceEqual(afterOptions.Text.DecompressedData.AsSpan(region.StartOffset.Value, region.Length.Value))))
        {
            try { _ = SwShHyperTrainingItemsPatcher.ReadMain(merged, game); }
            catch (InvalidDataException) { return false; }
        }
        return HyperLevel("exefs/main", original) is null || HyperLevel("exefs/main", merged) is not null;
    }

    private static byte[] Segment(NsoFile main, string area) =>
        (area == "main.text" ? main.Text : area == "main.ro" ? main.Ro : main.Data).DecompressedData;
}
