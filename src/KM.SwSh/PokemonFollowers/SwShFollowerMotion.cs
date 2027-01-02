// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using KM.Core.Projects;
using KM.Formats.Audio;
using KM.Formats.Models;
using KM.Formats.SwSh;
using KM.Formats.ZA;

namespace KM.SwSh.PokemonFollowers;

// Open the player's source only for missing assets. Loading and removal are offline
// and must keep working when the original dump has moved.
internal sealed class FollowerSource(ProjectPaths paths, Action<string> reading) : IDisposable
{
    private ZaTrinityArchive? archive;
    private string? root;

    private string Root()
    {
        if (root is not null) return root;
        const string index = "arc/data.trpfd";
        reading(index);
        var folder = paths.FollowerRomFsPath;
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
            throw new InvalidDataException("Choose the Z-A RomFS.");
        if (!File.Exists(Path.Combine(folder, index))) folder = Path.Combine(folder, "romfs");
        if (!File.Exists(Path.Combine(folder, index))) throw new FileNotFoundException();
        return root = folder;
    }

    internal byte[] Read(string member, int limit)
    {
        var folder = Root();
        if (archive is null)
        {
            reading("arc/data.trpfs");
            archive = ZaTrinityArchive.Open(folder, paths.PokemonLegendsZASupportFolderPath,
                maximumIndexBytes: 64 * 1024 * 1024, maximumPackBytes: 256 * 1024 * 1024);
        }
        reading(member);
        return archive.ReadFile(member, limit);
    }

    internal SoundBankDocument ReadBank(string name)
    {
        var relative = $"audio/wwise/bin/Switch/{name}.bnk";
        var path = Path.Combine(Root(), relative);
        reading(relative);
        if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new InvalidDataException();
        return new SoundBankDocument(File.ReadAllBytes(path));
    }

    internal byte[] ReadStream(uint id, int size)
    {
        const string relative = "audio/wwise/bin/Switch/Stream.pck";
        var path = Path.Combine(Root(), relative);
        reading(relative);
        using var file = File.OpenRead(path);
        var entry = SoundPackageIndex.Read(file).Single(e => e.Group == 1 && e.Id == id && e.Language == 0);
        if (entry.Length != size) throw new InvalidDataException("Unexpected follower audio length.");
        file.Position = entry.Offset;
        var bytes = new byte[size];
        file.ReadExactly(bytes);
        return bytes;
    }

    public void Dispose() => archive?.Dispose();
}

internal static class SwShFollowerMotion
{
    internal sealed record Actions(byte[] Send, byte[] Recall);

    internal sealed record Trainer(string Id, ulong Controller, ulong Model, string Original, string Modified,
        string Animation, string ScalarAnimation, string Recall, string ScalarRecall)
    {
        // AVX2 and scalar matrix math round differently. Accept only the verified
        // encodings so output remains editable when moved between machines.
        internal bool MatchesAnimation(Actions actions)
        {
            var send = Digest(actions.Send);
            var recall = Digest(actions.Recall);
            return (send == Animation || send == ScalarAnimation) && (recall == Recall || recall == ScalarRecall);
        }

        public string Archive => $"romfs/bin/archive/chara/data/pc/{Id}/anm/{Id}_base_field01.gfpak";
        public string Body => $"romfs/bin/archive/chara/data/pc/{Id}/mdl/{Id}_base.gfpak";
        public string Filename(string key) => $"pc000{Id[1]}_00_{key}.gfbanm";
        public string Member(string key) => $"bin/chara/data/pc/{Id}/anm/{Id}_base/{Filename(key)}";
    }

