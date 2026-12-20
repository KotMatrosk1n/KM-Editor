// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Output;
using KM.Core.Projects;
using KM.Core.Semantics;
using KM.Formats.SwSh;
using KM.SwSh.Editing;
using KM.SwSh.Pokemon;

namespace KM.SwSh.Restoration;

public sealed partial class SwShRestorationService
{
    private const string TrackingId = "accept-current-files";
    public static bool IsTrackingUpdate(PendingEdit edit) => edit.Domain == Domain && edit.RecordId == TrackingId;

    public SwShRestorationStageResult StageTrackingUpdate(ProjectPaths paths, EditSession? session)
    {
        var current = session ?? EditSession.Start();
        try
        {
            if (paths.SelectedGame is not (ProjectGame.Sword or ProjectGame.Shield) || string.IsNullOrWhiteSpace(paths.OutputRootPath)
                || string.IsNullOrWhiteSpace(paths.BaseRomFsPath))
                throw new InvalidDataException("Select a Sword or Shield project with a base dump and output folder.");
            if (current.PendingEdits.Any(e => !IsTrackingUpdate(e)))
                throw new InvalidDataException("Finish pending edits before accepting current files.");
            var (_, edit) = InspectTracking(paths);
            return new(current with { PendingEdits = [edit] }, []);
        }
        catch (Exception exception) when (SourceError(exception)) { return new(current, [Error(DiagnosticFailure.From(exception)?.Code ?? SessionCode, exception.Message)]); }
    }

    // Only the two shared tables can be accepted. Never synthesize a missing
    // output from the base dump, or infer a restoration roster from loose files.
    private static (SwShRestorationPreview Preview, PendingEdit Edit) InspectTracking(ProjectPaths paths)
    {
        const string personal = SwShRestorationComposer.PersonalPath;
        const string learnset = SwShRestorationComposer.LearnsetPath;
        var original = SwShChangePlanSourceGuard.OriginalPaths(paths);
        var coordinator = OutputTransactionCoordinator.ForProject(original);
        var inventory = coordinator.GetOwnershipInventorySnapshotAsync().GetAwaiter().GetResult();
        var state = SwShRestorationStateStore.Read(paths);
        var files = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
        var sources = new HashSet<ProjectFileReference>();
        var differences = new List<string>();
        foreach (var path in new[] { personal, learnset })
        {
            if (!System.IO.File.Exists(Output(paths, path)))
            {
                if (state.State.Selections.Any(s => s.Enabled))
                    throw new InvalidDataException($"Cannot accept missing restored data in {path}.");
                continue;
            }
            var bytes = ReadEffective(paths, path, sources) ?? throw new InvalidDataException($"Missing {path}.");
            files.Add(path, bytes);
            var key = new RelativeOutputPath(path).CanonicalKey;
            var record = inventory.Inventory.Files.SingleOrDefault(f => f.Path.CanonicalKey == key);
            if (record is not null && (!coordinator.OwnershipScopeMatches(record, ProjectIdentity.FromPaths(original), GameFamily.SwordShield)
                || record.RuntimeMutableDescriptor is not null))
                throw new InvalidDataException($"Cannot accept {path} from another output scope.");
            if (record?.CurrentState != OutputFileState.Existing(Convert.ToHexStringLower(SHA256.HashData(bytes)), bytes.LongLength))
                differences.Add(Path.GetFileName(path));
        }
        if (files.Count == 0) throw new InvalidDataException("No personal or learnset output files were found.");
        sources.Add(new(ProjectFileLayer.Base, personal));
        var native = BoundedRead(Path.Combine(paths.BaseRomFsPath!, personal[6..]));
        ValidateSharedTables(native, files.GetValueOrDefault(personal) ?? native, files.GetValueOrDefault(learnset), state.State);
        var summary = differences.Count == 0 ? "Refresh restored Pokémon customizations."
            : $"Accept current {string.Join(" and ", differences)} and refresh restored Pokémon customizations.";
        var edit = new PendingEdit(Domain, summary, [], TrackingId, "repair", inventory.Revision.Value, Domain);
        return (new(files, null, null, state.State, sources.ToArray(), []), edit);
    }

    internal static void ValidateSharedTables(byte[] native, byte[] personal, byte[]? learnset, SwShRestorationState state)
    {
        // Validate the dump and the identities we actually use. An unused slot
        // reserved for a future installation may contain unrelated project data.
        SwShRestorationFormSlots.Validate(native, native);
        var records = SwShPersonalTable.Parse(personal, 4096).Records;
        if (records.Count < SwShRestorationSpecies.NativeRecordCount || !records.Any(row => row.IsPresentInGame))
            throw new InvalidDataException("The personal table does not contain a compatible Sword or Shield roster.");
        var identities = SwShEffectivePokemonCatalog.Identities(records).ToDictionary(e => e.Identity, e => e.PersonalId);
        var rows = learnset is null ? null : SwShPokemonLearnsetTable.Parse(learnset, 4096).Records;
        if (rows is not null && rows.Count != records.Count)
            throw new InvalidDataException($"Personal and learnset tables must have the same number of rows ({records.Count} and {rows.Count}).");
        foreach (var selection in state.Selections.Where(s => s.Enabled))
        foreach (var identity in SwShRestorationDefinitions.Get(selection.DefinitionId).Identities)
        {
            var row = SwShRestorationForms.PersonalRow(identity);
            if (!identities.TryGetValue(identity, out var actual) || actual != row)
                throw new InvalidDataException($"Check the shared tables for Pokémon {identity.Species}, form {identity.Form}, before accepting current files.");
        }
    }
}
