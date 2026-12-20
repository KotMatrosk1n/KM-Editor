// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.Core.Projects;
using KM.Formats.SwSh;
using KM.ZA.Data;
using KM.ZA.Workflows;

namespace KM.ZA.Missions;

internal static class ZaMissionDialogue
{
    internal static void UpdateMain35(OpenedProject project, ZaWorkflowFileSource files, ZaMissionPokemonData data,
        int previous, int selected) =>
        Update(project, files, data, "script/main_08_01", "msg_Ev_m08_5300_talk_01", (language, prompt, _, speciesName) =>
        {
            const int OriginalSpecies = 681;
            var prefix = Prefix(previous);
            if (!prompt.StartsWith(prefix, StringComparison.Ordinal))
                prefix = Prefix(OriginalSpecies);
            // Leave custom dialogue alone if it no longer uses the mission's opening phrase.
            if (!prompt.StartsWith(prefix, StringComparison.Ordinal))
                return prompt;
            var replacement = Prefix(selected);
            if (prefix == replacement)
                return prompt;

            return replacement + prompt[prefix.Length..];

            string Prefix(int id)
            {
                var name = speciesName(id);
                return language switch
                {
                    "English" => id == OriginalSpecies ? $"An {name} floats in the way" : $"{name} blocks the way",
                    "Italian" or "LATAM" when id == OriginalSpecies => $"Un {name}",
                    "Korean" => name + (name[^1] is >= '가' and <= '힣' && (name[^1] - '가') % 28 != 0 ? "이" : "가"),
                    _ => name
                };
            }
        });

    internal static void UpdateSide104(OpenedProject project, ZaWorkflowFileSource files, ZaMissionPokemonData data,
        int previous, int scene, int selected)
    {
        Update(project, files, data, "common/trmsg", "TRID_EV_SUB_064_010_LOSE",
            (language, prompt, original, speciesName) => Replace(language, prompt, original, speciesName, true));
        Update(project, files, data, "script/sub_064", "msg_Ev_sub_064_020_talk_01",
            (language, prompt, original, speciesName) => Replace(language, prompt, original, speciesName, false));

        string Replace(string language, string prompt, string original, Func<int, string> speciesName, bool defeat)
        {
            const int Pinsir = 127;
            var name = speciesName(Pinsir);
            if (!original.Contains(name, StringComparison.Ordinal))
                return prompt;

            // Match the game's line or one we previously generated. Never overwrite custom dialogue.
            if (prompt != original && prompt != Render(previous) && prompt != Render(scene))
                return prompt;
            return Render(selected);

            string Render(int id)
            {
                if (id == Pinsir)
                    return original;

                // A replacement can win or lose without ever Mega Evolving. Keep the name neutral.
                var text = defeat ? original : language switch
                {
                    "English" => original.Replace(@"\nGreat job with that Mega Evolution!", ""),
                    "French" => original.Replace(@"\nTu t’es bien défendu avec ta Méga-Évolution !", ""),
                    "German" => original.Replace(" für die tolle Mega-Entwicklung", ""),
                    "JPN" or "JPN_KANJI" => original.Replace("メガシンカした", ""),
                    "Korean" => original.Replace("메가진화한 ", ""),
                    "Simp_Chinese" => original.Replace("超级进化的", ""),
                    "Trad_Chinese" => original.Replace("超級進化的", ""),
                    _ => original
                };
                var prefix = language switch
                {
                    "English" => "Mega ",
                    "Spanish" or "LATAM" or "German" => "Mega-",
                    "Italian" => "Mega",
                    "JPN" or "JPN_KANJI" => "メガ",
                    "Korean" => "메가",
                    "Simp_Chinese" => "超级",
                    "Trad_Chinese" => "超級",
                    _ => ""
                };
                var replacement = speciesName(id);
                if (language == "Korean" && defeat && replacement[^1] is >= '가' and <= '힣' && (replacement[^1] - '가') % 28 != 0)
                    text = text.Replace(name + "를", name + "을");
                return text.Replace(prefix + name, name).Replace(name, replacement);
            }
        }
    }

    private static void Update(OpenedProject project, ZaWorkflowFileSource files, ZaMissionPokemonData data,
        string file, string key, Func<string, string, string, Func<int, string>, string> replace)
    {
        try { UpdateText(project, files, data, file, key, replace); }
        catch (Exception ex) when (ZaMissionPokemonWorkflowService.IsSourceFailure(ex))
        {
            throw TextFailure(ex);
        }
    }

    private static InvalidDataException TextFailure(Exception ex) =>
        DiagnosticFailure.Invalid("KM-ZA-MISSION-POKEMON-TEXT-UNAVAILABLE", "Check the localized mission text.", cause: ex);

    private static void UpdateText(OpenedProject project, ZaWorkflowFileSource files, ZaMissionPokemonData data,
        string file, string key, Func<string, string, string, Func<int, string>, string> replace)
    {
        foreach (var language in ZaGameTextLanguage.SupportedMessageLanguages)
        {
            var path = $"{ZaDataPaths.MessageRoot}/{language}/{file}.dat";
            var messages = files.Read(project, path);
            var keys = files.Read(project, Path.ChangeExtension(path, ".tbl"));
            var names = files.ReadBase(project, ZaDataPaths.PokemonNames(language));
            var species = SwShGameTextFile.Parse(names.Bytes).Lines;
            var text = SwShGameTextFile.Parse(messages.Bytes);
            var entries = SwShAhtbFile.Parse(keys.Bytes).Entries;
            var index = entries.Select((entry, i) => (entry.Name, i)).Single(pair => pair.Name == key).i;
            if (index >= text.Lines.Count)
                throw new InvalidDataException("Missing mission dialogue.");

            var lines = text.Lines.ToArray();
            var original = files.ReadBase(project, path);
            var originalText = SwShGameTextFile.Parse(original.Bytes).Lines;
            if (index >= originalText.Count)
                throw new InvalidDataException("Missing original mission dialogue.");
            var updated = replace(language, lines[index].Text, originalText[index].Text, SpeciesName);
            if (updated == lines[index].Text)
                continue;
            lines[index] = lines[index] with { Text = updated };
            data.Writes[path] = () =>
            {
                try { return text.WritePreserving(lines, GameTextNullLineEncoding.PayloadCountTwo); }
                catch (Exception ex) when (ZaMissionPokemonWorkflowService.IsSourceFailure(ex)) { throw TextFailure(ex); }
            };
            data.DialogueSources[path] = [ZaWorkflowFileSource.CreateReference(messages),
                ZaWorkflowFileSource.CreateReference(keys), ZaWorkflowFileSource.CreateReference(names),
                ZaWorkflowFileSource.CreateReference(original)];

            string SpeciesName(int id)
            {
                if ((uint)id >= species.Count || string.IsNullOrWhiteSpace(species[id].Text))
                    throw new InvalidDataException("Missing mission species name.");
                return species[id].Text;
            }
        }
    }
}
