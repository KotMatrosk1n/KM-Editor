// SPDX-License-Identifier: GPL-3.0-only
use glam::{Mat4, Quat, Vec3};
use serde::Deserialize;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct Bone {
    pub name: String,
    pub parent: i32,
    pub joint: i32,
    compensate_scale: bool,
    scale: [f32; 3],
    rotation: [f32; 4],
    translation: [f32; 3],
    inverse_bind: [f32; 16],
}
#[derive(Deserialize)]
pub struct Key {
    frame: f32,
    value: Vec<f32>,
}
#[derive(Deserialize)]
pub struct Track {
    bone: usize,
    scale: Vec<Key>,
    rotation: Vec<Key>,
    translation: Vec<Key>,
}
#[derive(Deserialize, serde::Serialize)]
pub struct ClipReference {
    pub id: String,
}
#[derive(Deserialize)]
pub struct Clip {
    pub id: String,
    pub frames: u32,
    pub rate: u32,
    pub r#loop: bool,
    tracks: Vec<Track>,
    visibility: Vec<Visibility>,
    materials: Vec<MaterialTrack>,
}
#[derive(Deserialize)]
pub struct Visibility {
    name: String,
    keys: Vec<Key>,
}
#[derive(Deserialize)]
pub struct MaterialTrack {
    material: String,
    parameter: String,
    channels: [Vec<Key>; 4],
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct MeshInfo {
    pub name: String,
    pub material: String,
    #[serde(default)]
    pub top_origin_uv: bool,
    #[serde(default)]
    pub secondary_uv: Option<Vec<f32>>,
    #[serde(default)]
    pub tangent0: Option<Vec<f32>>,
    #[serde(default)]
    pub color0: Option<Vec<f32>>,
    #[serde(default)]
    pub mask_uv: Option<[f32; 4]>,
    #[serde(default)]
    pub highlight: Option<usize>,
    #[serde(default)]
    pub highlight_color: [f32; 4],
    #[serde(default = "unit_uv")]
    pub highlight_uv: [f32; 4],
    #[serde(default)]
    pub highlight_wrap: [f32; 4],
    #[serde(default)]
    pub underlay: Option<usize>,
    #[serde(default = "unit_uv")]
    pub underlay_uv: [f32; 4],
    #[serde(default)]
    pub underlay_wrap: [f32; 4],
    #[serde(default = "all_channels")]
    pub mask_channels: [f32; 4],
    #[serde(default)]
    pub uv_origins: [f32; 4],
    #[serde(default)]
    pub surface: Option<SurfaceInfo>,
}
#[derive(Deserialize)]
pub struct SurfaceInfo {
    #[serde(default)]
    pub motion: Option<MaterialMotion>,
    pub values: Vec<[f32; 4]>,
    pub textures: Vec<i32>,
    pub wraps: Vec<[f32; 4]>,
    #[serde(default, rename = "tintSubsurfaceByBaseColor")]
    pub tint_subsurface_by_base_color: bool,
    #[serde(default, rename = "constantColorBase")]
    pub constant_color_base: Vec<f32>,
    #[serde(default, rename = "layerEmission")]
    pub layer_emission: bool,
    #[serde(default, rename = "surfaceLayers")]
    pub surface_layers: bool,
    #[serde(default)]
    pub effect: u32,
    #[serde(default, rename = "effectLink")]
    pub effect_link: u32,
    #[serde(default, rename = "restorationEffect")]
    pub restoration_effect: u32,
    #[serde(default, rename = "gemProbeTexture")]
    pub gem_probe_texture: Option<usize>,
    #[serde(default, rename = "restorationValues")]
    pub restoration_values: Vec<[f32; 4]>,
}
#[derive(Deserialize)]
pub struct MaterialMotion {
    pub displaced: bool,
    pub scale: f32,
    pub controls: [f32; 4],
    pub uv: [f32; 4],
    pub tint: [f32; 4],
}

// The motion uniforms follow the common material and restoration blocks.
pub(super) const MOTION_OFFSET: usize = 388;
impl MaterialMotion {
    fn channel(&self, name: &str) -> Option<(usize, usize)> {
        let (offset, width) = match (self.displaced, name) {
            (true, "DisplacementHeight") | (false, "LightTblIndex") => (0, 1),
            (false, "RimMaskEnable") => (1, 1),
            (false, "EffectTexRotate") => (2, 1),
            (false, "EffectVal") => (3, 1),
            (true, "UVScaleOffset3") => (4, 4),
            (false, "EffectTexScaleU") => (4, 1),
            (false, "EffectTexScaleV") => (5, 1),
            (false, "EffectTexTranslateU") => (6, 1),
            (false, "EffectTexTranslateV") => (7, 1),
            (false, "EffectColor01") => (8, 3),
            (false, "EffectColPower") => (11, 1),
            (false, "ScaleUV") => (13, 1),
            _ => return None,
        };
        Some((MOTION_OFFSET + offset, width))
    }
}
fn all_channels() -> [f32; 4] {
    [1.0; 4]
}
fn unit_uv() -> [f32; 4] {
    [1.0, 1.0, 0.0, 0.0]
}
#[derive(Deserialize)]
pub struct Rig {
    #[serde(skip)]
    pub transition: Option<Transition>,
    pub bones: Vec<Bone>,
    pub clips: Vec<ClipReference>,
    pub clip: Option<Clip>,
    pub warnings: Vec<String>,
    pub meshes: Vec<MeshInfo>,
}
type Locals = (Vec<Vec3>, Vec<Quat>, Vec<Vec3>);

pub struct Transition {
    start: Locals,
    frames: f32,
}

impl Rig {
    // Blend local transforms before parent scale compensation and manual pose offsets.
    // The outgoing clip can be released as soon as its last pose has been sampled.
    pub fn blend_from(&mut self, source: &Rig, seconds: f32, position: f32) {
        let (Some(previous), Some(next)) = (&source.clip, &self.clip) else { return };
        let frames = (seconds * next.rate as f32).min(next.frames.saturating_sub(1) as f32);
        if frames > 0.0 {
            self.transition = Some(Transition {
                start: source.blended_pose((position * previous.rate as f32).min(previous.frames.saturating_sub(1) as f32)),
                frames,
            });
        }
    }

