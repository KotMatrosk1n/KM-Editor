// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;
using KM.SwSh.MoveRestoration;

namespace KM.SwSh.PokemonFollowers;

internal static class SwShFollowerEffect
{
    internal const string IndexPath = "romfs/bin/field/param/effect/effect_resource_table.bin";
    private const string Name = "kme_ballout";
    private const string Key = "bin/field/effect/particle/particle/" + Name + ".ptcl";
    internal const string ParticlePath = "romfs/" + Key;
    private const string InstalledHash = "6A170D34E7C8EC19559CEDEDADC8BE1292FCB595BAA904D92FB8AEA9EA153CF0";
    private const string ParticleHash = "77169B8CAB7B16984CEBF6CE10BD631C6D656DDBD549112E93B494853160B650";

    internal static FollowerChange Particle(FollowerFile file, bool? requested, FollowerSource source)
    {
        if (file.Layered && SwShFollowerMotion.Digest(file.Source) != InstalledHash)
            throw new InvalidDataException("The release effect has been modified.");
        if (requested is null || requested == file.Layered) return new(file, file.Layered, file.Source);
        if (!requested.Value) return new(file, true, file.Vanilla);
        var particle = source.Read("ik_effect/data/battle/eb/eb004/eb004_ballout.ptcl", 5_000_000);
        SwShMovePresentation.ProcessParticle(particle, Name, convert: true);
        SwShMovePresentation.ProcessParticle(particle, Name, convert: false);
        if (SwShFollowerMotion.Digest(particle) != ParticleHash)
            throw new InvalidDataException("Unexpected Z-A release effect.");
        AdaptFieldLighting(particle);
        if (SwShFollowerMotion.Digest(particle) != InstalledHash)
            throw new InvalidDataException("Unexpected converted follower effect.");
        return new(file, false, particle);
    }

    private static void AdaptFieldLighting(byte[] particle)
    {
        // Only touch the verified Z-A emitter layout. Field lighting washes out the
        // blue shell unless both the flare keys and their color multipliers are adjusted.
        const int aura = 0xE10, rim = 0x1A10, flash = 0x4910, flare = 0x5510;
        const int colorKeys = 0x3B0, opacity = 0x44C, lifetime = 0x8A8, scale = 0x9B0;
        const int primary = 0xB10, secondary = 0xB20;
        Vector(aura + primary, 0, 1.8f, 4);
        Vector(aura + scale, 0.57f, 0.57f, 0.57f);
        Vector(rim + scale, 0.67f, 0.67f, 0.67f);
        // The two grains and sparkle have shorter records. Only adjust their opacity.
        foreach (var emitter in new[] { 0x2610, 0x3210, 0x3E10 })
            BinaryPrimitives.WriteSingleLittleEndian(particle.AsSpan(emitter + opacity), 0.65f);

        // Keep the center luminous while the rim contracts.
        const int core = 0x210;
        Vector(core + primary, 0, 5, 30);
        Vector(core + secondary, 0, 3, 16);
        Vector(core + scale, 0.75f, 0.75f, 0.75f);
        BinaryPrimitives.WriteInt32LittleEndian(particle.AsSpan(core + lifetime), 22);
        BinaryPrimitives.WriteInt32LittleEndian(particle.AsSpan(flare + lifetime), 19);
        // Confine the rays to the blue shell as the model fades.
        Vector(flash + scale, 0.39f, 0.39f, 0.39f);
        Vector(flash + primary, 0, 2, 12);
        Vector(flash + secondary, 0, 1, 8);
        BinaryPrimitives.WriteInt32LittleEndian(particle.AsSpan(flash + lifetime), 11);
        Vector(flare + primary, 0, 3, 14);
        Vector(flare + secondary, 0, 1, 8);
        Vector(flare + scale, 0.9f, 0.9f, 0.9f);
        for (var i = 0; i < 4; i++)
            Vector(flare + colorKeys + i * 16, 0, 0.7f, 5);
        BinaryPrimitives.WriteSingleLittleEndian(particle.AsSpan(flare + opacity), 0.7f);

        void Vector(int offset, float x, float y, float z)
        {
            BinaryPrimitives.WriteSingleLittleEndian(particle.AsSpan(offset), x);
            BinaryPrimitives.WriteSingleLittleEndian(particle.AsSpan(offset + 4), y);
            BinaryPrimitives.WriteSingleLittleEndian(particle.AsSpan(offset + 8), z);
        }
    }

    internal static FollowerChange Table(FollowerFile file, bool? requested)
    {
        var original = file.Vanilla;
        if (SwShFollowerMotion.Digest(original) != "67D0EB0FB673E30CC3E3423DA50F5A12AB52EA27F0D96019988035B3E3EE2D18")
            throw new InvalidDataException("Unsupported field effect table.");

        // Both 1.3.2 tables share the same FlatBuffer layout. Prefix a new
        // root and vector, reusing the original tables and their vtables.
        int Read(int at) => BinaryPrimitives.ReadInt32LittleEndian(original.AsSpan(at));
        var count = Read(12);
        var row = 16 + (count + 1) * 4;
        var prefix = (row + 12 + Key.Length + 1 + 3) & ~3;
        var result = new byte[prefix + original.Length];
        void Write(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(at), value);
        original.CopyTo(result, prefix);
        Write(0, 4);
        Write(4, Read(4) - prefix);
        Write(8, 4);
        Write(12, count + 1);
        for (var i = 16; i < row - 4; i += 4) Write(i, Read(i) + prefix);
        Write(row - 4, 4);
        var first = 16 + Read(16);
        Write(row, row - prefix - (first - Read(first)));
        Write(row + 4, 4);
        Write(row + 8, Key.Length);
        Encoding.ASCII.GetBytes(Key, result.AsSpan(row + 12));
        var installed = file.Source.AsSpan().SequenceEqual(result);
        if (!installed && !file.Source.AsSpan().SequenceEqual(original))
            throw new InvalidDataException("Conflicting field effect table.");
        return new(file, installed, (requested ?? installed) ? result : original);
    }
}
