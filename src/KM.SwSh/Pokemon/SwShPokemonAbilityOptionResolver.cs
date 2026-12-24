// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using System.Globalization;

namespace KM.SwSh.Pokemon;

public enum SwShAbilityOptionMode
{
    DefaultPlusSlots,
    ZeroBasedSlots,
    Roll
}

public sealed record SwShAbilitySlotOption(int Value, string Label);

public sealed class SwShPokemonAbilityOptionResolver
{
    private readonly IReadOnlyList<SwShPersonalRecord> records;
    private readonly IReadOnlyList<string> abilityNames;

    public static SwShPokemonAbilityOptionResolver Empty { get; } = new(
        [],
        [],
        new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    internal IReadOnlySet<string> ParsedSourcePaths { get; }

    private SwShPokemonAbilityOptionResolver(
        IReadOnlyList<SwShPersonalRecord> records,
        IReadOnlyList<string> abilityNames,
        IReadOnlySet<string> parsedSourcePaths)
    {
        this.records = records;
        this.abilityNames = abilityNames;
        ParsedSourcePaths = parsedSourcePaths;
    }

    public static SwShPokemonAbilityOptionResolver Load(OpenedProject project)
    {
        return Load(
            project,
            File.ReadAllBytes,
            maximumPersonalRecordCount: null,
            maximumTextLineCount: null);
    }

    internal static SwShPokemonAbilityOptionResolver Load(
        OpenedProject project,
        Func<string, byte[]> readAllBytes,
        int? maximumPersonalRecordCount,
        int? maximumTextLineCount)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(readAllBytes);

        var records = LoadPersonalRecords(
            project,
            readAllBytes,
            maximumPersonalRecordCount,
            out var personalSourcePath);
        var abilityNames = LoadAbilityNames(
            project,
            readAllBytes,
            maximumTextLineCount,
            out var abilitySourcePath);
        var parsedSourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (personalSourcePath is not null)
        {
            parsedSourcePaths.Add(personalSourcePath);
        }
        if (abilitySourcePath is not null)
        {
            parsedSourcePaths.Add(abilitySourcePath);
        }

        return new SwShPokemonAbilityOptionResolver(records, abilityNames, parsedSourcePaths);
    }

    public IReadOnlyList<SwShAbilitySlotOption> CreateOptions(
        int speciesId,
        int form,
        SwShAbilityOptionMode mode)
    {
        var abilities = ResolveAbilities(speciesId, form);

        return mode switch
        {
            SwShAbilityOptionMode.ZeroBasedSlots =>
            [
                new(0, FormatSlotLabel("Ability 1", abilities.Ability1)),
                new(1, FormatSlotLabel("Ability 2", abilities.Ability2)),
                new(2, FormatSlotLabel("Hidden Ability", abilities.HiddenAbility)),
            ],
            SwShAbilityOptionMode.Roll =>
            [
                new(0, FormatSlotLabel("Ability 1", abilities.Ability1)),
                new(1, FormatSlotLabel("Ability 2", abilities.Ability2)),
                new(2, FormatSlotLabel("Hidden Ability", abilities.HiddenAbility)),
                new(3, FormatMultiSlotLabel("Ability 1 or 2", abilities.Ability1, abilities.Ability2)),
                new(4, FormatMultiSlotLabel("Any Ability", abilities.Ability1, abilities.Ability2, abilities.HiddenAbility)),
            ],
            _ =>
            [
                new(0, FormatSlotLabel("Default", abilities.Ability1)),
                new(1, FormatSlotLabel("Ability 1", abilities.Ability1)),
                new(2, FormatSlotLabel("Ability 2", abilities.Ability2)),
                new(3, FormatSlotLabel("Hidden Ability", abilities.HiddenAbility)),
            ],
        };
    }

    private AbilitySet ResolveAbilities(int speciesId, int form)
    {
        var record = ResolvePersonalRecord(speciesId, form);
        if (record is null)
        {
            return AbilitySet.Empty;
        }

        return new AbilitySet(
            FormatAbility(record.Ability1),
            FormatAbility(record.Ability2),
            FormatAbility(record.HiddenAbility));
    }

    public SwShPersonalRecord? ResolvePersonalRecord(int speciesId, int form)
        => ResolvePersonalRecord(records, speciesId, form);

    internal static SwShPersonalRecord? ResolvePersonalRecord(IReadOnlyList<SwShPersonalRecord> records, int speciesId, int form)
    {
        if (!KM.SwSh.Restoration.SwShRestorationSpecies.IsSpecies(speciesId) || form < 0)
        {
            return null;
        }

        var personalId = KM.SwSh.Restoration.SwShRestorationSpecies.BaseRow(speciesId);
        if ((uint)personalId >= (uint)records.Count) return null;
        var record = records[personalId];
        if (form >= Math.Max(1, record.FormCount)) return null;
        if (form > 0 && record.FormStatsIndex > 0)
        {
            var formPersonalId = record.FormStatsIndex + form - 1;
            if (formPersonalId <= SwShEffectivePokemonCatalog.MaximumSpecies || (uint)formPersonalId >= (uint)records.Count) return null;
            record = records[formPersonalId];
        }

        return record.IsPresentInGame ? record : null;
    }

