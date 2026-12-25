// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // Check before committing a command, including the no-message probe
    // for usable slots. Keep the normal Torment check for other moves and
    // Dynamax. Message 1228 takes the battler and move in all languages.
    private static void PreventRepeatSelection(BattleCode code)
    {
        const int site = 0x80439C;
        const uint original = 0x321E07E1; // mov w1, #12
        var resume = code.Emit(site + 4, original);
        var reject = code.Emit(0x8045F0, 0xF100027Fu, If(0, 0x80461C), Mov(2, 1228));
        var check = code.Emit(resume,
            0xAA1503E0u, Call(0x7E0A10), 0x7200001Fu, If(1, resume),
            0xAA1503E0u, Call(0x7E4C50), 0x6B14001Fu, If(1, resume),
            0xAA1503E0u, Call(0x7E4C40), 0x72003C1Fu, If(1, reject));
        var select = code.Match(893, check, code.Match(901, check, resume));
        code.Words.Add((site, original, B(site, select)));
    }

    // Use the battler's native move history. The two attacks must compare
    // against their own IDs even if the same Pokemon knows both moves.
    private static int NoRepeat(BattleCode code, ushort move) => Attacker(code, code.Emit(0x8740C0,
        0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60), 0xAA0003F4u,
        Call(0x7E4C50), Cmp(0, move), If(1, 0x872F80),
        0xAA1403E0u, Call(0x7E4C40), Cmp(0, 0), If(0, 0x872F80)), 2);

    // The stat stage writer sets turn bit 25 on a positive change and
    // bit 26 on a negative one. Only the target matters, even in doubles.
    private static int AlluringVoice(BattleCode code) => Attacker(code, code.Emit(0x872F80,
        Mov(1, 4), 0xAA1303E0u, Call(0x83EB90),
        0x2A0003E1u, 0xAA1303E0u, Call(0x83EC60),
        Mov(1, 25), Call(0x7E2DF0), Cmp(0, 0), If(1, 0x872F80),
        Mov(1, 0x29), Mov(2, 0), 0xAA1303E0u, Call(0x83EBD0)));

    // Follow Sucker Punch's pending action checks, then require an attacking
    // move with positive priority. Reuse the native failure and exit paths.
    private static int UpperHand(BattleCode code) => Attacker(code, code.Emit(0x872F80,
        Mov(1, 5), 0xAA1303E0u, Call(0x83EB90), Cmp(0, 0), If(0, 0x8740C0),
        Mov(1, 6), 0xAA1303E0u, Call(0x83EB90), 0x2A0003F4u,
        0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60), Mov(1, 3), Call(0x7E2DF0),
        Cmp(0, 0), If(1, 0x8740C0),
        Mov(2, 1), Mov(3, 1), 0xAA1303E0u, 0x2A1403E1u, Call(0x83EEA0),
        0xF100001Fu, If(0, 0x8740C0), Call(0x846B90), Cmp(0, 0), If(0, 0x8740C0),
        0x2A0003F4u, Call(0x780C60), Cmp(0, 0), If(0, 0x8740C0),
        0x2A1403E0u, Call(0x780B70), Cmp(0, 0), If(13, 0x8740C0)), 2);

    // After the stat change, enqueue only the native status cure. The
    // healing half of Jungle Healing must not run for Take Heart.
    private static int TakeHeart(BattleCode code) => code.Emit(0x887868,
        0xD10283FFu, 0xF9002BF9u, 0xA9065FF8u, 0xA90757F6u,
        0xA9084FF4u, 0xA9097BFDu, 0x910243FDu, // same frame as the cure path
        0x2A0103F4u, 0x2A0103F5u, Mov(1, 3), 0xAA0003F3u, Call(0x83EB90),
        0x6B34001Fu, If(1, 0x8878B0),
        0xAA1303E0u, 0x2A1403E1u, Call(0x83EC60), Call(0x7E19F0),
        Cmp(0, 0), If(0, 0x8878B0), Mov(22, 1), 0x910003F9u);

    // A defender can be vulnerable even if it has switched its active move
    // selection. The last executed move and success count are battler state.
    // Native action history replaces them on the next action and resets on
    // a switch. Compare sides through the battle format for partner battles.
    private static void GlaiveRush(BattleCode code)
    {
        const int accuracy = 0x82A9D0, damage = 0x826FD8;
        var normal = code.Emit(accuracy + 4, 0xF9400A60u);
        var hit = code.Emit(0x82A9C8,
            0xB9434E88u, Cmp(8, 862), If(1, normal), // target's latest move
            0x79469288u, Cmp(8, 0), If(0, normal),   // successful uses
            0xF9400660u, 0x3941F681u, Call(0x7FA070), 0x2A0003F6u,
            0xF9400660u, 0x3941F6A1u, Call(0x7FA070), 0x6B16001Fu, If(0, normal));
        code.Words.Add((accuracy, 0xF9400A60u, B(accuracy, hit)));

        // At this point x28 holds the defender, x19 the attacker. Double
        // the fixed-point damage multiplier after all ordinary callbacks.
        var scale = code.Emit(damage + 4,
            0x2A0003F7u, 0xB9434F88u, Cmp(8, 862), If(1, damage + 4),
            0x79469388u, Cmp(8, 0), If(0, damage + 4),
            0xF9400740u, 0x3941F781u, Call(0x7FA070), 0x2A0003F9u,
            0xF9400740u, 0x3941F661u, Call(0x7FA070), 0x6B19001Fu,
            If(0, damage + 4), 0x531F7AF7u);
        code.Words.Add((damage, 0x2A0003F7u, B(damage, scale)));
    }
}
