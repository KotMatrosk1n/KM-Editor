// SPDX-License-Identifier: GPL-3.0-only

#include "km_swsh_native_settings.hpp"
#include "km_swsh_options.hpp"
#include "km_swsh_camera.hpp"
#include "km_swsh_battle_items.hpp"

extern "C" {
struct SwShFeatureConfiguration { char marker[16]; uint32_t features; uint32_t save_version; };
__attribute__((used, visibility("hidden"))) volatile SwShFeatureConfiguration km_swsh_feature_configuration =
    {{'K','M','S','W','S','H','F','E','A','T','U','R','E','0','1','!'}, 3, 0x3253424B};
__attribute__((visibility("hidden"))) uintptr_t km_swsh_level_cap_continue;
__attribute__((visibility("hidden"))) volatile uint64_t km_swsh_effective_snapshot;
}

namespace {

using km::GuestFilesystemApi;
using km::ModuleRange;
using km::SettingsFamily;
using km::SettingsState;
using km::SettingsValues;
using km::SwShNativeSettingsEdition;
using km::SwShNativeSettingsProfileView;

constexpr uint64_t SwordTitleId = 0x0100ABF008968000ULL;
constexpr uint64_t ShieldTitleId = 0x01008DB008C2C000ULL;
constexpr uint64_t RequiredPresence =
    km::PresenceExperienceShare | km::PresenceExperienceRate
    | km::PresenceLevelCap | km::PresenceUnlockedCamera | km::PresenceBattleItems;
constexpr uintptr_t ExpectedRoOffset = 0x01901000;
constexpr uintptr_t ExpectedDataOffset = 0x024DB000;
constexpr uintptr_t ExperienceAdditiveTransitionOffset = 0x007E4EA0;
constexpr uintptr_t LevelCapGrowthThresholdOffset = 0x007EC4A0;
constexpr uintptr_t ExperienceShareHookOffset = 0x007FB2C0;
constexpr uintptr_t LevelCapHookOffset = 0x0083A3E0;
constexpr uintptr_t ExperienceRateHookOffset = 0x008A564C;
constexpr uintptr_t ExperienceRateCalculatorOffset = 0x008A5A00;

// Exact base-zero caves reserved as a unique three-NOP scaffold by
// SwShStaticGameplaySettingsMainPatcher.BuildRuntimeManaged.
constexpr uintptr_t ShareBridgeOffset = 0x008A0294;
constexpr uintptr_t ShareTargetSlotOffset = 0x008A0FD4;
constexpr uintptr_t RateBridgeOffset = 0x008A1314;
constexpr uintptr_t RateTargetSlotOffset = 0x008A1534;
constexpr uintptr_t LevelCapBridgeOffset = 0x008A1544;
constexpr uintptr_t LevelCapTargetSlotOffset = 0x008A1B34;

constexpr uint32_t ShareRetailInstruction = 0x320003E0;
constexpr uint32_t RateRetailInstruction = 0xB94003E8;
constexpr uint32_t LevelCapRetailInstruction = 0xF81D0FF5;
constexpr uint32_t NopInstruction = 0xD503201F;
constexpr uint32_t BranchRegisterX17 = 0xD61F0220;
constexpr uint32_t JournalRetryCallbacks = 120;

constexpr uint8_t ExperienceAdditiveTransitionPreimage[] = {
    0xF8, 0x5F, 0xBC, 0xA9, 0xF6, 0x57, 0x01, 0xA9,
    0xF4, 0x4F, 0x02, 0xA9, 0xFD, 0x7B, 0x03, 0xA9,
};
constexpr uint8_t LevelCapGrowthThresholdPreimage[] = {
    0xF3, 0x0F, 0x1E, 0xF8, 0xFD, 0x7B, 0x01, 0xA9,
    0xFD, 0x43, 0x00, 0x91, 0xF3, 0x03, 0x02, 0x2A,
    0x98, 0xE1, 0xFD, 0x97, 0xFD, 0x7B, 0x41, 0xA9,
    0xE0, 0x03, 0x13, 0x2A, 0xF3, 0x07, 0x42, 0xF8,
    0xB8, 0xE1, 0xFD, 0x17,
};
constexpr uint8_t ExperienceRateCalculatorPreimage[] = {
    0xEA, 0x0F, 0x1C, 0xFC, 0xE9, 0xA3, 0x00, 0x6D,
    0xF5, 0x0F, 0x00, 0xF9, 0xF4, 0x4F, 0x02, 0xA9,
};
constexpr uint32_t BridgeScaffold[] = {
    NopInstruction, NopInstruction, NopInstruction,
};
constexpr uint32_t TargetSlotScaffold[] = {
    NopInstruction, NopInstruction,
};

constexpr SwShNativeSettingsProfileView SwordProfile{
    SwShNativeSettingsEdition::Sword,
    SwordTitleId,
    "1.3.2",
    "A3B75BCD3311385AEED67FBEEB79CBB7BF02F471000000000000000000000000",
    0x01901000,
    "kmgs:/config/km-editor/gameplay-settings/0100ABF008968000/settings.bin",
};
constexpr SwShNativeSettingsProfileView ShieldProfile{
    SwShNativeSettingsEdition::Shield,
    ShieldTitleId,
    "1.3.2",
    "A16802625E7826BF83B6F9708E475B912A9AB7DF000000000000000000000000",
    0x01901000,
    "kmgs:/config/km-editor/gameplay-settings/01008DB008C2C000/settings.bin",
};

const SwShNativeSettingsProfileView* ProfileForEdition(
    SwShNativeSettingsEdition edition) {
    switch (edition) {
    case SwShNativeSettingsEdition::Sword:
        return &SwordProfile;
    case SwShNativeSettingsEdition::Shield:
        return &ShieldProfile;
    default:
        return nullptr;
    }
}


struct LiteralBridge {
    uint32_t load_target;
    uint32_t branch_target;
    uint32_t padding;
};
static_assert(sizeof(LiteralBridge) == 0x0C);


enum ActivationState : uint32_t {
    ActivationIdle = 0,
    ActivationInstalling = 1,
    ActivationActive = 2,
    ActivationRejected = 3,
};

const SwShNativeSettingsProfileView* g_profile;
uintptr_t g_main_base;
GuestFilesystemApi g_filesystem{};
SettingsState g_persisted{};
volatile uint32_t g_activation_state;
volatile uint32_t g_settings_lock;
volatile uint32_t g_journal_ready;
volatile uint32_t g_journal_retry_callbacks;

extern "C" uint32_t km_swsh_share_callback();
extern "C" void km_swsh_rate_bridge();
extern "C" void km_swsh_level_cap_bridge();


bool IsInsideText(const ModuleRange& module, uintptr_t offset, size_t length) {
    return module.base != 0 && offset <= module.text_size
        && length <= module.text_size - offset;
}

bool Matches(const ModuleRange& module, uintptr_t offset,
             const void* expected, size_t length) {
    return expected != nullptr && IsInsideText(module, offset, length)
        && km::MemoryCompare(reinterpret_cast<const void*>(module.base + offset),
                             expected, length) == 0;
}

bool MatchesWord(const ModuleRange& module, uintptr_t offset, uint32_t expected) {
    return Matches(module, offset, &expected, sizeof(expected));
}

bool MatchesProfile(const ModuleRange& module,
                    const SwShNativeSettingsProfileView& profile) {
    if (module.text_size != profile.text_size
        || module.ro_base != module.base + ExpectedRoOffset
        || module.data_base != module.base + ExpectedDataOffset
        || !Matches(module, ExperienceAdditiveTransitionOffset,
                    ExperienceAdditiveTransitionPreimage,
                    sizeof(ExperienceAdditiveTransitionPreimage))
        || !Matches(module, LevelCapGrowthThresholdOffset,
                    LevelCapGrowthThresholdPreimage,
                    sizeof(LevelCapGrowthThresholdPreimage))
        || !Matches(module, ExperienceRateCalculatorOffset,
                    ExperienceRateCalculatorPreimage,
                    sizeof(ExperienceRateCalculatorPreimage))
        || !MatchesWord(module, ExperienceShareHookOffset, ShareRetailInstruction)
        || !MatchesWord(module, ExperienceRateHookOffset, RateRetailInstruction)
        || !MatchesWord(module, LevelCapHookOffset, LevelCapRetailInstruction)) {
        return false;
    }

    constexpr uintptr_t scaffold_offsets[] = {
        ShareBridgeOffset,
        ShareTargetSlotOffset,
        RateBridgeOffset,
        RateTargetSlotOffset,
        LevelCapBridgeOffset,
        LevelCapTargetSlotOffset,
    };
    for (const auto offset : scaffold_offsets) {
        if (!Matches(module, offset, BridgeScaffold, sizeof(BridgeScaffold))) {
            return false;
        }
    }
    return true;
}

const ModuleRange* FindExactMain(const ModuleRange* modules, size_t module_count,
                                 const SwShNativeSettingsProfileView& profile) {
    const ModuleRange* match = nullptr;
    for (size_t index = 0; index < module_count; ++index) {
        if (!MatchesProfile(modules[index], profile)) {
            continue;
        }
        if (match != nullptr) {
            return nullptr;
        }
        match = &modules[index];
    }
    return match;
}

bool IsActive() {
    return __atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE)
        == ActivationActive;
}

