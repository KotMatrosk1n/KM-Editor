// SPDX-License-Identifier: GPL-3.0-only
use glam::{Mat4, Vec2, Vec3};
use wgpu::util::DeviceExt;

fn pipeline(
    device: &wgpu::Device,
    format: wgpu::TextureFormat,
    vertex: &str,
    fragment: &str,
    buffers: &[wgpu::VertexBufferLayout],
) -> wgpu::RenderPipeline {
    let module = device.create_shader_module(wgpu::ShaderModuleDescriptor {
        label: Some("Model overlays"),
        source: wgpu::ShaderSource::Wgsl(include_str!("overlays.wgsl").into()),
    });
    device.create_render_pipeline(&wgpu::RenderPipelineDescriptor {
        label: Some("Model overlays"),
        layout: None,
        vertex: wgpu::VertexState {
            module: &module,
            entry_point: Some(vertex),
            compilation_options: Default::default(),
            buffers,
        },
        fragment: Some(wgpu::FragmentState {
            module: &module,
            entry_point: Some(fragment),
            compilation_options: Default::default(),
            targets: &[Some(format.into())],
        }),
        primitive: Default::default(),
        depth_stencil: None,
        multisample: Default::default(),
        multiview: None,
        cache: None,
    })
}
fn pass<'a>(
    encoder: &'a mut wgpu::CommandEncoder,
    target: &wgpu::TextureView,
) -> wgpu::RenderPass<'a> {
    encoder.begin_render_pass(&wgpu::RenderPassDescriptor {
        label: Some("Model overlays"),
        color_attachments: &[Some(wgpu::RenderPassColorAttachment {
            view: target,
            resolve_target: None,
            depth_slice: None,
            ops: wgpu::Operations {
                load: wgpu::LoadOp::Load,
                store: wgpu::StoreOp::Store,
            },
        })],
        depth_stencil_attachment: None,
        timestamp_writes: None,
        occlusion_query_set: None,
    })
}

pub struct Comparison {
    pub views: [wgpu::TextureView; 2],
    pub size: (u32, u32),
    pipeline: wgpu::RenderPipeline,
    settings: wgpu::Buffer,
    group: wgpu::BindGroup,
}
impl Comparison {
    pub fn new(device: &wgpu::Device, c: &wgpu::SurfaceConfiguration) -> Self {
        let pipeline = pipeline(device, c.format, "screen", "compare", &[]);
        let views = std::array::from_fn(|_| {
            device
                .create_texture(&wgpu::TextureDescriptor {
                    label: Some("Model comparison"),
                    size: wgpu::Extent3d {
                        width: c.width,
                        height: c.height,
                        depth_or_array_layers: 1,
                    },
                    mip_level_count: 1,
                    sample_count: 1,
                    dimension: wgpu::TextureDimension::D2,
                    format: c.format,
                    usage: wgpu::TextureUsages::RENDER_ATTACHMENT
                        | wgpu::TextureUsages::TEXTURE_BINDING,
                    view_formats: &[],
                })
                .create_view(&Default::default())
        });
        let settings = device.create_buffer(&wgpu::BufferDescriptor {
            label: Some("Comparison mode"),
            size: 16,
            usage: wgpu::BufferUsages::UNIFORM | wgpu::BufferUsages::COPY_DST,
            mapped_at_creation: false,
        });
        let group = device.create_bind_group(&wgpu::BindGroupDescriptor {
            label: Some("Model comparison"),
            layout: &pipeline.get_bind_group_layout(0),
            entries: &[
                wgpu::BindGroupEntry {
                    binding: 0,
                    resource: wgpu::BindingResource::TextureView(&views[0]),
                },
                wgpu::BindGroupEntry {
                    binding: 1,
                    resource: wgpu::BindingResource::TextureView(&views[1]),
                },
                wgpu::BindGroupEntry {
                    binding: 2,
                    resource: settings.as_entire_binding(),
                },
            ],
        });
        Self {
            views,
            size: (c.width, c.height),
            pipeline,
            settings,
            group,
        }
    }
    pub fn draw(
        &self,
        queue: &wgpu::Queue,
        encoder: &mut wgpu::CommandEncoder,
        color: &wgpu::TextureView,
        mode: u32,
        split: f32,
    ) {
        queue.write_buffer(
            &self.settings,
            0,
            bytemuck::cast_slice(&[mode as f32, split, 0., 0.]),
        );
        let mut pass = pass(encoder, color);
        pass.set_pipeline(&self.pipeline);
        pass.set_bind_group(0, &self.group, &[]);
        pass.draw(0..3, 0..1);
    }
}

