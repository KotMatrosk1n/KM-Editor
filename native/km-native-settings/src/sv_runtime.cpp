// SPDX-License-Identifier: GPL-3.0-only

#include "km_settings.hpp"
#include "km_sv_runtime.hpp"

namespace {

using LuaState = void;
using LuaCFunction = int (*)(LuaState*);
using LuaKFunction = int (*)(LuaState*, int, intptr_t);

using LuaPushInteger = void (*)(LuaState*, int64_t);
using LuaGetTop = int (*)(LuaState*);
using LuaSetTop = void (*)(LuaState*, int);
using LuaPushCClosure = void (*)(LuaState*, LuaCFunction, int);
using LuaPCallK = int (*)(LuaState*, int, int, int, intptr_t, LuaKFunction);
using LuaLoadBufferX = int (*)(LuaState*, const char*, size_t, const char*, const char*);
using LuaSetGlobal = void (*)(LuaState*, const char*);
using LuaCheckInteger = int64_t (*)(LuaState*, int);

struct LuaApi {
    LuaPushInteger push_integer;
    LuaGetTop get_top;
    LuaSetTop set_top;
    LuaPushCClosure push_c_closure;
    LuaPCallK pcall_k;
    LuaLoadBufferX load_buffer_x;
    LuaSetGlobal set_global;
    LuaCheckInteger check_integer;
};

constexpr uint64_t ScarletTitleId = 0x0100A3D008C5C000;
constexpr uint64_t VioletTitleId = 0x01008F6008C5E000;
constexpr uint32_t InfoProgramId = 18;
constexpr uint32_t MemoryTypeMask = 0xFF;
constexpr uint64_t RequiredPresence = km::PresenceExperienceShare
    | km::PresenceExperienceRate | km::PresenceLevelCap;

struct OutputConfiguration {
    char marker[16];
    uint32_t standalone;
};

// The bundle builder enables this mode only for shared ExeFS/RomFS output.
[[gnu::used]] volatile OutputConfiguration g_output_configuration{"KMSVOUTPUT0001!", 0};

constexpr size_t MainTextMinimum = 0x03440000;
constexpr size_t MainDataOffset = 0x04383000;
constexpr size_t MainDataAndBssLength = 0x00451000;
constexpr size_t RegistrationOffset = 0x004C550;
constexpr size_t RegistrationResumeOffset = RegistrationOffset + 0x10;
constexpr size_t ShareDecisionOffset = 0x01141BA0;
constexpr size_t RateRouteOffset = 0x01781E30;
constexpr size_t CapRouteOffset = 0x0178143C;
constexpr size_t ScaffoldOffset = 0x0343FC90;
constexpr size_t RateScaffoldLength = 0x60;
constexpr size_t CapScaffoldOffset = ScaffoldOffset + RateScaffoldLength;
constexpr size_t CapScaffoldLength = 0x120;
constexpr size_t ShareScaffoldOffset = CapScaffoldOffset + CapScaffoldLength;
constexpr size_t ShareScaffoldLength = 0x30;
constexpr size_t ScaffoldLength = RateScaffoldLength + CapScaffoldLength
    + ShareScaffoldLength;
constexpr size_t RuntimeSnapshotOffset = 0x047D3000;
constexpr size_t InitializationWorkerStackLength = 16 * 1024;
constexpr int64_t InitializationRetryNanoseconds = 250'000'000;

constexpr uint32_t ShareRouteInstalled = 0x148BF89C;
constexpr uint32_t RateRouteInstalled = 0x1472F798;
constexpr uint32_t CapRouteInstalled = 0x9472FA2D;
constexpr uint32_t FarLoadX17 = 0x58000051;
constexpr uint32_t FarBranchX17 = 0xD61F0220;

constexpr uint32_t PushIntegerPreimage[] = {
    0xF9400808, 0x52800069, 0xF9000101, 0x39002109,
    0xF9400808, 0x91004108, 0xF9000808, 0xD65F03C0,
};
constexpr uint32_t GetTopPreimage[] = {
    0xF9401009, 0xF9400808, 0xF9400129, 0xCB090108,
    0xD1004108, 0xD344FD00, 0xD65F03C0, 0x00000000,
};
constexpr uint32_t SetTopPreimage[] = {
    0xA9BE7BFD, 0xA9014FF4, 0x910003FD, 0xAA0003F3,
    0x37F80421, 0xF9401268, 0xF9400108, 0xF9400A6A,
};
constexpr uint32_t PushCClosurePreimage[] = {
    0xA9BD7BFD, 0xF9000BF5, 0x910003FD, 0xA9024FF4,
    0xAA0103F5, 0xAA0003F3, 0x34000562, 0xAA1303E0,
};
constexpr uint32_t PCallKPreimage[] = {
    0xD10103FF, 0xA9017BFD, 0x910043FD, 0xF90013F5,
    0xA9034FF4, 0x2A0203F4, 0xAA0003F3, 0x340000E3,
};
constexpr uint32_t LoadBufferXPreimage[] = {
    0xD10083FF, 0xA9017BFD, 0x910043FD, 0xA9000BE1,
    0x90FF8F61, 0x912E4021, 0x910003E2, 0x97C7AC09,
};
constexpr uint32_t SetGlobalPreimage[] = {
    0xF9400C08, 0xAA0103E2, 0xF9402108, 0xF9400908,
    0x91004101, 0x17686E5F, 0xD10083FF, 0xA9017BFD,
};
constexpr uint32_t CheckIntegerPreimage[] = {
    0xA9BD7BFD, 0xF9000BF5, 0x910003FD, 0xA9024FF4,
    0x910073A2, 0x2A0103F4, 0xAA0003F5, 0x942DBAA5,
};
constexpr uint32_t RegistrationPreimage[] = {
    0xA9BE7BFD, 0xF9000BF3, 0x910003FD, 0xD2D00008,
    0xF2E80FE8, 0x9E670100, 0x52801101, 0xAA0003F3,
};
constexpr uint32_t SharePreimage[] = {
    0x148BF89C, 0x54000560, 0xAA1F03FA, 0x92401C1B,
    0x5280003C, 0x3940C288, 0x6B3A011F, 0x54000589,
};
constexpr uint32_t RateRoutePreimage[] = {
    0x35000429, 0xBD402001, 0x1E202020, 0x5400048C,
    0x1472F798, 0x9100C3FF, 0xD65F03C0, 0x0B080508,
};
constexpr uint32_t CapRoutePreimage[] = {
    0xA9411283, 0x940002C9, 0x910003E1, 0xAA1303E0,
    0x9472FA2D, 0xB94003E8, 0x35000208, 0xB94013E8,
};
constexpr uint32_t CapMergePreimage[] = {
    0xB9400028, 0xB9400009, 0x0B080128, 0x39401009,
    0xB9000008, 0x39401028, 0x0B080128, 0x39401409,
};
constexpr uint32_t CurrentExperiencePreimage[] = {
    0xB9405400, 0xD65F03C0, 0x7940B400, 0xD65F03C0,
    0x7940B000, 0xD65F03C0, 0x39418800, 0xD65F03C0,
};
constexpr uint32_t MinimumExperiencePreimage[] = {
    0xD100C3FF, 0xA9017BFD, 0x910043FD, 0xA9024FF4,
    0xF001DA88, 0xF9477108, 0x790013E0, 0x910003E0,
};

// The exact-build immutable normal-battle rate, bounded cap, and EXP Share
// scaffold installed into exefs/main before the title starts. Runtime settings
// are read exclusively from the aligned RW snapshot slot reserved in main BSS.
constexpr uint32_t ScaffoldTemplate[] = {
    0xB9400028, 0x340002A8, 0x90009CA9, 0xC8DFFD29,
    0xB5000069, 0x5284E209, 0x14000002, 0xD349A129,
    0x34000189, 0x9BA97D08, 0x5284E209, 0x9AC90908,
    0xB5000068, 0x52800028, 0x14000007, 0xD360FD0A,
    0xB40000AA, 0x12800008, 0x14000003, 0xD503201F,
    0x2A1F03E8, 0xB9000028, 0xA9427BFD, 0x178D0852,
    0xD101C3FF, 0xA9007BFD, 0xA90153F3, 0xA9025BF5,
    0xA90363F7, 0xA9046BF9, 0xA90573FB, 0xF9400A95,
    0xAA0003F3, 0xAA0103F4, 0x90009CB6, 0xC8DFFED6,
    0xB4000096, 0x36080076, 0xD34222D6, 0x14000002,
    0x52800C96, 0xAA1303E0, 0xAA1403E1, 0x978D05D4,
    0x710192DF, 0x540004E0, 0xB40004D5, 0x3940C2B7,
    0x71001AFF, 0x528000C8, 0x1A8892F7, 0xAA1F03F8,
    0x6B17031F, 0x540003E2, 0xF8787AB9, 0xB4000379,
    0x900085E8, 0x9132C108, 0xF9400329, 0xEB08013F,
    0x540002C1, 0x794E233A, 0x794E333B, 0xAA1903E0,
    0x97E3EFB0, 0x2A0003FC, 0x2A1A03E0, 0x2A1B03E1,
    0x110006C2, 0x975D188C, 0x5100041A, 0x6B1C035A,
    0x1A9F235A, 0x8B181279, 0x8B181289, 0xB9400328,
    0xB940012A, 0x4B0A0108, 0x8B2A4108, 0xEB1A011F,
    0x9A9A9108, 0xB9000328, 0x91000718, 0x17FFFFE1,
    0xA94573FB, 0xA9446BF9, 0xA94363F7, 0xA9425BF5,
    0xA94153F3, 0xA9407BFD, 0x9101C3FF, 0xD65F03C0,
    0xD503201F, 0xD503201F, 0xD503201F, 0xD503201F,
    0xA9BF47F0, 0x90009CB0, 0xC8DFFE10, 0xB4000050,
    0x36000070, 0x72001C1F, 0x14000002, 0x72001FFF,
    0xA8C147F0, 0x1774075C, 0xD503201F, 0xD503201F,
};
static_assert(sizeof(ScaffoldTemplate) == ScaffoldLength);
static_assert(CapScaffoldOffset == 0x0343FCF0);
static_assert(ShareScaffoldOffset == 0x0343FE10);
static_assert((RuntimeSnapshotOffset & (alignof(uint64_t) - 1)) == 0);
static_assert(RuntimeSnapshotOffset + sizeof(uint64_t)
              <= MainDataOffset + MainDataAndBssLength);

constexpr size_t LuaPushIntegerOffset = 0x00B5D960;
constexpr size_t LuaGetTopOffset = 0x00B5D980;
constexpr size_t LuaSetTopOffset = 0x00B5DB00;
constexpr size_t LuaPushCClosureOffset = 0x00B5DBE0;
constexpr size_t LuaPCallKOffset = 0x00B5DDD0;
constexpr size_t LuaLoadBufferXOffset = 0x00E382A0;
constexpr size_t LuaSetGlobalOffset = 0x026073E0;
constexpr size_t LuaCheckIntegerOffset = 0x00024340;
constexpr size_t CapMergeOffset = 0x0178148C;
constexpr size_t CurrentExperienceOffset = 0x02D3BC50;
constexpr size_t MinimumExperienceOffset = 0x00B85FD4;

constexpr char ScarletJournalPath[] =
    "kmgs:/config/km-editor/gameplay-settings/0100A3D008C5C000/settings.bin";
constexpr char VioletJournalPath[] =
    "kmgs:/config/km-editor/gameplay-settings/01008F6008C5E000/settings.bin";
constexpr char ScarletStandalonePath[] = "kmsv:/km-editor-scarlet-options.bin";
constexpr char VioletStandalonePath[] = "kmsv:/km-editor-violet-options.bin";
constexpr km::Result PathNotFound = (1 << 9) | 2;
constexpr uint32_t StandaloneFormat = 0x3156534B; // KSV1
constexpr int StandaloneSpawnChoiceMax = 2;

struct StandaloneRecord {
    uint64_t generation;
    uint32_t format;
    uint32_t choices;
    uint32_t checksum;
    uint32_t reserved;
};
static_assert(sizeof(StandaloneRecord) == 24);
constexpr int64_t StandaloneFileSize = 2 * sizeof(StandaloneRecord);

constexpr char OptionsHelperSource[] = R"lua(
local function km_clone(source)
  if type(source) ~= "table" then return nil end
  local target = {}
  for key, value in pairs(source) do target[key] = value end
  return setmetatable(target, getmetatable(source))
end

local function km_choices(template, prefix, count)
  local choices = km_clone(template)
  if choices == nil then return nil end
  for key in pairs(choices) do
    if type(key) == "number" then choices[key] = nil end
  end
  for index = 0, count - 1 do
    choices[index] = prefix .. string.format("%03d", index)
  end
  choices.length = count
  return choices
end

local function km_row(template, name, info, prefix, count, initial)
  local row = km_clone(template)
  if row == nil then return nil end
  local details = km_choices(template.detailSelect, prefix, count)
  if details == nil then return nil end
  row.numId = initial
  row.startNum = initial
  row.defaultId = initial
  row.menuName = name
  row.infoName = info
  row.selectMax = count
  row.detailSelect = details
  row.buttonType = 0
  return row
end

local function km_rows(self)
  if type(self) ~= "table" or type(self[12]) ~= "table" then return nil end
  return self[12]
end

local function km_construct(self)
  local rows = km_rows(self)
  if rows == nil or rows.length ~= 18 or type(rows[17]) ~= "table" then return end
  local template = rows[17]
  local cap = km_row(template,
    "km_ui_gameplay_level_cap_name", "km_ui_gameplay_level_cap_info",
    "km_ui_gameplay_level_cap_", 101, 0)
  local rate = km_row(template,
    "km_ui_gameplay_experience_rate_name", "km_ui_gameplay_experience_rate_info",
    "km_ui_gameplay_experience_rate_", 51, 10)
  local share = km_row(template,
    "km_ui_gameplay_experience_share_name", "km_ui_gameplay_experience_share_info",
    "km_ui_gameplay_experience_share_", 2, 0)
  local spawn
  if KMRuntimeSpawnChoice() >= 0 then
    spawn = km_row(template,
      "km_ui_gameplay_spawn_limit_name", "km_ui_gameplay_spawn_limit_info",
      "km_ui_gameplay_spawn_limit_", 3, 0)
    if spawn == nil then return end
  end
  if cap == nil or rate == nil or share == nil then return end
  rows[18] = cap
  rows[19] = rate
  rows[20] = share
  rows[21] = spawn
  rows.length = spawn and 22 or 21
end

local function km_option_rows(rows)
  if rows == nil then return end
  -- The stock Options layout removes the flight row until flight is unlocked.
  local index = rows.length - 1
  local last = rows[index]
  local spawn
  if last and last.menuName == "km_ui_gameplay_spawn_limit_name" then
    spawn = last
    index = index - 1
  end
  local cap, rate, share = rows[index - 2], rows[index - 1], rows[index]
  if not cap or cap.menuName ~= "km_ui_gameplay_level_cap_name"
     or not rate or rate.menuName ~= "km_ui_gameplay_experience_rate_name"
     or not share or share.menuName ~= "km_ui_gameplay_experience_share_name" then return end
  return cap, rate, share, spawn
end

local function km_indexes(cap_row, rate_row, share_row, spawn_row)
  local cap, rate, share = cap_row.numId, rate_row.numId, share_row.numId
  local spawn = spawn_row and spawn_row.numId or -1
  if type(cap) ~= "number" or cap % 1 ~= 0 or cap < 0 or cap > 100 then return nil end
  if type(rate) ~= "number" or rate % 1 ~= 0 or rate < 0 or rate > 50 then return nil end
  if type(share) ~= "number" or share % 1 ~= 0 or share < 0 or share > 1 then return nil end
  if spawn_row and (type(spawn) ~= "number" or spawn % 1 ~= 0 or spawn < 0 or spawn > 2) then return nil end
  return cap, rate, share, spawn
end

local function km_set(cap_row, rate_row, share_row, spawn_row, cap, rate, share, spawn)
  if type(cap) ~= "number" or cap % 1 ~= 0 or cap < 0 or cap > 100 then return end
  if type(rate) ~= "number" or rate % 1 ~= 0 or rate < 0 or rate > 50 then return end
  if type(share) ~= "number" or share % 1 ~= 0 or share < 0 or share > 1 then return end
  cap_row.numId, cap_row.startNum = cap, cap
  rate_row.numId, rate_row.startNum = rate, rate
  share_row.numId, share_row.startNum = share, share
  if spawn_row and type(spawn) == "number" and spawn >= 0 and spawn <= 2 then
    spawn_row.numId, spawn_row.startNum = spawn, spawn
  end
end

local function km_load(self)
  local cap_row, rate_row, share_row, spawn_row = km_option_rows(km_rows(self))
  if cap_row == nil then return end
  km_set(cap_row, rate_row, share_row, spawn_row, KMRuntimeGet())
end

local function km_apply(self)
  local cap_row, rate_row, share_row, spawn_row = km_option_rows(km_rows(self))
  if cap_row == nil then return end
  local cap, rate, share, spawn = km_indexes(cap_row, rate_row, share_row, spawn_row)
  if cap == nil then return end
  if KMRuntimeApply(cap, rate, share, spawn) == 1 then
    km_set(cap_row, rate_row, share_row, spawn_row, cap, rate, share, spawn)
  else
    km_set(cap_row, rate_row, share_row, spawn_row, KMRuntimeGet())
  end
end

function KMGameplayOptionsConstruct(self) pcall(km_construct, self) end
function KMGameplayOptionsLoad(self) pcall(km_load, self) end
function KMGameplayOptionsApply(self) pcall(km_apply, self) end

local function km_candy_cap(self)
  local cap = KMRuntimeGet()
  if cap == 0 or cap == 100 then return nil end
  if self[12] ~= 50 and not self:FC2F610DEDB1E88C9(self[12]) then return nil end
  return cap, self[10]:fD2EF1BBB()
end

local function km_candy_exp_remaining(poke, cap)
  local cap_exp = c2C618D1A.f18E79AB8(poke:f0BD5134F(), poke:f5D94E897(), cap)
  return math.max(0, cap_exp - poke:f5A01CE65())
end

local function km_install_candies(prototype)
  local can_use = prototype.F8F69B488BC17EEDB
  local max_quantity = prototype.F3EC69AC0FC974D65
  local calc_exp = prototype.FB8485F287C36A503
  prototype.F8F69B488BC17EEDB = function(self)
    local cap, level = km_candy_cap(self)
    if cap and level >= cap then return false end
    return can_use(self)
  end
  prototype.F3EC69AC0FC974D65 = function(self)
    local cap, level = km_candy_cap(self)
    if cap == nil then return max_quantity(self) end
    if level >= cap then return 0 end
    if self[12] == 50 then return cap - level end
    return math.ceil(km_candy_exp_remaining(self[10], cap) / calc_exp(self, 1))
  end
  prototype.FB8485F287C36A503 = function(self, quantity)
    local cap, level = km_candy_cap(self)
    if cap == nil then return calc_exp(self, quantity) end
    if level >= cap then return 0 end
    if self[12] == 50 then quantity = math.min(quantity, cap - level) end
    return math.min(calc_exp(self, quantity), km_candy_exp_remaining(self[10], cap))
  end
end

local km_spawn_limits = { [1] = 20, [2] = 30 }

local function km_with_spawn_limit(original, self, ...)
  local limit = km_spawn_limits[KMRuntimeSpawnChoice()]
  if limit == nil or c2A8846F6.f3E170423() then return original(self, ...) end
  -- Both stock methods read the base limit at [3]. Keep regional settings and
  -- other stock restrictions owned by the encounter manager.
  local stock_limit = self[3]
  self[3] = limit
  local ok, result = pcall(original, self, ...)
  self[3] = stock_limit
  if not ok then error(result, 0) end
  return result
end

local function km_install_spawns(prototype)
  local get_limit = prototype.FDEBEF6A53436DB51
  local calc_area = prototype.FEFB28AE31253DFB6
  prototype.FDEBEF6A53436DB51 = function(self, ...)
    return km_with_spawn_limit(get_limit, self, ...)
  end
  prototype.FEFB28AE31253DFB6 = function(self, ...)
    return km_with_spawn_limit(calc_area, self, ...)
  end
end

local km_installed = false
local function km_install()
  if km_installed then return end
  local candies = CF16C6D03B33A9E7D.prototype
  local encounters = C4EE52E49562F8277.prototype
  if type(candies.F8F69B488BC17EEDB) ~= "function"
      or type(candies.F3EC69AC0FC974D65) ~= "function"
      or type(candies.FB8485F287C36A503) ~= "function"
      or type(encounters.FDEBEF6A53436DB51) ~= "function"
      or type(encounters.FEFB28AE31253DFB6) ~= "function" then return end
  km_install_candies(candies)
  km_install_spawns(encounters)
  km_installed = true
end

function KMGameplayProgressionInstall() pcall(km_install) end
)lua";

