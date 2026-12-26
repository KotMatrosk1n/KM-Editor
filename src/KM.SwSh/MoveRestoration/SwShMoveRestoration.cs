// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.SwSh.Restoration;

namespace KM.SwSh.MoveRestoration;

/// <summary>
/// Prepares an in-memory overlay from effective project files. The caller
/// supplies an unmodified base reader for distinguishing edited descriptions.
/// No additional move is made usable merely by growing the table.
/// </summary>
public static class SwShMoveRestoration
{
    public const int LastOriginalId = SwShMoveTablePatcher.LastOriginalId;
    public const int LastId = SwShMoveTablePatcher.LastId;
    private const string Main = "exefs/main";
    internal const string ClampTurnPath = "romfs/bin/battle/waza/sequence/ew128_turn.bseq";
    internal static string AuxiliaryPath(int id) => id switch
    {
        13 => "romfs/bin/battle/waza/sequence/ew013_attack.bseq",
        128 => ClampTurnPath,
        _ => throw new InvalidDataException($"Unexpected additional sequence for move {id}.")
    };

    // Candidates with missing resources or battle behavior. They are listed
    // separately so selecting all or replaying a session cannot enable them.
    internal static ReadOnlySpan<int> Unavailable =>
    [
        26, 27, 41, 99, 112, 117, 119, 121, 131, 132, 140, 146, 149, 169, 185, 193, 216, 218, 222, 265,
        274, 287, 289, 290, 293, 300, 302, 316, 320, 324, 327, 346, 357, 358, 363, 373, 376, 378, 381, 382, 386,
        429, 431, 445, 448, 456, 477, 481, 485, 498, 507, 516, 531, 537, 563, 569, 600, 622, 623, 624, 625, 626,
        627, 628, 629, 630, 631, 632, 633, 634, 635, 636, 637, 638, 639, 640, 641, 642, 643, 644, 645, 646, 647,
        648, 649, 650, 651, 652, 653, 654, 655, 656, 657, 658, 695, 696, 697, 698, 699, 700, 701, 702, 703, 719,
        723, 724, 725, 726, 727, 728, 729, 730, 731, 732, 733, 734, 735, 736, 737, 738, 739, 740, 741, 863
    ];

    internal static readonly (int Id, SwShRestorationDonor? Donor)[] Moves =
    [
        (2, null), (3, null),
        (4, SwShRestorationDonor.LegendsZA),
        (13, SwShRestorationDonor.LegendsZA),
        (49, null), (82, null), (96, null), (125, null), (128, null),
        (145, SwShRestorationDonor.LegendsArceus),
        (148, null), (158, null), (159, null),
        (166, SwShRestorationDonor.ScarletViolet),
        (171, null), (228, null),
        (237, SwShRestorationDonor.LegendsArceus),
        (294, SwShRestorationDonor.ScarletViolet),
        (301, SwShRestorationDonor.LegendsArceus),
        (318, SwShRestorationDonor.LegendsArceus),
        (354, SwShRestorationDonor.ScarletViolet),
        (377, SwShRestorationDonor.LegendsZA),
        (391, SwShRestorationDonor.ScarletViolet),
        (426, SwShRestorationDonor.LegendsArceus),
        (443, SwShRestorationDonor.LegendsZA),
        (449, SwShRestorationDonor.ScarletViolet),
        (464, SwShRestorationDonor.ScarletViolet),
        (465, SwShRestorationDonor.ScarletViolet),
        (466, SwShRestorationDonor.LegendsArceus),
        (547, SwShRestorationDonor.ScarletViolet),
        (593, SwShRestorationDonor.ScarletViolet),
        (617, SwShRestorationDonor.LegendsZA),
        (621, SwShRestorationDonor.ScarletViolet),
        (665, SwShRestorationDonor.ScarletViolet),
        (671, null),
        (672, SwShRestorationDonor.ScarletViolet),
        (686, SwShRestorationDonor.ScarletViolet),
        (690, SwShRestorationDonor.ScarletViolet),
        .. Enumerable.Range(827, 93).Where(SwShMoveDonor.HasNativeMechanics)
            .Select(id => (id, (SwShRestorationDonor?)SwShRestorationDonor.ScarletViolet)),
        (920, SwShRestorationDonor.LegendsZA)
    ];

