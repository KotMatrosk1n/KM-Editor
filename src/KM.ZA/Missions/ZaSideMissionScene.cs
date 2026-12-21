// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.Missions;

internal static class ZaSideMissionScene
{
    private sealed record SceneActor(string Id, int Species, ZaEventScript.ActorCall Call);

    // The two victory scenes use different registers and create their actors in reverse order.
    private static readonly SceneActor[] Side96Slots =
    [
        new("garbodor", 569, new ZaEventScript.ActorCall(0x48F2A0, 0x0301, 0x0381)),
        new("vanilluxe", 584, new ZaEventScript.ActorCall(0x48F268, 0x0301, 0x0381)),
        new("gourgeist", 711, new ZaEventScript.ActorCall(0x48F230, 0x0301, 0x0381))
    ];

    private static readonly SceneActor[] Side104Slots =
    [
        new("scyther", 123, new ZaEventScript.ActorCall(0x4BFCFF, 0x0281, 0x0301)),
        new("heracross", 214, new ZaEventScript.ActorCall(0x4BFCC7, 0x0281, 0x0301)),
        new("pinsir", 127, new ZaEventScript.ActorCall(0x4BFC8F, 0x0281, 0x0301))
    ];

    internal static ZaMissionPokemonData Read(OpenedProject project, ZaWorkflowFileSource files, string mission)
    {
        var actors = mission switch
        {
            ZaWorkflowIds.SideMission96 => Side96Slots,
            ZaWorkflowIds.SideMission104 => Side104Slots,
            _ => throw new ArgumentException("Unknown side mission.", nameof(mission))
        };
        var scriptSource = files.Read(project, ZaEventScript.Path);
        var script = new ZaEventScript(files.ReadBase(project, ZaEventScript.Path).Bytes, scriptSource.Bytes);
        var scriptRef = ZaWorkflowFileSource.CreateReference(scriptSource);
        var data = new ZaMissionPokemonData();
        byte[]? output = null;

        foreach (var (id, species, call) in actors)
        {
            var actor = script.ReadActor(call);
            if (actor.Original != (species, 0))
                throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-SCRIPT-MISMATCH", "The original side mission scene is unsupported.");

            var current = new ZaMissionPokemon(actor.Current.Species, actor.Current.Form);
            data.Slots.Add(new(id, current, new(species, 0), null, [scriptRef], pokemon =>
            {
                if (current == pokemon)
                    return;
                if (id == "pinsir" && current.Species != pokemon.Species)
                    ZaMissionDialogue.UpdateSide104(project, files, data, current.Species, pokemon.Species);

                output ??= script.CopyBytes();
                ZaEventScript.WriteActor(output, call, pokemon.Species, pokemon.Form);
                data.Writes[ZaEventScript.Path] = () => output;
            }));
        }
        return data;
    }
}