bool IsRepresentable(const SettingsState& state) {
    const auto& values = state.values;
    return state.family == SettingsFamily::SwordShield
        && g_profile != nullptr
        && state.title_id == g_profile->title_id
        && (state.presence & RequiredPresence) == RequiredPresence
        && values.experience_rate_basis_points <= 50000
        && values.experience_rate_basis_points % 1000 == 0
        && ((!values.level_cap_enabled && values.level_cap == 100)
            || (values.level_cap_enabled && values.level_cap >= 1
                && values.level_cap <= 100));
}

void AcquireSettingsLock() {
    for (;;) {
        uint32_t expected = 0;
        if (__atomic_compare_exchange_n(
                &g_settings_lock, &expected, 1, false,
                __ATOMIC_ACQUIRE, __ATOMIC_RELAXED)) {
            return;
        }
        // A journal load or commit owns this lock until its authenticated state
        // and the corresponding packed snapshot have been published together.
        // Yield instead of dropping a one-shot menu selection.
        km::km_svc_sleep_thread(0);
    }
}

void ReleaseSettingsLock() {
    __atomic_store_n(&g_settings_lock, 0, __ATOMIC_RELEASE);
}

uint32_t EncodeRelativeBranch(uintptr_t source, uintptr_t target, bool link) {
    const auto delta = static_cast<int64_t>(target) - static_cast<int64_t>(source);
    if ((delta & 3) != 0 || delta < -(int64_t{1} << 27)
        || delta >= (int64_t{1} << 27)) {
        return 0;
    }
    return (link ? 0x94000000U : 0x14000000U)
        | (static_cast<uint32_t>(delta / 4) & 0x03FFFFFFU);
}

