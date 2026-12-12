// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Globalization;
using KM.Formats.SwSh;
using KM.SwSh.Pokemon;

namespace KM.SwSh.Restoration;

internal static class SwShRestorationRecovery
{
    internal const string Path = "romfs/bin/field/param/pokecenter/recovery.bin";
    private const int RootSize = 24;
    private const int RowSize = 92;
    private const int RowTableOffset = 12;
    private const int RowPlacementOffset = 60;
    private static readonly Lazy<Dictionary<SwShPokemonIdentity, int[]>> ModelPlacements = new(LoadModelPlacements);

    private sealed record Row(int Offset, SwShPokemonIdentity Identity, int Gender, int[] Placement, bool HasAnchor)
    {
        // The scene passes 0 for male, 1 for female, and 2 for genderless.
        // The table uses 0 for any gender, 1 for male, and 2 for female.
        public bool Matches(int gender) => gender switch
        {
            0 => Gender != 2,
            1 => Gender != 1,
            _ => Gender == 0,
        };
    }

    internal static byte[]? Repair(byte[] current, byte[] native,
        IReadOnlyList<SwShEffectivePokemonEntry> installed, IReadOnlyList<SwShEffectivePokemonEntry> nativePersonal)
    {
        if (installed.Count == 0) return null;
        var existing = ReadRows(current);
        var byIdentity = existing.ToLookup(row => row.Identity);
        var installedIdentities = installed.Select(row => row.Identity).ToHashSet();
        var placements = ModelPlacements.Value;
        var missing = new List<(SwShEffectivePokemonEntry Pokemon, int Gender)>();
        foreach (var pokemon in installed.OrderBy(row => row.Identity.Species).ThenBy(row => row.Identity.Form))
        {
            var rows = byIdentity[pokemon.Identity];
            if (!rows.Any())
            {
                missing.Add((pokemon, 0));
                continue;
            }
            var needsMale = pokemon.Personal.GenderRatio < 254 && !rows.Any(row => row.Matches(0));
            var needsFemale = pokemon.Personal.GenderRatio is > 0 and < 255 && !rows.Any(row => row.Matches(1));
            var needsGenderless = pokemon.Personal.GenderRatio == 255 && !rows.Any(row => row.Matches(2));
            if (needsMale || needsFemale || needsGenderless)
                missing.Add((pokemon, needsGenderless || needsMale && needsFemale ? 0 : needsMale ? 1 : 2));
        }
        var nativeCandidates = ReadRows(native).Where(row => !row.HasAnchor
            && row.Placement.Skip(1).All(value => float.IsFinite(BitConverter.Int32BitsToSingle(value)))
            && BitConverter.Int32BitsToSingle(row.Placement[5]) > 0)
            .ToArray();
        var repaired = RecenterGeneratedRows(current, existing, installedIdentities, placements, nativeCandidates);
        if (missing.Count == 0) return repaired;

        var nativeStats = nativePersonal.Where(row => row.Personal.IsPresentInGame
            && row.Personal.Height > 0 && row.Personal.Weight > 0)
            .ToDictionary(row => row.Identity, row => row.Personal);
        var donors = nativeCandidates.Where(row => nativeStats.ContainsKey(row.Identity)).ToArray();

        var count = checked(existing.Length + missing.Count);
        if (count > 65_536) throw InvalidTable();
        var tablesStart = checked(RootSize + count * sizeof(int));
        var oldBufferStart = checked((tablesStart + missing.Count * RowSize + 7) & ~7);
        var output = new byte[checked(oldBufferStart + current.Length)];
        // Rebuild the root index, then point at the original rows in order. The
        // original FlatBuffer moves as a unit, preserving unknown row fields.
        (repaired ?? current).CopyTo(output, oldBufferStart);
        Write32(output, 0, 12);
        Write16(output, 6, 6);
        Write16(output, 8, 8);
        Write16(output, 10, 4);
        Write32(output, 12, 6);
        Write32(output, 16, 4);
        Write32(output, 20, count);
        for (var i = 0; i < existing.Length; i++)
            Write32(output, RootSize + i * 4, oldBufferStart + existing[i].Offset - RootSize - i * 4);
        for (var i = 0; i < missing.Count; i++)
        {
            var (pokemon, gender) = missing[i];
            if (!placements.TryGetValue(pokemon.Identity, out var placement))
            {
                // Projects can include additional species beyond the restoration catalog.
                var donor = donors.MinBy(row => DonorDistance(pokemon, row.Identity, nativeStats[row.Identity]))
                    ?? throw new InvalidDataException("No compatible Pokémon Center recovery placements are available.");
                placement = donor.Placement;
            }
            var slot = RootSize + (existing.Length + i) * 4;
            var rowStart = tablesStart + i * RowSize;
            Write32(output, slot, rowStart + RowTableOffset - slot);
            WriteRow(output, rowStart, pokemon.Identity, gender, placement);
        }
        return output;
    }

