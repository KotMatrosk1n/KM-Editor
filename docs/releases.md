# Releases

KM Editor publishes Windows desktop builds through GitHub Releases.

## Release Workflow

The `Desktop Release` workflow requires its source SHA to be a two parent merge whose tree exactly matches its second parent, verifies successful `Build / Desktop` and `Build / Backend` checks on that pull request head, compiles the Tauri desktop app on Windows, packages it with the custom KM Editor setup, and uploads the release assets to a draft GitHub Release.

KM Editor 2.4.0 is the first release using the custom setup described below. KM Editor 2.3.6 is the final release using the legacy NSIS and MSI asset set.

The custom setup release assets are:

- `KM.Editor.Setup_<version>_x64.exe`, the custom install, update, and uninstall package
- The Tauri updater signature for that setup executable
- `latest.json`, which points every supported Windows updater identity at the same signed setup executable
- `artwork.json` and `artwork-<sha256>.pack`, the signed artwork manifest and its separately downloadable pack
- `SHA256SUMS.txt` for the uploaded assets

A release can also include a verified binary patch from the immediately previous stable release, identified in `latest.json`. The full signed setup is available for fresh installs and updates from any older version.

## Desktop Update Checks

The installed desktop app checks for a newer stable release after launch without interrupting startup. When an update is available, Settings shows a gold notice in both the Welcome Hub and game sidebar and changes its update action to install the native update or open the matching GitHub Release. Users can defer the prompt and return to the same action later.

Native updates use Tauri's updater plugin, the public key in `apps/desktop/src-tauri/tauri.conf.json`, and the `latest.json` asset attached to the latest published GitHub Release. Settings also keeps a manual check for users who want to retry or confirm that the installed version is current.

KM Editor 2.7.3 establishes the installer cache used by later updates. When the release offers a verified patch for a matching cached setup, the updater can rebuild the new signed setup from the cached file and download only the patch. The full setup remains available when the cache or patch is unavailable or verification fails.

Artwork is checked separately on startup and through **Settings > Updates > Check for Artwork Updates**. KM Editor verifies the signed manifest, reuses verified artwork, and downloads missing or changed files from the pack.

The Updates tab shows the installed artwork version, the size of an available download, and transfer progress. Windows setup shows artwork download progress during finalization.

Artwork versions are set in `apps/desktop/artwork-version.json` and included in the signed manifest. When artwork changes, bump this version and record the new catalog SHA256 reported by the artwork pack build. Desktop releases with the same artwork keep the same artwork version.

If native update checks are unavailable, Settings falls back to opening the newer GitHub Release page.

Users on versions before the native updater was added must manually install the first updater enabled release. After that install, later releases can update natively.

## Updater Signing

Tauri updater artifacts must be signed. The release workflow expects these GitHub Actions secrets:

- `TAURI_SIGNING_PRIVATE_KEY`
- `TAURI_SIGNING_PRIVATE_KEY_PASSWORD`, if the private key was created with a password

The private signing key must never be committed. If the private key or password is lost, installed updater enabled builds cannot receive future native updates signed by a different key.

The workflow also requires repository variable `WIX_V7_EULA_ACCEPTED=true`, recorded only after the WiX v7 OSMF EULA has been reviewed and accepted. KM Editor's outer setup is not currently required to carry an Authenticode signature; Tauri/Minisign updater signing remains mandatory, and the included WebView2 bootstrapper must retain its valid Microsoft Authenticode signature.

## Publish A Release

Normal releases start by pushing the version tag once after the release pull request is merged into `master`:

1. Finalize the version, bundled Welcome notes, and curated changelog in the release pull request.
2. Wait for its product builds and static analysis, then merge the reviewed source.
3. Verify that the merge tree matches the checked pull request head and that its version is correct.
4. Create the exact numeric `vX.Y.Z` tag at that merge and push the tag once.
5. Let that tag start one `Desktop Release` run. Do not also dispatch a manual run.
6. Review the draft release's setup executable, updater signature, artwork manifest and pack, any declared setup patches, and the checksums in `SHA256SUMS.txt`. Verify the draft installer and the affected editing workflows in an isolated Windows environment.
7. Publish the verified draft as the stable release.
8. Replace the published generated notes with `docs/release-notes/<version>.md`, then verify the live body, comparison link, downloads, and updater metadata.

The tag must match the desktop app version. For example, `v0.1.0` requires the app version to be `0.1.0`. Manual dispatch remains available for an explicitly chosen exceptional workflow; it is not the normal release path.

## Bundled Welcome Notes

Finalize the welcome hub content before merging the release candidate and starting packaging. In `apps/desktop/src/features/welcome/content.json`, check the exact release version, summary, game family audiences, shared changes, developer message, and comparison link against the final changelog. Follow the [welcome content guide](../apps/desktop/src/features/welcome/README.md) and run the normal desktop compilation.

Check the notes under all six game selections and the all games filter. Shared changes must remain visible under each game filter. Confirm the installed version selects the intended entry and that the developer card contains the approved message.

Welcome content is embedded in the desktop build. Editing GitHub release notes after publication does not update an installed application's welcome hub. A correction to bundled content requires another application build. GitHub release notes remain separately editable and should contain the curated changelog and version comparison link.

## Tag Release

Pushing an exact numeric `vX.Y.Z` tag starts the release workflow. Other `v*` tags may trigger the job but are rejected by the version gate before packaging:

```powershell
git tag v0.1.0
git push origin v0.1.0
```

Create the tag at the final build checked pull request merge on `master`. The workflow rejects source commits without exactly two parents, trees that differ from the second parent, and second parents without the required successful product checks; selecting and verifying `master` remains a maintainer responsibility.

## Version Checklist

Set the release version from the repository root before creating the release pull request. Replace `X.Y.Z` with the intended numeric version:

```powershell
pnpm version:set X.Y.Z
pnpm check:version X.Y.Z
```

`pnpm version:set` updates exactly six synchronized fields:

- the version in `package.json`
- the version in `apps/desktop/package.json`
- the version in `apps/desktop/src-tauri/tauri.conf.json`
- the main window title in `apps/desktop/src-tauri/tauri.conf.json`
- the package version in `apps/desktop/src-tauri/Cargo.toml`
- the unique `km-editor-desktop` package version in `apps/desktop/src-tauri/Cargo.lock`

`pnpm check:version X.Y.Z` fails unless all six fields match the requested version. The normal repository check and pull request desktop build also run the synchronization check. The release workflow repeats it against the exact `vX.Y.Z` tag before packaging.

The version command does not update dependency versions, toolchain versions, supported game versions, protocol or manifest format versions, release tags, historical release statements, or release records. In particular, references identifying 2.3.6 as the final legacy installer release remain historical facts.

The README release badge reads the latest published GitHub Release dynamically and has no literal app version to change. Review the release facing README summary during release preparation, then verify that the badge and latest release link resolve to the newly published release.

Desktop packaging derives the project bridge binary metadata from the synchronized app version. The setup driver derives setup binary metadata from its mandatory version and rejects manual packaging when that version differs from the synchronized source metadata or the staged application and project bridge metadata.

Use the same version number in the GitHub release tag, prefixed with `v`.
