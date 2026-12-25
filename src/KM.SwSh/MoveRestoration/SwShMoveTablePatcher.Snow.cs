// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // Snow shares hail's native visuals, weather abilities and expiry clock.
    // Carry a tag only during the weather request. Strip it from the duration
    // before storage and from the battle log. The field's byte at +1 is
    // padding between weather ID and turns. Hail continues to deal damage.
    private static void Snow(BattleCode code)
    {
        static void Patch(BattleCode target, int site, uint expected, int routine) =>
            target.Words.Add((site, expected, B(site, routine)));

        Patch(code, 0x832714, 0xB9000E7Fu, code.Emit(0x832718,
            0xB9000E7Fu, 0x3900067Fu));

        var mark = code.Emit(0x83280C, 0x12001908u, Mov(10, 1), 0x3900040Au);
        Patch(code, 0x832808, 0x39000001u, code.Emit(0x83280C,
            0x39000001u, 0x3900041Fu, Cmp(1, 3), If(1, 0x83280C),
            Cmp(8, 133), If(0, mark), Cmp(8, 136), If(0, mark)));

        var log = code.Emit(0x839418, 0x12001863u);
        Patch(code, 0x839414, 0x12001EE3u, code.Emit(0x839418,
            0x12001EE3u, Cmp(2, 3), If(1, 0x839418),
            Cmp(3, 133), If(0, log), Cmp(3, 136), If(0, log)));

        // Permit transitioning between hail and snow. Preserve the game's
        // original same-weather check, including permanent weather (255).
        var compare = code.Emit(0x8522E8, 0x394006ABu, 0x6B0A017Fu, If(1, 0x852300));
        Patch(code, 0x8522E4, 0x39400688u, code.Emit(compare,
            0x39400688u, Cmp(9, 3), If(1, 0x8522E8), Mov(10, 1),
            Cmp(8, 133), If(0, compare), Cmp(8, 136), If(0, compare), Mov(10, 0)));

        // After weather suppression and stat selection, use the same 1.5x
        // fixed-point calculation as sand's boost to Rock special defense.
        var sand = code.Emit(0x827704, Cmp(8, 4));
        Patch(code, 0x827700, 0x7100111Fu, code.Emit(0x827720,
            Cmp(8, 3), If(1, sand), Cmp(25, 9), If(1, 0x827730),
            0xF9400EE0u, Call(0x831930), 0x39400408u,
            Cmp(8, 1), If(1, 0x827730), 0xAA1403E0u, Mov(1, 14),
            Call(0x7E29C0), Cmp(0, 0), If(0, 0x827730)));

        var chip = code.Emit(0x8AA27C, Call(0x8327B0));
        Patch(code, 0x8AA278, 0x97FE214Eu, code.Emit(0x8AA298,
            Cmp(22, 3), If(1, chip), 0x39400408u, Cmp(8, 1), If(1, chip), Mov(0, 0)));
    }

    private static int StartSnow(BattleCode code, bool pivot)
    {
        const int done = 0x872F80;
        // Snowscape succeeds only when the field accepts the weather change.
        // Chilly Reception can switch even if snow is already active.
        var success = code.Emit(done, 0xAA1303E0u, Mov(1, 120), Mov(2, 1), Call(0x83EBD0));
        var after = pivot
            ? code.Emit(success, 0xAA1303E0u, 0x2A1403E1u, Call(0x87CF80))
            : code.Emit(done, Cmp(0, 0), If(1, success), 0xAA1303E0u, Mov(1, 39), Call(0x83EBE0));
        var request = code.Emit(after,
            0x390003F4u, 0x39000BE8u, 0x39000FE9u, 0x390013FFu,
            Mov(8, 3), 0x390007E8u, 0x910023E0u, Call(0x843E60),
            Mov(8, 1), 0x3900B3E8u, 0xAA1303E0u, 0x910003E1u,
            Call(0x83FAA0), 0x9100C3FFu);
        var normal = code.Emit(request, Mov(8, 133), Mov(9, 0));
        return Attacker(code, code.Emit(request,
            0xD100C3FFu, 0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60),
            Call(0x7E2D10), 0x12003C08u, Cmp(8, 282), If(1, normal),
            0xAA1303E0u, 0x2A1403E1u, Call(0x841730), Cmp(0, 0), If(0, normal),
            Mov(8, 136), Mov(9, 3)));
    }
}
