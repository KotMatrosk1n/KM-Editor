// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using KM.Formats.SwSh;

namespace KM.SwSh.Gifts;

internal sealed record SwShStarterPresentationText(string Path, string Language, SwShGameTextFile Source,
    SwShGameTextFile Vanilla, IReadOnlyList<SwShGameTextLine> Names, IReadOnlyList<SwShGameTextLine> BaseNames,
    SwShStarterPresentationText.Row[] Rows, SwShStarterIntroduction? Introduction)
{
    internal enum Kind { Introduction, Description, Name, Question, Cry, Defeat }
    internal readonly record struct Row(int Slot, int Index, Kind Kind);

    // Index each line by gift slot. The introduction and selection lists use different orders.
    internal static IEnumerable<(string Path, Row[] Rows)> Files(string language)
    {
        yield return (SwShGameTextLanguage.ScriptMessagePath(language, "main_event_0070.dat"),
            [new(0, 4, Kind.Introduction), new(1, 5, Kind.Introduction), new(2, 6, Kind.Introduction),
             new(0, 16, Kind.Name), new(1, 14, Kind.Name), new(2, 15, Kind.Name)]);
        yield return (SwShGameTextLanguage.ScriptMessagePath(language, "main_event_0080.dat"),
            [new(0, 5, Kind.Description), new(1, 3, Kind.Description), new(2, 4, Kind.Description),
             new(0, 14, Kind.Question), new(1, 12, Kind.Question), new(2, 13, Kind.Question)]);
        yield return (SwShGameTextLanguage.CommonMessagePath(language, "trmsg.dat"),
            [new(0, 297, Kind.Defeat), new(1, 298, Kind.Defeat), new(2, 299, Kind.Defeat)]);
        yield return (SwShGameTextLanguage.ScriptMessagePath(language, "main_event_0180.dat"),
            [new(0, 2, Kind.Cry), new(1, 0, Kind.Cry), new(2, 1, Kind.Cry),
             new(0, 10, Kind.Cry), new(1, 8, Kind.Cry), new(2, 9, Kind.Cry)]);
    }

    internal string Generate(Row row, SwShStarterIdentity identity)
    {
        var original = SwShStarterPresentationScript.Original[row.Slot];
        var line = Vanilla.Lines[row.Index].Text;
        if (identity == original) return line;
        var name = Name(Names, identity.Species);
        return row.Kind switch
        {
            Kind.Introduction => Introduction!.Render(line, original, Name(BaseNames, original.Species), identity, name),
            Kind.Name => name,
            Kind.Cry => name + "!",
            Kind.Defeat => ReplaceName(line, Name(BaseNames, original.Species), name),
            _ => Create(Language, name, row.Kind == Kind.Question, line),
        };
    }

    internal bool MatchesGenerated(Row row, SwShStarterIdentity identity, string current)
    {
        if (row.Kind != Kind.Introduction) return current == Generate(row, identity);
        var original = SwShStarterPresentationScript.Original[row.Slot];
        if (identity == original) return false;
        var name = Name(Names, identity.Species);
        var line = Vanilla.Lines[row.Index].Text;
        // Recognize the previous neutral wording and exact introductions from before a type edit.
        return current == Create(Language, name, false, line)
            || Introduction!.Matches(current, line, original, Name(BaseNames, original.Species), name);
    }

    private static string Name(IReadOnlyList<SwShGameTextLine> names, int species) =>
        species > 0 && species < names.Count && !string.IsNullOrWhiteSpace(names[species].Text)
            ? names[species].Text : throw new InvalidDataException("Starter species has no localized name.");

    private static string ReplaceName(string line, string original, string replacement)
    {
        // Keep Hop's localized wording, line breaks and gender controls intact.
        if (!line.Contains(original, StringComparison.Ordinal))
            throw new InvalidDataException("Starter battle dialogue has an unsupported name layout.");
        return line.Replace(original, replacement, StringComparison.Ordinal);
    }

    private static string Create(string language, string name, bool question, string original)
    {
        var body = (language, question) switch
        {
            ("English", false) => $"This is {name}!",
            ("English", true) => $"Would you like {name} as your partner?",
            ("Spanish", false) => $"¡Este Pokémon es {name}!",
            ("Spanish", true) => $"¿Quieres elegir a {name}?",
            ("French", false) => $"Voici {name} !",
            ("French", true) => $"Veux-tu choisir {name} ?",
            ("German", false) => $"Das ist {name}!",
            ("German", true) => $"Möchtest du {name} wählen?",
            ("Italian", false) => $"Ecco {name}!",
            ("Italian", true) => $"Vuoi scegliere {name}?",
            ("JPN" or "JPN_KANJI", false) => $"{name}だよ！",
            ("JPN" or "JPN_KANJI", true) => $"{name}を　えらぶ？",
            ("Korean", false) => $"이 포켓몬은 {name}!",
            ("Korean", true) => $"{name}, 이 포켓몬을 선택할까?",
            ("Simp_Chinese", false) => $"这是{name}！",
            ("Simp_Chinese", true) => $"要选择{name}作为伙伴吗？",
            ("Trad_Chinese", false) => $"這是{name}！",
            ("Trad_Chinese", true) => $"要選擇{name}作為夥伴嗎？",
            _ => throw new InvalidDataException("Starter dialogue language is unsupported."),
        };
        return body + string.Concat(Regex.Matches(original, @"\[VAR 0114\([^\]]*\)\]").Select(m => m.Value));
    }
}
