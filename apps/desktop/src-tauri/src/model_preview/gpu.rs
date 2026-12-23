// SPDX-License-Identifier: GPL-3.0-only
use super::scene::Scene;
use glam::{Mat4, Vec3};
use std::sync::{
    atomic::{AtomicBool, Ordering},
    Arc,
};
use wgpu::util::DeviceExt;
use winit::window::Window;

pub(super) struct Mesh {
    pub(super) vertices: wgpu::Buffer,
    pub(super) indices: wgpu::Buffer,
    pub(super) count: u32,
    pub(super) material: wgpu::BindGroup,
    pub(super) gem: bool,
    pub(super) blend: bool,
    pub(super) additive: bool,
    pub(super) colors: wgpu::Buffer,
    pub(super) values: Vec<f32>,
    pub(super) edges: Option<wgpu::Buffer>,
}
pub struct Renderer {
    // The surface owns a window reference; it must be dropped before the window.
    surface: wgpu::Surface<'static>,
    pub window: Arc<Window>,
    device: wgpu::Device,
    queue: wgpu::Queue,
    config: wgpu::SurfaceConfiguration,
    pipeline: wgpu::RenderPipeline,
    blend_pipeline: wgpu::RenderPipeline,
    additive_pipeline: wgpu::RenderPipeline,
    fire_pipeline: wgpu::RenderPipeline,
    mask_pipeline: wgpu::RenderPipeline,
    wire_pipeline: wgpu::RenderPipeline,
    gem_pipeline: wgpu::RenderPipeline,
    gem_blend_pipeline: wgpu::RenderPipeline,
    gem_wire_pipeline: wgpu::RenderPipeline,
    pub inspection: super::inspection::Inspection,
    display: u32,
    wireframe: bool,
    highlight: Vec<String>,
    blend_seconds: f32,
    pose: Vec<(usize, [f32; 3])>,
    bone: Option<usize>,
    skeleton: Option<super::overlays::Skeleton>,
    compare: u32,
    divider: f32,
    comparison: Option<super::overlays::Comparison>,
    reference: Option<(Vec<Mesh>, super::animation::Rig)>,
    reference_joints: wgpu::Buffer,
    reference_camera: wgpu::BindGroup,
    onion: u32,
    hidden: Vec<usize>,
    selected: Option<usize>,
    orthographic: bool,
    range_start: f32,
    range_end: f32,
    pub frame_ms: f32,
    pub statistics: bool,
    samples: u32,
    measured: std::time::Instant,
    background: super::background::Background,
    background_color: [u8; 3],
    grid: bool,
    light: [f32; 4],
    in_game: bool,
    depth: wgpu::TextureView,
    camera: wgpu::Buffer,
    camera_group: wgpu::BindGroup,
    joints: wgpu::Buffer,
    pub rig: super::animation::Rig,
    pub position: f32,
    pub playing: bool,
    pub looping: bool,
    pub speed: f32,
    tick: std::time::Instant,
    meshes: Vec<Mesh>,
    assets: super::gpu_assets::Assets,
    pub adapter: String,
    failed: Arc<AtomicBool>,
    minimized: bool,
    viewport_visible: bool,
    center: Vec3,
    radius: f32,
    floor: f32,
    yaw: f32,
    pitch: f32,
    distance: f32,
    pan: Vec3,
}
impl Renderer {
    // Express pan and distance in model radii, independent of viewport resolution.
    pub fn bookmark(
        &mut self,
        view: Option<super::CameraView>,
    ) -> Result<super::CameraView, String> {
        if let Some(view) = view {
            let pan = Vec3::from_array(view.pan);
            if !view.yaw.is_finite()
                || !(-std::f32::consts::FRAC_PI_2..=std::f32::consts::FRAC_PI_2).contains(&view.pitch)
                || !(0.19..=10000.0).contains(&view.distance)
                || !pan.is_finite()
                || pan.abs().max_element() > 10.01
            {
                return Err("KM-MODEL-CANCELLED".into());
            }
            self.yaw = view.yaw;
            self.pitch = view.pitch;
            self.distance = view.distance * self.radius;
            self.pan = pan * self.radius;
            self.orthographic = view.orthographic;
            self.window.request_redraw();
        }
        Ok(super::CameraView {
            yaw: self.yaw,
            pitch: self.pitch,
            distance: self.distance / self.radius,
            pan: (self.pan / self.radius).to_array(),
            orthographic: self.orthographic,
        })
    }

    pub fn retain_view(&mut self, previous: &Self) {
        self.yaw = previous.yaw;
        self.pitch = previous.pitch;
        self.distance = previous.distance;
        self.pan = previous.pan;
        self.orthographic = previous.orthographic;
        self.position = previous.position.min(self.duration());
        self.playing = previous.playing;
        self.looping = previous.looping;
        self.speed = previous.speed;
        self.light = previous.light;
    }

