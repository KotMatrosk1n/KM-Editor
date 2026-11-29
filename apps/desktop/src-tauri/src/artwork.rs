// SPDX-License-Identifier: GPL-3.0-only

use crate::delivery::{self, Result, RELEASES};
use fs2::FileExt;
use minisign_verify::PublicKey;
use reqwest::blocking::{Client, Response};
use serde::{Deserialize, Serialize};
use std::{
    fs::{self, OpenOptions},
    io::{self, BufReader, Read, Write},
    path::{Path, PathBuf},
    time::{Duration, Instant},
};

const CLIENT_VERSION: &str = env!("CARGO_PKG_VERSION");
const MAX_CATALOG_SIZE: u64 = 2 * 1024 * 1024;
const MAX_PACK_SIZE: u64 = 512 * 1024 * 1024;
const MAX_IMAGE_SIZE: u64 = 4 * 1024 * 1024;
const ARTWORK_V1_0_0_PACK: &str =
    "artwork-e62c3ed2d06a6631962dae094b43998eea3e35c58636fbb4698b716f8d9a809e.pack";

#[derive(Deserialize, Serialize)]
struct SignedManifest {
    manifest: String,
    signature: String,
}

#[derive(Deserialize)]
struct Manifest {
    revision: u64,
    version: Option<String>,
    pack: String,
    tag: String,
    #[serde(rename = "sourceCommit")]
    source_commit: String,
    files: Vec<Entry>,
}

#[derive(Deserialize)]
struct Entry {
    path: String,
    offset: u64,
    size: u64,
    sha256: String,
}

#[derive(Default, Serialize)]
#[serde(rename_all = "camelCase")]
struct SyncResult {
    downloaded: usize,
    pending_bytes: u64,
    available_version: Option<String>,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ArtworkSettingsResult {
    #[serde(flatten)]
    sync: SyncResult,
    installed_version: Option<String>,
    failed: bool,
}

#[derive(Clone, Copy, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ArtworkProgress {
    downloaded_bytes: u64,
    total_bytes: u64,
}

fn cache_path() -> Result<PathBuf> {
    Ok(delivery::data_dir()?.join("Artwork"))
}

fn image_type(path: &str) -> Option<&'static str> {
    let (directory, name) = path.split_once('/')?;
    let (stem, extension) = name.rsplit_once('.')?;
    if stem.is_empty()
        || stem.len() > 120
        || !stem
            .bytes()
            .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == b'-' || c == b'_')
    {
        return None;
    }
    match (directory, extension) {
        ("gen5", "png") => Some("image/png"),
        ("ani", "gif") => Some("image/gif"),
        _ => None,
    }
}

pub fn response(request: tauri::http::Request<Vec<u8>>) -> tauri::http::Response<Vec<u8>> {
    let path = request.uri().path().trim_start_matches('/');
    if let Some(content_type) = image_type(path) {
        if let Ok(bytes) = cache_path().and_then(|root| Ok(fs::read(root.join(path))?)) {
            return tauri::http::Response::builder()
                .header("Content-Type", content_type)
                .header("Cache-Control", "no-store")
                .body(bytes)
                .expect("valid artwork response");
        }
    }
    tauri::http::Response::builder()
        .status(404)
        .body(Vec::new())
        .expect("valid artwork response")
}

