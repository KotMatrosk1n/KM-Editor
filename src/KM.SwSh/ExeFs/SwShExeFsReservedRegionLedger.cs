// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using KM.Core.Projects;
using KM.SwSh.GymUniformRemoval;

namespace KM.SwSh.ExeFs;

internal sealed record SwShExeFsReservedRegion(
    string Owner,
    string FeatureId,
    string RelativePath,
    string Area,
    int? StartOffset,
    int? Length,
    string Label,
    string Rule)
{
    public int? EndExclusive => StartOffset is null || Length is null
        ? null
        : StartOffset.Value + Length.Value;

    public string OffsetLabel => StartOffset is null || Length is null
        ? "whole-file"
        : string.Create(CultureInfo.InvariantCulture, $"{FormatArea(Area)}+0x{StartOffset.Value:X}..0x{StartOffset.Value + Length.Value - 1:X}");

    private static string FormatArea(string area)
    {
        const string mainPrefix = "main.";
        return area.StartsWith(mainPrefix, StringComparison.Ordinal)
            ? area[mainPrefix.Length..]
            : area;
    }
}

internal static class SwShExeFsReservedRegionLedger
{
    public const string OwnerBagHook = "Bag Hook";
    public const string OwnerCatchCap = "Catch Cap";
    public const string OwnerDynamaxAdventures = "Dynamax Adventures";
    public const string OwnerFashionUnlock = "Fashion Unlock";
    public const string OwnerFpsPatch = "60FPS Patch";
    public const string OwnerTrainerWhiteout = "Trainer Whiteout";
    public const string OwnerTrainerDynamax = "Trainer Dynamax";
    public const string OwnerGymUniformRemoval = "Gym Uniform Removal";
    public const string OwnerHyperTraining = "Hyper Training";
    public const string OwnerIvScreen = "IV Screen";
    public const string OwnerNameFilterBypass = "Profanity Filter";
    public const string OwnerNativeGameplayMenu = "Native Gameplay Menu";
    public const string OwnerPokemonSummaryRuntime = "Pokemon Summary Runtime";
    public const string OwnerRoyalCandy = "Royal Candy";
    public const string OwnerRoyalCandyStoryLimits = "Royal Candy with Story Limits";
    public const string OwnerShinyRate = "Shiny Rate";
    public const string OwnerStartingItems = "Starting Items";
    public const string OwnerHeldItemChance = "Held Item Chance";
    public const string OwnerGameOptions = "Game Options";
    public const string OwnerObedience = "Obedience";
    public const string OwnerYComm = "Disable Y Comm";
    public const string OwnerWeatherman = "Weatherman";
    public const string OwnerPokemonFollowers = "PokemonFollowers";
    public const string OwnerTypeChart = "Type Chart";

    public const string ExeFsMainPath = SwShExeFsPatchWorkflowService.ExeFsMainPath;
    public const string BagEventScriptPath = "romfs/bin/script/amx/main_event_0020.amx";