km::GuestFilesystemApi g_filesystem{};
LuaApi g_lua{};
uintptr_t g_main_base;
uint64_t g_title_id;
const char* g_journal_path;
const char* g_standalone_path;
bool g_standalone_mounted;
uint64_t g_standalone_generation;
uint32_t g_spawn_choice;
uint64_t* g_settings_snapshot;
uint32_t g_activation_state;
uint32_t g_settings_lock;
alignas(16) uint8_t g_initialization_worker_stack[InitializationWorkerStackLength];
uint32_t g_initialization_worker_state;

extern "C" int km_sv_registration_trampoline(LuaState* state);
extern "C" int km_sv_registration_hook(LuaState* state);

template <size_t Count>
bool Matches(uintptr_t address, const uint32_t (&expected)[Count]) {
    return km::MemoryCompare(reinterpret_cast<const void*>(address), expected,
                             sizeof(expected)) == 0;
}

void BuildRegistrationStub(uint32_t (&output)[4]) {
    output[0] = FarLoadX17;
    output[1] = FarBranchX17;
    const auto destination = reinterpret_cast<uintptr_t>(&km_sv_registration_hook);
    km::MemoryCopy(output + 2, &destination, sizeof(destination));
}

bool IsRuntimeSnapshotWritable(const km::ModuleRange& module) {
    if (module.data_base != module.base + MainDataOffset) {
        return false;
    }
    const auto snapshot = module.base + RuntimeSnapshotOffset;
    km::MemoryInfo info{};
    uint32_t page_info = 0;
    if (km::km_svc_query_memory(&info, &page_info, snapshot)
            != km::ResultSuccess
        || (info.type & MemoryTypeMask)
            != static_cast<uint32_t>(km::MemoryType::CodeMutable)
        || info.permissions
            != (km::PermissionRead | km::PermissionWrite)
        || info.address > snapshot
        || info.size < sizeof(uint64_t)) {
        return false;
    }
    const auto offset = snapshot - info.address;
    return offset <= info.size - sizeof(uint64_t);
}