fn validate_manifest(signed: &SignedManifest, key: &PublicKey) -> Result<Manifest> {
    delivery::verify_signature(signed.manifest.as_bytes(), &signed.signature, key)?;
    let manifest: Manifest = serde_json::from_str(&signed.manifest)?;
    let safe_tag = manifest.tag == "artwork"
        || manifest.tag.strip_prefix('v').is_some_and(|version| {
            let parts: Vec<_> = version.split('.').collect();
            parts.len() == 3 && parts.iter().all(|part| part.parse::<u16>().is_ok())
        });
    let pack_digest = manifest
        .pack
        .strip_prefix("artwork-")
        .and_then(|name| name.strip_suffix(".pack"));
    if !safe_tag
        || !pack_digest.is_some_and(delivery::is_digest)
        || manifest
            .version
            .as_deref()
            .is_some_and(|version| parse_artwork_version(version).is_none())
        || manifest.source_commit.len() != 40
        || !manifest
            .source_commit
            .bytes()
            .all(|c| c.is_ascii_hexdigit())
        || manifest.files.is_empty()
        || manifest.files.len() > 20000
    {
        return Err("Invalid artwork manifest".into());
    }

    let mut offset = 0;
    let mut paths = std::collections::HashSet::new();
    for entry in &manifest.files {
        if image_type(&entry.path).is_none()
            || !paths.insert(&entry.path)
            || entry.offset != offset
            || entry.size == 0
            || entry.size > MAX_IMAGE_SIZE
            || !delivery::is_digest(&entry.sha256)
        {
            return Err("Invalid artwork file metadata".into());
        }
        offset += entry.size;
    }
    if offset > MAX_PACK_SIZE {
        return Err("Artwork pack is too large".into());
    }
    Ok(manifest)
}

fn parse_artwork_version(version: &str) -> Option<[u32; 3]> {
    let mut parts = version.split('.');
    let mut numbers = [0; 3];
    for number in &mut numbers {
        let part = parts.next()?;
        if !part.bytes().all(|byte| byte.is_ascii_digit())
            || (part.len() > 1 && part.starts_with('0'))
        {
            return None;
        }
        *number = part.parse().ok()?;
    }
    parts.next().is_none().then_some(numbers)
}

fn declared_artwork_version(manifest: &Manifest) -> Option<&str> {
    // The original 2.7.3 pack predates the version field.
    manifest
        .version
        .as_deref()
        .or((manifest.pack == ARTWORK_V1_0_0_PACK).then_some("1.0.0"))
}

fn manifest_order(manifest: &Manifest) -> (Option<[u32; 3]>, u64) {
    (
        declared_artwork_version(manifest).and_then(parse_artwork_version),
        manifest.revision,
    )
}

fn artwork_version(manifest: &Manifest) -> String {
    if let Some(version) = declared_artwork_version(manifest) {
        return format!("v{version}");
    }
    manifest
        .pack
        .trim_start_matches("artwork-")
        .chars()
        .take(8)
        .collect()
}

fn read_catalog(reader: impl Read, key: &PublicKey) -> Result<(SignedManifest, Manifest)> {
    let mut bytes = Vec::new();
    reader.take(MAX_CATALOG_SIZE + 1).read_to_end(&mut bytes)?;
    if bytes.len() as u64 > MAX_CATALOG_SIZE {
        return Err("Artwork manifest is too large".into());
    }
    let signed = serde_json::from_slice(&bytes)?;
    let manifest = validate_manifest(&signed, key)?;
    Ok((signed, manifest))
}

fn latest_manifest(
    client: &Client,
    manifest_path: &Path,
    key: &PublicKey,
    cached: Option<Manifest>,
) -> Result<Manifest> {
    let mut newest = None;
    for channel in ["latest/download", "download/artwork"] {
        let url = format!("{RELEASES}/{channel}/artwork.json");
        let result = client
            .get(url)
            .timeout(Duration::from_secs(15))
            .send()
            .and_then(Response::error_for_status)
            .map_err(delivery::Error::from)
            .and_then(|response| read_catalog(response, key));
        if let Ok(candidate) = result {
            if newest
                .as_ref()
                .is_none_or(|current: &(SignedManifest, Manifest)| {
                    manifest_order(&candidate.1) > manifest_order(&current.1)
                })
            {
                newest = Some(candidate);
            }
        }
    }
    let (signed, manifest) = newest.ok_or("Could not download a verified artwork manifest")?;
    if let Some(cached_manifest) = cached {
        if manifest_order(&cached_manifest) >= manifest_order(&manifest) {
            return Ok(cached_manifest);
        }
    }
    delivery::write_atomically(manifest_path, &serde_json::to_vec(&signed)?)?;
    Ok(manifest)
}

