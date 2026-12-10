// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using KM.ZA.Data;

namespace KM.ZA.MainMissions;

internal sealed class ZaMainMission20Script
{
    internal const string Path = ZaEventScript.Path;
    internal const string PostBattleSlot = "post-battle";

    private static readonly (string Id, ZaEventScript.ActorCall Call)[] Actors =
    [
        ("left", new(0x314E8B, 0x0281, 0x0301)),       // dyn_GENGAA_1, LOADI R5/R6
        ("center", new(0x314EC3, 0x0281, 0x0301)),     // dyn_GENGAA_2, LOADI R5/R6
        ("right", new(0x314EFB, 0x0281, 0x0301)),      // dyn_GOOSU, LOADI R5/R6
        (PostBattleSlot, new(0x315D99, 0x0481, 0x0501)) // dyn_GENGAA, LOADI R9/R10
    ];

    private readonly ZaEventScript script;

    internal ZaMainMission20Script(byte[] baseBytes, byte[] effectiveBytes)
    {
        script = new(baseBytes, effectiveBytes);
        Slots = Actors.Select(actor =>
        {
            var (current, original) = script.ReadActor(actor.Call);
            return new ZaMainMission20Slot(actor.Id, new(current.Species, current.Form),
                new(original.Species, original.Form));
        }).ToArray();

        // The other mission editor can write separate actors in this script in the same transaction.
        var selections = string.Join('|', Slots.Select(slot => string.Create(CultureInfo.InvariantCulture,
            $"{slot.Id}:{slot.Pokemon.Species}:{slot.Pokemon.Form}")));
        SourceRevision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(selections)));
    }

    internal IReadOnlyList<ZaMainMission20Slot> Slots { get; }
    internal string SourceRevision { get; }

    internal byte[] Write(IReadOnlyDictionary<string, ZaMainMission20Pokemon> changes)
    {
        var output = script.CopyBytes();
        foreach (var (id, call) in Actors)
        {
            if (changes.TryGetValue(id, out var pokemon))
                ZaEventScript.WriteActor(output, call, pokemon.Species, pokemon.Form);
        }
        return output;
    }
}
