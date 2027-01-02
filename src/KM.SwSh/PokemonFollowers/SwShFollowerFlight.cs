// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using KM.Formats.Models;
using KM.Formats.SwSh;
using static KM.Formats.Models.ModelTableBuilder;

namespace KM.SwSh.PokemonFollowers;

// Keep the throw on the trainer's clock, including under the field timing patch.
// The extra joints have no channels in other motions and collapse at the origin.
internal static class SwShFollowerFlight
{
    private const int Rings = 6;
    private const float Rest = .001f;
    private static string Joint(int i) => i == 0 ? "km_throw" : "km_wake_" + i;

    internal static FollowerChange Inspect(SwShFollowerMotion.Trainer trainer, FollowerFile file, bool? requested, bool face)
    {
        var male = trainer.Id == "p1";
        var key = face ? (male ? 0xC7D99E757D178211UL : 0x3532AD2EE8BD234AUL) : trainer.Model;
        var original = SwShGfPackFile.Parse(file.Vanilla);
        var pack = SwShGfPackFile.Parse(file.Source);
        var vanilla = original.ReadFileByHash(key, 5_000_000);
        var current = pack.ReadFileByHash(key, 5_000_000);
        var expected = (male, face) switch
        {
            (true, false) => "C4086E71E9CC4C150694C070C57AA34428BBEB173F5545A8FC6AB0C482FD9E5D",
            (true, true) => "3AE9A137E8AE6C727D92F10D07D8716A8AE93F9553CAAE424F57AFD5EF17530A",
            (false, false) => "A36FF2B89973CB118C60E858A6B6F81F3609F44E0E30F76AD04C640F651A3B85",
            _ => "DDDAA8408CE7553421D7E9AD90F4E880E6D0D291E2E30935C51D05EDCB25EA68"
        };
        if (SwShFollowerMotion.Digest(vanilla) != expected)
            throw new InvalidDataException("Unsupported trainer model.");
        var installed = !current.AsSpan().SequenceEqual(vanilla);
        if (!installed && requested != true) return new(file, false, file.Source);
        var modified = Model(vanilla, face);
        if (installed && !current.AsSpan().SequenceEqual(modified))
            throw new InvalidDataException("The trainer model has conflicting edits.");
        if (requested is null || requested == installed) return new(file, installed, file.Source);
        if (installed)
        {
            original.ReplaceFileByHash(key, modified);
            if (original.Write().AsSpan().SequenceEqual(file.Source)) return new(file, true, file.Vanilla);
        }
        pack.ReplaceFileByHash(key, installed ? vanilla : modified);
        return new(file, installed, pack.Write());
    }

    private static byte[] Model(byte[] bytes, bool face)
    {
        var m = new ModelBuffer(bytes);
        var w = new ModelTableBuilder();
        var root = w.Table(12, new Dictionary<int, byte[]>
        {
            [0] = Integer(m.I32(m.Field(m.Root, 0))),
            [1] = m.Slice(m.Field(m.Root, 1), 24).ToArray()
        }, new Dictionary<int, int> { [1] = 24 });
        var links = new List<(int Slot, int Target)>();
        for (var i = 2; i < 12; i++)
            if (i != 9 && (!face || i != 8)) links.Add((w.Field(root, i), m.Table(m.Root, i)));
        var bones = m.Tables(m.Root, 9);
        var slots = w.Vector(root, 9, bones.Length + Rings + 1);
        for (var i = 0; i < bones.Length; i++) links.Add((slots[i], bones[i]));
        for (var i = 0; i <= Rings; i++)
        {
            var joint = w.Table(10, new Dictionary<int, byte[]>
            {
                [1] = Integer(1), [2] = Integer(1), [3] = Integer(0), [4] = Integer(1),
                [5] = Floats(Rest, Rest, Rest), [6] = new byte[12], [7] = new byte[12],
                [8] = new byte[12], [9] = new byte[12]
            }, Enumerable.Range(5, 5).ToDictionary(f => f, _ => 12));
            w.Pointer(slots[bones.Length + i], joint);
            w.Text(joint, 0, Joint(i));
        }
        if (face)
        {
            var meshes = m.Tables(m.Root, 8);
            var meshSlots = w.Vector(root, 8, meshes.Length);
            const int skin = 4;
            for (var i = 0; i < meshes.Length; i++)
                if (i != skin) links.Add((meshSlots[i], meshes[i]));
            var source = meshes[skin];
            var mesh = w.Table(3);
            w.Pointer(meshSlots[skin], mesh);
            var slot = w.Vector(mesh, 0, 1)[0];
            var polygon = w.Table(2, new Dictionary<int, byte[]> { [0] = Integer(1) });
            w.Pointer(slot, polygon);
            links.Add((w.Field(mesh, 1), m.Table(source, 1)));
            var (start, count) = m.Vector(m.Tables(source, 0).Single(), 1, 2, 10000);
            using var indices = new MemoryStream();
            using var vertices = new MemoryStream();
            indices.Write(m.Slice(start, count * 2));
            vertices.Write(m.Blob(source, 2));
            Geometry(vertices, indices, bones.Length);
            w.Blob(polygon, 1, indices.ToArray(), (int)indices.Length / 2);
            w.Blob(mesh, 2, vertices.ToArray());
        }
        var offset = w.Append(bytes, 16);
        foreach (var (slot, target) in links) w.Pointer(slot, offset + target);
        return w.Finish(root);
    }