bool ValidateProfile(const km::ModuleRange& module) {
    if (module.text_size < MainTextMinimum
        || !IsRuntimeSnapshotWritable(module)
        || !Matches(module.base + LuaPushIntegerOffset, PushIntegerPreimage)
        || !Matches(module.base + LuaGetTopOffset, GetTopPreimage)
        || !Matches(module.base + LuaSetTopOffset, SetTopPreimage)
        || !Matches(module.base + LuaPushCClosureOffset, PushCClosurePreimage)
        || !Matches(module.base + LuaPCallKOffset, PCallKPreimage)
        || !Matches(module.base + LuaLoadBufferXOffset, LoadBufferXPreimage)
        || !Matches(module.base + LuaSetGlobalOffset, SetGlobalPreimage)
        || !Matches(module.base + LuaCheckIntegerOffset, CheckIntegerPreimage)
        || !Matches(module.base + RegistrationOffset, RegistrationPreimage)
        || !Matches(module.base + ShareDecisionOffset, SharePreimage)
        || !Matches(module.base + RateRouteOffset - 0x10, RateRoutePreimage)
        || !Matches(module.base + CapRouteOffset - 0x10, CapRoutePreimage)
        || !Matches(module.base + CapMergeOffset, CapMergePreimage)
        || !Matches(module.base + CurrentExperienceOffset, CurrentExperiencePreimage)
        || !Matches(module.base + MinimumExperienceOffset, MinimumExperiencePreimage)
        || km::MemoryCompare(
               reinterpret_cast<const void*>(module.base + ScaffoldOffset),
               ScaffoldTemplate,
               sizeof(ScaffoldTemplate)) != 0) {
        return false;
    }
    return true;
}