    internal static readonly Trainer[] Trainers =
    [
        new("p1", 0xB4A9848526D3D175, 0xF3EDF390E9919CE1,
            "09998138ED9FBFB17E881E8267F03AC9F1D13511F46F94179DD90F59791D3B1E",
            "641807E836FCC361E8FCD5332927B83D720CAB2AC1A3CEF895F7B9F8022C0109",
            "478D57971EA014F5176C2259C1DBB1A59C03CCF529584A638F61C92806FF988C",
            "3CB0AD4E5A7D0FED59697A91579E37DC712F71B0500AF97F8E10C87F7ECBBBC0",
            "F961E3A0A7B954C4987BA45ADF8C9D1D52D4A46DC40D4D1EA6C5714047D42189",
            "22A726912D9A7F7A2362800C9F27F1B67024D87576DF619D4DFC39DEA076F5C5"),
        new("p2", 0xA6C3DBA689F993FC, 0x5B5C89706BD21278,
            "CC02C8F1EE611C6342A835F95A3C9AA467CCA86C59FCE53AC6566B2F45BB2FE1",
            "BB0E97AF160A2F1231CD194B3A02AB54CA010ECFC17CB8002E127CE152C0CD24",
            "A4E27470F5D6DC1769CBF4667C5F7BDDE2BA2840645C003A11D36F4EFC72D003",
            "3E93D1EFAFA8ECD1E135452D0C67EADE1976133A4EFC32DC9E7823C280513E21",
            "4B49420DF3A85FC3A76E7E94E76BB9E17A1748AAB1B96A22AFCB76E0F20024ED",
            "DEF398F2FB251C8FF132CD97C007D83A1EA46FB4B8A805F991E047F7C22677FF")
    ];

