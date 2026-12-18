// SPDX-License-Identifier: GPL-3.0-only

using KM.SwSh.Restoration;

namespace KM.SwSh.Pokemon;

public static class SwShMegaLearnsetSync
{
    public static int? BaseForm(SwShPokemonRecord pokemon)
    {
        // Native forms can occupy the same identity as a planned restoration.
        // Require restored assets as well as a canonical Mega identity.
        return !pokemon.HasRestoredAssets || pokemon.Personal.IsRegionalForm
            ? null : BaseForm(pokemon.SpeciesId, pokemon.CanonicalForm);
    }

    internal static int? BaseForm(int species, int form)
    {
        if (SwShRestorationFormCandidates.ResolveFormLabel(species, form)
                ?.StartsWith("Mega", StringComparison.Ordinal) != true)
            return null;

        return (species, form) switch
        {
            (670, 6) => 5, // Eternal Flower Floette
            (678, 3) => 1, // Female Meowstic
            (801, 3) => 1, // Original Color Magearna
            _ => 0,
        };
    }
}
