// SPDX-License-Identifier: GPL-3.0-only

using KM.Formats.SwSh;

namespace KM.SwSh.DynamicGymLeaders;

internal static class SwShGymLeaderMessages
{
    private static string Question(string language, bool opal) => language switch
    {
        "English" => opal ? "Who will you challenge, child?" : "Which Gym Leader will you take on?",
        "Spanish" => opal ? "¿A quién vas a retar, criatura?" : "¿A qué Líder de Gimnasio vas a retar?",
        "French" => opal ? "Qui vas-tu défier, mon petit ?" : "Quel Champion vas-tu affronter ?",
        "German" => opal ? "Wen forderst du heraus, mein Kind?" : "Gegen wen trittst du in der Arena an?",
        "Italian" => opal ? "Allora, chi vuoi sfidare?" : "Quale Capopalestra sfiderai?",
        "JPN" => opal ? "あんたは　どっちに　いどむんだい？" : "どっちの　ジムリーダーに　いどむんだ？",
        "JPN_KANJI" => opal ? "あんたは　どっちに　挑むんだい？" : "どっちの　ジムリーダーに　挑むんだ？",
        "Korean" => opal ? "넌 누구에게 도전할 거니?" : "어느 체육관 관장에게 도전할 거야?",
        "Simp_Chinese" => opal ? "孩子，你要挑战谁呢？" : "你要挑战哪位道馆馆主？",
        "Trad_Chinese" => opal ? "孩子，你想挑戰誰呢？" : "你要挑戰哪位道館館主？",
        _ => throw new InvalidDataException("Unsupported Gym message language.")
    };

    public static void AddChanges(GymRoute route, string language, GymFile table, GymFile data,
        byte[] nameTable, byte[] nameData, List<GymChange> changes)
    {
        var prompt = route.Stow ? 7 : 0;
        var key = route.Stow ? "main_event_0950_leader_08" : "main_event_1230_rival_01";
        var tag = route.Stow ? "[VAR 0114(0013)]" : "[VAR 0114(0005)]";
        var suffix = @"\c\n" + Question(language, route.Stow);
        var original = SwShGameTextFile.Parse(data.Vanilla).Lines;
        var keys = SwShAhtbFile.Parse(table.Vanilla).Entries.ToList();
        if (original.Count <= prompt || keys.Count != original.Count + 1 || keys[prompt].Name != key
            || !keys[^1].Name.EndsWith("_max", StringComparison.Ordinal)
            || !original[prompt].Text.EndsWith(tag, StringComparison.Ordinal))
            throw new InvalidDataException("Unsupported Gym dialogue bank.");

        var nameKeys = SwShAhtbFile.Parse(nameTable).Entries.ToList();
        var names = SwShGameTextFile.Parse(nameData).Lines;
        var options = new List<SwShGameTextLine>();
        for (var index = 0; index < 2; index++)
        {
            var at = nameKeys.FindIndex(entry => entry.Name == route.NameKey(index));
            if (at < 0 || at >= names.Count || string.IsNullOrWhiteSpace(names[at].Text))
                throw new InvalidDataException("Missing localized Gym Leader name.");
            var menuKey = route.MenuKey(index);
            keys.Insert(keys.Count - 1, new SwShAhtbEntry(SwShGfPackFile.HashFnv1a64(menuKey), menuKey));
            options.Add(new(names[at].Text, 0));
        }

        var expanded = new SwShAhtbFile(keys).Write();
        if (!SwShAhtbFile.Parse(expanded).Entries.SequenceEqual(keys))
            throw new InvalidDataException("Gym dialogue keys did not round trip.");
        changes.Add(new(table, table.Vanilla, expanded));

        // Keep existing edits to the original lines when adding or removing the prompt.
        var text = SwShGameTextFile.Parse(data.Source);
        var lines = text.Lines.ToList();
        var installed = lines.Count == original.Count + 2;
        if (installed)
        {
            if (!lines.TakeLast(2).SequenceEqual(options) || !lines[prompt].Text.EndsWith(suffix + tag, StringComparison.Ordinal))
                throw new InvalidDataException("The Gym choice text has been modified.");
            lines.RemoveRange(original.Count, 2);
            lines[prompt] = lines[prompt] with { Text = lines[prompt].Text[..^(suffix.Length + tag.Length)] + tag };
        }
        if (lines.Count != original.Count || !lines[prompt].Text.EndsWith(tag, StringComparison.Ordinal)
            || lines[prompt].Text.Contains(suffix, StringComparison.Ordinal))
            throw new InvalidDataException("Incompatible Gym dialogue.");

        byte[] Encode()
        {
            var bytes = text.WriteStructural(lines, GameTextNullLineEncoding.PayloadCountTwo);
            if (!SwShGameTextFile.Parse(bytes).Lines.SequenceEqual(lines))
                throw new InvalidDataException("Gym text did not round trip.");
            return bytes;
        }

        var off = !installed ? data.Source : lines.SequenceEqual(original) ? data.Vanilla : Encode();
        lines[prompt] = lines[prompt] with { Text = lines[prompt].Text[..^tag.Length] + suffix + tag };
        lines.AddRange(options);
        changes.Add(new(data, off, installed ? data.Source : Encode()));
    }
}
