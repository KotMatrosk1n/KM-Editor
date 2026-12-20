// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Missions;
using KM.ZA.Workflows;

namespace KM.ZA.Trainers;

internal sealed partial class ZaTrainersEditSessionService
{
    private sealed record MissionSlot(string Id, int Species, ZaEventScript.ActorCall? Scene = null);

    // The two victory scenes use different registers and create the last three team members in reverse order.
    private static readonly MissionSlot[] Side96Slots =
    [
        new("carbink", 703), new("haunter", 93), new("onix", 95),
        new("garbodor", 569, new ZaEventScript.ActorCall(0x48F2A0, 0x0301, 0x0381)),
        new("vanilluxe", 584, new ZaEventScript.ActorCall(0x48F268, 0x0301, 0x0381)),
        new("gourgeist", 711, new ZaEventScript.ActorCall(0x48F230, 0x0301, 0x0381))
    ];

    private static readonly MissionSlot[] Side104Slots =
    [
        new("beedrill", 15), new("ariados", 168),
        new("scyther", 123, new ZaEventScript.ActorCall(0x4BFCFF, 0x0281, 0x0301)),
        new("heracross", 214, new ZaEventScript.ActorCall(0x4BFCC7, 0x0281, 0x0301)),
        new("pinsir", 127, new ZaEventScript.ActorCall(0x4BFC8F, 0x0281, 0x0301))
    ];

    internal static ZaMissionPokemonData ReadSideMissionTeam(OpenedProject project, ZaWorkflowFileSource files, string mission)
    {
        var (trainerId, slots) = mission switch
        {
            ZaWorkflowIds.SideMission96 => ("Ev_sub_041_010", Side96Slots),
            ZaWorkflowIds.SideMission104 => ("Ev_sub_064_010", Side104Slots),
            _ => throw new ArgumentException("Unknown side mission.", nameof(mission))
        };
        const string path = ZaDataPaths.TrainerDataArray;
        var source = files.Read(project, path);
        var trainers = ReadRows(source.Bytes);
        var party = trainers.Single(row => row.TrainerId == trainerId).Pokemon;
        var original = ReadRows(files.ReadBase(project, path).Bytes).Single(row => row.TrainerId == trainerId).Pokemon;
        var scriptSource = files.Read(project, ZaEventScript.Path);
        var script = new ZaEventScript(files.ReadBase(project, ZaEventScript.Path).Bytes, scriptSource.Bytes);
        var trainerRef = ZaWorkflowFileSource.CreateReference(source);
        var scriptRef = ZaWorkflowFileSource.CreateReference(scriptSource);
        var data = new ZaMissionPokemonData();
        byte[]? output = null;

        for (var index = 0; index < slots.Length; index++)
        {
            var (id, species, call) = slots[index];
            if (original[index] is not { FormId: 0 } baseRow || baseRow.SpeciesId != species)
                throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-SCRIPT-MISMATCH", "The original side mission team is unsupported.");

            var row = party[index];
            ZaMissionPokemon? scene = null;
            if (call is { } actorCall)
            {
                var actor = script.ReadActor(actorCall);
                if (actor.Original != (species, 0))
                    throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-SCRIPT-MISMATCH", "The original side mission scene is unsupported.");
                scene = new(actor.Current.Species, actor.Current.Form);
            }

            // Keep a shortened custom team intact. Scene actors still have independent selections.
            var hasMember = row is { SpeciesId: > 0 };
            if (!hasMember && scene is null)
                continue;
            var current = hasMember ? new ZaMissionPokemon(row!.SpeciesId, row.FormId) : scene!.Value;
            data.Slots.Add(new(id, current, new(species, 0), scene,
                !hasMember ? [scriptRef] : scene is null ? [trainerRef] : [trainerRef, scriptRef], pokemon =>
                {
                    if (id == "pinsir" && (current.Species != pokemon.Species || scene?.Species != pokemon.Species))
                        ZaMissionDialogue.UpdateSide104(project, files, data, current.Species, scene!.Value.Species, pokemon.Species);
                    if (hasMember && current != pokemon)
                    {
                        row!.SpeciesId = checked((ushort)pokemon.Species);
                        row.FormId = checked((short)pokemon.Form);
                        data.Writes[path] = () => WriteRows(trainers);
                    }
                    if (call is { } target && scene != pokemon)
                    {
                        output ??= script.CopyBytes();
                        ZaEventScript.WriteActor(output, target, pokemon.Species, pokemon.Form);
                        data.Writes[ZaEventScript.Path] = () => output;
                    }
                }));
        }
        return data;
    }
}
