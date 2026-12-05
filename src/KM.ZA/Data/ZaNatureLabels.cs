// SPDX-License-Identifier: GPL-3.0-only

namespace KM.ZA.Data;

internal static class ZaNatureLabels
{
    // Fixed nature IDs in encounter and Pokemon data are zero-based.
    private static readonly (string Name, string StatEffect)[] FixedNatures =
    [
        ("Hardy", "neutral"),
        ("Lonely", "+Atk, -Def"),
        ("Brave", "+Atk, -Spe"),
        ("Adamant", "+Atk, -Sp. Atk"),
        ("Naughty", "+Atk, -Sp. Def"),
        ("Bold", "+Def, -Atk"),
        ("Docile", "neutral"),
        ("Relaxed", "+Def, -Spe"),
        ("Impish", "+Def, -Sp. Atk"),
        ("Lax", "+Def, -Sp. Def"),
        ("Timid", "+Spe, -Atk"),
        ("Hasty", "+Spe, -Def"),
        ("Serious", "neutral"),
        ("Jolly", "+Spe, -Sp. Atk"),
        ("Naive", "+Spe, -Sp. Def"),
        ("Modest", "+Sp. Atk, -Atk"),
        ("Mild", "+Sp. Atk, -Def"),
        ("Quiet", "+Sp. Atk, -Spe"),
        ("Bashful", "neutral"),
        ("Rash", "+Sp. Atk, -Sp. Def"),
        ("Calm", "+Sp. Def, -Atk"),
        ("Gentle", "+Sp. Def, -Def"),
        ("Sassy", "+Sp. Def, -Spe"),
        ("Careful", "+Sp. Def, -Sp. Atk"),
        ("Quirky", "neutral"),
    ];

    public static int MaximumFixedNature => FixedNatures.Length - 1;

    public static IReadOnlyList<string> Names { get; } = FixedNatures.Select(nature => nature.Name).ToArray();

    public static IReadOnlyList<string> NamesWithStatEffects { get; } = FixedNatures
        .Select(nature => $"{nature.Name} ({nature.StatEffect})")
        .ToArray();
}
