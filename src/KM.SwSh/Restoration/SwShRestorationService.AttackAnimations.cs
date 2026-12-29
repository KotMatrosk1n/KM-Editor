// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.SwSh.Pokemon;

namespace KM.SwSh.Restoration;

public sealed partial class SwShRestorationService
{
    private static SwShRestorationRepairState AddAttackAnimationRoutes(ProjectPaths paths,
        IDictionary<string, byte[]?> outputs, ISet<ProjectFileReference> sources,
        IEnumerable<SwShPokemonIdentity>? installing = null, bool inspectOnly = false)
    {
        var selected = installing?.Where(SwShRestorationForms.IsMega).ToHashSet();
        if (selected is { Count: 0 }) return SwShRestorationRepairState.NotApplicable;
        var installed = ReadRestoredPokemon(paths, outputs, sources).Installed.Select(row => row.Identity)
            .Where(identity => selected?.Contains(identity) ?? SwShRestorationForms.IsMega(identity)).ToHashSet();
        if (installed.Count == 0) return SwShRestorationRepairState.NotApplicable;

        byte[]? Read(string path) => outputs.TryGetValue(path, out var pending) ? pending : ReadEffective(paths, path, sources);
        if (Read(SwShRestorationComposer.CatalogPath) is not { } catalogBytes)
            return SwShRestorationRepairState.NotApplicable;
        var catalog = new SwShPokemonResourceCatalog(catalogBytes);
        var bindings = catalog.Identities.Select(catalog.Read)
            .Select(row => (row.Archive, Controller: row.Controllers.GetValueOrDefault("battle"),
                Identity: new SwShPokemonIdentity(row.Identity.Species, row.Identity.Form)))
            .Where(binding => binding.Controller is not null).ToArray();
        var targets = bindings.GroupBy(binding => (binding.Archive, Controller: binding.Controller!))
            .Where(group => group.All(row => installed.Contains(row.Identity)))
            .Select(group => group.Key).GroupBy(binding => binding.Archive);
        var fallbacks = bindings.ToLookup(binding => binding.Controller, StringComparer.Ordinal);
        var found = false;
        var changed = false;
        foreach (var archive in targets)
        {
            if (!archive.Key.StartsWith("bin/archive/pokemon/", StringComparison.Ordinal)
                || !archive.Key.EndsWith(".gfpak", StringComparison.Ordinal)) continue;
            var path = "romfs/" + archive.Key;
            byte[]? packed = null;
            SwShGfPackFile? pack = null;
            var replacements = new List<(ulong Hash, byte[] Controller)>();
            foreach (var (_, controller) in archive)
            {
                if (!controller.StartsWith("bin/pokemon/", StringComparison.Ordinal)
                    || !controller.EndsWith("_battle.gfbanmcfg", StringComparison.Ordinal)) continue;
                var hash = SwShGfPackFile.HashMemberPath(controller);
                var loosePath = "romfs/" + controller;
                var loose = Read(loosePath);
                if (loose is not null && fallbacks[controller].Any(row => !installed.Contains(row.Identity)))
                    continue;
                if (loose is null && pack is null)
                {
                    packed = Read(path);
                    if (packed is null) break;
                    pack = SwShGfPackFile.ParseBoundedReadOnly(packed, 4096, SwShRestorationSourceBudget.MaximumBytes(path));
                }

                var before = loose ?? pack!.ReadFileByHash(hash, SwShRestorationSourceBudget.MaximumBytes(loosePath));
                found = true;
                var after = SwShAnimationWriter.CompleteBattleAttackRoutes(before);
                if (ReferenceEquals(before, after)) continue;
                if (inspectOnly) return SwShRestorationRepairState.Available;

                if (loose is not null) outputs[loosePath] = after;
                else replacements.Add((hash, after));
                changed = true;
            }
            if (replacements.Count == 0) continue;

            // Preserve the archive layout and compressed bytes for other members.
            var writer = SwShGfPackFile.Parse(packed!);
            foreach (var (hash, controller) in replacements)
                writer.ReplaceFileByHash(hash, controller);
            outputs[path] = writer.Write();
        }
        if (changed) return SwShRestorationRepairState.Available;
        return found ? SwShRestorationRepairState.Installed : SwShRestorationRepairState.NotApplicable;
    }
}
