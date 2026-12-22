// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using KM.Core.Diagnostics;
using KM.Core.Files;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.Missions;

// A placement may share a Pokemon row with other actors or maps. Keep a private
// copy only while the placement differs, and never edit the shared row in place.
internal sealed class ZaMissionFieldActors
{
    private const string Placements = "world/ik_data/field/npc_spawner/placement_npc_spawner_data/placement_npc_spawner_data/placement_npc_spawner_data_array.bin";
    private const string PlacementHash = "8C657ECCFA83C26E9118EC1E7D5C0549A25CAA409E7C2092E27A47EE32695D18";
    private sealed record Reference(string Shared, string Local, int Offset);
    private static readonly Dictionary<string, Reference> References = new(StringComparer.Ordinal)
    {
        ["honedge1"] = new("npc_pokemon_679", "km_m08_guard_01", 0x172BAC),
        ["honedge2"] = new("npc_pokemon_679", "km_m08_guard_02", 0x172A40),
        ["kangaskhan"] = new("npc_pokemon_115_mega", "km_m09_pokemon_115_1", 0x172738),
        ["pidgeot"] = new("npc_pokemon_018_mega", "km_m09_pokemon_018_1", 0x1721F0),
        ["garchomp"] = new("npc_pokemon_445_mega", "km_m09_pokemon_445_1", 0x172494),
        ["lopunny"] = new("npc_pokemon_428_mega", "km_m09_pokemon_428_1", 0x171A08),
        ["beedrill1"] = new("npc_pokemon_015_mega", "km_m09_pokemon_015_1", 0x171760),
        ["beedrill2"] = new("npc_pokemon_015_mega", "km_m09_pokemon_015_2", 0x1714B8),
        ["salamence"] = new("npc_pokemon_373_mega", "km_m09_pokemon_373_1", 0x171CA8),
        ["aggron"] = new("npc_pokemon_306_mega", "km_m09_pokemon_306_1", 0x171F4C),
        ["houndoom1"] = new("npc_pokemon_229_mega", "km_m09_pokemon_229_1", 0x171210),
        ["houndoom2"] = new("npc_pokemon_229_mega", "km_m09_pokemon_229_2", 0x170F58),
        ["houndoom3"] = new("npc_pokemon_229_mega", "km_m09_pokemon_229_3", 0x170CA0),
        ["abomasnow1"] = new("npc_pokemon_460_mega", "km_m09_pokemon_460_1", 0x1709E8),
        ["abomasnow2"] = new("npc_pokemon_460_mega", "km_m09_pokemon_460_2", 0x170730),
    };

    private readonly ZaMissionPokemonData data;
    private readonly ZaPokemonDataDocument original;
    private readonly ZaPokemonDataDocument field;
    private readonly List<ZaPokemonDataEntry?> rows;
    private readonly byte[] placements = [];
    private readonly ProjectFileReference fieldSource;
    private readonly ProjectFileReference? placementSource;

    internal ZaMissionFieldActors(OpenedProject project, ZaWorkflowFileSource files, ZaMissionPokemonData data, bool usePlacements = true)
    {
        this.data = data;
        var source = files.Read(project, ZaDataPaths.PokemonDataArray);
        fieldSource = ZaWorkflowFileSource.CreateReference(source);
        original = ZaPokemonDataDocument.Parse(files.ReadBase(project, ZaDataPaths.PokemonDataArray).Bytes, 100_000, 1_000_000);
        field = ZaPokemonDataDocument.Parse(source.Bytes, 100_000, 1_000_000);
        rows = field.Groups[0].Rows.ToList();

        if (!usePlacements)
            return;

        var placement = files.Read(project, Placements);
        placementSource = ZaWorkflowFileSource.CreateReference(placement);
        var baseline = files.ReadBase(project, Placements).Bytes;
        placements = placement.Bytes.ToArray();
        if (placements.Length != baseline.Length || Convert.ToHexString(SHA256.HashData(baseline)) != PlacementHash)
            throw Unsupported();

        // Normalize only the known fixed-width references for the layout check.
        // Retain both missions' effective references when writing the output.
        foreach (var (shared, local, offset) in References.Values)
        {
            var span = placements.AsSpan(offset, shared.Length);
            if (shared.Length != local.Length || !baseline.AsSpan(offset, shared.Length).SequenceEqual(Encoding.ASCII.GetBytes(shared)))
                throw Unsupported();
            if (span.SequenceEqual(Encoding.ASCII.GetBytes(local)))
                Encoding.ASCII.GetBytes(shared, span);
        }
        if (!placements.AsSpan().SequenceEqual(baseline))
            throw Unsupported();
        placement.Bytes.CopyTo(placements, 0);
    }

    internal sealed record Actor(ZaPokemonDataEntry Row, IReadOnlyList<ProjectFileReference> Sources,
        Action<ZaMissionPokemon> Update);

    internal Actor Resolve(string slot, ZaMissionPokemon expected, string? uniqueId = null)
    {
        var reference = uniqueId is null ? References[slot] : null;
        var id = uniqueId ?? reference!.Shared;
        var baseline = original.Entries.Single(row => row.Id == id);
        if (baseline.DevNo != expected.Species || baseline.FormNo != expected.Form
            || (expected.Alpha is bool alpha && (baseline.OyabunProbability == 100) != alpha))
            throw Unsupported();

        var shared = field.Entries.Single(row => row.Id == id);
        var own = reference is null ? null : field.Entries.SingleOrDefault(row => row.Id == reference.Local);
        if (!rows.Contains(shared) || (own is not null && !rows.Contains(own)))
            throw Unsupported();
        if (reference is not null && !placements.AsSpan(reference.Offset, id.Length)
            .SequenceEqual(Encoding.ASCII.GetBytes(own?.Id ?? id)))
            throw Unsupported();

        return new(own ?? shared, reference is null ? [fieldSource] : [fieldSource, placementSource!], pokemon =>
        {
            if (reference is null)
                SetPokemon(shared, pokemon);
            else
            {
                var reuse = pokemon.Species == shared.DevNo && pokemon.Form == shared.FormNo
                    && (pokemon.Alpha is null || pokemon.Alpha == (shared.OyabunProbability == 100));
                if (reuse)
                {
                    if (own is null)
                        return;
                    rows.Remove(own);
                }
                else
                {
                    var target = own ?? shared.CopyWithId(reference.Local);
                    if (own is null)
                        rows.Add(target);
                    SetPokemon(target, pokemon);
                }
                if (reuse || own is null)
                {
                    Encoding.ASCII.GetBytes(reuse ? id : reference.Local, placements.AsSpan(reference.Offset));
                    data.Writes[Placements] = () => placements;
                }
            }
            data.Writes[ZaDataPaths.PokemonDataArray] = () =>
                new ZaPokemonDataDocument([new ZaPokemonDataGroup(rows), .. field.Groups.Skip(1)]).Write();
        });
    }

    internal static void SetPokemon(ZaPokemonDataEntry row, ZaMissionPokemon pokemon)
    {
        row.DevNo = pokemon.Species;
        row.FormNo = pokemon.Form;
        if (pokemon.Alpha is bool alpha)
            row.OyabunProbability = alpha ? 100 : 0;
    }

    private static Exception Unsupported() => DiagnosticFailure.Invalid(
        "KM-ZA-MISSION-POKEMON-PLACEMENT-MISMATCH", "The mission actor or placement does not match the supported layout.");
}