uint32_t EncodeLiteralLoadX17(uintptr_t source, uintptr_t literal) {
    const auto delta = static_cast<int64_t>(literal) - static_cast<int64_t>(source);
    if ((delta & 3) != 0 || delta < -(int64_t{1} << 20)
        || delta >= (int64_t{1} << 20)) {
        return 0;
    }
    return 0x58000011U
        | ((static_cast<uint32_t>(delta / 4) & 0x7FFFFU) << 5);
}

LiteralBridge MakeLiteralBridge(uintptr_t bridge_offset,
                                uintptr_t target_slot_offset) {
    return LiteralBridge{
        EncodeLiteralLoadX17(bridge_offset, target_slot_offset),
        BranchRegisterX17,
        NopInstruction,
    };
}

// In both 1.3.2 builds the vertical camera option uses bit zero of a u32.
// Only intercept the Options serializer. Keep the game-facing bit intact,
// and preserve unknown upper bits without adopting or overwriting them.
constexpr uint32_t VerticalCameraKey = 0x7D249649;
// A presence bit distinguishes an explicit No from an unset choice.
// Battle Items alone retains its original 0x4B4D0100/0x4B4D0102 encoding.
constexpr uint32_t SaveMarker = 0x4B4D0000;
constexpr uint32_t BattleItemsPresent = 0x100;
constexpr uint32_t CameraPresent = 0x400;
constexpr uint32_t BattleItemsYes = 2;
constexpr uint32_t CameraYes = 4;
volatile uint32_t g_saved_upper;
uintptr_t g_serializer_delta;

bool CanStoreChoice(uint32_t upper) {
    return upper == 0
        || (upper & ~BattleItemsYes) == (SaveMarker | BattleItemsPresent)
        || (upper & ~CameraYes) == (SaveMarker | CameraPresent)
        || (upper & ~(BattleItemsYes | CameraYes)) == (SaveMarker | CameraPresent | BattleItemsPresent);
}

bool StandaloneGameSave() {
    const auto features = km_swsh_installed_features();
    return (features & 2) == 0
        && (!(features & 1) || km::SwShCameraUsesGameSave())
        && (!(features & 4) || km::SwShBattleItemsUseGameSave());
}

