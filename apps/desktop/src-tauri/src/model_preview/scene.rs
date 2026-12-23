// SPDX-License-Identifier: GPL-3.0-only
use glam::Vec3;

#[derive(Clone, PartialEq)]
pub struct Texture {
    pub width: u32,
    pub height: u32,
    pub layers: u32,
    pub format: wgpu::TextureFormat,
    pub bytes: Vec<u8>,
    pub mips: Vec<Vec<u8>>,
}
pub struct Primitive {
    pub vertices: Vec<f32>,
    pub indices: Vec<u32>,
    pub texture: Option<usize>,
    pub mask: Option<usize>,
    pub material: [f32; 28],
    pub blend: bool,
    pub additive: bool,
}
pub struct Scene {
    pub resolution: u32,
    pub textures: Vec<Texture>,
    pub primitives: Vec<Primitive>,
    pub center: Vec3,
    pub radius: f32,
    pub floor: f32,
    pub rig: super::animation::Rig,
}
struct Reader<'a> {
    bytes: &'a [u8],
    at: usize,
}
impl<'a> Reader<'a> {
    fn take(&mut self, n: usize) -> Result<&'a [u8], String> {
        let end = self.at.checked_add(n).ok_or("KM-MODEL-UNSUPPORTED")?;
        let result = self.bytes.get(self.at..end).ok_or("KM-MODEL-UNSUPPORTED")?;
        self.at = end;
        Ok(result)
    }
    fn u32(&mut self) -> Result<u32, String> {
        Ok(u32::from_le_bytes(self.take(4)?.try_into().unwrap()))
    }
    fn count(&mut self, max: usize) -> Result<usize, String> {
        let n = self.u32()? as usize;
        if n > max {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        Ok(n)
    }
    fn float(&mut self) -> Result<f32, String> {
        let v = f32::from_bits(self.u32()?);
        if !v.is_finite() || v.abs() > 1_000_000.0 {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        Ok(v)
    }
}
// Exact native 2D states consumed by gem_sample; other tuples stay rejected.
fn gem_wrap_supported(w: &[f32]) -> bool {
    (w[0] == w[1] && [0.0, 1.0].contains(&w[0])) || (w[0] == 0.0 && w[1] == 1.0) || (w[0] == 1.0 && w[1] == 0.0) || (w[0] == 2.0 && w[1] == 0.0)
}
impl Scene {
    pub fn read(bytes: &[u8]) -> Result<Self, String> {
        if bytes.len() > 96 * 1024 * 1024 {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        let mut r = Reader { bytes, at: 0 };
        let version = r.take(4)?;
        let mipmapped = version == b"KMV3";
        if !mipmapped && version != b"KMV2" {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        let resolution = if mipmapped { r.u32()? } else { 1 };
        if !matches!(resolution, 1 | 2 | 4) {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        let mesh_count = r.count(256)?;
        let texture_count = r.count(128)?;
        if mesh_count == 0 {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        let mut textures = Vec::new();
        let mut texture_bytes = 0;
        for _ in 0..texture_count {
            let width = r.count(4096)? as u32;
            let height = r.count(4096)? as u32;
            let (format, block) = match r.u32()? {
                0x1505 => (wgpu::TextureFormat::Rgba16Float, 8),
                0x0b01 => (wgpu::TextureFormat::Rgba8Unorm, 4),
                0x0b06 => (wgpu::TextureFormat::Rgba8UnormSrgb, 4),
                0x1a01 => (wgpu::TextureFormat::Bc1RgbaUnorm, 8),
                0x1a06 => (wgpu::TextureFormat::Bc1RgbaUnormSrgb, 8),
                0x1b01 => (wgpu::TextureFormat::Bc2RgbaUnorm, 16),
                0x1b06 => (wgpu::TextureFormat::Bc2RgbaUnormSrgb, 16),
                0x1c01 => (wgpu::TextureFormat::Bc3RgbaUnorm, 16),
                0x1c06 => (wgpu::TextureFormat::Bc3RgbaUnormSrgb, 16),
                0x1d01 => (wgpu::TextureFormat::Bc4RUnorm, 8),
                0x1e01 => (wgpu::TextureFormat::Bc5RgUnorm, 16),
                0x1f05 => (wgpu::TextureFormat::Bc6hRgbFloat, 16),
                0x2001 => (wgpu::TextureFormat::Bc7RgbaUnorm, 16),
                0x2006 => (wgpu::TextureFormat::Bc7RgbaUnormSrgb, 16),
                _ => return Err("KM-MODEL-UNSUPPORTED".into()),
            };
            if width == 0 || height == 0 {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            let levels = if mipmapped { r.count(13)? } else { 1 };
            let half_cube = format == wgpu::TextureFormat::Rgba16Float;
            let bc6_cube = format == wgpu::TextureFormat::Bc6hRgbFloat;
            let layers = if half_cube || bc6_cube { 6 } else { 1 };
            if half_cube && (width != height || width > 512 || levels != 1)
                || bc6_cube && (width != 128 || height != 128 || levels != 8)
            {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            let max_levels = 32 - width.max(height).leading_zeros();
            if levels == 0 || levels > max_levels as usize {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            let mut data = Vec::new();
            for level in 0..levels {
                let w = (width >> level).max(1);
                let h = (height >> level).max(1);
                let count = r.count(64 * 1024 * 1024)?;
                texture_bytes += count;
                let (bw, bh) = format.block_dimensions();
                if count != (w.div_ceil(bw) * h.div_ceil(bh) * block * layers) as usize
                    || texture_bytes > 64 * 1024 * 1024
                {
                    return Err("KM-MODEL-UNSUPPORTED".into());
                }
                let pixels = r.take(count)?;
                if half_cube && pixels.chunks_exact(2).any(|word| u16::from_le_bytes(word.try_into().unwrap()) & 0x7c00 == 0x7c00) {
                    return Err("KM-MODEL-UNSUPPORTED".into());
                }
                data.push(pixels.to_vec());
            }
            textures.push(Texture {
                width,
                height,
                layers,
                format,
                bytes: data.remove(0),
                mips: data,
            });
        }
        let mut primitives = Vec::new();
        let mut total_vertices = 0;
        let mut total_indices = 0;
        let mut min = Vec3::splat(f32::MAX);
        let mut max = Vec3::splat(f32::MIN);
        for _ in 0..mesh_count {
            let vertex_count = r.count(500_000)?;
            let index_count = r.count(3_000_000)?;
            total_vertices += vertex_count;
            total_indices += index_count;
            if vertex_count == 0
                || index_count == 0
                || index_count % 3 != 0
                || total_vertices > 500_000
                || total_indices > 3_000_000
            {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            let material = r.u32()?;
            let texture = if material == u32::MAX {
                None
            } else if material < texture_count as u32 {
                Some(material as usize)
            } else {
                return Err("KM-MODEL-UNSUPPORTED".into());
            };
            let mask = r.u32()?;
            let mask = if mask == u32::MAX {
                None
            } else if mask < texture_count as u32 {
                Some(mask as usize)
            } else {
                return Err("KM-MODEL-UNSUPPORTED".into());
            };
            let mut material = [0.0; 28];
            for value in &mut material {
                *value = r.float()?;
            }
            let blend_mode = r.u32()?;
            if blend_mode > 2 {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            let blend = blend_mode != 0;
            let additive = blend_mode == 2;
            let mut vertices = Vec::with_capacity(vertex_count * 16);
            for _ in 0..vertex_count {
                let pos = Vec3::new(r.float()?, r.float()?, r.float()?);
                min = min.min(pos);
                max = max.max(pos);
                vertices.extend_from_slice(&pos.to_array());
                for _ in 0..5 {
                    vertices.push(r.float()?);
                }
                for _ in 0..4 {
                    let joint = r.float()?;
                    if !(0.0..512.0).contains(&joint) || joint.fract() != 0.0 {
                        return Err("KM-MODEL-UNSUPPORTED".into());
                    }
                    vertices.push(joint);
                }
                for _ in 0..4 {
                    let weight = r.float()?;
                    if !(0.0..=1.0).contains(&weight) {
                        return Err("KM-MODEL-UNSUPPORTED".into());
                    }
                    vertices.push(weight);
                }
            }
            let mut indices = Vec::with_capacity(index_count);
            for _ in 0..index_count {
                let index = r.u32()?;
                if index >= vertex_count as u32 {
                    return Err("KM-MODEL-UNSUPPORTED".into());
                }
                indices.push(index);
            }
            primitives.push(Primitive {
                vertices,
                indices,
                texture,
                mask,
                material,
                blend,
                additive,
            });
        }
        let metadata_size = r.count(16 * 1024 * 1024)?;
        let rig: super::animation::Rig =
            serde_json::from_slice(r.take(metadata_size)?).map_err(|_| "KM-MODEL-UNSUPPORTED")?;
        rig.validate(mesh_count)?;
        for (mesh, primitive) in rig.meshes.iter().zip(&primitives) {
            if mesh.secondary_uv.as_ref().is_some_and(|uv| {
                uv.len() != primitive.vertices.len() / 8
                    || uv.iter().any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
            }) {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            if primitive.texture.is_some_and(|i| textures[i].layers != 1)
                || primitive.mask.is_some_and(|i| textures[i].layers != 1)
                || mesh.color0.as_ref().is_some_and(|c| c.len() != primitive.vertices.len() / 4
                    || c.iter().any(|v| !v.is_finite() || !(0.0..=1.0).contains(v)))
                || mesh.tangent0.as_ref().is_some_and(|t| t.len() != primitive.vertices.len() / 4
                    || t.iter().any(|v| !v.is_finite() || v.abs() > 1_000_000.0)) {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
            if let Some(surface) = &mesh.surface {
                if surface.values.len() != 41
                    || surface.motion.as_ref().is_some_and(|m| {
                        surface.restoration_effect != 0 || surface.effect != 0 || surface.surface_layers || surface.layer_emission
                            || m.controls.iter().chain(&m.uv).chain(&m.tint).chain([&m.scale])
                                .any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
                            || m.displaced && (mesh.tangent0.is_some() || !matches!(m.controls[1], 0.0 | 1.0)
                                || m.controls[1] == 1.0 && mesh.secondary_uv.is_none())
                    })
                    || !surface.constant_color_base.is_empty() && surface.constant_color_base.len() != 3
                    || surface.constant_color_base.iter().any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
                    || surface.restoration_effect > 10 || surface.restoration_effect == 9
                    || surface.restoration_effect > 0 && surface.restoration_values.len() != if matches!(surface.restoration_effect, 5 | 6 | 10) { 15 } else { 10 }
                    || surface.layer_emission && surface.effect != 0
                    || surface.surface_layers
                        && (surface.layer_emission || surface.effect != 0 || mesh.secondary_uv.is_none())
                    || surface.effect > 2
                    || surface.effect_link > 254
                    || surface.textures.len() != 12
                    || surface.wraps.len() != 12
                    || surface
                        .textures
                        .iter()
                        .any(|i| *i < -1 || *i >= texture_count as i32)
                    || surface
                        .values
                        .iter()
                        .chain(&surface.wraps)
                        .chain(&surface.restoration_values)
                        .flatten()
                        .any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
                {
                    return Err("KM-MODEL-UNSUPPORTED".into());
                }
            }
            if let Some(surface) = &mesh.surface {
                if surface.textures.iter().filter_map(|i| usize::try_from(*i).ok()).any(|i| textures[i].layers != 1)
                    || surface.gem_probe_texture.is_some_and(|i| i >= texture_count
                        || textures[i].format != wgpu::TextureFormat::Rgba16Float)
                    || (surface.restoration_effect == 10) != surface.gem_probe_texture.is_some() {
                    return Err("KM-MODEL-UNSUPPORTED".into());
                }
                if surface.restoration_effect == 10 {
                    let selectors = &surface.restoration_values[10][..2];
                    let variant = surface.restoration_values[10][2];
                    let masked = variant == 6.0;
                    let wraps = [&primitive.material[24..26], &mesh.underlay_wrap[..2], &surface.wraps[0][..2], &surface.wraps[2][..2], &surface.wraps[7][..2]];
                    if surface.layer_emission || surface.surface_layers || surface.effect != 0 || primitive.additive
                        || primitive.texture.is_none() || primitive.mask.is_some() != masked || mesh.underlay.is_none() || mesh.tangent0.is_none()
                        || ![0.0, 6.0].contains(&variant) || surface.restoration_values[10][3] != 0.0
                        || masked && selectors.iter().any(|v| *v != 0.0)
                        || masked && !gem_wrap_supported(&primitive.material[26..28])
                        || selectors.iter().any(|v| ![-1.0, 0.0, 1.0].contains(v))
                        || selectors.contains(&1.0) && mesh.secondary_uv.is_none()
                        || surface.textures.iter().enumerate().any(|(i,t)| if [0,2,7].contains(&i) { *t < 0 } else { *t != -1 })
                        || wraps.iter().any(|w| !gem_wrap_supported(w)) {
                        return Err("KM-MODEL-UNSUPPORTED".into());
                    }
                }
            }
            if mesh.highlight.is_some_and(|index| index >= texture_count || textures[index].layers != 1)
                || mesh.underlay.is_some_and(|index| index >= texture_count || textures[index].layers != 1)
                || mesh
                    .mask_uv
                    .iter()
                    .flatten()
                    .chain(&mesh.highlight_uv)
                    .chain(&mesh.highlight_wrap)
                    .chain(&mesh.highlight_color)
                    .chain(&mesh.underlay_uv)
                    .chain(&mesh.underlay_wrap)
                    .chain(&mesh.mask_channels)
                    .chain(&mesh.uv_origins)
                    .any(|v| !v.is_finite() || v.abs() > 1_000_000.0)
            {
                return Err("KM-MODEL-UNSUPPORTED".into());
            }
        }
        let joints = rig.matrices(0.0);
        let stored_bounds = (min, max);
        min = Vec3::splat(f32::MAX);
        max = Vec3::splat(f32::MIN);
        for (i, primitive) in primitives.iter().enumerate() {
            if !rig.visible(i, 0.0) {
                continue;
            }
            for index in &primitive.indices {
                let vertex = &primitive.vertices[*index as usize * 16..][..16];
                let position = Vec3::new(vertex[0], vertex[1], vertex[2]);
                let mut transformed = Vec3::ZERO;
                let mut weight = 0.0;
                for j in 0..4 {
                    if vertex[12 + j] > 0.0 {
                        transformed += glam::Mat4::from_cols_array(&joints[vertex[8 + j] as usize])
                            .transform_point3(position)
                            * vertex[12 + j];
                        weight += vertex[12 + j];
                    }
                }
                let point = if weight > 0.0 { transformed } else { position };
                min = min.min(point);
                max = max.max(point);
            }
        }
        if min.cmpgt(max).any() {
            (min, max) = stored_bounds;
        }
        if r.at != bytes.len() {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        let radius = (max - min).length() * 0.5;
        if !radius.is_finite() || radius < 0.00001 {
            return Err("KM-MODEL-UNSUPPORTED".into());
        }
        Ok(Self {
            resolution,
            textures,
            primitives,
            center: (min + max) * 0.5,
            radius,
            floor: min.y,
            rig,
        })
    }
}
