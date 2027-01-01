// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.Encounters;

internal static class ZaCityAlpha
{
    public const string RepairField = "repairCityAlpha";

    // Without an activation condition the game skips random Alpha rolls.
    // Ordinary city encounters with a native chance all use this story gate.
    public static readonly IReadOnlyList<ZaPokemonDataActivationConditionRecord> Condition =
        [new([new([new("phase_condition", 5, ["30900"])])])];

    public static bool IsOrdinaryCityRow(ZaPokemonDataEntry row, ZaPokemonDataEntry? original) =>
        row.Id?.StartsWith("ect_outzone_", StringComparison.Ordinal) == true
        && original is { OyabunProbability: 0, ActivationConditions.Count: 0 }
        && original.SourceIndex == row.SourceIndex && original.Id == row.Id;

    public static bool MissingCondition(ZaPokemonDataEntry row) =>
        row.OyabunProbability is > 0 and < 100 && row.ActivationConditions.Count == 0;

    public static bool NeedsRepair(ZaPokemonDataEntry row, ZaPokemonDataEntry? original) =>
        MissingCondition(row) && IsOrdinaryCityRow(row, original);

    public static ValidationDiagnostic StaleTarget() => ZaEditSessionSupport.CreateDiagnostic(
        DiagnosticSeverity.Error,
        "The city Alpha encounters have changed. Reload Wild Encounters and stage the repairs again.",
        ZaEditSessionSupport.EncountersDomain,
        field: RepairField);

    public static ZaEncountersEditResult Stage(
        ZaEncountersWorkflow workflow,
        EditSession session,
        IReadOnlyList<ZaEncounterSlotFieldUpdate> updates)
    {
        var targets = workflow.Tables
            .SelectMany(table => table.Slots.Where(slot => slot.CityAlphaRepairId is not null)
                .Select(slot => (table.TableId, Slot: slot)))
            .ToDictionary(target => (target.TableId, target.Slot.Slot), target => target.Slot);
        var pending = session.PendingEdits.ToList();
        var covered = pending.Where(edit => edit.Domain == ZaEditSessionSupport.EncountersDomain)
            .Select(edit => edit.RecordId).ToHashSet(StringComparer.Ordinal);
        foreach (var update in updates)
        {
            if (update.Field != RepairField
                || !targets.TryGetValue((update.TableId, update.Slot), out var slot)
                || slot.EncounterRecordId is null || slot.CityAlphaRepairId != update.Value)
                return new(workflow, session, [StaleTarget()]);

            // A regular edit of this shared record already supplies the missing condition.
            if (!covered.Add(slot.EncounterRecordId)) continue;
            pending.Add(ZaEditSessionSupport.CreatePendingEdit(
                ZaEditSessionSupport.EncountersDomain,
                $"Repair city Alpha encounters for {slot.Species}",
                new ProjectFileReference(slot.PokemonProvenance.SourceLayer, slot.PokemonProvenance.SourceFile),
                slot.EncounterRecordId,
                RepairField,
                update.Value));
        }

        return new(workflow, session with { PendingEdits = pending }, []);
    }

    public static bool Apply(
        ZaEncounterDataDocument document,
        ZaEncounterDataDocument original,
        IReadOnlyList<PendingEdit> repairs)
    {
        var targets = new Dictionary<int, string>();
        foreach (var edit in repairs)
        {
            if (!ZaEncountersWorkflowService.TryParsePokemonDataRecordId(edit.RecordId, out var index)
                || edit.NewValue is null || !targets.TryAdd(index, edit.NewValue))
                return false;
        }

        var originals = original.Entries.Where(row => targets.ContainsKey(row.SourceIndex))
            .ToDictionary(row => row.SourceIndex);
        foreach (var row in document.Entries)
        {
            if (!targets.Remove(row.SourceIndex, out var id)) continue;
            if (row.Id != id || !NeedsRepair(row, originals.GetValueOrDefault(row.SourceIndex)))
                return false;
            row.ActivationConditions = Condition;
        }
        return targets.Count == 0;
    }
}
