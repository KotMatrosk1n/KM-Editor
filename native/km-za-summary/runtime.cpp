// \\\\\Matroskin///:
// Summary layout and views modified on January 1, 2027 for KM Editor's
// standalone Z-A 2.0.2 runtime. See LICENSE.reference for the original terms.
#include "km_runtime.hpp"

using u8 = uint8_t;
using u16 = uint16_t;
using u32 = uint32_t;
using u64 = uint64_t;

extern "C" void km_runtime_initialize();
extern "C" {
    uintptr_t km_layout_resume;
    uintptr_t km_refresh_resume;
}

namespace {
void (*volatile initialization_anchor)() = &km_runtime_initialize;

// Replay only the displaced prologue instruction. The tail branch leaves
// the caller's link register and all native arguments intact.
__attribute__((naked)) unsigned OriginalLayout(void*, void*, void*, const u8*, void*, void*, void*) {
    asm volatile("stp x29, x30, [sp, #-0x60]!\n"
                 "adrp x16, km_layout_resume\n"
                 "ldr x16, [x16, :lo12:km_layout_resume]\n"
                 "br x16");
}

__attribute__((naked)) void OriginalRefresh(void*, void* const*) {
    asm volatile("sub sp, sp, #0x30\n"
                 "adrp x16, km_refresh_resume\n"
                 "ldr x16, [x16, :lo12:km_refresh_resume]\n"
                 "br x16");
}

constexpr uintptr_t kBuildLayout = 0x2632700;
constexpr unsigned kStockSize = 0xa9a8;
constexpr unsigned kStockPaneCount = 0x149;
constexpr u64 kStockFingerprint = 0x10b2b784ad71de40ull;
constexpr unsigned kTextTemplate = 0x3490;
constexpr unsigned kBarTemplate = 0x8d18;
constexpr unsigned kInsertion = 0x903c;
constexpr unsigned kTextHeaderSize = 0xa8;
constexpr unsigned kTitleCount = 3;
constexpr unsigned kValueCount = 6;
constexpr unsigned kTextSize = kTextHeaderSize + 32;
constexpr unsigned kBarSize = 136;
constexpr unsigned kAddedSections = 2 * kTitleCount + kValueCount;
constexpr unsigned kAddedSize = (kTitleCount + kValueCount) * kTextSize + kTitleCount * kBarSize;
constexpr u16 kBitmapFont = 1;

// The layout keeps resource pointers after build, so the expanded copy lives for the game session.
alignas(16) u8 s_layout[kStockSize + kAddedSize]{};
bool s_ready{false};
bool s_building{};

template<class T>
T Read(const u8* at) {
    T value;
    km::MemoryCopy(&value, at, sizeof(value));
    return value;
}

template<class T>
void Put(u8* at, const T& value) {
    km::MemoryCopy(at, &value, sizeof(value));
}

bool Matches(const u8* source) {
    if (!source || km::MemoryCompare(source, "FLYT", 4) != 0 ||
        Read<u32>(source + 4) != 0x0014feff || Read<u32>(source + 8) != 0x09000000 ||
        Read<u32>(source + 12) != kStockSize || Read<u16>(source + 16) != kStockPaneCount) return false;
    u64 fingerprint = 0xcbf29ce484222645ull;
    for (unsigned i = 0; i < kStockSize; ++i) {
        fingerprint = (fingerprint ^ source[i]) * 0x100000001b3ull;
    }
    return fingerprint == kStockFingerprint;
}

void SetPane(u8* pane, const char* name, float x, float y, float width, float height) {
    constexpr u8 flags[] = {2, 0, 255, 0};
    const float transform[] = {x, y, 0, 0, 0, 0, 1, 1, width, height};
    Put(pane + 8, flags);
    km::MemorySet(pane + 12, 0, 32);
    for (unsigned i = 0; i < 31 && name[i]; ++i) pane[12 + i] = name[i];
    Put(pane + 44, transform);
}

void AddText(u8* pane, const u8* source, const char* name, const char16_t* text,
             float x, float y, float width, float height, const float (&size)[2]) {
    km::MemoryCopy(pane, source + kTextTemplate, kTextHeaderSize);
    km::MemorySet(pane + kTextHeaderSize, 0, 32);
    unsigned length = 0;
    while (text[length]) ++length;
    const auto textBytes = static_cast<u16>((length + 1) * sizeof(char16_t));
    km::MemoryCopy(pane + kTextHeaderSize, text, textBytes);
    SetPane(pane, name, x, y, width, height);
    Put<u32>(pane + 4, kTextSize);
    Put<u16>(pane + 0x54, 32);
    Put(pane + 0x56, textBytes);
    // The existing bitmap font contains every selector letter, digit, and the empty value dash.
    Put(pane + 0x5a, kBitmapFont);
    pane[0x5c] = 0;
    km::MemorySet(pane + 0x68, 255, 8);
    Put(pane + 0x70, size);
    Put<u32>(pane + 0x80, 0);
}

void AddBar(u8* pane, const u8* source, const char* name, float y) {
    km::MemoryCopy(pane, source + kBarTemplate, kBarSize);
    SetPane(pane, name, 331, y, 4, 32);
    constexpr u8 color[] = {181, 214, 77, 255};
    for (unsigned corner = 0; corner < 4; ++corner) Put(pane + 0x54 + corner * 4, color);
}

void Expand(const u8* source) {
    km::MemoryCopy(s_layout, source, kInsertion);
    km::MemoryCopy(s_layout + kInsertion + kAddedSize, source + kInsertion, kStockSize - kInsertion);
    Put<u32>(s_layout + 12, sizeof(s_layout));
    Put<u16>(s_layout + 16, kStockPaneCount + kAddedSections);

    auto* pane = s_layout + kInsertion;
    constexpr const char* labelNames[] = {"T_kmstats_stats", "T_kmstats_evs", "T_kmstats_ivs"};
    constexpr const char* barNames[] = {"P_kmstats_stats", "P_kmstats_evs", "P_kmstats_ivs"};
    constexpr const char16_t* titles[] = {u"Stats", u"EVs", u"IVs"};
    constexpr float labelY[] = {118, 69, 20};
    constexpr float labelSize[] = {21, 26};
    for (unsigned i = 0; i < kTitleCount; ++i) {
        AddText(pane, source, labelNames[i], titles[i], 292, labelY[i], 68, 32, labelSize);
        pane += kTextSize;
        AddBar(pane, source, barNames[i], labelY[i]);
        pane += kBarSize;
    }
    constexpr float valueX[] = {1, 119, 119, 0, -119, -119};
    constexpr float valueY[] = {184, 97, -8, -87, -8, 97};
    constexpr float valueSize[] = {27, 33};
    for (unsigned i = 0; i < kValueCount; ++i) {
        char name[] = "T_kmstats_num_00";
        name[sizeof(name) - 2] = '0' + i;
        AddText(pane, source, name, u"-", valueX[i], valueY[i], 66, 40, valueSize);
        pane += kTextSize;
    }
}

const u8* SummaryLayout(const u8* source) {
    if (!Matches(source)) return source;
    if (!__atomic_load_n(&s_ready, __ATOMIC_ACQUIRE)) {
        while (__atomic_test_and_set(&s_building, __ATOMIC_ACQUIRE)) {}
        if (!__atomic_load_n(&s_ready, __ATOMIC_RELAXED)) {
            Expand(source);
            __atomic_store_n(&s_ready, true, __ATOMIC_RELEASE);
        }
        __atomic_clear(&s_building, __ATOMIC_RELEASE);
    }
    return s_layout;
}

unsigned BuildLayout(void* layout, void* result, void* resources, const u8* data,
                     void* factory, void* options, void* overrides) {
    return OriginalLayout(layout, result, resources, SummaryLayout(data), factory, options, overrides);
}

constexpr uintptr_t kRefresh = 0xb240ac;
constexpr uintptr_t kPlaySelection = 0x2d6f188;
constexpr uintptr_t kSetGraphFrame = 0x2d6f2dc;
constexpr uintptr_t kSetJudgeHeader = 0xb241ec;
constexpr uintptr_t kFindPane = 0x23d414;
constexpr uintptr_t kReadLayout = 0x23d510;
constexpr uintptr_t kFindLayoutPane = 0x195bc;
constexpr uintptr_t kSetText = 0x264fbb0;
constexpr uintptr_t kGameTextBoxTable = 0x3bd6808;
constexpr uintptr_t kClearMaxEffect = 0x8ccc24;
constexpr unsigned kMode = 0x1f8;
constexpr unsigned kHeader = 0x1e8;
constexpr unsigned kGraph = 0x1f0;
constexpr unsigned kJudge = 0x118;
constexpr unsigned kPaneFlags = 0x58;
constexpr unsigned kPaneAlpha = 0x59;
constexpr unsigned kPaneX = 0x30;
constexpr unsigned kPaneName = 0xb0;
constexpr unsigned kValuesCount = 6;
constexpr unsigned kStatOrder[kValuesCount] = {0, 1, 2, 5, 4, 3};
constexpr unsigned kStats = 0, kEvs = 1, kIvs = 2;
uintptr_t s_main = 0;
u32 s_stick{0};
u32 s_usedStick = 0;

struct Instruction {
    uintptr_t address;
    u32 before;
    u32 after;
};

constexpr u32 Branch(uintptr_t from, uintptr_t to) {
    return 0x14000000u | (static_cast<u32>((to - from) / 4) & 0x03ffffffu);
}

constexpr u32 CondBranch(uintptr_t from, uintptr_t to, unsigned condition) {
    return 0x54000000u | ((static_cast<u32>((to - from) / 4) & 0x7ffffu) << 5) | condition;
}

constexpr u32 Cbz(uintptr_t from, uintptr_t to, unsigned reg) {
    return 0x34000000u | ((static_cast<u32>((to - from) / 4) & 0x7ffffu) << 5) | reg;
}

// Extend the existing Summary selection bounds and keep its native event dispatch.
constexpr uintptr_t kApplySelection = 0x2d2bbdc;
constexpr uintptr_t kLeaveSelection = 0x2d2bc28;
constexpr uintptr_t kNextView = 0x2d2bc38;
constexpr Instruction kSelectionPatch[] = {
    {0x2d2bbcc, 0x35000368, 0x1e202008},                                // fcmp s0, #0.0
    {0x2d2bbd0, 0x1e202008, CondBranch(0x2d2bbd0, kNextView, 13)},       // b.le
    {0x2d2bbd4, 0x54000325, Cbz(0x2d2bbd4, kLeaveSelection, 8)},       // cbz w8
    {0x2d2bbd8, 0x52800021, 0x51000501},                                // sub w1, w8, #1
    {0x2d2bbdc, 0xf940fa60, 0},                                         // bl ApplySelection
    {0x2d2bbe0, 0xb901fa61, Cbz(0x2d2bbe0, kLeaveSelection, 0)},        // cbz w0
    {0x2d2bbe4, 0x94010d69, 0xd503201f},                                // nop
    {0x2d2bc38, 0x7100051f, CondBranch(0x2d2bc38, kLeaveSelection, 5)},  // b.pl
    {0x2d2bc3c, 0x54ffff61, 0x7100091f},                                // cmp w8, #2
    {0x2d2bc40, 0x1e202008, CondBranch(0x2d2bc40, kLeaveSelection, 2)},  // b.hs
    {0x2d2bc44, 0x54ffff2d, 0x11000501},                                // add w1, w8, #1
    {0x2d2bc48, 0x2a1f03e1, Branch(0x2d2bc48, kApplySelection)},        // b
    {0x2d2bc4c, 0x17ffffe4, 0xd503201f},                                // nop
};

template<class T>
T& Field(void* object, unsigned offset) {
    return *reinterpret_cast<T*>(static_cast<u8*>(object) + offset);
}

template<class Fn>
Fn Native(uintptr_t offset) {
    return reinterpret_cast<Fn>(s_main + offset);
}

struct Name {
    u64 hash = 0xcbf29ce484222325ull;
    const char* text;
    u64 length = 0;
    void* allocation = nullptr;

