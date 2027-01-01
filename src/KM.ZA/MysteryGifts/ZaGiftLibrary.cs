// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KM.Core.Diagnostics;
using static System.Buffers.Binary.BinaryPrimitives;

namespace KM.ZA.MysteryGifts;

public sealed record ZaGiftVariant(Guid Key, byte[] Card, byte[]? Original = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RandomForm = false);
public sealed record ZaLocalGift(string Key, int Claim, string Name, bool Enabled, bool Listed, string Code,
    int Selected, ZaGiftVariant[] Variants,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AfterMission = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int UnlockEvent = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StartAfterMission = null);
public sealed record ZaGiftLibrary(int Version, int[] Access, Dictionary<string, int> Reservations, ZaLocalGift[] Gifts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? ReleaseIds = null)
{
    internal string?[] MissionStarts() => ZaGiftCards.Events.Select(id => Gifts.Single(g => g.Claim == id).StartAfterMission).ToArray();
}

public sealed record ZaGiftChoices(Dictionary<int, string> Items, Dictionary<int, string> Moves,
    Dictionary<int, string> Species, Dictionary<int, int[]> Forms, Dictionary<uint, string> Fashion, Dictionary<int, string> Titles, IReadOnlyList<string> Natures,
    Dictionary<string, string> Missions, Dictionary<int, string> Ribbons, Dictionary<int, string> Locations);
public sealed record ZaMysteryGiftWorkflow(string Revision, bool CanEdit, ZaGiftLibrary Library, ZaGiftChoices Choices,
    string? ReceiverIssue, string?[] EventIssues, IReadOnlyList<ValidationDiagnostic> Diagnostics, bool ReceiverUpdateAvailable = false);

