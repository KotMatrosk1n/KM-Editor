// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Files;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.Missions;

internal static class ZaMissionScenes
{
    private sealed record Actor(string Id, ZaMissionPokemon Original, ZaEventScript.ActorCall? Call,
        bool Field = false, string? UniqueId = null);

    // The champion reappears in the closing event. Preserve the shiny arguments
    // in that call and the rarity on all five field records.
    private static readonly Actor[] Side103 =
    [
        new("furfrou1", new(676, 8), null, true, "npc_pokemon_sub061_001"),
        new("furfrou2", new(676, 2), null, true, "npc_pokemon_sub061_002"),
        new("furfrou3", new(676, 3), null, true, "npc_pokemon_sub061_003"),
        new("furfrou4", new(676, 5), null, true, "npc_pokemon_sub061_004"),
        new("furfrou5", new(676, 0), new(0x4BA0F3, 0x0301, 0x0381, SuffixInstructions: 6), true, "npc_pokemon_sub061_005")
    ];

    // Both conversations use the same field actors that remain after completion.
    // The event moves them by name without creating separate scene Pokemon.
    private static readonly Actor[] Side111 =
    [
        new("cleffa", new(173, 0), null, true, "npc_pokemon_sub073_001"),
        new("pichu", new(172, 0), null, true, "npc_pokemon_sub073_002")
    ];

    // M09 creates some actors in the event script, some in the field and some
    // in both. The final Pinsir group shares one call inside a loop.
    private static readonly Actor[] Endgame =
    [
        new("gengar", new(94, 1), new(0x3C7D91, 0x0301, 0x0381)),
        new("heracross", new(214, 1), new(0x3C7D59, 0x0301, 0x0381)),
        new("kangaskhan", new(115, 1), new(0x3D1FC4, 0x0301, 0x0381), Field: true),
        new("pidgeot", new(18, 1), new(0x3D1FFC, 0x0301, 0x0381), Field: true),
        new("garchomp", new(445, 1), new(0x3D2034, 0x0301, 0x0381), Field: true),
        new("scizor", new(212, 1), new(0x3D3295, 0x0381, 0x0401)),
        new("sharpedo1", new(319, 1), new(0x3D32CD, 0x0381, 0x0401)),
        new("sharpedo2", new(319, 1), new(0x3D3305, 0x0381, 0x0401)),
        new("falinks", new(870, 1), new(0x3D579B, 0x0301, 0x0381)),
        new("blastoise", new(9, 1), new(0x3D83E3, 0x0401, 0x0481)),
        new("steelix", new(208, 1), new(0x3D841B, 0x0401, 0x0481)),
        new("lopunny", new(428, 1), new(0x3DC4C1, 0x0301, 0x0381), Field: true),
        new("beedrill1", new(15, 1), new(0x3DC4F9, 0x0301, 0x0381), Field: true),
        new("beedrill2", new(15, 1), new(0x3DC531, 0x0301, 0x0381), Field: true),
        new("salamence", new(373, 1), null, Field: true),
        new("aggron", new(306, 1), null, Field: true),
        new("houndoom1", new(229, 1), new(0x3E0549, 0x0281, 0x0301), Field: true),
        new("houndoom2", new(229, 1), new(0x3E0581, 0x0281, 0x0301), Field: true),
        new("houndoom3", new(229, 1), new(0x3E05B9, 0x0281, 0x0301), Field: true),
        new("abomasnow1", new(460, 1), new(0x3E05F1, 0x0281, 0x0301), Field: true),
        new("abomasnow2", new(460, 1), new(0x3E0629, 0x0281, 0x0301), Field: true),
        new("gardevoir", new(282, 1), new(0x3E3D3A, 0x0281, 0x0301)),
        new("gallade", new(475, 1), new(0x3E3D72, 0x0281, 0x0301)),
        new("metagross", new(376, 1), new(0x3EF52E, 0x0301, 0x0381)),
        new("aerodactyl", new(142, 1), new(0x3EF566, 0x0301, 0x0381)),
        new("alakazam", new(65, 1), new(0x3EF59E, 0x0301, 0x0381)),
        new("pinsir", new(127, 1), new(0x3F0A91, 0x0401, 0x0481, PrefixInstructions: 13)),
    ];

    internal static ZaMissionPokemonData Read(OpenedProject project, ZaWorkflowFileSource files, string mission)
    {
        var actors = mission switch
        {
            ZaWorkflowIds.SideMission103 => Side103,
            ZaWorkflowIds.SideMission111 => Side111,
            ZaWorkflowIds.EndgameScenes => Endgame,
            _ => throw new ArgumentException("Unknown mission.", nameof(mission))
        };
        var data = new ZaMissionPokemonData();
        var field = new ZaMissionFieldActors(project, files, data, usePlacements: mission == ZaWorkflowIds.EndgameScenes);
        var script = new Lazy<(ZaEventScript Script, ProjectFileReference Source)>(() =>
        {
            var source = files.Read(project, ZaEventScript.Path);
            return (new ZaEventScript(files.ReadBase(project, ZaEventScript.Path).Bytes, source.Bytes),
                ZaWorkflowFileSource.CreateReference(source));
        });
        byte[]? output = null;

        foreach (var actor in actors)
        {
            var placement = actor.Field ? field.Resolve(actor.Id, actor.Original, actor.UniqueId) : null;
            var sources = placement?.Sources.ToList() ?? [];
            ZaMissionPokemon? scene = null;
            if (actor.Call is { } call)
            {
                var (current, original) = script.Value.Script.ReadActor(call);
                if (original != (actor.Original.Species, actor.Original.Form))
                    throw DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-SCRIPT-MISMATCH", "Unsupported mission scene actor.");
                scene = new(current.Species, current.Form);
                sources.Add(script.Value.Source);
            }

            var pokemon = placement is null ? scene!.Value : new ZaMissionPokemon(placement.Row.DevNo, placement.Row.FormNo);
            data.Slots.Add(new(actor.Id, pokemon, actor.Original, scene, sources, value =>
            {
                if (pokemon != value)
                    placement?.Update(value);
                if (actor.Call is not { } edit || scene == value)
                    return;
                output ??= script.Value.Script.CopyBytes();
                ZaEventScript.WriteActor(output, edit, value.Species, value.Form);
                data.Writes[ZaEventScript.Path] = () => output;
            }));
        }
        return data;
    }
}