uint64_t ReadOption(uintptr_t owner, const uint32_t* key) {
    using Read = uint64_t (*)(uintptr_t, const uint32_t*);
    const auto read = reinterpret_cast<Read>(g_main_base + 0x1403AE0 + g_serializer_delta);
    const auto result = read(owner, key);
    if (*key != VerticalCameraKey) return result;

    const auto value = static_cast<uint32_t>(result >> 32);
    const bool found = (result & 0xFF) != 0;
    __atomic_store_n(&g_saved_upper, found ? value & ~1U : 0U, __ATOMIC_RELEASE);
    return found ? result & 0x1FFFFFFFFULL : result;
}

uint32_t WriteOption(uintptr_t owner, const uint32_t* key, const uint32_t* value) {
    using Write = uint32_t (*)(uintptr_t, const uint32_t*, const uint32_t*);
    const auto write = reinterpret_cast<Write>(g_main_base + 0x140E1C0 + g_serializer_delta);
    if (*key != VerticalCameraKey || *value > 1) return write(owner, key, value);
    const uint32_t stored = *value | __atomic_load_n(&g_saved_upper, __ATOMIC_ACQUIRE);
    return write(owner, key, &stored);
}

bool InstallImmutableHooks(const ModuleRange& main,
                           const SwShNativeSettingsProfileView& profile) {
    km::ExecutablePatch options[2]{};
    if (!km::PrepareSwShOptions(main, profile.edition, options)) return false;
    km::ExecutablePatch camera[9]{};
    if (!km::PrepareSwShCamera(main, profile.edition, camera)) return false;
    km::ExecutablePatch battle_items{};
    if (!km::PrepareSwShBattleItems(main, battle_items)) return false;
    const auto share_bridge = MakeLiteralBridge(
        ShareBridgeOffset, ShareTargetSlotOffset);
    const auto rate_bridge = MakeLiteralBridge(
        RateBridgeOffset, RateTargetSlotOffset);
    const auto cap_bridge = MakeLiteralBridge(
        LevelCapBridgeOffset, LevelCapTargetSlotOffset);
    const auto share_hook = EncodeRelativeBranch(
        ExperienceShareHookOffset, ShareBridgeOffset, false);
    const auto rate_hook = EncodeRelativeBranch(
        ExperienceRateHookOffset, RateBridgeOffset, true);
    const auto cap_hook = EncodeRelativeBranch(
        LevelCapHookOffset, LevelCapBridgeOffset, false);
    const uintptr_t share_target =
        reinterpret_cast<uintptr_t>(km_swsh_share_callback);
    const uintptr_t rate_target =
        reinterpret_cast<uintptr_t>(km_swsh_rate_bridge);
    const uintptr_t cap_target =
        reinterpret_cast<uintptr_t>(km_swsh_level_cap_bridge);
    if (share_bridge.load_target == 0 || rate_bridge.load_target == 0
        || cap_bridge.load_target == 0 || share_hook == 0
        || rate_hook == 0 || cap_hook == 0) {
        return false;
    }

    km_swsh_level_cap_continue = main.base + LevelCapHookOffset + sizeof(uint32_t);

    const bool save = km::SwShCameraUsesGameSave() || km::SwShBattleItemsUseGameSave();
    g_serializer_delta = profile.edition == SwShNativeSettingsEdition::Shield ? 0x30 : 0;
    const auto read_site = main.base + 0x140DCB8 + g_serializer_delta;
    const auto write_site = main.base + 0x140D6B8 + g_serializer_delta;
    constexpr uint32_t retail_read = 0x97FFD78A;
    constexpr uint32_t retail_write = 0x940002C2;
    const auto read_hook = EncodeRelativeBranch(read_site, reinterpret_cast<uintptr_t>(ReadOption), true);
    const auto write_hook = EncodeRelativeBranch(write_site, reinterpret_cast<uintptr_t>(WriteOption), true);
    if (save && (!read_hook || !write_hook
        || !MatchesWord(main, read_site - main.base, retail_read)
        || !MatchesWord(main, write_site - main.base, retail_write))) return false;

    // One transaction is the entire lifetime executable mutation surface for
    // Sword/Shield. Target words and bridge bodies precede all entry words.
    const km::ExecutablePatch patches[] = {
        {main.base + ShareTargetSlotOffset, TargetSlotScaffold,
         &share_target, sizeof(share_target)},
        {main.base + ShareBridgeOffset, BridgeScaffold,
         &share_bridge, sizeof(share_bridge)},
        {main.base + RateTargetSlotOffset, TargetSlotScaffold,
         &rate_target, sizeof(rate_target)},
        {main.base + RateBridgeOffset, BridgeScaffold,
         &rate_bridge, sizeof(rate_bridge)},
        {main.base + LevelCapTargetSlotOffset, TargetSlotScaffold,
         &cap_target, sizeof(cap_target)},
        {main.base + LevelCapBridgeOffset, BridgeScaffold,
         &cap_bridge, sizeof(cap_bridge)},
        {main.base + ExperienceShareHookOffset, &ShareRetailInstruction,
         &share_hook, sizeof(share_hook)},
        {main.base + ExperienceRateHookOffset, &RateRetailInstruction,
         &rate_hook, sizeof(rate_hook)},
        {main.base + LevelCapHookOffset, &LevelCapRetailInstruction,
         &cap_hook, sizeof(cap_hook)},
        options[0],
        options[1],
        camera[0], camera[1], camera[2], camera[3],
        camera[4], camera[5], camera[6], camera[7], camera[8],
        battle_items,
        {read_site, &retail_read, &read_hook, sizeof(read_hook)},
        {write_site, &retail_write, &write_hook, sizeof(write_hook)},
    };
    const size_t first = (km_swsh_installed_features() & 2) == 0 ? 9 : 0;
    const size_t end = sizeof(patches) / sizeof(patches[0]) - (save ? 0 : 2);
    return km::PatchExecutableTransaction(patches + first, end - first);
}

