// SPDX-License-Identifier: GPL-3.0-only
use base64::{engine::general_purpose::STANDARD, Engine};
use std::io::{Cursor, Write};

const ERROR: &str = "KM-MODEL-TEXTURE-EDIT-INVALID";

#[tauri::command]
pub async fn model_texture_png(
    data: String,
    width: u32,
    height: u32,
    import: bool,
) -> Result<String, String> {
    tauri::async_runtime::spawn_blocking(move || convert(&data, width, height, import))
        .await
        .map_err(|_| ERROR.to_owned())?
        .map_err(|_| ERROR.to_owned())
}

// Avoid a canvas round trip. Premultiplication would lose RGB channels under transparent pixels.
fn convert(data: &str, width: u32, height: u32, import: bool) -> Result<String, ()> {
    if !(1..=4096).contains(&width)
        || !(1..=4096).contains(&height)
        || data.len() > (if import { 32 } else { 90 }) * 1024 * 1024
        || (import && width * height > 4 * 1024 * 1024)
    {
        return Err(());
    }
    let bytes = STANDARD.decode(data).map_err(|_| ())?;
    let size = (width * height * 4) as usize;
    let mut output = Vec::new();
    if import {
        let mut decoder = png::Decoder::new(Cursor::new(bytes));
        decoder.set_transformations(png::Transformations::normalize_to_color8());
        decoder.set_ignore_text_chunk(true);
        decoder.set_ignore_iccp_chunk(true);
        let mut reader = decoder.read_info().map_err(|_| ())?;
        if reader.info().size() != (width, height) || reader.info().animation_control.is_some() {
            return Err(());
        }
        let mut pixels = vec![0; size];
        let frame = reader.next_frame(&mut pixels).map_err(|_| ())?;
        reader.finish().map_err(|_| ())?;
        match frame.color_type {
            png::ColorType::Rgba => (),
            png::ColorType::Indexed => return Err(()),
            kind => {
                for i in (0..size / 4).rev() {
                    let rgba = match kind {
                        png::ColorType::Rgb => {
                            [pixels[i * 3], pixels[i * 3 + 1], pixels[i * 3 + 2], 255]
                        }
                        png::ColorType::GrayscaleAlpha => [
                            pixels[i * 2],
                            pixels[i * 2],
                            pixels[i * 2],
                            pixels[i * 2 + 1],
                        ],
                        _ => [pixels[i], pixels[i], pixels[i], 255],
                    };
                    pixels[i * 4..i * 4 + 4].copy_from_slice(&rgba);
                }
            }
        }
        output.extend(width.to_le_bytes());
        output.extend(height.to_le_bytes());
        let mut writer = flate2::write::ZlibEncoder::new(&mut output, flate2::Compression::fast());
        writer.write_all(&pixels).map_err(|_| ())?;
        writer.finish().map_err(|_| ())?;
    } else {
        if bytes.len() != size {
            return Err(());
        }
        let mut encoder = png::Encoder::new(&mut output, width, height);
        encoder.set_color(png::ColorType::Rgba);
        encoder.set_depth(png::BitDepth::Eight);
        let mut writer = encoder.write_header().map_err(|_| ())?;
        writer.write_image_data(&bytes).map_err(|_| ())?;
        writer.finish().map_err(|_| ())?;
    }
    Ok(STANDARD.encode(output))
}
