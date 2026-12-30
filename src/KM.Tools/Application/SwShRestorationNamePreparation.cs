// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using KM.Formats.SwSh;
using KM.SwSh.Pokemon;
using KM.SwSh.Restoration;

namespace KM.Tools.Application;

internal static class SwShRestorationNamePreparation
{
    internal static IReadOnlyList<SwShRestorationContribution> Create(int species, int? sourceSpecies,
        string messageRoot, Func<string, byte[]> nativeFile, Func<string, byte[]> donorFile)
    {
        if (species <= SwShEffectivePokemonCatalog.MaximumSpecies) return [];
        var sourceId = sourceSpecies
            ?? throw new InvalidDataException("The new species source name identity is missing.");
        var result = new List<SwShRestorationContribution>();
        foreach (var language in SwShRestorationSpeciesText.Languages)
        {
            var path = SwShRestorationSpeciesText.Path(language);
            var native = SwShGameTextFile.Parse(nativeFile(path[6..]), 2048);
            if (native.Lines.Count != 899) throw new InvalidDataException("The native species name layout is incompatible.");
            // Both donors index names by development ID, independently of the
            // National species and the model resource number.
            var source = SwShGameTextFile.Parse(donorFile($"{messageRoot}/{language}/common/monsname.dat"), 2048);
            if (sourceId < 0 || sourceId >= source.Lines.Count || string.IsNullOrWhiteSpace(source.Lines[sourceId].Text))
                throw new InvalidDataException("The new species source name is unavailable.");
            var line = source.Lines[sourceId];
            if (language == "English" && line.Text != SwShRestorationSpecies.DisplayName(species))
                throw new InvalidDataException("The source species name does not match the registered identity.");
            SwShGameTextFile.ValidateText(line.Text);
            result.Add(new(path, SwShRestorationWriter.SpeciesText, species.ToString(System.Globalization.CultureInfo.InvariantCulture), null,
                JsonSerializer.SerializeToUtf8Bytes(new SwShRestoredSpeciesName(native.Lines.Count, line))));
        }
        return result;
    }
}