bool TryLoadAndPublishJournal() {
    if (!IsActive() || g_profile == nullptr) {
        return false;
    }

    // Take the title-local lock before reading. Otherwise a retry callback can
    // authenticate an older slot, race a newer menu commit, and publish the
    // stale state after that commit has already become durable.
    AcquireSettingsLock();
    if (!IsActive() || g_profile == nullptr) {
        ReleaseSettingsLock();
        return false;
    }
    if (__atomic_load_n(&g_journal_ready, __ATOMIC_ACQUIRE) != 0) {
        ReleaseSettingsLock();
        return true;
    }
    SettingsState loaded{};
    const auto loaded_ok = km::LoadSettingsJournal(
            g_filesystem,
            g_profile->settings_journal_path,
            SettingsFamily::SwordShield,
            g_profile->title_id,
            RequiredPresence,
            &loaded)
        && IsRepresentable(loaded);
    if (loaded_ok) {
        g_persisted = loaded;
        km::ApplySwShOptionsPolicy(loaded.values, loaded.generation == 1);
        __atomic_store_n(
            &km_swsh_effective_snapshot,
            km::PackSettingsSnapshot(loaded),
            __ATOMIC_RELEASE);
        __atomic_store_n(&g_journal_ready, 1, __ATOMIC_RELEASE);
    }
    ReleaseSettingsLock();
    return loaded_ok;
}

void EnsureJournalReadiness() {
    if (!IsActive() || StandaloneGameSave()
        || __atomic_load_n(&g_journal_ready, __ATOMIC_ACQUIRE) != 0) {
        return;
    }

    // Only initialized game callbacks may enter the filesystem. Loader entry
    // precedes the game's allocator registration, and a raw kernel worker has
    // no SDK thread initialization. Neither is a valid place for journal I/O.
    TryLoadAndPublishJournal();
}

