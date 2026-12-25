// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using KM.Formats.SwSh;
using static KM.SwSh.MoveRestoration.SwShMoveRestoration;

namespace KM.SwSh.MoveRestoration;

public sealed partial class SwShMoveRestorationService
{
    private static string CatalogName(int id, string language)
    {
        var names = PKHeX.Core.GameInfo.GetStrings(language switch
        {
            "Spanish" => "es", "French" => "fr", "German" => "de", "Italian" => "it",
            "JPN" or "JPN_KANJI" => "ja", "Korean" => "ko", "Simp_Chinese" => "zh-Hans",
            "Trad_Chinese" => "zh-Hant", _ => "en"
        }).Move;
        return id < names.Count && !string.IsNullOrWhiteSpace(names[id]) ? names[id]
            : id == 920 ? "Nihil Light" : $"#{id}";
    }

    private static string? CheckExtension(bool expanded, Dictionary<int, Installation> installs,
        HashSet<int> removing, Func<string, Input> fileAt, Func<string, byte[]?> readBase)
    {
        var timing = fileAt(SwShMoveAnnouncementTable.Path);
        if (timing.Vanilla == null || timing.Layered != expanded ||
            (expanded && !timing.Required.AsSpan().SequenceEqual(SwShMoveAnnouncementTable.Expand(timing.Vanilla))))
            return timing.Path;
        var template = BaseTemplate(readBase);
        for (var id = LastOriginalId + 1; id <= LastId; id++)
        {
            var file = fileAt(MovePath(id));
            if (file.Vanilla != null || file.Layered != expanded) return file.Path;
            if (!expanded) continue;
            if (!installs.TryGetValue(id, out var entry))
            {
                if (!file.Required.AsSpan().SequenceEqual(Placeholder(template, id))) return file.Path;
            }
            else if (removing.Contains(id) && Convert.ToHexString(SHA256.HashData(file.Required)) != entry.RecordHash)
                return file.Path;
        }
        return null;
    }

    private static Dictionary<int, Dictionary<string, string>> MergeMoveText(
        HashSet<int> adding, HashSet<int> removing, bool shrink, Dictionary<int, Installation> installs,
        IReadOnlyDictionary<string, byte[]> overlay, Func<string, Input> fileAt,
        Func<string, byte[]?> readBase, Action<string, byte[]?> update)
    {
        var descriptions = adding.ToDictionary(id => id, _ => new Dictionary<string, string>());
        var extend = adding.Any(RequiresExpansion);
        var firstExpansion = extend && !installs.Keys.Any(RequiresExpansion);
        foreach (var key in SwShGameTextLanguage.SupportedMessageLanguages)
        {
            Merge("wazainfo", ["WAZAINFO"]);
            if (extend || removing.Any(RequiresExpansion))
            {
                Merge("wazaname", ["WAZANAME"]);
                Merge("btl_attack", ["ATKMSG_M", "ATKMSG_Y", "ATKMSG_E", "ATKMSG_T"]);
            }

            void Merge(string name, string[] prefixes)
            {
                var path = SwShGameTextLanguage.CommonMessagePath(key, name + ".dat");
                var file = fileAt(path);
                var original = SwShGameTextFile.Parse(file.Vanilla ?? throw new InvalidDataException());
                var current = SwShGameTextFile.Parse(file.Required);
                var updated = overlay.TryGetValue(path, out var bytes) ? SwShGameTextFile.Parse(bytes) : current;
                var lines = updated.Lines.ToList();
                var width = prefixes.Length;
                var count = (LastOriginalId + 1) * width;
                if (original.Lines.Count != count || (firstExpansion && current.Lines.Count != count) ||
                    (lines.Count != count && lines.Count != (LastId + 1) * width))
                    throw new InvalidDataException($"Unexpected move text size in {path}.");
                if (name == "wazainfo")
                {
                    foreach (var id in adding)
                        if (id > LastOriginalId || lines[id].Text != current.Lines[id].Text)
                            descriptions[id].Add(key, lines[id].Text);
                    foreach (var id in removing.Where(id => id <= LastOriginalId))
                        if (installs[id].Descriptions.TryGetValue(key, out var written) && lines[id].Text == written)
                            lines[id] = lines[id] with { Text = original.Lines[id].Text };
                }

                var firstName = name == "btl_attack" ? FirstMoveName(key, readBase) : "";
                foreach (var id in removing.Where(id => id > LastOriginalId))
                {
                    var entry = installs[id];
                    for (var i = 0; i < width; i++)
                    {
                        var offset = id * width + i;
                        var expected = original.Lines[width + i] with { Text = ImportedLine(name, i, original,
                            firstName, entry.Names![key], entry.Descriptions[key]) };
                        if (offset >= lines.Count || lines[offset] != expected)
                            throw SwShMoveRestorationFailure.Invalid("mergeText", "editedText", id, $"Move {id} has edited text in {path}.");
                        lines[offset] = expected with { Text = "-" };
                    }
                }

                if (shrink || firstExpansion)
                {
                    var keyPath = Path.ChangeExtension(path, ".tbl");
                    var (baseKeys, extendedKeys) = ExtensionKeys(name, prefixes, keyPath, readBase);
                    if (!SwShAhtbFile.Parse(fileAt(keyPath).Required).Entries.SequenceEqual(shrink ? extendedKeys : baseKeys))
                        throw new InvalidDataException($"Move text keys were modified in {keyPath}.");
                    if (shrink)
                    {
                        update(keyPath, null);
                        for (var i = count; i < lines.Count; i++)
                            if (lines[i] != (original.Lines[width + i % width] with { Text = "-" }))
                                throw new InvalidDataException($"Unused move slot has custom text in {path}.");
                        lines.RemoveRange(count, lines.Count - count);
                    }
                }
                if (lines.SequenceEqual(current.Lines)) return;
                var output = lines.SequenceEqual(original.Lines) ? file.Vanilla
                    : lines.SequenceEqual(updated.Lines) ? bytes!
                    : lines.Count == updated.Lines.Count ? updated.WritePreserving(lines)
                    : updated.WriteStructural(lines, GameTextNullLineEncoding.LegacyCountOne);
                if (!SwShGameTextFile.Parse(output).Lines.SequenceEqual(lines))
                    throw new InvalidDataException($"Move text failed verification in {path}.");
                update(path, output);
            }
        }
        return descriptions;
    }
}
