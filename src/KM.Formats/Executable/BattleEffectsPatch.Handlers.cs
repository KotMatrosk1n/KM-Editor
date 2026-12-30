// SPDX-License-Identifier: GPL-3.0-only

namespace KM.Formats.Executable;

// ARM64 event handlers. Each fragment occupies at most three unused words
// after RET. The last word links to the next fragment when needed.
// All addresses are relative to the uncompressed text section.
public sealed partial class BattleEffectsPatch
{
    private static readonly Hook GalarLauncher = new(0x896E60, 0x51058008, 0x1409A539,
    [
        new(0xB00344, 0x7110001F, 0x540025E2, 0x1400005E), // cmp w0,1024; b.hs 0xb00804
        new(0xB004C4, 0xF0FFFC0D, 0x913811AD, 0x1400001A), // adrp x13,11022336; add x13,x13,3588
        new(0xB00534, 0x53057C0E, 0x8B0E11AD, 0x1400001A), // lsr w14,w0,5; add x13,x13,x14,lsl #4
        new(0xB005A4, 0xB94001AD, 0x1AC025AD, 0x1400004A), // ldr w13,[x13]; lsr w13,w13,w0
        new(0xB006D4, 0x3600098D, 0x17F659F0, 0x1400004A), // tbz w13,0,0xb00804; b 0x896e98
        new(0xB00804, 0x17F659AB), // b 0x896eb0
    ]);

    private static readonly Hook GalarGrace = new(0x88D008, 0x531F3802, 0x1409CE4B,
    [
        new(0xB00934, 0x0B000402, 0x53003C42, 0x1400004A), // add w2,w0,w0,lsl #1; uxth w2,w2
        new(0xB00A64, 0x17F6316A), // b 0x88d00c
    ]);

    private static readonly Hook GalarPower = new(0x82725C, 0x97FECEB9, 0x940B664E,
    [
        new(0xB00B94, 0xA9BD07E0, 0xF9000BFE, 0x14000046), // stp x0,x1,[sp,-48]!; str x30,[sp,16]
        new(0xB00CB4, 0x52800241, 0x97F36A56, 0x140003EE), // mov w1,18; bl 0x7db610
        new(0xB01C74, 0xB9001BE0, 0xAA1303E0, 0x14000006), // str w0,[sp,24]; mov x0,x19
        new(0xB01C94, 0x97F4971F, 0xB9001FE0, 0x14000006), // bl 0x827910; str w0,[sp,28]
        new(0xB01CB4, 0xF94003E0, 0x52800061, 0x14000006), // ldr x0,[sp]; mov w1,3
        new(0xB01CD4, 0x97F3664F, 0x2A0003E1, 0x1400000E), // bl 0x7db610; mov w1,w0
        new(0xB01D14, 0xB9401FE2, 0xAA1303E0, 0x140005FE), // ldr w2,[sp,28]; mov x0,x19
        new(0xB03514, 0x97F4911F, 0xB9001FE0, 0x14000066), // bl 0x827990; str w0,[sp,28]
        new(0xB036B4, 0x294333EA, 0x12001D8C, 0x14000066), // ldp w10,w12,[sp,24]; and w12,w12,255
        new(0xB03854, 0x71000D9F, 0x540109E1, 0x140000EA), // cmp w12,3; b.ne 0xb05994
        new(0xB03C04, 0xF9400E6D, 0xF94015AD, 0x14000382), // ldr x13,[x19,24]; ldr x13,[x13,40]
        new(0xB04A14, 0x394005AD, 0x710005BF, 0x140003AA), // ldrb w13,[x13,1]; cmp w13,1
        new(0xB058C4, 0x5280010D, 0x1A8C01AC, 0x14000032), // mov w13,8; csel w12,w13,w12,eq
        new(0xB05994, 0x7110015F, 0x54003C02, 0x14000026), // cmp w10,1024; b.hs 0xb06118
        new(0xB05A34, 0x5100058C, 0x71001D9F, 0x14000026), // sub w12,w12,1; cmp w12,7
        new(0xB05AD4, 0x54003228, 0x5280006F, 0x14000026), // b.hi 0xb06118; mov w15,3
        new(0xB05B74, 0x1ACF094E, 0x1B0FA9CF, 0x14000026), // udiv w14,w10,w15; msub w15,w14,w15,w10
        new(0xB05C14, 0xB0FFFBED, 0x911DD1AD, 0x14000026), // adrp x13,11018240; add x13,x13,1908
        new(0xB05CB4, 0x8B0E11AD, 0x8B0F09AD, 0x14000026), // add x13,x13,x14,lsl #4; add x13,x13,x15,lsl #2
        new(0xB05D54, 0x794001AD, 0x53087DAE, 0x14000026), // ldrh w13,[x13,0]; lsr w14,w13,8
        new(0xB05DF4, 0x1ACC25CE, 0x3600190E, 0x14000026), // lsr w14,w14,w12; tbz w14,0,0xb06118
        new(0xB05E94, 0x12001DAD, 0x53144DAD, 0x14000026), // and w13,w13,255; lsl w13,w13,12
        new(0xB05F34, 0x1100C9AD, 0x52800C8E, 0x14000026), // add w13,w13,50; mov w14,100
        new(0xB05FD4, 0x1ACE09A2, 0x11400442, 0x14000026), // udiv w2,w13,w14; add w2,w2,1,lsl #12
        new(0xB06074, 0xF94003E0, 0x52800681, 0x14000026), // ldr x0,[sp]; mov w1,52
        new(0xB06114, 0x97F3552F, 0xF9400BFE, 0x14000026), // bl 0x7db5d0; ldr x30,[sp,16]
        new(0xB061B4, 0xA8C307E0, 0x17F352E2), // ldp x0,x1,[sp],48; b 0x7dad40
    ]);

