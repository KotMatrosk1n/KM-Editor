// SPDX-License-Identifier: GPL-3.0-only
namespace KM.Formats.Models;

// GFBANM repeats the material's static switches, scalars and RGB values in each
// clip. Only an actual override needs extra work from the preview renderer.
internal sealed class SwShMaterialDefaults
{
    private readonly ModelBuffer model;
    private readonly Dictionary<(int Slot, string Name), int> values = [];

    public SwShMaterialDefaults(ModelBuffer model, int material)
    {
        this.model = model;
        for (var slot = 1; slot <= 3; slot++)
            foreach (var parameter in model.Tables(material, 11 + slot, 256))
                if (model.Text(parameter, 0) is { } name)
                    values.Add((slot, name), model.Field(parameter, 1));
    }

    public bool Matches(ModelBuffer clip, int track, int slot)
    {
        var field = clip.Field(track, 1);
        var kind = field == 0 ? 0 : clip.U8(field);
        if (kind == 0) return true;
        if (kind != 1 || clip.Text(track, 0) is not { } name ||
            !values.TryGetValue((slot, name), out var original)) return false;
        var constant = clip.Table(track, 2);
        if (constant == 0) return false;
        var at = clip.Field(constant, 0);
        if (slot == 1) return (at == 0 ? 0 : clip.U8(at)) == (original == 0 ? 0 : model.U8(original));
        for (var i = 0; i < (slot == 3 ? 3 : 1); i++)
        {
            var value = at == 0 ? 0 : clip.Float(at + 4 * i);
            var baseline = original == 0 ? 0 : model.Float(original + 4 * i);
            // The two files can differ by a few single-precision rounding steps.
            if (!float.IsFinite(value) || !float.IsFinite(baseline) ||
                MathF.Abs(value - baseline) > 4e-7f * MathF.Abs(baseline)) return false;
        }
        return true;
    }
}