    private static byte[]? RecenterGeneratedRows(byte[] current, Row[] existing,
        HashSet<SwShPokemonIdentity> installed, Dictionary<SwShPokemonIdentity, int[]> placements, Row[] nativeCandidates)
    {
        var stockDonors = nativeCandidates.Where(row => !placements.ContainsKey(row.Identity)).ToArray();
        var generatedRow = new byte[RowSize];
        byte[]? updated = null;
        foreach (var row in existing)
        {
            if (row.HasAnchor || !installed.Contains(row.Identity)
                || !placements.TryGetValue(row.Identity, out var placement)
                || row.Placement.AsSpan(1).SequenceEqual(placement.AsSpan(1)))
                continue;

            // The previous repair emitted full, empty-anchor rows with a copied
            // placement. Require both signatures before touching an existing row.
            var start = row.Offset - RowTableOffset;
            if (start < 0 || start > current.Length - RowSize) continue;
            WriteRow(generatedRow, 0, row.Identity, row.Gender, row.Placement);
            if (!current.AsSpan(start, RowSize).SequenceEqual(generatedRow)
                || !stockDonors.Any(donor => donor.Placement.AsSpan().SequenceEqual(row.Placement)))
                continue;

            updated ??= current.ToArray();
            // Leave the selected animation and the row's lookup key in place.
            for (var i = 1; i < placement.Length; i++)
                Write32(updated, start + RowPlacementOffset + i * sizeof(int), placement[i]);
        }
        return updated;
    }

