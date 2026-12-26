// SPDX-License-Identifier: GPL-3.0-only
using KM.Formats.Audio;
using KM.Formats.Models;
using KM.Formats.SwSh;

namespace KM.SwSh.MoveRestoration;

internal static partial class SwShMovePresentation
{
    // Both games retain Clamp's animated shell and separate sound events for
    // use and residual damage. Rebuild the missing BSEQ files from those assets.
    internal static (byte[] Initial, byte[] Turn) Clamp(byte category, Func<string, byte[]> read)
    {
        const string root = "bin/battle/waza/model/";
        const string folder = root + "ew128_shell/";
        const string model = folder + "ew128_shell.gfbmdl";
        const string config = root + "anm/ew128_shell.gfbanmcfg";
        var cfg = new ModelBuffer(read("romfs/" + config));
        var clips = cfg.Tables(cfg.Table(cfg.Root, 6), 0);
        var openFrames = Duration("ew128_shell_open", 46);
        var closeFrames = Duration("ew128_shell_close", 71);
        if (read("romfs/" + model).AsSpan().IndexOf("ew128_at_shell"u8) < 0)
            throw new InvalidDataException("Missing Clamp shell model attachment.");
        foreach (var texture in new[] { "fxmt_3_shell204_a", "fxmt_cmn_ht001_m_lta", "fxmt_cmn_lt002_m_lta" })
            if (!read("romfs/" + folder + texture + ".bntx").AsSpan().StartsWith("BNTX"u8))
                throw new InvalidDataException($"Invalid Clamp shell texture {texture}.");
        foreach (var shader in new[] { "shell00.bnsh_fsh", "shell00.bnsh_vsh", "shell01.bnsh_fsh", "shell01.bnsh_vsh" })
            if (!read("romfs/" + folder + shader).AsSpan().StartsWith("BNSH"u8))
                throw new InvalidDataException($"Invalid Clamp shell shader {shader}.");
        var layout = SwShBseqFile.Parse(read(SwShMoveRestoration.SequencePath(1)));
        return (Build(false), Build(true));

        int Duration(string state, int expected)
        {
            if (!clips.Any(t => cfg.Text(t, 0) == state && cfg.Text(t, 1) == state + ".gfbanm"))
                throw new InvalidDataException($"Missing Clamp animation state {state}.");
            var motion = new ModelBuffer(read("romfs/" + root + "anm/" + state + ".gfbanm"));
            var header = motion.Table(motion.Root, 0);
            var frames = motion.Value(header, 1);
            if (frames != expected || motion.Value(header, 2) != 60)
                throw new InvalidDataException($"Unexpected timing for Clamp animation {state}.");
            return (int)frames;
        }

        byte[] Build(bool turn)
        {
            var bankName = turn ? "ew128_turn" : "ew128";
            var cue = "Play_" + bankName;
            var bank = new SoundBankDocument(read($"romfs/bin/sound/NX64/wwise/bank/{bankName}.bnk"));
            if (bank.Version != 128 || bank.Media.Count == 0 ||
                !bank.Objects.Any(obj => obj.Type == 4 && obj.Id == SwShVoiceWriter.Hash(cue)))
                throw new InvalidDataException($"Missing Clamp sound event {cue}.");

            const int frames = 142; // Both events last 2.36 seconds at 60 fps.
            const int open = 8;
            var close = open + openFrames;
            var hit = close + 44; // The shell closes around the target at this keyframe.
            var end = close + closeFrames + 5;
            var commands = new List<Command>();
            void At(string name, int start, int stop, int group, params object[] fields)
                => AddCommand(commands, 128, frames, name, start, stop, group, fields);

            At("DummyLabel", 0, frames, 0);
            At("CameraReset", 0, 0, 0, 0);
            At("GaugeDispAll", 0, 0, 0, 0);
            At("OrionSoundLoadBank", 0, 0, 100, Text(bankName, 128));
            At("Orion3DSoundCreate", 0, 0, 100, Text(cue, 128));
            At("Orion3DSoundFollowPoke", 0, 0, 100, 1, 1, 0, 0, 0, 0, 1, 0);
            At("Orion3DSoundPostEvent", 0, 0, 100, Text(cue, 128));
            if (!turn) At("PokemonAttackMotion", 1, 1, 0, 0, AttackMotion(128, category));
            At("ModelCreate", open, end, 50, Text("data:/" + model, 256), 0, 0, 6, 0, 0);
            At("ModelSetAnimationConfig", open, open, 50, Text("data:/" + config, 256));
            At("ModelCahngeAnimationState", open, open, 50, Text("ew128_shell_open", 64));
            At("ModelMoveRelativePoke", open, open, 50, 1, 15, 0f, 0f, 0f, 100, 0, 1, 1, 1, 0, 0, 1, 1, 1);
            At("ModelScale", open, open, 50, 0.1f, 0.1f, 0.1f, 0, 0);
            At("ModelScale", open, open + 9, 50, 0.23f, 0.23f, 0.23f, 0, 0);
            At("ModelCahngeAnimationState", close, close, 50, Text("ew128_shell_close", 64));
            At("GaugeDisp", hit - 10, hit - 10, 0, 1, 1, 0);
            At("PokemonMotion", hit, hit, 1, 1, 16);
            if (!turn) At("HitBack", hit, hit, 1, 1, 1);
            At("GaugeDamage", hit, hit, 0, 1, turn ? 1 : 0);
            At("ModelScale", end - 9, end, 50, 0.1f, 0.1f, 0.1f, 0, 0);
            if (!turn) At("PokemonMoveReset", end + 2, frames, 0, 0, 0);
            At("CameraResetFieldAll", frames, frames, 0, 0);
            return Write(layout, frames, commands);
        }
    }
}