    private static readonly Hook GalarAccuracy = new(0x82869C, 0x97FEC9A9, 0x940B76EE,
    [
        new(0xB06254, 0x7101083F, 0x54000500, 0x14000026), // cmp w1,66; b.eq 0xb062f8
        new(0xB062F4, 0x17F35293, 0xA9BD07E0, 0x14000026), // b 0x7dad40; stp x0,x1,[sp,-48]!
        new(0xB06394, 0xF9000BFE, 0x52800241, 0x14000026), // str x30,[sp,16]; mov w1,18
        new(0xB06434, 0x97F35477, 0xB9001BE0, 0x14000026), // bl 0x7db610; str w0,[sp,24]
        new(0xB064D4, 0xAA1303E0, 0x97F4850E, 0x14000026), // mov x0,x19; bl 0x827910
        new(0xB06574, 0xB9001FE0, 0xF94003E0, 0x14000026), // str w0,[sp,28]; ldr x0,[sp]
        new(0xB06614, 0x52800061, 0x97F353FE, 0x14000026), // mov w1,3; bl 0x7db610
        new(0xB066B4, 0x2A0003E1, 0xB9401FE2, 0x14000026), // mov w1,w0; ldr w2,[sp,28]
        new(0xB06754, 0xAA1303E0, 0x97F4848E, 0x14000026), // mov x0,x19; bl 0x827990
        new(0xB067F4, 0xB9001FE0, 0x294333EA, 0x14000026), // str w0,[sp,28]; ldp w10,w12,[sp,24]
        new(0xB06894, 0x12001D8C, 0x71000D9F, 0x14000026), // and w12,w12,255; cmp w12,3
        new(0xB06934, 0x54000F21, 0xF9400E6D, 0x14000026), // b.ne 0xb06b18; ldr x13,[x19,24]
        new(0xB069D4, 0xF94015AD, 0x394005AD, 0x14000026), // ldr x13,[x13,40]; ldrb w13,[x13,1]
        new(0xB06A74, 0x710005BF, 0x5280010D, 0x14000026), // cmp w13,1; mov w13,8
        new(0xB06B14, 0x1A8C01AC, 0x7110015F, 0x14000026), // csel w12,w13,w12,eq; cmp w10,1024
        new(0xB06BB4, 0x54004622, 0x5100058C, 0x14000026), // b.hs 0xb07478; sub w12,w12,1
        new(0xB06C54, 0x71001D9F, 0x54004108, 0x14000026), // cmp w12,7; b.hi 0xb07478
        new(0xB06CF4, 0x5280006F, 0x1ACF094E, 0x14000026), // mov w15,3; udiv w14,w10,w15
        new(0xB06D94, 0x1B0FA9CF, 0x90FFFBED, 0x14000026), // msub w15,w14,w15,w10; adrp x13,11018240
        new(0xB06E34, 0x911DD1AD, 0x8B0E11AD, 0x14000026), // add x13,x13,1908; add x13,x13,x14,lsl #4
        new(0xB06ED4, 0x8B0F09AD, 0x794005AD, 0x14000026), // add x13,x13,x15,lsl #2; ldrh w13,[x13,2]
        new(0xB06F74, 0x53087DAE, 0x1ACC25CE, 0x14000026), // lsr w14,w13,8; lsr w14,w14,w12
        new(0xB07014, 0x3600232E, 0x12001DAD, 0x14000026), // tbz w14,0,0xb07478; and w13,w13,255
        new(0xB070B4, 0xB9001BED, 0xF94003E0, 0x14000026), // str w13,[sp,24]; ldr x0,[sp]
        new(0xB07154, 0x528005C1, 0x97F3512E, 0x14000026), // mov w1,46; bl 0x7db610
        new(0xB071F4, 0x34001420, 0xB9401BE2, 0x14000026), // cbz w0,0xb07478; ldr w2,[sp,24]
        new(0xB07294, 0x0B020002, 0x52800C89, 0x14000026), // add w2,w0,w2; mov w9,100
        new(0xB07334, 0x6B09005F, 0x1A893042, 0x14000026), // cmp w2,w9; csel w2,w2,w9,lo
        new(0xB073D4, 0xF94003E0, 0x528005C1, 0x14000026), // ldr x0,[sp]; mov w1,46
        new(0xB07474, 0x97F35047, 0xF9400BFE, 0x14000026), // bl 0x7db590; ldr x30,[sp,16]
        new(0xB07514, 0xA8C307E0, 0x17F34E0A), // ldp x0,x1,[sp],48; b 0x7dad40
    ]);

