// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using KM.Core.Files;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.MainMissions;

internal static class ZaMainMission20Dialogue
{
    private const string CutsceneKey = "msg_Ev_m06_2920_talk_20";
    private const string FollowUpKey = "msg_Ev_m06_2920_talk_22";

    private static readonly (string Language, Phrase Cutscene, Phrase FollowUp)[] Localizations =
    [
        ("English", new("look after it and", "look after {0} and"),
            new("chasing Gengar out of its home... I think\\nwe", "chasing {0} out of its home...\\nI think we")),
        ("Spanish", new("¿Y si me hago cargo yo?", "¿Y si me hago cargo de {0}?"),
            new("echar a Gengar de", "echar a {0} de")),
        ("French", new("Laissez-le.", "Je vais garder {0}."),
            new("chasser cet Ectoplasma,", "chasser {0},")),
        ("German", new("kümmere mich selbst um Gengar.", "kümmere mich selbst um {0}."),
            new("das Gengar zu", "{0} zu")),
        ("Italian", new("Ci penso io, lei non si preoccupi!", "Mi occuperò di {0}, non si preoccupi!"),
            new("quest’ultimo Gengar...", "{0}...")),
        ("JPN", new("{自分|じぶん}が\\n", "{{自分|じぶん}}が{0}の\\n"),
            new("ゲンガーを", "{0}を")),
        ("JPN_KANJI", new("{自分|じぶん}が\\n", "{{自分|じぶん}}が{0}の\\n"),
            new("ゲンガーを", "{0}を")),
        ("Korean", new("이 아이는 제가", "{0}도 제가"),
            new("돌아온 팬텀을\\n쫓아내는 건", "돌아온 {0}에게\\n나가라고 하는 건")),
        ("LATAM", new("¿Y si me hago cargo yo?", "¿Y si me hago cargo de {0}?"),
            new("echar a Gengar de", "echar a {0} de")),
        ("Simp_Chinese", new("我来观察一下它吧。", "我来观察一下{0}吧。"),
            new("回来的耿鬼赶走", "回来的{0}赶走")),
        ("Trad_Chinese", new("我來看看牠的情況吧。", "我來看看{0}的情況吧。"),
            new("回來了的耿鬼趕走", "回來了的{0}趕走")),
    ];

    internal static IReadOnlyList<DialogueWrite> CreateWrites(OpenedProject project, ZaWorkflowFileSource files,
        ProjectFileReference script, ZaMainMission20Slot slot, ZaMainMission20Pokemon selected)
    {
        var writes = new List<DialogueWrite>();
        foreach (var (language, cutscene, followUp) in Localizations)
        {
            var path = $"{ZaDataPaths.MessageRoot}/{language}/script/main_06_01.dat";
            var data = files.Read(project, path);
            var keys = files.Read(project, Path.ChangeExtension(path, ".tbl"));
            var sources = new List<ProjectFileReference>
            {
                script, ZaWorkflowFileSource.CreateReference(data), ZaWorkflowFileSource.CreateReference(keys),
            };
            var text = SwShGameTextFile.Parse(data.Bytes);
            string? GetName(ZaMainMission20Pokemon pokemon) => pokemon == slot.OriginalPokemon
                ? null
                : GetPokemonName(project, files, language, pokemon, sources);
            var desired = GetName(selected);
            var previous = GetName(slot.Pokemon);
            var entries = SwShAhtbFile.Parse(keys.Bytes).Entries;
            var lines = text.Lines.ToArray();
            var cutsceneChanged = UpdateLine(CutsceneKey, cutscene);
            var followUpChanged = UpdateLine(FollowUpKey, followUp);
            if (!cutsceneChanged && !followUpChanged)
                continue;

            var output = new ZaWorkflowFileWrite(path, text.WritePreserving(lines, GameTextNullLineEncoding.PayloadCountTwo));
            writes.Add(new(output, sources.Distinct().ToArray()));

            bool UpdateLine(string key, Phrase phrase)
            {
                var index = FindKey(entries, key);
                if (index < 0 || index >= lines.Length)
                    throw new InvalidDataException($"Post-battle dialogue {key} is missing in {language}.");

                var line = lines[index];
                var replacement = phrase.ForName(desired);
                if (line.Text.Contains(replacement, StringComparison.Ordinal))
                    return false;

                var existing = phrase.ForName(previous);
                // A project saved before dialogue was linked may still have the stock phrase.
                if (!line.Text.Contains(existing, StringComparison.Ordinal))
                    existing = phrase.Original;
                var start = line.Text.IndexOf(existing, StringComparison.Ordinal);
                if (start < 0 || line.Text.IndexOf(existing, start + existing.Length, StringComparison.Ordinal) >= 0)
                    throw new InvalidDataException($"Post-battle dialogue {key} has a conflicting edit in {language}.");

                lines[index] = line with { Text = line.Text.Remove(start, existing.Length).Insert(start, replacement) };
                return true;
            }
        }
        return writes;
    }

    private static string GetPokemonName(OpenedProject project, ZaWorkflowFileSource files, string language,
        ZaMainMission20Pokemon pokemon, List<ProjectFileReference> sources)
    {
        SwShGameTextFile ReadNames(string path)
        {
            // Stable game labels also let us recognize dialogue written by an earlier selection.
            var source = files.ReadBase(project, path);
            sources.Add(ZaWorkflowFileSource.CreateReference(source));
            return SwShGameTextFile.Parse(source.Bytes);
        }

        var species = ReadNames(ZaDataPaths.PokemonNames(language)).Lines;
        if (pokemon.Species >= species.Count || string.IsNullOrWhiteSpace(species[pokemon.Species].Text))
            throw new InvalidDataException($"The selected Pokémon has no species name in {language}.");
        var name = species[pokemon.Species].Text;
        if (pokemon.Form == 0)
            return name;

        var path = $"{ZaDataPaths.MessageRoot}/{language}/common/zkn_form";
        var keys = files.ReadBase(project, path + ".tbl");
        sources.Add(ZaWorkflowFileSource.CreateReference(keys));
        var entries = SwShAhtbFile.Parse(keys.Bytes).Entries;
        var index = FindKey(entries, string.Create(CultureInfo.InvariantCulture, $"ZKN_FORM_{pokemon.Species:D3}_{pokemon.Form:D3}"));
        if (index < 0)
            return name;

        var forms = ReadNames(path + ".dat").Lines;
        if (index >= forms.Count)
            throw new InvalidDataException($"The Pokémon form name table is out of sync in {language}.");
        var form = forms[index].Text;
        if (string.IsNullOrWhiteSpace(form))
            return name;
        if (form.Contains(name, StringComparison.Ordinal))
            return form;

        return (language, form) switch
        {
            ("English", "Alolan Form") => $"Alolan {name}",
            ("English", "Galarian Form") => $"Galarian {name}",
            ("English", "Hisuian Form") => $"Hisuian {name}",
            ("English", "Paldean Form") => $"Paldean {name}",
            _ => $"{name} ({form})",
        };
    }

    private static int FindKey(IReadOnlyList<SwShAhtbEntry> entries, string key)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Name == key)
                return i;
        }
        return -1;
    }

    private sealed record Phrase(string Original, string Template)
    {
        internal string ForName(string? name) => name is null
            ? Original
            : string.Format(CultureInfo.InvariantCulture, Template, name);
    }

    internal sealed record DialogueWrite(ZaWorkflowFileWrite Output, ProjectFileReference[] Sources);
}