fn read_installed_version(root: &Path) -> Option<String> {
    fs::read_to_string(root.join("installed-version")).ok()
}

fn verified(root: &Path, entry: &Entry) -> bool {
    let path = root.join(&entry.path);
    if fs::metadata(&path).map(|metadata| metadata.len()).ok() != Some(entry.size) {
        return false;
    }
    fs::read(path).is_ok_and(|bytes| delivery::sha256(&bytes) == entry.sha256)
}

fn save(root: &Path, entry: &Entry, reader: &mut impl Read) -> Result<()> {
    let mut bytes = vec![0; entry.size as usize];
    reader.read_exact(&mut bytes)?;
    if delivery::sha256(&bytes) != entry.sha256 {
        return Err(format!("Artwork verification failed for {}", entry.path).into());
    }
    delivery::write_atomically(&root.join(&entry.path), &bytes)
}

fn fetch_range(
    client: &Client,
    url: &str,
    first: &Entry,
    last: &Entry,
    size: u64,
) -> Result<Option<Response>> {
    let start = first.offset;
    let end = last.offset + last.size - 1;
    let response = client
        .get(url)
        .header("Range", format!("bytes={start}-{end}"))
        .send()?;
    let expected = format!("bytes {start}-{end}/{size}");
    if response.status() != reqwest::StatusCode::PARTIAL_CONTENT
        || response
            .headers()
            .get("Content-Range")
            .and_then(|value| value.to_str().ok())
            != Some(&expected)
    {
        return Ok(None);
    }
    Ok(Some(response))
}

fn fetch_images(
    client: &Client,
    root: &Path,
    manifest: &Manifest,
    needs_image: &[bool],
    mut progress: ArtworkProgress,
    mut report: impl FnMut(ArtworkProgress),
) -> Result<usize> {
    let pack = format!("{RELEASES}/download/{}/{}", manifest.tag, manifest.pack);
    let last = manifest.files.last().ok_or("Empty artwork manifest")?;
    let size = last.offset + last.size;
    let mut downloaded = 0;
    let mut use_ranges = true;
    report(progress);
    let mut last_report = Instant::now();

    let mut start = 0;
    while let Some(next) = needs_image[start..].iter().position(|missing| *missing) {
        start += next;
        let end = needs_image[start..]
            .iter()
            .position(|missing| !missing)
            .map_or(needs_image.len(), |length| start + length);
        let group = &manifest.files[start..end];
        start = end;
        let reader = if group.len() == manifest.files.len() {
            let response = client.get(&pack).send()?;
            if response.status() == reqwest::StatusCode::NOT_FOUND {
                None
            } else {
                Some(response.error_for_status()?)
            }
        } else if use_ranges {
            let response = fetch_range(client, &pack, &group[0], &group[group.len() - 1], size)?;
            use_ranges = response.is_some();
            response
        } else {
            None
        };
        let mut reader = reader.map(BufReader::new);
        for entry in group {
            if let Some(reader) = &mut reader {
                save(root, entry, reader)?;
            } else {
                let url = format!(
                    "https://raw.githubusercontent.com/KotMatrosk1n/KM-Editor/{}/apps/desktop/public/sprites/{}",
                    manifest.source_commit, entry.path
                );
                let mut response = client.get(url).send()?.error_for_status()?;
                save(root, entry, &mut response)?;
            }
            downloaded += 1;
            progress.downloaded_bytes += entry.size;
            if progress.downloaded_bytes == progress.total_bytes
                || last_report.elapsed() >= Duration::from_millis(100)
            {
                report(progress);
                last_report = Instant::now();
            }
        }
    }
    Ok(downloaded)
}

