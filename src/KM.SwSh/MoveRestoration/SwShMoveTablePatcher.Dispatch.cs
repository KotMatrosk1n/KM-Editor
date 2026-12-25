// SPDX-License-Identifier: GPL-3.0-only

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // A factory supplies battle events only. Keep w20 (the imported move ID)
    // intact for damage data, status rolls, presentation and move history.
    private readonly record struct BattleRoute(int Id, ushort Sequence, int Factory, int Test, int Match);

    private static IEnumerable<BattleRoute> BattleRoutes() =>
    [
        // The all-stat roll also needs Ancient Power's battle event. The
        // unmodified games have no factory entries for either wind move.
        new(318, 140, 177, 0x8744B4, 0x874AA4), // Silver Wind
        new(466, 140, 177, 0x874584, 0x874AA4), // Ominous Wind
        new(829, 238, 171, 0x8741F4, 0x874274), // Power Shift: swap Attack and Defense
        new(833,  27,  38, 0x871094, 0x872764), // Raging Fury: rampage and confusion
        new(835, 419, 317, 0x8713F4, 0x872A84), // Chloroblast: half max HP cost
        new(839, 283, 184, 0x871484, 0x872DB4), // Barb Barrage: poisoned target
        new(844, 310, 193, 0x871634, 0x873164), // Infernal Parade: statused target
        new(853,  45, 127, 0x871874, 0x8733D4), // Axe Kick: crash damage
        new(866, 129, 170, 0x874394, 0x874414), // Mortal Spin: remove binding and entry hazards
        new(877,  40,   4, 0x871EA4, 0x8734B4), // Ruination: half current HP
        new(909, 248,  71, 0x871F04, 0x8738E4), // Thunderclap: attack check
        new(915, 408, 303, 0x8720F4, 0x873B94), // Temper Flare: previous failure
        new(916,  45, 127, 0x8725B4, 0x8733D4), // Supercell Slam: crash damage
    ];

    internal static ushort? BattleSequence(int id)
    {
        foreach (var effect in Effects)
            if (effect.Id == id) return effect.Sequence;
        return BattleRoutes().Where(r => r.Id == id).Select(r => (ushort?)r.Sequence).SingleOrDefault();
    }

    // The move dispatcher has two ways to return null. Only the exhausted
    // search (index 337) may try new IDs. If a factory itself returned null,
    // preserve that result. Each stub fits after a verified RET in the same
    // routine group. The original loop and all original entries stay intact.
    private static IEnumerable<(int Offset, uint Original, uint Installed)> ExtendedDispatch()
    {
        const int entry = 0x87099C, resume = 0x8708E8, guard = 0x870BE4, miss = 0x873C54;
        const uint clearResult = 0x2A1F03F9;
        var routes = BattleRoutes().ToArray();
        var code = new BattleCode();
        var effects = AddEffects(code, miss);
        foreach (var word in code.Words) yield return word;
        yield return (entry, clearResult, Branch(entry, guard));
        yield return (guard, 0, 0x7100035Fu | (337u << 10)); // cmp w26, #337
        yield return (guard + 4, 0, Conditional(guard + 4, miss) | 1); // b.ne
        yield return (guard + 8, 0, Branch(guard + 8, routes[0].Test));

        for (var i = 0; i < routes.Length; i++)
        {
            var route = routes[i];
            var next = i + 1 < routes.Length ? routes[i + 1].Test : effects;
            var test = route.Test;
            yield return (test, 0, 0x7100029Fu | ((uint)route.Id << 10)); // cmp w20, #id
            yield return (test + 4, 0, Conditional(test + 4, route.Match)); // b.eq
            yield return (test + 8, 0, Branch(test + 8, next));
        }
        foreach (var group in routes.GroupBy(r => r.Match))
        {
            var factory = group.Select(r => r.Factory).Distinct().Single();
            yield return (group.Key, 0, 0x5280001Au | ((uint)factory << 5)); // mov w26, #factory
            yield return (group.Key + 4, 0, Branch(group.Key + 4, resume));
        }
        yield return (miss, 0, clearResult);
        yield return (miss + 4, 0, Branch(miss + 4, entry + 4));

        static uint Branch(int from, int to) => 0x14000000u | ((uint)((to - from) >> 2) & 0x03FFFFFFu);
        static uint Conditional(int from, int to) => 0x54000000u | (((uint)((to - from) >> 2) & 0x7FFFFu) << 5);
    }
}