    private static void Geometry(Stream vertices, Stream indices, int firstJoint)
    {
        const uint white = 0xfffcfcfc, red = 0xff1111ef, black = 0xff201c1a;
        using var v = new BinaryWriter(vertices, System.Text.Encoding.UTF8, leaveOpen: true);
        using var p = new BinaryWriter(indices, System.Text.Encoding.UTF8, leaveOpen: true);
        void Vertex(Vector3 pos, Vector3 normal, Vector3 tangent, uint color, int joint)
        {
            v.Write(Floats(pos.X * Rest, pos.Y * Rest, pos.Z * Rest));
            foreach (var axis in new[] { normal, tangent })
            {
                v.Write((Half)axis.X); v.Write((Half)axis.Y); v.Write((Half)axis.Z); v.Write((Half)1);
            }
            // The trainer atlas uses bottom-up UVs. Sample inside the unmasked swatches.
            v.Write(color switch { red => .545f, black => .70f, _ => .21875f });
            v.Write(.965f);
            v.Write(color); v.Write(0xffff7f7fu);
            v.Write(firstJoint + joint); v.Write(255);
        }
        void Strip(int segments)
        {
            var start = checked((ushort)(vertices.Position / 52));
            for (int i = start; i < start + segments; i++)
            {
                var j = i + 1;
                var k = i + segments + 1;
                p.Write((ushort)i); p.Write((ushort)k); p.Write((ushort)j);
                p.Write((ushort)j); p.Write((ushort)k); p.Write((ushort)(k + 1));
            }
        }
        const int sides = 24;
        const float radius = 5.4f;
        // Separate rings either side of the seam keep the two shells sharply defined.
        foreach (var (lo, hi, steps, color) in new[]
        {
            (-MathF.PI / 2, -.07f, 7, white), (-.07f, .07f, 1, black), (.07f, MathF.PI / 2, 7, red)
        })
        {
            for (var a = 0; a <= steps; a++)
            {
                if (a < steps) Strip(sides);
                var lat = lo + (hi - lo) * a / steps;
                for (var j = 0; j <= sides; j++)
                {
                    var theta = MathF.Tau * j / sides;
                    var n = new Vector3(MathF.Cos(lat) * MathF.Cos(theta), MathF.Sin(lat), MathF.Cos(lat) * MathF.Sin(theta));
                    Vertex(radius * n, n, new(-MathF.Sin(theta), 0, MathF.Cos(theta)), color, 0);
                }
            }
        }
        foreach (var (r, z, color) in new[] { (1.65f, 5.45f, black), (1.08f, 5.55f, white) })
        {
            for (var a = 0; a <= 1; a++)
            {
                if (a == 0) Strip(sides);
                for (var j = 0; j <= sides; j++)
                {
                    var theta = MathF.Tau * j / sides;
                    Vertex(new(r * a * MathF.Cos(theta), r * a * MathF.Sin(theta), z), Vector3.UnitZ, Vector3.UnitX, color, 0);
                }
            }
        }
        for (var ring = 1; ring <= Rings; ring++)
        {
            if (ring < Rings) Strip(8);
            for (var j = 0; j <= 8; j++)
            {
                var theta = MathF.Tau * j / 8;
                var n = new Vector3(MathF.Cos(theta), MathF.Sin(theta), 0);
                Vertex(n * (Rings - ring) * .24f, n, Vector3.UnitZ, 0xffffeab7, ring);
            }
        }
    }

