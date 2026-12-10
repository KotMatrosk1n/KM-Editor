// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using Google.FlatBuffers;
using KM.Formats.Models;

namespace KM.Formats.SV.StarBarrage;

public readonly record struct SvStarBarragePokemon(ushort SpeciesId, uint FormId);

public sealed record SvStarBarrageRow(string Id, int Squad, bool Rematch, SvStarBarragePokemon Pokemon, int SlotCount);

public sealed class SvStarBarrageDocument
{
    public const int MaximumTableBytes = 1024 * 1024;
    public const int MaximumRows = 4096;
    private const uint EmptySlot = uint.MaxValue;
    private const int Original = 0;
    private const int Rematch = 2;
    private readonly byte[] unitBytes;
    private readonly Dictionary<uint, SvStarBarragePokemon> pokemonById = [];
    private sealed record Unit(uint Squad, uint Difficulty, uint[] PokemonIds);
    private readonly record struct Slot(int UnitIndex, int Index, int Offset);
    private readonly List<Unit> unitRows = [];
    private readonly Dictionary<string, List<Slot>> assignments = new(StringComparer.Ordinal);

    public SvStarBarrageDocument(byte[] pokemonBytes, byte[] unitBytes)
    {
        if (pokemonBytes.Length > MaximumTableBytes || unitBytes.Length > MaximumTableBytes)
            throw new InvalidDataException("Star Barrage tables exceed the supported size.");

        this.unitBytes = unitBytes;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(SHA256.HashData(pokemonBytes));
        hash.AppendData(SHA256.HashData(unitBytes));
        Revision = Convert.ToHexString(hash.GetHashAndReset());

        var pokemon = new ModelBuffer(pokemonBytes);
        foreach (var table in ReadTables(pokemon, 3))
        {
            var id = pokemon.Value(table, 0);
            var species = pokemon.Field(table, 1);
            var identity = new SvStarBarragePokemon(species == 0 ? (ushort)0 : pokemon.U16(species), pokemon.Value(table, 2));
            if (id == EmptySlot || !pokemonById.TryAdd(id, identity))
                throw new InvalidDataException("Star Barrage Pokémon IDs are invalid or duplicated.");
        }

        var units = new ModelBuffer(unitBytes);
        var occupied = new HashSet<int>();
        var rosters = new Dictionary<(int Squad, bool Rematch, SvStarBarragePokemon Pokemon), List<Slot>>();
        foreach (var table in ReadTables(units, 12))
        {
            var squad = checked((int)units.Value(table, 0));
            var difficulty = units.Value(table, 1);
            var pokemonIds = new uint[10];
            var unitIndex = unitRows.Count;
            unitRows.Add(new((uint)squad, difficulty, pokemonIds));
            for (var field = 0; field < 12; field++)
            {
                var offset = units.Field(table, field);
                if (offset != 0 && (!occupied.Add(offset) || (offset & 3) != 0))
                    throw new InvalidDataException("Star Barrage unit slots share storage or are misaligned.");
                if (field < 2) continue;
                var id = offset == 0 ? 0 : units.U32(offset);
                pokemonIds[field - 2] = id;
                if (id == EmptySlot) continue;
                if (!pokemonById.TryGetValue(id, out var identity))
                    throw new InvalidDataException("A Star Barrage unit references a missing Pokémon.");
                if (squad is < 0 or > 4 || difficulty is not Original and not Rematch) continue;
                var key = (squad, difficulty == Rematch, identity);
                if (!rosters.TryGetValue(key, out var slots)) rosters[key] = slots = [];
                slots.Add(new(unitIndex, field - 2, offset));
            }
        }

        var rows = new List<SvStarBarrageRow>();
        foreach (var (key, slots) in rosters)
        {
            var id = FormattableString.Invariant($"{key.Squad}:{(key.Rematch ? 1 : 0)}:{key.Pokemon.SpeciesId}:{key.Pokemon.FormId}");
            assignments.Add(id, slots);
            rows.Add(new(id, key.Squad, key.Rematch, key.Pokemon, slots.Count));
        }
        if (rows.Select(row => (row.Squad, row.Rematch)).Distinct().Count() != 10)
            throw new InvalidDataException("The original and rematch Star Barrage rosters are incomplete.");
        Rows = rows;
    }