    private static readonly Hook GalarItem0 = new(0x8595C4, 0x7100251F, 0x940AB7FC,
    [
        new(0xB075B4, 0x5280012C, 0xF940226D, 0x14000026), // mov w12,9; ldr x13,[x19,64]
        new(0xB07654, 0x794071AD, 0x710A11BF, 0x14000026), // ldrh w13,[x13,56]; cmp w13,644
        new(0xB076F4, 0x54002820, 0x712585BF, 0x14000026), // b.eq 0xb07bf8; cmp w13,2401
        new(0xB07794, 0x54002820, 0x7103F9BF, 0x14000026), // b.eq 0xb07c98; cmp w13,254
        new(0xB07834, 0x54001920, 0x7104A9BF, 0x14000026), // b.eq 0xb07b58; cmp w13,298
        new(0xB078D4, 0x54000A22, 0x510379AD, 0x14000026), // b.hs 0xb07a18; sub w13,w13,222
        new(0xB07974, 0x710075BF, 0x54004108, 0x14000026), // cmp w13,29; b.hi 0xb08198
        new(0xB07A14, 0x140000C8, 0x7104F9BF, 0x14000026), // b 0xb07d34; cmp w13,318
        new(0xB07AB4, 0x54003728, 0x51042DAD, 0x14000026), // b.hi 0xb08198; sub w13,w13,267
        new(0xB07B54, 0x14000078, 0x528003CD, 0x14000026), // b 0xb07d34; mov w13,30
        new(0xB07BF4, 0x14000050, 0x5280068D, 0x14000026), // b 0xb07d34; mov w13,52
        new(0xB07C94, 0x14000028, 0x528006AD, 0x14000026), // b 0xb07d34; mov w13,53
        new(0xB07D34, 0x5280006F, 0x1ACF09AE, 0x14000026), // mov w15,3; udiv w14,w13,w15
        new(0xB07DD4, 0x1B0FB5CF, 0x90FFFBED, 0x14000026), // msub w15,w14,w15,w13; adrp x13,11022336
        new(0xB07E74, 0x913351AD, 0x8B0E11AD, 0x14000026), // add x13,x13,3284; add x13,x13,x14,lsl #4
        new(0xB07F14, 0x8B0F09AD, 0xB94001AD, 0x14000026), // add x13,x13,x15,lsl #2; ldr w13,[x13]
        new(0xB07FB4, 0x34000F2D, 0x7100811F, 0x14000026), // cbz w13,0xb08198; cmp w8,32
        new(0xB08054, 0x54000A22, 0x1AC825AD, 0x14000026), // b.hs 0xb08198; lsr w13,w13,w8
        new(0xB080F4, 0x120001AD, 0x710005BF, 0x14000026), // and w13,w13,1; cmp w13,1
        new(0xB08194, 0xD65F03C0, 0x6B0C011F, 0x14000026), // ret; cmp w8,w12
        new(0xB08234, 0xD65F03C0), // ret
    ]);

