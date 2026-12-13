// SPDX-License-Identifier: GPL-3.0-only

#[tauri::command]
pub async fn list_system_fonts() -> Result<Vec<(String, String)>, String> {
    #[cfg(windows)]
    {
        tauri::async_runtime::spawn_blocking(installed_families)
            .await
            .map_err(|error| error.to_string())
    }
    #[cfg(not(windows))]
    Ok(Vec::new())
}

#[cfg(windows)]
fn installed_families() -> Vec<(String, String)> {
    use std::{collections::BTreeMap, ptr::null_mut};
    use windows_sys::Win32::Graphics::Gdi::{
        CreateCompatibleDC, DeleteDC, EnumFontFamiliesExW, DEFAULT_CHARSET, DEVICE_FONTTYPE,
        ENUMLOGFONTEXW, LOGFONTW, TEXTMETRICW, TRUETYPE_FONTTYPE,
    };

    type Families = BTreeMap<String, String>;

    fn name(value: &[u16]) -> String {
        let end = value.iter().position(|&c| c == 0).unwrap_or(value.len());
        String::from_utf16_lossy(&value[..end])
    }

    unsafe extern "system" fn collect(
        font: *const LOGFONTW,
        _: *const TEXTMETRICW,
        kind: u32,
        data: isize,
    ) -> i32 {
        // Memory DCs report CFF OpenType faces as device fonts. Legacy
        // raster and vector fonts cannot be loaded by the webview.
        if kind & (TRUETYPE_FONTTYPE | DEVICE_FONTTYPE) != 0 {
            // EnumFontFamiliesExW supplies an ENUMLOGFONTEXW whose first field is LOGFONTW.
            // The callback runs synchronously while the family map is borrowed by this call.
            let entry = unsafe { &*font.cast::<ENUMLOGFONTEXW>() };
            let family = name(&entry.elfLogFont.lfFaceName);
            if !family.is_empty() && !family.starts_with('@') {
                let names = unsafe { &mut *(data as *mut Families) };
                names
                    .entry(family)
                    .or_insert_with(|| name(&entry.elfFullName));
            }
        }
        1
    }

    let mut names = Families::new();
    let filter = LOGFONTW {
        lfCharSet: DEFAULT_CHARSET,
        ..Default::default()
    };
    // Enumerate names only. Font files never cross the desktop bridge.
    unsafe {
        let dc = CreateCompatibleDC(null_mut());
        if !dc.is_null() {
            EnumFontFamiliesExW(dc, &filter, Some(collect), &mut names as *mut _ as isize, 0);
            DeleteDC(dc);
        }
    }
    names.into_iter().collect()
}