bool ResolveLuaApi(uintptr_t main_base, LuaApi* output) {
    if (output == nullptr) {
        return false;
    }
    *output = LuaApi{
        reinterpret_cast<LuaPushInteger>(main_base + LuaPushIntegerOffset),
        reinterpret_cast<LuaGetTop>(main_base + LuaGetTopOffset),
        reinterpret_cast<LuaSetTop>(main_base + LuaSetTopOffset),
        reinterpret_cast<LuaPushCClosure>(main_base + LuaPushCClosureOffset),
        reinterpret_cast<LuaPCallK>(main_base + LuaPCallKOffset),
        reinterpret_cast<LuaLoadBufferX>(main_base + LuaLoadBufferXOffset),
        reinterpret_cast<LuaSetGlobal>(main_base + LuaSetGlobalOffset),
        reinterpret_cast<LuaCheckInteger>(main_base + LuaCheckIntegerOffset),
    };
    return true;
}

bool ReadSnapshot(km::SettingsValues* values) {
    if (g_settings_snapshot == nullptr) {
        return false;
    }
    const auto packed = __atomic_load_n(g_settings_snapshot, __ATOMIC_ACQUIRE);
    uint64_t presence = 0;
    return km::UnpackSettingsSnapshot(packed, values, &presence)
        && (presence & RequiredPresence) == RequiredPresence;
}