    public string Revision { get; }
    public IReadOnlyList<SvStarBarrageRow> Rows { get; }

    public (byte[]? Pokemon, byte[] Units) Write(IReadOnlyDictionary<string, SvStarBarragePokemon> changes)
    {
        var result = unitBytes.ToArray();
        var definitions = pokemonById.ToDictionary();
        var byPokemon = new Dictionary<SvStarBarragePokemon, uint>();
        foreach (var (id, pokemon) in definitions) byPokemon.TryAdd(pokemon, id);
        var nextId = definitions.Keys.Max();
        var updates = new Dictionary<Slot, uint>();
        foreach (var (row, pokemon) in changes.OrderBy(change => change.Key, StringComparer.Ordinal))
        {
            if (!assignments.TryGetValue(row, out var slots))
                throw new InvalidDataException("A Star Barrage slot cannot be patched in the current table layout.");
            if (!byPokemon.TryGetValue(pokemon, out var id))
            {
                id = checked(++nextId);
                if (id == EmptySlot || definitions.Count == MaximumRows)
                    throw new InvalidDataException("The Star Barrage Pokémon table is full.");
                byPokemon.Add(pokemon, id);
                definitions.Add(id, pokemon);
            }
            foreach (var slot in slots) updates.Add(slot, id);
        }
        if (updates.Keys.Any(slot => slot.Offset == 0))
        {
            // FlatBuffers omits zero-valued references. Changing an implicit ID 0 needs a new table.
            var units = unitRows.Select(unit => unit with { PokemonIds = unit.PokemonIds.ToArray() }).ToArray();
            foreach (var (slot, id) in updates) units[slot.UnitIndex].PokemonIds[slot.Index] = id;
            result = BuildTable(units, (builder, unit) =>
            {
                builder.StartTable(12);
                builder.AddUint(0, unit.Squad, 0);
                builder.AddUint(1, unit.Difficulty, 0);
                for (var index = 0; index < unit.PokemonIds.Length; index++)
                    builder.AddUint(index + 2, unit.PokemonIds[index], 0);
            });
        }
        else
        {
            foreach (var (slot, id) in updates)
                BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(slot.Offset, sizeof(uint)), id);
        }
        return (definitions.Count == pokemonById.Count ? null : BuildPokemonTable(definitions), result);
    }

    private static IEnumerable<int> ReadTables(ModelBuffer buffer, int fields)
    {
        EnsureSchema(buffer, buffer.Root, 1);
        foreach (var wrapper in buffer.Tables(buffer.Root, 0, MaximumRows))
        {
            EnsureSchema(buffer, wrapper, 1);
            var table = buffer.Table(wrapper, 0);
            if (table == 0) throw new InvalidDataException("A Star Barrage table entry is missing.");
            EnsureSchema(buffer, table, fields);
            yield return table;
        }
    }

    private static void EnsureSchema(ModelBuffer buffer, int table, int maximumFields)
    {
        var vtable = checked(table - buffer.I32(table));
        if (buffer.U16(vtable) > 4 + 2 * maximumFields)
            throw new InvalidDataException("The Star Barrage table has unsupported fields.");
    }

    private static byte[] BuildPokemonTable(Dictionary<uint, SvStarBarragePokemon> definitions) =>
        BuildTable(definitions, (builder, definition) =>
        {
            builder.StartTable(3);
            builder.AddUint(0, definition.Key, 0);
            builder.AddUshort(1, definition.Value.SpeciesId, 0);
            builder.AddUint(2, definition.Value.FormId, 0);
        });

    private static byte[] BuildTable<T>(IEnumerable<T> rows, Action<FlatBufferBuilder, T> writeFields)
    {
        var builder = new FlatBufferBuilder(4096);
        var wrappers = new List<int>();
        foreach (var row in rows)
        {
            writeFields(builder, row);
            var entry = builder.EndTable();
            builder.StartTable(1);
            builder.AddOffset(0, entry, 0);
            wrappers.Add(builder.EndTable());
        }
        builder.StartVector(4, wrappers.Count, 4);
        for (var index = wrappers.Count - 1; index >= 0; index--) builder.AddOffset(wrappers[index]);
        var vector = builder.EndVector();
        builder.StartTable(1);
        builder.AddOffset(0, vector.Value, 0);
        builder.Finish(builder.EndTable());
        return builder.SizedByteArray();
    }
}