    explicit Name(const char* value) : text(value) {
        for (const auto* p = value; *p; ++p) {
            hash = (hash ^ static_cast<u8>(*p)) * 0x100000001b3ull;
            ++length;
        }
    }
};
static_assert(sizeof(Name) == 32);

void* Pane(void* view, const char* path) {
    const Name key(path);
    auto* pane = Native<void*(*)(void*, const Name*)>(kFindPane)(view, &key);
    if (!pane) return nullptr;
    const char* name = path;
    for (const char* p = path; *p; ++p) if (*p == '/') name = p + 1;
    for (unsigned i = 0; i < 24; ++i) {
        if (Field<char>(pane, kPaneName + i) != name[i]) return nullptr;
        if (!name[i]) return pane;
    }
    return nullptr;
}

bool IsTextBox(void* pane) {
    // Summary creates the game's TextBox subclass with the native text storage.
    return pane && Field<uintptr_t>(pane, 0) == s_main + kGameTextBoxTable &&
           Field<u16>(pane, 0x110) > 1 && Field<void*>(pane, 0xd8) && Field<void*>(pane, 0xf0);
}

bool Text(void* pane, const char16_t* value) {
    if (!IsTextBox(pane)) return false;
    unsigned length = 0;
    while (value[length]) ++length;
    if (length >= Field<u16>(pane, 0x110)) return false;
    return Native<unsigned(*)(void*, const char16_t*, u16)>(kSetText)(pane, value, 0) == length;
}

void Visible(void* pane, bool visible) {
    auto& flags = Field<u8>(pane, kPaneFlags);
    flags = static_cast<u8>((flags & ~1u) | unsigned(visible));
}

struct Selector {
    void* labels[3]{};
    void* bars[3]{};
    void* stock[2]{};
    void* prompt = nullptr;