    pub fn visible(&self, index: usize, frame: f32) -> bool {
        let Some(clip) = &self.clip else {
            return true;
        };
        clip.visibility
            .iter()
            .find(|track| track.name == self.meshes[index].name)
            .and_then(|track| {
                track
                    .keys
                    .iter()
                    .rev()
                    .find(|key| key.frame <= frame)
                    .or(track.keys.first())
            })
            .and_then(|key| key.value.first())
            .is_none_or(|value| *value != 0.0)
    }
    pub fn material(&self, index: usize, frame: f32, base: &[f32]) -> Vec<f32> {
        let mut values = base.to_vec();
        let mut origins = self.meshes[index].uv_origins;
        if values.len() >= 48 && self.meshes[index].mask_uv.is_none() {
            let uv = [values[20], values[21], values[22], values[23]];
            values[32..36].copy_from_slice(&uv);
        }
        if let Some(clip) = &self.clip {
            for track in clip
                .materials
                .iter()
                .filter(|track| track.material == self.meshes[index].material)
            {
                if let Some((offset, width)) = self.meshes[index].surface.as_ref()
                    .and_then(|s| s.motion.as_ref()).and_then(|m| m.channel(&track.parameter))
                {
                    let Some(target) = values.get_mut(offset..offset + width) else { continue };
                    for (value, keys) in target.iter_mut().zip(&track.channels) {
                        if matches!(track.parameter.as_str(), "EffectVal" | "RimMaskEnable") {
                            // Boolean channels hold the previous state between keys.
                            let i = keys.partition_point(|k| k.frame <= frame).saturating_sub(1);
                            if let Some(v) = keys.get(i).and_then(|k| k.value.first()) { *value = *v; }
                        } else if let Some(v) = scalar(keys, frame) {
                            *value = v;
                        }
                    }
                    continue;
                }
                if track.parameter == "BaseColorGain" {
                    if let Some(gain) = track.channels.first().and_then(|keys| scalar(keys, frame)) {
                        let color = self.meshes[index].surface.as_ref().map(|s| s.constant_color_base.as_slice()).unwrap_or(&[]);
                        for channel in 0..3 {
                            values[channel] = color.get(channel).copied().unwrap_or(base[channel]) * gain;
                        }
                    }
                    continue;
                }
                if track.parameter == "UvOrigins" {
                    for (channel, keys) in track.channels.iter().enumerate() {
                        if let Some(value) = scalar(keys, frame) {
                            origins[channel] = value;
                        }
                    }
                    continue;
                }
                let offset = match track.parameter.as_str() {
                    "BaseColor" => 0,
                    "BaseColorLayer1" => 4,
                    "BaseColorLayer2" => 8,
                    "BaseColorLayer3" => 12,
                    "BaseColorLayer4" => 16,
                    "UVScaleOffset" => 20,
                    "UVScaleOffset1" if values.len() >= 44 => 40,
                    "UVScaleOffsetNormal" if values.len() >= 104 => 100,
                    "UVScaleOffset2" if values.len() >= 220 => 216,
                    "UnderlayUV" if values.len() >= 60 => 48,
                    "MaskUV" if values.len() >= 36 => 32,
                    "SurfaceAlpha" if values.len() >= 204 => 200,
                    "Layer1OverLerpValue" if values.len() >= 204 => 201,
                    "LayerEmission" if values.len() >= 120 && self.meshes[index].surface.as_ref().is_some_and(|s| s.layer_emission) => 116,
                    "EmissionIntensityLayer1" if values.len() >= 120 => 116,
                    "EmissionIntensityLayer2" if values.len() >= 120 => 117,
                    "EmissionIntensityLayer3" if values.len() >= 120 => 118,
                    "EmissionIntensityLayer4" if values.len() >= 120 => 119,
                    "EmissionColorLayer1" if values.len() >= 124 => 120,
                    "EmissionColorLayer2" if values.len() >= 128 => 124,
                    "EmissionColorLayer3" if values.len() >= 132 => 128,
                    "EmissionColorLayer4" if values.len() >= 136 => 132,
                    parameter if self.meshes[index].surface.as_ref().is_some_and(|s| s.restoration_effect > 0)
                        && parameter.starts_with("RestorationValue") => {
                        let Ok(slot) = parameter[16..].parse::<usize>() else { continue };
                        let kind = self.meshes[index].surface.as_ref().unwrap().restoration_effect;
                        let (start, count) = (324, if matches!(kind, 5 | 6 | 10) { 15 } else { 10 });
                        if slot >= count || values.len() < start + (slot + 1) * 4 { continue; }
                        start + slot * 4
                    }
                    "EmissionGain" | "EmissionIntensity" if values.len() >= 74 => 70,
                    "EmissionScale" if values.len() >= 91 => 87,
                    parameter if self.meshes[index].surface.as_ref().is_some_and(|s| s.effect > 0)
                        && parameter.starts_with("FireValue") => {
                        let Ok(slot) = parameter[9..].parse::<usize>() else { continue };
                        if slot > 8 || values.len() < 64 + (slot + 1) * 4 { continue; }
                        64 + slot * 4
                    }
                    _ => continue,
                };
                // Scalar tracks share a row with other, independently animated properties.
                let width = match track.parameter.as_str() {
                    "SurfaceAlpha" | "Layer1OverLerpValue" | "EmissionGain" | "EmissionIntensity"
                    | "EmissionScale" | "EmissionIntensityLayer1" | "EmissionIntensityLayer2"
                    | "EmissionIntensityLayer3" | "EmissionIntensityLayer4" => 1,
                    _ => 4,
                };
                for (channel, keys) in track.channels.iter().take(width).enumerate() {
                    if let Some(value) = scalar(keys, frame) {
                        values[offset + channel] = value;
                        if offset == 20
                            && values.len() >= 48
                            && self.meshes[index].mask_uv.is_none()
                        {
                            values[32 + channel] = value;
                        }
                    }
                }
            }
        }
        // Asset origins remain independent of animated translations. Apply them
        // once after evaluating the channels so rest and animated poses agree.
        values[22] += origins[0];
        values[23] += origins[1];
        if values.len() >= 48 && self.meshes[index].mask_uv.is_none() {
            values[34] += origins[0];
            values[35] += origins[1];
        }
        if values.len() >= 60 {
            values[50] += origins[2];
            values[51] += origins[3];
        }
        values
    }
    pub fn validate(&self, meshes: usize) -> Result<(), String> {
        if self.bones.len() > 512
            || self.clips.len() > 2048
            || self.meshes.len() != meshes
            || self.warnings.len() > 32
        {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        for (i, bone) in self.bones.iter().enumerate() {
            if bone.parent < -1
                || bone.parent >= i as i32
                || bone.joint < -1
                || bone.joint >= 512
                || bone.name.len() > 4096
                || bone
                    .scale
                    .iter()
                    .chain(&bone.rotation)
                    .chain(&bone.translation)
                    .chain(&bone.inverse_bind)
                    .any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
            {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
        }
        if let Some(clip) = &self.clip {
            if clip.frames == 0
                || clip.frames > 18000
                || clip.rate == 0
                || clip.rate > 240
                || clip.tracks.len() > self.bones.len()
            {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            let mut keys = 0;
            for track in &clip.tracks {
                if track.bone >= self.bones.len() {
                    return Err("KM-MODEL-UNSUPPORTED".into());
                }
                for (curve, width) in [
                    (&track.scale, 3),
                    (&track.rotation, 4),
                    (&track.translation, 3),
                ] {
                    keys += curve.len();
                    if keys > 250_000 {
                        return Err("KM-MODEL-UNSUPPORTED".into());
                    }
                    let mut previous = -1.0;
                    for key in curve {
                        if key.frame < previous
                            || key.frame >= clip.frames as f32
                            || key.value.len() != width
                            || key
                                .value
                                .iter()
                                .any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
                        {
                            return Err("KM-MODEL-UNSUPPORTED".into());
                        }
                        previous = key.frame;
                    }
                }
            }
            if clip.visibility.len() > 512 || clip.materials.len() > 4096 {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            for track in &clip.materials {
                if self.meshes.iter().any(|mesh| mesh.material == track.material
                    && mesh.surface.as_ref().is_some_and(|surface| surface.restoration_effect == 10))
                    && track.parameter.starts_with("RestorationValue")
                {
                    let slot = track.parameter[16..].parse::<usize>().map_err(|_| "KM-MODEL-UNSUPPORTED")?;
                    // Source scalar curves occupy only the22 owned scalar slots.
                    // UV selectors, palette vectors and unused ABI rows are static.
                    if slot >= 6 || slot == 5 && track.channels[2..].iter().any(|c| !c.is_empty()) {
                        return Err("KM-MODEL-UNSUPPORTED".into());
                    }
                }
            }
            for curve in clip.visibility.iter().map(|track| &track.keys).chain(
                clip.materials
                    .iter()
                    .flat_map(|track| track.channels.iter()),
            ) {
                keys += curve.len();
                if keys > 250_000 {
                    return Err("KM-MODEL-UNSUPPORTED".into());
                }
                let mut previous = -1.0;
                for key in curve {
                    if !key.frame.is_finite()
                        || key.frame < 0.0
                        || key.frame < previous
                        || key.frame > 18000.0
                        || key.value.len() != 1
                        || key
                            .value
                            .iter()
                            .any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
                    {
                        return Err("KM-MODEL-UNSUPPORTED".into());
                    }
                    previous = key.frame;
                }
            }
        }
        Ok(())
    }
    pub fn matrices(&self, frame: f32) -> Vec<[f32; 16]> {
        self.posed(frame, &[]).0
    }
    fn local_pose(&self, frame: f32) -> Locals {
        let mut scales: Vec<Vec3> = self
            .bones
            .iter()
            .map(|b| Vec3::from_array(b.scale))
            .collect();
        let mut rotations: Vec<Quat> = self
            .bones
            .iter()
            .map(|b| Quat::from_array(b.rotation))
            .collect();
        let mut translations: Vec<Vec3> = self
            .bones
            .iter()
            .map(|b| Vec3::from_array(b.translation))
            .collect();
        if let Some(clip) = &self.clip {
            for track in &clip.tracks {
                if let Some(v) = sample(&track.scale, frame, false) {
                    scales[track.bone] = Vec3::new(v[0], v[1], v[2]);
                }
                if let Some(v) = sample(&track.translation, frame, false) {
                    translations[track.bone] = Vec3::new(v[0], v[1], v[2]);
                }
                if let Some(v) = sample(&track.rotation, frame, true) {
                    rotations[track.bone] = Quat::from_array(v);
                }
            }
        }
        (scales, rotations, translations)
    }

    fn blended_pose(&self, frame: f32) -> Locals {
        let (mut scales, mut rotations, mut translations) = self.local_pose(frame);
        if let Some(blend) = self.transition.as_ref().filter(|b| frame < b.frames) {
            let t = (frame / blend.frames).clamp(0.0, 1.0);
            let t = t * t * (3.0 - 2.0 * t);
            let (s, r, p) = &blend.start;
            for i in 0..self.bones.len() {
                scales[i] = s[i].lerp(scales[i], t);
                rotations[i] = r[i].normalize().slerp(rotations[i].normalize(), t);
                translations[i] = p[i].lerp(translations[i], t);
            }
        }
        (scales, rotations, translations)
    }
    pub fn posed(&self, frame: f32, pose: &[(usize, [f32; 3])]) -> (Vec<[f32; 16]>, Vec<Mat4>) {
        let (scales, mut rotations, translations) = self.blended_pose(frame);
        // Apply local offsets after sampling so playback and scrubbing retain the pose.
        for &(index, [x, y, z]) in pose {
            if let Some(rotation) = rotations.get_mut(index) {
                *rotation *= Quat::from_euler(glam::EulerRot::XYZ, x.to_radians(), y.to_radians(), z.to_radians());
            }
        }
        let mut global = vec![Mat4::IDENTITY; self.bones.len()];
        let mut joints = vec![Mat4::IDENTITY.to_cols_array(); 512];
        for (i, bone) in self.bones.iter().enumerate() {
            let rotation_scale = Mat4::from_quat(rotations[i]) * Mat4::from_scale(scales[i]);
            global[i] = if bone.parent >= 0 {
                let parent = bone.parent as usize;
                let compensation = if bone.compensate_scale {
                    Mat4::from_scale(scales[parent].map(|v| {
                        if v.abs() > 0.000001 {
                            1.0 / v
                        } else {
                            0.0
                        }
                    }))
                } else {
                    Mat4::IDENTITY
                };
                global[parent]
                    * Mat4::from_translation(translations[i])
                    * compensation
                    * rotation_scale
            } else {
                Mat4::from_translation(translations[i]) * rotation_scale
            };
            if bone.joint >= 0 {
                joints[bone.joint as usize] =
                    (global[i] * Mat4::from_cols_array(&bone.inverse_bind)).to_cols_array();
            }
        }
        (joints, global)
    }
}
fn scalar(keys: &[Key], frame: f32) -> Option<f32> {
    let first = keys.first()?;
    let right = keys
        .partition_point(|key| key.frame <= frame)
        .min(keys.len() - 1);
    let b = &keys[right];
    let a = if b.frame <= frame {
        b
    } else if right > 0 {
        &keys[right - 1]
    } else {
        first
    };
    let t = if b.frame > a.frame {
        ((frame - a.frame) / (b.frame - a.frame)).clamp(0.0, 1.0)
    } else {
        0.0
    };
    Some(a.value.first()? + (b.value.first()? - a.value.first()?) * t)
}
fn sample(keys: &[Key], frame: f32, rotation: bool) -> Option<[f32; 4]> {
    let first = keys.first()?;
    let right = keys
        .partition_point(|key| key.frame <= frame)
        .min(keys.len() - 1);
    let b = &keys[right];
    let a = if b.frame <= frame {
        b
    } else if right > 0 {
        &keys[right - 1]
    } else {
        first
    };
    let amount = if b.frame > a.frame {
        ((frame - a.frame) / (b.frame - a.frame)).clamp(0.0, 1.0)
    } else {
        0.0
    };
    let mut output = [0.0; 4];
    if rotation {
        let qa = Quat::from_xyzw(a.value[0], a.value[1], a.value[2], a.value[3]).normalize();
        let qb = Quat::from_xyzw(b.value[0], b.value[1], b.value[2], b.value[3]).normalize();
        output = qa.slerp(qb, amount).to_array();
    } else {
        for (i, value) in output.iter_mut().enumerate().take(3) {
            *value = a.value[i] + (b.value[i] - a.value[i]) * amount;
        }
    }
    Some(output)
}
