// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Files;
using KM.Core.Projects;
using KM.ZA.Data;
using KM.ZA.FashionCatalog;
using KM.ZA.Workflows;

namespace KM.ZA.FashionUnlock;

internal sealed class ZaFashionUnlockSalon
{
    internal const string VirtualPath = ZaDataPaths.ShopHairMakeLineupArray;

    private static ZaFashionLineupConditionData Quest(int number) =>
        new(0, true, "work_condition", true, 1, true, [$"SYS_WORK_QUEST_{number}", "255"]);

    private static ZaFashionLineupConditionData Flag(string color) =>
        new(0, true, "flag_condition", true, 1, true, [$"flag_Ev_sub_089_010_{color}"]);

    // The same color gates occur in five different item ranges. Eyebrow colors
    // appear in both salons and in makeup, so update all three together.
    private static readonly (uint Item, ZaFashionLineupConditionData Gate)[] Colors =
    [
        (110, Flag("red")), (111, Quest(90)), (113, Flag("blue")), (114, Quest(90)),
        (116, Quest(90)), (117, Quest(90)), (119, Quest(89)), (120, Quest(90)),
        (122, Flag("orange")), (123, Quest(90)), (125, Quest(90)), (126, Quest(90)),
        (128, Quest(90)), (129, Flag("white")), (130, Quest(89)), (131, Quest(89)), (132, Flag("yellow")),
    ];

    private static readonly ZaFashionLineupConditionData Unlocked =
        new(0, true, "force_condition", false, 0, false, []);

    private readonly ZaFashionLineupCatalogDocument document;
    private readonly string baseRevision;
    private readonly byte[] baseBytes;
    private readonly Dictionary<(int Lineup, int Entry), (string Category, ZaFashionLineupConditionData Gate, bool Open)> slots = [];

    private ZaFashionUnlockSalon(ZaWorkflowFile baseline, ZaWorkflowFile effective)
    {
        Effective = effective;
        var baseDocument = Parse(baseline.Bytes);
        baseRevision = baseDocument.CreateStructureRevision();
        baseBytes = baseline.Bytes;
        document = ReferenceEquals(effective, baseline) ? baseDocument : Parse(effective.Bytes);
        foreach (var lineup in new[] { "hairsalon_normal_lineup", "hairsalon_special_lineup" })
        {
            AddQuests(lineup, "hairstyles", 15, [161, 164, 162, 163, 165]);
            AddColors(lineup, "hairColor", 0);
            AddColors(lineup, "colorBlocking", 201);
            AddColors(lineup, "balayage", 301);
            AddColors(lineup, "eyebrowColor", 900);
        }
        const string makeup = "makeup_normal_lineup";
        AddQuests(makeup, "contacts", 650, [86, 86, 85, 85, 87, 87]);
        AddColors(makeup, "eyelashColor", 700);
        AddColors(makeup, "eyebrowColor", 900);

        UnlockedCategories = slots.Values.GroupBy(slot => slot.Category)
            .Where(group => group.All(slot => slot.Open)).Select(group => group.Key).ToArray();

        void AddQuests(string lineup, string category, uint start, int[] quests)
        {
            foreach (var quest in quests)
                Add(lineup, category, start++, Quest(quest));
        }

        void AddColors(string lineup, string category, uint offset)
        {
            foreach (var (item, gate) in Colors)
                Add(lineup, category, item + offset, gate);
        }

        void Add(string lineup, string category, uint item, ZaFashionLineupConditionData gate)
        {
            var original = FindEntry(baseDocument, lineup, item);
            if (!Matches(original.Entry, gate))
                throw new InvalidDataException($"The base condition for item {item} in {lineup} is unsupported.");

            // Fashion Catalog edits item IDs. Conditions belong to the original slot.
            var current = document.Lineups.SingleOrDefault(row => row.LineupId == lineup);
            if (current is null || current.Entries.Count != baseDocument.Lineups[original.Lineup].Entries.Count)
                throw new InvalidDataException($"The layout of {lineup} has changed.");
            var entry = current.Entries[original.Entry.PhysicalIndex];
            var open = Matches(entry, Unlocked);
            if (!open && !Matches(entry, gate))
                throw new InvalidDataException($"The condition for item {item} in {lineup} has conflicting edits.");

            slots.Add((current.PhysicalIndex, entry.PhysicalIndex), (category, gate, open));
        }
    }

    internal ZaWorkflowFile Effective { get; }
    internal IReadOnlyList<string> UnlockedCategories { get; }

    internal static ZaFashionUnlockSalon Read(OpenedProject project)
    {
        var files = new ZaWorkflowFileSource();
        using var reads = ZaWorkflowFileSource.BeginFreshReadScope(project.Paths);
        var effective = files.Read(project, VirtualPath);
        var baseline = effective.SourceLayer == ProjectFileLayer.Base
            ? effective : files.ReadBase(project, VirtualPath);
        return new ZaFashionUnlockSalon(baseline, effective);
    }

    internal byte[]? CreateOutput(IReadOnlyList<string> selection)
    {
        // Preserve a third-party partial unlock unless this category was selected.
        var replacements = slots
            .Where(pair => selection.Contains(pair.Value.Category)
                ? !pair.Value.Open : UnlockedCategories.Contains(pair.Value.Category))
            .ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<ZaFashionLineupConditionGroupData>)
                    [new(0, [new(0, [pair.Value.Open ? pair.Value.Gate : Unlocked])])]);
        if (replacements.Count == 0)
            return null;

        var bytes = document.Write(replacements);
        var verified = Parse(bytes);
        if (verified.CreateStructureRevision() != document.CreateStructureRevision(replacements))
            throw new InvalidDataException("The updated Hair Salon lineup could not be verified.");

        return bytes;
    }

    internal bool CanDeleteOutput(ProjectPaths paths, byte[] restored) =>
        Effective.Origin == ZaWorkflowFileOrigin.StandaloneLooseOutput
        && Parse(restored).CreateStructureRevision() == baseRevision
        && ZaWorkflowFileSource.CanDeleteStandaloneOutput(paths, Effective, baseBytes);

    private static ZaFashionLineupCatalogDocument Parse(byte[] bytes) =>
        ZaFashionLineupCatalogDocument.Parse(bytes,
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), "Hair Salon lineup");

    private static (int Lineup, ZaFashionLineupEntryData Entry) FindEntry(
        ZaFashionLineupCatalogDocument document, string lineupId, uint item)
    {
        var entries = document.Lineups
            .Where(lineup => lineup.LineupId == lineupId)
            .SelectMany(lineup => lineup.Entries
                .Where(entry => entry.ItemId == item)
                .Select(entry => (lineup.PhysicalIndex, entry)))
            .ToArray();
        return entries.Length == 1 ? entries[0]
            : throw new InvalidDataException($"Hair Salon item {item} must appear once in {lineupId}.");
    }

    private static bool Matches(ZaFashionLineupEntryData entry, ZaFashionLineupConditionData expected)
    {
        return entry.ConditionGroups is [{ Holders: [{ Conditions: [var condition] }] }]
            && condition.HasCondition == expected.HasCondition
            && condition.Condition == expected.Condition
            && condition.HasComparison == expected.HasComparison
            && condition.Comparison == expected.Comparison
            && condition.HasArguments == expected.HasArguments
            && condition.Arguments.SequenceEqual(expected.Arguments, StringComparer.Ordinal);
    }
}