    // Legacy moves with custom events also need the expanded dispatch and its event storage.
    internal static bool RequiresExpansion(int id) => id > LastOriginalId || id is 49 or 82 or 128 or 171 or 228 or 318 or 466 or 671;

    // Nightmare's disabled Gen 8 row still requests an unsupported status.
    // Its private callbacks apply and clear it. Keep all unrelated edits and
    // restore only fields still owned by this installation when removing.
    internal static SwShMoveDataRecord EnableRestoration(SwShMoveDataRecord record)
    {
        if (record.MoveId != 171)
            return record with { CanUseMove = true };
        if (record.Core.Quality != 1 || record.Secondary is not { EffectSequence: 107, Inflict: 9 })
            throw new InvalidDataException("Nightmare's original effect was changed. Review move 171 before restoring.");
        return record with
        {
            CanUseMove = true,
            Core = record.Core with { Quality = 13 },
            Secondary = record.Secondary with { Inflict = 0, EffectSequence = 0 }
        };
    }

    internal static SwShMoveDataRecord RemoveRestoration(SwShMoveDataRecord record, bool previouslyEnabled)
    {
        if (record.MoveId != 171)
            return record with { CanUseMove = previouslyEnabled };
        return record with
        {
            CanUseMove = previouslyEnabled,
            Core = record.Core.Quality == 13 ? record.Core with { Quality = 1 } : record.Core,
            Secondary = record.Secondary with
            {
                Inflict = record.Secondary.Inflict == 0 ? (ushort)9 : record.Secondary.Inflict,
                EffectSequence = record.Secondary.EffectSequence == 0 ? (ushort)107 : record.Secondary.EffectSequence
            }
        };
    }

    public static SwShRestorationDonor? SourceFor(int id) => Moves.Single(move => move.Id == id).Donor;

    public static string SourceLabel(int id) => SourceFor(id) switch
    {
        SwShRestorationDonor.LegendsArceus => "Legends Arceus",
        SwShRestorationDonor.ScarletViolet => "Scarlet / Violet",
        SwShRestorationDonor.LegendsZA => "Legends Z-A",
        _ => "Sword / Shield"
    };

