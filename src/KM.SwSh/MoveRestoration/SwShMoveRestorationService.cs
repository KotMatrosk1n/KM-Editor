// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using KM.Core.Diagnostics;
using KM.Core.Editing;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.SwSh.Editing;
using KM.SwSh.ExeFs;
using KM.SwSh.Items;
using KM.SwSh.HyperTraining;
using KM.SwSh.Workflows;
using KM.SwSh.YComm;
using Failure = KM.SwSh.MoveRestoration.SwShMoveRestorationFailure;
using static KM.SwSh.MoveRestoration.SwShMoveRestoration;

namespace KM.SwSh.MoveRestoration;

public sealed record SwShMoveRestorationRow(int Id, string Name, string Description, string Animation, bool Installed,
    int SaveReferences, bool AnimationUpdate = false);
public sealed record SwShMoveRestorationWorkflow(bool CanEdit, ProjectGame? DetectedGame, IReadOnlyList<SwShMoveRestorationRow> Moves,
    string SaveStatus, IReadOnlyList<ValidationDiagnostic> Diagnostics)
{
    public IReadOnlyList<UnavailableMove> Unavailable { get; init; } = [];
}
public sealed record UnavailableMove(int Id, string Name, string Reason);
public sealed record SwShMoveRestorationResult(SwShMoveRestorationWorkflow Workflow, EditSession Session,
    IReadOnlyList<ValidationDiagnostic> Diagnostics);

public sealed partial class SwShMoveRestorationService(ProjectWorkspaceService? workspace = null)
{
    public const string Domain = "workflow.moveRestoration";
    private const string Field = "enabled";
    private const string Code = "KM-SWSH-MOVE-RESTORATION-";
    private const string SourceCode = Code + "SOURCE-INVALID";
    private const string SessionCode = Code + "SESSION-INVALID";
    private const string StaleCode = Code + "PLAN-STALE";
    private const string ApplyCode = Code + "APPLY-FAILED";
    private const string Main = "exefs/main";
    private readonly ProjectWorkspaceService workspace = workspace ?? new ProjectWorkspaceService();

    public SwShWorkflowSummary CreateSummary(OpenedProject project)
    {
        var available = ProjectGameMetadata.IsSwordShield(project.Paths.SelectedGame) && project.Health.CanOpenReadOnlyWorkflows;
        return new(SwShWorkflowIds.MoveRestoration, "Restore Missing Moves",
            "Restore disabled moves with battle animations and localized descriptions.",
            !available ? SwShWorkflowAvailability.Disabled
                : project.Health.CanOpenEditableWorkflows ? SwShWorkflowAvailability.Available
                : SwShWorkflowAvailability.ReadOnly,
            available ? [] : [Error(SourceCode, "Check the configured Sword or Shield sources.")]);
    }

    public SwShMoveRestorationWorkflow Load(ProjectPaths paths) => Read(paths).Workflow;