    private static readonly Hook GalarItem1 = new(0x859674, 0x7100291F, 0x940ABAFC,
    [
        new(0xB08264, 0x5280014C, 0x17FFFCD4), // mov w12,10; b 0xb075b8
    ]);

    private static readonly Hook GalarItem2 = new(0x859724, 0x7100311F, 0x940ABAF0,
    [
        new(0xB082E4, 0x5280018C, 0x17FFFCB4), // mov w12,12; b 0xb075b8
    ]);

    private static readonly Hook GalarItem3 = new(0x8597D4, 0x71002D1F, 0x940ABAEC,
    [
        new(0xB08384, 0x5280016C, 0x17FFFC8C), // mov w12,11; b 0xb075b8
    ]);

    private static readonly Hook GalarItem4 = new(0x859884, 0x7100391F, 0x940ABAE8,
    [
        new(0xB08424, 0x528001CC, 0x17FFFC64), // mov w12,14; b 0xb075b8
    ]);

    private static readonly Hook GalarItem5 = new(0x859934, 0x7100051F, 0x940ABAE4,
    [
        new(0xB084C4, 0x5280002C, 0x17FFFC3C), // mov w12,1; b 0xb075b8
    ]);

    private static readonly Hook GalarItem6 = new(0x8599E4, 0x71000D1F, 0x940ABAE0,
    [
        new(0xB08564, 0x5280006C, 0x17FFFC14), // mov w12,3; b 0xb075b8
    ]);

    private static readonly Hook GalarItem7 = new(0x859A94, 0x7100111F, 0x940ABADC,
    [
        new(0xB08604, 0x5280008C, 0x17FFFBEC), // mov w12,4; b 0xb075b8
    ]);

    private static readonly Hook GalarItem8 = new(0x859B44, 0x7100091F, 0x940ABAD8,
    [
        new(0xB086A4, 0x5280004C, 0x17FFFBC4), // mov w12,2; b 0xb075b8
    ]);

    private static readonly Hook GalarItem9 = new(0x859BF4, 0x7100351F, 0x940ABAD4,
    [
        new(0xB08744, 0x528001AC, 0x17FFFB9C), // mov w12,13; b 0xb075b8
    ]);

    private static readonly Hook GalarItem10 = new(0x859CA4, 0x7100191F, 0x940ABAD0,
    [
        new(0xB087E4, 0x528000CC, 0x17FFFB74), // mov w12,6; b 0xb075b8
    ]);

    private static readonly Hook GalarItem11 = new(0x859D54, 0x7100151F, 0x940ABACC,
    [
        new(0xB08884, 0x528000AC, 0x17FFFB4C), // mov w12,5; b 0xb075b8
    ]);

    private static readonly Hook GalarItem12 = new(0x859E04, 0x71001D1F, 0x940ABB58,
    [
        new(0xB08B64, 0x528000EC, 0x17FFFA94), // mov w12,7; b 0xb075b8
    ]);

    private static readonly Hook GalarItem13 = new(0x859EB4, 0x71003D1F, 0x940ABB40,
    [
        new(0xB08BB4, 0x528001EC, 0x17FFFA80), // mov w12,15; b 0xb075b8
    ]);

    private static readonly Hook GalarItem14 = new(0x859F64, 0x7100411F, 0x940ABD70,
    [
        new(0xB09524, 0x5280020C, 0x17FFF824), // mov w12,16; b 0xb075b8
    ]);

    private static readonly Hook GalarItem15 = new(0x85A014, 0x7100211F, 0x940ABD70,
    [
        new(0xB095D4, 0x5280010C, 0x17FFF7F8), // mov w12,8; b 0xb075b8
    ]);