internal static class ZaGiftCards
{
    internal const int Size = 712;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };
    internal static readonly int[] Events = [2004, 2002, 2003];
    private static readonly int[] KnownImports = [101, 102, 103, 104, 105, 603, 1601, 1602, 1603, 1604, 1605, 1607, 1612, 1613, 1615, 1616];
    internal static string Flag(int id) => "flag_Fushigina_Okurimono_" + (id switch
    {
        2004 => "dim_MgabuZ", 2002 => "sub_0119", 2003 => "sub_0120", _ => throw Invalid(),
    });

    internal static ZaGiftLibrary Empty() => new(1, [0, 0, 0], [], Events.Select(id =>
        new ZaLocalGift($"event-{id}", id, id switch { 2004 => "Mega Garchomp Z", 2002 => "Diancie", _ => "Mewtwo" },
            false, true, "", 0, [new(new Guid(id, 0, 0, new byte[8]), Event(id))])).ToArray());

    private static byte[] Event(int id)
    {
        var bytes = new byte[Size];
        bool distortion = id == 2004;
        WriteInt32LittleEndian(bytes.AsSpan(8), id);
        bytes[14] = distortion ? (byte)53 : (byte)1;
        bytes[16] = 1;
        bytes[17] = distortion ? (byte)6 : (byte)3;
        bytes[21] = distortion ? (byte)64 : (byte)63;
        Encoding.ASCII.GetBytes(Flag(id), bytes.AsSpan(distortion ? 0x18 : 0x28));
        bytes[distortion ? 0x58 : 0x68] = 1;
        if (!distortion)
        {
            Encoding.ASCII.GetBytes(id == 2002 ? "sub_0119" : "sub_0120", bytes.AsSpan(0x18));
            WriteInt32LittleEndian(bytes.AsSpan(0x6C), 65536 + (id == 2002 ? 764 : 662));
            if (id == 2003) WriteInt32LittleEndian(bytes.AsSpan(0x70), 65536 + 663);
        }
        Sign(bytes);
        return bytes;
    }

    private static ushort Checksum(ReadOnlySpan<byte> card)
    {
        ushort sum = 0xffff;
        for (int i = 0; i < card.Length; ++i)
        {
            if (i is not (0x2C0 or 0x2C1)) sum ^= (ushort)(card[i] << 8);
            for (int bit = 0; bit < 8; ++bit)
                sum = (ushort)((sum << 1) ^ ((sum & 0x8000) != 0 ? 0x1021 : 0));
        }
        return sum;
    }

    private static void Sign(byte[] card) => WriteUInt16LittleEndian(card.AsSpan(0x2C0), Checksum(card));
    // A named OT needs a language even when the nickname is empty. The game also
    // uses it for the species name. Keep intentional cross-language overrides.
    private static bool RepairLanguages(byte[] card)
    {
        if (card[17] != 1) return false;
        bool changed = false;
        ReadOnlySpan<byte> languages = [1, 2, 3, 4, 5, 7, 8, 9, 10, 11];
        for (int i = 0; i < languages.Length; ++i)
        {
            int at = 0x140 + i * 28;
            if (ReadUInt16LittleEndian(card.AsSpan(at)) == 0 || card[at + 26] != 0) continue;
            card[at + 26] = languages[i];
            changed = true;
        }
        return changed;
    }

    internal static ZaGiftLibrary RepairNames(ZaGiftLibrary library)
    {
        ZaGiftVariant Repair(ZaGiftVariant variant)
        {
            var card = variant.Card.ToArray();
            if (!RepairLanguages(card)) return variant;
            Sign(card);
            return variant with { Card = card };
        }
        return library with
        {
            Gifts = library.Gifts.Select(g => KnownImports.Contains(g.Claim) ? g :
                g with { Variants = g.Variants.Select(Repair).ToArray() }).ToArray(),
        };
    }

    // Official cards list ribbons that Z-A never grants. Only the delivery copy
    // is filtered. The library and the original .wa9 must remain lossless.
    private const int RibbonOffset = 0x27A;
    private const int RibbonCount = 32;
    internal static bool HasOfficialRibbons(ReadOnlySpan<byte> card) =>
        card[17] == 1 && KnownImports.Contains(ReadInt32LittleEndian(card[8..])) &&
        card.Slice(RibbonOffset, RibbonCount).ContainsAnyExcept(byte.MaxValue);

    internal static byte[] Resolve(ZaLocalGift gift, bool repairNames, bool omitOfficialRibbons)
    {
        var bytes = gift.Variants[gift.Selected].Card.ToArray();
        if (repairNames) RepairLanguages(bytes);
        WriteInt32LittleEndian(bytes.AsSpan(8), gift.Claim);
        if (omitOfficialRibbons && HasOfficialRibbons(bytes))
            bytes.AsSpan(RibbonOffset, RibbonCount).Fill(byte.MaxValue);
        bytes[16] = 1;
        bytes[18] = bytes[19] = bytes[20] = 0;
        Sign(bytes);
        return bytes;
    }

    internal static ZaGiftLibrary Parse(string json)
    {
        if (json.Length > 1_000_000) throw Invalid();
        var library = JsonSerializer.Deserialize<ZaGiftLibrary>(json, Json) ?? throw Invalid();
        Validate(library);
        return library;
    }

    internal static string ChangedKind(ZaGiftLibrary before, ZaGiftLibrary after)
    {
        bool Changed(bool preset) =>
            !before.Gifts.Where(g => Events.Contains(g.Claim) == preset).Select(g => JsonSerializer.Serialize(g, Json))
                .SequenceEqual(after.Gifts.Where(g => Events.Contains(g.Claim) == preset).Select(g => JsonSerializer.Serialize(g, Json)));
        return Changed(true) ? Changed(false) ? "mixed" : "builtInEvent" : "customGift";
    }

    internal static void Validate(ZaGiftLibrary library, ZaGiftLibrary? before = null, ZaGiftChoices? choices = null)
    {
        if (library is not { Version: 1, Access.Length: 3, Gifts.Length: >= 3 and <= 128, Reservations.Count: <= 500 }
            || library.Access.Any(x => x is < 0 or > 2)
            || library.Reservations.Any(x => !Guid.TryParseExact(x.Key, "D", out _) || x.Value is < 1000 or > 1499)
            || library.Reservations.Values.Distinct().Count() != library.Reservations.Count)
            throw Invalid();

        // Only the applied project owns permanent reservations. Keep even requested
        // releases reserved in the draft until the output has been written.
        if (before?.Reservations.Any(x => library.Reservations.GetValueOrDefault(x.Key) != x.Value) == true)
            throw new InvalidDataException("Keep existing Mystery Gift IDs. Release retired IDs in Advanced ID Management.");
        if (library.ReleaseIds is { } release)
        {
            if (release.Length is 0 or > 500 || release.Distinct().Count() != release.Length
                || release.Any(id => !library.Reservations.ContainsValue(id)
                    || library.Gifts.Any(g => g?.Claim == id)
                    || before != null && (!before.Reservations.ContainsValue(id) || before.Gifts.Any(g => g.Claim == id))))
                throw new InvalidDataException("Only retired custom gift IDs from the applied project can be released.");
        }

        var claims = new HashSet<int>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var variants = new HashSet<Guid>();
        foreach (var gift in library.Gifts)
        {
            if (gift is not { Name.Length: > 0 and <= 80, Code: not null, Key: not null, Variants.Length: > 0 and <= 64 }
                || string.IsNullOrWhiteSpace(gift.Name) || gift.Name.Any(char.IsControl)
                || (uint)gift.Selected >= gift.Variants.Length || !claims.Add(gift.Claim)) throw Invalid();
            if (!gift.Listed && gift.Code.Length == 0 ||
                gift.Code.Length > 0 && (gift.Code.Length is < 5 or > 16 ||
                gift.Code.Any(c => !"ABCDEFGHJKLMNPQRSTUVWXYZ0123456789".Contains(c)) || !codes.Add(gift.Code)))
                throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-CODE-INVALID",
                    "Choose a unique code of 5 to 16 uppercase letters or digits, excluding I and O.",
                    Events.Contains(gift.Claim) ? "builtInEvent" : "customGift");

            var preset = Events.Contains(gift.Claim);
            if (gift.AfterMission is { } mission && !ZaGiftProgress.Missions.ContainsKey(mission)
                || gift.StartAfterMission is { } start && (!ZaGiftProgress.Missions.ContainsKey(start)
                    || gift.Claim is not (2002 or 2003) || start == (gift.Claim == 2002 ? "extra:1" : "extra:2"))
                || gift.UnlockEvent != 0 && (preset || !Events.Contains(gift.UnlockEvent)))
                throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-REQUIREMENT-INVALID",
                    "Choose a supported mission and event for this gift.", preset ? "builtInEvent" : "customGift");
            var imported = KnownImports.Contains(gift.Claim);
            if (preset ? gift.Key != $"event-{gift.Claim}" || gift.Variants.Length != 1
                : imported ? gift.Key != $"import-{gift.Claim}"
                : !library.Reservations.TryGetValue(gift.Key, out var claim) || claim != gift.Claim) throw Invalid();
            foreach (var variant in gift.Variants)
            {
                if (variant is null || variant.Key == Guid.Empty || !variants.Add(variant.Key) || variants.Count > 384
                    || !Valid(variant.Card) || variant.Original is { } original && !Valid(original)) throw Invalid();
                var card = variant.Card;
                if (variant.RandomForm && (preset || card[17] != 1 || ReadUInt16LittleEndian(card.AsSpan(0x270)) != 665 ||
                    imported && (variant != gift.Variants[gift.Selected] || !HasSpewpaSet(gift))))
                    throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-REWARD-INVALID",
                        "Choose a custom Spewpa or import all 16 matching Spewpa patterns to use random form.", "customGift");
                if (preset)
                {
                    if (!card.AsSpan().SequenceEqual(Event(gift.Claim))) throw Invalid();
                    continue;
                }
                if (ReadUInt32LittleEndian(card.AsSpan(8)) != gift.Claim ||
                    imported && (variant.Original == null || !card.AsSpan().SequenceEqual(variant.Original)) ||
                    !imported && (card[16] != 1 || card[18] != 0 || card[19] != 0 || card[20] != 0))
                    throw Invalid();
                try { ValidateReward(card, choices); }
                catch (InvalidDataException ex)
                {
                    throw DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-REWARD-INVALID", ex.Message, "customGift", ex);
                }
            }
        }
        if (Events.Any(id => !claims.Contains(id))) throw Invalid();
        if (library.Gifts.Any(g => g.Claim == 2002 && g.StartAfterMission == "extra:2")
            && library.Gifts.Any(g => g.Claim == 2003 && g.StartAfterMission == "extra:1"))
            throw new InvalidDataException("The Diancie and Mewtwo missions cannot require each other.");
    }

    private static bool HasSpewpaSet(ZaLocalGift gift)
    {
        if (gift.Claim != 1615 || gift.Variants.Length != 16) return false;
        HashSet<byte> patterns = [0, 1, 2, 3, 5, 7, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18];
        var selected = gift.Variants[gift.Selected].Card;
        // Imported variants must be identical except for the form and its checksum.
        return gift.Variants.All(v => v?.Card is { Length: Size } card && patterns.Remove(card[0x272])
            && card.AsSpan(0, 0x272).SequenceEqual(selected.AsSpan(0, 0x272))
            && card.AsSpan(0x273, 0x2C0 - 0x273).SequenceEqual(selected.AsSpan(0x273, 0x2C0 - 0x273))
            && card.AsSpan(0x2C2).SequenceEqual(selected.AsSpan(0x2C2)));
    }

    private static bool Valid(byte[]? card) => card is { Length: Size } && card[17] is >= 1 and <= 6
        && ReadUInt16LittleEndian(card.AsSpan(0x2C0)) == Checksum(card);

    private static void ValidateReward(byte[] card, ZaGiftChoices? choices)
    {
        int Word(int offset) => ReadUInt16LittleEndian(card.AsSpan(offset));
        uint Number(int offset) => ReadUInt32LittleEndian(card.AsSpan(offset));
        if (card[21] is 0 or > 64 || choices != null && !choices.Titles.ContainsKey(card[21]))
            throw new InvalidDataException("Choose a gift title supported by the game.");
        switch (card[17])
        {
            case 1:
                var species = Word(0x270);
                if (species == 0 || card[0x274] is 0 or > 100 || card[0x279] > 100 || card[0x273] > 3
                    || card[0x275] != 0 || card[0x276] is > 24 and not 255 || card[0x277] > 4 || card[0x278] > 4
                    || card[0x2A0] > 3 || Word(0x2AC) > 256 || card[0x2AE] > 1 || Word(0x25C) is < 1 or > 26
                    || choices != null && (!choices.Forms.TryGetValue(species, out var forms) || !forms.Contains(card[0x272])
                        || Word(0x25E) != 0 && !choices.Items.ContainsKey(Word(0x25E)))) throw Invalid();
                int evTotal = 0;
                for (int i = 0; i < 6; i++)
                {
                    if (card[0x29A + i] is > 31 and < 0xFC || card[0x2A1 + i] > 252) throw Invalid();
                    evTotal += card[0x2A1 + i];
                }
                if (evTotal > 510) throw new InvalidDataException("Total EVs cannot exceed 510.");
                for (int i = 0; i < 10; i++)
                {
                    int offset = 0x1C * i;
                    if (Word(0x40 + offset) != 0 || Word(0x158 + offset) != 0 ||
                        card[0x15A + offset] is 6 or > 11) throw Invalid();
                }
                for (int i = 0x260; i < 0x270; i += 2)
                    if (Word(i) != 0 && choices != null && !choices.Moves.ContainsKey(Word(i))) throw Invalid();
                break;
            case 2:
                var items = new HashSet<int>();
                for (int i = 0x18; i < 0x30; i += 4)
                {
                    int id = Word(i), qty = Word(i + 2);
                    if (id == 0 && qty == 0) continue;
                    if (id == 0 || qty is < 1 or > 999 || !items.Add(id)
                        || choices != null && !choices.Items.ContainsKey(id)) throw Invalid();
                }
                if (items.Count == 0) throw Invalid();
                break;
            case 4:
                var outfit = new HashSet<uint>();
                for (int i = 0x18; i < 0x30; i += 4)
                {
                    var key = Number(i);
                    if (key == uint.MaxValue) continue;
                    if (key == 0 || !outfit.Add(key) || choices != null && !choices.Fashion.ContainsKey(key)) throw Invalid();
                }
                if (outfit.Count == 0) throw Invalid();
                break;
            case 5 when Number(0x18) is >= 1 and <= 9999999:
                break;
            default: throw Invalid();
        }
    }
    private static InvalidDataException Invalid() => DiagnosticFailure.Invalid("KM-ZA-MYSTERY-GIFT-LIBRARY-INVALID",
        "Check the Mystery Gift format, reward, variants, and claim IDs.");
}