    public SwShMoveRestorationResult Stage(ProjectPaths paths, IReadOnlyList<int> enabledIds, EditSession? session,
        bool confirmRemovalWithoutSave = false, Func<IReadOnlyCollection<int>, Dictionary<int, string>>? prepare = null)
    {
        var current = session ?? EditSession.Start();
        if (enabledIds is null || enabledIds.Count > SwShMoveRestoration.Moves.Length || enabledIds.Distinct().Count() != enabledIds.Count
            || enabledIds.Any(id => !SwShMoveRestoration.Moves.Any(move => move.Id == id)))
            return new(Load(paths), current, [InvalidSession("invalidSelections")]);
        var requested = SwShMoveRestoration.Moves.ToDictionary(move => move.Id, move => enabledIds.Contains(move.Id));
        var packages = new Dictionary<int, string>();
        var state = Read(paths, requested, confirmRemovalWithoutSave, packages, prepare);
        var diagnostics = RequireEditable(state);
        if (!HasErrors(diagnostics))
        {
            var edits = state.Workflow.Moves.Where(row => row.Installed != requested[row.Id])
                .Select(row => CreateEdit(row.Id, requested[row.Id], state.Workflow.SaveStatus == "missing" && confirmRemovalWithoutSave,
                    packages.GetValueOrDefault(row.Id)));
            // Preserve explicit integrity repairs unless the move is being removed.
            var retained = current.PendingEdits.Where(edit => edit.Domain != Domain || edit.Field == "animation" &&
                int.TryParse(edit.RecordId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && requested.GetValueOrDefault(id));
            current = current with { PendingEdits = [.. retained, .. edits] };
        }
        return new(state.Workflow, current, diagnostics);
    }

    private static PendingEdit CreateEdit(int id, bool enable, bool confirmed, string? hash)
    {
        var record = id.ToString(CultureInfo.InvariantCulture);
        var suffix = hash == null ? "" : "/" + hash;
        var value = enable ? "true" : confirmed ? "confirmed" : "false";
        return new(Domain, enable ? $"Restore move {record}." : $"Remove restored move {record}.",
            [new(ProjectFileLayer.Pending, $"pending/moveRestoration/{record}/{value}{suffix}")], record, Field, value);
    }

    private static ValidationDiagnostic InvalidSession(string reason = "invalidSession", int id = 0) =>
        Error(SessionCode, "Stage the move selection again.", field: Failure.Field("selection", reason, id));

    public SwShEditSessionValidation Validate(ProjectPaths paths, EditSession session)
    {
        var diagnostics = Plan(paths, session, out _).Diagnostics;
        return new(session, !HasErrors(diagnostics), diagnostics);
    }

    public ChangePlan CreateChangePlan(ProjectPaths paths, EditSession session) => Plan(paths, session, out _);

    private ChangePlan Plan(ProjectPaths paths, EditSession session, out List<Change> outputs,
        Dictionary<int, SwShMovePackage>? cache = null)
    {
        outputs = [];
        var requested = new Dictionary<int, bool>();
        var updating = new HashSet<int>();
        var packages = new Dictionary<int, string>();
        var confirmed = session.PendingEdits.Any(edit => edit.NewValue == "confirmed");
        foreach (var edit in session.PendingEdits)
        {
            var update = edit.Field == "animation";
            if (!int.TryParse(edit.RecordId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || !SwShMoveRestoration.Moves.Any(move => move.Id == id) || !requested.TryAdd(id, update || edit.NewValue == "true"))
                return new(session.Id, [], [InvalidSession()]);
            if (update) updating.Add(id);
            else if (requested[id] && SourceFor(id) is not null)
            {
                var hash = edit.Sources.FirstOrDefault()?.RelativePath?.Split('/').LastOrDefault();
                if (hash is not { Length: 64 } || !hash.All(char.IsAsciiHexDigitLower))
                    return new(session.Id, [], [InvalidSession("invalidArtifact", id)]);
                packages.Add(id, hash);
            }
            var expected = update ? CreateAnimationEdit(id) : CreateEdit(id, requested[id], confirmed, packages.GetValueOrDefault(id));
            if (edit.Domain != Domain || edit.Field != expected.Field || edit.RecordId != expected.RecordId || edit.NewValue != expected.NewValue
                || edit.Summary != expected.Summary || !edit.Sources.SequenceEqual(expected.Sources))
                return new(session.Id, [], [InvalidSession("invalidSession", id)]);
        }
        if (requested.Count == 0) return new(session.Id, [], [InvalidSession()]);
        var state = Read(paths, requested, confirmed, packages, cache: cache, updating: updating);
        var diagnostics = RequireEditable(state);
        if (HasErrors(diagnostics)) return new(session.Id, [], diagnostics);
        if (state.Workflow.Moves.FirstOrDefault(row => requested.TryGetValue(row.Id, out var enabled) &&
            (updating.Contains(row.Id) ? !row.Installed || !row.AnimationUpdate : enabled == row.Installed)) is { } stale)
            return new(session.Id, [], [Error(StaleCode, "The installed moves changed. Refresh and stage again.",
                field: Failure.Field("review", "installationChanged", stale.Id))]);
        var writes = new List<PlannedFileWrite>();
        var description = string.Join(" ", session.PendingEdits.Select(edit => edit.Summary));
        foreach (var change in state.Changes)
        {
            var file = change.File;
            // Bind every pending artifact and shared input once to the review.
            // Repeating all digests for every particle makes a full selection
            // exceed the review text limit and obscures the individual files.
            ProjectFileReference[] inputs = writes.Count == 0
                ? [.. state.Sources, .. session.PendingEdits.SelectMany(edit => edit.Sources)]
                : [.. state.Sources.Where(source => source.RelativePath == file.Path)];
            writes.Add(new(file.Path, inputs, file.Layered, writes.Count == 0 ? description :
                change.Bytes is null ? "Remove move restoration file." : "Update move restoration file.")
            {
                DeletesOutput = change.Bytes is null
            });
            outputs.Add(change);
        }
        return SwShChangePlanSourceGuard.Capture(paths, new(session.Id, writes, diagnostics));
    }

    public ApplyResult ApplyChangePlan(ProjectPaths paths, EditSession session, ChangePlan reviewedPlan)
    {
        try
        {
            var cache = new Dictionary<int, SwShMovePackage>();
            var plan = Plan(paths, session, out _, cache);
            var diagnostics = plan.Diagnostics.ToList();
            if (!ChangePlanReview.Matches(reviewedPlan, plan)) diagnostics.Add(Error(StaleCode, "The move restoration plan changed. Review it again.",
                field: Failure.Field("apply", "planChanged")));
            diagnostics.AddRange(SwShChangePlanSourceGuard.Validate(paths, reviewedPlan));
            if (HasErrors(diagnostics)) return Result(plan, [], diagnostics);
            if (!SwShChangePlanSourceGuard.TryAcquireApplyScope(paths, plan, out var scope, out var failures)) return Result(plan, [], failures);
            using var verified = scope!;
            if (!verified.TryPrepareSnapshotPlan(Plan(verified.ApplyPaths, session, out var outputs, cache), out var prepared))
                return Result(plan, [], [.. prepared.Diagnostics, Error(StaleCode, "Move restoration sources changed. Review again.",
                    field: Failure.Field("apply", "sourceChanged"))]);
            foreach (var (file, bytes) in outputs)
            {
                var target = file.Target!;
                if (bytes is null) File.Delete(target);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, bytes);
                    if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Move restoration output did not round trip.");
                }
            }
            return verified.Commit(Result(prepared, outputs.Select(output =>
                new ProjectFileReference(ProjectFileLayer.Generated, output.File.Path)).ToArray(), prepared.Diagnostics));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return Result(reviewedPlan, [], [Error(ApplyCode, "Move restoration output could not be applied. Check the sources and output, then review again.",
                field: Failure.Describe(exception, "apply"))]);
        }
        finally { workspace.ClearMemoryCache(); }
    }