    private static readonly SwShExeFsReservedRegion[] regions =
    [
        .. new KM.Formats.Executable.BattleEffectsPatch("Sword").ReservedWords.Select(at => new SwShExeFsReservedRegion(
            "Battle Effects", $"battle-effects-{at:X}", ExeFsMainPath, "main.text", at, 4,
            "Battle effects and move selections", "do-not-overwrite")),
        .. KM.SwSh.Restoration.SwShRestorationSoundMemoryPatcher.Reservations(),
        .. KM.SwSh.Restoration.SwShRestorationTableMemoryPatcher.Reservations(),
        .. KM.SwSh.Restoration.SwShRestorationModelMemoryPatcher.Reservations(),
        SwShItemEvolutionLevelPatcher.Reservation,
        .. KM.SwSh.Restoration.SwShRestorationBattleHeapPatcher.Reservations(),
        .. KM.SwSh.Restoration.SwShRestorationMegaItemProtection.Reservations(),
        .. KM.SwSh.Restoration.SwShRestorationSpeciesPatcher.Reservations(),
        .. KM.SwSh.Restoration.SwShRestorationCryPatcher.Reservations(),
        .. KM.SwSh.Restoration.SwShRestorationSamplerPatcher.Reservations(),
        .. KM.SwSh.ShakingTrees.SwShTreeQuantityPatcher.Reservations(),
        .. KM.SwSh.HyperTraining.SwShHyperTrainingItemsPatcher.Reservations(),
        .. KM.SwSh.HyperTraining.SwShHyperTrainingPickerPatcher.Reservations(),
        .. KM.SwSh.Obedience.SwShObediencePatcher.CreateReservations(),
        .. KM.SwSh.YComm.SwShYCommMainPatcher.Reservations(),
        .. KM.SwSh.Weatherman.SwShWeathermanMainPatcher.Reservations(),
        .. KM.SwSh.PokemonFollowers.SwShPokemonFollowersMainPatcher.Reservations(),
        .. KM.SwSh.MoveRestoration.SwShMoveTablePatcher.Reservations(),
        .. KM.SwSh.GameOptions.SwShGameOptionsPatcher.CreateReservations(),
        .. KM.SwSh.RuntimeSettings.SwShCameraControlProfile.CreateReservations(),
        KM.SwSh.RuntimeSettings.SwShBattleItemsProfile.Reservation,
        .. KM.SwSh.HeldItemChance.SwShHeldItemChancePatcher.CreateReservations(),
        new(OwnerHeldItemChance, "held-item-chance-rates", ExeFsMainPath, "main.ro", 0x0075FB5C, 6, "Normal and boosted held item percentages", "payload-only"),
        new(OwnerHeldItemChance, "held-item-chance-sword-picker", ExeFsMainPath, "main.text", 0x00D317F0, 0x114, "Sword held item picker", "requires-vanilla"),
        new(OwnerHeldItemChance, "held-item-chance-shield-picker", ExeFsMainPath, "main.text", 0x00D31820, 0x114, "Shield held item picker", "requires-vanilla"),
        .. KM.SwSh.FpsPatch.SwShFpsClockPatches.CreateReservations(),
        .. KM.SwSh.TrainerWhiteout.SwShTrainerWhiteoutMainPatcher.CreateReservations(),
        .. KM.SwSh.TrainerDynamax.SwShTrainerDynamaxMainPatcher.CreateReservations(),
        new(OwnerBagHook, "bag-hook-v2", BagEventScriptPath, "whole-file", null, null, "Bag-event AMX grant route", "owns-file"),
        new(OwnerStartingItems, "starting-items-bag-hook-slots", BagEventScriptPath, "bag-hook-slots", null, null, "Bag Hook slots 2-20 startup grants", "payload-only"),

        new(OwnerNativeGameplayMenu, "native-gameplay-menu-share-hook", ExeFsMainPath, "main.text", 0x007FB2C0, 0x04, "Native gameplay menu EXP Share runtime hook", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-level-cap-hook", ExeFsMainPath, "main.text", 0x0083A3E0, 0x04, "Native gameplay menu level-cap runtime hook", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-share-bridge", ExeFsMainPath, "main.text", 0x008A0294, 0x0C, "Native gameplay menu EXP Share bridge", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-share-target-slot", ExeFsMainPath, "main.text", 0x008A0FD4, 0x0C, "Native gameplay menu EXP Share target slot", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-rate-bridge", ExeFsMainPath, "main.text", 0x008A1314, 0x0C, "Native gameplay menu EXP rate bridge", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-rate-target-slot", ExeFsMainPath, "main.text", 0x008A1534, 0x0C, "Native gameplay menu EXP rate target slot", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-level-cap-bridge", ExeFsMainPath, "main.text", 0x008A1544, 0x0C, "Native gameplay menu level-cap bridge", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-level-cap-target-slot", ExeFsMainPath, "main.text", 0x008A1B34, 0x0C, "Native gameplay menu level-cap target slot", "do-not-overwrite"),
        new(OwnerNativeGameplayMenu, "native-gameplay-menu-rate-hook", ExeFsMainPath, "main.text", 0x008A564C, 0x04, "Native gameplay menu EXP rate runtime hook", "do-not-overwrite"),

        // The six-byte summary rows contain five owned bytes and one opaque padding byte at +1.
        // DA writers preserve that padding byte while owning the surrounding summary projection.
        new(OwnerDynamaxAdventures, "dynamax-adventures-summary", ExeFsMainPath, "main.ro", 0x00774054, 0x0666, "Dynamax Adventures 273-row summary mirror", "payload-preserve-stride-padding"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-local-species-present", ExeFsMainPath, "main.text", 0x00EA52AC, 0x04, "Dynamax Adventures Sword local species-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-local-species-missing", ExeFsMainPath, "main.text", 0x00EA52C0, 0x04, "Dynamax Adventures Sword local species-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-local-form-present", ExeFsMainPath, "main.text", 0x00EA52F4, 0x04, "Dynamax Adventures Sword local form-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-local-form-missing", ExeFsMainPath, "main.text", 0x00EA5308, 0x04, "Dynamax Adventures Sword local form-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-local-gigantamax", ExeFsMainPath, "main.text", 0x00EA5310, 0x04, "Dynamax Adventures Sword local Gigantamax validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-nest-species-present", ExeFsMainPath, "main.text", 0x00EA76AC, 0x04, "Dynamax Adventures Sword nest species-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-nest-species-missing", ExeFsMainPath, "main.text", 0x00EA76C0, 0x04, "Dynamax Adventures Sword nest species-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-nest-form-present", ExeFsMainPath, "main.text", 0x00EA76F4, 0x04, "Dynamax Adventures Sword nest form-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-nest-form-missing", ExeFsMainPath, "main.text", 0x00EA7708, 0x04, "Dynamax Adventures Sword nest form-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-nest-gigantamax", ExeFsMainPath, "main.text", 0x00EA7710, 0x04, "Dynamax Adventures Sword nest Gigantamax validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-dai-species-present", ExeFsMainPath, "main.text", 0x00EA78B4, 0x04, "Dynamax Adventures Sword DAI species-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-dai-species-missing", ExeFsMainPath, "main.text", 0x00EA78C8, 0x04, "Dynamax Adventures Sword DAI species-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-dai-form-present", ExeFsMainPath, "main.text", 0x00EA78FC, 0x04, "Dynamax Adventures Sword DAI form-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-dai-form-missing", ExeFsMainPath, "main.text", 0x00EA7910, 0x04, "Dynamax Adventures Sword DAI form-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-sword-dai-gigantamax", ExeFsMainPath, "main.text", 0x00EA7918, 0x04, "Dynamax Adventures Sword DAI Gigantamax validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-local-species-present", ExeFsMainPath, "main.text", 0x00EA52DC, 0x04, "Dynamax Adventures Shield local species-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-local-species-missing", ExeFsMainPath, "main.text", 0x00EA52F0, 0x04, "Dynamax Adventures Shield local species-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-local-form-present", ExeFsMainPath, "main.text", 0x00EA5324, 0x04, "Dynamax Adventures Shield local form-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-local-form-missing", ExeFsMainPath, "main.text", 0x00EA5338, 0x04, "Dynamax Adventures Shield local form-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-local-gigantamax", ExeFsMainPath, "main.text", 0x00EA5340, 0x04, "Dynamax Adventures Shield local Gigantamax validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-nest-species-present", ExeFsMainPath, "main.text", 0x00EA76DC, 0x04, "Dynamax Adventures Shield nest species-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-nest-species-missing", ExeFsMainPath, "main.text", 0x00EA76F0, 0x04, "Dynamax Adventures Shield nest species-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-nest-form-present", ExeFsMainPath, "main.text", 0x00EA7724, 0x04, "Dynamax Adventures Shield nest form-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-nest-form-missing", ExeFsMainPath, "main.text", 0x00EA7738, 0x04, "Dynamax Adventures Shield nest form-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-nest-gigantamax", ExeFsMainPath, "main.text", 0x00EA7740, 0x04, "Dynamax Adventures Shield nest Gigantamax validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-dai-species-present", ExeFsMainPath, "main.text", 0x00EA78E4, 0x04, "Dynamax Adventures Shield DAI species-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-dai-species-missing", ExeFsMainPath, "main.text", 0x00EA78F8, 0x04, "Dynamax Adventures Shield DAI species-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-dai-form-present", ExeFsMainPath, "main.text", 0x00EA792C, 0x04, "Dynamax Adventures Shield DAI form-present validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-dai-form-missing", ExeFsMainPath, "main.text", 0x00EA7940, 0x04, "Dynamax Adventures Shield DAI form-missing validator", "do-not-overwrite"),
        new(OwnerDynamaxAdventures, "dynamax-adventures-shield-dai-gigantamax", ExeFsMainPath, "main.text", 0x00EA7948, 0x04, "Dynamax Adventures Shield DAI Gigantamax validator", "do-not-overwrite"),

        // Catch Cap shares one cap table between the trainer card display path and the runtime
        // capture gate. Sword and Shield use the same graph shifted by 0x30 bytes. Return ranges
        // are protected dependencies only; uninstall never restores bytes that Catch Cap did not write.
        new(OwnerCatchCap, "catch-cap-hook-site", ExeFsMainPath, "main.text", 0x013AE3AC, 0x04, "Catch Cap Sword display hook branch site", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-table", ExeFsMainPath, "main.text", 0x013AE3B0, 0x09, "Catch Cap Sword nine-byte cap table", "payload-only"),
        new(OwnerCatchCap, "catch-cap-marker", ExeFsMainPath, "main.text", 0x013AE3B9, 0x07, "Catch Cap Sword marker/version", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-reserved-metadata", ExeFsMainPath, "main.text", 0x013AE3C0, 0x08, "Catch Cap Sword reserved metadata", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-return", ExeFsMainPath, "main.text", 0x013AE3C8, 0x08, "Catch Cap Sword protected display epilogue", "requires-vanilla"),
        new(OwnerCatchCap, "catch-cap-runtime-gate", ExeFsMainPath, "main.text", 0x013AE3DC, 0x18, "Catch Cap Sword runtime capture gate", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-runtime-return", ExeFsMainPath, "main.text", 0x013AE3F4, 0x08, "Catch Cap Sword protected runtime epilogue", "requires-vanilla"),
        new(OwnerCatchCap, "catch-cap-cave-1", ExeFsMainPath, "main.text", 0x013AE0B4, 0x0C, "Catch Cap Sword standard cave slot 1", "do-not-allocate"),
        new(OwnerCatchCap, "catch-cap-cave-2", ExeFsMainPath, "main.text", 0x013AEBE4, 0x0C, "Catch Cap Sword standard cave slot 2", "do-not-allocate"),
        new(OwnerCatchCap, "catch-cap-cave-3", ExeFsMainPath, "main.text", 0x013AD734, 0x0C, "Catch Cap Sword standard cave slot 3", "do-not-allocate"),
        new(OwnerCatchCap, "catch-cap-cave-4", ExeFsMainPath, "main.text", 0x013AF464, 0x0C, "Catch Cap Sword fallback cave slot 1", "do-not-allocate"),
        new(OwnerCatchCap, "catch-cap-shield-hook-site", ExeFsMainPath, "main.text", 0x013AE3DC, 0x04, "Catch Cap Shield display hook branch site", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-shield-table", ExeFsMainPath, "main.text", 0x013AE3E0, 0x09, "Catch Cap Shield nine-byte cap table", "payload-only"),
        new(OwnerCatchCap, "catch-cap-shield-marker", ExeFsMainPath, "main.text", 0x013AE3E9, 0x07, "Catch Cap Shield marker/version", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-shield-reserved-metadata", ExeFsMainPath, "main.text", 0x013AE3F0, 0x08, "Catch Cap Shield reserved metadata", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-shield-return", ExeFsMainPath, "main.text", 0x013AE3F8, 0x08, "Catch Cap Shield protected display epilogue", "requires-vanilla"),
        new(OwnerCatchCap, "catch-cap-shield-runtime-gate", ExeFsMainPath, "main.text", 0x013AE40C, 0x18, "Catch Cap Shield runtime capture gate", "do-not-overwrite"),
        new(OwnerCatchCap, "catch-cap-shield-runtime-return", ExeFsMainPath, "main.text", 0x013AE424, 0x08, "Catch Cap Shield protected runtime epilogue", "requires-vanilla"),
        new(OwnerCatchCap, "catch-cap-shield-cave-1", ExeFsMainPath, "main.text", 0x013AE0E4, 0x0C, "Catch Cap Shield standard cave slot 1", "do-not-allocate"),
        new(OwnerCatchCap, "catch-cap-shield-cave-2", ExeFsMainPath, "main.text", 0x013AEC14, 0x0C, "Catch Cap Shield standard cave slot 2", "do-not-allocate"),
        new(OwnerCatchCap, "catch-cap-shield-cave-3", ExeFsMainPath, "main.text", 0x013AD764, 0x0C, "Catch Cap Shield standard cave slot 3", "do-not-allocate"),
        new(OwnerCatchCap, "catch-cap-shield-cave-4", ExeFsMainPath, "main.text", 0x013AF494, 0x0C, "Catch Cap Shield fallback cave slot 1", "do-not-allocate"),

        new(OwnerIvScreen, "iv-screen-legacy-secondary-hook-site", ExeFsMainPath, "main.text", 0x0137F634, 0x04, "IV Screen legacy secondary-stats setup hook branch site", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-legacy-normal-hook-site", ExeFsMainPath, "main.text", 0x0138F268, 0x04, "IV Screen legacy normal stats graph refresh hook branch site", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-01", ExeFsMainPath, "main.text", 0x0138FBE8, 0x04, "IV Screen legacy normal graph value source 01", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-02", ExeFsMainPath, "main.text", 0x0138FC38, 0x04, "IV Screen legacy normal graph value source 02", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-03", ExeFsMainPath, "main.text", 0x0138FC74, 0x04, "IV Screen legacy normal graph value source 03", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-04", ExeFsMainPath, "main.text", 0x0138FC9C, 0x04, "IV Screen legacy normal graph value source 04", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-05", ExeFsMainPath, "main.text", 0x0138FD2C, 0x04, "IV Screen legacy normal graph value source 05", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-06", ExeFsMainPath, "main.text", 0x0138FD5C, 0x04, "IV Screen legacy normal graph value source 06", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-07", ExeFsMainPath, "main.text", 0x0138FD84, 0x04, "IV Screen legacy normal graph value source 07", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-normal-value-source-08", ExeFsMainPath, "main.text", 0x0138FEA0, 0x04, "IV Screen legacy normal graph value source 08", "restore-on-migrate"),

        // X-mode value-source ranges are patched in place. The old sparkle-layer and
        // renderer-wrapper ranges below stay IV-owned only so reinstall/uninstall can scrub them.
        new(OwnerIvScreen, "iv-screen-multichart-text-hp-value-01", ExeFsMainPath, "main.text", 0x0138A2B4, 0x04, "IV Screen multi-chart HP text value source 01", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-text-hp-value-02", ExeFsMainPath, "main.text", 0x0138A3CC, 0x04, "IV Screen multi-chart HP text value source 02", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-text-stat-value-01", ExeFsMainPath, "main.text", 0x0138A47C, 0x04, "IV Screen multi-chart stat text value source 01", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-text-stat-value-02", ExeFsMainPath, "main.text", 0x0138A518, 0x04, "IV Screen multi-chart stat text value source 02", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-text-stat-value-03", ExeFsMainPath, "main.text", 0x0138A5B4, 0x04, "IV Screen multi-chart stat text value source 03", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-text-stat-value-04", ExeFsMainPath, "main.text", 0x0138A650, 0x04, "IV Screen multi-chart stat text value source 04", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-text-stat-value-05", ExeFsMainPath, "main.text", 0x0138A6F0, 0x04, "IV Screen multi-chart stat text value source 05", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-01", ExeFsMainPath, "main.text", 0x0138AA50, 0x04, "IV Screen multi-chart stat source 01", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-02", ExeFsMainPath, "main.text", 0x0138AA60, 0x04, "IV Screen multi-chart stat source 02", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-03", ExeFsMainPath, "main.text", 0x0138AA90, 0x04, "IV Screen multi-chart stat source 03", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-04", ExeFsMainPath, "main.text", 0x0138AAA0, 0x04, "IV Screen multi-chart stat source 04", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-05", ExeFsMainPath, "main.text", 0x0138AAD0, 0x04, "IV Screen multi-chart stat source 05", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-06", ExeFsMainPath, "main.text", 0x0138AAE0, 0x04, "IV Screen multi-chart stat source 06", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-07", ExeFsMainPath, "main.text", 0x0138AB10, 0x04, "IV Screen multi-chart stat source 07", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-08", ExeFsMainPath, "main.text", 0x0138AB20, 0x04, "IV Screen multi-chart stat source 08", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-09", ExeFsMainPath, "main.text", 0x0138AB50, 0x04, "IV Screen multi-chart stat source 09", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-10", ExeFsMainPath, "main.text", 0x0138AB60, 0x04, "IV Screen multi-chart stat source 10", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-11", ExeFsMainPath, "main.text", 0x0138AB90, 0x04, "IV Screen multi-chart stat source 11", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-multichart-source-12", ExeFsMainPath, "main.text", 0x0138ABA0, 0x04, "IV Screen multi-chart stat source 12", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-raw-value-01", ExeFsMainPath, "main.text", 0x0138AC88, 0x04, "IV Screen yellow graph raw value site 01", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-raw-value-02", ExeFsMainPath, "main.text", 0x0138ACAC, 0x04, "IV Screen yellow graph raw value site 02", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-raw-value-03", ExeFsMainPath, "main.text", 0x0138ACD0, 0x04, "IV Screen yellow graph raw value site 03", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-raw-value-04", ExeFsMainPath, "main.text", 0x0138ACF8, 0x04, "IV Screen yellow graph raw value site 04", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-raw-value-05", ExeFsMainPath, "main.text", 0x0138AD1C, 0x04, "IV Screen yellow graph raw value site 05", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-raw-value-06", ExeFsMainPath, "main.text", 0x0138AD40, 0x04, "IV Screen yellow graph raw value site 06", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-value-source-01", ExeFsMainPath, "main.text", 0x0138AE28, 0x04, "IV Screen legacy X-mode sparkle value source 01", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-yellow-value-source-02", ExeFsMainPath, "main.text", 0x0138AE3C, 0x04, "IV Screen legacy X-mode sparkle value source 02", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-yellow-value-source-03", ExeFsMainPath, "main.text", 0x0138AE50, 0x04, "IV Screen legacy X-mode sparkle value source 03", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-yellow-value-source-04", ExeFsMainPath, "main.text", 0x0138AE64, 0x04, "IV Screen legacy X-mode sparkle value source 04", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-yellow-value-source-05", ExeFsMainPath, "main.text", 0x0138AE78, 0x04, "IV Screen legacy X-mode sparkle value source 05", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-yellow-value-source-06", ExeFsMainPath, "main.text", 0x0138AE8C, 0x04, "IV Screen legacy X-mode sparkle value source 06", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-yellow-pane-visibility-01", ExeFsMainPath, "main.text", 0x0138AEAC, 0x14, "IV Screen X-mode value-pane visibility 01", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-pane-visibility-02", ExeFsMainPath, "main.text", 0x0138AEE0, 0x18, "IV Screen X-mode value-pane visibility 02", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-pane-visibility-03", ExeFsMainPath, "main.text", 0x0138AF18, 0x18, "IV Screen X-mode value-pane visibility 03", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-pane-visibility-04", ExeFsMainPath, "main.text", 0x0138AF54, 0x18, "IV Screen X-mode value-pane visibility 04", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-pane-visibility-05", ExeFsMainPath, "main.text", 0x0138AF8C, 0x18, "IV Screen X-mode value-pane visibility 05", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-yellow-pane-visibility-06", ExeFsMainPath, "main.text", 0x0138AFC4, 0x18, "IV Screen X-mode value-pane visibility 06", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-01", ExeFsMainPath, "main.text", 0x0138B230, 0x04, "IV Screen X-toggle numeric text pane visibility 01", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-02", ExeFsMainPath, "main.text", 0x0138B264, 0x04, "IV Screen X-toggle numeric text pane visibility 02", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-03", ExeFsMainPath, "main.text", 0x0138B298, 0x04, "IV Screen X-toggle numeric text pane visibility 03", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-04", ExeFsMainPath, "main.text", 0x0138B2CC, 0x04, "IV Screen X-toggle numeric text pane visibility 04", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-05", ExeFsMainPath, "main.text", 0x0138B300, 0x04, "IV Screen X-toggle numeric text pane visibility 05", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-06", ExeFsMainPath, "main.text", 0x0138B334, 0x04, "IV Screen X-toggle numeric text pane visibility 06", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-07", ExeFsMainPath, "main.text", 0x0138B368, 0x04, "IV Screen X-toggle numeric text pane visibility 07", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-number-pane-08", ExeFsMainPath, "main.text", 0x0138B39C, 0x04, "IV Screen X-toggle numeric text pane visibility 08", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-toggle-refresh", ExeFsMainPath, "main.text", 0x0138B3AC, 0x0C, "IV Screen X-toggle stats refresh call", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-value-pane-visible-flag", ExeFsMainPath, "main.text", 0x0138B1FC, 0x04, "IV Screen legacy value-pane visibility flag", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-value-pane-visible-mask", ExeFsMainPath, "main.text", 0x0138B200, 0x04, "IV Screen legacy value-pane visibility mask", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-hook-site", ExeFsMainPath, "main.text", 0x01392EA8, 0x04, "IV Screen legacy summary renderer wrapper primary call", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-renderer-wrapper-call-02", ExeFsMainPath, "main.text", 0x01393310, 0x04, "IV Screen legacy summary renderer wrapper call 02", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-renderer-wrapper-call-03", ExeFsMainPath, "main.text", 0x0139EF4C, 0x04, "Hyper Training IV panel refresh", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-graph-scale", ExeFsMainPath, "main.text", 0x0138AA10, 0x04, "IV graph scale", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-x-yellow-bypass", ExeFsMainPath, "main.text", 0x0139FB60, 0x04, "IV Screen legacy X-toggle yellow graph bypass branch", "restore-on-migrate"),
        new(OwnerIvScreen, "iv-screen-cave-01", ExeFsMainPath, "main.text", 0x0138F324, 0x0C, "IV Screen wrapper cave slot 01", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-02", ExeFsMainPath, "main.text", 0x0138F704, 0x0C, "IV Screen wrapper cave slot 02", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-03", ExeFsMainPath, "main.text", 0x0138F764, 0x0C, "IV Screen wrapper cave slot 03", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-04", ExeFsMainPath, "main.text", 0x0138F984, 0x0C, "IV Screen wrapper cave slot 04", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-05", ExeFsMainPath, "main.text", 0x0138FB54, 0x0C, "IV Screen wrapper cave slot 05", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-06", ExeFsMainPath, "main.text", 0x0138FFF4, 0x0C, "IV Screen wrapper cave slot 06", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-07", ExeFsMainPath, "main.text", 0x01390054, 0x0C, "IV Screen wrapper cave slot 07", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-08", ExeFsMainPath, "main.text", 0x01390064, 0x0C, "IV Screen wrapper cave slot 08", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-09", ExeFsMainPath, "main.text", 0x01390134, 0x0C, "IV Screen wrapper cave slot 09", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-10", ExeFsMainPath, "main.text", 0x01390144, 0x0C, "IV Screen wrapper cave slot 10", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-11", ExeFsMainPath, "main.text", 0x013901A4, 0x0C, "IV Screen wrapper cave slot 11", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-12", ExeFsMainPath, "main.text", 0x01390204, 0x0C, "IV Screen wrapper cave slot 12", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-13", ExeFsMainPath, "main.text", 0x01390BE4, 0x0C, "IV Screen wrapper cave slot 13", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-14", ExeFsMainPath, "main.text", 0x01391114, 0x0C, "IV Screen wrapper cave slot 14", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-15", ExeFsMainPath, "main.text", 0x013912F4, 0x0C, "IV Screen wrapper cave slot 15", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-16", ExeFsMainPath, "main.text", 0x01391304, 0x0C, "IV Screen wrapper cave slot 16", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-17", ExeFsMainPath, "main.text", 0x013916F4, 0x0C, "IV Screen wrapper cave slot 17", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-18", ExeFsMainPath, "main.text", 0x01391704, 0x0C, "IV Screen wrapper cave slot 18", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-19", ExeFsMainPath, "main.text", 0x01391734, 0x0C, "IV Screen wrapper cave slot 19", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-20", ExeFsMainPath, "main.text", 0x01391744, 0x0C, "IV Screen wrapper cave slot 20", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-21", ExeFsMainPath, "main.text", 0x01392334, 0x0C, "IV Screen wrapper cave slot 21", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-22", ExeFsMainPath, "main.text", 0x01392464, 0x0C, "IV Screen wrapper cave slot 22", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-23", ExeFsMainPath, "main.text", 0x01392854, 0x0C, "IV Screen wrapper cave slot 23", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-24", ExeFsMainPath, "main.text", 0x01392864, 0x0C, "IV Screen wrapper cave slot 24", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-25", ExeFsMainPath, "main.text", 0x01392894, 0x0C, "IV Screen wrapper cave slot 25", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-26", ExeFsMainPath, "main.text", 0x013928A4, 0x0C, "IV Screen wrapper cave slot 26", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-27", ExeFsMainPath, "main.text", 0x01393464, 0x0C, "IV Screen wrapper cave slot 27", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-28", ExeFsMainPath, "main.text", 0x01393584, 0x0C, "IV Screen wrapper cave slot 28", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-29", ExeFsMainPath, "main.text", 0x01393984, 0x0C, "IV Screen wrapper cave slot 29", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-30", ExeFsMainPath, "main.text", 0x01393994, 0x0C, "IV Screen wrapper cave slot 30", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-31", ExeFsMainPath, "main.text", 0x013939C4, 0x0C, "IV Screen wrapper cave slot 31", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-32", ExeFsMainPath, "main.text", 0x013939D4, 0x0C, "IV Screen wrapper cave slot 32", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-33", ExeFsMainPath, "main.text", 0x01393CA4, 0x0C, "IV Screen wrapper cave slot 33", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-34", ExeFsMainPath, "main.text", 0x01393CE4, 0x0C, "IV Screen wrapper cave slot 34", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-35", ExeFsMainPath, "main.text", 0x01394A44, 0x0C, "IV Screen wrapper cave slot 35", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-36", ExeFsMainPath, "main.text", 0x01395DD4, 0x0C, "IV Screen wrapper cave slot 36", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-37", ExeFsMainPath, "main.text", 0x01395EB4, 0x0C, "IV Screen wrapper cave slot 37", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-38", ExeFsMainPath, "main.text", 0x01395FF4, 0x0C, "IV Screen wrapper cave slot 38", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-39", ExeFsMainPath, "main.text", 0x013963E4, 0x0C, "IV Screen wrapper cave slot 39", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-40", ExeFsMainPath, "main.text", 0x013963F4, 0x0C, "IV Screen wrapper cave slot 40", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-41", ExeFsMainPath, "main.text", 0x01396424, 0x0C, "IV Screen wrapper cave slot 41", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-42", ExeFsMainPath, "main.text", 0x01396434, 0x0C, "IV Screen wrapper cave slot 42", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-43", ExeFsMainPath, "main.text", 0x01396FB4, 0x0C, "IV Screen wrapper cave slot 43", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-44", ExeFsMainPath, "main.text", 0x013970C4, 0x0C, "IV Screen wrapper cave slot 44", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-45", ExeFsMainPath, "main.text", 0x013970E4, 0x0C, "IV Screen wrapper cave slot 45", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-46", ExeFsMainPath, "main.text", 0x01397104, 0x0C, "IV Screen wrapper cave slot 46", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-47", ExeFsMainPath, "main.text", 0x01397944, 0x0C, "IV Screen wrapper cave slot 47", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-48", ExeFsMainPath, "main.text", 0x01397974, 0x0C, "IV Screen wrapper cave slot 48", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-49", ExeFsMainPath, "main.text", 0x01397984, 0x0C, "IV Screen wrapper cave slot 49", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-50", ExeFsMainPath, "main.text", 0x01397B04, 0x0C, "IV Screen wrapper cave slot 50", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-51", ExeFsMainPath, "main.text", 0x01397C24, 0x0C, "IV Screen wrapper cave slot 51", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-52", ExeFsMainPath, "main.text", 0x01398144, 0x0C, "IV Screen wrapper cave slot 52", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-53", ExeFsMainPath, "main.text", 0x01398154, 0x0C, "IV Screen wrapper cave slot 53", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-54", ExeFsMainPath, "main.text", 0x01398284, 0x0C, "IV Screen wrapper cave slot 54", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-55", ExeFsMainPath, "main.text", 0x01398294, 0x0C, "IV Screen wrapper cave slot 55", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-56", ExeFsMainPath, "main.text", 0x013985F4, 0x0C, "IV Screen wrapper cave slot 56", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-57", ExeFsMainPath, "main.text", 0x01399764, 0x0C, "IV Screen wrapper cave slot 57", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-58", ExeFsMainPath, "main.text", 0x0139A954, 0x0C, "IV Screen wrapper cave slot 58", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-59", ExeFsMainPath, "main.text", 0x0139B0E4, 0x0C, "IV Screen wrapper cave slot 59", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-60", ExeFsMainPath, "main.text", 0x0139B264, 0x0C, "IV Screen wrapper cave slot 60", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-61", ExeFsMainPath, "main.text", 0x0139B654, 0x0C, "IV Screen wrapper cave slot 61", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-62", ExeFsMainPath, "main.text", 0x0139B664, 0x0C, "IV Screen wrapper cave slot 62", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-63", ExeFsMainPath, "main.text", 0x0139B694, 0x0C, "IV Screen wrapper cave slot 63", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-64", ExeFsMainPath, "main.text", 0x0139B6A4, 0x0C, "IV Screen wrapper cave slot 64", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-65", ExeFsMainPath, "main.text", 0x0139C504, 0x0C, "IV Screen wrapper cave slot 65", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-66", ExeFsMainPath, "main.text", 0x0139CA04, 0x0C, "IV Screen wrapper cave slot 66", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-67", ExeFsMainPath, "main.text", 0x0139CA74, 0x0C, "IV Screen wrapper cave slot 67", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-68", ExeFsMainPath, "main.text", 0x0139D464, 0x0C, "IV Screen wrapper cave slot 68", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-69", ExeFsMainPath, "main.text", 0x0139D704, 0x0C, "IV Screen wrapper cave slot 69", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-70", ExeFsMainPath, "main.text", 0x0139DCC4, 0x0C, "IV Screen wrapper cave slot 70", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-71", ExeFsMainPath, "main.text", 0x0139DCD4, 0x0C, "IV Screen wrapper cave slot 71", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-72", ExeFsMainPath, "main.text", 0x0139DCE4, 0x0C, "IV Screen wrapper cave slot 72", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-73", ExeFsMainPath, "main.text", 0x0139DD14, 0x0C, "IV Screen wrapper cave slot 73", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-74", ExeFsMainPath, "main.text", 0x0139DD24, 0x0C, "IV Screen wrapper cave slot 74", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-75", ExeFsMainPath, "main.text", 0x0139DF14, 0x0C, "IV Screen wrapper cave slot 75", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-cave-76", ExeFsMainPath, "main.text", 0x0139DF24, 0x0C, "IV Screen wrapper cave slot 76", "do-not-allocate"),
        new(OwnerIvScreen, "iv-screen-marker-1", ExeFsMainPath, "main.text", 0x013975B4, 0x0C, "IV Screen marker/version fragment 1", "do-not-overwrite"),
        new(OwnerIvScreen, "iv-screen-marker-2", ExeFsMainPath, "main.text", 0x01397934, 0x0C, "IV Screen marker/version fragment 2", "do-not-overwrite"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-raw-iv-getter", ExeFsMainPath, "main.text", 0x00779070, 0x04, "Raw IV getter used by IV Screen", "do-not-overwrite"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-hyper-training-iv-wrapper", ExeFsMainPath, "main.text", 0x007790D0, 0x5C, "Hyper Training IV getter used by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-current-hp-getter", ExeFsMainPath, "main.text", 0x0077AFD0, 0x04, "Current-HP getter required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-max-hp-getter", ExeFsMainPath, "main.text", 0x0077AC70, 0x04, "Maximum-HP getter required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-stat-getter", ExeFsMainPath, "main.text", 0x0077AC30, 0x04, "Summary stat getter required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-alternate-stat-getter", ExeFsMainPath, "main.text", 0x00779F50, 0x04, "Alternate summary stat getter required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-calculated-stat-getter", ExeFsMainPath, "main.text", 0x00778E20, 0x04, "Calculated stat getter required by IV Screen's vanilla normal graph path", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-sword-multichart-refresh", ExeFsMainPath, "main.text", 0x0138A1A0, 0x04, "Sword multi-chart refresh entry required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-shield-multichart-refresh", ExeFsMainPath, "main.text", 0x0138A1D0, 0x04, "Shield multi-chart refresh entry required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-sword-x-toggle-return", ExeFsMainPath, "main.text", 0x0138B550, 0x04, "Sword X-toggle refresh return required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-shield-x-toggle-return", ExeFsMainPath, "main.text", 0x0138B580, 0x04, "Shield X-toggle refresh return required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-initial-sword-value-pane-helper", ExeFsMainPath, "main.text", 0x0138B1E0, 0x04, "Initial Sword IV Screen value-pane visibility helper", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-sword-normal-graph-renderer", ExeFsMainPath, "main.text", 0x0138FB60, 0x04, "Sword normal stats graph renderer required by IV Screen", "requires-vanilla"),
        new(OwnerPokemonSummaryRuntime, "pokemon-summary-shield-normal-graph-renderer", ExeFsMainPath, "main.text", 0x0138FB90, 0x04, "Shield normal stats graph renderer required by IV Screen", "requires-vanilla"),

        new(OwnerGymUniformRemoval, "gym-uniform-removal-sword-handler", ExeFsMainPath, "main.text", SwShGymUniformRemovalMainPatcher.SwordPatchOffset, SwShGymUniformRemovalMainPatcher.PatchLength, "Gym Uniform Removal Sword uniform-change handler", "do-not-overwrite"),
        new(OwnerGymUniformRemoval, "gym-uniform-removal-shield-handler", ExeFsMainPath, "main.text", SwShGymUniformRemovalMainPatcher.ShieldPatchOffset, SwShGymUniformRemovalMainPatcher.PatchLength, "Gym Uniform Removal Shield uniform-change handler", "do-not-overwrite"),

        new(OwnerHyperTraining, "hyper-training-sword-preflight-compare", ExeFsMainPath, "main.text", 0x00F98F18, 0x04, "Legacy Hyper Training Sword EXP preflight compare", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-sword-eligibility-check", ExeFsMainPath, "main.text", 0x00F9A314, 0x08, "Legacy Hyper Training Sword EXP list compare and branch", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-sword-gray-out-check", ExeFsMainPath, "main.text", 0x00F9A334, 0x08, "Legacy Hyper Training Sword EXP presentation compare and branch", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-sword-detail-check", ExeFsMainPath, "main.text", 0x00F9E4C0, 0x08, "Legacy Hyper Training Sword EXP detail compare and branch", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-shield-preflight-compare", ExeFsMainPath, "main.text", 0x00F98F48, 0x04, "Legacy Hyper Training Shield EXP preflight compare", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-shield-eligibility-check", ExeFsMainPath, "main.text", 0x00F9A344, 0x08, "Legacy Hyper Training Shield EXP list compare and branch", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-shield-gray-out-check", ExeFsMainPath, "main.text", 0x00F9A364, 0x08, "Legacy Hyper Training Shield EXP presentation compare and branch", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-shield-detail-check", ExeFsMainPath, "main.text", 0x00F9E4F0, 0x08, "Legacy Hyper Training Shield EXP detail compare and branch", "do-not-overwrite"),
        new(OwnerHyperTraining, "hyper-training-level-getter", ExeFsMainPath, "main.text", 0x0077A5F0, 0x78, "Hyper Training shared Pokemon level getter", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-sword-preflight-getter", ExeFsMainPath, "main.text", 0x00F98F14, 0x04, "Hyper Training Sword preflight level getter call", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-sword-preflight-result", ExeFsMainPath, "main.text", 0x00F98F1C, 0x08, "Hyper Training Sword preflight result and lower-than branch", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-sword-eligibility-getter", ExeFsMainPath, "main.text", 0x00F9A310, 0x04, "Hyper Training Sword eligibility level getter call", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-sword-gray-out-getter", ExeFsMainPath, "main.text", 0x00F9A330, 0x04, "Hyper Training Sword gray-out level getter call", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-sword-detail-getter", ExeFsMainPath, "main.text", 0x00F9E4BC, 0x04, "Hyper Training Sword detail level getter call", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-shield-preflight-getter", ExeFsMainPath, "main.text", 0x00F98F44, 0x04, "Hyper Training Shield preflight level getter call", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-shield-preflight-result", ExeFsMainPath, "main.text", 0x00F98F4C, 0x08, "Hyper Training Shield preflight result and lower-than branch", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-shield-eligibility-getter", ExeFsMainPath, "main.text", 0x00F9A340, 0x04, "Hyper Training Shield eligibility level getter call", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-shield-gray-out-getter", ExeFsMainPath, "main.text", 0x00F9A360, 0x04, "Hyper Training Shield gray-out level getter call", "requires-vanilla"),
        new(OwnerHyperTraining, "hyper-training-shield-detail-getter", ExeFsMainPath, "main.text", 0x00F9E4EC, 0x04, "Hyper Training Shield detail level getter call", "requires-vanilla"),

        new(OwnerShinyRate, "shiny-rate-sword-function-prelude", ExeFsMainPath, "main.text", 0x00D311C0, 0x24, "Shiny Rate Sword reroll function prelude", "requires-vanilla"),
        new(OwnerShinyRate, "shiny-rate-sword-reroll-loop-dependencies-before", ExeFsMainPath, "main.text", 0x00D31448, 0x40, "Shiny Rate Sword reroll setup, RNG, and result accumulator", "requires-vanilla"),
        new(OwnerShinyRate, "shiny-rate-sword-reroll-loop-control", ExeFsMainPath, "main.text", 0x00D31488, 0x08, "Shiny Rate Sword reroll compare and break branch", "do-not-overwrite"),
        new(OwnerShinyRate, "shiny-rate-sword-reroll-loop-dependencies-after", ExeFsMainPath, "main.text", 0x00D31490, 0x20, "Shiny Rate Sword reroll continuation, result mapping, and outer-loop branch", "requires-vanilla"),
        new(OwnerShinyRate, "shiny-rate-shield-function-prelude", ExeFsMainPath, "main.text", 0x00D311F0, 0x24, "Shiny Rate Shield reroll function prelude", "requires-vanilla"),
        new(OwnerShinyRate, "shiny-rate-shield-reroll-loop-dependencies-before", ExeFsMainPath, "main.text", 0x00D31478, 0x40, "Shiny Rate Shield reroll setup, RNG, and result accumulator", "requires-vanilla"),
        new(OwnerShinyRate, "shiny-rate-shield-reroll-loop-control", ExeFsMainPath, "main.text", 0x00D314B8, 0x08, "Shiny Rate Shield reroll compare and break branch", "do-not-overwrite"),
        new(OwnerShinyRate, "shiny-rate-shield-reroll-loop-dependencies-after", ExeFsMainPath, "main.text", 0x00D314C0, 0x20, "Shiny Rate Shield reroll continuation, result mapping, and outer-loop branch", "requires-vanilla"),

        new(OwnerNameFilterBypass, "name-filter-bypass-sword-profanity-call", ExeFsMainPath, "main.text", 0x00EF1228, 0x04, "Profanity Filter Sword profanity-check call", "do-not-overwrite"),
        new(OwnerNameFilterBypass, "name-filter-bypass-shield-profanity-call", ExeFsMainPath, "main.text", 0x00EF1258, 0x04, "Profanity Filter Shield profanity-check call", "do-not-overwrite"),

        new(OwnerFpsPatch, "60fps-sword-nvn-present-interval", ExeFsMainPath, "main.text", 0x018A2C88, 0x04, "60FPS Sword NVN present interval", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-shield-nvn-present-interval", ExeFsMainPath, "main.text", 0x018A2D18, 0x04, "60FPS Shield NVN present interval", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-duration-table-index-0", ExeFsMainPath, "main.text", 0x000061F0, 0x04, "60FPS duration table index 0", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-duration-table-paired-index-0", ExeFsMainPath, "main.text", 0x0000620C, 0x04, "60FPS paired duration table index 0", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-inline-frame-duration-low", ExeFsMainPath, "main.text", 0x005DE834, 0x04, "60FPS inline frame duration low half", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-inline-frame-duration-high", ExeFsMainPath, "main.text", 0x005DE838, 0x04, "60FPS inline frame duration high half", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-sword-battle-event-scheduler-adrp", ExeFsMainPath, "main.text", 0x0131677C, 0x04, "60FPS Sword battle event scheduler ADRP", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-sword-battle-event-scheduler-ldr", ExeFsMainPath, "main.text", 0x01316780, 0x04, "60FPS Sword battle event scheduler LDR", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-shield-battle-event-scheduler-adrp", ExeFsMainPath, "main.text", 0x013167AC, 0x04, "60FPS Shield battle event scheduler ADRP", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-shield-battle-event-scheduler-ldr", ExeFsMainPath, "main.text", 0x013167B0, 0x04, "60FPS Shield battle event scheduler LDR", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-actor-model-speed-setter", ExeFsMainPath, "main.text", 0x009D17B0, 0x10, "60FPS central actor model speed setter", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-actor-direct-speed-seed-a", ExeFsMainPath, "main.text", 0x009D05C8, 0x04, "60FPS actor direct speed seed A", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-actor-direct-speed-seed-b", ExeFsMainPath, "main.text", 0x009D0834, 0x04, "60FPS actor direct speed seed B", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-actor-direct-speed-seed-c", ExeFsMainPath, "main.text", 0x009D0838, 0x04, "60FPS actor direct speed seed C", "do-not-overwrite"),
        new(OwnerFpsPatch, "60fps-actor-direct-speed-seed-d", ExeFsMainPath, "main.text", 0x009D0848, 0x04, "60FPS actor direct speed seed D", "do-not-overwrite"),

        new(OwnerTypeChart, "type-chart-swsh-dependencies-before", ExeFsMainPath, "main.ro", 0x007435C0, 0x40, "Sword/Shield type-effectiveness table dependencies before the payload", "requires-vanilla"),
        new(OwnerTypeChart, "type-chart-swsh", ExeFsMainPath, "main.ro", 0x00743600, 0x144, "Sword/Shield type-effectiveness table", "payload-only"),
        new(OwnerTypeChart, "type-chart-swsh-dependencies-after", ExeFsMainPath, "main.ro", 0x00743744, 0x40, "Sword/Shield type-effectiveness table dependencies after the payload", "requires-vanilla"),

        new(OwnerFashionUnlock, "fashion-unlock-sword-direct-owned-getter", ExeFsMainPath, "main.text", 0x0143A2B0, 0x08, "Fashion Unlock Sword direct ownership getter", "do-not-overwrite"),
        new(OwnerFashionUnlock, "fashion-unlock-sword-mapped-owned-getter", ExeFsMainPath, "main.text", 0x0143A300, 0x08, "Fashion Unlock Sword mapped ownership getter", "do-not-overwrite"),
        new(OwnerFashionUnlock, "fashion-unlock-shield-direct-owned-getter", ExeFsMainPath, "main.text", 0x0143A2E0, 0x08, "Fashion Unlock Shield direct ownership getter", "do-not-overwrite"),
        new(OwnerFashionUnlock, "fashion-unlock-shield-mapped-owned-getter", ExeFsMainPath, "main.text", 0x0143A330, 0x08, "Fashion Unlock Shield mapped ownership getter", "do-not-overwrite"),

        new(OwnerRoyalCandy, "royal-candy-ui-check-a", ExeFsMainPath, "main.text", 0x00747988, 0x08, "Royal Candy medicine UI route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-b", ExeFsMainPath, "main.text", 0x00747D44, 0x08, "Royal Candy alternate medicine UI route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-c", ExeFsMainPath, "main.text", 0x0074BA24, 0x08, "Royal Candy party target route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-d", ExeFsMainPath, "main.text", 0x0074BDA8, 0x08, "Royal Candy alternate party target route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-e", ExeFsMainPath, "main.text", 0x0074DFE4, 0x08, "Royal Candy medicine capability route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-f", ExeFsMainPath, "main.text", 0x0074DFF8, 0x08, "Royal Candy alternate medicine capability route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-g", ExeFsMainPath, "main.text", 0x0075CEFC, 0x08, "Royal Candy quantity state route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-h", ExeFsMainPath, "main.text", 0x007BB204, 0x08, "Royal Candy bag use gate route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-i", ExeFsMainPath, "main.text", 0x007BB3C0, 0x08, "Royal Candy bag quantity route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-ui-check-j", ExeFsMainPath, "main.text", 0x007BC1F8, 0x08, "Royal Candy bag UI route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-equal-branch-a", ExeFsMainPath, "main.text", 0x00747DE0, 0x08, "Royal Candy medicine equal branch", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-equal-branch-b", ExeFsMainPath, "main.text", 0x0074BE44, 0x08, "Royal Candy party target equal branch", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-equal-branch-c", ExeFsMainPath, "main.text", 0x0075CCE8, 0x08, "Royal Candy quantity equal branch", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-equal-branch-d", ExeFsMainPath, "main.text", 0x0075D08C, 0x08, "Royal Candy alternate quantity equal branch", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-equal-branch-e", ExeFsMainPath, "main.text", 0x007BBFD4, 0x08, "Royal Candy bag state equal branch", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-exp-upper-bound-a", ExeFsMainPath, "main.text", 0x007BC1BC, 0x04, "Exp Candy fixed amount upper-bound A", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-exp-upper-bound-b", ExeFsMainPath, "main.text", 0x007BC1C4, 0x04, "Exp Candy fixed amount upper-bound B", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-infinite-use", ExeFsMainPath, "main.text", 0x007B1F20, 0x04, "Royal Candy infinite-use consume quantity move", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-consumable-upper-bound", ExeFsMainPath, "main.text", 0x007DDA8C, 0x08, "Allowed consumable upper-bound route", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-sword-virtual-ownership", ExeFsMainPath, "main.text", 0x01420EF0, 0x04, "Royal Candy Sword virtual ownership helper hook", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-sword-virtual-count", ExeFsMainPath, "main.text", 0x01421090, 0x04, "Royal Candy Sword virtual count helper hook", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-shield-virtual-ownership", ExeFsMainPath, "main.text", 0x01420F20, 0x04, "Royal Candy Shield virtual ownership helper hook", "do-not-overwrite"),
        new(OwnerRoyalCandy, "royal-candy-shield-virtual-count", ExeFsMainPath, "main.text", 0x014210C0, 0x04, "Royal Candy Shield virtual count helper hook", "do-not-overwrite"),

        new(OwnerRoyalCandyStoryLimits, "royal-candy-story-use-gate", ExeFsMainPath, "main.text", 0x007BB208, 0x04, "Royal Candy story-cap use gate branch", "do-not-overwrite"),
        new(OwnerRoyalCandyStoryLimits, "royal-candy-story-quantity", ExeFsMainPath, "main.text", 0x007BB3C4, 0x04, "Royal Candy story-cap quantity branch", "do-not-overwrite"),
        new(OwnerRoyalCandyStoryLimits, "royal-candy-story-clamp-compare", ExeFsMainPath, "main.text", 0x007BAF38, 0x04, "Royal Candy quantity clamp compare", "do-not-overwrite"),
        new(OwnerRoyalCandyStoryLimits, "royal-candy-story-clamp-select", ExeFsMainPath, "main.text", 0x007BAF3C, 0x04, "Royal Candy inventory clamp bypass", "do-not-overwrite"),
    ];

    public static IReadOnlyList<SwShExeFsReservedRegion> Regions => regions;

    public static IReadOnlyList<SwShExeFsReservedRegion> MainTextRegionsForOwner(string owner)
    {
        return regions
            .Where(region => string.Equals(region.RelativePath, ExeFsMainPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(region.Area, "main.text", StringComparison.Ordinal)
                && string.Equals(region.Owner, owner, StringComparison.Ordinal)
                && region.StartOffset is not null
                && region.Length is not null)
            .ToArray();
    }

    public static IReadOnlyList<SwShExeFsReservedRegion> MainTextRegionsForOwner(
        string owner,
        ProjectGame? game)
    {
        var ownerRegions = MainTextRegionsForOwner(owner);
        if ((string.Equals(owner, OwnerFpsPatch, StringComparison.Ordinal)
                || string.Equals(owner, OwnerHyperTraining, StringComparison.Ordinal)
                || string.Equals(owner, KM.SwSh.HyperTraining.SwShHyperTrainingItemsPatcher.Owner, StringComparison.Ordinal)
                || string.Equals(owner, OwnerShinyRate, StringComparison.Ordinal)
                || string.Equals(owner, OwnerDynamaxAdventures, StringComparison.Ordinal)
                || string.Equals(owner, OwnerTrainerDynamax, StringComparison.Ordinal)
                || string.Equals(owner, OwnerHeldItemChance, StringComparison.Ordinal)
                || string.Equals(owner, OwnerGameOptions, StringComparison.Ordinal)
                || string.Equals(owner, OwnerObedience, StringComparison.Ordinal)
                || string.Equals(owner, OwnerYComm, StringComparison.Ordinal)
                || string.Equals(owner, OwnerWeatherman, StringComparison.Ordinal)
                || string.Equals(owner, OwnerPokemonFollowers, StringComparison.Ordinal)
                || string.Equals(owner, KM.SwSh.ShakingTrees.SwShTreeQuantityPatcher.Owner, StringComparison.Ordinal)
                || string.Equals(owner, KM.SwSh.Restoration.SwShRestorationModelMemoryPatcher.Owner, StringComparison.Ordinal)
                || string.Equals(owner, KM.SwSh.Restoration.SwShRestorationBattleHeapPatcher.Owner, StringComparison.Ordinal)
                || string.Equals(owner, KM.SwSh.Restoration.SwShRestorationSoundMemoryPatcher.Owner, StringComparison.Ordinal))
            && game is ProjectGame.Sword or ProjectGame.Shield)
        {
            var inactiveGameToken = game == ProjectGame.Sword ? "-shield-" : "-sword-";
            return ownerRegions
                .Where(region => !region.FeatureId.Contains(inactiveGameToken, StringComparison.Ordinal))
                .ToArray();
        }

        if (!string.Equals(owner, OwnerIvScreen, StringComparison.Ordinal)
            || game != ProjectGame.Shield)
        {
            return ownerRegions;
        }

        return ownerRegions.Select(ShiftIvScreenRegionForShield).ToArray();
    }

    public static IReadOnlyList<SwShExeFsReservedRegion> MainRoRegionsForOwner(string owner)
    {
        return regions
            .Where(region => string.Equals(region.RelativePath, ExeFsMainPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(region.Area, "main.ro", StringComparison.Ordinal)
                && string.Equals(region.Owner, owner, StringComparison.Ordinal)
                && region.StartOffset is not null
                && region.Length is not null)
            .ToArray();
    }

    public static IReadOnlyList<SwShExeFsReservedRegion> MainTextRegionsForOwners(params string[] owners)
    {
        var ownerSet = owners.ToHashSet(StringComparer.Ordinal);
        return regions
            .Where(region => string.Equals(region.RelativePath, ExeFsMainPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(region.Area, "main.text", StringComparison.Ordinal)
                && ownerSet.Contains(region.Owner)
                && region.StartOffset is not null
                && region.Length is not null)
            .ToArray();
    }

    public static IReadOnlyList<SwShExeFsReservedRegion> MainTextReservationsForOtherOwners(params string[] allowedOwners)
    {
        var canonical = CanonicalMainTextReservationsForOtherOwners(allowedOwners);
        var shieldIvScreen = canonical
            .Where(region => string.Equals(region.Owner, OwnerIvScreen, StringComparison.Ordinal))
            .Select(ShiftIvScreenRegionForShield);

        return canonical.Concat(shieldIvScreen).Distinct().ToArray();
    }

    private static IReadOnlyList<SwShExeFsReservedRegion> CanonicalMainTextReservationsForOtherOwners(
        params string[] allowedOwners)
    {
        var allowedOwnerSet = allowedOwners.ToHashSet(StringComparer.Ordinal);
        return regions
            .Where(region => string.Equals(region.RelativePath, ExeFsMainPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(region.Area, "main.text", StringComparison.Ordinal)
                && !allowedOwnerSet.Contains(region.Owner)
                && region.StartOffset is not null
                && region.Length is not null
                && (string.Equals(region.Rule, "do-not-overwrite", StringComparison.Ordinal)
                    || string.Equals(region.Rule, "do-not-allocate", StringComparison.Ordinal)
                    || string.Equals(region.Rule, "payload-only", StringComparison.Ordinal)
                    || string.Equals(region.Rule, "requires-vanilla", StringComparison.Ordinal)))
            .ToArray();
    }

    public static IReadOnlyList<SwShExeFsReservedRegion> MainTextReservationsForOtherOwners(
        ProjectGame? game,
        params string[] allowedOwners)
    {
        var reservations = CanonicalMainTextReservationsForOtherOwners(allowedOwners);
        if (game is ProjectGame.Sword or ProjectGame.Shield)
        {
            var inactiveDynamaxGameToken = game == ProjectGame.Sword ? "-shield-" : "-sword-";
            reservations = reservations
                .Where(region => (!string.Equals(region.Owner, OwnerDynamaxAdventures, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerTrainerDynamax, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerHeldItemChance, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerNativeGameplayMenu, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerGameOptions, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, KM.SwSh.HyperTraining.SwShHyperTrainingItemsPatcher.Owner, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerObedience, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerYComm, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerWeatherman, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, OwnerPokemonFollowers, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, KM.SwSh.ShakingTrees.SwShTreeQuantityPatcher.Owner, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, KM.SwSh.Restoration.SwShRestorationModelMemoryPatcher.Owner, StringComparison.Ordinal)
                        && !string.Equals(region.Owner, KM.SwSh.Restoration.SwShRestorationBattleHeapPatcher.Owner, StringComparison.Ordinal))
                    || !region.FeatureId.Contains(inactiveDynamaxGameToken, StringComparison.Ordinal))
                .ToArray();
        }

        if (game != ProjectGame.Shield)
        {
            return reservations;
        }

        return reservations
            .Select(region => string.Equals(region.Owner, OwnerIvScreen, StringComparison.Ordinal)
                ? ShiftIvScreenRegionForShield(region)
                : region)
            .ToArray();
    }

    internal static SwShExeFsReservedRegion ShiftIvScreenRegionForShield(SwShExeFsReservedRegion region)
    {
        const int shieldOffsetDelta = 0x30;
        return region with
        {
            StartOffset = region.StartOffset is null
                ? null
                : region.StartOffset.Value + shieldOffsetDelta,
            Label = $"{region.Label} (Shield)",
        };
    }

    public static bool Overlaps(SwShExeFsReservedRegion region, int startOffset, int length)
    {
        if (region.StartOffset is null || region.EndExclusive is null)
        {
            return false;
        }

        var endExclusive = startOffset + length;
        return startOffset < region.EndExclusive.Value && endExclusive > region.StartOffset.Value;
    }
}