    internal static IReadOnlyDictionary<string, byte[]> Prepare(
        ProjectGame game, IReadOnlyCollection<int> selectedIds, bool expand,
        Func<string, byte[]?> readBase, Func<string, byte[]?> readEffective,
        IReadOnlyDictionary<int, SwShMovePackage> packages)
    {
        ArgumentNullException.ThrowIfNull(selectedIds);
        ArgumentNullException.ThrowIfNull(readBase);
        ArgumentNullException.ThrowIfNull(readEffective);
        if (game is not (ProjectGame.Sword or ProjectGame.Shield))
            throw new ArgumentOutOfRangeException(nameof(game));
        var selected = selectedIds.ToHashSet();
        if (selected.Count != selectedIds.Count || selected.Any(id => !Moves.Any(move => move.Id == id)))
            throw new ArgumentException("Select each supported move at most once.", nameof(selectedIds));

        var output = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if (!expand && selected.Count == 0)
            return output;

        byte[] Read(string path) => readEffective(path) ?? throw new InvalidDataException($"Missing move source file {path}.");
        void AddNew(string path, byte[] bytes)
        {
            if (readEffective(path) is { } existing)
            {
                if (!existing.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException($"Move restoration would replace an existing file at {path}.");
                return;
            }
            output.Add(path, bytes);
        }

        if (expand || selected.Contains(301))
        {
            var source = Read(Main);
            var updated = SwShMoveTablePatcher.Install(source, game, expand, selected.Contains(301));
            if (!ReferenceEquals(source, updated))
                output.Add(Main, updated);
        }

        foreach (var (id, donor) in Moves)
        {
            if (!selected.Contains(id))
                continue;
            SwShMoveRestorationFailure.During("overlay", id, () => AddMove(id, donor));
        }

        void AddMove(int id, SwShRestorationDonor? donor)
        {
            byte category;
            if (id <= LastOriginalId)
            {
                var file = ParseMove(id, Read(MovePath(id)));
                category = file.Record.Core.Category;
                if (!file.Record.CanUseMove || id == 171)
                    output.Add(MovePath(id), file.WriteEdited(EnableRestoration(file.Record)));
            }
            else category = ParseMove(id, packages[id].Record!).Record.Core.Category;

            if (id == 128)
            {
                var (initial, turn) = SwShMovePresentation.Clamp(category, Read);
                AddNew(SequencePath(id), initial);
                AddNew(ClampTurnPath, turn);
            }
            else if (donor is null)
                AddNew(SequencePath(id), SwShMovePresentation.Native(id, category, Read));
            else
            {
                var assets = packages[id].Assets;
                var attack = SwShMovePresentation.WithAttackMotion(assets[0], id, category);
                // Razor Wind loads a separate sequence on the second turn.
                if (id == 13) AddNew(AuxiliaryPath(id), attack);
                AddNew(SequencePath(id), id == 13 ? SwShMovePresentation.RazorWindCharge(attack) : attack);
                for (var index = 1; index < assets.Length; index++)
                {
                    var path = SwShMovePackage.PathFor(id, index);
                    if (index == 1 && readBase(path) is { } bank && bank.AsSpan().SequenceEqual(readEffective(path)))
                        output.Add(path, assets[index]);
                    else
                        AddNew(path, assets[index]);
                }
            }
        }

        if (expand)
        {
            var timings = Read(SwShMoveAnnouncementTable.Path);
            var extended = SwShMoveAnnouncementTable.Expand(timings);
            if (!ReferenceEquals(timings, extended))
                output.Add(SwShMoveAnnouncementTable.Path, extended);

            // All slots, even unavailable ones, require a valid record at startup.
            var template = BaseTemplate(readBase);
            for (var id = LastOriginalId + 1; id <= LastId; id++)
            {
                var path = MovePath(id);
                var existing = readEffective(path);
                if (!selected.Contains(id) && existing != null) continue;
                var placeholder = Placeholder(template, id);
                if (existing != null && !existing.AsSpan().SequenceEqual(placeholder))
                    throw new InvalidDataException($"Move slot {id} is already in use.");
                output.Add(path, selected.Contains(id) ? packages[id].Record! : placeholder);
            }
        }

        foreach (var language in SwShGameTextLanguage.SupportedMessageLanguages)
        {
            var descriptions = SwShMoveDescriptions.For(language);
            UpdateText("wazainfo", ["WAZAINFO"]);
            if (expand)
            {
                UpdateText("wazaname", ["WAZANAME"]);
                // Trainer, wild, partner and player announcements are prewritten.
                // A name in wazaname alone leaves an empty battle text box.
                UpdateText("btl_attack", ["ATKMSG_M", "ATKMSG_Y", "ATKMSG_E", "ATKMSG_T"]);
            }

            void UpdateText(string name, string[] prefixes)
            {
                var path = SwShGameTextLanguage.CommonMessagePath(language, name + ".dat");
                var text = SwShGameTextFile.Parse(Read(path));
                var lines = text.Lines.ToList();
                var baseline = SwShGameTextFile.Parse(readBase(path) ?? throw new InvalidDataException($"Missing base text {path}."));
                var originalCount = (LastOriginalId + 1) * prefixes.Length;
                var expandedCount = (LastId + 1) * prefixes.Length;
                if (baseline.Lines.Count != originalCount || (lines.Count != originalCount && lines.Count != expandedCount))
                    throw new InvalidDataException($"Unexpected move text count in {path}.");

                if (name == "wazainfo")
                {
                    foreach (var id in selected.Where(id => id <= LastOriginalId))
                    {
                        if (lines[id].Text == baseline.Lines[id].Text)
                            lines[id] = lines[id] with { Text = packages.TryGetValue(id, out var package)
                                ? package.Descriptions[language] : descriptions[id] };
                    }
                }
                if (expand)
                {
                    var keyPath = Path.ChangeExtension(path, ".tbl");
                    var currentKeys = SwShAhtbFile.Parse(Read(keyPath)).Entries;
                    var (originalKeys, keys) = ExtensionKeys(name, prefixes, keyPath, readBase);
                    if (!currentKeys.SequenceEqual(keys))
                    {
                        if (!currentKeys.SequenceEqual(originalKeys))
                            throw new InvalidDataException($"Conflicting move text keys in {keyPath}.");
                        var keyBytes = new SwShAhtbFile(keys).Write();
                        if (!SwShAhtbFile.Parse(keyBytes).Entries.SequenceEqual(keys))
                            throw new InvalidDataException($"Could not preserve move text keys in {keyPath}.");
                        output.Add(keyPath, keyBytes);
                    }
                    while (lines.Count < expandedCount)
                        lines.Add(baseline.Lines[prefixes.Length + lines.Count % prefixes.Length] with { Text = "-" });
                    var firstName = name == "btl_attack" ? FirstMoveName(language, readBase) : "";
                    foreach (var id in selected.Where(id => id > LastOriginalId))
                    {
                        var package = packages[id];
                        for (var i = 0; i < prefixes.Length; i++)
                        {
                            var offset = id * prefixes.Length + i;
                            var expected = baseline.Lines[prefixes.Length + i] with { Text = "-" };
                            if (lines[offset] != expected)
                                throw new InvalidDataException($"Conflicting text for move {id} in {path}.");
                            lines[offset] = expected with { Text = ImportedLine(name, i, baseline, firstName,
                                package.Names![language], package.Descriptions[language]) };
                        }
                    }
                }
                if (text.Lines.SequenceEqual(lines))
                    return;

                var bytes = lines.Count == text.Lines.Count
                    ? text.WritePreserving(lines)
                    : text.WriteStructural(lines, GameTextNullLineEncoding.LegacyCountOne);
                if (!SwShGameTextFile.Parse(bytes).Lines.SequenceEqual(lines))
                    throw new InvalidDataException($"Could not preserve move text in {path}.");
                output.Add(path, bytes);
            }
        }
        return output;
    }

    internal static SwShMoveDataFile BaseTemplate(Func<string, byte[]?> readBase) =>
        ParseMove(1, readBase(MovePath(1)) ?? throw new InvalidDataException("Missing base move 1."));

    internal static byte[] Placeholder(SwShMoveDataFile template, int id) =>
        template.WriteEdited(template.Record with { MoveId = (uint)id, CanUseMove = false });

    internal static string FirstMoveName(string language, Func<string, byte[]?> readBase) =>
        SwShGameTextFile.Parse(readBase(SwShGameTextLanguage.CommonMessagePath(language, "wazaname.dat"))
            ?? throw new InvalidDataException()).Lines[1].Text;

    internal static string ImportedLine(string table, int index, SwShGameTextFile baseline, string firstName,
        string name, string info) => table switch
    {
        "wazainfo" => info,
        "wazaname" => name,
        "btl_attack" when firstName.Length > 0 && baseline.Lines[4 + index].Text.Contains(firstName, StringComparison.Ordinal)
            => baseline.Lines[4 + index].Text.Replace(firstName, name, StringComparison.Ordinal),
        _ => throw new InvalidDataException("The battle announcement has an unexpected format.")
    };

    internal static (IReadOnlyList<SwShAhtbEntry> Original, List<SwShAhtbEntry> Expanded) ExtensionKeys(
        string name, string[] prefixes, string keyPath, Func<string, byte[]?> readBase)
    {
        var originalCount = (LastOriginalId + 1) * prefixes.Length;
        var originalKeys = SwShAhtbFile.Parse(readBase(keyPath)
            ?? throw new InvalidDataException($"Missing base text keys {keyPath}.")).Entries;
        if (originalKeys.Count != originalCount + 1 || originalKeys[^1].Name != $"msg_{name}_max")
            throw new InvalidDataException($"Unexpected base move text keys in {keyPath}.");

        var keys = originalKeys.ToList();
        for (var id = LastOriginalId + 1; id <= LastId; id++)
        {
            foreach (var prefix in prefixes)
            {
                var key = $"{prefix}_{id:D3}";
                keys.Insert(keys.Count - 1, new(SwShGfPackFile.HashFnv1a64(key), key));
            }
        }
        return (originalKeys, keys);
    }

    internal static SwShMoveDataFile ParseMove(int id, byte[] bytes)
    {
        var file = SwShMoveDataFile.Parse(bytes);
        if (file.Record.MoveId != id)
            throw new InvalidDataException($"Expected move {id} in {MovePath(id)}, found {file.Record.MoveId}.");
        return file;
    }

    internal static string MovePath(int id) => $"{SwShMoveDataFile.MoveDataRelativeDirectory}/waza{id:D4}.wazabin";
    internal static string SequencePath(int id) => $"romfs/bin/battle/waza/sequence/ew{id:D3}.bseq";
}
