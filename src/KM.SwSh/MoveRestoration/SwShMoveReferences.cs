// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using KM.Formats.SwSh;
using KM.SwSh.CustomGifts;
using KM.SwSh.DynamaxAdventures;
using KM.SwSh.Gifts;
using KM.SwSh.Rentals;
using KM.SwSh.StaticEncounters;
using KM.SwSh.Trades;

namespace KM.SwSh.MoveRestoration;

internal static class SwShMoveReferences
{
    internal static bool IsEggPath(string path) =>
        path.StartsWith("romfs/bin/pml/tamagowaza/tamagowaza_", StringComparison.OrdinalIgnoreCase)
        && path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);

    internal static int[] EggMoves(byte[] data)
    {
        if (data.Length < 4) throw new InvalidDataException();
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2));
        if (data.Length != 4 + 2 * count) throw new InvalidDataException();
        var moves = new int[count];
        for (int i = 0; i < count; i++)
            moves[i] = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4 + 2 * i));
        return moves;
    }

    internal static IEnumerable<int> GiftMoves(SwShCustomGiftCatalog catalog) =>
        catalog.CodeGifts.Select(g => g.Pokemon.SpecialMoveId)
            .Concat(catalog.RoyalPools.SelectMany(pool => pool.Pokemon).Select(p => p.SpecialMoveId));

    private static IEnumerable<IEnumerable<int>> ReadGiftMoves(byte[] data)
    {
        var catalog = SwShCustomGiftService.DeserializeDefinitions(data);
        SwShCustomGiftService.ValidateDefinitions(catalog);
        return [GiftMoves(catalog)];
    }

    internal static Func<byte[], IEnumerable<IEnumerable<int>>>? Reader(string path) => path.ToLowerInvariant() switch
    {
        SwShCustomGiftModule.CatalogPath => ReadGiftMoves,
        SwShPokemonLearnsetTable.LearnsetDataRelativePath =>
            data => SwShPokemonLearnsetTable.Parse(data).Records.Select(r => r.Moves.Select(x => x.MoveId)),
        SwShItemTable.ItemDataRelativePath =>
            data => SwShItemTable.Parse(data, 4096).Records.Select(r => new int[] { r.MachineMoveId ?? 0 }),
        SwShGiftPokemonWorkflowService.GiftPokemonDataPath =>
            data => SwShGiftPokemonArchive.Parse(data).Gifts.Select(r => new int[] { r.SpecialMove }),
        SwShTradePokemonWorkflowService.TradePokemonDataPath or SwShTradePokemonWorkflowService.LegacyTradePokemonDataPath =>
            data => SwShTradePokemonArchive.Parse(data).Trades.Select(r => r.RelearnMoves),
        SwShRentalPokemonWorkflowService.RentalPokemonDataPath =>
            data => SwShRentalPokemonArchive.Parse(data).Rentals.Select(r => r.Moves),
        SwShStaticEncountersWorkflowService.StaticEncounterDataPath =>
            data => SwShStaticEncounterArchive.Parse(data).Encounters.Select(r => r.Moves),
        SwShDynamaxAdventuresWorkflowService.DynamaxAdventureDataPath =>
            data => SwShDynamaxAdventureArchive.Parse(data).Entries.Select(r => r.Moves),
        _ when IsEggPath(path) => data => [EggMoves(data)],
        _ when path.StartsWith(SwShTrainerTeamFile.TrainerPokeRootRelativePath + "/trainer_poke_", StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) =>
            data => SwShTrainerTeamFile.Parse(data).Records.Select(r => r.MoveIds),
        _ => null,
    };
}