void PublishSnapshot(uint64_t packed) {
    __atomic_store_n(g_settings_snapshot, packed, __ATOMIC_RELEASE);
}

void AcquireSettingsLock() {
    for (;;) {
        uint32_t expected = 0;
        if (__atomic_compare_exchange_n(&g_settings_lock, &expected, 1, false,
                                        __ATOMIC_ACQUIRE, __ATOMIC_RELAXED)) {
            return;
        }
        km::km_svc_sleep_thread(0);
    }
}

void ReleaseSettingsLock() {
    __atomic_store_n(&g_settings_lock, 0, __ATOMIC_RELEASE);
}

bool VerifyInstalled() {
    uint32_t expected_registration[4]{};
    BuildRegistrationStub(expected_registration);
    return *reinterpret_cast<const uint32_t*>(g_main_base + ShareDecisionOffset)
            == ShareRouteInstalled
        && *reinterpret_cast<const uint32_t*>(g_main_base + RateRouteOffset)
            == RateRouteInstalled
        && *reinterpret_cast<const uint32_t*>(g_main_base + CapRouteOffset)
            == CapRouteInstalled
        && km::MemoryCompare(reinterpret_cast<const void*>(g_main_base + ScaffoldOffset),
                             ScaffoldTemplate, sizeof(ScaffoldTemplate)) == 0
        && km::MemoryCompare(reinterpret_cast<const void*>(g_main_base + RegistrationOffset),
                             expected_registration, sizeof(expected_registration)) == 0;
}

void EnterFailClosedState() {
    // A zero snapshot makes every immutable gameplay hook execute its retail
    // fallback. State 4 prevents any further journal writes this process.
    PublishSnapshot(0);
    __atomic_store_n(&g_spawn_choice, 0, __ATOMIC_RELEASE);
    __atomic_store_n(&g_activation_state, 4, __ATOMIC_RELEASE);
}

km::SettingsState SessionSettings(const km::SettingsValues& values) {
    return {km::SettingsFamily::ScarletViolet, g_title_id, 0,
            RequiredPresence, values, 0, false};
}

uint32_t StandaloneChecksum(const StandaloneRecord& record) {
    const auto* bytes = reinterpret_cast<const uint8_t*>(&record);
    uint32_t hash = 2166136261u;
    for (size_t index = 0; index < offsetof(StandaloneRecord, checksum); ++index) {
        hash = (hash ^ bytes[index]) * 16777619u;
    }
    return hash;
}

bool ValidStandaloneRecord(const StandaloneRecord& record, size_t slot) {
    return record.generation != 0 && ((record.generation - 1) & 1) == slot
        && record.format == StandaloneFormat && record.reserved == 0
        && (record.choices >> 16) == 0
        && (record.choices & 127) <= 100
        && ((record.choices >> 7) & 63) <= 50
        && (record.choices >> 14) <= StandaloneSpawnChoiceMax
        && record.checksum == StandaloneChecksum(record);
}