bool CommitAndPublishSnapshot(uint64_t packed_snapshot) {
    if (!IsActive() || g_profile == nullptr
        || __atomic_load_n(&g_journal_ready, __ATOMIC_ACQUIRE) == 0) {
        return false;
    }

    AcquireSettingsLock();
    if (!IsActive() || g_profile == nullptr
        || __atomic_load_n(&g_journal_ready, __ATOMIC_ACQUIRE) == 0) {
        ReleaseSettingsLock();
        return false;
    }

    SettingsValues requested{};
    uint64_t presence = 0;
    const auto valid = km::UnpackSettingsSnapshot(
        packed_snapshot, &requested, &presence);
    if (!valid || presence != g_persisted.presence
        || (presence & RequiredPresence) != RequiredPresence) {
        ReleaseSettingsLock();
        return false;
    }

    km::ApplySwShOptionsPolicy(requested);
    const auto& current = g_persisted.values;
    // Mixed installations must leave game-backed choices untouched in the journal.
    if (km::SwShCameraUsesGameSave()) requested.unlocked_camera = current.unlocked_camera;
    if (km::SwShBattleItemsUseGameSave()) requested.battle_items_enabled = current.battle_items_enabled;
    if (current.experience_share == requested.experience_share
        && current.experience_rate_basis_points
            == requested.experience_rate_basis_points
        && current.level_cap_enabled == requested.level_cap_enabled
        && current.level_cap == requested.level_cap
        && current.unlocked_camera == requested.unlocked_camera
        && current.battle_items_enabled == requested.battle_items_enabled
        && km::PackSettingsSnapshot(g_persisted)
            == __atomic_load_n(&km_swsh_effective_snapshot, __ATOMIC_ACQUIRE)) {
        ReleaseSettingsLock();
        return true;
    }

    SettingsState committed{};
    const auto committed_ok = km::CommitSettingsJournal(
        g_filesystem,
        g_profile->settings_journal_path,
        SettingsFamily::SwordShield,
        g_profile->title_id,
        RequiredPresence,
        requested,
        &committed);
    if (!committed_ok) {
        // A failed readback can follow a durable inactive-slot write. Resolve
        // the authenticated journal again so this process and the next launch
        // cannot disagree about which settings won.
        SettingsState reconciled{};
        if (km::LoadSettingsJournal(
                g_filesystem,
                g_profile->settings_journal_path,
                SettingsFamily::SwordShield,
                g_profile->title_id,
                RequiredPresence,
                &reconciled)
            && IsRepresentable(reconciled)) {
            g_persisted = reconciled;
            km::ApplySwShOptionsPolicy(reconciled.values, reconciled.generation == 1);
            __atomic_store_n(&g_journal_ready, 1, __ATOMIC_RELEASE);
            __atomic_store_n(
                &km_swsh_effective_snapshot,
                km::PackSettingsSnapshot(reconciled),
                __ATOMIC_RELEASE);
        } else {
            // No authenticated durable winner can be established. Keep the
            // immutable hooks installed, publish the zero fallback snapshot,
            // and reject all further menu reads and writes until a
            // cold launch can authenticate the journal from scratch.
            MemorySet(&g_persisted, 0, sizeof(g_persisted));
            __atomic_store_n(&g_journal_ready, 0, __ATOMIC_RELEASE);
            __atomic_store_n(
                &km_swsh_effective_snapshot, 0, __ATOMIC_RELEASE);
            __atomic_store_n(
                &g_activation_state, ActivationRejected, __ATOMIC_RELEASE);
        }
        ReleaseSettingsLock();
        return false;
    }

    g_persisted = committed;
    km::ApplySwShOptionsPolicy(committed.values);
    __atomic_store_n(
        &km_swsh_effective_snapshot,
        km::PackSettingsSnapshot(committed),
        __ATOMIC_RELEASE);
    ReleaseSettingsLock();
    return true;
}

} // namespace

extern "C" uint32_t km_swsh_installed_features() {
    const auto features = km_swsh_feature_configuration.features;
    return features >= 1 && features <= 7 ? features : 0;
}

extern "C" bool km_swsh_camera_ready() {
    return !km::SwShCameraUsesGameSave()
        || CanStoreChoice(__atomic_load_n(&g_saved_upper, __ATOMIC_ACQUIRE));
}

extern "C" bool km_swsh_camera_enabled() {
    SettingsValues values = km::VanillaSettings;
    if (km::SwShCameraUsesGameSave()) {
        const auto upper = __atomic_load_n(&g_saved_upper, __ATOMIC_ACQUIRE);
        if (!IsActive() || !CanStoreChoice(upper)) return false;
        values.unlocked_camera = (upper & CameraYes) != 0;
        km::ApplySwShOptionsPolicy(values, (upper & CameraPresent) == 0);
        return values.unlocked_camera;
    }
    const auto snapshot = __atomic_load_n(&km_swsh_effective_snapshot, __ATOMIC_ACQUIRE);
    uint64_t presence = 0;
    return km::UnpackSettingsSnapshot(snapshot, &values, &presence)
        && (presence & km::PresenceUnlockedCamera) != 0 && values.unlocked_camera;
}

extern "C" bool km_swsh_battle_items_ready() {
    if (!IsActive()) return false;
    if (km::SwShBattleItemsUseGameSave()) {
        return CanStoreChoice(__atomic_load_n(&g_saved_upper, __ATOMIC_ACQUIRE));
    }
    return __atomic_load_n(&g_journal_ready, __ATOMIC_ACQUIRE) != 0;
}

extern "C" bool km_swsh_battle_items_enabled() {
    SettingsValues values = km::VanillaSettings;
    if (km::SwShBattleItemsUseGameSave()) {
        const auto upper = __atomic_load_n(&g_saved_upper, __ATOMIC_ACQUIRE);
        if (!IsActive() || !CanStoreChoice(upper)) return false;
        values.battle_items_enabled = (upper & BattleItemsYes) != 0;
        km::ApplySwShOptionsPolicy(values, (upper & BattleItemsPresent) == 0);
        return values.battle_items_enabled;
    }
    const auto snapshot = __atomic_load_n(&km_swsh_effective_snapshot, __ATOMIC_ACQUIRE);
    return km::UnpackSettingsSnapshot(snapshot, &values) && values.battle_items_enabled;
}

