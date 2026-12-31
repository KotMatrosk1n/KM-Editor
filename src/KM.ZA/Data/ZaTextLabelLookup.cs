// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.ZA.Workflows;
using System.Globalization;

namespace KM.ZA.Data;

internal sealed class ZaTextLabelLookup
{
    private static readonly IReadOnlySet<string> GenericTrainerNameLabels =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Boy",
            "Girl",
            "Little Boy",
            "Little Girl",
            "Man",
            "Old Man",
            "Old Woman",
            "Woman",
            "Young Lady",
            "Young Man",
        };

    private static readonly string[] KnownTrainerNamePrefixes =
    [
        "Ace Trainer",
        "Artist",
        "Backpacker",
        "Battle Girl",
        "Collector",
        "Courier",
        "Detective",
        "Driver",
        "DYN4MO",
        "Fist of Justice",
        "Furisode Girl",
        "Grade-Schooler",
        "Hex Maniac",
        "Jogger",
        "Lady",
        "Office Worker",
        "Pokemon Center Clerk",
        "Pokémon Center Clerk",
        "Police Officer",
        "Quasartico Inc.",
        "Representative",
        "Rich Boy",
        "Rising Star",
        "Rust Syndicate",
        "SBC",
        "Sightseer",
        "Successor",
        "Team Flare Nouveau",
        "Team MZ",
        "Veteran",
        "Waiter",
        "Waitress",
        "Worker",
    ];

    private static readonly ZaTextLabelLookup Empty = new(
        [],
        [],
        [],
        [],
        [],
        [],
        [],
        [],
        [],
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
        [],
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
        [],
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
        [],
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<ulong, int>());

    private readonly IReadOnlyList<string> itemNames;
    private readonly IReadOnlyList<string> moveNames;
    private readonly IReadOnlyList<string> moveDescriptions;
    private readonly IReadOnlyList<string> pokemonNames;
    private readonly IReadOnlyList<string> abilityNames;
    private readonly IReadOnlyList<string> mainMissionTitles;
    private readonly IReadOnlyList<string> hyperspaceMissionTitles;
    private readonly IReadOnlyList<string> sideMissionTitles;
    private readonly IReadOnlyList<string> placeNames;
    private readonly IReadOnlyDictionary<string, int> placeNameIndices;
    private readonly IReadOnlyList<string> trainerNames;
    private readonly IReadOnlyDictionary<string, int> trainerNameIndices;
    private readonly IReadOnlyList<string> characterNames;
    private readonly IReadOnlyDictionary<string, int> characterNameIndices;
    private readonly IReadOnlyList<string> trainerTypes;
    private readonly IReadOnlyDictionary<string, int> trainerTypeIndices;
    private readonly IReadOnlyDictionary<ulong, int> trainerTypeHashIndices;

    private ZaTextLabelLookup(
        IReadOnlyList<string> itemNames,
        IReadOnlyList<string> moveNames,
        IReadOnlyList<string> moveDescriptions,
        IReadOnlyList<string> pokemonNames,
        IReadOnlyList<string> abilityNames,
        IReadOnlyList<string> mainMissionTitles,
        IReadOnlyList<string> hyperspaceMissionTitles,
        IReadOnlyList<string> sideMissionTitles,
        IReadOnlyList<string> placeNames,
        IReadOnlyDictionary<string, int> placeNameIndices,
        IReadOnlyList<string> trainerNames,
        IReadOnlyDictionary<string, int> trainerNameIndices,
        IReadOnlyList<string> characterNames,
        IReadOnlyDictionary<string, int> characterNameIndices,
        IReadOnlyList<string> trainerTypes,
        IReadOnlyDictionary<string, int> trainerTypeIndices,
        IReadOnlyDictionary<ulong, int> trainerTypeHashIndices)
    {
        this.itemNames = itemNames;
        this.moveNames = moveNames;
        this.moveDescriptions = moveDescriptions;
        this.pokemonNames = pokemonNames;
        this.abilityNames = abilityNames;
        this.mainMissionTitles = mainMissionTitles;
        this.hyperspaceMissionTitles = hyperspaceMissionTitles;
        this.sideMissionTitles = sideMissionTitles;
        this.placeNames = placeNames;
        this.placeNameIndices = placeNameIndices;
        this.trainerNames = trainerNames;
        this.trainerNameIndices = trainerNameIndices;
        this.characterNames = characterNames;
        this.characterNameIndices = characterNameIndices;
        this.trainerTypes = trainerTypes;
        this.trainerTypeIndices = trainerTypeIndices;
        this.trainerTypeHashIndices = trainerTypeHashIndices;
    }

    public int ItemNameCount => itemNames.Count;
    public int MoveNameCount => moveNames.Count;
    public int PokemonNameCount => pokemonNames.Count;
    public int AbilityNameCount => abilityNames.Count;

    public static ZaTextLabelLookup None() => Empty;

    public static ZaTextLabelLookup Load(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        ICollection<ValidationDiagnostic> diagnostics,
        ProjectPaths? paths = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(fileSource);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var language = paths is null
            ? ZaGameTextLanguage.English
            : ZaGameTextLanguage.Resolve(paths);

        return new ZaTextLabelLookup(
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.ItemNames, "item names", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.MoveNames, "move names", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.MoveDescriptions, "move descriptions", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.PokemonNames, "Pokemon names", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.AbilityNames, "ability names", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.MainMissionTitles, "main mission titles", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.HyperspaceMissionTitles, "hyperspace mission titles", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.SideMissionTitles, "side mission titles", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.PlaceNames, "place names", diagnostics),
            LoadKeyIndicesWithFallback(project, fileSource, language, ZaDataPaths.PlaceNameKeys, "place name keys", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.TrainerNames, "trainer names", diagnostics),
            LoadKeyIndicesWithFallback(project, fileSource, language, ZaDataPaths.TrainerNameKeys, "trainer name keys", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.CharacterNames, "character names", diagnostics),
            LoadKeyIndicesWithFallback(project, fileSource, language, ZaDataPaths.CharacterNameKeys, "character name keys", diagnostics),
            LoadIndexedTableWithFallback(project, fileSource, language, ZaDataPaths.TrainerTypes, "trainer class names", diagnostics),
            LoadKeyIndicesWithFallback(project, fileSource, language, ZaDataPaths.TrainerTypeKeys, "trainer class keys", diagnostics),
            LoadKeyHashIndicesWithFallback(project, fileSource, language, ZaDataPaths.TrainerTypeKeys, "trainer class keys", diagnostics));
    }

    public string Item(int itemId) => GetIndexed(itemNames, itemId) ?? ZaLabels.Item(itemId);

    public string Move(int moveId)
    {
        var indexed = GetIndexed(moveNames, moveId);
        var fallback = ZaLabels.Move(moveId);
        return string.Equals(indexed, $"Move {moveId.ToString(System.Globalization.CultureInfo.InvariantCulture)}", StringComparison.Ordinal)
            ? fallback
            : indexed ?? fallback;
    }

    public string? MoveDescription(int moveId) => GetIndexed(moveDescriptions, moveId);

    public string Pokemon(int speciesId) => GetIndexed(pokemonNames, speciesId) ?? ZaLabels.Pokemon(speciesId);

    public string Ability(int abilityId) => GetIndexed(abilityNames, abilityId) ?? ZaLabels.Ability(abilityId);

    public string MissionTitle(ZaMissionDescriptor mission)
    {
        ArgumentNullException.ThrowIfNull(mission);

        var titles = mission.TitleTable switch
        {
            ZaMissionTitleTable.QuestListMain => mainMissionTitles,
            ZaMissionTitleTable.QuestListDlc => hyperspaceMissionTitles,
            ZaMissionTitleTable.QuestListSub => sideMissionTitles,
            _ => [],
        };
        return mission.ResolveTitle(GetIndexed(titles, mission.TitleMessageIndex));
    }

    public string? SideMissionTitleByInternalId(int internalId)
    {
        return ZaMissionCatalog.TryGetSideMissionByInternalId(internalId, out var mission)
            ? MissionTitle(mission)
            : null;
    }

    public string? PlaceName(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return GetKeyed(placeNames, placeNameIndices, key)
            ?? GetKeyed(placeNames, placeNameIndices, $"PLACENAME_{key}")
            ?? GetKeyed(placeNames, placeNameIndices, $"PLACENAME_{key}_01");
    }

    public string TrainerName(string? key, int trainerId, string? trainerClass = null)
    {
        return NormalizeTrainerName(
            TrainerNameFromText(key, trainerId) ?? $"Trainer {trainerId}",
            trainerClass);
    }

    public string? TrainerNameFromKeys(IEnumerable<string> keys)
    {
        var names = keys
            .Select(key => FirstUsableTrainerName(TrainerNameKeyCandidates(key)
                .Select(candidate => GetKeyed(trainerNames, trainerNameIndices, candidate))
                .ToArray()))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => NormalizeTrainerName(name!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return names.Length == 0 ? null : string.Join("/", names);
    }

    public string? CharacterNameFromKey(string? key) => GetKeyed(characterNames, characterNameIndices, key);

    public static string NormalizeTrainerName(string name, string? trainerClass = null)
    {
        var trimmed = StripKnownTrainerNamePrefix(name.Trim());
        if (trimmed.EndsWith(" of", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^3].TrimEnd();
        }

        trimmed = StripKnownTrainerNamePrefix(trimmed);

        var titleIndex = trimmed.IndexOf(" the ", StringComparison.OrdinalIgnoreCase);
        if (titleIndex > 0)
        {
            return trimmed[..titleIndex].TrimEnd();
        }

        var groupIndex = trimmed.IndexOf(" of ", StringComparison.OrdinalIgnoreCase);
        return groupIndex > 0
            ? trimmed[..groupIndex].TrimEnd()
            : trimmed;
    }

    private static string StripKnownTrainerNamePrefix(string name)
    {
        foreach (var prefix in KnownTrainerNamePrefixes)
        {
            var prefixed = $"{prefix} ";
            if (name.StartsWith(prefixed, StringComparison.OrdinalIgnoreCase))
            {
                var rest = name[prefixed.Length..].TrimStart();
                if (!rest.StartsWith("of ", StringComparison.OrdinalIgnoreCase))
                {
                    return rest;
                }
            }
        }

        return name;
    }

    public string? TrainerNameFromText(string? key, int trainerId)
    {
        var keyed = FirstUsableTrainerName(TrainerNameKeyCandidates(key)
            .Select(candidate => GetKeyed(trainerNames, trainerNameIndices, candidate))
            .ToArray());
        if (!string.IsNullOrWhiteSpace(key) || !string.IsNullOrWhiteSpace(keyed))
        {
            return keyed;
        }

        return FirstUsableTrainerName(GetIndexed(trainerNames, trainerId));
    }

    public (string MessageKey, int LineIndex)? TrainerNameTarget(string? key, int trainerId)
    {
        foreach (var candidate in TrainerNameKeyCandidates(key))
        {
            if (trainerNameIndices.TryGetValue(candidate, out var index)
                && !string.IsNullOrWhiteSpace(FirstUsableTrainerName(GetIndexed(trainerNames, index))))
            {
                return (candidate, index);
            }
        }

        if (string.IsNullOrWhiteSpace(key) && GetIndexed(trainerNames, trainerId) is not null)
        {
            var entry = trainerNameIndices
                .Where(candidate => candidate.Value == trainerId)
                .OrderBy(candidate => candidate.Key, StringComparer.Ordinal)
                .FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(entry.Key))
            {
                return (entry.Key, trainerId);
            }
        }

        return null;
    }

    public (string MessageKey, int LineIndex)? TrainerTypeTarget(ulong primaryHash, ulong secondaryHash)
    {
        var index = trainerTypeHashIndices.TryGetValue(primaryHash, out var primaryIndex)
            ? primaryIndex
            : trainerTypeHashIndices.TryGetValue(secondaryHash, out var secondaryIndex)
                ? secondaryIndex
                : -1;
        if (index < 0 || GetIndexed(trainerTypes, index) is null)
        {
            return null;
        }

        var entry = trainerTypeIndices
            .Where(candidate => candidate.Value == index)
            .OrderBy(candidate => candidate.Key, StringComparer.Ordinal)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(entry.Key) ? null : (entry.Key, index);
    }

    public string? HyperspaceTrainerClassFromText(string? key)
    {
        return TrainerNameKeyCandidates(key)
            .Select(candidate => GetKeyed(trainerNames, trainerNameIndices, candidate))
            .FirstOrDefault(value => !IsPlaceholderLabel(value))
            ?.Trim();
    }

    public string TrainerType(string? key)
    {
        return GetKeyed(trainerTypes, trainerTypeIndices, key)
            ?? (string.IsNullOrWhiteSpace(key) ? "Trainer" : ZaLabels.FormatRawNameForLookup(key));
    }

    public string TrainerNameByIndex(int trainerId)
    {
        return GetIndexed(trainerNames, trainerId)
            ?? $"Trainer {trainerId.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
    }

    public string? TrainerTypeByIndex(int trainerTypeId)
    {
        return GetIndexed(trainerTypes, trainerTypeId);
    }

    public (int Id, string Name) TrainerTypeByHash(ulong primaryHash, ulong secondaryHash)
    {
        if (TryGetTrainerTypeByHash(primaryHash, out var trainerType))
        {
            return trainerType;
        }

        if (secondaryHash != primaryHash
            && TryGetTrainerTypeByHash(secondaryHash, out trainerType))
        {
            return trainerType;
        }

        if (primaryHash <= int.MaxValue
            && TryGetTrainerTypeByIndex((int)primaryHash, out trainerType))
        {
            return trainerType;
        }

        if (secondaryHash <= int.MaxValue
            && secondaryHash != primaryHash
            && TryGetTrainerTypeByIndex((int)secondaryHash, out trainerType))
        {
            return trainerType;
        }

        return (-1, "Trainer");
    }

    internal static (Dictionary<int, string> Ribbons, Dictionary<int, string> Locations) GiftDetails(
        OpenedProject project, ZaWorkflowFileSource files, ICollection<ValidationDiagnostic> diagnostics)
    {
        var language = ZaGameTextLanguage.Resolve(project.Paths);
        Dictionary<int, string> Labels(string table, int start, int count) =>
            LoadIndexedTableWithFallback(project, files, language,
                lang => $"ik_message/dat/{lang}/common/{table}.dat", table, diagnostics)
            .Take(count).Select((label, index) => (Id: start + index, Label: label))
            .Where(x => !string.IsNullOrWhiteSpace(x.Label) && !x.Label.StartsWith("[~", StringComparison.Ordinal))
            .ToDictionary(x => x.Id, x => x.Label);

        // Local place names use direct indices. The three special tables start at one.
        var locations = Labels("place_name", 0, 284);
        foreach (var id in locations.Keys.Where(id => id == 0 || id is > 235 and < 273).ToArray())
            locations.Remove(id);
        foreach (var pair in Labels("place_name_spe", 30001, 35)
            .Concat(Labels("place_name_out", 40001, 70)).Concat(Labels("place_name_per", 60001, 5)))
            locations.Add(pair.Key, pair.Value);
        // Name 110 is a placeholder, followed by descriptions rather than names.
        return (Labels("ribbon", 0, 110), locations);
    }

    internal static Dictionary<int, string> GiftTitles(OpenedProject project, ZaWorkflowFileSource files,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        var language = ZaGameTextLanguage.Resolve(project.Paths);
        var values = LoadIndexedTableWithFallback(project, files, language,
            lang => $"ik_message/dat/{lang}/common/mystery_card.dat", "gift titles", diagnostics);
        var indices = LoadKeyIndicesWithFallback(project, files, language,
            lang => $"ik_message/dat/{lang}/common/mystery_card.tbl", "gift title keys", diagnostics);
        var result = new Dictionary<int, string>();
        for (int i = 1; i <= 64; i++)
            if (GetKeyed(values, indices, $"mystery_card_t_{i:D2}") is { Length: > 0 } title)
                result[i] = title;
        return result;
    }

    private static IReadOnlyList<string> LoadIndexedTableWithFallback(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        string language,
        Func<string, string> pathFactory,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        return TryLoadIndexedTable(project, fileSource, CreatePathCandidates(language, pathFactory), label, diagnostics)
            ?? (string.Equals(language, ZaGameTextLanguage.English, StringComparison.OrdinalIgnoreCase)
                ? null
                : TryLoadIndexedTable(project, fileSource, CreatePathCandidates(ZaGameTextLanguage.English, pathFactory), label, diagnostics))
            ?? [];
    }

    private static IReadOnlyDictionary<string, int> LoadKeyIndicesWithFallback(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        string language,
        Func<string, string> pathFactory,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        return TryLoadKeyIndices(project, fileSource, CreatePathCandidates(language, pathFactory), label, diagnostics)
            ?? (string.Equals(language, ZaGameTextLanguage.English, StringComparison.OrdinalIgnoreCase)
                ? null
                : TryLoadKeyIndices(project, fileSource, CreatePathCandidates(ZaGameTextLanguage.English, pathFactory), label, diagnostics))
            ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyDictionary<ulong, int> LoadKeyHashIndicesWithFallback(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        string language,
        Func<string, string> pathFactory,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        return TryLoadKeyHashIndices(project, fileSource, CreatePathCandidates(language, pathFactory), label, diagnostics)
            ?? (string.Equals(language, ZaGameTextLanguage.English, StringComparison.OrdinalIgnoreCase)
                ? null
                : TryLoadKeyHashIndices(project, fileSource, CreatePathCandidates(ZaGameTextLanguage.English, pathFactory), label, diagnostics))
            ?? new Dictionary<ulong, int>();
    }

    private static IReadOnlyList<string> CreatePathCandidates(string language, Func<string, string> pathFactory)
    {
        var path = pathFactory(language);
        var legacyPath = ZaDataPaths.TryCreateLegacyMessagePath(path);
        return string.IsNullOrWhiteSpace(legacyPath)
            || string.Equals(path, legacyPath, StringComparison.OrdinalIgnoreCase)
            ? [path]
            : [path, legacyPath];
    }

    private static IReadOnlyList<string>? TryLoadIndexedTable(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        IReadOnlyList<string> paths,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        foreach (var path in paths)
        {
            var values = TryLoadIndexedTable(project, fileSource, path, label, diagnostics);
            if (values is not null)
            {
                return values;
            }
        }

        return null;
    }

    private static IReadOnlyList<string>? TryLoadIndexedTable(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        string path,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        try
        {
            return SwShGameTextFile.Parse(
                    fileSource.Read(project, path).Bytes,
                    fileSource.BoundedTableRecordLimit)
                .Lines
                .Select(line => line.Text)
                .ToArray();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (
            (exception is IOException or InvalidDataException or ArgumentException)
            && !fileSource.IsBoundedSemanticLimit(exception))
        {
            diagnostics.Add(ZaWorkflowSupport.Warning(
                $"Pokemon Legends Z-A {label} could not be loaded: {exception.Message}",
                $"romfs/{path}"));
            return null;
        }
    }

    private static IReadOnlyDictionary<string, int>? TryLoadKeyIndices(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        IReadOnlyList<string> paths,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        foreach (var path in paths)
        {
            var values = TryLoadKeyIndices(project, fileSource, path, label, diagnostics);
            if (values is not null)
            {
                return values;
            }
        }

        return null;
    }

    private static IReadOnlyDictionary<string, int>? TryLoadKeyIndices(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        string path,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        try
        {
            return SwShAhtbFile.Parse(
                    fileSource.Read(project, path).Bytes,
                    fileSource.BoundedTableRecordLimit)
                .Entries
                .Select((entry, index) => (entry.Name, index))
                .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().index, StringComparer.OrdinalIgnoreCase);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (
            (exception is IOException or InvalidDataException or ArgumentException)
            && !fileSource.IsBoundedSemanticLimit(exception))
        {
            diagnostics.Add(ZaWorkflowSupport.Warning(
                $"Pokemon Legends Z-A {label} could not be loaded: {exception.Message}",
                $"romfs/{path}"));
            return null;
        }
    }

    private static IReadOnlyDictionary<ulong, int>? TryLoadKeyHashIndices(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        IReadOnlyList<string> paths,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        foreach (var path in paths)
        {
            var values = TryLoadKeyHashIndices(project, fileSource, path, label, diagnostics);
            if (values is not null)
            {
                return values;
            }
        }

        return null;
    }

    private static IReadOnlyDictionary<ulong, int>? TryLoadKeyHashIndices(
        OpenedProject project,
        ZaWorkflowFileSource fileSource,
        string path,
        string label,
        ICollection<ValidationDiagnostic> diagnostics)
    {
        try
        {
            return SwShAhtbFile.Parse(
                    fileSource.Read(project, path).Bytes,
                    fileSource.BoundedTableRecordLimit)
                .Entries
                .Select((entry, index) => (entry.Hash, index))
                .GroupBy(entry => entry.Hash)
                .ToDictionary(group => group.Key, group => group.First().index);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (
            (exception is IOException or InvalidDataException or ArgumentException)
            && !fileSource.IsBoundedSemanticLimit(exception))
        {
            diagnostics.Add(ZaWorkflowSupport.Warning(
                $"Pokemon Legends Z-A {label} could not be loaded: {exception.Message}",
                $"romfs/{path}"));
            return null;
        }
    }

    private static string? GetIndexed(IReadOnlyList<string> values, int index)
    {
        return index >= 0
            && index < values.Count
            && !string.IsNullOrWhiteSpace(values[index])
            ? values[index]
            : null;
    }

    private static string? GetKeyed(
        IReadOnlyList<string> values,
        IReadOnlyDictionary<string, int> indices,
        string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || !indices.TryGetValue(key, out var index))
        {
            return null;
        }

        return GetIndexed(values, index);
    }

    private static IReadOnlyList<string> TrainerNameKeyCandidates(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return [];
        }

        var candidates = new List<string> { key };
        if (!key.StartsWith("TRNAME_", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add($"TRNAME_{key}");
            AddTrimmedTrainerNameCandidate(candidates, key, "TR_");
            AddTrimmedTrainerNameCandidate(candidates, key, "TRAINER_");
        }

        AddTrainerNamePatternCandidates(candidates, key);

        return candidates
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void AddTrimmedTrainerNameCandidate(ICollection<string> candidates, string key, string prefix)
    {
        if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && key.Length > prefix.Length)
        {
            candidates.Add($"TRNAME_{key[prefix.Length..]}");
        }
    }

    private static void AddTrainerNamePatternCandidates(ICollection<string> candidates, string key)
    {
        AddDimensionTrainerNameCandidate(candidates, key);
        AddRestaurantTrainerNameCandidate(candidates, key);
        AddSubquestTrainerNameCandidates(candidates, key);
    }

    private static void AddDimensionTrainerNameCandidate(ICollection<string> candidates, string key)
    {
        var parts = key.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 5
            && parts[0].Equals("dim", StringComparison.OrdinalIgnoreCase)
            && parts[1].Equals("rank", StringComparison.OrdinalIgnoreCase)
            && IsDigits(parts[2])
            && IsDigits(parts[4]))
        {
            candidates.Add($"dim_rank_{parts[2]}_{parts[4]}");
        }
    }

    private static void AddRestaurantTrainerNameCandidate(ICollection<string> candidates, string key)
    {
        const string prefix = "Ev_sys_";
        if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(key[prefix.Length..]);
        }
    }

    private static void AddSubquestTrainerNameCandidates(ICollection<string> candidates, string key)
    {
        const string prefix = "Ev_sub_";
        if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var rest = key[prefix.Length..];
        if (rest.Length < 3 || !IsDigits(rest[..3]))
        {
            return;
        }

        var suffix = rest.Length > 3
            ? rest[3..].TrimStart('_')
            : string.Empty;

        // A mission's numbered and default name keys can belong to the opposing trainer.
        if (suffix.Split('_').Contains("multi", StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var baseKey = $"sub_{rest[..3]}";
        AddSubquestVariantCandidates(candidates, baseKey, suffix);
        candidates.Add(baseKey);
    }

    private static void AddSubquestVariantCandidates(ICollection<string> candidates, string baseKey, string suffix)
    {
        if (string.IsNullOrWhiteSpace(suffix))
        {
            return;
        }

        var parts = suffix.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return;
        }

        var last = parts[^1];
        if (last.Equals("manager", StringComparison.OrdinalIgnoreCase))
        {
            AddNumberedTrainerNameCandidate(candidates, baseKey, 1);
            return;
        }

        if (last.Equals("master", StringComparison.OrdinalIgnoreCase))
        {
            AddNumberedTrainerNameCandidate(candidates, baseKey, 2);
            return;
        }

        if (last.Equals("client", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (last.Equals("nageki", StringComparison.OrdinalIgnoreCase))
        {
            AddNumberedTrainerNameCandidate(candidates, baseKey, 1);
            return;
        }

        if (last.Equals("dageki", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (IsDigits(last) && int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var lastNumber))
        {
            AddNumberedTrainerNameCandidate(candidates, baseKey, lastNumber);
        }

        var first = parts[0];
        if (!IsDigits(first) || !int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var firstNumber))
        {
            return;
        }

        var variant = firstNumber >= 100 && firstNumber % 100 == 10
            ? (firstNumber / 100) + 1
            : firstNumber / 10;
        AddNumberedTrainerNameCandidate(candidates, baseKey, variant);
        if (variant > 1)
        {
            AddNumberedTrainerNameCandidate(candidates, baseKey, variant - 1);
        }
    }

    private static void AddNumberedTrainerNameCandidate(ICollection<string> candidates, string baseKey, int number)
    {
        if (number > 0)
        {
            candidates.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{baseKey}_{number:00}"));
        }
    }

    private static bool IsDigits(string value)
    {
        return value.Length > 0 && value.All(char.IsDigit);
    }

    private bool TryGetTrainerTypeByHash(ulong hash, out (int Id, string Name) trainerType)
    {
        trainerType = default;
        if (!trainerTypeHashIndices.TryGetValue(hash, out var index))
        {
            return false;
        }

        return TryGetTrainerTypeByIndex(index, out trainerType);
    }

    private bool TryGetTrainerTypeByIndex(int index, out (int Id, string Name) trainerType)
    {
        trainerType = default;
        var name = GetIndexed(trainerTypes, index);
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        trainerType = (index, name);
        return true;
    }

    private static string? FirstUsableTrainerName(params string?[] values)
    {
        return values.FirstOrDefault(value =>
            !IsPlaceholderLabel(value)
            && !IsGenericTrainerNameLabel(value));
    }

    private static bool IsPlaceholderLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        return string.Equals(trimmed, "-", StringComparison.Ordinal)
            || trimmed.All(character => character == '?');
    }

    private static bool IsGenericTrainerNameLabel(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && GenericTrainerNameLabels.Contains(value.Trim());
    }
}