    internal static byte[] Animate(PreviewClip clip, PreviewBone[] pose, PreviewBone[] rig, Dictionary<string, string> map, bool recall)
    {
        // Centimetres relative to Origin, sampled at the converted ball socket.
        Vector3[] hand = rig[0].Name == "pc0001_00" ?
        [
            new(-18.5f,72.5f,.8f), new(-18.4f,72.8f,-.2f), new(-17.7f,73.3f,-2.7f),
            new(-15.7f,74.1f,-7.3f), new(-12.6f,75.2f,-12.9f), new(-10,76.6f,-17.2f),
            new(-8.9f,77.4f,-18.9f), new(-15.2f,74.9f,-10.5f), new(-19.7f,74.1f,2.1f),
            new(-21.9f,77.9f,15.3f), new(-23.1f,86.1f,27.4f)
        ] :
        [
            new(-17.8f,68.1f,1.3f), new(-17.7f,68.4f,.3f), new(-17.1f,68.9f,-2.1f),
            new(-15.3f,69.6f,-6.6f), new(-12.3f,70.7f,-12.1f), new(-9.8f,72.1f,-16.3f),
            new(-8.8f,72.9f,-18), new(-14.9f,70.4f,-9.8f), new(-19.1f,69.6f,2.7f),
            new(-21.2f,73.4f,15.7f), new(-22.2f,81.5f,27.7f)
        ];
        // Sample every second frame of the raise and lower clips. The hold
        // shares their common endpoint, so it needs only one sample.
        if (recall)
            hand = rig[0].Name == "pc0001_00" ?
            [
                new(-19.9f, 69.7f, -1.7f), new(-19.1f, 72.7f, -0.6f), new(-18.4f, 75.3f, -2.1f),
                new(-17.4f, 77.1f, -4.8f), new(-14.3f, 78.9f, -8.6f), new(-12.7f, 82.0f, -10.6f),
                new(-13.7f, 87.2f, -3.2f), new(-16.3f, 94.4f, 8.8f), new(-17.7f, 105.1f, 19.7f),
                new(-16.5f, 112.2f, 31.7f), new(-16.3f, 117.8f, 45.0f), new(-18.7f, 117.4f, 47.6f),
                new(-18.9f, 116.7f, 48.3f), new(-18.7f, 116.3f, 48.9f), new(-18.3f, 116.0f, 49.3f),
                new(-18.1f, 116.0f, 49.4f), new(-17.7f, 116.4f, 48.9f), new(-16.0f, 116.2f, 47.8f),
                new(-13.4f, 115.6f, 45.1f), new(-10.1f, 115.1f, 39.9f), new(-9.4f, 114.9f, 33.0f),
                new(-13.4f, 113.8f, 26.6f), new(-19.3f, 109.0f, 21.8f), new(-22.3f, 101.2f, 17.3f),
                new(-24.7f, 94.3f, 12.6f), new(-25.5f, 87.7f, 7.4f), new(-25.3f, 81.3f, 0.7f),
                new(-23.1f, 77.9f, -6.3f), new(-16.9f, 77.1f, -12.8f), new(-11.8f, 78.0f, -16.3f),
                new(-9.5f, 78.8f, -17.3f)
            ] :
            [
                new(-19.2f, 65.3f, -1.3f), new(-18.4f, 68.2f, -0.1f), new(-17.7f, 70.8f, -1.6f),
                new(-16.7f, 72.5f, -4.2f), new(-13.6f, 74.2f, -8.0f), new(-12.0f, 77.2f, -10.1f),
                new(-13.0f, 82.4f, -2.7f), new(-15.5f, 89.6f, 9.2f), new(-16.9f, 100.3f, 19.9f),
                new(-15.6f, 107.4f, 31.8f), new(-15.5f, 113.0f, 45.1f), new(-17.9f, 112.6f, 47.5f),
                new(-18.1f, 112.0f, 48.2f), new(-17.9f, 111.5f, 48.7f), new(-17.5f, 111.2f, 49.0f),
                new(-17.3f, 111.2f, 49.1f), new(-16.9f, 111.7f, 48.6f), new(-15.2f, 111.5f, 47.6f),
                new(-12.6f, 110.8f, 44.9f), new(-9.2f, 110.4f, 39.8f), new(-8.6f, 110.2f, 33.0f),
                new(-12.6f, 109.1f, 26.7f), new(-18.4f, 104.3f, 21.9f), new(-21.5f, 96.6f, 17.4f),
                new(-23.9f, 89.7f, 12.8f), new(-24.7f, 83.0f, 7.7f), new(-24.5f, 76.6f, 1.1f),
                new(-22.3f, 73.3f, -5.8f), new(-16.2f, 72.5f, -12.2f), new(-11.1f, 73.3f, -15.7f),
                new(-8.8f, 74.1f, -16.8f)
            ];
        const int release = 10, open = 26;
        Vector3 Position(int frame)
        {
            if (recall)
            {
                var key = Math.Min(59, frame - Math.Clamp(frame - 30, 0, 18));
                return Vector3.Lerp(hand[key / 2], hand[key / 2 + 1], key % 2 * .5f);
            }
            if (frame <= release) return hand[frame];
            var t = (float)(Math.Min(frame, open) - release) / (open - release);
            return Vector3.Lerp(hand[release], new(0, 50, 150), t) + new Vector3(-12, 176, 0) * (t * (1 - t));
        }
        PreviewBone Node(int i, int parent) => new(Joint(i), parent, -1, false,
            [Rest, Rest, Rest], [0, 0, 0, 1], [0, 0, 0], []);
        var sourceParent = Array.FindIndex(pose, b => b.Name == "origin");
        var tracks = new List<PreviewBoneTrack>(clip.Tracks);
        var source = pose.ToList();
        var target = rig.ToList();
        for (var i = 0; i <= Rings; i++)
        {
            map.Add(Joint(i), Joint(i));
            var track = new PreviewBoneTrack(source.Count, new PreviewKey[clip.Frames],
                new PreviewKey[clip.Frames], new PreviewKey[clip.Frames]);
            source.Add(Node(i, sourceParent));
            target.Add(Node(i, 1));
            tracks.Add(track);
            for (var f = 0; f < clip.Frames; f++)
            {
                var spin = !recall && i == 0 ? (Math.Max(0, f - release) * MathF.Tau / 9) : 0;
                var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, spin);
                var pos = Position(i == 0 ? f : Math.Max(release, f - i + 1));
                var scale = f > open || i != 0 && f < release ? Rest : 1;
                if (recall)
                {
                    pos = Position(f);
                    scale = f <= 74 ? 1 : Rest;
                    if (i > 0)
                    {
                        // Draw the wake into the raised ball as it closes.
                        var pulse = Math.Clamp((44 - f) / 20f, 0, 1);
                        pos.Z += i * 4 * pulse;
                        scale = f is >= 24 and < 44 ? 2 * pulse : Rest;
                    }
                }
                track.Scale[f] = new(f, [scale, scale, scale]);
                track.Rotation[f] = new(f, [q.X, q.Y, q.Z, q.W]);
                track.Translation[f] = new(f, [pos.X, pos.Y, pos.Z]);
            }
        }
        return SwShAnimationWriter.Retarget(clip with { Tracks = [.. tracks] }, [.. source], [.. target], map);
    }
}
