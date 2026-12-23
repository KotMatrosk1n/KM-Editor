// SPDX-License-Identifier: GPL-3.0-only
namespace KM.Formats.Models;

// These two programs have distinct texture layouts. Reuse only slots that are
// unoccupied in the source program to keep the sixteen-texture device limit.
public sealed record PreviewMaterialMotion(bool Displaced, float[] Controls, float[] Uv, float[] Tint, float Scale = 1)
{
    internal static int PackedSlot(string? role) => role switch
    {
        "LightTblTex" => 1, "EffectTex" => 4, "AmbientTex" => 5, _ => -1
    };

    internal static int OverrideSlot(int group, string parameter) => (group, parameter) switch
    {
        (2, "LightTblIndex") => 1,
        (1, "RimMaskEnable") => 5,
        (1, "EffectVal") or (3, "EffectColor01") => 4,
        (2, "EffectTexScaleU" or "EffectTexScaleV" or "EffectTexTranslateU" or "EffectTexTranslateV"
            or "EffectTexRotate" or "EffectColPower" or "ScaleUV") => 4,
        _ => -1
    };

    internal static bool Packed(ModelBuffer data, int material)
    {
        if (data.Text(material, 1) != "PokeDefaultShader") return false;
        var roles = data.Tables(material, 11, 32).Select(t => data.Text(t, 0)).ToArray();
        return roles.Contains("LightTblTex") && roles.Contains("EffectTex") && roles.Contains("AmbientTex")
            && !roles.Any(role => PreviewSurface.TextureSlot(role ?? "") is 1 or 4 or 5);
    }

    internal static int DisplacementUv(ModelBuffer data, int material)
    {
        var roles = data.Tables(material, 2, 32).Select(t => data.Text(t, 0)).ToArray();
        if (!roles.Contains("DisplacementMap") || roles.Contains("NormalMap1")) return -1;
        var programs = data.Tables(material, 1, 32);
        if (programs.Length != 1 || data.Text(programs[0], 0) != "Unlit") return -1;
        var selector = data.Tables(material, 9, 256).FirstOrDefault(t => data.Text(t, 0) == "UVIndexLayer3");
        return selector == 0 ? -1 : data.Value(selector, 1) switch { 0 => 0, 1 => 1, _ => -1 };
    }
}