    bool Find(void* view) {
        constexpr const char* labelsNames[] = {"T_kmstats_stats", "T_kmstats_evs", "T_kmstats_ivs"};
        constexpr const char* barsNames[] = {"P_kmstats_stats", "P_kmstats_evs", "P_kmstats_ivs"};
        for (unsigned i = 0; i < 3; ++i) {
            labels[i] = Pane(view, labelsNames[i]);
            bars[i] = Pane(view, barsNames[i]);
            if (!bars[i] || !IsTextBox(labels[i])) return false;
        }
        stock[0] = Pane(view, "L_page_switch_00/W_switch_00");
        stock[1] = Pane(view, "L_page_switch_00/W_switch_01");
        prompt = Pane(view, "L_page_switch_00/P_key_icon_00");
        return stock[0] && stock[1] && prompt;
    }

    void Show(unsigned mode) {
        constexpr const char16_t* titles[] = {u"Stats", u"EVs", u"IVs"};
        for (auto* bar : stock) Visible(bar, false);
        Field<float>(prompt, kPaneX) = 36.0f;
        for (unsigned i = 0; i < 3; ++i) {
            Field<u8>(bars[i], kPaneAlpha) = i == mode ? 255 : 52;
            Visible(bars[i], true);
            if (Text(labels[i], titles[i])) {
                Field<u8>(labels[i], kPaneAlpha) = i == mode ? 255 : 184;
                Visible(labels[i], true);
            }
        }
    }
};

bool ApplySelection(void* summary, unsigned requested) {
    auto& current = Field<unsigned>(summary, kMode);
    auto* graph = Field<void*>(summary, kGraph);
    auto* header = Field<void*>(summary, kHeader);
    if (!graph || requested > kIvs || current == requested) return false;
    const bool down = requested > current;
    Selector selector{};
    if (header && selector.Find(header)) {
        // Claim the sampled stick tilt before the native sound or prompt animation.
        const u32 gesture = __atomic_load_n(&s_stick, __ATOMIC_RELAXED);
        if ((gesture & 3u) != (down ? 2u : 1u) || s_usedStick == gesture) return false;
        s_usedStick = gesture;
    } else if (requested > kEvs) {
        return false;
    }
    current = requested;
    Native<void(*)(void*, unsigned)>(kPlaySelection)(graph, down ? 1u : 0u);
    return true;
}

bool Values(void* const* reference, unsigned mode, unsigned (&numbers)[kValuesCount]) {
    if (!reference || !*reference) return false;
    void* mon = *reference;
    void* vtable = Field<void*>(mon, 0);
    if (!vtable) return false;
    // These are the same accessors used by the stock EV graph and IV Judge.
    using Getter = unsigned(*)(void*, unsigned);
    auto read = Field<Getter>(vtable, mode == kIvs ? 0x320 : 0xf0);
    const auto at = reinterpret_cast<uintptr_t>(read);
    // The battle getter substitutes 31 for Hyper Training. Show the stored IV instead.
    if (mode == kIvs && at == s_main + 0x699930) read = Native<Getter>(0x1944c);
    if (at < s_main || at - s_main >= 0x3163f70 || (at & 3)) return false;
    const unsigned limit = mode == kIvs ? 31 : 252;
    for (unsigned i = 0; i < kValuesCount; ++i) {
        numbers[i] = read(mon, kStatOrder[i]);
        if (numbers[i] > limit) return false;
    }
    return true;
}

// The radar resolves its panes through a different native layout reference than the Summary header.
struct LayoutLease {
    void* owner;
    void* guard;
    void* layout;

