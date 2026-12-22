// SPDX-License-Identifier: GPL-3.0-only

using KM.ZA.Data;

namespace KM.ZA.Encounters;

internal static class ZaEncounterPlayerPartnerCatalog
{
    public const int EditSlot = -1;
    private const int BaseSourceIndex = 772;
    private const int PartnerGroup = 1;
    private const int PartnerRow = 3;
    public const string PokemonDataId = "vsmega_init_rukario";
    public const string BossSpawnerId = "btl_spn_boss_0359_01";
    public const string BossContextKey = "story";
    public const string RecordId = "player-partner:vsmega_init_rukario:772";
    public const string VanillaRestoreMarker =
        "verified-base/partner-restore";

    public static bool IsTargetTable(ZaEncounterTableRecord table)
    {
        ArgumentNullException.ThrowIfNull(table);

        return string.Equals(
                table.RawSpawnerId,
                BossSpawnerId,
                StringComparison.OrdinalIgnoreCase)
            && string.Equals(
                table.BossBattleContextKey,
                BossContextKey,
                StringComparison.Ordinal);
    }

    public static bool IsRecordId(string? recordId)
    {
        return string.Equals(recordId, RecordId, StringComparison.Ordinal);
    }

    public static bool TryResolveExactRow(
        ZaPokemonDataDocument document,
        out ZaPokemonDataEntry row,
        out string blockedReason,
        bool readBase = false)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Mission actors are appended to the preceding group. Only the flattened
        // index changes. Keep the original group, local row and unique ID mandatory.
        var rows = document.Groups.Count > PartnerGroup ? document.Groups[PartnerGroup].Rows : null;
        var candidate = rows is { Count: > PartnerRow } ? rows[PartnerRow] : null;
        var idMatches = document.Entries
            .Where(candidate => string.Equals(
                candidate.Id,
                PokemonDataId,
                StringComparison.Ordinal))
            .Take(2)
            .ToArray();
        if (candidate is not null && idMatches.Length == 1 && ReferenceEquals(candidate, idMatches[0])
            && (!readBase || candidate.SourceIndex == BaseSourceIndex))
        {
            row = candidate;
            blockedReason = string.Empty;
            return true;
        }

        row = null!;
        blockedReason = idMatches.Length switch
        {
            0 => $"PokemonData row '{PokemonDataId}' is missing.",
            > 1 => $"PokemonData row '{PokemonDataId}' is duplicated.",
            _ => $"PokemonData row '{PokemonDataId}' is outside its verified location.",
        };
        return false;
    }
}