    private static Dictionary<SwShPokemonIdentity, int[]> LoadModelPlacements()
    {
        // Transforms fitted to the visible restoration model bounds relative to
        // the scene's default Waist anchor, with shared bounds for gender variants.
        const string resource = "KM.SwSh.Restoration.RecoveryPlacements.csv";
        using var reader = new StreamReader(typeof(SwShRestorationRecovery).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException("Missing Pokémon Center recovery placements."));
        var placements = new Dictionary<SwShPokemonIdentity, int[]>();
        var culture = CultureInfo.InvariantCulture;
        _ = reader.ReadLine(); // Column names.
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            int FloatBits(int index) => BitConverter.SingleToInt32Bits(float.Parse(fields[index], culture));
            var identity = new SwShPokemonIdentity(int.Parse(fields[0], culture), int.Parse(fields[1], culture));
            placements.Add(identity, [0, FloatBits(2), FloatBits(3), FloatBits(4),
                BitConverter.SingleToInt32Bits(-10f), FloatBits(5)]);
        }
        return placements;
    }

    internal static double DonorDistance(SwShEffectivePokemonEntry pokemon, SwShPokemonIdentity donor, SwShPersonalRecord stats)
    {
        var height = Math.Abs(Math.Log((double)Math.Max(1, pokemon.Personal.Height) / stats.Height));
        var weight = Math.Abs(Math.Log((double)Math.Max(1, pokemon.Personal.Weight) / stats.Weight));
        // Prefer similar proportions and, within that range, the same species.
        var sameSpecies = pokemon.Identity.Species == donor.Species && height < 0.25 && weight < 0.7;
        return sameSpecies ? -1 + height : height + weight * 0.35
            + (pokemon.Personal.Type1 == stats.Type1 ? 0 : 0.12);
    }

    private static void WriteRow(byte[] output, int start, SwShPokemonIdentity identity, int gender, int[] placement)
    {
        var row = start + RowTableOffset;
        var payload = start + 52;
        Write16(output, start, 12);
        Write16(output, start + 2, 20);
        for (var i = 0; i < 4; i++) Write16(output, start + 4 + i * 2, 4 + i * 4);
        Write32(output, row, 12);
        Write32(output, row + 4, identity.Form);
        Write32(output, row + 8, identity.Species);
        Write32(output, row + 12, gender);
        Write32(output, row + 16, payload - (row + 16));

        Write16(output, start + 32, 18);
        Write16(output, start + 34, 32);
        Write16(output, start + 36, 4);
        for (var i = 0; i < placement.Length; i++)
            Write16(output, start + 38 + i * 2, 8 + i * 4);
        Write32(output, payload, 20);
        // The game unconditionally reads the anchor string. An empty string
        // uses the default anchor and is stored immediately after the payload.
        Write32(output, payload + 4, 28);
        for (var i = 0; i < placement.Length; i++) Write32(output, payload + 8 + i * 4, placement[i]);
    }

    private static Row[] ReadRows(byte[] bytes)
    {
        var root = Target(bytes, 0);
        var rootTable = Table(bytes, root);
        if (rootTable.Length != 6) throw InvalidTable();
        var vector = Target(bytes, root + Field(bytes, rootTable, 0, required: true));
        var count = Read32(bytes, vector);
        if (count < 0 || count > (bytes.Length - vector - 4) / 4 || count > 65_536) throw InvalidTable();
        var rows = new Row[count];
        for (var i = 0; i < rows.Length; i++)
        {
            var position = Target(bytes, vector + 4 + i * 4);
            var table = Table(bytes, position);
            var form = Value(bytes, position, table, 0);
            var species = Value(bytes, position, table, 1);
            var gender = Value(bytes, position, table, 2);
            var payload = Target(bytes, position + Field(bytes, table, 3, required: true));
            var placement = Table(bytes, payload);
            var nameField = Field(bytes, placement, 0, required: true);
            var name = Target(bytes, payload + nameField);
            var length = Read32(bytes, name);
            if (length < 0 || length >= bytes.Length - name - 4 || bytes[name + 4 + length] != 0) throw InvalidTable();
            var values = new int[6];
            for (var field = 0; field < values.Length; field++)
                values[field] = Value(bytes, payload, placement, field + 1);
            rows[i] = new(position, new(species, form), gender, values, length != 0);
        }
        return rows;
    }

    private readonly record struct VTable(int Start, int Length, int ObjectLength);

    private static VTable Table(byte[] bytes, int position)
    {
        var start = checked(position - Read32(bytes, position));
        var length = Read16(bytes, start);
        var objectLength = Read16(bytes, start + 2);
        if (length < 4 || length % 2 != 0 || start > bytes.Length - length
            || objectLength < 4 || position > bytes.Length - objectLength) throw InvalidTable();
        return new(start, length, objectLength);
    }

    private static int Field(byte[] bytes, VTable table, int field, bool required = false)
    {
        var slot = 4 + field * 2;
        var offset = slot < table.Length ? Read16(bytes, table.Start + slot) : 0;
        if (offset == 0 && !required) return 0;
        if (offset < 4 || offset > table.ObjectLength - 4) throw InvalidTable();
        return offset;
    }

    private static int Value(byte[] bytes, int position, VTable table, int field)
    {
        var offset = Field(bytes, table, field);
        return offset == 0 ? 0 : Read32(bytes, position + offset);
    }

    private static int Target(byte[] bytes, int address)
    {
        var offset = Read32(bytes, address);
        if (offset < 4 || offset > bytes.Length - address - 4) throw InvalidTable();
        return address + offset;
    }

    private static int Read16(byte[] bytes, int address) => BinaryPrimitives.ReadUInt16LittleEndian(Slice(bytes, address, 2));
    private static int Read32(byte[] bytes, int address) => BinaryPrimitives.ReadInt32LittleEndian(Slice(bytes, address, 4));
    private static Span<byte> Slice(byte[] bytes, int address, int length) =>
        address < 0 || address > bytes.Length - length ? throw InvalidTable() : bytes.AsSpan(address, length);
    private static void Write16(byte[] bytes, int address, int value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(address), checked((ushort)value));
    private static void Write32(byte[] bytes, int address, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(address), value);
    private static InvalidDataException InvalidTable() => new("The Pokémon Center recovery table has invalid or unsupported data.");
}
