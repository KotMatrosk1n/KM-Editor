// SPDX-License-Identifier: GPL-3.0-only
#include "km_runtime.hpp"
#include "notices.hpp"

extern "C" void km_runtime_initialize();
extern "C" {
alignas(16) __attribute__((used, visibility("hidden"))) uint8_t km_za_catalog[262144] = {'K','M','Z','A','G','F','0','0'};
}
namespace {
void (*volatile initialization_anchor)() = &km_runtime_initialize;
uintptr_t base;
bool granting;
struct Entry {
    uint8_t code[16];
    uint8_t listed;
    uint8_t unlockEvent;
    uint8_t randomForm;
    uint8_t reserved[5];
    uint64_t quest;
    uint8_t card[712];
};
static_assert(sizeof(Entry) == 744);
const Entry* grantingGift;

template<class T> T& Field(uintptr_t address, size_t offset = 0) {
    return *reinterpret_cast<T*>(address + offset);
}
template<class R, class... A> R Native(uintptr_t offset, A... args) {
    return reinterpret_cast<R (*)(A...)>(base + offset)(args...);
}
uint64_t Digest(const uint8_t* bytes, size_t length, bool catalog = false) {
    uint64_t hash = 14695981039346656037ULL;
    for (size_t i = 0; i < length; ++i)
        hash = (hash ^ (catalog && i >= 16 && i < 24 ? 0 : bytes[i])) * 1099511628211ULL;
    return hash;
}
uint32_t Count() { return Field<uint32_t>(reinterpret_cast<uintptr_t>(km_za_catalog), 8); }
const Entry& Gift(size_t i) { return reinterpret_cast<const Entry*>(km_za_catalog + 32)[i]; }
bool ValidCatalog() {
    const auto p = reinterpret_cast<uintptr_t>(km_za_catalog);
    if (Field<uint32_t>(p) != 0x415A4D4B || Field<uint32_t>(p, 4) != 0x32304647 ||
        !Count() || Count() > 128 || Field<uint32_t>(p, 12) > sizeof(km_za_catalog) - 32 - Count() * sizeof(Entry)
        || Field<uint64_t>(p, 16) != Digest(km_za_catalog, sizeof(km_za_catalog), true)) return false;
    for (size_t i = 0; i < Count(); ++i) {
        const auto& gift = Gift(i);
        auto id = Field<uint32_t>(reinterpret_cast<uintptr_t>(gift.card), 8);
        if (gift.randomForm > 1 || (gift.randomForm && (gift.card[17] != 1 ||
            Field<uint16_t>(reinterpret_cast<uintptr_t>(gift.card), 0x270) != 665))) return false;
        if (gift.unlockEvent > 3 || (gift.unlockEvent && (id == 2004 || id == 2002 || id == 2003)) ||
            !id || id >= 2048 || gift.card[16] != 1 || gift.card[17] < 1 || gift.card[17] > 6 ||
            gift.card[18] || gift.card[19] || (!gift.listed && !gift.code[0])) return false;
        for (size_t j = 0; j < i; ++j)
            if (id == Field<uint32_t>(reinterpret_cast<uintptr_t>(Gift(j).card), 8) ||
                (gift.code[0] && !km::MemoryCompare(gift.code, Gift(j).code, 16))) return false;
    }
    return true;
}

// Reuse the normal parser, eligibility filter, confirmation screen, and receipt list.
struct Name { uint64_t hash; const char* text; size_t length; uintptr_t owner; };
constexpr Name Key(const char* text) {
    uint64_t hash = 0xCBF29CE484222645ULL; // Z-A name seed differs from the catalog seed.
    size_t length = 0;
    while (text[length]) hash = (hash ^ text[length++]) * 1099511628211ULL;
    return {hash, text, length, 0};
}

// These are the gift receipt flags. Quest progress is only ever read.
Name EventFlag(uint8_t event) {
    switch (event) {
        case 1: return Key("flag_Fushigina_Okurimono_dim_MgabuZ");
        case 2: return Key("flag_Fushigina_Okurimono_sub_0119");
        case 3: return Key("flag_Fushigina_Okurimono_sub_0120");
        default: return {};
    }
}

constexpr uintptr_t progress = 0x610DF00;
uintptr_t Lookup(size_t first, size_t end, uint64_t hash) {
    for (size_t offset = first; offset < end; offset += 0x38) {
        auto node = Native<uintptr_t>(0x92DDE0, base + progress + offset, &hash);
        if (node) return node;
    }
    return 0;
}

bool Available(const Entry& entry) {
    if (!entry.quest && !entry.unlockEvent) return true;
    if (!Field<uint32_t>(base, progress + 0x200)) return false;
    if (entry.quest) {
        auto work = Lookup(0xF0, 0x1D0, entry.quest);
        if (!work || Field<uint32_t>(work, 0x18) != 255) return false;
    }
    return !entry.unlockEvent || Lookup(0x48, 0xF0, EventFlag(entry.unlockEvent).hash);
}

int Populate(uintptr_t model, const uint8_t* code) {
    auto list = model + 0x1B8;
    Native<void>(0x2DB78A4, list);
    for (size_t i = 0; i < Count(); ++i) {
        const auto& entry = Gift(i);
        if (!Available(entry)) continue;
        if (code ? entry.code[0] && !km::MemoryCompare(code, entry.code, 16) : entry.listed)
            Native<void>(0x2DB7300, list, entry.card, sizeof(entry.card));
    }
    int result = Native<int>(0x2DB7500, list);
    if (!result) Native<void>(0x2C6663C, model);
    return result;
}
void Start(uintptr_t, uintptr_t action) { Native<void>(0x9A0B00, action); }
// The menu polls for a lost connection on every frame while choosing a gift.
// A local list has no session to lose. Keep the screen's own closing guard.
bool LocalListActive(uintptr_t screen, bool) { return !Field<uint8_t>(screen, 0x170); }
bool List(uintptr_t model, uintptr_t callback) {
    const int result = Populate(model, nullptr);
    Native<void>(0x2C6EE10, callback, &result);
    return true;
}
void AfterKeyboard(uintptr_t screen, bool accepted) {
    const auto text = Field<uintptr_t>(screen, 0x168);
    if (!accepted || !text) return Native<void>(0x2C6ADC4, screen);
    uint8_t code[16]{};
    auto length = Native<unsigned>(0x409DB8, text);
    auto chars = Native<const uint16_t*>(0x409DB0, text);
    if (chars && length >= 5 && length <= 16) {
        for (unsigned i = 0; i < length; i++) {
            auto c = chars[i];
            if (c >= 'a' && c <= 'z') c -= 32;
            if (!(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9')) { code[0] = 0; break; }
            code[i] = c;
        }
    }
    // A local code only filters the catalog. Release the keyboard string with
    // the menu's own setter so save and exit follow the normal list path.
    Native<void>(0x7780F4, screen + 0x168, uintptr_t{0});
    Native<void>(0x2C6B42C, screen, Populate(Field<uintptr_t>(screen, 0x178), code));
}

// The confirmation callback also remembers which menu entry was used,
// independently of the string. Both local paths finish as a list claim.
void ConfirmLocal(uintptr_t selection) {
    Native<void>(0x2C6B1F8, Field<uintptr_t>(selection), Field<uint32_t>(selection, 8));
}

enum class Status { Ready, Unavailable, Bag, Money, Owned, Oversized };

Status CheckClothing(uintptr_t card) {
    if (!Field<uint32_t>(base, 0x610A980) || !Field<uint32_t>(base, 0x612A700)) return Status::Unavailable;
    const auto wardrobe = Native<uintptr_t>(0x292DEE0, base + 0x610A580);
    if (!wardrobe || !Field<uintptr_t>(wardrobe, 0x40)) return Status::Unavailable;

    // The grant callback tests ownership one piece at a time, after it may
    // already have added a previous piece. Query the same bit in all ten
    // wardrobe categories before granting any part of the outfit.
    for (unsigned i = 0; i < 6; ++i) {
        const auto id = Field<uint32_t>(card, 0x18 + 4 * i);
        if (id == 0xFFFFFFFF) continue;
        for (unsigned category = 0; category < 10; ++category)
            if (Native<bool>(0x291E02C, wardrobe, category, id)) return Status::Owned;
    }
    return Status::Ready;
}

struct BagEntry { uint64_t item_quantity, metadata; };
Status CheckReward(uintptr_t model, uintptr_t card, uint16_t* blockedItem = nullptr) {
    const auto type = Field<uint8_t>(card, 0x11);
    if (type == 1) return Native<bool>(0x2C66284, model) ? Status::Unavailable : Status::Ready;
    if (type == 4) return CheckClothing(card);
    if (type == 5) {
        auto root = Field<uintptr_t>(base, 0x3EC32B8);
        if (!root || !Field<uint32_t>(root, 0x140)) return Status::Unavailable;
        auto wallet = Native<uintptr_t>(0xA718C8, root + 0x10);
        auto amount = Field<uint32_t>(card, 0x18);
        if (!wallet || amount > 9999999) return Status::Unavailable;
        return Field<uint32_t>(wallet, 0x40) > 9999999 - amount ? Status::Money : Status::Ready;
    }
    if ((type == 3 || type == 6) && !Field<uint32_t>(base, 0x610E100)) return Status::Unavailable;
    if (type != 2 && type != 3) return type == 6 ? Status::Ready : Status::Unavailable;

    // Check every item before the first effect, including both Mewtwo stones.
    auto catalog = Field<uintptr_t>(base, 0x3EC3320);
    if (!catalog || !Field<uint32_t>(base, 0x610D940)) return Status::Unavailable;
    auto items = card + (type == 2 ? 0x18 : 0x6C);
    for (unsigned i = 0; i < 6; i++) {
        auto id = Field<uint16_t>(items, i * 4);
        if (!id) continue;
        auto qty = Field<uint16_t>(items, i * 4 + 2);
        auto current = Native<BagEntry>(0x2BC8EC, unsigned(id)).item_quantity >> 32;
        auto limit = Native<unsigned>(0xA5A228, catalog, unsigned(id));
        if (current + qty > limit) {
            if (blockedItem) *blockedItem = id;
            // Emptying this stack cannot help if the gift alone exceeds the cap.
            if (qty > limit) return Status::Oversized;
            return limit == 1 && current ? Status::Owned : Status::Bag;
        }
    }
    return Status::Ready;
}

// The game may defer a notice. Keep the reason and item in its by-value
// key, so there is no global "last error" to clear when the player backs out.
constexpr char noticeTag[] = "km_gift_capacity";
void Select(uintptr_t context, const uint32_t* selection) {
    auto screen = Field<uintptr_t>(context);
    if (Field<uint8_t>(screen, 0x170)) return;
    const auto index = *selection;
    auto model = Field<uintptr_t>(screen, 0x178);
    // Let the game handle invalid selections, duplicates, and full Boxes first.
    if (Native<uint8_t>(0x2C661B8, model, index) == 0) {
        auto card = Field<uintptr_t>(model, 0x1B8) + index * 0x2F8;
        uint16_t item = 0;
        const auto status = CheckReward(model, card, &item);
        if (status != Status::Ready && status != Status::Unavailable) {
            // Match the selection screen's transition to a dismissible notice.
            auto& focus = Field<uint8_t>(screen, 0x122);
            if (focus) {
                Field<uint8_t>(screen, 0x123) = focus;
                focus = 0;
                Native<void>(0x2C6C640, screen);
            }
            const Name reason{(uint64_t(status) << 16) | item, noticeTag, sizeof(noticeTag) - 1, 0};
            return Native<void>(0x2C6A778, screen, &reason);
        }
    }
    Native<void>(0x2C6A890, screen, index, Field<uint8_t>(context, 8) != 0);
}

// Like the game's own message lookup, return a managed string indirectly in
// x8 and release the reference after copying the short, plain item name.
struct GameString {
    uintptr_t value;
    ~GameString() { Native<void>(0x7780F4, &value, uintptr_t{0}); }
};
size_t ItemHeading(uint16_t item, char16_t* dest, size_t space) {
    if (!item) return 0;
    const auto bank = Field<uintptr_t>(base, 0x3EC6800);
    if (!bank || !Field<uint32_t>(bank, 0x140)) return 0;
    constexpr auto table = Key("itemname");
    char label[16];
    Native<int>(0x31607C0, label, sizeof(label), "ITEMNAME_%03d", unsigned(item));
    const auto name = Key(label);
    auto text = Native<GameString>(0x410A30, bank, &table, &name, 0u);
    if (!text.value) return 0;
    const auto length = Native<unsigned>(0x409DB8, text.value);
    const auto chars = Native<const char16_t*>(0x409DB0, text.value);
    if (!chars || !length || length > 32 || length + 1 > space) return 0;
    for (unsigned i = 0; i < length; ++i)
        if (chars[i] < 0x20) return 0;
    km::MemoryCopy(dest, chars, length * sizeof(char16_t));
    dest[length] = u'\n';
    return length + 1;
}

void DrawNotice(uintptr_t panel, const Name* key) {
    constexpr auto target = Key("T_notice_00");
    constexpr auto fallback = Key("msg_o_mystery_win_08");
    auto layout = Field<uintptr_t>(panel, 0xC0);
    if (key->text != noticeTag) return Native<void>(0x6F5950, layout, &target, key);

    auto slot = Native<uint8_t>(0x2DC1CE0);
    const auto& messages = notices[slot < sizeof(notices) / sizeof(*notices) ? slot : 1];
    const auto status = Status(key->hash >> 16);
    const char16_t* text;
    switch (status) {
    case Status::Bag: text = messages.bag; break;
    case Status::Money: text = messages.money; break;
    case Status::Owned: text = messages.owned; break;
    case Status::Oversized: text = messages.oversized; break;
    default: return Native<void>(0x6F5950, layout, &target, &fallback);
    }
    size_t length = 0;
    while (text[length]) ++length;
    // Only write the notice layout's own mutable output string. No changes
    // to shared message banks or strings used by other screens.
    auto& output = Field<uintptr_t>(layout, 0x58);
    if (!output || !Field<uint8_t>(output, 0x54) || !Field<uintptr_t>(output, 0x30)
        || length >= Field<uint16_t>(output, 0x50))
        return Native<void>(0x6F5950, layout, &target, &fallback);
    auto dest = Field<char16_t*>(output, 0x30);
    auto prefix = ItemHeading(uint16_t(key->hash), dest, Field<uint16_t>(output, 0x50) - length - 1);
    km::MemoryCopy(dest + prefix, text, (length + 1) * sizeof(char16_t));
    Field<uint16_t>(output, 0x52) = prefix + length;
    Native<void>(0xFDEE40, layout, &target, &output);
}

// Roll only after the game has accepted the original entry. Keep the catalog
// and the menu copy immutable so cancellation or a failed grant can be retried.
bool GrantSpewpa(uintptr_t manager, uintptr_t card) {
    constexpr uint8_t patterns[] = {0, 1, 2, 3, 5, 7, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18};
    alignas(8) uint8_t reward[0x2F8];
    km::MemoryCopy(reward, reinterpret_cast<const void*>(card), sizeof(reward));
    uint64_t tick;
    asm volatile("mrs %0, cntpct_el0" : "=r"(tick));
    reward[0x272] = patterns[(tick ^ (tick >> 11) ^ (tick >> 23)) & 15];
    uint16_t sum = 0xffff;
    for (size_t i = 0; i < 712; ++i) {
        if (i != 0x2C0 && i != 0x2C1) sum ^= uint16_t(reward[i]) << 8;
        for (int bit = 0; bit < 8; ++bit)
            sum = (sum << 1) ^ ((sum & 0x8000) ? 0x1021 : 0);
    }
    Field<uint16_t>(uintptr_t(reward), 0x2C0) = sum;
    return Native<bool>(0x2DBFFE8, manager, uintptr_t(reward));
}

bool Grant(uintptr_t model, uint32_t index) {
    if (__atomic_test_and_set(&granting, __ATOMIC_ACQUIRE)) return false;
    struct Unlock { ~Unlock() { __atomic_clear(&granting, __ATOMIC_RELEASE); } } unlock;
    auto list = model + 0x1B8;
    if (index >= Native<uint32_t>(0x2DB77C0, list)) return false;
    auto card = Field<uintptr_t>(list) + index * 0x2F8;
    auto display = Field<uintptr_t>(model, 0x170);
    auto manager = Field<uintptr_t>(model, 0x198);
    if (!manager || !display || display + (index + 1) * 0x88 > Field<uintptr_t>(model, 0x178)
        || !Field<uint8_t>(card, 0x2C8) || Field<uint8_t>(card, 0x2D4)) return false;

    // The game stamps the first eight bytes when resolving variants. Everything else
    // must match an enabled entry. Never infer eligibility from the rolling receipts.
    for (size_t i = 0; i < Count(); i++) {
        if (km::MemoryCompare(Gift(i).card + 8, reinterpret_cast<const void*>(card + 8), 704)) continue;
        if (!Available(Gift(i)) || !Native<bool>(0x2DC02F0, manager, card) || CheckReward(model, card) != Status::Ready) return false;
        // The native parser skips the four relearn slots. Keep the exact matched
        // card available only during the synchronous grant that creates this Pokemon.
        __atomic_store_n(&grantingGift, &Gift(i), __ATOMIC_RELEASE);
        const bool success = Gift(i).randomForm ? GrantSpewpa(manager, card) : Native<bool>(0x2DBFFE8, manager, card);
        __atomic_store_n(&grantingGift, static_cast<const Entry*>(nullptr), __ATOMIC_RELEASE);
        if (!success) return false;
        if (auto event = Gift(i).unlockEvent) {
            const auto flag = EventFlag(event);
            Native<bool>(0x9D0114, base + progress, &flag, 1u);
        }
        Field<uint8_t>(display + index * 0x88, 0xD) = 0;
        return true;
    }
    return false;
}

// Use the game's own record access and restore its original edit state.
struct PokemonRecord {
    uintptr_t editor = 0, record = 0;
    bool opened = false;
    explicit PokemonRecord(uintptr_t pokemon) {
        const auto entity = Field<uintptr_t>(pokemon, 0x50);
        if (!entity || !(editor = Field<uintptr_t>(entity, 0x70))) return;
        opened = !Native<bool>(0xE47A14, editor);
        if (opened) Native<void>(0xE480E0, editor);
        record = Field<uintptr_t>(editor, 0x10);
        if (record && (Field<uint16_t>(record, 4) & 4)) record = 0;
    }
    ~PokemonRecord() { if (opened) Native<void>(0xE48250, editor); }
    uintptr_t Block(unsigned index) const {
        const auto order = (Field<uint32_t>(record) >> 13) & 31;
        return record + 8 + 0x50 * Field<uint8_t>(base + 0x3303AB0, order * 4 + index);
    }
    uintptr_t Relearn() const { return Block(1) + 0x2A; }
};

// Finish the new gift before it enters the party or a Box.
void ApplyGiftDetails(uintptr_t pokemon, uintptr_t parameters, const Entry& gift) {
    auto low = Field<uint64_t>(parameters, 0x70);
    auto high = Field<uint64_t>(parameters, 0x78);
    const auto* slots = gift.card + 0x268;
    uint64_t moves;
    km::MemoryCopy(&moves, slots, sizeof(moves));
    if (!(low | high | moves)) return;
    PokemonRecord data(pokemon);
    if (!data.record) return;
    if (moves) km::MemoryCopy(reinterpret_cast<void*>(data.Relearn()), slots, sizeof(moves));
    if (low | high) {
        // Block A has two sets of 64 flags separated by the memory counts.
        const auto block = data.Block(0);
        for (unsigned i = 0; i < 8; ++i) {
            Field<uint8_t>(block, 0x2C + i) |= uint8_t(low >> (8 * i));
            Field<uint8_t>(block, 0x38 + i) |= uint8_t(high >> (8 * i));
        }
    }
}

// A nontrivial return object keeps the game's indirect result ABI. The
// caller owns the reference created by the native smart pointer constructor.
struct GiftPokemon {
    uintptr_t value;
    explicit GiftPokemon(uintptr_t raw) { Native<void>(0x826D90, this, raw); }
    ~GiftPokemon() {}
};
GiftPokemon CreateGiftPokemon(uintptr_t allocator, uintptr_t parameters) {
    auto pokemon = Native<uintptr_t>(0x2A56020, allocator, parameters);
    const auto* gift = __atomic_load_n(&grantingGift, __ATOMIC_ACQUIRE);
    if (pokemon && gift && gift->card[17] == 1) ApplyGiftDetails(pokemon, parameters, *gift);
    return GiftPokemon(pokemon);
}

// Change Moves merges the native lists, removes duplicates and uses the
// result to check whether a forgotten move can be learned again.
struct MoveList {
    uint16_t moves[65];
    uint32_t count;
};
static_assert(sizeof(MoveList) == 0x88);
extern "C" __attribute__((used, noinline)) uintptr_t AddRelearnMoves(uintptr_t pokemon, MoveList* list) {
    const auto method = Field<uintptr_t>(Field<uintptr_t>(pokemon), 0x418);
    *list = reinterpret_cast<MoveList (*)(uintptr_t)>(method)(pokemon);
    if (method == base + 0x93D278 || method == base + 0x2D75388) {
        PokemonRecord data(pokemon);
        if (data.record) {
            const auto slots = data.Relearn();
            for (unsigned i = 0; i < 4 && list->count < 65; ++i) {
                const auto move = Field<uint16_t>(slots, 2 * i);
                if (!move || move > 920) continue; // Last Z-A move is Nihil Light.
                unsigned j = 0;
                while (j < list->count && list->moves[j] != move) ++j;
                if (j == list->count) list->moves[list->count++] = move;
            }
        }
    }
    return base + 0xB58CEC;
}

// Replace only the virtual call in Change Moves. x0 is the selected Pokemon
// and the caller's indirect result lives at sp + 0xB8.
__attribute__((naked)) void BuildRelearnMoves() {
    asm volatile("add x1, sp, #0xb8\n"
                 "bl AddRelearnMoves\n"
                 "br x0\n");
}

struct Jump { uint32_t load, branch; uintptr_t target; };
void Install() {
    const uintptr_t offsets[] = {0x2C6A5EC, 0x2C69F80, 0x2C660D8, 0x2C704D8, 0x2C6D32C, 0x2C66324, 0x2C6FC8C, 0x2C751A0, 0x2A55BEC, 0xB58CDC};
    const uintptr_t targets[] = {uintptr_t(Start), uintptr_t(LocalListActive), uintptr_t(List), uintptr_t(AfterKeyboard), uintptr_t(ConfirmLocal), uintptr_t(Grant), uintptr_t(Select), uintptr_t(DrawNotice), uintptr_t(CreateGiftPokemon), uintptr_t(BuildRelearnMoves)};
    constexpr size_t count = sizeof(offsets) / sizeof(*offsets);
    Jump old[count], jumps[count];
    km::ExecutablePatch patches[count];
    for (size_t i = 0; i < count; ++i) {
        const auto address = base + offsets[i];
        km::MemoryCopy(&old[i], reinterpret_cast<const void*>(address), sizeof(Jump));
        jumps[i] = {0x58000050, 0xD61F0200, targets[i]};
        patches[i] = {address, &old[i], &jumps[i], sizeof(Jump)};
    }
    km::PatchExecutableTransaction(patches, count);
}
}

extern "C" void km_runtime_initialize() {
    if (initialization_anchor != &km_runtime_initialize || !ValidCatalog()) return;
    km::ModuleRange modules[16]{};
    size_t count = 0;
    if (!km::FindMappedModules(modules, 16, &count)) return;
    for (size_t i = 0; i < count; ++i) {
        const auto& m = modules[i];
        if (m.ro_base - m.base != 0x3164000 || m.data_base - m.base != 0x3BC2000) continue;
        base = m.base;
        if (Digest(reinterpret_cast<const uint8_t*>(base + 0x92DDE0), 0xEC) != 0xBF1921D0772CF18CULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x9D0114), 0x13C) != 0x21B073D395723D99ULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0xB58C58), 0x6F4) != 0xDAAC54323BF52EB2ULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x2C65000), 0x10000) != 0xAC153C5E02D37801ULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x2C751A0), 0x54) != 0xD24751D7AC466EA8ULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x2DB7000), 0x10000) != 0x63C42297ADC3F38FULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x2A5597C), 0x780) != 0xA6F88BA993E5E8FDULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0xE47A14), 0x9A0) != 0xD2516E502060FE79ULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x3303AB0), 0x80) != 0x2410C17002EBB6E3ULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x826D90), 0x70) != 0xE3684776C215A209ULL ||
            Digest(reinterpret_cast<const uint8_t*>(base + 0x2A54A00), 0x800) != 0x9678A3BC52D9D6C9ULL) return;
        Install();
        return;
    }
}
