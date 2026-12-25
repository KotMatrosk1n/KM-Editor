// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Editing;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.GameModules;
using KM.ZA.ScriptedBosses;
using KM.ZA.Workflows;

namespace KM.ZA.Encounters;

internal sealed record ZaFollowerPlan(string Path, ZaWorkflowFile Source, byte[] Output)
{
    internal static ZaFollowerPlan[] Prepare(
        ZaWorkflowFileSource fileSource, OpenedProject project, EditSession session,
        ZaEncountersWorkflow current, ZaEncountersWorkflow effective, byte[] spawners)
    {
        var followers = current.Tables.Where(table =>
            table.ScriptedMoveOwnership?.SelectorActionIds.Any(ZaFollowerActions.IsSelector) == true).ToArray();
        bool HasEdits(Func<int, bool> matches)
        {
            var targets = followers.Where(table => table.ScriptedMoveOwnership!.SelectorActionIds.Any(matches)).ToArray();
            return session.PendingEdits.Any(edit =>
                (ZaScriptedBossActionCatalog.TryParseEditField(edit.Field, out var id) && matches(id))
                || (ZaEncountersWorkflowService.TryParsePokemonDataRecordId(edit.RecordId, out var index)
                    && targets.Any(table => table.Slots.Any(slot => slot.PokemonDataSourceIndex == index)))
                || (ZaEncountersWorkflowService.TryParseSlotRecordId(edit.RecordId, out var tableId, out _)
                    && targets.Any(table => table.TableId == tableId)));
        }

        if (!HasEdits(ZaFollowerActions.IsSelector))
        {
            return [];
        }

        var triggers = Route(ZaFollowerActions.Triggers);
        var actions = Route(ZaFollowerActions.Actions);
        var selectors = fileSource.Read(project, ZaDataPaths.BossMoveSelectorArray).Bytes;
        var installed = triggers.Source.Bytes == triggers.Output;
        if (installed != (actions.Source.Bytes == actions.Output)
            || installed != (ZaFollowerActions.SplitSelectors(selectors) == selectors)
            || installed != (ZaFollowerActions.TagSpawners(spawners) == spawners))
        {
            throw new InvalidDataException(
                "The Rogue Mega supporter scripts, move selectors and spawners do not match. Check for conflicting or incomplete mods.");
        }

        if (HasEdits(ZaFollowerActions.IsFirstBinacleSelector))
        {
            var output = ZaFollowerActions.EnableFirstBinacleThirdMove(actions.Output);
            if (ZaFollowerActions.EnableFirstBinacleThirdMove(output) != output)
                throw new InvalidDataException("Could not verify the first Binacle group's third move.");
            actions = actions with { Output = output };
        }

        var result = new List<ZaFollowerPlan> { triggers, actions };
        // A supporter loads the model's _follower configuration even if it has
        // no such file in the base game. The three retail configurations are
        // byte-identical to their ordinary counterparts. Preserve existing mods.
        var catalog = fileSource.Read(project, ZaDataPaths.PokemonResourceCatalog);
        var entries = ZaPokemonResourceCatalogParser.Read(catalog.Bytes).Entries;
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = followers.Select(table => table.TableId).ToHashSet();
        var models = effective.Tables.Where(table => ids.Contains(table.TableId))
            .SelectMany(table => table.Slots).Select(slot => (slot.SpeciesId, slot.Form)).Distinct();
        foreach (var (species, form) in models)
        {
            var matches = entries.Where(entry => entry.Species == species && entry.Form == form).ToArray();
            if (matches.Length == 0)
                matches = entries.Where(entry => entry.Species == species && entry.Form == 0).ToArray();
            if (matches.Length == 0)
                throw new InvalidDataException($"No model configuration for Rogue Mega supporter {species}, form {form}.");
            foreach (var entry in matches)
            {
                var path = entry.ConfigurationPath;
                if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".trpokecfg", StringComparison.Ordinal)
                    || path.Contains('\\') || path.Contains(':') || path.Split('/').Any(part => part is ".." or "." or ""))
                    throw new InvalidDataException($"Invalid supporter model path for {species}, form {form}.");
                var ordinary = "ik_pokemon/data/" + path;
                var target = ordinary[..^10] + "_follower.trpokecfg";
                if (!targets.Add(target) || fileSource.Exists(project, target)) continue;
                var source = fileSource.Read(project, ordinary);
                result.Add(new(target, source, source.Bytes));
            }
        }
        return result.ToArray();

        ZaFollowerPlan Route(string path)
        {
            var source = fileSource.Read(project, path);
            var triggers = path == ZaFollowerActions.Triggers;
            var output = ZaFollowerActions.Route(source.Bytes, triggers);
            if (ZaFollowerActions.Route(output, triggers) != output)
                throw new InvalidDataException("Could not verify Rogue Mega supporter actions.");
            return new(path, source, output);
        }
    }
}
