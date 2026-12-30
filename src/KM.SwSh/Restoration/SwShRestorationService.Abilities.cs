// SPDX-License-Identifier: GPL-3.0-only
using KM.Core.Projects;
using KM.Core.Files;
using KM.Formats.SwSh;
using KM.SwSh.CustomGifts;
using KM.SwSh.HyperTraining;
using KM.SwSh.Pokemon;
using System.Globalization;
using System.Text.Json;

namespace KM.SwSh.Restoration;

public sealed partial class SwShRestorationService
{
    public static bool IsAbilityRuntimeDependency(ProjectFileReference source) =>
        source.Layer == ProjectFileLayer.Generated
        && (source.RelativePath.StartsWith("exefs/subsdk", StringComparison.Ordinal)
            || source.RelativePath is SwShCustomGiftModule.CatalogPath or SwShCustomGiftPresentation.MetadataPath);

    private static IReadOnlyList<SwShRestorationContribution> RetainSharedText(
        IReadOnlyList<SwShRestorationContribution> contributions,
        IReadOnlySet<(string Path, SwShRestorationWriter Writer, string Key)> shared,
        SwShRestorationOwnership owned, Func<string, byte[]?> readEffective) => contributions.Select(item =>
    {
        if (item.Writer is not (SwShRestorationWriter.AbilityText or SwShRestorationWriter.SpeciesText)
            || !shared.Contains((item.Path, item.Writer, item.Key)) || !owned.Contains(item.Path)) return item;
        if (item.Writer == SwShRestorationWriter.SpeciesText)
            return SwShRestorationComposer.Compose([item], readEffective, false, captureOnly: true)
                .RetainedCustomizations.SingleOrDefault() ?? item;
        var bytes = readEffective(item.Path);
        if (bytes is null) return item;
        var table = SwShGameTextFile.Parse(bytes, 512);
        if (!int.TryParse(item.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || id < SwShRestorationAbilities.NativeTextCount || id >= table.Lines.Count
            || string.IsNullOrWhiteSpace(table.Lines[id].Text)) return item;
        var text = JsonSerializer.Deserialize<SwShRestoredAbilityText>(item.After)
            ?? throw new InvalidDataException("Restored ability text is missing.");
        // An existing owner may use localized donor text or a user edit while
        // another donor only supplies English. Keep the shared effective line.
        return item with { After = JsonSerializer.SerializeToUtf8Bytes(text with { Line = table.Lines[id] }) };
    }).ToArray();

    private static void AddAbilitySupport(ProjectPaths paths, SwShRestorationState state,
        IDictionary<string, byte[]?> outputs, ISet<ProjectFileReference> sources, SwShRestorationOwnership owned)
    {
        var wanted = false;
        var requiredAbilities = new HashSet<int>();
        var enabled = SwShRestorationDependencies.Enabled(state).ToArray();
        if (enabled.Length != 0)
        {
            var personal = outputs.TryGetValue(SwShRestorationComposer.PersonalPath, out var pending) && pending is not null
                ? pending : SwShEffectivePokemonCatalog.Read(paths, SwShRestorationComposer.PersonalPath, sources: sources);
            foreach (var identity in enabled)
            {
                var row = SwShRestorationForms.PersonalRow(identity) * SwShPersonalTable.RecordSize;
                if (row < 0 || row > personal.Length - SwShPersonalTable.RecordSize)
                    throw new InvalidDataException("The restored ability's personal row is missing.");
                for (var i = 0; i < 3; ++i)
                {
                    var ability = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(personal.AsSpan(row + 24 + i * 2));
                    if (ability <= 267) continue;
                    if (!SwShRestorationAbilities.HasHandler(ability) || !SwShRestorationAbilities.IsAbilityFor(identity, ability))
                        throw new InvalidDataException("This restored source ability requires another native handler.");
                    wanted = true;
                    requiredAbilities.Add(ability);
                }
            }
        }
        const string relative = SwShRestorationAbilityRuntime.ModulePath;
        var physical = Output(paths, relative, includeExecutable: true);
        var current = File.Exists(physical) ? BoundedRead(physical) : null;
        if (current is not null) sources.Add(new(ProjectFileLayer.Generated, relative));
        if (!wanted && (current is null || !owned.Contains(relative) || !SwShRestorationAbilityRuntime.IsModule(current))) return;
        if (string.IsNullOrWhiteSpace(paths.BaseExeFsPath)) throw new InvalidDataException("Select the game's Base ExeFS folder to support restored abilities.");
        // This module is generated output; the Base must have no occupant.
        // Check the original configured Base even while applying from verified
        // source snapshots, where an unreferenced foreign file is not copied.
        // The change-plan guard separately fingerprints the module's output target.
        var original = KM.SwSh.Editing.SwShChangePlanSourceGuard.OriginalPaths(paths);
        var baseModule = Path.Combine(original.BaseExeFsPath!, "subsdk8");
        var originalOutput = Output(original, relative, includeExecutable: true);
        if (File.Exists(baseModule) || Directory.Exists(baseModule) || File.Exists(baseModule + ".stub") || Directory.Exists(baseModule + ".stub"))
            throw new InvalidDataException("The Base already uses subsdk8, which is required by restoration abilities.");
        if (Directory.Exists(originalOutput) || File.Exists(physical + ".stub") || Directory.Exists(originalOutput + ".stub"))
            throw new InvalidDataException("Restoration abilities require an unstubbed subsdk8 file in Output.");
        sources.Add(new(ProjectFileLayer.Generated, relative));
        sources.Add(new(ProjectFileLayer.Generated, relative + ".stub"));
        SwShCustomGiftSlots.Slot? giftDestination = null;
        if (current is not null && !SwShRestorationAbilityRuntime.IsModule(current))
        {
            var game = paths.SelectedGame!.Value;
            var catalog = SwShCustomGiftModule.TryRead(current, game);
            if (catalog is null)
                throw new InvalidDataException("Restoration abilities cannot replace an externally supplied subsdk8.");
            var slots = new SwShCustomGiftSlots(paths, game);
            if (slots.UnverifiedReceivers.Count > 0 || slots.Receivers.Count != 1 || slots.Receivers[0].Path != relative)
                throw new InvalidDataException("Restoration abilities found an ambiguous Custom Gift receiver in subsdk8.");
            foreach (var source in slots.Sources()) sources.Add(source);
            const string definitions = SwShCustomGiftModule.CatalogPath;
            foreach (var path in new[] { definitions, SwShCustomGiftPresentation.MetadataPath })
            {
                if (File.Exists(SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, path)))
                    sources.Add(new(ProjectFileLayer.Base, path));
                sources.Add(new(ProjectFileLayer.Generated, path));
            }
            var baseDefinitions = SwShHyperTrainingWorkflowService.ResolveBaseSourcePath(paths, definitions);
            var outputDefinitions = SwShHyperTrainingWorkflowService.ResolveOutputPath(paths, definitions);
            var saved = File.Exists(outputDefinitions) ? outputDefinitions : baseDefinitions;
            if (saved is not null && File.Exists(saved))
                catalog = SwShCustomGiftService.ReadDefinitions(BoundedRead(saved));
            if (catalog.Mode != "none")
            {
                giftDestination = slots.FreeSlot ?? throw new InvalidDataException(SwShCustomGiftSlots.NoFreeSlot);
                byte[] GiftSource(string path) => outputs.TryGetValue(path, out var bytes) && bytes is not null
                    ? bytes : SwShEffectivePokemonCatalog.Read(paths, path, sources: sources);
                var records = new Lazy<SwShPersonalTable>(() => SwShPersonalTable.Parse(GiftSource(SwShPersonalTable.PersonalDataRelativePath)));
                var moves = new SwShCustomGiftMoves(
                    (species, form) => SwShPokemonAbilityOptionResolver.ResolvePersonalRecord(records.Value.Records, species, form),
                    () => GiftSource(SwShPokemonLearnsetTable.LearnsetDataRelativePath));
                outputs[giftDestination.Path] = SwShCustomGiftModule.Write(SwShCustomGiftCatalogOdds.WithChances(catalog), game, moves);
            }
        }
        if (!wanted) { outputs[relative] = null; return; }
        foreach (var language in SwShRestorationSpeciesText.Languages)
        foreach (var description in new[] { false, true })
        {
            var path = SwShRestorationAbilities.TextPath(language, description);
            var text = outputs.TryGetValue(path, out var pendingText) ? pendingText : ReadEffective(paths, path, sources);
            if (text is null) throw new InvalidDataException("Restored ability text is missing.");
            var lines = SwShGameTextFile.Parse(text, 512).Lines;
            if (requiredAbilities.Any(id => id >= lines.Count || string.IsNullOrWhiteSpace(lines[id].Text)))
                throw new InvalidDataException("Restored ability names and descriptions are incomplete.");
        }
        const string mainPath = "exefs/main";
        var baseline = BoundedRead(Path.Combine(paths.BaseExeFsPath, "main"));
        sources.Add(new(ProjectFileLayer.Base, mainPath));
        var effective = baseline;
        if (outputs.TryGetValue(mainPath, out var mainPending) && mainPending is not null) effective = mainPending;
        else if (File.Exists(Output(paths, mainPath, includeExecutable: true)))
        {
            effective = BoundedRead(Output(paths, mainPath, includeExecutable: true));
            sources.Add(new(ProjectFileLayer.Layered, mainPath));
        }
        if (giftDestination is not null) _ = SwShCustomGiftModule.VerifyMain(effective, paths.SelectedGame!.Value);
        var module = SwShRestorationAbilityRuntime.CreateModule(baseline, effective, paths.SelectedGame!.Value);
        if (current is null || !current.AsSpan().SequenceEqual(module)) outputs[relative] = module;
    }
}