    private string FormatAbility(int abilityId)
    {
        var name = (uint)abilityId < (uint)abilityNames.Count
            && !string.IsNullOrWhiteSpace(abilityNames[abilityId])
            ? abilityNames[abilityId]
            : abilityId == 0
                ? "None"
                : string.Create(CultureInfo.InvariantCulture, $"Ability {abilityId}");

        return string.Create(CultureInfo.InvariantCulture, $"{abilityId:000} {name}");
    }

    private static string FormatSlotLabel(string slot, string ability)
    {
        return string.Equals(ability, AbilitySet.Unknown, StringComparison.Ordinal)
            ? slot
            : $"{slot} - {ability}";
    }

    private static string FormatMultiSlotLabel(string slot, params string[] abilities)
    {
        var knownAbilities = abilities
            .Where(ability => !string.Equals(ability, AbilitySet.Unknown, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return knownAbilities.Length == 0
            ? slot
            : $"{slot} - {string.Join(" / ", knownAbilities)}";
    }

    private static IReadOnlyList<SwShPersonalRecord> LoadPersonalRecords(
        OpenedProject project,
        Func<string, byte[]> readAllBytes,
        int? maximumRecordCount,
        out string? parsedSourcePath)
    {
        parsedSourcePath = null;
        var source = ResolveWorkflowFile(project, SwShPersonalTable.PersonalDataRelativePath);
        if (source is null)
        {
            return [];
        }

        try
        {
            var records = SwShPersonalTable.Parse(
                readAllBytes(source.AbsolutePath),
                maximumRecordCount).Records;
            parsedSourcePath = Path.GetFullPath(source.AbsolutePath);
            return records;
        }
        catch (InvalidDataException) when (maximumRecordCount is null)
        {
            return [];
        }
        catch (IOException) when (maximumRecordCount is null)
        {
            return [];
        }
        catch (UnauthorizedAccessException) when (maximumRecordCount is null)
        {
            return [];
        }
    }

    private static IReadOnlyList<string> LoadAbilityNames(
        OpenedProject project,
        Func<string, byte[]> readAllBytes,
        int? maximumLineCount,
        out string? parsedSourcePath)
    {
        parsedSourcePath = null;
        var source = ResolveWorkflowFile(project, ResolveCommonTextPath(project, "tokusei.dat"));
        if (source is null)
        {
            return [];
        }

        try
        {
            var names = SwShGameTextFile.Parse(
                    readAllBytes(source.AbsolutePath),
                    maximumLineCount)
                .Lines
                .Select(line => line.Text)
                .ToArray();
            parsedSourcePath = Path.GetFullPath(source.AbsolutePath);
            return names;
        }
        catch (InvalidDataException) when (maximumLineCount is null)
        {
            return [];
        }
        catch (IOException) when (maximumLineCount is null)
        {
            return [];
        }
        catch (UnauthorizedAccessException) when (maximumLineCount is null)
        {
            return [];
        }
    }

    private static string ResolveCommonTextPath(OpenedProject project, string fileName)
    {
        var language = SwShGameTextLanguage.Resolve(project.Paths);
        var preferred = SwShGameTextLanguage.CommonMessagePath(language, fileName);
        if (ResolveWorkflowFile(project, preferred) is not null)
        {
            return preferred;
        }

        if (!string.Equals(language, SwShGameTextLanguage.English, StringComparison.OrdinalIgnoreCase))
        {
            var english = SwShGameTextLanguage.CommonMessagePath(SwShGameTextLanguage.English, fileName);
            if (ResolveWorkflowFile(project, english) is not null)
            {
                return english;
            }
        }

        return preferred;
    }

    private static WorkflowFileSource? ResolveWorkflowFile(OpenedProject project, string relativePath)
    {
        var graphEntry = project.FileGraph.Entries.FirstOrDefault(entry =>
            string.Equals(entry.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase));

        if (graphEntry is null)
        {
            return null;
        }

        var sourcePath = ResolveSourcePath(project.Paths, graphEntry);

        return sourcePath is not null && File.Exists(sourcePath)
            ? new WorkflowFileSource(sourcePath)
            : null;
    }

    private static string? ResolveSourcePath(ProjectPaths paths, ProjectFileGraphEntry entry)
    {
        if (entry.LayeredFile is not null && !string.IsNullOrWhiteSpace(paths.OutputRootPath))
        {
            return CombineGraphPath(paths.OutputRootPath, entry.RelativePath);
        }

        if (entry.BaseFile is not null && entry.RelativePath.StartsWith("romfs/", StringComparison.OrdinalIgnoreCase))
        {
            return CombineGraphPath(paths.BaseRomFsPath, entry.RelativePath["romfs/".Length..]);
        }

        return null;
    }

    private static string? CombineGraphPath(string? rootPath, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return null;
        }

        return Path.Combine(rootPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    private sealed record AbilitySet(
        string Ability1,
        string Ability2,
        string HiddenAbility)
    {
        public const string Unknown = "Unknown Ability";
        public static AbilitySet Empty { get; } = new(Unknown, Unknown, Unknown);
    }

    private sealed record WorkflowFileSource(string AbsolutePath);
}