    private static readonly Hook GalarItem16 = new(0x85A0C4, 0x7100451F, 0x940ABDBC,
    [
        new(0xB097B4, 0x5280022C, 0x17FFF780), // mov w12,17; b 0xb075b8
    ]);

    private static readonly Hook GalarItem17 = new(0x85AAD4, 0x7100351F, 0x940ABCD0,
    [
        new(0xB09E14, 0x528001AC, 0x17FFF5E8), // mov w12,13; b 0xb075b8
    ]);

    private static readonly Hook GalarItem18 = new(0x85AB84, 0x7100151F, 0x940ABCC8,
    [
        new(0xB09EA4, 0x528000AC, 0x17FFF5C4), // mov w12,5; b 0xb075b8
    ]);

    private static readonly Hook GalarItem19 = new(0x85AC34, 0x7100291F, 0x940ABCB8,
    [
        new(0xB09F14, 0x5280014C, 0x17FFF5A8), // mov w12,10; b 0xb075b8
    ]);

    private static readonly Hook GalarItem20 = new(0x85ACE4, 0x7100291F, 0x940ABCB4,
    [
        new(0xB09FB4, 0x5280014C, 0x17FFF580), // mov w12,10; b 0xb075b8
    ]);

    private static readonly Hook GalarItem21 = new(0x85AD94, 0x71002D1F, 0x940ABCC4,
    [
        new(0xB0A0A4, 0x5280016C, 0x17FFF544), // mov w12,11; b 0xb075b8
    ]);

    private static readonly Hook GalarItem22 = new(0x85AA20, 0x72001C1F, 0x940ABDDD,
    [
        new(0xB0A194, 0x12001C08, 0x5280000C, 0x14000022), // and w8,w0,255; mov w12,0
        new(0xB0A224, 0x17FFF4E5), // b 0xb075b8
    ]);

    private static readonly Hook[] GalarItems = [GalarItem0, GalarItem1, GalarItem2, GalarItem3, GalarItem4, GalarItem5, GalarItem6, GalarItem7, GalarItem8, GalarItem9, GalarItem10, GalarItem11, GalarItem12, GalarItem13, GalarItem14, GalarItem15, GalarItem16, GalarItem17, GalarItem18, GalarItem19, GalarItem20, GalarItem21, GalarItem22];
    private static readonly Hook PaldeaLauncher = new(0x285A7A8, 0x51058109, 0x17FF250B,
    [
        new(0x2823BD4, 0x7110011F, 0x540D3482, 0x140024E6), // cmp w8,1024; b.hs 0x283e268
        new(0x282CF74, 0xF00048ED, 0x910491AD, 0x14004166), // adrp x13,51687424; add x13,x13,292
        new(0x283D514, 0x53057D0E, 0x0B0E09CE, 0x140000A6), // lsr w14,w8,5; add w14,w14,w14,lsl #2
        new(0x283D7B4, 0x8B0E11AD, 0xB94001AD, 0x14000152), // add x13,x13,x14,lsl #4; ldr w13,[x13]
        new(0x283DD04, 0x1AC825AD, 0x36002B0D, 0x14000156), // lsr w13,w13,w8; tbz w13,0,0x283e268
        new(0x283E264, 0x1400715B, 0x14007161), // b 0x285a7d0; b 0x285a7ec
    ]);