extern "C" uint64_t km_swsh_read_settings() {
    if (!IsActive()) {
        return 0;
    }
    EnsureJournalReadiness();
    const auto snapshot = __atomic_load_n(
        &km_swsh_effective_snapshot, __ATOMIC_ACQUIRE);
    if (snapshot != 0 && !km::SwShCameraUsesGameSave() && !km::SwShBattleItemsUseGameSave()) {
        return snapshot;
    }

    // Zero is reserved for exact-retail gameplay fallback in the immutable
    // hooks. The menu must not interpret it as Share Off and a 0% rate while
    // storage is temporarily unavailable, so expose a canonical packed retail
    // view without making that view writable or claiming journal readiness.
    SettingsState retail_view{
        SettingsFamily::SwordShield,
        g_profile == nullptr ? 0 : g_profile->title_id,
        0,
        RequiredPresence,
        km::VanillaSettings,
        -1,
        false,
    };
    if (snapshot == 0) {
        km::ApplySwShOptionsPolicy(retail_view.values, true);
    } else if (!km::UnpackSettingsSnapshot(snapshot, &retail_view.values, &retail_view.presence)) {
        return 0;
    }
    if (km::SwShCameraUsesGameSave()) {
        retail_view.values.unlocked_camera = km_swsh_camera_enabled();
    }
    if (km::SwShBattleItemsUseGameSave()) {
        retail_view.values.battle_items_enabled = km_swsh_battle_items_enabled();
    }
    return km::PackSettingsSnapshot(retail_view);
}

extern "C" bool km_swsh_write_settings(uint64_t snapshot) {
    EnsureJournalReadiness();
    const bool camera = km::SwShCameraUsesGameSave();
    const bool battle = km::SwShBattleItemsUseGameSave();
    if (!camera && !battle) return CommitAndPublishSnapshot(snapshot);

    // The menu submits all rows at once. Publish both save choices together
    // after any changes to the separate journal have succeeded.
    const auto upper = __atomic_load_n(&g_saved_upper, __ATOMIC_ACQUIRE);
    SettingsValues requested{};
    uint64_t presence = 0;
    if (!IsActive() || !km::UnpackSettingsSnapshot(snapshot, &requested, &presence)
        || presence != RequiredPresence) return false;
    const auto current = km_swsh_read_settings();
    SettingsValues visible{};
    if (!km::UnpackSettingsSnapshot(current, &visible)) return false;
    km::ApplySwShOptionsPolicy(requested);
    auto next = upper;
    if (camera && requested.unlocked_camera != visible.unlocked_camera)
        next = (next & ~CameraYes) | SaveMarker | CameraPresent | (requested.unlocked_camera ? CameraYes : 0U);
    if (battle && requested.battle_items_enabled != visible.battle_items_enabled)
        next = (next & ~BattleItemsYes) | SaveMarker | BattleItemsPresent | (requested.battle_items_enabled ? BattleItemsYes : 0U);
    if (next != upper && !CanStoreChoice(upper)) return false;

    SettingsState other{SettingsFamily::SwordShield, g_profile->title_id, 0,
                        presence, requested, -1, false};
    if (camera) other.values.unlocked_camera = visible.unlocked_camera;
    if (battle) other.values.battle_items_enabled = visible.battle_items_enabled;
    if (km::PackSettingsSnapshot(other) != current && !CommitAndPublishSnapshot(snapshot)) return false;
    if (next == upper) return true;

    auto expected = upper;
    return __atomic_compare_exchange_n(&g_saved_upper, &expected, next, false,
                                       __ATOMIC_RELEASE, __ATOMIC_RELAXED);
}

extern "C" uint32_t km_swsh_share_callback() {
    const auto snapshot = __atomic_load_n(
        &km_swsh_effective_snapshot, __ATOMIC_ACQUIRE);
    // The exact retail function always returns true. Zero is the only
    // unpublished value, so hook readiness and setting value are one load.
    return snapshot == 0 ? 1U : static_cast<uint32_t>(snapshot & 1U);
}