fn synchronize(
    only_after_update: bool,
    check_only: bool,
    report: impl FnMut(ArtworkProgress),
) -> Result<SyncResult> {
    let root = cache_path()?;
    fs::create_dir_all(root.join("gen5"))?;
    fs::create_dir_all(root.join("ani"))?;
    let lock = OpenOptions::new()
        .create(true)
        .truncate(false)
        .read(true)
        .write(true)
        .open(root.join("sync.lock"))?;
    FileExt::lock_exclusive(&lock)?;
    let client_marker = root.join("client-version");
    let already_synced = only_after_update
        && fs::read_to_string(&client_marker).ok().as_deref() == Some(CLIENT_VERSION);
    let mut installed_version = read_installed_version(&root);
    if already_synced && installed_version.is_some() {
        return Ok(SyncResult::default());
    }
    let key = delivery::public_key()?;
    let manifest_path = root.join("manifest.json");
    let cached = fs::File::open(&manifest_path)
        .ok()
        .and_then(|file| read_catalog(file, &key).ok())
        .map(|(_, manifest)| manifest);
    let installed_marker = root.join("installed-version");
    // The cached catalog may have been saved by an update check or an interrupted download.
    if installed_version.is_none() {
        if let Some(manifest) = &cached {
            if manifest.files.iter().all(|entry| verified(&root, entry)) {
                let version = artwork_version(manifest);
                delivery::write_atomically(&installed_marker, version.as_bytes())?;
                installed_version = Some(version);
            }
        }
    }
    if already_synced && installed_version.is_some() {
        return Ok(SyncResult::default());
    }
    let _ = rustls::crypto::ring::default_provider().install_default();
    let client = Client::builder()
        .connect_timeout(Duration::from_secs(10))
        .timeout(Duration::from_secs(180))
        .user_agent("KM Editor artwork")
        .build()?;
    let manifest = latest_manifest(&client, &manifest_path, &key, cached)?;
    let version = artwork_version(&manifest);
    let mut pending_bytes = 0;
    let needs_image: Vec<_> = manifest
        .files
        .iter()
        .map(|entry| {
            let missing = !verified(&root, entry);
            if missing {
                pending_bytes += entry.size;
            }
            missing
        })
        .collect();
    if check_only && pending_bytes > 0 {
        return Ok(SyncResult {
            pending_bytes,
            available_version: Some(version),
            ..SyncResult::default()
        });
    }
    let downloaded = if pending_bytes == 0 {
        0
    } else {
        fetch_images(
            &client,
            &root,
            &manifest,
            &needs_image,
            ArtworkProgress {
                downloaded_bytes: 0,
                total_bytes: pending_bytes,
            },
            report,
        )?
    };
    if installed_version.as_deref() != Some(version.as_str()) {
        delivery::write_atomically(&installed_marker, version.as_bytes())?;
    }
    if !check_only {
        delivery::write_atomically(&client_marker, CLIENT_VERSION.as_bytes())?;
    }
    Ok(SyncResult {
        downloaded,
        ..SyncResult::default()
    })
}

#[tauri::command]
pub async fn sync_artwork(
    only_after_update: bool,
    check_only: bool,
    progress: tauri::ipc::Channel<ArtworkProgress>,
) -> std::result::Result<ArtworkSettingsResult, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let sync = synchronize(only_after_update, check_only, |update| {
            let _ = progress.send(update);
        });
        ArtworkSettingsResult {
            failed: sync.is_err(),
            sync: sync.unwrap_or_default(),
            installed_version: cache_path()
                .ok()
                .and_then(|root| read_installed_version(&root)),
        }
    })
    .await
    .map_err(|error| error.to_string())
}

pub fn sync_for_installation() -> bool {
    synchronize(true, false, |progress| {
        if let Ok(line) = serde_json::to_string(&progress) {
            let mut output = io::stdout().lock();
            let _ = writeln!(output, "{line}").and_then(|()| output.flush());
        }
    })
    .map(|_| true)
    .unwrap_or_else(|error| {
        eprintln!("Artwork download pending: {error}");
        false
    })
}