void DecodeStandaloneRecord(const StandaloneRecord& record, km::SettingsState* state,
                            uint32_t* spawn) {
    const auto cap = record.choices & 127;
    state->values = {
        (record.choices & (1u << 13)) == 0,
        ((record.choices >> 7) & 63) * 1000,
        cap != 0,
        static_cast<uint8_t>(cap == 0 ? 100 : cap),
    };
    *spawn = record.choices >> 14;
}

bool MountStandaloneStorage() {
    if (!g_standalone_mounted) {
        g_standalone_mounted = g_filesystem.mount_sd("kmsv") == km::ResultSuccess;
    }
    return g_standalone_mounted;
}

bool ReadStandaloneFile(km::FileHandle file, StandaloneRecord (&records)[2]) {
    int64_t size = 0;
    uint64_t read = 0;
    return g_filesystem.get_file_size(&size, file) == km::ResultSuccess
        && size == StandaloneFileSize
        && g_filesystem.read_file(&read, file, 0, records, sizeof(records))
            == km::ResultSuccess
        && read == sizeof(records);
}

bool LoadStandalone(km::SettingsState* state, uint32_t* spawn) {
    if (!MountStandaloneStorage()) {
        return false;
    }
    km::FileHandle file{};
    const auto opened = g_filesystem.open_file(&file, g_standalone_path, 1);
    if (opened == PathNotFound) {
        g_standalone_generation = 0;
        return true;
    }
    if (opened != km::ResultSuccess) {
        return false;
    }
    StandaloneRecord records[2]{};
    const auto read = ReadStandaloneFile(file, records);
    g_filesystem.close_file(file);
    if (!read) {
        return false;
    }
    const StandaloneRecord* newest = nullptr;
    for (size_t slot = 0; slot < 2; ++slot) {
        if (ValidStandaloneRecord(records[slot], slot)
            && (newest == nullptr || records[slot].generation > newest->generation)) {
            newest = &records[slot];
        }
    }
    if (newest == nullptr) {
        // The second slot remains empty until the first successful Apply.
        // An interruption during file creation or that first write is recoverable.
        constexpr StandaloneRecord empty{};
        g_standalone_generation = 0;
        return km::MemoryCompare(&records[1], &empty, sizeof(empty)) == 0;
    }
    DecodeStandaloneRecord(*newest, state, spawn);
    g_standalone_generation = newest->generation;
    return true;
}

bool WriteStandalone(const km::SettingsValues& requested, uint32_t spawn) {
    if (g_standalone_generation == UINT64_MAX) {
        return false;
    }
    km::FileHandle file{};
    auto opened = g_filesystem.open_file(&file, g_standalone_path, 3);
    if (opened == PathNotFound && g_standalone_generation == 0
        && g_filesystem.create_file(g_standalone_path, StandaloneFileSize) == km::ResultSuccess) {
        opened = g_filesystem.open_file(&file, g_standalone_path, 3);
    }
    if (opened != km::ResultSuccess) {
        return false;
    }

    StandaloneRecord previous[2]{};
    const auto cap = requested.level_cap_enabled ? requested.level_cap : 0u;
    const auto rate = requested.experience_rate_basis_points / 1000;
    const auto share = requested.experience_share ? 0u : 1u;
    StandaloneRecord record{
        g_standalone_generation + 1, StandaloneFormat,
        cap | (rate << 7) | (share << 13) | (spawn << 14), 0, 0,
    };
    record.checksum = StandaloneChecksum(record);
    const int64_t offset = (g_standalone_generation & 1) * sizeof(StandaloneRecord);
    StandaloneRecord readback{};
    uint64_t read = 0;
    const km::WriteOption option{0};
    const auto written = ReadStandaloneFile(file, previous)
        && g_filesystem.write_file(file, offset, &record, sizeof(record), option)
            == km::ResultSuccess
        && g_filesystem.flush_file(file) == km::ResultSuccess
        && g_filesystem.read_file(&read, file, offset, &readback, sizeof(readback))
            == km::ResultSuccess
        && read == sizeof(readback)
        && km::MemoryCompare(&record, &readback, sizeof(record)) == 0;
    g_filesystem.close_file(file);
    if (written) {
        g_standalone_generation = record.generation;
    }
    return written;
}

void PublishStandalone(const km::SettingsState& settings, uint32_t spawn) {
    PublishSnapshot(km::PackSettingsSnapshot(settings));
    __atomic_store_n(&g_spawn_choice, spawn, __ATOMIC_RELEASE);
}