    pub async fn new(window: Arc<Window>, mut scene: Scene) -> Result<Self, String> {
        let instance = wgpu::Instance::new(&wgpu::InstanceDescriptor {
            backends: wgpu::Backends::DX12,
            ..Default::default()
        });
        let surface = instance
            .create_surface(window.clone())
            .map_err(|_| "KM-MODEL-GPU-UNAVAILABLE")?;
        // Auto is intentionally internal. No vendor-specific code, backend override, or CPU fallback.
        let adapter = instance
            .request_adapter(&wgpu::RequestAdapterOptions {
                compatible_surface: Some(&surface),
                ..Default::default()
            })
            .await
            .map_err(|_| "KM-MODEL-GPU-UNAVAILABLE")?;
        let info = adapter.get_info();
        if info.backend != wgpu::Backend::Dx12
            || info.device_type == wgpu::DeviceType::Cpu
            || !adapter
                .features()
                .contains(wgpu::Features::TEXTURE_COMPRESSION_BC)
        {
            return Err("KM-MODEL-GPU-UNAVAILABLE".into());
        }
        let (device, queue) = adapter
            .request_device(&wgpu::DeviceDescriptor {
                label: Some("KM Model Preview"),
                required_features: wgpu::Features::TEXTURE_COMPRESSION_BC,
                required_limits: wgpu::Limits::default(),
                memory_hints: wgpu::MemoryHints::MemoryUsage,
                trace: wgpu::Trace::Off,
            })
            .await
            .map_err(|_| "KM-MODEL-GPU-UNAVAILABLE")?;
        let failed = Arc::new(AtomicBool::new(false));
        let flag = failed.clone();
        let redraw = window.clone();
        device.on_uncaptured_error(Box::new(move |_| {
            flag.store(true, Ordering::Release);
            redraw.request_redraw();
        }));
        let flag = failed.clone();
        let redraw = window.clone();
        device.set_device_lost_callback(move |_, _| {
            flag.store(true, Ordering::Release);
            redraw.request_redraw();
        });
        let size = window.inner_size();
        let mut config = surface
            .get_default_config(&adapter, size.width.max(1), size.height.max(1))
            .ok_or("KM-MODEL-GPU-UNAVAILABLE")?;
        let capabilities = surface.get_capabilities(&adapter);
        config.format = capabilities
            .formats
            .iter()
            .copied()
            .find(|f| f.is_srgb())
            .ok_or("KM-MODEL-GPU-UNAVAILABLE")?;
        config.present_mode = wgpu::PresentMode::Fifo;
        config.desired_maximum_frame_latency = 2;
        surface.configure(&device, &config);
        let depth = Self::depth(&device, &config);
        let camera = device.create_buffer(&wgpu::BufferDescriptor {
            label: Some("Camera"),
            size: 112,
            usage: wgpu::BufferUsages::UNIFORM | wgpu::BufferUsages::COPY_DST,
            mapped_at_creation: false,
        });
        let camera_layout = device.create_bind_group_layout(&wgpu::BindGroupLayoutDescriptor {
            label: Some("Camera"),
            entries: &[
                wgpu::BindGroupLayoutEntry {
                    binding: 0,
                    visibility: wgpu::ShaderStages::VERTEX_FRAGMENT,
                    ty: wgpu::BindingType::Buffer {
                        ty: wgpu::BufferBindingType::Uniform,
                        has_dynamic_offset: false,
                        min_binding_size: wgpu::BufferSize::new(112),
                    },
                    count: None,
                },
                wgpu::BindGroupLayoutEntry {
                    binding: 1,
                    visibility: wgpu::ShaderStages::VERTEX,
                    ty: wgpu::BindingType::Buffer {
                        ty: wgpu::BufferBindingType::Storage { read_only: true },
                        has_dynamic_offset: false,
                        min_binding_size: wgpu::BufferSize::new(512 * 64),
                    },
                    count: None,
                },
            ],
        });
        let camera_buffers = || {
            let joints = device.create_buffer_init(&wgpu::util::BufferInitDescriptor {
                label: Some("Skeleton transforms"),
                contents: bytemuck::cast_slice(&scene.rig.matrices(0.0)),
                usage: wgpu::BufferUsages::STORAGE | wgpu::BufferUsages::COPY_DST,
            });
            let camera_group = device.create_bind_group(&wgpu::BindGroupDescriptor {
                label: Some("Camera"),
                layout: &camera_layout,
                entries: &[
                    wgpu::BindGroupEntry {
                        binding: 0,
                        resource: camera.as_entire_binding(),
                    },
                    wgpu::BindGroupEntry {
                        binding: 1,
                        resource: joints.as_entire_binding(),
                    },
                ],
            });
            (joints, camera_group)
        };
        let (joints, camera_group) = camera_buffers();
        let (reference_joints, reference_camera) = camera_buffers();
        let mut material_entries = vec![
            wgpu::BindGroupLayoutEntry {
                binding: 18,
                visibility: wgpu::ShaderStages::VERTEX_FRAGMENT,
                ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering),
                count: None,
            },
            wgpu::BindGroupLayoutEntry {
                binding: 1,
                visibility: wgpu::ShaderStages::VERTEX_FRAGMENT,
                ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering),
                count: None,
            },
            wgpu::BindGroupLayoutEntry {
                binding: 2,
                visibility: wgpu::ShaderStages::VERTEX_FRAGMENT,
                ty: wgpu::BindingType::Buffer {
                    ty: wgpu::BufferBindingType::Uniform,
                    has_dynamic_offset: false,
                    min_binding_size: None,
                },
                count: None,
            },
        ];
        for binding in [0, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17] {
            material_entries.push(wgpu::BindGroupLayoutEntry {
                binding,
                visibility: if matches!(binding, 5 | 13) { wgpu::ShaderStages::VERTEX_FRAGMENT } else { wgpu::ShaderStages::FRAGMENT },
                ty: wgpu::BindingType::Texture {
                    sample_type: wgpu::TextureSampleType::Float { filterable: true },
                    view_dimension: wgpu::TextureViewDimension::D2,
                    multisampled: false,
                },
                count: None,
            });
        }
        let material_layout = device.create_bind_group_layout(&wgpu::BindGroupLayoutDescriptor {
            label: Some("Base color"),
            entries: &material_entries,
        });
        // The gem entry point consumes at most seven textures. Its own layout keeps the
        // ordinary sixteen-map renderer within the existing device limits.
        let mut gem_entries: Vec<_> = material_entries.iter()
            .filter(|entry| [0, 1, 2, 3, 5, 6, 8, 13, 18].contains(&entry.binding)).copied().collect();
        gem_entries.push(wgpu::BindGroupLayoutEntry {
            binding: 19, visibility: wgpu::ShaderStages::FRAGMENT,
            ty: wgpu::BindingType::Texture {
                sample_type: wgpu::TextureSampleType::Float { filterable: true },
                view_dimension: wgpu::TextureViewDimension::Cube, multisampled: false,
            }, count: None,
        });
        gem_entries.push(wgpu::BindGroupLayoutEntry {
            binding: 20, visibility: wgpu::ShaderStages::FRAGMENT,
            ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering), count: None,
        });
        gem_entries.push(wgpu::BindGroupLayoutEntry {
            binding: 21, visibility: wgpu::ShaderStages::FRAGMENT,
            ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering), count: None,
        });
        gem_entries.push(wgpu::BindGroupLayoutEntry {
            binding: 22, visibility: wgpu::ShaderStages::FRAGMENT,
            ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering), count: None,
        });
        let gem_material_layout = device.create_bind_group_layout(&wgpu::BindGroupLayoutDescriptor {
            label: Some("Source gem"), entries: &gem_entries,
        });
        let mut assets = super::gpu_assets::Assets::new(&device, material_layout.clone(), gem_material_layout.clone());
        let meshes = assets.meshes(&device, &queue, &scene);
        let shader = device.create_shader_module(wgpu::ShaderModuleDescriptor {
            label: Some("Static model"),
            source: wgpu::ShaderSource::Wgsl(concat!(include_str!("preview.wgsl"), "\n", include_str!("preview_gem.wgsl")).into()),
        });
        let layout = device.create_pipeline_layout(&wgpu::PipelineLayoutDescriptor {
            label: Some("Static model"),
            bind_group_layouts: &[&camera_layout, &material_layout],
            push_constant_ranges: &[],
        });
        let gem_layout = device.create_pipeline_layout(&wgpu::PipelineLayoutDescriptor {
            label: Some("Source gem"), bind_group_layouts: &[&camera_layout, &gem_material_layout], push_constant_ranges: &[],
        });
        let create_pipeline = |blend: bool, wire: bool, effect: u32, additive: bool, gem: bool| {
            let blending = if additive {
                Some(wgpu::BlendState {
                    color: wgpu::BlendComponent { src_factor: wgpu::BlendFactor::SrcAlpha, dst_factor: wgpu::BlendFactor::One, operation: wgpu::BlendOperation::Add },
                    alpha: wgpu::BlendComponent { src_factor: wgpu::BlendFactor::Zero, dst_factor: wgpu::BlendFactor::One, operation: wgpu::BlendOperation::Add },
                })
            } else if blend { Some(wgpu::BlendState::ALPHA_BLENDING) } else { None };
            let stencil_face = wgpu::StencilFaceState {
                compare: if effect == 1 { wgpu::CompareFunction::Equal } else { wgpu::CompareFunction::Always },
                fail_op: wgpu::StencilOperation::Keep,
                depth_fail_op: wgpu::StencilOperation::Keep,
                pass_op: if effect == 2 { wgpu::StencilOperation::Replace } else { wgpu::StencilOperation::Keep },
            };
            device.create_render_pipeline(&wgpu::RenderPipelineDescriptor {
            label: Some("Static model"), layout: Some(if gem { &gem_layout } else { &layout }),
            vertex: wgpu::VertexState { module: &shader, entry_point: Some(if wire { "vs_wire" } else { "vs_main" }), compilation_options: Default::default(),
                buffers: &[wgpu::VertexBufferLayout { array_stride: 88, step_mode: wgpu::VertexStepMode::Vertex,
                    attributes: &wgpu::vertex_attr_array![0 => Float32x3, 1 => Float32x3, 2 => Float32x2, 3 => Float32x4, 4 => Float32x4, 5 => Float32x2, 6 => Float32x4] }] },
            fragment: Some(wgpu::FragmentState { module: &shader, entry_point: Some(if wire { "fs_wire" } else if gem { "fs_gem" } else { "fs_main" }), compilation_options: Default::default(),
                targets: &[Some(wgpu::ColorTargetState { format: config.format, blend: blending, write_mask: if effect == 2 { wgpu::ColorWrites::empty() } else { wgpu::ColorWrites::ALL } })] }),
            primitive: wgpu::PrimitiveState { topology: if wire { wgpu::PrimitiveTopology::LineList } else { wgpu::PrimitiveTopology::TriangleList }, cull_mode: None, ..Default::default() },
            depth_stencil: Some(wgpu::DepthStencilState { format: wgpu::TextureFormat::Depth24PlusStencil8, depth_write_enabled: !blend && !wire && effect == 0,
                depth_compare: if effect == 2 { wgpu::CompareFunction::Always } else { wgpu::CompareFunction::LessEqual },
                stencil: wgpu::StencilState { front: stencil_face, back: stencil_face, read_mask: 255, write_mask: if effect == 2 { 255 } else { 0 } },
                bias: wgpu::DepthBiasState { constant: if wire { -2 } else { 0 }, ..Default::default() } }),
            multisample: Default::default(), multiview: None, cache: None
        })
        };
        let pipeline = create_pipeline(false, false, 0, false, false);
        let blend_pipeline = create_pipeline(true, false, 0, false, false);
        let additive_pipeline = create_pipeline(true, false, 0, true, false);
        let wire_pipeline = create_pipeline(false, true, 0, false, false);
        let fire_pipeline = create_pipeline(true, false, 1, false, false);
        let mask_pipeline = create_pipeline(false, false, 2, false, false);
        let gem_pipeline = create_pipeline(false, false, 0, false, true);
        let gem_blend_pipeline = create_pipeline(true, false, 0, false, true);
        let gem_wire_pipeline = create_pipeline(false, true, 0, false, true);
        let inspection = super::inspection::Inspection::take(&mut scene);
        let background = super::background::Background::new(&device, config.format);
        let mut result = Self {
            surface,
            window,
            device,
            queue,
            config,
            pipeline,
            blend_pipeline,
            additive_pipeline,
            fire_pipeline,
            mask_pipeline,
            wire_pipeline,
            gem_pipeline,
            gem_blend_pipeline,
            gem_wire_pipeline,
            inspection,
            display: 0,
            wireframe: false,
            highlight: Vec::new(),
            blend_seconds: 0.0,
            pose: Vec::new(),
            bone: None,
            skeleton: None,
            compare: 0,
            divider: 0.5,
            comparison: None,
            reference: None,
            reference_joints,
            reference_camera,
            onion: 0,
            hidden: vec![],
            selected: None,
            orthographic: false,
            range_start: 0.0,
            range_end: f32::MAX,
            frame_ms: 0.0,
            statistics: false,
            samples: 0,
            measured: std::time::Instant::now(),
            background,
            background_color: super::default_background(),
            grid: false,
            light: super::default_light(),
            in_game: false,
            depth,
            camera,
            camera_group,
            joints,
            looping: scene.rig.clip.as_ref().is_some_and(|c| c.r#loop),
            playing: false,
            position: 0.0,
            speed: 1.0,
            tick: std::time::Instant::now(),
            rig: scene.rig,
            meshes,
            assets,
            adapter: info.name,
            failed,
            minimized: false,
            viewport_visible: true,
            center: scene.center,
            radius: scene.radius,
            floor: scene.floor,
            yaw: 0.0,
            pitch: 0.0,
            distance: 0.0,
            pan: Vec3::ZERO,
        };
        result.reset();
        Ok(result)
    }
    // Both draws use the same topology, joint palette, camera and animation clock.
    pub fn compatible(&self, scene: &Scene) -> bool {
        self.rig.bones.len() == scene.rig.bones.len()
            && self.rig.bones.iter().zip(&scene.rig.bones).all(|(a, b)| (a.parent, a.joint, &a.name) == (b.parent, b.joint, &b.name))
            && self.meshes.len() == scene.primitives.len()
            && self.inspection.geometry.iter().zip(&scene.primitives).all(|(a, b)| a.indices == b.indices && a.vertices.len() == b.vertices.len())
    }
    pub fn reference(&mut self, scene: Scene) {
        self.reference = Some((self.assets.meshes(&self.device, &self.queue, &scene), scene.rig));
    }
    pub fn replace(&mut self, mut scene: Scene) {
        if self.reference.is_some() && !self.compatible(&scene) {
            self.reference = None;
            self.comparison = None;
        }
        let clip_changed =
            self.rig.clip.as_ref().map(|c| &c.id) != scene.rig.clip.as_ref().map(|c| &c.id);
        if self.compatible(&scene) {
            if clip_changed {
                scene.rig.blend_from(&self.rig, self.blend_seconds, self.position);
            } else {
                scene.rig.transition = self.rig.transition.take();
            }
        }
        let meshes = self.assets.meshes(&self.device, &self.queue, &scene);
        self.meshes = meshes;
        self.inspection = super::inspection::Inspection::take(&mut scene);
        self.rig = scene.rig;
        self.center = scene.center;
        self.radius = scene.radius;
        self.floor = scene.floor;
        if clip_changed {
            self.speed = 1.0;
            self.range_start = 0.0;
            self.range_end = f32::MAX;
            self.position = 0.0;
            self.playing = false;
            self.looping = self.rig.clip.as_ref().is_some_and(|c| c.r#loop);
        }
        self.position = self.position.min(self.duration());
        self.tick = std::time::Instant::now();
    }
    fn depth(device: &wgpu::Device, config: &wgpu::SurfaceConfiguration) -> wgpu::TextureView {
        device
            .create_texture(&wgpu::TextureDescriptor {
                label: Some("Preview depth"),
                size: wgpu::Extent3d {
                    width: config.width,
                    height: config.height,
                    depth_or_array_layers: 1,
                },
                mip_level_count: 1,
                sample_count: 1,
                dimension: wgpu::TextureDimension::D2,
                format: wgpu::TextureFormat::Depth24PlusStencil8,
                usage: wgpu::TextureUsages::RENDER_ATTACHMENT,
                view_formats: &[],
            })
            .create_view(&Default::default())
    }
    pub fn resize(&mut self, width: u32, height: u32) {
        self.minimized = !self.viewport_visible || width == 0 || height == 0;
        if self.minimized {
            return;
        }
        let limit = self.device.limits().max_texture_dimension_2d.min(8192);
        let (width, height) = (width.min(limit), height.min(limit));
        if self.config.width == width && self.config.height == height {
            return;
        }
        self.config.width = width;
        self.config.height = height;
        self.surface.configure(&self.device, &self.config);
        self.depth = Self::depth(&self.device, &self.config);
        self.window.request_redraw();
    }
    pub fn reset(&mut self) {
        self.yaw = 0.35;
        self.pitch = 0.15;
        self.distance = self.radius * 3.2;
        self.pan = Vec3::ZERO;
        self.window.request_redraw();
    }
    pub fn frame_selection(&mut self) {
        let Some(index) = self.selected else { return };
        let frame = self.position * self.rig.clip.as_ref().map(|c| c.rate).unwrap_or(1) as f32;
        if let Some((center, radius)) = self.inspection.part_bounds(index, &self.rig, frame, &self.pose) {
            self.fit(center, radius.max(self.radius * 0.01));
        }
    }
    pub fn frame(&mut self) {
        self.fit(self.center, self.radius);
    }
    fn fit(&mut self, center: Vec3, radius: f32) {
        self.pan = center - self.center;
        let aspect = self.config.width as f32 / self.config.height.max(1) as f32
            * if self.side_by_side() { 0.5 } else { 1.0 };
        self.distance = radius * 1.1 / (22.5_f32.to_radians().sin() * aspect.min(1.0));
        self.window.request_redraw();
    }
    pub fn viewport(&mut self, viewport: super::Viewport) {
        let visible = viewport.visible && viewport.width > 0 && viewport.height > 0;
        self.viewport_visible = visible;
        self.background_color = viewport.background;
        self.grid = viewport.grid;
        self.light = viewport.light;
        self.in_game = viewport.in_game;
        self.display = viewport.display;
        self.wireframe = viewport.wireframe;
        self.hidden = viewport.hidden;
        self.highlight = viewport.highlight;
        self.pose = viewport.pose.into_iter().take(512)
            .filter(|(_, v)| v.iter().all(|a| a.is_finite() && a.abs() <= 180.0)).collect();
        self.bone = viewport.bone;
        self.onion = viewport.onion.min(120);
        if viewport.skeleton && self.skeleton.is_none() {
            self.skeleton = Some(super::overlays::Skeleton::new(&self.device, self.config.format));
        } else if !viewport.skeleton {
            self.skeleton = None;
        }
        self.compare = viewport.compare.min(5);
        self.divider = viewport.divider.clamp(0.0, 1.0);
        if self.compare == 0 {
            self.comparison = None;
            self.reference = None;
        }
        self.selected = viewport.selected;
        self.statistics = viewport.statistics;
        let was_hidden = self.minimized;
        if !visible {
            self.window.set_visible(false);
        }
        if visible {
            use winit::raw_window_handle::HasWindowHandle;
            if let Ok(handle) = self.window.window_handle() {
                if let winit::raw_window_handle::RawWindowHandle::Win32(handle) = handle.as_raw() {
                    // Keep the viewport above the sibling webview without activating it.
                    unsafe {
                        if let Some(clip) = viewport.clip {
                            let region = CreateRectRgn(
                                clip.x as i32,
                                clip.y as i32,
                                (clip.x + clip.width) as i32,
                                (clip.y + clip.height) as i32,
                            );
                            if region != 0 && SetWindowRgn(handle.hwnd.get(), region, 0) == 0 {
                                DeleteObject(region);
                            }
                        } else {
                            SetWindowRgn(handle.hwnd.get(), 0, 0);
                        }
                        SetWindowPos(
                            handle.hwnd.get(),
                            0,
                            viewport.x,
                            viewport.y,
                            viewport.width as i32,
                            viewport.height as i32,
                            // NOACTIVATE | NOCOPYBITS: never copy stale pixels while moving.
                            0x0010 | 0x0100,
                        );
                    }
                }
            }
            self.resize(viewport.width, viewport.height);
            self.window.set_visible(true);
            self.window.request_redraw();
        } else {
            self.minimized = true;
        }
        if was_hidden != self.minimized {
            self.tick = std::time::Instant::now();
        }
    }
    pub fn duration(&self) -> f32 {
        self.rig
            .clip
            .as_ref()
            .map(|c| c.frames.saturating_sub(1) as f32 / c.rate as f32)
            .unwrap_or(0.0)
    }
    pub fn animate(&mut self) -> bool {
        let now = std::time::Instant::now();
        let elapsed = now.duration_since(self.tick).as_secs_f32();
        self.tick = now;
        let visible = !self.minimized && self.parent_visible();
        if self.playing && visible {
            self.position += elapsed * self.speed;
            let duration = self.range_end.min(self.duration());
            if self.position >= duration {
                if self.looping && duration > self.range_start {
                    self.position = self.range_start
                        + (self.position - self.range_start) % (duration - self.range_start);
                } else {
                    self.position = duration;
                    self.playing = false;
                }
            }
            self.window.request_redraw();
        }
        self.playing && visible
    }
    fn parent_visible(&self) -> bool {
        use winit::raw_window_handle::HasWindowHandle;
        let Ok(handle) = self.window.window_handle() else {
            return false;
        };
        let winit::raw_window_handle::RawWindowHandle::Win32(handle) = handle.as_raw() else {
            return false;
        };
        unsafe {
            let parent = GetAncestor(handle.hwnd.get(), 2);
            IsIconic(parent) == 0 && IsWindowVisible(parent) != 0
        }
    }
    pub fn playback(&mut self, action: &str, value: f32) {
        match action {
            "play" => {
                if self.position >= self.range_end.min(self.duration())
                    || self.position < self.range_start
                {
                    self.position = self.range_start;
                }
                self.playing = self.rig.clip.is_some();
            }
            "blend" => {
                self.blend_seconds = value.clamp(0.0, 1.0);
                if self.blend_seconds == 0.0 {
                    self.rig.transition = None;
                }
            }
            "pause" => self.playing = false,
            "restart" => {
                self.position = self.range_start;
                self.playing = self.rig.clip.is_some();
            }
            "seek" => self.position = value.clamp(0.0, self.duration()),
            "speed" => self.speed = value.clamp(0.1, 4.0),
            "loop" => self.looping = value != 0.0,
            "previousFrame" | "nextFrame" => {
                let rate = self.rig.clip.as_ref().map(|c| c.rate).unwrap_or(30) as f32;
                self.position = ((self.position * rate).round()
                    + if action == "nextFrame" { 1.0 } else { -1.0 })
                .clamp(0.0, self.duration() * rate)
                    / rate;
                self.playing = false;
            }
            "rangeStart" => {
                self.range_start = value.clamp(0.0, self.range_end.min(self.duration()))
            }
            "rangeEnd" => self.range_end = value.clamp(self.range_start, self.duration()),
            _ => {}
        }
        self.tick = std::time::Instant::now();
        self.window.request_redraw();
    }
    pub fn orbit(&mut self, dx: f32, dy: f32) {
        self.yaw -= dx * 0.008;
        self.pitch = (self.pitch + dy * 0.008).clamp(-1.45, 1.45);
        self.window.request_redraw();
    }
    pub fn pan(&mut self, dx: f32, dy: f32) {
        let right = Vec3::new(self.yaw.cos(), 0.0, -self.yaw.sin());
        let direction = Vec3::new(
            self.yaw.sin() * self.pitch.cos(),
            self.pitch.sin(),
            self.yaw.cos() * self.pitch.cos(),
        );
        let up = direction.cross(right);
        self.pan += (-right * dx + up * dy) * self.distance * 0.001;
        self.pan = self.pan.clamp(
            Vec3::splat(-self.radius * 10.0),
            Vec3::splat(self.radius * 10.0),
        );
        self.window.request_redraw();
    }
    pub fn zoom(&mut self, delta: f32) {
        self.distance =
            (self.distance * (-delta * 0.12).exp()).clamp(self.radius * 0.2, self.radius * 30.0);
        self.window.request_redraw();
    }
    pub fn render(&mut self) -> Result<(), String> {
        let started = std::time::Instant::now();
        if self.failed.load(Ordering::Acquire) {
            return Err("KM-MODEL-GPU-UNAVAILABLE".into());
        }
        if self.minimized || !self.parent_visible() {
            return Ok(());
        }
        let frame_position =
            self.position * self.rig.clip.as_ref().map(|c| c.rate).unwrap_or(1) as f32;
        let selected_material = self
            .selected
            .and_then(|i| self.rig.meshes.get(i))
            .map(|mesh| &mesh.material);
        let selected_meshes: Vec<bool> = self
            .rig
            .meshes
            .iter()
            .map(|mesh| if self.highlight.is_empty() { selected_material == Some(&mesh.material) }
                else { self.highlight.contains(&mesh.material) })
            .collect();
        let (joints, global) = self.rig.posed(frame_position, &self.pose);
        self.queue.write_buffer(&self.joints, 0, bytemuck::cast_slice(&joints));
        let mut reference_joints = Vec::new();
        let reference = self.reference.as_mut().map(|(meshes, rig)| {
            let frame = self.position * rig.clip.as_ref().map_or(1, |c| c.rate) as f32;
            reference_joints = rig.matrices(frame);
            self.queue.write_buffer(&self.reference_joints, 0, bytemuck::cast_slice(&reference_joints));
            (meshes, &*rig, frame)
        });
        for (meshes, rig, sample) in std::iter::once((&mut self.meshes, &self.rig, frame_position)).chain(reference) {
            for (i, mesh) in meshes.iter_mut().enumerate() {
                if (self.wireframe || selected_meshes[i]) && mesh.edges.is_none() && !self.hidden.contains(&i) {
                    mesh.edges = Some(self.assets.edges(&self.device, &self.inspection.geometry[i].indices));
                }
                self.queue.write_buffer(&mesh.colors, 0,
                    bytemuck::cast_slice(&rig.material(i, sample, &mesh.values)));
            }
        }
        if self.compare != 0 && self.reference.is_some()
            && self.comparison.as_ref().is_none_or(|c| c.size != (self.config.width, self.config.height)) {
            self.comparison = Some(super::overlays::Comparison::new(&self.device, &self.config));
        }
        let frame = match self.surface.get_current_texture() {
            Ok(frame) => frame,
            Err(wgpu::SurfaceError::Lost | wgpu::SurfaceError::Outdated) => {
                self.surface.configure(&self.device, &self.config);
                self.window.request_redraw();
                return Ok(());
            }
            Err(wgpu::SurfaceError::Timeout) => {
                return Ok(());
            }
            Err(_) => return Err("KM-MODEL-GPU-UNAVAILABLE".into()),
        };
        let (view_projection, eye) = self.view_projection();
        let mut camera_values = view_projection.to_cols_array().to_vec();
        camera_values.extend_from_slice(&eye.extend(self.display as f32).to_array());
        let azimuth = self.light[0].to_radians();
        let elevation = self.light[1].to_radians();
        let light_direction = Vec3::new(
            azimuth.sin() * elevation.cos(),
            elevation.sin(),
            azimuth.cos() * elevation.cos(),
        );
        let light_position = self.center + light_direction * self.radius * self.light[2];
        camera_values.extend_from_slice(
            &light_position
                .extend(self.light[3] * self.radius * self.radius * 16.0)
                .to_array(),
        );
        camera_values.extend_from_slice(&[if self.in_game { 1.0 } else { 0.0 }, self.config.width as f32, self.config.height as f32, 0.0]);
        self.queue
            .write_buffer(&self.camera, 0, bytemuck::cast_slice(&camera_values));
        self.background.update(
            &self.queue,
            view_projection,
            Vec3::new(self.center.x, self.floor + self.radius, self.center.z),
            self.radius,
            self.background_color,
            self.grid,
        );
        let color = frame.texture.create_view(&Default::default());
        let mut encoder = self.device.create_command_encoder(&Default::default());
        let comparison = self.comparison.as_ref().zip(self.reference.as_ref());
        let before = comparison.map(|(targets, (meshes, rig))| {
            let frame = self.position * rig.clip.as_ref().map_or(1, |c| c.rate) as f32;
            (meshes, &targets.views[0], rig, &self.reference_camera, frame, &reference_joints)
        });
        let after = comparison.map_or(&color, |(targets, _)| &targets.views[1]);
        let current = (&self.meshes, after, &self.rig, &self.camera_group, frame_position, &joints);
        for (meshes, target, rig, camera_group, sample, matrices) in before.into_iter().chain(std::iter::once(current)) {
            let mut pass = encoder.begin_render_pass(&wgpu::RenderPassDescriptor {
                label: Some("Static model preview"),
                color_attachments: &[Some(wgpu::RenderPassColorAttachment {
                    view: target,
                    resolve_target: None,
                    depth_slice: None,
                    ops: wgpu::Operations {
                        load: wgpu::LoadOp::Clear(wgpu::Color {
                            r: 0.035,
                            g: 0.045,
                            b: 0.06,
                            a: 1.0,
                        }),
                        store: wgpu::StoreOp::Store,
                    },
                })],
                depth_stencil_attachment: Some(wgpu::RenderPassDepthStencilAttachment {
                    view: &self.depth,
                    depth_ops: Some(wgpu::Operations {
                        load: wgpu::LoadOp::Clear(1.0),
                        store: wgpu::StoreOp::Discard,
                    }),
                    stencil_ops: Some(wgpu::Operations { load: wgpu::LoadOp::Clear(0), store: wgpu::StoreOp::Discard }),
                }),
                timestamp_writes: None,
                occlusion_query_set: None,
            });
            self.background.draw(&mut pass);
            pass.set_bind_group(0, camera_group, &[]);
            let mut batches = [Vec::new(), Vec::new(), Vec::new()];
            for (i, mesh) in meshes.iter().enumerate() {
                if rig.meshes[i].surface.as_ref().is_some_and(|s| s.effect > 0)
                    || self.hidden.contains(&i) || !rig.visible(i, sample) {
                    continue;
                }
                let mode = if mesh.additive { 2 } else if mesh.blend { 1 } else { 0 };
                batches[mode].push(i);
            }
            if batches[1].len() > 1 {
                let mut ordered: Vec<_> = batches[1].iter().map(|&i| {
                    (i, self.inspection.depth(i, matrices, view_projection))
                }).collect();
                ordered.sort_by(|a, b| b.1.total_cmp(&a.1));
                batches[1] = ordered.into_iter().map(|(i, _)| i).collect();
            }
            for (blend_mode, batch) in batches.into_iter().enumerate() {
                for i in batch {
                    let mesh = &meshes[i];
                    pass.set_pipeline(if mesh.gem {
                        if mesh.blend { &self.gem_blend_pipeline } else { &self.gem_pipeline }
                    } else { match blend_mode { 2 => &self.additive_pipeline, 1 => &self.blend_pipeline, _ => &self.pipeline } });
                    pass.set_bind_group(1, &mesh.material, &[]);
                    pass.set_vertex_buffer(0, mesh.vertices.slice(..));
                    pass.set_index_buffer(mesh.indices.slice(..), wgpu::IndexFormat::Uint32);
                    pass.draw_indexed(0..mesh.count, 0, 0..1);
                }
            }
            // Each mask group is immediately followed by its linked cores, so
            // overlapping effects cannot replace another group's coverage.
            let links: std::collections::BTreeSet<_> = rig.meshes.iter()
                .filter_map(|m| m.surface.as_ref().filter(|s| s.effect == 1).map(|s| s.effect_link)).collect();
            for link in links {
                let masked = rig.meshes.iter().enumerate().any(|(i, m)| {
                    !self.hidden.contains(&i) && rig.visible(i, sample)
                        && m.surface.as_ref().is_some_and(|s| s.effect == 2 && s.effect_link == link)
                });
                for effect in [2, 1] {
                    pass.set_pipeline(if effect == 2 { &self.mask_pipeline } else if masked { &self.fire_pipeline } else { &self.blend_pipeline });
                    pass.set_stencil_reference(link + 1);
                    for (i, mesh) in meshes.iter().enumerate() {
                        if !rig.meshes[i].surface.as_ref().is_some_and(|s| s.effect == effect && s.effect_link == link)
                            || self.hidden.contains(&i) || !rig.visible(i, sample) { continue; }
                        pass.set_bind_group(1, &mesh.material, &[]);
                        pass.set_vertex_buffer(0, mesh.vertices.slice(..));
                        pass.set_index_buffer(mesh.indices.slice(..), wgpu::IndexFormat::Uint32);
                        pass.draw_indexed(0..mesh.count, 0, 0..1);
                    }
                }
            }

            for (i, mesh) in meshes.iter().enumerate() {
                if (self.wireframe || selected_meshes[i])
                    && !self.hidden.contains(&i)
                    && rig.visible(i, sample)
                {
                    pass.set_pipeline(if mesh.gem { &self.gem_wire_pipeline } else { &self.wire_pipeline });
                    pass.set_bind_group(1, &mesh.material, &[]);
                    pass.set_vertex_buffer(0, mesh.vertices.slice(..));
                    let Some(edges) = &mesh.edges else {
                        continue;
                    };
                    pass.set_index_buffer(edges.slice(..), wgpu::IndexFormat::Uint32);
                    // Encode selection in the instance index, keeping one edge draw per mesh.
                    let selected = u32::from(selected_meshes[i]);
                    pass.draw_indexed(0..mesh.count * 2, 0, selected..selected + 1);
                }
            }
        }
        if let Some((targets, _)) = comparison {
            targets.draw(&self.queue, &mut encoder, &color, self.compare, self.divider);
        }
        if let Some(skeleton) = &self.skeleton {
            let size = glam::Vec2::new(self.config.width as f32, self.config.height as f32);
            let side = self.side_by_side();
            if let Some(clip) = self.rig.clip.as_ref().filter(|_| self.onion > 0) {
                let step = self.onion as f32;
                for (sample, tint) in [
                    (frame_position - step, glam::Vec3::new(0.75, 0.18, 0.25)),
                    (frame_position + step, glam::Vec3::new(0.17, 0.65, 0.32)),
                ] {
                    if sample < 0.0 || sample >= clip.frames as f32 {
                        continue;
                    }
                    let ghost = self.rig.posed(sample, &self.pose).1;
                    let points = super::overlays::project(view_projection, &ghost, size, side);
                    skeleton.draw(&self.device, &mut encoder, &color, &self.rig.bones, &points, None, size, side, Some(tint));
                }
            }
            let points = super::overlays::project(view_projection, &global, size, side);
            skeleton.draw(&self.device, &mut encoder, &color, &self.rig.bones, &points, self.bone, size, side, None);
        }
        self.queue.submit(Some(encoder.finish()));
        frame.present();
        self.samples += 1;
        self.frame_ms = started.elapsed().as_secs_f32() * 1000.0;
        Ok(())
    }
    fn view_projection(&self) -> (Mat4, Vec3) {
        let target = self.center + self.pan;
        let direction = Vec3::new(
            self.yaw.sin() * self.pitch.cos(),
            self.pitch.sin(),
            self.yaw.cos() * self.pitch.cos(),
        );
        let eye = target + direction * self.distance;
        let up = if self.pitch.cos().abs() < 0.001 {
            Vec3::new(0.0, 0.0, -self.pitch.signum())
        } else {
            Vec3::Y
        };
        let view = Mat4::look_at_rh(eye, target, up);
        let aspect = self.config.width as f32 / self.config.height.max(1) as f32
            * if self.side_by_side() { 0.5 } else { 1.0 };
        let size = self.distance * 22.5_f32.to_radians().tan();
        let projection = if self.orthographic {
            Mat4::orthographic_rh(
                -size * aspect,
                size * aspect,
                -size,
                size,
                self.radius * 0.005,
                self.radius * 100.0,
            )
        } else {
            Mat4::perspective_rh(
                45_f32.to_radians(),
                aspect,
                self.radius * 0.005,
                self.radius * 100.0,
            )
        };
        (projection * view, eye)
    }
    pub fn stats(&mut self) -> serde_json::Value {
        let elapsed = self.measured.elapsed().as_secs_f32().max(0.001);
        let fps = self.samples as f32 / elapsed;
        self.samples = 0;
        self.measured = std::time::Instant::now();
        serde_json::json!({"fps": fps, "yaw": self.yaw, "pitch": self.pitch})
    }
    pub fn viewpoint(&mut self, action: &str) {
        use std::f32::consts::{FRAC_PI_2, PI};
        match action {
            "front" => {
                self.yaw = 0.0;
                self.pitch = 0.0;
            }
            "back" => {
                self.yaw = PI;
                self.pitch = 0.0;
            }
            "sideLeft" => {
                self.yaw = -FRAC_PI_2;
                self.pitch = 0.0;
            }
            "sideRight" => {
                self.yaw = FRAC_PI_2;
                self.pitch = 0.0;
            }
            "top" => {
                self.pitch = FRAC_PI_2;
                self.yaw = 0.0;
            }
            "bottom" => {
                self.pitch = -FRAC_PI_2;
                self.yaw = 0.0;
            }
            "orthographic" => self.orthographic = true,
            "perspective" => self.orthographic = false,
            _ => return,
        }
        self.window.request_redraw();
    }
    fn side_by_side(&self) -> bool {
        self.compare == 2 && self.reference.is_some()
    }
    pub fn pick_bone(&self, x: f32, y: f32) -> Option<usize> {
        self.skeleton.as_ref()?;
        let size = glam::Vec2::new(self.config.width as f32, self.config.height as f32);
        let side = self.side_by_side();
        let cursor = glam::Vec2::new(if side { x % (size.x * 0.5) } else { x }, y);
        let frame = self.position * self.rig.clip.as_ref().map(|c| c.rate).unwrap_or(1) as f32;
        let global = self.rig.posed(frame, &self.pose).1;
        super::overlays::project(self.view_projection().0, &global, size, side).into_iter()
            .map(|(i, p)| (i, p.distance(cursor))).filter(|(_, d)| *d <= 10.0)
            .min_by(|a, b| a.1.total_cmp(&b.1)).map(|(i, _)| i)
    }
    pub fn pick(&mut self, x: f32, y: f32) -> Option<usize> {
        let x = if self.side_by_side() { (x * 2.0) % self.config.width as f32 } else { x };
        let inverse = self.view_projection().0.inverse();
        let screen = glam::Vec2::new(
            x / self.config.width as f32 * 2.0 - 1.0,
            1.0 - y / self.config.height as f32 * 2.0,
        );
        let near = inverse.project_point3(screen.extend(0.0));
        let far = inverse.project_point3(screen.extend(1.0));
        let frame = self.position * self.rig.clip.as_ref().map(|c| c.rate).unwrap_or(1) as f32;
        self.selected = self.inspection.pick(
            &self.rig,
            frame,
            &self.pose,
            near,
            (far - near).normalize(),
            &self.hidden,
        );
        self.window.request_redraw();
        self.selected
    }
}
#[link(name = "user32")]
unsafe extern "system" {
    fn SetWindowRgn(window: isize, region: isize, redraw: i32) -> i32;
    fn GetAncestor(window: isize, flags: u32) -> isize;
    fn IsIconic(window: isize) -> i32;
    fn IsWindowVisible(window: isize) -> i32;
    fn SetWindowPos(
        window: isize,
        after: isize,
        x: i32,
        y: i32,
        width: i32,
        height: i32,
        flags: u32,
    ) -> i32;
}
#[link(name = "gdi32")]
unsafe extern "system" {
    fn CreateRectRgn(left: i32, top: i32, right: i32, bottom: i32) -> isize;
    fn DeleteObject(object: isize) -> i32;
}
