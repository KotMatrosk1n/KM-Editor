// SPDX-License-Identifier: GPL-3.0-only
using KM.Formats.SwSh;
using KM.Core.Projects;
using KM.Formats.PLA;
using KM.SwSh.Restoration;
using static KM.SwSh.MoveRestoration.SwShMoveRestorationFailure;

namespace KM.SwSh.MoveRestoration;

/// <summary>Batch-scoped conversion from the selected donor's own presentation resources.</summary>
public sealed class SwShMoveConversion(SwShRestorationDonor donor, string root,
    Func<string, byte[]> readDonor, Func<string, byte[]> readBase)
{
    private SwShBseqFile? layout;
    private SwShMoveSound? sounds;

    private IReadOnlyDictionary<string, byte[]> PreparePresentation(int id, byte category)
    {
        if (!HasSource(id, donor))
            throw new InvalidDataException($"Move {id} has no mapped presentation in {donor}.");
        var timeline = During("timeline", id, () => SwShMoveTimeline.Read(id, donor, readDonor));
        layout ??= During("animationTemplate", id, () => SwShBseqFile.Parse(readBase(SwShMoveRestoration.SequencePath(1))));
        var bank = During("sound", id, () =>
        {
            sounds ??= new(root, donor, readBase("romfs/bin/sound/NX64/wwise/bank/ew001.bnk"));
            return sounds.Convert(id, timeline.SelectMany(part => part.Audio).ToArray());
        });
        return During("effects", id, () => SwShMovePresentation.Convert(id, category, timeline, readDonor, layout, bank));
    }

    public Dictionary<int, string> Stage(ProjectPaths paths, IReadOnlyCollection<int> ids)
    {
        var source = new SwShMoveDonor((_, path) => readDonor(path));
        var names = ids.Where(id => id > SwShMoveRestoration.LastOriginalId)
            .ToDictionary(id => id, _ => new Dictionary<string, string>());
        var version = names.Count == 0 ? 0 : During("moveTemplate", 0, () =>
            SwShMoveRestoration.ParseMove(1, readBase(SwShMoveRestoration.MovePath(1))).Record.Version, donor);
        var descriptions = ids.ToDictionary(id => id, _ => new Dictionary<string, string>());
        foreach (var language in SwShGameTextLanguage.SupportedMessageLanguages)
        {
            var local = SwShMoveDescriptions.For(language);
            var missing = ids.Where(id => !local.ContainsKey(id)).ToArray();
            foreach (var id in ids.Except(missing))
                descriptions[id][language] = local[id];
            if (missing.Length == 0 && names.Count == 0) continue;
            if (donor == SwShRestorationDonor.LegendsArceus)
            {
                var key = language == "JPN" ? "JPN_KANJI" : language;
                var prefix = $"bin/message/{key}/common/wazainfo";
                var text = new PlaMessageFile(readDonor(prefix + ".dat"), readDonor(prefix + ".tbl"));
                foreach (var id in missing)
                {
                    if (id >= text.Lines.Count)
                        throw Invalid("sourceText", "missingMoveText", id, "Incomplete Legends Arceus move text.");
                    descriptions[id][language] = text.Lines[id].Text;
                }
            }
            else
            {
                foreach (var (id, name) in source.Text(names.Keys, language, false))
                    names[id][language] = name;
                foreach (var (id, description) in source.Text(missing, language, true))
                    descriptions[id][language] = description;
            }
        }
        return ids.ToDictionary(id => id, id => During("storePackage", id, () =>
        {
            var record = names.ContainsKey(id) ? During("mechanics", id, () => source.ConvertMove(id, version)) : null;
            var category = (record ?? SwShMoveRestoration.ParseMove(id, readBase(SwShMoveRestoration.MovePath(id))).Record).Core.Category;
            return SwShMovePackage.Store(paths, id, PreparePresentation(id, category), descriptions[id],
                record is null ? null : SwShMoveDataFile.Write(record), names.GetValueOrDefault(id));
        }));
    }

    public static bool HasSource(int id, SwShRestorationDonor source) => source switch
    {
        SwShRestorationDonor.LegendsArceus => id is >= 827 and <= 850 or 145 or 237 or 301 or 318 or 426 or 449 or 464 or 465 or 466,
        SwShRestorationDonor.ScarletViolet => id is >= 827 and <= 919 or 166 or 294 or 354 or 391 or 449 or 464 or 465 or 547 or 593 or 621 or 665 or 672 or 686 or 690,
        SwShRestorationDonor.LegendsZA => id is 4 or 13 or 377 or 443 or 617 or 920,
        _ => false
    };
}