bool ApplySettings(const km::SettingsValues& requested, int64_t spawn) {
    if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) != 2) {
        // State 1 means the journal is not readable yet and state 3 means the
        // retry worker currently owns initialization. Neither is corruption.
        // Reject this Apply so the Lua helper restores the visible vanilla
        // values, without poisoning a runtime that can still become ready.
        return false;
    }

    // Serialize the complete durable-commit-through-snapshot-publication
    // boundary. JournalLock alone cannot prevent commit A from releasing the
    // journal, commit B publishing, and then A publishing its older snapshot.
    AcquireSettingsLock();
    km::SettingsValues current{};
    if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) != 2
        || !ReadSnapshot(&current) || !VerifyInstalled()) {
        if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) == 2
            && g_settings_snapshot != nullptr) {
            EnterFailClosedState();
        }
        ReleaseSettingsLock();
        return false;
    }

    if (g_output_configuration.standalone == 1) {
        const auto choice = static_cast<uint32_t>(spawn);
        const auto written = WriteStandalone(requested, choice);
        if (written) {
            PublishStandalone(SessionSettings(requested), choice);
        } else {
            auto reconciled = SessionSettings(km::VanillaSettings);
            uint32_t reconciled_spawn = 0;
            if (LoadStandalone(&reconciled, &reconciled_spawn)) {
                PublishStandalone(reconciled, reconciled_spawn);
            }
        }
        ReleaseSettingsLock();
        return written;
    }

    km::SettingsState committed{};
    if (!km::CommitSettingsJournal(g_filesystem, g_journal_path,
                                   km::SettingsFamily::ScarletViolet,
                                   g_title_id, RequiredPresence, requested,
                                   &committed)) {
        // A failed readback can follow a completed write. Reconcile from the
        // journal rather than guessing which slot is authoritative.
        km::SettingsState reconciled{};
        if (km::LoadSettingsJournal(g_filesystem, g_journal_path,
                                    km::SettingsFamily::ScarletViolet,
                                    g_title_id, RequiredPresence, &reconciled)) {
            PublishSnapshot(km::PackSettingsSnapshot(reconciled));
        } else {
            // CommitSettingsJournal can fail after the durable slot changed.
            // If no authenticated winner can be recovered, do not guess: the
            // immutable hooks fall back to retail until the next process boot.
            EnterFailClosedState();
        }
        ReleaseSettingsLock();
        return false;
    }

    PublishSnapshot(km::PackSettingsSnapshot(committed));
    ReleaseSettingsLock();
    return true;
}

bool InitializeGameplayRuntime() {
    if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) == 2) {
        return true;
    }
    uint32_t expected_state = 1;
    if (!__atomic_compare_exchange_n(&g_activation_state, &expected_state, 3,
                                     false, __ATOMIC_ACQ_REL, __ATOMIC_ACQUIRE)) {
        return expected_state == 2;
    }

    auto initial = SessionSettings(km::VanillaSettings);
    uint32_t spawn = 0;
    const auto loaded = g_output_configuration.standalone == 1
        ? LoadStandalone(&initial, &spawn)
        : km::LoadSettingsJournal(g_filesystem, g_journal_path,
                                  km::SettingsFamily::ScarletViolet,
                                  g_title_id, RequiredPresence, &initial);
    if (!loaded) {
        __atomic_store_n(&g_activation_state, 1, __ATOMIC_RELEASE);
        return false;
    }

    if (!VerifyInstalled()) {
        EnterFailClosedState();
        return false;
    }

    PublishStandalone(initial, spawn);
    __atomic_store_n(&g_activation_state, 2, __ATOMIC_RELEASE);
    return true;
}

extern "C" void km_sv_initialization_worker(void*) {
    while (true) {
        const auto state = __atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE);
        if (state != 1 && state != 3) {
            break;
        }
        if (InitializeGameplayRuntime()) {
            break;
        }
        km::km_svc_sleep_thread(InitializationRetryNanoseconds);
    }
    __atomic_store_n(&g_initialization_worker_state, 2, __ATOMIC_RELEASE);
    km::km_svc_exit_thread();
}

void StartInitializationWorker() {
    uint32_t expected_state = 0;
    if (!__atomic_compare_exchange_n(&g_initialization_worker_state,
                                     &expected_state, 1, false,
                                     __ATOMIC_ACQ_REL, __ATOMIC_ACQUIRE)) {
        return;
    }

    km::Handle thread = km::InvalidHandle;
    if (km::km_svc_create_thread(
            &thread,
            km_sv_initialization_worker,
            nullptr,
            g_initialization_worker_stack + InitializationWorkerStackLength,
            0x2C,
            2) != km::ResultSuccess) {
        __atomic_store_n(&g_initialization_worker_state, 0, __ATOMIC_RELEASE);
        return;
    }
    if (km::km_svc_start_thread(thread) != km::ResultSuccess) {
        km::km_svc_close_handle(thread);
        __atomic_store_n(&g_initialization_worker_state, 0, __ATOMIC_RELEASE);
        return;
    }
    // The kernel retains the running thread. Closing this userspace handle
    // avoids leaking a handle while the static worker retries until success.
    km::km_svc_close_handle(thread);
}

void RegisterGlobal(LuaState* state, const char* name, LuaCFunction function) {
    g_lua.push_c_closure(state, function, 0);
    g_lua.set_global(state, name);
}

int NoOpHelper(LuaState*) {
    return 0;
}

int64_t GetSpawnChoice() {
    if (g_output_configuration.standalone == 0) {
        return -1;
    }
    return __atomic_load_n(&g_spawn_choice, __ATOMIC_ACQUIRE);
}

int RuntimeSpawnChoice(LuaState* state) {
    if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) == 1) {
        InitializeGameplayRuntime();
    }
    g_lua.push_integer(state, GetSpawnChoice());
    return 1;
}

int RuntimeGet(LuaState* state) {
    if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) != 2) {
        InitializeGameplayRuntime();
    }
    km::SettingsValues values{};
    if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) != 2
        || !ReadSnapshot(&values)) {
        values = km::VanillaSettings;
    }
    const auto cap = values.level_cap_enabled ? values.level_cap : 0;
    const auto rate = values.experience_rate_basis_points / 1000;
    const auto share = values.experience_share ? 0 : 1;
    g_lua.push_integer(state, cap);
    g_lua.push_integer(state, rate);
    g_lua.push_integer(state, share);
    g_lua.push_integer(state, GetSpawnChoice());
    return 4;
}