    private sealed record Input(string Path, string? Target, byte[]? Vanilla, byte[]? Source, bool Layered)
    {
        public byte[] Required => Source ?? throw new InvalidDataException();
    }
    private sealed record Change(Input File, byte[]? Bytes);
    private sealed record State(SwShMoveRestorationWorkflow Workflow, List<Change> Changes, List<ProjectFileReference> Sources);
    // Only restore what the editor actually added. Never derive a path from this file.
    private sealed record Installation(int Version, int Id, bool PreviouslyEnabled, bool AddedMove, bool AddedAnimation, string AnimationHash,
        bool AddedHook, Dictionary<string, string> Descriptions, string[] AssetHashes,
        string? RecordHash, IReadOnlyDictionary<string, string>? Names, string? TurnAnimationHash = null);

    private static readonly JsonSerializerOptions MetadataOptions = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    internal static string Metadata(int id) => $"romfs/bin/km-editor/moves/{id:D3}.json";

    private State Read(ProjectPaths paths, Dictionary<int, bool>? requested = null, bool confirmed = false,
        Dictionary<int, string>? packages = null, Func<IReadOnlyCollection<int>, Dictionary<int, string>>? prepare = null,
        Dictionary<int, SwShMovePackage>? cache = null, HashSet<int>? updating = null)
    {
        var sources = new List<ProjectFileReference>();
        var files = new Dictionary<string, Input>(StringComparer.OrdinalIgnoreCase);
        var changes = new List<Change>();
        var rows = new List<SwShMoveRestorationRow>();
        var diagnostics = new List<ValidationDiagnostic>();
        string? reading = null;
        var step = "project";
        var activeId = 0;

        Input FileAt(string path)
        {
            reading = path;
            if (files.TryGetValue(path, out var cached)) return cached;
            var original = SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path);
            var target = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, path);
            if (Directory.Exists(target)) throw new InvalidDataException();
            var layered = File.Exists(target);
            if (original is not null) sources.Add(new(ProjectFileLayer.Base, path));
            if (layered) sources.Add(new(ProjectFileLayer.Layered, path));
            var vanilla = original is null ? null : File.ReadAllBytes(original);
            return files[path] = new(path, target, vanilla, layered ? File.ReadAllBytes(target!) : vanilla, layered);
        }

        void Update(string path, byte[]? bytes)
        {
            var file = FileAt(path);
            if (bytes is not null && bytes.AsSpan().SequenceEqual(file.Source)) return;
            if (bytes is null && !file.Layered) return;
            changes.Add(new(file, bytes is not null && bytes.AsSpan().SequenceEqual(file.Vanilla) ? null : bytes));
        }

        try
        {
            var project = workspace.Open(paths);
            if (!ProjectGameMetadata.IsSwordShield(paths.SelectedGame) || !project.Health.CanOpenReadOnlyWorkflows)
                return new(new(false, paths.SelectedGame, [], "missing", [Error(SourceCode, "Check the configured Sword or Shield sources.",
                    field: Failure.Field(step, "invalidProject"))]), [], []);
            var game = paths.SelectedGame!.Value;
            step = "baseText";
            var language = SwShGameTextLanguage.Resolve(paths);
            var names = SwShGameTextFile.Parse(FileAt(SwShGameTextLanguage.CommonMessagePath(language, "wazaname.dat")).Required).Lines;
            var info = FileAt(SwShGameTextLanguage.CommonMessagePath(language, "wazainfo.dat"));
            var originalInfo = SwShGameTextFile.Parse(info.Vanilla ?? throw new InvalidDataException()).Lines;
            var currentInfo = info.Layered ? SwShGameTextFile.Parse(info.Required).Lines : originalInfo;
            var descriptionsForLanguage = SwShMoveDescriptions.For(language);
            step = "save";
            var save = SwShMoveSaveCheck.Read(paths);
            var installs = new Dictionary<int, Installation>();
            var adding = new HashSet<int>();
            var removing = new HashSet<int>();
            foreach (var (id, _) in SwShMoveRestoration.Moves)
            {
                activeId = id;
                step = "metadata";
                var marker = FileAt(Metadata(id));
                if (marker.Vanilla is not null) throw new InvalidDataException();
                var installed = marker.Source is not null;
                var animationUpdate = false;
                if (installed)
                {
                    var entry = JsonSerializer.Deserialize<Installation>(marker.Required, MetadataOptions);
                    if (entry is not { Version: 3, Descriptions: not null, AssetHashes: not null } || entry.Id != id || (id != 301 && entry.AddedHook)
                        || (id is 13 or 128) != (entry.TurnAnimationHash is not null)
                        || (id > LastOriginalId && (entry.RecordHash is null || entry.Names is null ||
                            SwShGameTextLanguage.SupportedMessageLanguages.Any(key =>
                                string.IsNullOrEmpty(entry.Names.GetValueOrDefault(key)) || string.IsNullOrEmpty(entry.Descriptions.GetValueOrDefault(key)))))
                        || entry.Descriptions.Keys.Any(key => !SwShGameTextLanguage.SupportedMessageLanguages.Contains(key))
                        || (SourceFor(id) is null ? entry.AssetHashes.Length != 0 : entry.AssetHashes.Length is < 2 or > 513))
                        throw new InvalidDataException();
                    installs.Add(id, entry);
                    step = "installedRecord";
                    var record = ParseMove(id, FileAt(MovePath(id)).Required).Record;
                    if (!record.CanUseMove)
                        diagnostics.Add(Error(Code + "CONFLICT", $"Restored move {id} was disabled outside this editor.",
                            MovePath(id), Failure.Field(step, "disabledExternally", id)));
                    step = "installedAnimation";
                    animationUpdate = CheckAnimation(entry, record.Core.Category, FileAt, diagnostics,
                        updating?.Contains(id) == true ? Update : null);
                    step = "installedAssets";
                    for (var index = 0; index < entry.AssetHashes.Length; index++)
                    {
                        var asset = FileAt(SwShMovePackage.PathFor(id, index + 1));
                        if (!asset.Layered || Convert.ToHexString(SHA256.HashData(asset.Required)) != entry.AssetHashes[index])
                            diagnostics.Add(Error(Code + "CONFLICT", $"An effect or sound for move {id} changed. Check its output before continuing.",
                                asset.Path, Failure.Field(step, index == 0 ? "soundChanged" : "effectChanged", id)));
                    }
                }
                step = "baseText";
                var references = save.Counts.GetValueOrDefault(id);
                if (id > LastOriginalId && !installed)
                    rows.Add(new(id, CatalogName(id, language), descriptionsForLanguage.GetValueOrDefault(id) ?? "", SourceLabel(id), false, references));
                else
                {
                    if (names.Count <= id || currentInfo.Count <= id || (id <= LastOriginalId && originalInfo.Count <= id))
                        throw new InvalidDataException();
                    var description = installed || currentInfo[id].Text != originalInfo[id].Text
                        ? currentInfo[id].Text : descriptionsForLanguage.GetValueOrDefault(id) ?? "";
                    rows.Add(new(id, names[id].Text, description, SourceLabel(id), installed, references, animationUpdate));
                }
                if (requested is null || !requested.TryGetValue(id, out var enable) || installed == enable) continue;
                if (enable) adding.Add(id);
                else
                {
                    removing.Add(id);
                    if (references > 0)
                        diagnostics.Add(Error(Code + "IN-USE", $"Move {id} occurs in the moves or relearn data of {references} saved Pokemon.",
                            MovePath(id), Failure.Field("save", "saveReference", id)));
                }
            }
            activeId = 0;
            if (removing.Count > 0 && (save.Status == "invalid" || (save.Status == "missing" && !confirmed)))
                diagnostics.Add(Error(Code + "SAVE", "Check a matching save before removal or confirm removal with no save selected.",
                    field: Failure.Field("save", save.Status == "invalid" ? "invalidSave" : "confirmationRequired",
                        removing.Count == 1 ? removing.Single() : 0)));

            State ResultState()
            {
                var unavailable = new List<UnavailableMove>();
                foreach (int id in SwShMoveRestoration.Unavailable)
                {
                    var reason = id switch
                    {
                        117 => "projectile",
                        216 => "audio",
                        863 => "revive",
                        _ => "assets"
                    };
                    var name = id <= LastOriginalId && id < names.Count ? names[id].Text : CatalogName(id, language);
                    unavailable.Add(new(id, name, reason));
                }
                return new(new(project.Health.CanOpenEditableWorkflows && !HasErrors(diagnostics),
                    game, rows, save.Status, diagnostics) { Unavailable = unavailable }, changes, sources);
            }

            if (HasErrors(diagnostics)) return ResultState();
            var disabling = removing.Where(id => !installs[id].PreviouslyEnabled).ToHashSet();
            if (disabling.Count > 0)
            {
                step = "references";
                // A receiver can remain active even if its editable catalog is missing.
                foreach (var receiver in new CustomGifts.SwShCustomGiftSlots(paths, game).Receivers)
                {
                    FileAt(receiver.Path);
                    // The installed receiver retains level up moves until its next update.
                    foreach (var id in SwShMoveReferences.GiftMoves(receiver.Catalog!).Concat(receiver.Moves.SelectMany(row => row)))
                        if (disabling.Remove(id))
                            diagnostics.Add(Error(Code + "IN-USE", $"Move {id} is assigned to a custom gift. Remove the assignment first.",
                                receiver.Path, Failure.Field(step, "giftReference", id)));
                }
                // Ignore dormant references already present in the unmodified game.
                foreach (var entry in project.FileGraph.Entries.Where(e => e.LayeredFile is not null))
                {
                    var reader = SwShMoveReferences.Reader(entry.RelativePath);
                    if (reader is null) continue;
                    var file = FileAt(entry.RelativePath);
                    IEnumerable<(int Row, int Id)> References(byte[] data) =>
                        reader(data).SelectMany((moves, row) => moves.Where(disabling.Contains).Select(id => (row, id)));
                    var original = file.Vanilla is null ? [] : References(file.Vanilla);
                    foreach (var (row, id) in References(file.Required).Except(original))
                    {
                        if (!disabling.Remove(id)) continue;
                        diagnostics.Add(Error(Code + "IN-USE",
                            $"Move {id} is assigned in {entry.RelativePath} (row {row}). Remove the assignment first.",
                            entry.RelativePath, Failure.Field(step, "projectReference", id)));
                    }
                    if (disabling.Count == 0) break;
                }
                if (HasErrors(diagnostics)) return ResultState();
            }
            step = "moveTable";
            var hook = (Expanded: false, IceBall: false);
            var expanded = installs.Keys.Any(RequiresExpansion);
            var expand = adding.Any(RequiresExpansion);
            var shrink = expanded && !expand && !installs.Keys.Except(removing).Any(RequiresExpansion);
            if (installs.ContainsKey(301) || adding.Contains(301) || expanded || expand)
            {
                hook = SwShMoveTablePatcher.Read(FileAt(Main).Required, game);
                if (installs.ContainsKey(301) && !hook.IceBall) throw new InvalidDataException();
                if (expanded != hook.Expanded && (expand || expanded))
                    throw new InvalidDataException("Unexpected move table expansion.");
                var patch = FileAt(SwShYCommIpsPatcher.RelativePath(game));
                if (patch.Layered) SwShYCommIpsPatcher.Read(patch.Required, game, SwShMoveTablePatcher.CheckOverlap);
            }
            if (adding.Count + removing.Count == 0) return ResultState();

            byte[]? ReadBase(string path) => FileAt(path).Vanilla;
            if (expand || removing.Any(RequiresExpansion))
            {
                var conflict = CheckExtension(expanded, installs, removing, FileAt, ReadBase);
                if (conflict != null)
                {
                    var edited = removing.FirstOrDefault(id => id > LastOriginalId && MovePath(id) == conflict);
                    var slot = SwShMoveRestoration.Moves.FirstOrDefault(move => move.Id > LastOriginalId && MovePath(move.Id) == conflict);
                    diagnostics.Add(Error(Code + "CONFLICT", edited != 0
                        ? $"Move {edited} has edits in Moves. Restore its original values before removing it."
                        : "A move table slot or announcement has been changed outside Restore Missing Moves. Preserve those edits before continuing.",
                        conflict, Failure.Field(step, edited != 0 ? "editedMove" : conflict == SwShMoveAnnouncementTable.Path
                            ? "announcementChanged" : "occupiedSlot", slot.Id)));
                    return ResultState();
                }
            }
            cache ??= [];
            var imports = adding.Where(id => SourceFor(id) is not null).Order().ToArray();
            if (imports.Length > 0)
            {
                step = "source";
                if (packages == null) throw new InvalidDataException();
                try
                {
                    if (prepare != null)
                        foreach (var (id, hash) in prepare(imports)) packages.Add(id, hash);
                    foreach (var id in imports)
                    {
                        activeId = id;
                        step = "loadPackage";
                        if (!packages.TryGetValue(id, out var hash))
                            throw new InvalidDataException($"Select the {SourceLabel(id)} RomFS folder for move {id}.");
                        if (!cache.ContainsKey(id)) cache.Add(id, SwShMovePackage.Load(paths, id, hash));
                        for (var index = 0; index < cache[id].Assets.Length; index++)
                        {
                            var target = FileAt(SwShMovePackage.PathFor(id, index));
                            if (target.Layered)
                            {
                                var reason = index switch { 0 => "customAnimation", 1 => "customSound", _ => "customEffect" };
                                diagnostics.Add(Error(Code + "CONFLICT", $"Move {id} already has a custom effect or sound.",
                                    target.Path, Failure.Field("overlay", reason, id)));
                                return ResultState();
                            }
                        }
                    }
                }
                catch (Exception ex) when (IsFileError(ex) || ex is InvalidOperationException or FormatException)
                {
                    diagnostics.Add(Error(Code + "DONOR", ex is InvalidDataException && ex.Message.StartsWith("Select the ", StringComparison.Ordinal)
                        ? ex.Message : "Check the move source folders and required support files, then stage again.",
                        field: Failure.Describe(ex, step, activeId)));
                    return ResultState();
                }
            }
            step = "overlay";
            foreach (var id in adding.Where(id => id is 13 or 128))
            {
                activeId = id;
                if (FileAt(AuxiliaryPath(id)).Source is null) continue;
                diagnostics.Add(Error(Code + "CONFLICT", $"Move {id} already has a custom additional animation.",
                    AuxiliaryPath(id), Failure.Field(step, "customAdditionalAnimation", id)));
                return ResultState();
            }
            activeId = 0;
            var overlay = Prepare(game, adding, expand, ReadBase, path => FileAt(path).Source, cache);
            // Use the actual timing of a stock move from the same snapshot. This
            // also covers installing the patch with battle sequences disabled.
            var doubled = adding.Count != 0 && FileAt(SequencePath(1)) is { Layered: true, Vanilla: { } vanilla } reference
                && reference.Required.AsSpan().SequenceEqual(AtDoubleRate(vanilla));
            foreach (var (path, bytes) in overlay)
                if (path != Main && !path.EndsWith(".dat", StringComparison.Ordinal))
                    Update(path, doubled && path.EndsWith(".bseq", StringComparison.Ordinal) ? AtDoubleRate(bytes) : bytes);

            step = "mergeText";
            var descriptions = MergeMoveText(adding, removing, shrink, installs, overlay, FileAt, ReadBase, Update);
            step = "moveTable";
            var dropIceBall = removing.Contains(301) && installs[301].AddedHook;
            if (shrink || dropIceBall || overlay.ContainsKey(Main))
            {
                var main = FileAt(Main);
                var patched = overlay.TryGetValue(Main, out var modified) ? modified : main.Required;
                if (shrink || dropIceBall)
                    patched = SwShMoveTablePatcher.Configure(patched, game, expand || (hook.Expanded && !shrink),
                        adding.Contains(301) || (hook.IceBall && !dropIceBall));
                Update(Main, SwShExeFsMainComparison.IsSemanticallyEquivalentToBase(patched, main.Vanilla!) ? main.Vanilla : patched);
            }
            if (shrink)
            {
                for (var id = LastOriginalId + 1; id <= LastId; id++)
                    Update(MovePath(id), null);
                Update(SwShMoveAnnouncementTable.Path, null);
            }

            step = "install";
            foreach (var id in adding.Order())
            {
                activeId = id;
                var sequence = FileAt(SequencePath(id));
                if (sequence.Vanilla is not null) throw new InvalidDataException();
                var hash = Convert.ToHexString(SHA256.HashData(sequence.Source ?? overlay[sequence.Path]));
                var enabled = id <= LastOriginalId && ParseMove(id, FileAt(MovePath(id)).Required).Record.CanUseMove;
                Update(Metadata(id), JsonSerializer.SerializeToUtf8Bytes(new Installation(3, id, enabled, !FileAt(MovePath(id)).Layered, !sequence.Layered,
                    hash, id == 301 && !hook.IceBall, descriptions[id],
                    cache.TryGetValue(id, out var package)
                        ? package.Assets.Skip(1).Select(bytes => Convert.ToHexString(SHA256.HashData(bytes))).ToArray() : [],
                    package?.Record is { } record ? Convert.ToHexString(SHA256.HashData(record)) : null, package?.Names,
                    id is 13 or 128 ? Convert.ToHexString(SHA256.HashData(overlay[AuxiliaryPath(id)])) : null)));
            }
            step = "remove";
            foreach (var id in removing.Order())
            {
                activeId = id;
                var entry = installs[id];
                if (id > LastOriginalId)
                {
                    if (!shrink) Update(MovePath(id), Placeholder(BaseTemplate(ReadBase), id));
                }
                else if (!entry.PreviouslyEnabled || id == 171)
                {
                    var file = FileAt(MovePath(id));
                    var original = ParseMove(id, file.Vanilla ?? throw new InvalidDataException());
                    var installed = original.WriteEdited(EnableRestoration(original.Record));
                    var move = ParseMove(id, file.Required);
                    Update(file.Path, entry.AddedMove && file.Required.AsSpan().SequenceEqual(installed)
                        ? null : move.WriteEdited(RemoveRestoration(move.Record, entry.PreviouslyEnabled)));
                }
                if (entry.AddedAnimation) Update(SequencePath(id), null);
                if (id is 13 or 128) Update(AuxiliaryPath(id), null);
                for (var index = 1; index <= entry.AssetHashes.Length; index++)
                    Update(SwShMovePackage.PathFor(id, index), null);
                Update(Metadata(id), null);
            }
            return ResultState();
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return new(new(false, paths.SelectedGame, rows, "invalid",
                [Error(SourceCode, "A move file is missing, modified or incompatible. Check the listed source and output.",
                    reading, Failure.Describe(exception, step, activeId))]), [], []);
        }
    }

    private static bool IsFileError(Exception exception) =>
        exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException or JsonException;

    private static List<ValidationDiagnostic> RequireEditable(State state)
    {
        var diagnostics = state.Workflow.Diagnostics.ToList();
        if (!state.Workflow.CanEdit && !HasErrors(diagnostics))
            diagnostics.Add(Error(SourceCode, "Restoring moves requires an editable output.", field: Failure.Field("project", "readOnly")));
        return diagnostics;
    }

    private static ValidationDiagnostic Error(string code, string message, string? path = null, string field = Field) =>
        new(DiagnosticSeverity.Error, message, File: path, Domain: Domain, Field: field) { Code = code };
    private static bool HasErrors(IEnumerable<ValidationDiagnostic> diagnostics) => diagnostics.Any(item => item.Severity == DiagnosticSeverity.Error);
    private static ApplyResult Result(ChangePlan plan, IReadOnlyList<ProjectFileReference> written, IReadOnlyList<ValidationDiagnostic> diagnostics)
    {
        var id = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        return new(id, now, written, new WriteManifest(id, now, plan.Writes), diagnostics);
    }
}
