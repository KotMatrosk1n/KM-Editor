// SPDX-License-Identifier: GPL-3.0-only
using KM.Formats.SwSh;

namespace KM.SwSh.CustomGifts;

internal sealed class SwShCustomGiftMoves(Func<int, int, SwShPersonalRecord?> personal, Func<byte[]> learnsets)
{
    private SwShPokemonLearnsetTable? table;

    private SwShCustomGiftCatalog? resolvedCatalog;
    private int[][]? resolvedMoves;

    internal int[][] Resolve(SwShCustomGiftCatalog catalog)
    {
        if (ReferenceEquals(resolvedCatalog, catalog) && resolvedMoves is not null) return resolvedMoves;
        resolvedMoves = catalog.Mode switch
        {
            "mystery" => catalog.CodeGifts.Select(gift => Resolve(gift.Pokemon)).ToArray(),
            "royal" => catalog.RoyalPools.SelectMany(pool => pool.Pokemon).Select(Resolve).ToArray(),
            _ => [],
        };
        resolvedCatalog = catalog;
        return resolvedMoves;
    }

    private int[] Resolve(SwShCustomGiftPokemon pokemon)
    {
        if (pokemon.SpecialMoveId != 0) return [pokemon.SpecialMoveId];
        table ??= SwShPokemonLearnsetTable.Parse(learnsets());
        var row = personal(pokemon.SpeciesId, pokemon.Form)?.PersonalId;
        var level = pokemon.IsEgg ? 1 : pokemon.Level;
        if (row is int index && (uint)index < (uint)table.Records.Count)
        {
            // Level zero entries are evolution moves. Keep the last four moves
            // learned, skipping a repeat while the Pokemon still knows it.
            var moves = new List<int>(4);
            foreach (var move in table.Records[index].Moves)
            {
                if (move.Level < 1 || move.Level > level || move.MoveId == 0 || moves.Contains(move.MoveId)) continue;
                if (moves.Count == 4) moves.RemoveAt(0);
                moves.Add(move.MoveId);
            }
            if (moves.Count > 0) return moves.ToArray();
        }
        throw new InvalidDataException($"Pokemon {pokemon.SpeciesId} form {pokemon.Form} has no level-up moves at level {level}. Choose a special move or check its learnset.");
    }
}