int RuntimeApply(LuaState* state) {
    const auto cap = g_lua.check_integer(state, 1);
    const auto rate = g_lua.check_integer(state, 2);
    const auto share = g_lua.check_integer(state, 3);
    const auto spawn = g_lua.get_top(state) >= 4 ? g_lua.check_integer(state, 4)
                                              : GetSpawnChoice();
    const auto valid_spawn = g_output_configuration.standalone == 1
        ? spawn >= 0 && spawn <= StandaloneSpawnChoiceMax : spawn == -1;
    bool success = false;
    if (cap >= 0 && cap <= 100 && rate >= 0 && rate <= 50
        && share >= 0 && share <= 1 && valid_spawn) {
        if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) != 2) {
            InitializeGameplayRuntime();
        }
        const km::SettingsValues requested{
            share == 0,
            static_cast<uint32_t>(rate * 1000),
            cap != 0,
            static_cast<uint8_t>(cap == 0 ? 100 : cap),
        };
        success = ApplySettings(requested, spawn);
    }
    g_lua.push_integer(state, success ? 1 : 0);
    return 1;
}

} // namespace

extern "C" uintptr_t g_km_sv_registration_resume;
uintptr_t g_km_sv_registration_resume;

extern "C" int km_sv_registration_hook(LuaState* state) {
    const auto original_results = km_sv_registration_trampoline(state);
    if (__atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) == 0) {
        return original_results;
    }

    const auto original_top = g_lua.get_top(state);
    // These fallbacks keep the transformed BLUA callable if helper parsing or
    // execution ever fails. The retail Options screen remains usable.
    RegisterGlobal(state, "KMGameplayOptionsConstruct", NoOpHelper);
    RegisterGlobal(state, "KMGameplayOptionsLoad", NoOpHelper);
    RegisterGlobal(state, "KMGameplayOptionsApply", NoOpHelper);
    RegisterGlobal(state, "KMGameplayProgressionInstall", NoOpHelper);

    // This native-binding callback runs during Lua VM construction, after the
    // game's filesystem layer is available and before scripts or gameplay can
    // consume the settings. Initializing here does not depend on the
    // player opening Options.
    const auto runtime_ready = InitializeGameplayRuntime();

    RegisterGlobal(state, "KMRuntimeGet", RuntimeGet);
    RegisterGlobal(state, "KMRuntimeApply", RuntimeApply);
    RegisterGlobal(state, "KMRuntimeSpawnChoice", RuntimeSpawnChoice);

    const auto load_status = g_lua.load_buffer_x(
        state, OptionsHelperSource, sizeof(OptionsHelperSource) - 1,
        "@KM/gameplay_options", "t");
    if (load_status == 0) {
        g_lua.pcall_k(state, 0, 0, 0, 0, nullptr);
    }
    g_lua.set_top(state, original_top);
    if (!runtime_ready && g_output_configuration.standalone == 0) {
        // SD mounting can transiently lag Lua VM construction. Retry on a
        // dedicated sleeping worker until the authenticated journal becomes
        // readable; the game thread and Options screen never wait on a timer.
        StartInitializationWorker();
    }
    return original_results;
}

extern "C" bool km_try_activate_sv(const km::ModuleRange* modules,
                                     size_t module_count,
                                     const km::GuestFilesystemApi* filesystem) {
    if (modules == nullptr || module_count == 0 || g_output_configuration.standalone > 1
        || filesystem == nullptr
        || (g_output_configuration.standalone == 1 && filesystem->create_file == nullptr)
        || __atomic_load_n(&g_activation_state, __ATOMIC_ACQUIRE) != 0) {
        return false;
    }

    uint64_t title_id = 0;
    if (km::km_svc_get_info(&title_id, InfoProgramId,
                            km::CurrentProcessPseudoHandle, 0) != km::ResultSuccess
        || (title_id != ScarletTitleId && title_id != VioletTitleId)) {
        return false;
    }

    const km::ModuleRange* main_module = nullptr;
    for (size_t index = 0; index < module_count; ++index) {
        if (!ValidateProfile(modules[index])) {
            continue;
        }
        if (main_module != nullptr) {
            return false;
        }
        main_module = &modules[index];
    }
    if (main_module == nullptr) {
        return false;
    }

    const auto* journal_path = title_id == ScarletTitleId
        ? ScarletJournalPath : VioletJournalPath;
    g_filesystem = *filesystem;
    g_main_base = main_module->base;
    g_title_id = title_id;
    g_journal_path = journal_path;
    g_standalone_path = title_id == ScarletTitleId
        ? ScarletStandalonePath : VioletStandalonePath;
    g_settings_snapshot = reinterpret_cast<uint64_t*>(
        g_main_base + RuntimeSnapshotOffset);
    // The managed exefs/main derivation reserves this aligned BSS slot. Zero is
    // the immutable hooks' explicit retail fallback and is safe to publish
    // until the runtime has initialized.
    PublishSnapshot(0);
    ResolveLuaApi(g_main_base, &g_lua);
    g_km_sv_registration_resume = g_main_base + RegistrationResumeOffset;

    uint32_t registration_stub[4]{};
    BuildRegistrationStub(registration_stub);
    const km::ExecutablePatch patches[] = {
        {g_main_base + RegistrationOffset, RegistrationPreimage, registration_stub,
         sizeof(registration_stub)},
    };

    // Arm callbacks before publishing the registration branch, which is the
    // last patch in the transaction. A failed transaction restores everything.
    __atomic_store_n(&g_activation_state, 1, __ATOMIC_RELEASE);
    if (!km::PatchExecutableTransaction(patches, sizeof(patches) / sizeof(patches[0]))) {
        __atomic_store_n(&g_activation_state, 0, __ATOMIC_RELEASE);
        g_settings_snapshot = nullptr;
        return false;
    }
    // Begin an asynchronous, unbounded journal retry immediately after the
    // verified hook is armed. Lua registration performs the same guarded
    // initialization synchronously when it arrives, while this worker covers
    // delayed SD mounting and guarantees that opening Options is not required.
    // Standalone storage uses nn::fs after the title creates the Lua VM.
    // Its SDK mutexes require a game thread with SDK thread-local state.
    if (g_output_configuration.standalone == 0) {
        StartInitializationWorker();
    }
    return true;
}