pub fn project(vp: Mat4, global: &[Mat4], size: Vec2, side: bool) -> Vec<(usize, Vec2)> {
    let mut result = Vec::new();
    for (i, matrix) in global.iter().enumerate() {
        let clip = vp * matrix.w_axis;
        if clip.w <= 0. || clip.z < 0. || clip.z > clip.w {
            continue;
        }
        let ndc = clip.truncate().truncate() / clip.w;
        if !ndc.is_finite() || ndc.abs().max_element() > 1. {
            continue;
        }
        let mut pixel = (ndc * Vec2::new(0.5, -0.5) + Vec2::splat(0.5)) * size;
        if side {
            pixel.x *= 0.5;
        }
        result.push((i, pixel));
    }
    result
}

pub struct Skeleton(wgpu::RenderPipeline);
impl Skeleton {
    pub fn new(device: &wgpu::Device, format: wgpu::TextureFormat) -> Self {
        Self(pipeline(
            device,
            format,
            "joint",
            "paint",
            &[wgpu::VertexBufferLayout {
                array_stride: 20,
                step_mode: wgpu::VertexStepMode::Vertex,
                attributes: &wgpu::vertex_attr_array![0=>Float32x2,1=>Float32x3],
            }],
        ))
    }
    pub fn draw(
        &self,
        device: &wgpu::Device,
        encoder: &mut wgpu::CommandEncoder,
        color: &wgpu::TextureView,
        bones: &[super::animation::Bone],
        points: &[(usize, Vec2)],
        active: Option<usize>,
        size: Vec2,
        side: bool,
        ghost: Option<Vec3>,
    ) {
        if points.is_empty() {
            return;
        }
        let mut vertices = Vec::<[f32; 5]>::new();
        let mut quad = |a: Vec2, b: Vec2, c: Vec2, d: Vec2, rgb: Vec3| {
            for point in [a, b, c, a, c, d] {
                let p = point / size * Vec2::new(2., -2.) + Vec2::new(-1., 1.);
                vertices.push([p.x, p.y, rgb.x, rgb.y, rgb.z]);
                if side {
                    vertices.push([p.x + 1., p.y, rgb.x, rgb.y, rgb.z]);
                }
            }
        };
        let mut positions = vec![None; bones.len()];
        for &(i, p) in points {
            positions[i] = Some(p);
        }
        let gold = Vec3::new(1., 0.55, 0.03);
        let cyan = ghost.unwrap_or(Vec3::new(0.12, 0.85, 1.));
        for &(i, p) in points {
            let Some(Some(parent)) = positions.get(bones[i].parent as usize) else {
                continue;
            };
            let normal = (p - *parent).normalize_or_zero().perp();
            for (radius, rgb) in [
                (if ghost.is_some() { 0.8 } else { 1.8 }, ghost.unwrap_or(Vec3::ZERO)),
                (0.9, if active == Some(i) { gold } else { cyan }),
            ] {
                let w = normal * radius;
                quad(*parent + w, *parent - w, p - w, p + w, rgb);
            }
        }
        for &(i, p) in points
            .iter()
            .filter(|(i, _)| Some(*i) != active)
            .chain(points.iter().filter(|(i, _)| Some(*i) == active))
        {
            let chosen = Some(i) == active;
            let r = if chosen { 7. } else if ghost.is_some() { 1. } else { 3. };
            for (radius, rgb) in [(r + 1., Vec3::ZERO), (r, if chosen { gold } else { cyan })] {
                let x = Vec2::X * radius;
                let y = Vec2::Y * radius;
                quad(p - x, p - y, p + x, p + y, rgb);
            }
        }
        let buffer = device.create_buffer_init(&wgpu::util::BufferInitDescriptor {
            label: Some("Bone overlay"),
            contents: bytemuck::cast_slice(&vertices),
            usage: wgpu::BufferUsages::VERTEX,
        });
        let mut pass = pass(encoder, color);
        pass.set_pipeline(&self.0);
        pass.set_vertex_buffer(0, buffer.slice(..));
        pass.draw(0..vertices.len() as u32, 0..1);
    }
}
