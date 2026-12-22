// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.Missions;

internal static class ZaMainMission35
{
    // Ev_m08_5300 uses the live field actors. Battle encounters have their own choices.
    private static readonly (string Slot, string Encounter)[] Slots =
    [
        ("aegislash", "m08_labopokemon"),
        ("honedge1", "m08_labominions_01"),
        ("honedge2", "m08_labominions_02")
    ];

    internal static ZaMissionPokemonData Read(OpenedProject project, ZaWorkflowFileSource files)
    {
        var data = new ZaMissionPokemonData();
        var field = new ZaMissionFieldActors(project, files, data);
        foreach (var (slot, _) in Slots)
        {
            var actor = field.Resolve(slot, Original(slot), slot == "aegislash" ? "npc_pokemon_681_tate_m08" : null);
            var current = ReadPokemon(actor.Row);
            data.Slots.Add(new(slot, current, Original(slot), null, actor.Sources, pokemon =>
            {
                if (slot == "aegislash" && current.Species != pokemon.Species)
                    ZaMissionDialogue.UpdateMain35(project, files, data, current.Species, pokemon.Species);
                actor.Update(pokemon);
            }));
        }

        var source = files.Read(project, ZaDataPaths.EncountDataArray);
        var encounters = ZaEncounterDataDocument.Parse(source.Bytes, 100_000, 1_000_000);
        var original = ZaEncounterDataDocument.Parse(files.ReadBase(project, ZaDataPaths.EncountDataArray).Bytes, 100_000, 1_000_000);
        var encounterRef = ZaWorkflowFileSource.CreateReference(source);
        foreach (var (slot, encounter) in Slots)
        {
            if (ReadPokemon(original.Entries.Single(row => row.Id == encounter)) != Original(slot))
                throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-PLACEMENT-MISMATCH", "Unsupported Main Mission 35 Pokemon.");

            var battle = encounters.Entries.Single(row => row.Id == encounter);
            var current = ReadPokemon(battle);
            data.Slots.Add(new("battle-" + slot, current, Original(slot), null, [encounterRef], pokemon =>
            {
                if (current.Alpha != pokemon.Alpha && battle.TalentScale is 128 or 255)
                    battle.TalentScale = pokemon.Alpha == true ? 255 : 128;
                ZaMissionFieldActors.SetPokemon(battle, pokemon);
                data.Writes[ZaDataPaths.EncountDataArray] = encounters.Write;
            }));
        }
        return data;
    }

    private static ZaMissionPokemon Original(string slot) => slot == "aegislash" ? new(681, 0, true) : new(679, 0, false);

    private static ZaMissionPokemon ReadPokemon(ZaPokemonDataEntry row) =>
        new(row.DevNo, row.FormNo, row.OyabunProbability == 100);
}