    private static readonly Hook PaldeaWeather = new(0xF7B310, 0xA9BC7BFD, 0x14630C21,
    [
        new(0x283E394, 0x7101083F, 0x5400C460, 0x140002C2), // cmp w1,0x42; b.eq 0x283fc24
        new(0x283EEA4, 0x7101203F, 0x54051061, 0x1400035E), // cmp w1,0x48; b.ne 0x28490b4
        new(0x283FC24, 0xA9BD07E0, 0xA9010FE2, 0x140000A6), // stp x0,x1,[sp,-48]!; stp x2,x3,[sp,16]
        new(0x283FEC4, 0xF90013FE, 0x97A4BB2E, 0x14000326), // str x30,[sp,32]; bl 0x116eb80
        new(0x2840B64, 0x12001C0C, 0xA94007E0, 0x140005AE), // and w12,w0,255; ldp x0,x1,[sp]
        new(0x2842224, 0xF9403C09, 0xF9404D2A, 0x1400003E), // ldr x9,[x0,0x78]; ldr x10,[x9,0x98]
        new(0x2842324, 0xB4034AAA, 0x7940194A, 0x1400000E), // cbz x10,0x2848c78; ldrh w10,[x10,12]
        new(0x2842364, 0x7101203F, 0x54015700, 0x14000042), // cmp w1,0x48; b.eq 0x2844e48
        new(0x2842474, 0xF940BD28, 0xB4034008, 0x1400007A), // ldr x8,[x9,0x178]; cbz x8,0x2848c78
        new(0x2842664, 0xB9400D0B, 0x3403308B, 0x14000276), // ldr w11,[x8,12]; cbz w11,0x2848c78
        new(0x2843044, 0x7110015F, 0x5402E182, 0x140000FE), // cmp w10,1024; b.hs 0x2848c78
        new(0x2843444, 0x5100058C, 0x71001D9F, 0x14000162), // sub w12,w12,1; cmp w12,7
        new(0x28439D4, 0x54029528, 0x5280006F, 0x14000182), // b.hi 0x2848c78; mov w15,3
        new(0x2843FE4, 0x1ACF094E, 0x1B0FA9CF, 0x1400000A), // udiv w14,w10,w15; msub w15,w14,w15,w10
        new(0x2844014, 0x710401DF, 0x540021E3, 0x14000026), // cmp w14,256; b.lo 0x2844454
        new(0x28440B4, 0x510401CE, 0xD000264D, 0x140000A6), // sub w14,w14,256; adrp x13,47243264
        new(0x2844354, 0x9105D1AD, 0x140000D7, 0x1400003E), // add x13,x13,372; b 0x28446b4
        new(0x2844454, 0xD000268D, 0x9131D1AD, 0x14000096), // adrp x13,47276032; add x13,x13,3188
        new(0x28446B4, 0x8B0E15AD, 0x8B0F09AD, 0x1400004E), // add x13,x13,x14,lsl #5; add x13,x13,x15,lsl #2
        new(0x28447F4, 0x794005AD, 0x53087DAE, 0x1400001A), // ldrh w13,[x13,2]; lsr w14,w13,8
        new(0x2844864, 0x1ACC25CE, 0x3602208E, 0x1400007A), // lsr w14,w14,w12; tbz w14,0,0x2848c78
        new(0x2844A54, 0x12001DAD, 0x0B0D016B, 0x1400008A), // and w13,w13,255; add w11,w11,w13
        new(0x2844C84, 0x52800C8D, 0x6B0D017F, 0x1400004E), // mov w13,100; cmp w11,w13
        new(0x2844DC4, 0x1A8D316B, 0xB9000D0B, 0x1400001E), // csel w11,w11,w13,lo; str w11,[x8,12]
        new(0x2844E44, 0x14000F8D, 0x7110015F, 0x1400001E), // b 0x2848c78; cmp w10,1024
        new(0x2844EC4, 0x5401EDA2, 0x5100058C, 0x1400001E), // b.hs 0x2848c78; sub w12,w12,1
        new(0x2844F44, 0x71001D9F, 0x5401E988, 0x1400001E), // cmp w12,7; b.hi 0x2848c78
        new(0x2844FC4, 0x5280006F, 0x1ACF094E, 0x140000C2), // mov w15,3; udiv w14,w10,w15
        new(0x28452D4, 0x1B0FA9CF, 0x710401DF, 0x140007F6), // msub w15,w14,w15,w10; cmp w14,256
        new(0x28472B4, 0x540040A3, 0x510401CE, 0x140001C2), // b.lo 0x2847ac8; sub w14,w14,256
        new(0x28479C4, 0xF000262D, 0x9105D1AD, 0x1400003E), // adrp x13,47243264; add x13,x13,372
        new(0x2847AC4, 0x14000011, 0xF000266D, 0x1400000E), // b 0x2847b08; adrp x13,47276032
        new(0x2847B04, 0x9131D1AD, 0x8B0E15AD, 0x14000102), // add x13,x13,3188; add x13,x13,x14,lsl #5
        new(0x2847F14, 0x8B0F09AD, 0x794001AD, 0x1400008A), // add x13,x13,x15,lsl #2; ldrh w13,[x13,0]
        new(0x2848144, 0x53087DAE, 0x1ACC25CE, 0x14000086), // lsr w14,w13,8; lsr w14,w14,w12
        new(0x2848364, 0x360048AE, 0x12001DAD, 0x1400002A), // tbz w14,0,0x2848c78; and w13,w13,255
        new(0x2848414, 0x53144DAD, 0x1100C9AD, 0x1400002A), // lsl w13,w13,12; add w13,w13,50
        new(0x28484C4, 0x52800C8E, 0x1ACE09A2, 0x140000BE), // mov w14,100; udiv w2,w13,w14
        new(0x28487C4, 0x11400442, 0x52800681, 0x1400012A), // add w2,w2,1,lsl #12; mov w1,52
        new(0x2848C74, 0x97AC2AB1, 0xA9410FE2, 0x1400002E), // bl 0x1353738; ldp x2,x3,[sp,16]
        new(0x2848D34, 0xF94013FE, 0xA8C307E0, 0x140000DE), // ldr x30,[sp,32]; ldp x0,x1,[sp],48
        new(0x28490B4, 0xA9BC7BFD, 0x179CC897), // stp x29,x30,[sp,-64]!; b 0xf7b314
    ]);