    internal static string Digest(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    private const int Limit = 5_000_000;

    internal static FollowerChange Inspect(Trainer trainer, FollowerFile file, bool? requested, Func<Actions> generate)
    {
        var pack = SwShGfPackFile.Parse(file.Source);
        var current = Digest(pack.ReadFileByHash(trainer.Controller, Limit));
        var installed = current == trainer.Modified;
        var send = trainer.Member(SwShFollowerController.Motion);
        var recall = trainer.Member(SwShFollowerController.Recall);
        var sendHash = SwShGfPackFile.HashMemberPath(send);
        var recallHash = SwShGfPackFile.HashMemberPath(recall);
        bool Present(SwShGfPackFile archive, ulong hash) => archive.AbsoluteHashes.Any(item => item.HashFnv1aPathFull == hash);
        Actions? clips = null;
        if (installed) clips = new(pack.ReadFileByHash(sendHash, Limit), pack.ReadFileByHash(recallHash, Limit));
        if ((!installed && current != trainer.Original) || Present(pack, sendHash) != installed ||
            Present(pack, recallHash) != installed || (clips is not null && !trainer.MatchesAnimation(clips)))
            throw new InvalidDataException("Unexpected player field motion.");
        if (requested is null || installed == requested) return new(file, installed, file.Source);
        var original = SwShGfPackFile.Parse(file.Vanilla);
        var controller = original.ReadFileByHash(trainer.Controller, Limit);
        if (Digest(controller) != trainer.Original || Present(original, sendHash) || Present(original, recallHash))
            throw new InvalidDataException("Unexpected base field motion.");
        byte[] Install(SwShGfPackFile target, Actions actions)
        {
            var modified = new SwShFollowerController(controller).Build(
                trainer.Filename(SwShFollowerController.Motion), trainer.Filename(SwShFollowerController.Recall));
            if (Digest(modified) != trainer.Modified || !trainer.MatchesAnimation(actions))
                throw new InvalidDataException("Unexpected converted follower action.");
            target.ReplaceFileByHash(trainer.Controller, modified);
            return target.WithMembers(new Dictionary<string, byte[]> { [send] = actions.Send, [recall] = actions.Recall }).Write();
        }
        if (requested.Value) return new(file, installed, Install(pack, generate()));
        // Reuse exact base packing when our changes were the only changes.
        if (Install(original, clips!).AsSpan().SequenceEqual(file.Source))
            return new(file, installed, file.Vanilla);
        pack.ReplaceFileByHash(trainer.Controller, controller);
        return new(file, installed, pack.WithMembers(new Dictionary<string, byte[]>(), [send, recall]).Write());
    }

    internal static Func<Trainer, Actions> Converter(FollowerSource source, Func<string, byte[]> read, byte[] maleField)
    {
        var bones = PreviewRigReader.Skeleton(new ModelBuffer(source.Read("ik_chara/model_pc_base/model/p0_base.trskl", Limit)));
        PreviewClip Load(string name) => PreviewRigReader.Animation(new ModelBuffer(source.Read(
            $"ik_chara/motion_pc/base/p0_00_{name}.tranm", Limit)), name, bones);
        var clip = Load("00352_ballthrow01");
        var recall = Combine(Load("00370_ballreturn01_start"), Load("00371_ballreturn01_loop"), Load("00372_ballreturn01_end"));
        var template = SwShGfPackFile.Parse(maleField).ReadFileByHash(0x3C2928547C9CDE3A, Limit);
        if (Digest(template) != "87183EAC7D3204D9772423540AE509F3DC28B24B6FEE82665ACC7C51340ECE17")
            throw new InvalidDataException("Unexpected sound event layout.");
        return trainer =>
        {
            var body = SwShGfPackFile.Parse(read(trainer.Body)).ReadFileByHash(trainer.Model, Limit);
            var rig = PreviewRigReader.SwShSkeleton(new ModelBuffer(body));
            return new(
                AddEvents(Retarget(rig, bones, clip, false), template, (2, 525738008), (3, trainer.Id == "p1" ? 426630642u : 189690791u)),
                AddEvents(Retarget(rig, bones, recall, true), template, (8, 807220349), (42, 891192267), (53, 854420457)));
        };
    }

    // A single field action replaces the variable hold in Z-A. Keep the raised
    // ball steady until the returning follower has disappeared at frame 44.
    private static PreviewClip Combine(PreviewClip raise, PreviewClip hold, PreviewClip lower)
    {
        if (raise is not { Rate: 60, Frames: 31 } || hold is not { Rate: 60, Frames: 31 } ||
            lower is not { Rate: 60, Frames: 65 }) throw new InvalidDataException("Unexpected recall timing.");
        var middle = hold.Tracks.ToDictionary(t => t.Bone);
        var end = lower.Tracks.ToDictionary(t => t.Bone);
        PreviewBoneTrack Join(PreviewBoneTrack a)
        {
            if (!middle.TryGetValue(a.Bone, out var b) || !end.TryGetValue(a.Bone, out var c))
                throw new InvalidDataException("Missing recall channel.");
            static PreviewKey[] Keys(PreviewKey[] first, PreviewKey[] loop, PreviewKey[] last) =>
            [
                .. first.Where(k => k.Frame < 30),
                .. loop.Where(k => k.Frame < 18).Select(k => k with { Frame = k.Frame + 30 }),
                .. last.Select(k => k with { Frame = k.Frame + 48 })
            ];
            return new(a.Bone, Keys(a.Scale, b.Scale, c.Scale), Keys(a.Rotation, b.Rotation, c.Rotation),
                Keys(a.Translation, b.Translation, c.Translation));
        }
        return raise with { Loop = false, Frames = 48 + lower.Frames, Tracks = raise.Tracks.Select(Join).ToArray() };
    }

    private static byte[] Retarget(PreviewBone[] rig, PreviewBone[] bones, PreviewClip clip, bool recall)
    {
        // Convert metres to centimetres. The upper body uses the same local rotation
        // axes in both rigs, but different rest poses. Preserve the authored angles.
        var map = new Dictionary<string, string>
        {
            [rig[0].Name] = bones[0].Name,
            ["Origin"] = "origin", ["Waist"] = "waist", ["Hips"] = "hips",
            ["Spine1"] = "spine_01", ["Spine2"] = "spine_02", ["Spine3"] = "spine_03",
            ["Neck"] = "neck", ["Head"] = "head", ["loc_ob_ball"] = "right_attach"
        };
        foreach (var (side, prefix) in new[] { ("R", "right_"), ("L", "left_") })
        {
            foreach (var (target, source) in new[]
            {
                ("Shoulder", "shoulder"), ("Arm", "arm_01"), ("ForeArm", "arm_02"), ("Hand", "hand"),
                ("Thigh", "leg_01"), ("Leg", "leg_02"), ("Foot", "foot"), ("Toe", "toe")
            })
                map[side + target] = prefix + source;
            foreach (var (letter, finger) in new[]
            {
                ("A", "thumb"), ("B", "index"), ("C", "middle"), ("D", "ring"), ("E", "pinky")
            })
                for (int n = 1; n <= 3; n++)
                    map[$"{side}Finger{letter}{n}"] = $"{prefix}{finger}_0{n}";
        }

        static float[] Centimetres(float[] values) => values.Select(v => v * 100).ToArray();
        var pose = bones.Select(b => b with { Translation = Centimetres(b.Translation) }).ToArray();
        var scaled = clip with
        {
            Tracks = clip.Tracks.Select(t => t with
            {
                Translation = t.Translation.Select(k => k with { Value = Centimetres(k.Value) }).ToArray()
            }).ToArray()
        };
        string[] sharedAxes =
        [
            "Spine1", "Spine2", "Spine3", "Neck", "RShoulder", "LShoulder",
            "RArm", "LArm", "RForeArm", "LForeArm", "RHand", "LHand"
        ];
        foreach (var target in sharedAxes)
        {
            var index = Array.FindIndex(pose, b => b.Name == map[target]);
            if (index < 0 || !scaled.Tracks.Any(t => t.Bone == index && t.Rotation.Length > 0))
                throw new InvalidDataException("Missing pose channel " + target);
            pose[index] = pose[index] with { Rotation = rig.First(b => b.Name == target).Rotation };
        }
        return SwShFollowerFlight.Animate(scaled, pose, rig, map, recall);
    }

    // Clone the verified field whistle's Wwise event table, leaving the actual
    // whistle intact. Frame numbers belong to the motion, independent of game FPS.
    // The opening sound and cry follow successful placement in Follower.lua.
    private static byte[] AddEvents(byte[] motion, byte[] template, params (int Frame, uint Id)[] events)
    {
        var animation = new ModelBuffer(motion);
        var source = new ModelBuffer(template);
        using var output = new MemoryStream();
        int End() => checked((int)output.Length);
        void Set(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan(at), value);
        void Align(int alignment) => output.Write(new byte[(alignment - End() % alignment) % alignment]);
        void CopyVtable(int table, int delta)
        {
            var start = table - source.I32(table);
            Set(table + delta, table + delta - End());
            output.Write(source.Slice(start, source.U16(start)));
            Align(4);
        }

        output.Write(source.Slice(0, 0x34));
        Set(0x24, 0);
        output.GetBuffer().AsSpan(0x10, 2).Clear();
        Set(0x30, 4);
        output.Write(new byte[4 + 4 * events.Length]);
        Set(0x34, events.Length);
        CopyVtable(0x2c, 0);
        for (var i = 0; i < events.Length; i++)
        {
            var (frame, id) = events[i];
            var reference = 0x38 + 4 * i;
            Set(reference, End() - reference);
            var delta = End() - 0x3c;
            output.Write(source.Slice(0x3c, 0x12c - 0x3c));
            Set(0x44 + delta, frame);
            Set(0x48 + delta, frame + 1);
            var name = output.GetBuffer().AsSpan(0xf0 + delta, 28);
            name.Clear();
            Set(0xec + delta, Encoding.ASCII.GetBytes(SwShFollowerSounds.EventName(id), name));
            foreach (var table in new[] { 0x3c, 0x64, 0x74, 0x8c, 0x9c, 0xb0, 0xc0, 0xd4, 0xe4 })
                CopyVtable(table, delta);
        }
        Align(8);
        for (var i = 0; i < 3; i++)
        {
            var at = 0x18 + i * 4;
            Set(at, End() + animation.Table(animation.Root, i) - at);
        }
        output.Write(motion);
        return output.ToArray();
    }
}