    ~LayoutLease() {
        void* refs[] = {guard, owner};
        for (auto* ref : refs) {
            if (ref) Field<void(*)(void*)>(Field<void*>(ref, 0), 0x18)(ref);
        }
    }
};
static_assert(sizeof(LayoutLease) == 24);

void SetStockValues(void* graph, bool showStats, bool showJudge) {
    constexpr const char* defaultPaths[] = {"L_radar_00/T_v_gstatus_00", "L_radar_00/T_v_gstatus_01",
        "L_radar_00/T_v_gstatus_02", "L_radar_00/T_v_gstatus_03", "L_radar_00/T_v_gstatus_04",
        "L_radar_00/T_v_gstatus_05"};
    constexpr const char* judgePaths[] = {"L_radar_00/T_v_judge_00", "L_radar_00/T_v_judge_01",
        "L_radar_00/T_v_judge_02", "L_radar_00/T_v_judge_03", "L_radar_00/T_v_judge_04",
        "L_radar_00/T_v_judge_05"};
    const auto layout = Native<LayoutLease(*)(void*)>(kReadLayout)(static_cast<u8*>(graph) + 0x58);
    if (!layout.owner || !layout.guard || !layout.layout) return;
    const auto find = Native<void*(*)(void*, const Name*)>(kFindLayoutPane);
    for (unsigned i = 0; i < kValuesCount; ++i) {
        const Name defaultPath(defaultPaths[i]);
        const Name judgePath(judgePaths[i]);
        if (auto* pane = find(layout.layout, &defaultPath)) Visible(pane, showStats);
        if (auto* pane = find(layout.layout, &judgePath)) Visible(pane, showJudge);
    }
}

void ShowValues(void* header, void* graph, unsigned mode, const unsigned* numbers) {
    constexpr const char* paths[] = {"T_kmstats_num_00", "T_kmstats_num_01", "T_kmstats_num_02",
        "T_kmstats_num_03", "T_kmstats_num_04", "T_kmstats_num_05"};
    void* panes[kValuesCount]{};
    bool ready = mode != kStats;
    for (unsigned i = 0; i < kValuesCount; ++i) {
        panes[i] = Pane(header, paths[i]);
        if (!ready) continue;
        char16_t digits[4] = u"-";
        if (numbers) {
            const unsigned value = numbers[i];
            unsigned pos = 0;
            if (value >= 100) digits[pos++] = u'0' + value / 100;
            if (value >= 10) digits[pos++] = u'0' + value / 10 % 10;
            digits[pos] = u'0' + value % 10;
        }
        ready = Text(panes[i], digits);
    }
    for (auto* pane : panes) if (pane) Visible(pane, ready);
    SetStockValues(graph, mode == kStats || (!ready && mode == kEvs), !ready && mode == kIvs);
}

void SetIvChart(void* graph, const unsigned (&numbers)[kValuesCount]) {
    auto* storage = Field<void*>(graph, 0xc8);
    auto* data = storage ? Field<void*>(storage, 0x40) : nullptr;
    if (!data) return;
    // Each of the two native chart layers holds six vertex ratios in radar order.
    for (unsigned layer = 0; layer < 2; ++layer) {
        const unsigned stride = 0x44 * layer;
        for (unsigned i = 0; i < kValuesCount; ++i) {
            Field<float>(data, 0xa0 + stride + i * sizeof(float)) = float(numbers[i]) / 31.0f;
        }
        Field<u8>(data, 0xe0 + stride) = 1;
    }
    for (unsigned i = 0; i < kValuesCount; ++i) {
        Native<void(*)(void*, unsigned, unsigned)>(kClearMaxEffect)(graph, i, 0);
    }
}

void RefreshSummary(void* summary, void* const* reference) {
    auto& current = Field<unsigned>(summary, kMode);
    const unsigned mode = current;
    auto* header = Field<void*>(summary, kHeader);
    auto* graph = Field<void*>(summary, kGraph);
    Selector selector{};
    if (mode > kIvs || !header || !graph || !selector.Find(header)) {
        // Without the matching layout, keep the stock two view behavior.
        if (mode == kIvs) current = kEvs;
        OriginalRefresh(summary, reference);
        return;
    }

    unsigned numbers[kValuesCount]{};
    const bool haveValues = mode != kStats && Values(reference, mode, numbers);
    auto& judge = Field<u8>(graph, kJudge);
    const bool changed = bool(judge) != (mode == kIvs);
    judge = mode == kIvs;
    if (changed) {
        Native<void(*)(void*, unsigned)>(kSetGraphFrame)(graph, mode == kEvs ? 1 : 0);
        if (changed && reference && *reference) {
            Native<void(*)(void*, void* const*, unsigned)>(kSetJudgeHeader)(header, reference, judge);
        }
    }
    OriginalRefresh(summary, reference);
    if (mode == kIvs) {
        const unsigned empty[kValuesCount]{};
        SetIvChart(graph, haveValues ? numbers : empty);
    }
    ShowValues(header, graph, mode, haveValues ? numbers : nullptr);
    selector.Show(mode);
}

bool WitnessesMatch() {
    constexpr struct { uintptr_t offset; u32 word; } targets[] = {
        {kBuildLayout, 0xa9ba7bfd}, {0x2632748, 0xaa0303f6}, {0x26328b4, 0x79400ec8},
        {kRefresh, 0xd100c3ff}, {kSetGraphFrame, 0xd10183ff},
        {kPlaySelection, 0xd10183ff},
        {0x699930, 0xf9402800}, {0x69999c, 0x17e5feae},
        {0x1944c, 0xf9402800}, {0x19450, 0x14000001}, {0x194b4, 0xf9402800},
        {kSetJudgeHeader, 0xd102c3ff}, {kFindPane, 0xd10103ff},
        {kReadLayout, 0xd100c3ff}, {kFindLayoutPane, 0xf940bc00},
        {kSetText, 0xa9bd7bfd}, {kClearMaxEffect, 0xd10143ff},
    };
    for (const auto& target : targets) {
        if (*reinterpret_cast<const u32*>(s_main + target.offset) != target.word) return false;
    }
    for (const auto& edit : kSelectionPatch) {
        if (*reinterpret_cast<const u32*>(s_main + edit.address) != edit.before) return false;
    }
    return true;
}

void NoteStick(int axis) {
    const u32 previous = __atomic_load_n(&s_stick, __ATOMIC_RELAXED);
    // Do not arm another step until the stick returns to the center dead zone.
    const u32 direction = axis > -4096 && axis < 4096 ? 0u :
                          (previous & 3u) ? previous & 3u :
                          axis > 8192 ? 1u : axis < -8192 ? 2u : 0u;
    if (direction != (previous & 3u)) {
        __atomic_store_n(&s_stick, ((previous & ~3u) + 4u) | direction, __ATOMIC_RELAXED);
    }
}

// The game's controller adapters tail-call GetNpadStates. Pass every
// sample through unchanged and observe only the newest connected state.
template<uintptr_t plt>
int Sample(void* states, int capacity, const u32* id) {
    const int count = Native<int(*)(void*, int, const u32*)>(plt)(states, capacity, id);
    if (count > 0 && states && (Field<u32>(states, 32) & 1u)) NoteStick(Field<int>(states, 28));
    return count;
}

template<uintptr_t plt>
void SampleOne(void* state, const u32* id) {
    Native<void(*)(void*, const u32*)>(plt)(state, id);
    if (state && (Field<u32>(state, 32) & 1u)) NoteStick(Field<int>(state, 28));
}

void Install() {
    if (!WitnessesMatch()) return;
    const struct { uintptr_t offset; u32 before; uintptr_t target; } hooks[] = {
        {kBuildLayout, 0xa9ba7bfd, uintptr_t(BuildLayout)},
        {kRefresh, 0xd100c3ff, uintptr_t(RefreshSummary)},
        {0x12d4be4, 0x947a32c3, uintptr_t(SampleOne<0x31616f0>)},
        {0x12d59f8, 0x947a2f42, uintptr_t(SampleOne<0x3161700>)},
        {0x12d6228, 0x947a2d3a, uintptr_t(SampleOne<0x3161710>)},
        {0x12d6820, 0x947a2bc0, uintptr_t(SampleOne<0x3161720>)},
        {0x12d6d80, 0x947a2a6c, uintptr_t(SampleOne<0x3161730>)},
        {0x15004bc, 0x14718491, uintptr_t(SampleOne<0x3161700>)},
        {0x15004d8, 0x14718486, uintptr_t(SampleOne<0x31616f0>)},
        {0x150056c, 0x14718469, uintptr_t(SampleOne<0x3161710>)},
        {0x1500588, 0x14718466, uintptr_t(SampleOne<0x3161720>)},
        {0x15005a4, 0x14718463, uintptr_t(SampleOne<0x3161730>)},
        {0x15004cc, 0x147184e9, uintptr_t(Sample<0x3161870>)},
        {0x15004e8, 0x147184e6, uintptr_t(Sample<0x3161880>)},
        {0x150057c, 0x147184f9, uintptr_t(Sample<0x3161960>)},
        {0x1500598, 0x147184f6, uintptr_t(Sample<0x3161970>)},
        {0x15005b4, 0x147184f3, uintptr_t(Sample<0x3161980>)},
    };
    constexpr size_t count = sizeof(hooks) / sizeof(*hooks) + sizeof(kSelectionPatch) / sizeof(*kSelectionPatch);
    km::ExecutablePatch patches[count];
    u32 words[count];
    size_t i = 0;
    auto add = [&](uintptr_t offset, const u32& before, u32 word, uintptr_t target) {
        const auto address = s_main + offset;
        if (target) {
            const auto displacement = static_cast<intptr_t>(target - address);
            if ((displacement & 3) || displacement < -0x8000000 || displacement >= 0x8000000) return false;
            word |= Branch(address, target);
        }
        words[i] = word;
        patches[i] = {address, &before, &words[i], sizeof(u32)};
        ++i;
        return true;
    };
    for (const auto& hook : hooks)
        if (!add(hook.offset, hook.before, (hook.before >> 26) == 37 ? 0x80000000u : 0, hook.target)) return;
    for (const auto& edit : kSelectionPatch) {
        const bool call = edit.address == kApplySelection;
        if (!add(edit.address, edit.before, call ? 0x80000000u : edit.after, call ? uintptr_t(ApplySelection) : 0)) return;
    }
    km_layout_resume = s_main + kBuildLayout + 4;
    km_refresh_resume = s_main + kRefresh + 4;
    km::PatchExecutableTransaction(patches, i);
}
}

extern "C" void km_runtime_initialize() {
    if (initialization_anchor != &km_runtime_initialize) return;
    km::ModuleRange modules[16]{};
    size_t count = 0;
    if (!km::FindMappedModules(modules, 16, &count)) return;
    for (size_t i = 0; i < count; ++i) {
        const auto& m = modules[i];
        if (m.ro_base - m.base != 0x3164000 || m.data_base - m.base != 0x3BC2000) continue;
        s_main = m.base;
        Install();
        return;
    }
}