extern "C" uint32_t km_swsh_apply_level_cap(
    uintptr_t owner, uint32_t party_index, uint32_t award) {
    const auto snapshot = __atomic_load_n(
        &km_swsh_effective_snapshot, __ATOMIC_ACQUIRE);
    SettingsValues values{};
    if (snapshot == 0 || !km::UnpackSettingsSnapshot(snapshot, &values)
        || !values.level_cap_enabled || values.level_cap >= 100
        || owner == 0 || g_main_base == 0) {
        return award;
    }

    const auto party = *reinterpret_cast<const uintptr_t*>(owner + 0x20);
    if (party == 0) {
        return award;
    }
    const auto slots = *reinterpret_cast<const uintptr_t*>(party + 0x10);
    if (slots == 0) {
        return award;
    }
    const auto entries = *reinterpret_cast<const uintptr_t*>(slots + 0x08);
    if (entries == 0) {
        return award;
    }
    const auto entry = entries
        + static_cast<uintptr_t>(static_cast<uint8_t>(party_index)) * 8U;
    const auto creature = *reinterpret_cast<const uintptr_t*>(entry + 0x120);
    if (creature == 0) {
        return award;
    }

    const auto level = *reinterpret_cast<const uint16_t*>(creature + 0x70);
    const auto growth = *reinterpret_cast<const uint8_t*>(creature + 0x33D);
    using GrowthThreshold = uint32_t (*)(uint32_t, uint32_t, uint32_t);
    const auto threshold = reinterpret_cast<GrowthThreshold>(
        g_main_base + LevelCapGrowthThresholdOffset)(
            level, growth, static_cast<uint32_t>(values.level_cap) + 1U);
    if (threshold == 0) {
        return award;
    }
    const auto maximum = threshold - 1U;
    const auto current = *reinterpret_cast<const uint32_t*>(creature + 0x6C);
    const auto remaining = current >= maximum ? 0U : maximum - current;
    return award > remaining ? remaining : award;
}

namespace km {

void PollSwShSettings() {
    if (!IsActive() || StandaloneGameSave() || __atomic_load_n(&g_journal_ready, __ATOMIC_ACQUIRE) != 0) return;
    // Retry unavailable storage on the existing field thread at a bounded
    // cadence. Options and successful camera construction try immediately.
    if (__atomic_fetch_add(&g_journal_retry_callbacks, 1, __ATOMIC_RELAXED)
            % JournalRetryCallbacks == 0) {
        EnsureJournalReadiness();
    }
}

void InitializeSwShSettings() {
    EnsureJournalReadiness();
}

const SwShNativeSettingsProfileView* GetSwShNativeSettingsProfile(
    SwShNativeSettingsEdition edition) {
    return ProfileForEdition(edition);
}

bool TryInstallSwShNativeSettings(
    SwShNativeSettingsEdition edition,
    const ModuleRange* modules,
    size_t module_count,
    const GuestFilesystemApi& filesystem) {
    const auto* profile = ProfileForEdition(edition);
    if (profile == nullptr) {
        return false;
    }

    auto state = __atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE);
    if (state == ActivationActive) {
        return g_profile != nullptr && g_profile->edition == edition;
    }
    if (state != ActivationIdle || modules == nullptr || module_count == 0
        || IsExecutablePatchingFaulted()) {
        return false;
    }
    uint32_t expected = ActivationIdle;
    if (!__atomic_compare_exchange_n(
            &g_activation_state, &expected, ActivationInstalling, false,
            __ATOMIC_ACQ_REL, __ATOMIC_ACQUIRE)) {
        return expected == ActivationActive && g_profile != nullptr
            && g_profile->edition == edition;
    }

    const auto* main = FindExactMain(modules, module_count, *profile);
    if (main == nullptr) {
        __atomic_store_n(
            &g_activation_state, ActivationRejected, __ATOMIC_RELEASE);
        return false;
    }

    g_profile = profile;
    g_main_base = main->base;
    g_filesystem = filesystem;
    __atomic_store_n(&km_swsh_effective_snapshot, 0, __ATOMIC_RELEASE);
    if (!InstallImmutableHooks(*main, *profile)) {
        g_profile = nullptr;
        g_main_base = 0;
        MemorySet(&g_filesystem, 0, sizeof(g_filesystem));
        __atomic_store_n(
            &g_activation_state, ActivationRejected, __ATOMIC_RELEASE);
        return false;
    }

    // Loader entry installs hooks only. Camera construction and Options run
    // after the game initializes its filesystem allocator and adopt settings
    // on their existing SDK threads, before camera reconciliation or menu use.
    // Until then, EXP and camera hooks execute retail behavior. Independently
    // installed Battle Items uses its default restriction without settings.
    __atomic_store_n(&g_activation_state, ActivationActive, __ATOMIC_RELEASE);
    return true;
}

} // namespace km
