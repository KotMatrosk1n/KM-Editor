// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;

namespace KM.Formats.SwSh;

internal readonly partial record struct SwShCryLoudness(double Integrated, double Peak, double ResampleMargin = 0)
{
    // Median integrated LUFS of the stock SwSh cries, including authored gain.
    // Use the same five variants as the native event and battle routes.
    internal float Boost(string state, float makeup)
    {
        var target = state switch
        {
            "GLAD1" or "GLAD2" or "GLAD3" => -18.94,
            "ANGER" => -18.75,
            "SAD" => -19.10,
            "ATK" or "SPATK" => -19.61,
            _ => -18.87,
        };
        if (!double.IsFinite(Integrated)) return 0;
        var gain = Math.Min(target - Integrated - makeup, -2 - Peak - makeup - ResampleMargin);
        return (float)(Math.Floor(Math.Clamp(gain, 0, 8) * 100) / 100);
    }

    internal static SwShCryLoudness Measure(uint plugin, ReadOnlySpan<byte> media)
    {
        if (plugin == 0x40001) return MeasurePla(media);
        // Accept the extensible PCM layout emitted by SoundBankDocument.EncodePcm16.
        if (plugin != 0x10001 || media.Length < 70 || !media.StartsWith("RIFF"u8)
            || BinaryPrimitives.ReadInt32LittleEndian(media[4..]) != media.Length - 8
            || !media[8..].StartsWith("WAVEfmt "u8) || BinaryPrimitives.ReadInt32LittleEndian(media[16..]) != 40
            || BinaryPrimitives.ReadUInt16LittleEndian(media[20..]) != 0xfffe
            || BinaryPrimitives.ReadUInt16LittleEndian(media[34..]) != 16
            || BinaryPrimitives.ReadUInt32LittleEndian(media[44..]) != 1
            || !media[60..].StartsWith("data"u8) || BinaryPrimitives.ReadInt32LittleEndian(media[64..]) != media.Length - 68)
            return default;
        var channels = BinaryPrimitives.ReadUInt16LittleEndian(media[22..]);
        var rate = BinaryPrimitives.ReadInt32LittleEndian(media[24..]);
        var samples = media[68..];
        if (channels is < 1 or > 2 || rate is < 6000 or > 192000 || samples.Length % (2 * channels) != 0)
            return default;

        // BS.1770 K-weighting at the clip's own sample rate, followed by
        // overlapping 400 ms blocks. Pad very short cries to one block.
        var frames = samples.Length / (2 * channels);
        var step = rate / 10;
        var power = new double[Math.Max(4, frames / step)];
        var peak = 0;
        for (var channel = 0; channel < channels; channel++)
        {
            var shelf = new Biquad(rate, shelf: true);
            var highPass = new Biquad(rate, shelf: false);
            var offset = channel * 2;
            for (var block = 0; block < power.Length; block++)
            {
                double sum = 0;
                for (var i = 0; i < step; i++, offset += channels * 2)
                {
                    var sample = offset < samples.Length ? (int)BinaryPrimitives.ReadInt16LittleEndian(samples[offset..]) : 0;
                    peak = Math.Max(peak, Math.Abs(sample));
                    var weighted = highPass.Process(shelf.Process(sample / 32768.0));
                    sum += weighted * weighted;
                }
                power[block] += sum / (4 * step);
            }
            // The last partial step still counts towards peak headroom.
            for (; offset < samples.Length; offset += channels * 2)
                peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(samples[offset..])));
        }
        var absoluteGate = Math.Pow(10, (-70 + 0.691) / 10);
        for (var i = 0; i <= power.Length - 4; i++)
            power[i] += power[i + 1] + power[i + 2] + power[i + 3];
        var blocks = power.AsSpan(0, power.Length - 3);
        var gate = Math.Max(absoluteGate, MeanAbove(blocks, absoluteGate) * 0.1);
        // The 48 kHz mixer can interpolate higher peaks between stored samples.
        // Reserve another dB for lower-rate clips on top of the 2 dB headroom.
        return new(-0.691 + 10 * Math.Log10(MeanAbove(blocks, gate)), 20 * Math.Log10(peak / 32768.0),
            rate < 48000 ? 1 : 0);
    }

    private static double MeanAbove(ReadOnlySpan<double> blocks, double threshold)
    {
        double sum = 0;
        var count = 0;
        foreach (var block in blocks)
            if (block > threshold) { sum += block; count++; }
        return count == 0 ? 0 : sum / count;
    }

    private struct Biquad
    {
        private readonly double b0, b1, b2, a1, a2;
        private double z1, z2;

        // De Man coefficients for the two stages of the K-weighting filter.
        internal Biquad(int rate, bool shelf)
        {
            var k = Math.Tan(Math.PI * (shelf ? 1681.974450955533 : 38.13547087602444) / rate);
            var damping = k / (shelf ? 0.7071752369554196 : 0.5003270373238773);
            var a0 = 1 + damping + k * k;
            a1 = 2 * (k * k - 1) / a0;
            a2 = (1 - damping + k * k) / a0;
            if (!shelf) { b0 = 1; b1 = -2; b2 = 1; return; }
            var vh = Math.Pow(10, 3.999843853973347 / 20);
            var vb = Math.Pow(vh, 0.4996667741545416);
            b0 = (vh + vb * damping + k * k) / a0;
            b1 = 2 * (k * k - vh) / a0;
            b2 = (vh - vb * damping + k * k) / a0;
        }

        internal double Process(double sample)
        {
            var output = sample * b0 + z1;
            z1 = sample * b1 - output * a1 + z2;
            z2 = sample * b2 - output * a2;
            return output;
        }
    }
}
