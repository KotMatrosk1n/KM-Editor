// SPDX-License-Identifier: GPL-3.0-only
using KM.Formats.SwSh;

namespace KM.SwSh.Restoration;

public sealed record SwShRestoredSpeciesName(int OriginalLineCount, SwShGameTextLine Line);

/// <summary>Owns only the added species name, preserving native names and egg entries.</summary>
public static class SwShRestorationSpeciesText
{
    public static IReadOnlyList<string> Languages => SwShGameTextLanguage.SupportedMessageLanguages;
    public static string Path(string language) => SwShGameTextLanguage.CommonMessagePath(language, "monsname.dat");
    public static bool IsPath(string path) => Languages.Any(language => Path(language) == path);

    public static int ValidateNames(SwShPreparedRestoration package)
    {
        var required = false;
        foreach (var identity in SwShRestorationDefinitions.Get(package.DefinitionId).Identities)
        {
            if (identity.Species <= Pokemon.SwShEffectivePokemonCatalog.MaximumSpecies) continue;
            required = true;
            var key = identity.Species.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (var language in Languages)
            {
                var path = Path(language);
                if (!package.Contributions.Any(c => c.Writer == SwShRestorationWriter.SpeciesText && c.Key == key && c.Path == path))
                    throw new InvalidDataException($"Missing {language} name for species {key}. Prepare this restoration again or use Update Asset.");
            }
        }
        return required ? Languages.Count : 0;
    }
}
