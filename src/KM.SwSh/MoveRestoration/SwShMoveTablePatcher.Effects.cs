// SPDX-License-Identifier: GPL-3.0-only

using static KM.SwSh.MoveRestoration.SwShMoveTablePatcher.BattleCode;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMoveTablePatcher
{
    // Sequence numbers here are the converted Gen 8 values. A factory index
    // is used only after native lookup misses. Overrides narrow the returned
    // event list or supply a private one before registration.
    private readonly record struct Effect(int Id, ushort Sequence, ushort Factory);
    private static Effect[] Effects =>
    [
        new(49, 130, 5), new(82, 41, 5),       // Sonic Boom, Dragon Rage
        new(128, 42, 163),                     // Clamp uses the native partial trapping events
        new(171, 0, 2),                        // Nightmare
        new(228, 128, 2),                      // Pursuit
        new(671, 388, 109),                    // Spotlight
        new(827, 36, 3),                       // Dire Claw
        new(830, 0, 94), new(845, 0, 92),      // Stone Axe, Ceaseless Edge
        new(846, 333, 178), new(847, 152, 178), new(848, 4, 178),
        new(849, 0, 334),                      // Lunar Blessing, like Jungle Healing
        new(850, 211, 334),                    // Take Heart
        new(852, 355, 256),                    // Silk Trap
        new(854, 0, 100),                      // Last Respects
        new(860, 0, 35),                       // Population Bomb
        new(861, 0, 129),                      // Ice Spinner
        new(864, 0, 164), new(903, 0, 164),    // Salt Cure, Syrup Bomb
        new(867, 178, 91),                     // Doodle
        new(868, 290, 325),                    // Fillet Away
        new(873, 186, 130),                    // Raging Bull
        new(874, 204, 152),                    // Make It Rain
        new(875, 0, 208),                      // Psyblade
        new(876, 0, 69),                       // Hydro Steam
        new(878, 0, 69), new(879, 0, 69),      // Collision Course, Electro Drift
        new(880, 127, 157),                    // Shed Tail
        new(881, 0, 155), new(883, 0, 155),    // Chilly Reception, Snowscape
        new(882, 258, 128),                    // Tidy Up
        new(889, 0, 100),                      // Rage Fist
        new(892, 397, 298),                    // Double Shock
        new(893, 0, 61), new(901, 0, 61),      // Gigaton Hammer, Blood Moon
        new(913, 47, 176),                     // Dragon Cheer
        new(914, 76, 57),                      // Alluring Voice
        new(918, 31, 71),                      // Upper Hand
        new(894, 227, 104),                    // Comeuppance
        new(905, 0, 49),                       // Electro Shot
        new(907, 0, 208),                      // Fickle Beam
        new(908, 355, 256),                    // Burning Bulwark
        new(912, 237, 24),                     // Hard Press
    ];

    private static void ExtendChainPlayback(BattleCode code)
    {
        // SpecialChainAttakDefine has six frame pairs, even for a single
        // repeated clip. Limit only frame lookups in the definition reader
        // and both playback paths. Hits seven onward replay pair zero.
        // Never change the battle's actual hit index or damage counter.
        const int definition = 0xA18B98;
        const uint loadIndex = 0xB9976109; // ldrsw x9, [x8, #0x1760]
        var reader = code.Emit(definition + 4, loadIndex, Cmp(9, 6), 0x1A9F3129u);
        code.Words.Add((definition, loadIndex, B(definition, reader)));
        foreach (var site in new[] { 0xA7E468, 0xA7E47C, 0xA7E498, 0xA7E5A8, 0xA7E5BC, 0xA7E5D8 })
        {
            const uint load = 0xB9976288; // ldrsw x8, [x20, #0x1760]
            var lookup = code.Emit(site + 4, load, Cmp(8, 6), 0x1A9F3108u);
            code.Words.Add((site, load, B(site, lookup)));
        }
    }

    private static int AddEffects(BattleCode code, int noMatch)
    {
        const int entry = 0x870974, resume = 0x870978;
        // x0 and w7 still hold the result of the unmodified factory.
        var original = code.Emit(resume, 0xAA0003E6u); // mov x6,x0
        var select = original;
        void Set(int id, int target) => select = code.Match(id, target, select);

        // Triple Axel repeats the accuracy check for each hit. Drop only
        // its rising power event. The imported table supplies ten hits.
        Set(860, code.Emit(resume, 0x91004006u, Mov(7, 2)));
        ExtendChainPlayback(code);
        GlaiveRush(code);

        // Thunder's rain event only. Do not include its sun accuracy penalty
        // or the ability to strike targets using Fly.
        var rain = code.Emit(resume, 0x91004006u, Mov(7, 1)); // add x6,x0,#16
        foreach (var id in new[] { 846, 847, 848 }) Set(id, rain);
        // Steel Roller's three terrain cleanup events without the fail check.
        Set(861, code.Emit(resume, 0x91004006u, Mov(7, 3)));

        // Trigger on a successful attack like Rapid Spin. The native side
        // effect routines check existing layers and handle doubles.
        Set(830, code.Register((101, 0x87C2B0)));
        Set(845, code.Register((101, 0x87C0C0)));
        Set(171, Nightmare(code));
        Set(228, code.Register((72, Pursuit(code))));
        Set(671, code.Register((34, 0x8719F0), (199, Spotlight(code)), (48, Redirect(code)), (148, 0x871B10)));
        Set(864, code.Register((99, ResidualHit(code, false))));
        Set(903, code.Register((99, ResidualHit(code, true))));
        ResidualTurn(code);
        Snow(code);
        Set(881, code.Register((199, StartSnow(code, true))));
        Set(883, code.Register((199, StartSnow(code, false))));
        Set(880, code.Register((34, CheckShedTail(code)), (199, ShedTail(code))));
        Set(867, code.Register((34, 0x870D50), (199, Doodle(code))));
        Set(827, code.Register((128, DireClaw(code))));
        Set(49, code.Register((90, FixedDamage(code, 20))));
        Set(82, code.Register((90, FixedDamage(code, 40))));
        Set(912, code.Register((71, HardPress(code))));
        Set(875, code.Register((72, PowerBonus(code, terrain: true))));
        Set(907, code.Register((72, PowerBonus(code, terrain: false))));

        // Use the three actual donor stat slots, never the all-stats override.
        Set(868, code.Register((34, CheckHalfHp(code)), (123, SpendHalfHp(code))));
        Set(892, code.Register((221, ElectricCheck(code, 3, 0x885054)),
            (33, ElectricCheck(code, 2, 0x8850B4)), (171, Discharge(code))));
        // Meteor Beam's charge boost and the native skip-charge variable.
        // Check rain on the attacker so Cloud Nine / Utility Umbrella apply.
        Set(905, code.Register((186, RainCharge(code)), (188, 0x87EDA0)));

        Set(850, code.Register((123, TakeHeart(code))));
        Set(852, Guard(code, burn: false));
        Set(908, Guard(code, burn: true));
        Set(876, code.Register((92, SunDamage(code))));
        var effective = code.Register((92, SuperEffectiveDamage(code)));
        Set(878, effective);
        Set(879, effective);

        Set(854, code.Register((71, LastRespects(code))));
        Set(882, code.Register((199, TidyUp(code))));
        Set(889, code.Register((71, RageFist(code))));
        PreventRepeatSelection(code);
        Set(893, code.Register((34, NoRepeat(code, 893))));
        Set(901, code.Register((34, NoRepeat(code, 901))));
        Set(913, code.Register((199, DragonCheer(code))));
        Set(914, code.Register((128, AlluringVoice(code))));
        Set(918, code.Register((34, UpperHand(code))));

        code.Words.Add((entry, 0xAA0003E6, B(entry, select)));
        var next = noMatch;
        foreach (var effect in Effects)
            next = code.Match(effect.Id, code.Emit(0x8708E8, Mov(26, effect.Factory)), next);
        // Matcha Gotcha needs the native HP drain (quality 8) and the
        // secondary status roll (quality 4). Only extend the latter check.
        // The normal suppression, chance and immunity checks still apply.
        const int status = 0x86725C;
        var check = code.Emit(status + 4,
            0xF9400688u, 0xB9400108u, // move ID from the hit context
            Cmp(8, 902), 0x7A441804u); // ccmp w0, #4, #4, ne
        code.Words.Add((status, Cmp(0, 4), B(status, check)));

        // Sheer Force also tests the move quality separately. Let the native
        // handler boost Matcha Gotcha and suppress its burn, retaining drain.
        const int sheerForce = 0x892A68;
        var secondary = code.Emit(sheerForce + 4,
            Cmp(19, 902), 0x7A441804u); // ccmp w0, #4, #4, ne
        code.Words.Add((sheerForce, Cmp(0, 4), B(sheerForce, secondary)));
        return next;
    }

    // Battle event owner in w1, context in x0. Ignore another battler's
    // attack. This frame matches the exit and result paths we rejoin.
    private static int Attacker(BattleCode code, int body, ushort battler = 3) => code.Emit(body,
        0xA9BE4FF4u, 0xA9017BFDu, 0x910043FDu, // save x20,x19,fp,lr
        0x2A0103F4u, Mov(1, battler), 0xAA0003F3u, Call(0x83EB90),
        0x6B34001Fu, If(1, 0x872F80));

    private static int FixedDamage(BattleCode code, ushort damage) =>
        Attacker(code, code.Emit(0x872F5C, Mov(2, damage))); // set damage and fixed flag

    private static int HardPress(BattleCode code) => Attacker(code, code.Emit(0x8762C8,
        Mov(1, 4), 0xAA1303E0u, Call(0x83EB90), // target
        0x2A0003E1u, 0xAA1303E0u, Call(0x83EC60), Call(0x7E2F00), // current HP ratio
        0x2A0003E1u, Mov(0, 100))); // Crush Grip's scaling and minimum, with 100 instead of 120

    private static int PowerBonus(BattleCode code, bool terrain)
    {
        // Apply a fixed-point multiplier to the effective power. Psyblade
        // cares about the field itself, including for an airborne attacker.
        var boost = code.Emit(0x872F80, Mov(1, 0x34), Mov(2, terrain ? (ushort)6144 : (ushort)8192),
            0xAA1303E0u, Call(0x83EBF0));
        return Attacker(code, terrain
            ? code.Emit(boost, 0xAA1303E0u, Call(0x83EDA0), 0x12001C08u, Cmp(8, 3), If(1, 0x872F80))
            : code.Emit(boost, Mov(0, 100), Call(0x7EBFA0), Cmp(0, 30), If(2, 0x872F80)));
    }

    private static int DireClaw(BattleCode code)
    {
        // Select one outcome uniformly, then use the ordinary 50% secondary
        // roll. The condition builder supplies sleep duration and source.
        var apply = code.Emit(0x872840,
            Mov(1, 0x1E), 0xAA1303E0u, 0x2A1503E2u, Call(0x83EBD0),
            Mov(1, 0x29), Mov(2, 50), 0xAA1303E0u, Call(0x83EBD0));
        var poison = code.Emit(apply, Mov(21, 5));
        return code.Emit(apply,
            0xF81D0FF5u, 0xA9014FF4u, 0xA9027BFDu, 0x910083FDu,
            0x2A0103F4u, Mov(1, 3), 0xAA0003F3u, Call(0x83EB90),
            0x6B34001Fu, If(1, 0x872860), Mov(0, 3), Call(0x7EBFA0),
            Cmp(0, 2), If(0, poison), 0x11000415u); // 0/1 become paralysis/sleep
    }
}
