// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using KM.Core.Files;
using KM.ZA.Workflows;

namespace KM.ZA.Missions;

public readonly record struct ZaMissionPokemon(int Species, int Form, bool? Alpha = null)
{
    internal string Value => string.Create(CultureInfo.InvariantCulture, $"{Species}:{Form}")
        + (Alpha is null ? "" : Alpha.Value ? ":1" : ":0");
}

public sealed record ZaMissionPokemonSlot(string Id, ZaMissionPokemon Pokemon, ZaMissionPokemon OriginalPokemon,
    bool NeedsSceneSync);

internal sealed class ZaMissionPokemonData
{
    internal sealed record Slot(string Id, ZaMissionPokemon Pokemon, ZaMissionPokemon Original,
        ZaMissionPokemon? Scene, IReadOnlyList<ProjectFileReference> Sources, Action<ZaMissionPokemon> Update)
    {
        internal bool NeedsSync => Scene is { } scene && scene != Pokemon;
    }

    // Each file is serialized once, after all selections have been resolved against the same source.
    internal List<Slot> Slots { get; } = [];
    internal Dictionary<string, ProjectFileReference[]> DialogueSources { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, Func<byte[]>> Writes { get; } = new(StringComparer.Ordinal);
}
