// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.SwSh.Editing;
using KM.SwSh.ExeFs;
using KM.SwSh.Gifts;
using KM.SwSh.HyperTraining;
using KM.SwSh.Items;
using KM.SwSh.Pokemon;
using KM.Formats.SwSh;

namespace KM.SwSh.CustomGifts;

public sealed class SwShCustomGiftService(ProjectWorkspaceService? workspace = null)
{
    public const string Domain = "workflow.customGifts";
    public const string SourceCode = "KM-SWSH-CUSTOM-GIFTS-SOURCE-INVALID";
    public const string ModuleConflictCode = "KM-SWSH-CUSTOM-GIFTS-MODULE-CONFLICT";
    public const string CatalogCode = "KM-SWSH-CUSTOM-GIFTS-CATALOG-INVALID";
    public const string MovesCode = "KM-SWSH-CUSTOM-GIFTS-MOVES-INVALID";
    public const string RecoveredCode = "KM-SWSH-CUSTOM-GIFTS-CATALOG-RECOVERED";
    public const string SessionCode = "KM-SWSH-CUSTOM-GIFTS-SESSION-INVALID";
    public const string StaleCode = "KM-SWSH-CUSTOM-GIFTS-PLAN-STALE";
    public const string ApplyCode = "KM-SWSH-CUSTOM-GIFTS-APPLY-FAILED";
    private readonly ProjectWorkspaceService workspace = workspace ?? new();

