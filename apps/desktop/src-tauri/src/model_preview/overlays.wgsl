// SPDX-License-Identifier: GPL-3.0-only
@group(0) @binding(0) var before: texture_2d<f32>;
@group(0) @binding(1) var after: texture_2d<f32>;
@group(0) @binding(2) var<uniform> settings: vec4f;

@vertex fn screen(@builtin(vertex_index) i: u32) -> @builtin(position) vec4f {
    return vec4f(f32(i & 1u)*4.0 - 1.0, f32(i >> 1u)*4.0 - 1.0, 0.0, 1.0);
}

@fragment fn compare(@builtin(position) p: vec4f) -> @location(0) vec4f {
    let width = f32(textureDimensions(before).x);
    let mode = u32(settings.x);
    let split = select(settings.y, 0.5, mode == 2u);
    let x = select(p.x, fract(2.0*p.x/width)*width, mode == 2u);
    let at = vec2i(vec2f(x, p.y));
    let a = textureLoad(before, at, 0);
    let b = textureLoad(after, at, 0);
    if mode == 3u { return vec4f(abs(a.rgb - b.rgb) * 4.0, 1.0); }
    if mode == 4u { return a; }
    if mode == 5u { return b; }
    if abs(p.x - width*split) < 1.0 { return vec4f(1.0, 0.65, 0.12, 1.0); }
    return select(b, a, p.x < width*split);
}

struct Vertex {
    @builtin(position) position: vec4f,
    @location(0) color: vec3f,
}
@vertex fn joint(@location(0) xy: vec2f, @location(1) color: vec3f) -> Vertex {
    return Vertex(vec4f(xy, 0.0, 1.0), color);
}
@fragment fn paint(input: Vertex) -> @location(0) vec4f {
    return vec4f(input.color, 1.0);
}
