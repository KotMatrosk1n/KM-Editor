// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using KM.Core.Diagnostics;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.Missions;

internal static class ZaMainMission35
{
    private const string Placements = "world/ik_data/field/npc_spawner/placement_npc_spawner_data/placement_npc_spawner_data/placement_npc_spawner_data_array.bin";
    private const string PlacementHash = "8C657ECCFA83C26E9118EC1E7D5C0549A25CAA409E7C2092E27A47EE32695D18";
    private const string Honedge = "npc_pokemon_679";
    private const string Aegislash = "npc_pokemon_681_tate_m08";

    // Ev_m08_5300 uses the live field actors. The two Honedge share their original
    // Pokémon row with unrelated maps. Each placement has its own fixed-width reference.
    private static readonly (string Slot, string Encounter, string Actor, int Offset)[] Slots =
    [
        ("aegislash", "m08_labopokemon", Aegislash, 0),
        ("honedge1", "m08_labominions_01", "km_m08_guard_01", 0x172BAC),
        ("honedge2", "m08_labominions_02", "km_m08_guard_02", 0x172A40)
    ];

    internal static ZaMissionPokemonData Read(OpenedProject project, ZaWorkflowFileSource files)
    {
        var placementSource = files.Read(project, Placements);
        var placements = placementSource.Bytes.ToArray();
        var actorSource = files.Read(project, ZaDataPaths.PokemonDataArray);
        var field = ZaPokemonDataDocument.Parse(actorSource.Bytes, 100_000, 1_000_000);
        var encounterSource = files.Read(project, ZaDataPaths.EncountDataArray);
        var encounters = ZaEncounterDataDocument.Parse(encounterSource.Bytes, 100_000, 1_000_000);
        var originalField = ZaPokemonDataDocument.Parse(files.ReadBase(project, ZaDataPaths.PokemonDataArray).Bytes, 100_000, 1_000_000);
        var originalBattles = ZaEncounterDataDocument.Parse(files.ReadBase(project, ZaDataPaths.EncountDataArray).Bytes, 100_000, 1_000_000);
        var originalPlacements = files.ReadBase(project, Placements).Bytes;
        if (Convert.ToHexString(SHA256.HashData(originalPlacements)) != PlacementHash || placements.Length != originalPlacements.Length)
            throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-PLACEMENT-MISMATCH", "Unsupported Main Mission 35 placements.");

        var group = field.Groups.Single(g => g.Rows.Any(row => row?.Id == Honedge));
        var rows = group.Rows.ToList();
        var shared = rows.Single(row => row?.Id == Honedge)!;
        var actorRef = ZaWorkflowFileSource.CreateReference(actorSource);
        var encounterRef = ZaWorkflowFileSource.CreateReference(encounterSource);
        var placementRef = ZaWorkflowFileSource.CreateReference(placementSource);
        var data = new ZaMissionPokemonData();
        foreach (var (slot, encounter, actor, offset) in Slots)
        {
            var original = new ZaMissionPokemon(offset == 0 ? 681 : 679, 0, offset == 0);
            if (ReadPokemon(originalBattles.Entries.Single(row => row.Id == encounter)) != original
                || ReadPokemon(originalField.Entries.Single(row => row.Id == (offset == 0 ? actor : Honedge))) != original)
                throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-PLACEMENT-MISMATCH", "Unsupported Main Mission 35 Pokemon.");

            var battle = encounters.Entries.Single(row => row.Id == encounter);
            var current = ReadPokemon(battle);
            var own = field.Entries.SingleOrDefault(row => row.Id == actor);
            if (offset != 0)
            {
                var expected = own is null ? Honedge : actor;
                if (actor.Length != Honedge.Length || !placements.AsSpan(offset, Honedge.Length).SequenceEqual(Encoding.ASCII.GetBytes(expected))
                    || (own is not null && !rows.Contains(own)))
                    throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-PLACEMENT-MISMATCH", "Unsupported Honedge reference.");
                // Normalize just the two owned references for the layout check below.
                Encoding.ASCII.GetBytes(Honedge, placements.AsSpan(offset));
            }
            var fieldRow = own ?? (offset != 0 ? shared : throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-PLACEMENT-MISMATCH", "Missing mission actor."));
            var scene = ReadPokemon(fieldRow);
            data.Slots.Add(new(slot, current, original, scene,
                offset == 0 ? [encounterRef, actorRef] : [encounterRef, actorRef, placementRef], pokemon =>
                {
                    if (offset == 0 && current.Species != pokemon.Species)
                        ZaMissionDialogue.UpdateMain35(project, files, data, current.Species, pokemon.Species);
                    if (current != pokemon)
                    {
                        if (current.Alpha != pokemon.Alpha && battle.TalentScale is 128 or 255)
                            battle.TalentScale = pokemon.Alpha == true ? 255 : 128;
                        SetPokemon(battle, pokemon);
                        data.Writes[ZaDataPaths.EncountDataArray] = encounters.Write;
                    }
                    if (scene == pokemon)
                        return;

                    if (offset == 0)
                        SetPokemon(fieldRow, pokemon);
                    else
                    {
                        var reuse = pokemon == ReadPokemon(shared);
                        if (reuse)
                            rows.Remove(fieldRow);
                        else
                        {
                            var target = own ?? shared.CopyWithId(actor);
                            if (own is null)
                                rows.Add(target);
                            SetPokemon(target, pokemon);
                        }
                        if (reuse || own is null)
                        {
                            Encoding.ASCII.GetBytes(reuse ? Honedge : actor, placements.AsSpan(offset));
                            data.Writes[Placements] = () => placements;
                        }
                    }
                    data.Writes[ZaDataPaths.PokemonDataArray] = () =>
                        new ZaPokemonDataDocument(field.Groups.Select(g => g == group ? new ZaPokemonDataGroup(rows) : g).ToArray()).Write();
                }));
        }

        if (!placements.AsSpan().SequenceEqual(originalPlacements))
            throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-PLACEMENT-MISMATCH", "The Main Mission 35 placement layout has changed.");
        placementSource.Bytes.CopyTo(placements, 0);
        return data;
    }

    private static ZaMissionPokemon ReadPokemon(ZaPokemonDataEntry row) =>
        new(row.DevNo, row.FormNo, row.OyabunProbability == 100);

    private static void SetPokemon(ZaPokemonDataEntry row, ZaMissionPokemon pokemon)
    {
        row.DevNo = pokemon.Species;
        row.FormNo = pokemon.Form;
        row.OyabunProbability = pokemon.Alpha == true ? 100 : 0;
    }
}