    private static readonly Hook PaldeaItem = new(0x2849A1C, 0x6B22011F, 0x97FFFE5E,
    [
        new(0x2849394, 0x12001C4C, 0xF940266D, 0x14000022), // and w12,w2,255; ldr x13,[x19,72]
        new(0x2849424, 0x794061AD, 0x710A11BF, 0x1400010A), // ldrh w13,[x13,48]; cmp w13,644
        new(0x2849854, 0x54014120, 0x712585BF, 0x14000006), // b.eq 0x284c078; cmp w13,2401
        new(0x2849874, 0x54014B20, 0x7103F9BF, 0x14000046), // b.eq 0x284c1d8; cmp w13,254
        new(0x2849994, 0x540135A0, 0x7104A9BF, 0x1400012A), // b.eq 0x284c048; cmp w13,298
        new(0x2849E44, 0x540052A2, 0x510379AD, 0x1400025A), // b.hs 0x284a898; sub w13,w13,222
        new(0x284A7B4, 0x710075BF, 0x54014208, 0x14000036), // cmp w13,29; b.hi 0x284cff8
        new(0x284A894, 0x14000664, 0x7104F9BF, 0x140003EE), // b 0x284c224; cmp w13,318
        new(0x284B854, 0x5400BD28, 0x51042DAD, 0x140001FA), // b.hi 0x284cff8; sub w13,w13,267
        new(0x284C044, 0x14000078, 0x528003CD, 0x1400000A), // b 0x284c224; mov w13,30
        new(0x284C074, 0x1400006C, 0x5280068D, 0x14000056), // b 0x284c224; mov w13,52
        new(0x284C1D4, 0x14000014, 0x528006AD, 0x14000012), // b 0x284c224; mov w13,53
        new(0x284C224, 0x5280006F, 0x1ACF09AE, 0x14000012), // mov w15,3; udiv w14,w13,w15
        new(0x284C274, 0x1B0FB5CF, 0xD000260D, 0x1400007A), // msub w15,w14,w15,w13; adrp x13,47243264
        new(0x284C464, 0x9130D1AD, 0x8B0E15AD, 0x1400002A), // add x13,x13,3124; add x13,x13,x14,lsl #5
        new(0x284C514, 0x8B0F09AD, 0xB94001AD, 0x1400001E), // add x13,x13,x15,lsl #2; ldr w13,[x13]
        new(0x284C594, 0x3400532D, 0x7100811F, 0x1400024E), // cbz w13,0x284cff8; cmp w8,32
        new(0x284CED4, 0x54000922, 0x1AC825AD, 0x14000012), // b.hs 0x284cff8; lsr w13,w13,w8
        new(0x284CF24, 0x120001AD, 0x710005BF, 0x14000032), // and w13,w13,1; cmp w13,1
        new(0x284CFF4, 0xD65F03C0, 0x6B0C011F, 0x14000066), // ret; cmp w8,w12
        new(0x284D194, 0xD65F03C0), // ret
    ]);

}