    public SwShCustomGiftWorkflow Load(ProjectPaths paths)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        var state = Read(paths, diagnostics, forBrowsing: true);
        return Workflow(state, diagnostics);
    }

    public SwShCustomGiftEditResult Stage(ProjectPaths paths, SwShCustomGiftCatalog catalog, EditSession? session)
        => StageCore(paths, catalog, session);

    public SwShCustomGiftEditResult StageIntegrityRepair(ProjectPaths paths, EditSession? session)
        => StageCore(paths, null, session);

    private SwShCustomGiftEditResult StageCore(ProjectPaths paths, SwShCustomGiftCatalog? catalog, EditSession? session)
    {
        var current = session ?? EditSession.Start();
        var diagnostics = new List<ValidationDiagnostic>();
        var state = Read(paths, diagnostics, proposed: catalog);
        RequireEditable(state, diagnostics);
        if (state is not null && !HasErrors(diagnostics))
        {
            if (catalog is null)
            {
                if (!state.NeedsRepair || current.PendingEdits.Any(edit => edit.Domain == Domain))
                    return new(Workflow(state, diagnostics), current, diagnostics);
                catalog = state.Catalog;
            }
            try
            {
                var normalized = Normalize(catalog, state);
                if (normalized.NextClaimId < state.Catalog.NextClaimId)
                    throw new InvalidDataException("Gift identities cannot be reused. Keep the current next identity when removing or reordering gifts.");
                if (!Prepare(state, normalized, diagnostics)) return new(Workflow(state, diagnostics), current, diagnostics);
                var retained = current.PendingEdits.Where(edit => edit.Domain != Domain);
                current = current with { PendingEdits = retained.Append(CreateEdit(normalized)).ToArray() };
            }
            catch (Exception exception) when (SourceError(exception))
            { diagnostics.Add(Error(exception is InvalidDataException ? exception.Message : "The custom gift catalog is invalid.", CatalogCode)); }
        }
        return new(Workflow(state, diagnostics), current, diagnostics);
    }

    public SwShEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var diagnostics = new List<ValidationDiagnostic>();
        if (ReadStaged(paths, session, diagnostics, out var state) is { } catalog && state is not null)
            _ = Prepare(state, catalog, diagnostics);
        return new(session, !HasErrors(diagnostics), diagnostics);
    }

    public ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session)
        => PreparePlan(paths, session, out _);

    private ChangePlan PreparePlan(ProjectPaths paths, EditSession session, out (State State, Output[] Outputs, string Mode)? batch)
    {
        batch = null;
        var diagnostics = new List<ValidationDiagnostic>();
        if (ReadStaged(paths, session, diagnostics, out var state) is not { } catalog || state is null
            || !Prepare(state, catalog, diagnostics)) return new(session.Id, [], diagnostics);
        try
        {
            var outputs = Outputs(state, catalog, paths.SelectedGame!.Value).Where(output => !Same(output.Before, output.After)).ToArray();
            batch = (state, outputs, catalog.Mode);
            var presentation = state.Catalog.Mode == "royal" || catalog.Mode == "royal"
                || outputs.Any(output => SwShCustomGiftPresentation.Paths.Contains(output.Path));
            var dependencies = Sources(state, paths, presentation).Concat(CreateEdit(catalog).Sources).ToArray();
            var writes = outputs
                // Bind the complete read set once in this atomic plan rather than repeating it for every language.
                .Select((output, index) => new PlannedFileWrite(output.Path, index == 0 ? dependencies
                    : dependencies.Where(source => source.RelativePath == output.Path || source.Layer == ProjectFileLayer.Pending).ToArray(), File.Exists(output.Target),
                    catalog.Mode == "none" ? "Remove the custom gift receiver and retain gift definitions."
                        : $"Install {(catalog.Mode == "royal" ? "Royal Gift" : "Mystery Gift")} as the sole custom gift receiver.")).ToArray();
            return SwShChangePlanSourceGuard.Capture(paths, new(session.Id, writes, diagnostics));
        }
        catch (Exception exception) when (SourceError(exception))
        { return new(session.Id, [], [Error("The custom gift output could not be prepared. Check sources and stage again.")]); }
    }

    public ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan)
    {
        try
        {
            var plan = CreateChangePlan(paths, session);
            var diagnostics = plan.Diagnostics.ToList();
            if (!ChangePlanReview.Matches(reviewedPlan, plan)) diagnostics.Add(Error("The gift plan changed. Review it again.", StaleCode));
            diagnostics.AddRange(SwShChangePlanSourceGuard.Validate(paths, reviewedPlan));
            if (HasErrors(diagnostics)) return Result(plan, [], diagnostics);
            if (plan.Writes.Count == 0) return Result(plan, [], diagnostics);
            if (!SwShChangePlanSourceGuard.TryAcquireApplyScope(paths, plan, out var scope, out var failures)) return Result(plan, [], failures);
            using var verified = scope!;
            var snapshot = PreparePlan(verified.ApplyPaths, session, out var batch);
            if (!verified.TryPrepareSnapshotPlan(snapshot, out var prepared) || batch is null)
                return Result(plan, [], [.. prepared.Diagnostics, Error("Gift sources changed. Review again.", StaleCode)]);
            var (state, outputs, mode) = batch.Value;
            if (state.NeedsRepair)
                BackUpRepair(verified.ApplyPaths, outputs.Where(output => output.Before is not null)
                    .ToDictionary(output => output.Path, output => output.Before!, StringComparer.Ordinal));
            var written = new List<ProjectFileReference>();
            foreach (var output in outputs)
            {
                if (output.After is null) File.Delete(output.Target);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(output.Target)!);
                    File.WriteAllBytes(output.Target, output.After);
                    if (!File.ReadAllBytes(output.Target).AsSpan().SequenceEqual(output.After)) throw new InvalidDataException();
                }
                written.Add(new(ProjectFileLayer.Generated, output.Path));
            }
            var after = Read(verified.ApplyPaths, diagnostics);
            if (after is null || after.InstalledMode != mode || after.NeedsRepair || HasErrors(diagnostics)) throw new InvalidDataException();
            return verified.Commit(Result(prepared, written, diagnostics));
        }
        catch (Exception exception) when (SourceError(exception))
        { return Result(reviewedPlan, [], [Error("Custom gifts could not be applied. Check the output, then review again.", ApplyCode)]); }
        finally { workspace.ClearMemoryCache(); }
    }

    internal static void BackUpRepair(ProjectPaths paths, Dictionary<string, byte[]> files)
    {
        foreach (var path in new[] { SwShCustomGiftSlots.LegacyPath, SwShCustomGiftModule.CatalogPath, SwShCustomGiftPresentation.MetadataPath })
        {
            var target = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, path);
            if (!files.ContainsKey(path) && File.Exists(target))
                files.Add(path, ResourceAt(paths, path).Output!);
        }
        if (files.Count == 0) return;
        var inventory = files.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new { Path = pair.Key, Bytes = pair.Value.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(pair.Value)) });
        var receipt = JsonSerializer.SerializeToUtf8Bytes(new { Kind = "swsh-custom-gift-repair-backup", Version = 1, Files = inventory });
        var leases = KM.Core.Output.OutputTransactionCoordinator.ForProject(SwShChangePlanSourceGuard.OriginalPaths(paths))
            .StorePreservationArtifactsAsync(files.Values.Where(bytes => bytes.Length != 0).Append(receipt).ToArray()).GetAwaiter().GetResult();
        foreach (var lease in leases.Values) lease.Dispose();
    }

    // Only the active receiver references game resources. Saved definitions for
    // the other mode remain editable even when their restorations are disabled.
    private static IReadOnlySet<int> ActiveSpecies(SwShCustomGiftCatalog catalog) => catalog.Mode switch
    {
        "mystery" => (catalog.CodeGifts ?? []).Select(g => g?.Pokemon?.SpeciesId ?? 0).ToHashSet(),
        "royal" => (catalog.RoyalPools ?? []).SelectMany(pool => pool?.Pokemon ?? []).Select(p => p?.SpeciesId ?? 0).ToHashSet(),
        _ => new HashSet<int>(),
    };

    private State? Read(ProjectPaths paths, List<ValidationDiagnostic> diagnostics, bool forBrowsing = false,
        SwShCustomGiftCatalog? proposed = null)
    {
        try
        {
            if (paths.SelectedGame is not (ProjectGame.Sword or ProjectGame.Shield)) throw new InvalidDataException();
            var project = workspace.Open(paths);
            if (!project.Health.CanOpenReadOnlyWorkflows) throw new InvalidDataException();
            var main = ResourceAt(paths, "exefs/main", required: true);
            var baseline = SwShCustomGiftModule.VerifyMain(main.Vanilla!, paths.SelectedGame.Value);
            if (!ReferenceEquals(main.Vanilla, main.Source))
            {
                var effective = SwShCustomGiftModule.VerifyMain(main.Source!, paths.SelectedGame.Value);
                SwShExeFsMainComparison.EnsureCompatibleBaseLayout(baseline, effective, "Custom Gifts");
            }
            var game = paths.SelectedGame.Value;
            var slots = new SwShCustomGiftSlots(paths, game);
            var installedModule = slots.Receivers.Count == 1 ? slots.Receivers[0] : null;
            var installed = installedModule?.Catalog;
            // A receiver supplied by Base can only be updated or disabled by overriding its slot.
            var migrate = installedModule is { Path: SwShCustomGiftSlots.LegacyPath, HasBase: false } && slots.FreeSlot is not null;
            var module = (migrate ? null : installedModule) ?? slots.FreeSlot;
            var metadata = ResourceAt(paths, SwShCustomGiftModule.CatalogPath);
            var catalog = installed ?? SwShCustomGiftCatalog.Empty;
            var damagedDefinitions = false;
            if (metadata.Source is not null)
            {
                try
                {
                    catalog = DeserializeDefinitions(metadata.Source);
                    ValidateDefinitions(catalog);
                }
                catch (Exception exception) when (installed is not null && catalog.Version == 1
                    && catalog.Mode is "none" or "mystery" or "royal" && SourceError(exception))
                {
                    catalog = installed;
                    damagedDefinitions = true;
                    diagnostics.Add(new(DiagnosticSeverity.Warning, "Gift definitions were recovered from the verified receiver.",
                        File: SwShCustomGiftModule.CatalogPath, Domain: Domain, Field: "catalog") { Code = RecoveredCode });
                }
            }
            if (slots.UnverifiedReceivers.Count > 0)
                diagnostics.Add(Error($"Custom Gift module conflict. The receivers in {string.Join(", ", slots.UnverifiedReceivers)} could not be verified.",
                    ModuleConflictCode));
            else if (slots.Receivers.Count > 1)
                diagnostics.Add(Error($"Custom Gift module conflict. Multiple receivers were found in {string.Join(", ", slots.Receivers.Select(slot => slot.Path))}.",
                    ModuleConflictCode));
            else if (module is null && catalog.Mode != "none" && metadata.Target.Length != 0)
                diagnostics.Add(Error(SwShCustomGiftSlots.NoFreeSlot, ModuleConflictCode));
            var giftMetadata = new SwShGiftPokemonWorkflowService().Load(project);
            var moves = new SwShCustomGiftMoves(giftMetadata.AbilityResolver.ResolvePersonalRecord,
                () => SwShEffectivePokemonCatalog.Read(paths, SwShPokemonLearnsetTable.LearnsetDataRelativePath));
            if (giftMetadata.EditableFields.Count == 0) throw new InvalidDataException();
            var pokemonCatalog = forBrowsing ? SwShEffectivePokemonCatalog.LoadForBrowsing(paths)
                : SwShEffectivePokemonCatalog.Load(paths, ActiveSpecies(proposed ?? catalog));
            if (!pokemonCatalog.Available) throw new InvalidDataException();
            var dependencies = pokemonCatalog.Sources.Select(source => source.RelativePath)
                .Concat(project.FileGraph.Entries.Where(entry => entry.RelativePath.StartsWith(SwShMoveDataFile.MoveDataRelativeDirectory + "/", StringComparison.Ordinal)
                    || entry.RelativePath.StartsWith("romfs/bin/message/", StringComparison.Ordinal)
                        && new[] { "/monsname.dat", "/itemname.dat", "/wazaname.dat", "/tokusei.dat" }.Any(name => entry.RelativePath.EndsWith(name, StringComparison.Ordinal))
                    || entry.RelativePath.StartsWith("romfs/bin/km-editor/restoration/", StringComparison.Ordinal))
                    .Select(entry => entry.RelativePath)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            diagnostics.AddRange(giftMetadata.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
            var presentation = new SwShCustomGiftPresentation(paths);
            var presentationRepair = false;
            try
            {
                presentationRepair = presentation.Prepare(catalog.Mode).Any(output => !Same(output.Before, output.After));
            }
            catch (Exception exception) when (SourceError(exception))
            { diagnostics.Add(Error("Royal Gift presentation could not be read. Restore its menu text, title archives, and presentation metadata, then review again.", SwShCustomGiftPresentation.InvalidCode)); }
            var repair = migrate || damagedDefinitions || catalog.RoyalPools!.Any(pool => pool.Chances is null)
                || installedModule is { Current: false }
                || (installed?.Mode ?? "none") != catalog.Mode
                || installed is not null && SwShCustomGiftCatalogCodec.Serialize(installed) != SwShCustomGiftCatalogCodec.Serialize(catalog)
                || installed is not null && metadata.Source is null || presentationRepair;
            if (!repair && installedModule is not null && catalog.Mode != "none")
            {
                // A learnset edit can change the cards without changing catalog.json.
                try { repair = !Same(installedModule.Source, SwShCustomGiftModule.Write(catalog, game, moves)); }
                catch (Exception exception) when (SourceError(exception)) { repair = true; }
            }
            return new(main, module, migrate ? installedModule : null, slots, metadata, catalog, damagedDefinitions,
                installed?.Mode ?? "none", repair, giftMetadata, pokemonCatalog, moves, dependencies,
                project.Health.CanOpenEditableWorkflows && metadata.Target.Length > 0, presentation);
        }
        catch (Exception exception) when (SourceError(exception))
        { diagnostics.Add(Error("Custom gifts require readable original 1.3.2 sources and a compatible gift module and catalog.")); return null; }
    }

    private static SwShCustomGiftCatalog Normalize(SwShCustomGiftCatalog catalog, State state)
    {
        catalog = SwShCustomGiftCatalogOdds.WithChances(catalog);
        SwShCustomGiftCatalogCodec.Validate(catalog);
        // Keep the authored runtime fields when staging the saved catalog unchanged.
        if (state.Definitions.Source is not null && !state.DamagedDefinitions
            && SwShCustomGiftCatalogCodec.Serialize(SwShCustomGiftCatalogOdds.WithChances(state.Catalog))
                == SwShCustomGiftCatalogCodec.Serialize(catalog))
            return catalog;
        var metadata = state.Metadata;
        var pokemonCatalog = state.PokemonCatalog;
        SwShCustomGiftPokemon NormalizePokemon(SwShCustomGiftPokemon pokemon, bool active)
        {
            if (!active) return pokemon;
            if (!pokemonCatalog.Entries.Any(entry => entry.Identity.Species == pokemon.SpeciesId && entry.Identity.Form == pokemon.Form
                && entry.Capabilities.HasFlag(SwShPokemonCapability.Assignment)))
                throw new InvalidDataException("Every active gift Pokemon and form must have complete assignment and restoration resources.");
            var record = metadata.AbilityResolver.ResolvePersonalRecord(pokemon.SpeciesId, pokemon.Form)
                ?? throw new InvalidDataException("Every active gift Pokemon must be available in the project, including its form and restoration assets.");
            foreach (var (field, value) in new[] { ("species", pokemon.SpeciesId), ("heldItemId", pokemon.HeldItemId),
                ("ballItemId", pokemon.BallItemId), ("specialMoveId", pokemon.SpecialMoveId) })
            {
                var options = metadata.EditableFields.FirstOrDefault(candidate => candidate.Field == field)?.Options;
                if (options is null || options.Count == 0 || !options.Any(option => option.Value == value))
                    throw new InvalidDataException("Gift species, moves, balls, and held items must be available in the current project.");
            }
            var mask = 1 | (record.Ability2 != 0 ? 2 : 0) | (record.HiddenAbility != 0 ? 4 : 0);
            if (pokemon.Ability != 0 && (mask & 1 << (pokemon.Ability - 1)) == 0
                || pokemon.Gender == 1 && record.GenderRatio is 254 or 255
                || pokemon.Gender == 2 && record.GenderRatio is 0 or 255)
                throw new InvalidDataException("The selected ability slot or gender is unavailable for this Pokemon.");
            return pokemon with { GenderRatio = record.GenderRatio, AbilityMask = mask };
        }
        return catalog with
        {
            CodeGifts = catalog.CodeGifts.Select(gift => gift with { Pokemon = NormalizePokemon(gift.Pokemon, catalog.Mode == "mystery") }).ToArray(),
            RoyalPools = catalog.RoyalPools.Select(pool => pool with { Pokemon = pool.Pokemon.Select(pokemon => NormalizePokemon(pokemon, catalog.Mode == "royal")).ToArray() }).ToArray(),
        };
    }

    private SwShCustomGiftCatalog? ReadStaged(ProjectPaths paths, EditSession session,
        List<ValidationDiagnostic> diagnostics, out State? state)
    {
        state = null;
        try
        {
            if (session.PendingEdits.Count != 1) throw new InvalidDataException();
            var edit = session.PendingEdits[0];
            var catalog = SwShCustomGiftCatalogCodec.Deserialize(edit.NewValue!);
            state = Read(paths, diagnostics, proposed: catalog);
            RequireEditable(state, diagnostics);
            if (state is null || HasErrors(diagnostics)) return null;
            var expected = CreateEdit(catalog);
            if (edit.Domain != expected.Domain || edit.RecordId != expected.RecordId || edit.Field != expected.Field
                || edit.NewValue != expected.NewValue || edit.Summary != expected.Summary || !edit.Sources.SequenceEqual(expected.Sources)
                || catalog.NextClaimId < state.Catalog.NextClaimId) throw new InvalidDataException();
            return Normalize(catalog, state);
        }
        catch (Exception exception) when (SourceError(exception))
        { diagnostics.Add(Error("The staged gift catalog is invalid. Stage it again.", SessionCode)); return null; }
    }

    internal static SwShCustomGiftCatalog ReadDefinitions(byte[] bytes)
    {
        var catalog = DeserializeDefinitions(bytes);
        ValidateDefinitions(catalog);
        return catalog;
    }

    internal static SwShCustomGiftCatalog DeserializeDefinitions(byte[] bytes)
    {
        ReadOnlySpan<byte> json = bytes;
        if (json.StartsWith("\uFEFF"u8)) json = json[3..];
        return SwShCustomGiftCatalogCodec.Deserialize(new UTF8Encoding(false, true).GetString(json));
    }

    internal static void ValidateDefinitions(SwShCustomGiftCatalog catalog) =>
        SwShCustomGiftCatalogCodec.Validate(catalog, legacy: catalog.RoyalPools is not null
            && catalog.RoyalPools.All(pool => pool is not null && pool.Chances is null));

    private static Resource ResourceAt(ProjectPaths paths, string path, bool required = false)
    {
        var original = SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path);
        var target = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, path) ?? "";
        if (Directory.Exists(target)) throw new InvalidDataException();
        byte[]? ReadBounded(string? file)
        {
            if (file is null || !File.Exists(file)) return null;
            if (new FileInfo(file).Length > (path == "exefs/main" ? 64L * 1024 * 1024 : 2L * 1024 * 1024))
                throw new InvalidDataException();
            return File.ReadAllBytes(file);
        }
        var vanilla = ReadBounded(original);
        var output = ReadBounded(target);
        if (required && vanilla is null) throw new InvalidDataException();
        return new(path, vanilla, output, output ?? vanilla, target);
    }
    private static IEnumerable<ProjectFileReference> Sources(State state, ProjectPaths paths, bool presentation)
    {
        foreach (var source in state.Slots.Sources()) yield return source;
        foreach (var path in new[] { state.Main.Path, "exefs/main.npdm", state.Definitions.Path, SwShPokemonWorkflowService.PersonalDataPath,
            SwShGiftPokemonWorkflowService.GiftPokemonDataPath, SwShCustomGiftPresentation.MetadataPath,
            SwShPokemonLearnsetTable.LearnsetDataRelativePath }.Concat(state.Dependencies)
            .Concat(presentation ? SwShCustomGiftPresentation.Paths : []).Distinct(StringComparer.Ordinal))
        {
            var original = SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path);
            if (original is not null && File.Exists(original)) yield return new(ProjectFileLayer.Base, path);
            yield return new(ProjectFileLayer.Generated, path);
        }
    }
    private static IEnumerable<Output> Outputs(State state, SwShCustomGiftCatalog catalog, ProjectGame game)
    {
        if (state.LegacyModule is { } legacy)
            yield return new(legacy.Path, legacy.Target, legacy.Output, null);
        if (state.Module is { } module)
            yield return new(module.Path, module.Target, module.Output,
                catalog.Mode == "none" && !module.HasBase ? null : SwShCustomGiftModule.Write(catalog, game, state.Moves));
        var definitions = SwShCustomGiftCatalogCodec.Serialize(catalog);
        yield return new(state.Definitions.Path, state.Definitions.Target, state.Definitions.Output,
            !state.DamagedDefinitions && state.Definitions.Source is not null
                && definitions == SwShCustomGiftCatalogCodec.Serialize(state.Catalog)
                ? state.Definitions.Output : Encoding.UTF8.GetBytes(definitions));
        foreach (var output in state.Presentation.Prepare(catalog.Mode))
            yield return new(output.Path, output.Target, output.Before, output.After);
    }
    private static bool Prepare(State state, SwShCustomGiftCatalog catalog, List<ValidationDiagnostic> diagnostics)
    {
        if (state.Module is null && catalog.Mode != "none")
        {
            diagnostics.Add(Error(SwShCustomGiftSlots.NoFreeSlot, ModuleConflictCode));
            return false;
        }
        try { _ = state.Moves.Resolve(catalog); }
        catch (Exception exception) when (SourceError(exception))
        {
            diagnostics.Add(Error(exception is InvalidDataException ? exception.Message
                : "Check the gift Pokemon's learnset or choose a special move.", MovesCode));
            return false;
        }
        try { _ = state.Presentation.Prepare(catalog.Mode); return true; }
        catch (Exception exception) when (SourceError(exception))
        { diagnostics.Add(Error("Royal Gift presentation could not be prepared. Restore its menu text, title archives, and presentation metadata, then review again.", SwShCustomGiftPresentation.InvalidCode)); return false; }
    }
    private static PendingEdit CreateEdit(SwShCustomGiftCatalog catalog)
    {
        var json = SwShCustomGiftCatalogCodec.Serialize(catalog);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        return new(Domain, "Stage custom gift catalog.", [new(ProjectFileLayer.Pending, $"pending/custom-gifts/catalog/{hash}")], "custom-gifts", "catalog", json);
    }
    private static SwShCustomGiftWorkflow Workflow(State? state, IReadOnlyList<ValidationDiagnostic> diagnostics)
    {
        var catalog = state?.Catalog;
        if (state is { Definitions.Source: null, InstalledMode: "none" }
            && diagnostics.Any(diagnostic => diagnostic.Code == ModuleConflictCode))
            catalog = null;
        return new(state?.CanEdit == true && !HasErrors(diagnostics), state?.InstalledMode ?? "none", state?.NeedsRepair == true,
            catalog, state?.Metadata.EditableFields ?? [], diagnostics);
    }
    private static void RequireEditable(State? state, List<ValidationDiagnostic> diagnostics)
    { if (state is not null && !state.CanEdit) diagnostics.Add(Error("Configure an editable Output Root before staging custom gifts.")); }
    private static bool SourceError(Exception exception) => exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException
        or OverflowException or JsonException or KM.Core.Output.OutputCoordinatorException;
    private static bool HasErrors(IEnumerable<ValidationDiagnostic> diagnostics) => diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    private static ValidationDiagnostic Error(string message, string code = SourceCode) =>
        new(DiagnosticSeverity.Error, message, File: code switch
        {
            SwShCustomGiftPresentation.InvalidCode => SwShCustomGiftPresentation.MetadataPath,
            ModuleConflictCode => "exefs",
            MovesCode => SwShPokemonLearnsetTable.LearnsetDataRelativePath,
            _ => SwShCustomGiftModule.CatalogPath,
        }, Domain: Domain, Field: "catalog") { Code = code };
    private static bool Same(byte[]? left, byte[]? right) => left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);
    private static ApplyResult Result(ChangePlan plan, IReadOnlyList<ProjectFileReference> written, IReadOnlyList<ValidationDiagnostic> diagnostics)
    { var id = Guid.NewGuid().ToString("N"); var now = DateTimeOffset.UtcNow; return new(id, now, written, new WriteManifest(id, now, plan.Writes), diagnostics); }
    private sealed record Resource(string Path, byte[]? Vanilla, byte[]? Output, byte[]? Source, string Target);
    private sealed record Output(string Path, string Target, byte[]? Before, byte[]? After);
    private sealed record State(Resource Main, SwShCustomGiftSlots.Slot? Module, SwShCustomGiftSlots.Slot? LegacyModule, SwShCustomGiftSlots Slots,
        Resource Definitions, SwShCustomGiftCatalog Catalog, bool DamagedDefinitions, string InstalledMode, bool NeedsRepair,
        SwShGiftPokemonWorkflow Metadata, SwShEffectivePokemonCatalog PokemonCatalog, SwShCustomGiftMoves Moves,
        IReadOnlyList<string> Dependencies, bool CanEdit, SwShCustomGiftPresentation Presentation);
}
