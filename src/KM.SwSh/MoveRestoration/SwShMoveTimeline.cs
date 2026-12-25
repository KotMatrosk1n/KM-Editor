// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Text;
using System.Numerics;
using System.Text.RegularExpressions;
using KM.SwSh.Restoration;

namespace KM.SwSh.MoveRestoration;

internal sealed partial record SwShMoveTimeline(int Frames, int Motion, int? Hit, SwShMoveTimeline.Particle[] Particles, SwShMoveTimeline.Cue[] Audio)
{
    internal sealed record Particle(string Source, int Start, int End, bool Defender)
    {
        internal Transform[] Transforms { get; init; } = [];
    }
    internal sealed record Cue(string Name, int Start, bool Defender);
    private sealed record Action(string Actor, string Kind, int Start, int End, int Table);

    internal static SwShMoveTimeline[] Read(int id, SwShRestorationDonor donor, Func<string, byte[]> read)
    {
        // SV stores each hit as a separate timeline sharing the first scene.
        var hits = donor == SwShRestorationDonor.ScarletViolet
            ? id switch { 865 => 3, 888 or 911 => 2, _ => 1 }
            : 1;
        return Enumerable.Range(1, hits).Select(index => ReadHit(id, donor, read, index)).ToArray();
    }

    private static SwShMoveTimeline ReadHit(int id, SwShRestorationDonor donor, Func<string, byte[]> read, int index)
    {
        if (donor == SwShRestorationDonor.LegendsArceus)
            return Arceus(id, read);
        var za = donor == SwShRestorationDonor.LegendsZA;
        var folder = za ? $"ik_effect/data/battle/ew{id / 100:D2}/ew{id:D4}/" : $"effect/battle_ew/ew{id:D4}/";
        var suffix = za ? "" : id switch { 851 => "_00", 860 or 865 or 888 or 906 or 907 or 911 => "_1", _ => "" };
        var stem = $"{folder}ew{id:D4}{suffix}";
        var timeline = new Buffer(read((index == 1 ? stem : $"{folder}ew{id:D4}_{index}") + ".trtml"));
        var start = timeline.Root;
        int Frame(int node, int index) => (timeline.Frame(node, index) + 1) / 2;
        var length = Frame(start, 1);
        var actions = (from track in timeline.Children(start, 0)
                       from key in timeline.Children(track, 2)
                       from cmd in timeline.Children(key, 2)
                       select new Action(timeline.Text(cmd, 0), timeline.Text(cmd, 1), Frame(cmd, 2), Frame(cmd, 3), cmd)).ToArray();
        var assets = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!za)
        {
            var scene = new Buffer(read(stem + "_0.trsot"));
            foreach (var item in scene.Children(scene.Root, 4))
                Visit(item, "", 0);
            void Visit(int node, string actor, int depth)
            {
                if (depth > 48)
                    throw new InvalidDataException("Nested move scene is too deep.");
                var kind = scene.Text(node, 0);
                if (kind is "trinity_SceneObject" or "trinity_ParticleComponent")
                {
                    var data = scene.Nested(node, 1);
                    var name = data.Text(data.Root, 0);
                    if (kind == "trinity_SceneObject")
                        actor = name;
                    else
                    {
                        if (!Regex.IsMatch(name, @"\Aeffect/battle_ew/ew[0-9]{4}/[a-zA-Z0-9_]+\.ptcl\z"))
                            throw new InvalidDataException($"Unexpected particle path for move {id}.");
                        if (!assets.TryAdd(actor, name) && assets[actor] != name)
                            throw new InvalidDataException($"Ambiguous particle binding for move {id}, actor {actor}.");
                    }
                }
                foreach (var child in scene.Children(node, 2))
                    Visit(child, actor, depth + 1);
            }
        }
        var particles = new List<Particle>();
        var audio = new List<Cue>();
        var transforms = SceneTransforms(timeline, actions);
        foreach (var cmd in actions)
        {
            var defender = cmd.Actor.StartsWith("df", StringComparison.OrdinalIgnoreCase) ||
                cmd.Actor.Contains("hit", StringComparison.OrdinalIgnoreCase);
            if (cmd.Kind == "Particle/Emit")
            {
                var path = assets.GetValueOrDefault(cmd.Actor);
                if (za && cmd.Actor.StartsWith($"ew{id:D4}_", StringComparison.Ordinal)
                    && Regex.IsMatch(cmd.Actor, @"\A[a-zA-Z0-9_]+\z"))
                    path = folder + cmd.Actor + ".ptcl";
                if (path == null)
                {
                    // These are attached to the source game's battle actors.
                    // None refers to a move particle stored in the scene.
                    if (cmd.Actor is "TAKARA_EFF" or "ATK_eff_idle00_00" or "ready")
                        continue;
                    throw new InvalidDataException($"Unresolved particle for move {id}, actor {cmd.Actor}.");
                }
                var stop = actions.Where(other => other.Actor == cmd.Actor && other.Kind == "Particle/Stop" &&
                    other.Start > cmd.Start).Select(other => other.Start).DefaultIfEmpty(length).Min();
                particles.Add(new(path, cmd.Start, stop, defender)
                {
                    Transforms = During(transforms[cmd.Actor], cmd.Start, stop)
                });
            }
            if (cmd.Kind.StartsWith("Audio/", StringComparison.Ordinal))
            {
                foreach (var arg in timeline.Children(cmd.Table, 9))
                    if (timeline.Text(arg, 0) == "EventName")
                    {
                        var name = timeline.Text(timeline.Target(arg, 2), 0);
                        if (name.StartsWith("PLAY_EW", StringComparison.OrdinalIgnoreCase))
                            audio.Add(new(name, cmd.Start, defender));
                    }
            }
        }
        var hit = actions.FirstOrDefault(a => a.Kind is "Title/Battle/GaugeDamage" or "Title/Bullet/Shoot")?.Start;
        var motion = actions.FirstOrDefault(a => a.Kind == "Title/Battle/AttackMotion")?.Start ?? 0;
        if (za)
        {
            // Z-A spawns a separate projectile. Its own effects and sound bank
            // are not Particle/Emit or Audio commands in the attack timeline.
            if (hit is not int launch || launch >= length)
                throw new InvalidDataException($"Missing projectile launch in move {id}.");
            var impact = launch + Math.Min(12, (length - launch) / 2);
            particles.Add(new(stem + "_bullet.ptcl", launch, impact, true)
            {
                Transforms = id is 13 or 443 or 617 or 920
                    ? [new(launch, launch, Vector3.Zero, false, 0, 2), new(launch, impact, Vector3.Zero, false, 1)]
                    : []
            });
            if (id is 617 or 920)
            {
                if (id == 617) particles.Add(new(stem + "_hit.ptcl", impact, length, true));
                if (id == 920) particles.Add(new(stem + "_impact.ptcl", impact, length, true));
                particles.Add(new(stem + "_end.ptcl", impact, length, true));
            }
            if (audio.Count == 0)
            {
                audio.Add(new($"PLAY_EW{id:D4}_01", motion, false));
                if (id is 13 or 443 or 617 or 920)
                    audio.Add(new($"PLAY_EW{id:D4}_03", launch, false));
                if (id == 920)
                {
                    audio.Add(new("PLAY_EW0920_04", impact, true));
                    audio.Add(new("PLAY_EW0920_05", (impact + length) / 2, true));
                }
            }
            hit = id == 377 ? null : impact;
        }
        return new(length, motion, hit, particles.DistinctBy(p => (p.Source, p.Start, p.End, p.Defender)).ToArray(), audio.Distinct().ToArray());
    }

    private static SwShMoveTimeline Arceus(int id, Func<string, byte[]> read)
    {
        var timeline = new Buffer(read($"bin/effect/battle/sequence/ew{id:D3}.wbin"));
        var particles = new List<Particle>();
        var audio = new List<Cue>();
        int? hit = null;
        var length = 0;
        foreach (var track in timeline.Children(timeline.Root, 0))
        {
            var keys = timeline.Children(track, 2).ToArray();
            var transforms = ArceusTransforms(timeline, keys);
            foreach (var key in keys)
            {
                var op = timeline.Byte(key, 0);
                var data = timeline.Target(key, 1);
                var frame = timeline.Frame(data, 0);
                var end = timeline.Frame(data, 1);
                length = Math.Max(length, end);
                switch (op)
                {
                    case 2:
                        var path = timeline.Text(data, 2);
                        if (path == "cmn_collision/cmn_collision_dummy.ptcl") break;
                        if (!Regex.IsMatch(path, @"\Aew[0-9]{3}/[a-zA-Z0-9_]+\.ptcl\z"))
                            throw new InvalidDataException($"Unexpected particle path for move {id}.");
                        particles.Add(new("bin/effect/battle/particle/" + path, frame, end,
                            path.Contains("_df", StringComparison.Ordinal) || path.Contains("_hit", StringComparison.Ordinal))
                        {
                            Transforms = During(transforms, frame, end)
                        });
                        break;
                    case 148 or 150:
                        var name = timeline.Text(data, 3);
                        if (name.StartsWith("PLAY_EW", StringComparison.OrdinalIgnoreCase))
                            audio.Add(new(name, frame, false));
                        break;
                    case 102:
                        hit ??= frame;
                        break;
                }
            }
        }
        return new(length, 0, hit, particles.ToArray(), audio.Distinct().ToArray());
    }

    // Read only the timeline, scene and component fields used by this translator.
    // Scene components use their own nested FlatBuffer address space.
    private sealed class Buffer(ReadOnlyMemory<byte> bytes)
    {
        private int remaining = 32768;
        public int Root => Pointer(0);
        private ReadOnlySpan<byte> At(int offset, int size)
        {
            if (offset < 0 || size < 0 || offset > bytes.Length - size)
                throw new InvalidDataException("Truncated move timeline.");
            return bytes.Span.Slice(offset, size);
        }
        private int Int(int p) => BinaryPrimitives.ReadInt32LittleEndian(At(p, 4));
        private int Short(int p) => BinaryPrimitives.ReadUInt16LittleEndian(At(p, 2));
        private int Pointer(int p)
        {
            var distance = Int(p);
            if (distance < 4 || distance > bytes.Length - p - 4)
                throw new InvalidDataException("Invalid move timeline offset.");
            return p + distance;
        }
        private int Field(int table, int index)
        {
            var v = checked(table - Int(table));
            var slot = 4 + 2 * index;
            var offset = slot < Short(v) ? Short(v + slot) : 0;
            return offset == 0 ? 0 : checked(table + offset);
        }
        public int Target(int table, int index) => Field(table, index) is > 0 and var p ? Pointer(p)
            : throw new InvalidDataException("Missing move command data.");
        public int Byte(int table, int index) => Field(table, index) is > 0 and var p ? At(p, 1)[0] : 0;
        public int Number(int table, int index) => Field(table, index) is > 0 and var p ? Int(p) : 0;
        public System.Numerics.Vector3 Vector(int table, int index)
        {
            if (Field(table, index) is not (> 0 and var p))
                return default;
            float Component(int at)
            {
                var value = BinaryPrimitives.ReadSingleLittleEndian(At(at, 4));
                if (!float.IsFinite(value) || Math.Abs(value) > 10000)
                    throw new InvalidDataException("Invalid particle transform.");
                return value;
            }
            return new(Component(p), Component(p + 4), Component(p + 8));
        }
        public int Frame(int table, int index) => Field(table, index) is > 0 and var p ? Int(p) switch
        {
            >= 0 and <= 36000 and var frame => frame,
            _ => throw new InvalidDataException("Invalid move timeline frame.")
        } : 0;
        public string Text(int table, int index)
        {
            if (Field(table, index) is not (> 0 and var p))
                return "";
            var data = Pointer(p);
            var count = Int(data);
            if (count > 1024 || count < 0 || At(data + 4, count + 1)[count] != 0)
                throw new InvalidDataException("Invalid move timeline string.");
            return Encoding.UTF8.GetString(At(data + 4, count));
        }
        public Buffer Nested(int table, int index)
        {
            var p = Target(table, index);
            var size = Int(p);
            At(p + 4, size);
            return new(bytes.Slice(p + 4, size));
        }
        public IEnumerable<int> Children(int table, int index)
        {
            if (Field(table, index) is not (> 0 and var field))
                yield break;
            var p = Pointer(field);
            var count = Int(p);
            if (count < 0 || count > remaining)
                throw new InvalidDataException("Too many move timeline entries.");
            remaining -= count;
            for (var i = 0; i < count; i++)
                yield return Pointer(p + 4 + i * 4);
        }
    }
}
