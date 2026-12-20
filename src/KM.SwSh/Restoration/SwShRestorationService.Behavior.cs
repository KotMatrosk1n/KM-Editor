// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using KM.Core.Diagnostics;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.SwSh.Behavior;
using KM.SwSh.Pokemon;

namespace KM.SwSh.Restoration;

public sealed partial class SwShRestorationService
{
    private static SwShRestorationRepairState AddBehaviorData(ProjectPaths paths,
        IDictionary<string, byte[]?> outputs, ISet<ProjectFileReference> sources,
        IReadOnlySet<SwShPokemonIdentity>? removed = null, bool addMissing = true)
    {
        var (native, installed) = ReadRestoredPokemon(paths, outputs, sources);
        if ((!addMissing || installed.Length == 0) && removed is not { Count: > 0 })
            return SwShRestorationRepairState.NotApplicable;

        const string path = SwShBehaviorWorkflowService.BehaviorDataPath;
        var baseData = SwShEffectivePokemonCatalog.Read(paths, path, native: true, sources: sources);
        var data = SwShEffectivePokemonCatalog.Read(paths, path, sources: sources);
        var current = SwShBehaviorWorkflowService.ReadBehaviorArchive(data, () => baseData);
        var existing = current.Entries.Select(BehaviorIdentity).ToHashSet();
        // Field AI requires the exact logical species and form, even when the
        // personal table stores that form at a different physical index.
        var missing = installed.Where(row => addMissing && !existing.Contains(row.Identity))
            .OrderBy(row => row.Identity.Species).ThenBy(row => row.Identity.Form).ToArray();
        if (missing.Length == 0 && (removed is null || !existing.Overlaps(removed)))
            return SwShRestorationRepairState.Installed;

        var original = SwShSymbolBehaviorArchive.Parse(baseData);
        var stats = native.Where(row => row.Personal is { IsPresentInGame: true, Height: > 0, Weight: > 0 });
        var donors = original.Entries.Where(IsCommonBehavior)
            .Join(stats, BehaviorIdentity, pokemon => pokemon.Identity, (entry, pokemon) => new { Entry = entry, Pokemon = pokemon })
            .ToArray();
        var additions = new List<SwShSymbolBehaviorEntry>();
        foreach (var pokemon in missing)
        {
            var donor = donors.MinBy(row => SwShRestorationRecovery.DonorDistance(
                pokemon, row.Pokemon.Identity, row.Pokemon.Personal))
                ?? throw DiagnosticFailure.Invalid("KM-SWSH-RESTORATION-BEHAVIOR-UNAVAILABLE", "No compatible wild encounter Behavior entries are available in the base game.");
            additions.Add(CreateBehaviorEntry(pokemon.Identity, donor.Entry));
        }

        var deletions = new HashSet<int>();
        if (removed is { Count: > 0 })
        {
            // Leave customized entries for the normal removal reference check.
            var nativeKeys = original.Entries.Select(BehaviorIdentity).ToHashSet();
            foreach (var row in current.Entries)
            {
                var id = BehaviorIdentity(row);
                if (!removed.Contains(id) || nativeKeys.Contains(id)) continue;
                if (donors.Any(donor => row.InternalSpeciesName == BehaviorName(id, donor.Entry)
                    && row.Fields.SequenceEqual(CreateBehaviorEntry(id, donor.Entry).Fields)))
                    deletions.Add(row.Index);
            }
        }
        if (additions.Count == 0 && deletions.Count == 0) return SwShRestorationRepairState.Installed;
        outputs[path] = current.WriteEntryChanges(deletions, additions);
        return SwShRestorationRepairState.Available;
    }

    private static SwShPokemonIdentity BehaviorIdentity(SwShSymbolBehaviorEntry row) => new(row.SpeciesId, row.Form);

    // Ordinary roaming with the standard effect, no special movement or escape script.
    private static bool IsCommonBehavior(SwShSymbolBehaviorEntry row) =>
        row is { Behavior: "Common", ModelPart: "Waist", HitboxRadius: > 0,
            Hash1: 0xeb4799e8b29693bb, Hash2: 0xcbf29ce484222645 }
        && float.IsFinite(row.HitboxRadius)
        && row.GetStringValue(SwShSymbolBehaviorArchive.Field18).Length == 0
        && row.GetStringValue(SwShSymbolBehaviorArchive.Field32).Length == 0;

    // The internal name is descriptive only. Record the donor here so removal
    // can recognize the original row even after the target's stats are edited.
    private static string BehaviorName(SwShPokemonIdentity id, SwShSymbolBehaviorEntry donor) =>
        FormattableString.Invariant($"km_{id.Species:D4}_{id.Form:D2}_{donor.SpeciesId:D4}_{donor.Form:D2}");

    private static SwShSymbolBehaviorEntry CreateBehaviorEntry(SwShPokemonIdentity id, SwShSymbolBehaviorEntry donor) =>
        donor.WithField(SwShSymbolBehaviorArchive.SpeciesIdField, id.Species.ToString(CultureInfo.InvariantCulture))
            .WithField(SwShSymbolBehaviorArchive.FormField, id.Form.ToString(CultureInfo.InvariantCulture))
            .WithField(SwShSymbolBehaviorArchive.InternalSpeciesNameField, BehaviorName(id, donor));
}
