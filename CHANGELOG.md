# Changelog

All notable changes to Custodian are tracked here.

## Unreleased

### Changed

- With Allocated turned on, recursive scans read each file's size on disk from its folder listing instead of opening every file, which made the option several times slower. Files are opened only when the listing can't show their size, mostly files compressed with `compact /exe` or CompactOS. Sizes stay the same: compressed and sparse files still show their real size on disk, and other files show their length. Two kinds of file now show different values. A file symbolic link counts as 0 bytes instead of the size of the file it points to. A Windows container layer file that Custodian couldn't read before shows its real size instead of its length.
- With Allocated turned on, MFT scans show the same size on disk as recursive scans. A file that isn't compressed or sparse shows its length, where MFT scans used to round it up to whole clusters. A compressed or sparse file shows the clusters it uses, up to its length.
- The CLI rejects arguments it doesn't know instead of ignoring them. A misspelled or unknown option, an option without its value, or an extra argument stops the command before it runs, with an error on stderr that names the argument (and the closest valid option, if one is close), and exit code 2. Scripts that pass a misspelled or unknown option now fail with exit code 2, where before the command ran without that option. A value an option doesn't accept, such as `--threads 0`, `--mode fast` or `--format xml`, or an empty value, also exits with code 2 (it was 1, or for an empty value the option was dropped), and `export` checks `--format` before it loads the scan. An argument that starts with a dash is always read as an option, so a path that starts with a dash needs `.\` in front. Valid command lines work as before. Options that take a value also accept `--option=value`, `custodian scan --help` shows the help, and `custodian --version` prints the version.

### Fixed

- With Allocated turned on, files whose names end in a dot or a space, or whose paths are longer than 260 characters, show their real size on disk. Before, Custodian showed their length.

## 1.5.8 - 2026-11-15

### Changed

- Opening a file that isn't a Custodian scan, or a scan file with missing or invalid values, now fails with a message that says what is wrong. Before, it failed with a generic error or, for some bad values, opened with wrong sizes. Custodian checks the file's format marker, that the required details are present, that timestamps are valid, and that every entry has the expected value types, no negative sizes or counts, and a full path. It doesn't check that folder totals match their contents.

## 1.5.7 - 2026-11-14

### Changed

- Recursive scans, which cover non-elevated scans, subfolders, network shares and cloud folders, list each folder once instead of twice and work through up to 8 folders at a time. The CLI's `--threads <n>` sets the number. Cloud folders still scan one folder at a time.
- The desktop app shows scan results as soon as a scan finishes. The Folder Map and the folder jump box are built as you use them, instead of for every folder before anything appears.
- The Folder Map lists every drive and folder scanned in the session, not only the scan on screen. Clicking a folder under another scan switches to that scan, opens the folder and selects its target. A scan leaves the map when it leaves the session cache (up to 8 scans are kept). Its rows now fit the panel and resize with it instead of scrolling sideways, each scan is a heading with a drive or folder icon, and expanding a folder with thousands of subfolders no longer stalls the window.
- MFT scans read the `$MFT` directly from the volume device and build the scan from its records, which also gives MFT scans last-write times. When the direct read cannot run, the scan falls back to the previous enumeration and says why in its diagnostics. The CLI's `--mft-read enum` forces the previous path.
- Help > About, What's New and the update check use the repository's new address, `github.com/C-Tech-Solutions/custodian`. The old address redirects there, so earlier versions keep updating.

### Fixed

- When an MFT scan falls back to enumeration, it reads each file's size from its NTFS file record again. A check in the record parser rejected every record, so the scan asked for each file's size separately, which added minutes on large drives.
- Fixed installing and launching with View > Always open as administrator turned on. The setting used to put a Windows "run as administrator" compatibility flag on `Custodian.App.exe`. That flag made the installer's setup step and its launch of Custodian fail with error 740, and the previous version stayed installed. Custodian now asks for elevation itself as it starts, after any installer or update step has been handled, and those steps never ask for elevation.
- On first launch, an existing Always open as administrator setting is moved off the compatibility flag automatically, so the setting stays on and later installs and updates work. If you still use an older version with the setting on, update from inside Custodian (Help > Check for Updates), or turn the setting off before you run a new `Setup.exe`. If you elevate by entering a different administrator account's credentials, Custodian runs as that account and can't move your setting, so the old flag stays. To clear it, open Properties for `%LOCALAPPDATA%\Custodian.DiskAnalyzer\current\Custodian.App.exe`, clear "Run this program as an administrator" on the Compatibility tab, then turn the setting back on in Custodian.
- Fixed white and gray panels that flashed in the Targets list, Folder map, Bars chart, results list and Recycle Bin list when you chose Relaunch as administrator, and briefly when Custodian closed. These lists now keep the current theme while the window waits.

### Security

- Update packages are now fully verified before the updater uses them. A downloaded package that fails Custodian's signature policy is discarded before it can replace the updater (`Update.exe`).
- Files in an update package are checked by their content as well as their name, so a renamed executable still has to be signed by an approved publisher. The package manifest is size-limited and read without DTD processing, and the program it names as the main executable must be signed by C-Tech Solutions.
- The updater accepts only plain package file names from the release feed, so a feed can't point it at a network share or another folder.
- Saved scans opened from a file are now checked before use. Custodian rejects scan files whose tables are views or have generated columns, including views that hide behind SQLite's built-in names, and files whose folder links form cycles or point at missing folders. Very deep folder trees no longer exhaust the stack when a scan is analyzed or saved.
- The terminal UI now refuses Recycle and Copy to PC on scans opened from a file, as the GUI already did.
- Opening a phone item from a scan now matches only phone storage, never a local drive, folder or file, so a crafted scan file can't open a local program through This PC.

## 1.5.6 - 2026-08-25

### Security

- Added an independent online certificate-chain revocation check after Windows trust verification so an update is rejected when revocation status cannot be established.
- Scoped successful chain results to one package verification and reused them only for files carrying the exact same signer certificate, avoiding redundant network checks without carrying trust decisions across updates.

### Release note

- This corrective release supersedes the unpublished 1.5.5 draft. No evidence of compromise was identified during the security review.

## 1.5.5 - 2026-08-25

### Security

- Required every executable update-package entry to match an explicit C-Tech, Microsoft, or JetBrains publisher and file-identity policy, with whole-chain revocation checking excluding the root certificate.
- Added bounded archive preflight checks for entry counts, executable counts, individual and aggregate uncompressed sizes, duplicate normalized paths, traversal paths, integer overflow, and inconsistent metadata.
- Disabled Copy, Move, Recycle, and Permanent Delete for imported `.custodian-scan` data at both command construction and execution boundaries while retaining review and export actions.
- Added a protected OIDC release workflow with phase-separated publishing, preserved third-party signatures, exact package-policy verification, an SPDX SBOM, SHA-256 checksums, artifact attestations, and immutable publication.
- Removed GitHub token command-line handling from the release uploader.

### Release note

- No evidence of compromise was identified during the security review.

## 1.5.4 - 2026-07-11

### Added

- Added Help > About Custodian with the installed version and a direct link to the GitHub repository.

### Fixed

- Replaced the window-wide disabled updater state with a themed interaction shield so target and folder-map controls keep their correct colors while update verification runs.
- Blocked mouse, keyboard, drag/drop, and close interactions during update handoff, while restoring focus, settings persistence, and normal input if verification or updater scheduling fails.

## 1.5.3 - 2026-07-11

### Security

- Kept whole-package Velopack checksum validation, required every packaged PE to pass Windows trust verification, and enforced the C-Tech Solutions LLC publisher specifically for Custodian-owned executables and libraries.

### Fixed

- Corrected WinVerifyTrust action-identifier marshaling and limited publisher verification to Custodian-owned binaries so installed updates work normally after the one-time 1.5.3 Setup recovery.
- Kept Custodian open and displayed an update error when package verification or updater startup fails instead of silently dismissing the restart prompt and leaving shutdown state active.

### Upgrade note

- Custodian 1.5.1 and 1.5.2 users must run the signed 1.5.3 Setup executable once because the broken verifier in those installed versions cannot install its own replacement. Automatic updates work normally again after 1.5.3 is installed.

## 1.5.2 - 2026-07-11

### Fixed

- Restored readable tooltip contrast across all desktop themes by ensuring tooltip text uses the tooltip foreground instead of the global text color.

## 1.5.1 - 2026-07-10

### Changed

- Improved saved-scan persistence with invariant timestamp parsing, prepared SQLite inserts, and durable temporary-file replacement so large saves are faster without weakening crash safety.
- Reduced avoidable path normalization and traversal allocations during MFT scans.
- Enabled warnings-as-errors across the solution and removed dead or ad-hoc diagnostic code.
- Expanded the manual validation checklist for Nextcloud and Dropbox discovery, recursive scans, save/open, and provider metadata exports in the GUI and TUI.

### Security

- Hardened updates by restricting source overrides to local folders, validating Velopack checksum metadata, and verifying the expected Authenticode signer on Custodian-owned binaries before installation.
- Fully qualified Windows shell launches, used a trusted elevation working directory, and added confirmation before launching executable or script paths from loaded scan files.
- Sanitized control characters in file logs and added a security reporting and release-integrity policy.

### Fixed

- Restored completed iPhone and other portable-device scans immediately after completion and preserved active/cached scan identity when Windows rotates WPD target identifiers.
- Rejected ambiguous portable-device cache fallback matches so scans cannot be restored to the wrong storage target.

## 1.5.0 - 2026-06-27

### Added

- Added a standalone full-screen terminal UI with scan/open/save/export workflows, terminal-native charts, session cache restore, Recycle Bin inspection, Android/MTP scan and copy actions, update checks, and elevation settings.
- Added a permanent delete action for local filesystem selections, with stronger confirmation copy and result wording separate from Recycle Bin deletes.
- Added provider-aware Nextcloud and Dropbox target discovery that scans local sync roots through the existing cloud-provider flow and preserves provider metadata in saved scans and exports.
- Added chart multi-select for pie, treemap, and bar charts, syncing selected chart slices into the detail grid so existing file actions can operate on matching rows.
- Added detail-grid `Delete` and `Shift+Delete` shortcuts for Recycle Bin and permanent delete actions.

### Changed

- Moved Windows platform services into a shared project so the desktop app and TUI use the same MTP, Recycle Bin, update, elevation, logging, and settings behavior.
- Updated portable, Velopack, and legacy installer packaging to include `tui\Custodian.Tui.exe`.
- Updated clean delete, permanent delete, and move-outside-root operations to remove affected rows from the active scan without forcing a full rescan.
- Updated scan projections after clean mutations so detail rows, folder trees, summaries, charts, largest lists, extension rows, breadcrumbs, footer totals, and target status refresh together.
- Updated the left Targets list to recompute affected usage bars and labels after file operations that can change drive free space.

### Fixed

- Prevented configured Nextcloud roots from being duplicated by stale profile-folder fallback targets.
- Kept Recycle Bin delete UI updates consistent with permanent delete after successful shell operations.

## 1.4.0 - 2026-06-24

### Added

- Added an MIT license.
- Added GitHub Actions CI for build, test, and vulnerable-package scanning.
- Added Azure Artifact Signing support for Velopack and portable release builds.
- Added read-only Android phone storage scanning through Windows Portable Devices / MTP in the desktop app.
- Added portable-device source metadata to saved scan files while preserving compatibility with existing `.custodian-scan` files.
- Added phone scan actions to open selected phone folders/files in Explorer and copy selected phone files or folders to the PC.
- Added Help > What's New? to open release notes for the running app version.
- Added a one-time first-launch prompt that highlights What's New? after each app version update.
- Added README screenshots and expanded release documentation.

### Changed

- Updated the app icon with the new disk-analysis scan mark.
- Updated scan navigation to support non-filesystem paths for portable-device scan trees.
- Updated release packaging documentation for 1.4.0.

### Security

- Neutralized spreadsheet formula triggers in both full CSV exports and selected-row CSV exports.
- Confirm before opening network or remote paths from saved scan data, and classify remote paths before probing file or directory existence.
- Built SQLite scan-store connection strings with `SqliteConnectionStringBuilder`.
- Redacted credential-bearing update-source override values from logs.
- Documented GitHub upload token exposure in the Velopack upload helper.

### Fixed

- Removed ad-hoc debug logging from Recycle Bin enumeration.

## 1.3.0 - 2026-06-16

### Added

- Added pie chart zoom and panning controls with reset support.
- Added a Help menu toggle to automatically check for and download updates on startup while still asking before restart/install.

### Changed

- Replaced static UI glyphs with vector icon resources for more reliable rendering.

### Fixed

- Prevented startup update status changes from overwriting active scan or Recycle Bin footer status.

## 1.2.0 - 2026-06-14

### Added

- Added a session-only scan cache for recent scan roots so completed drive scans can be restored without rescanning while Custodian remains open.
- Added cached and scanning status badges to drive targets.
- Added a Start Scan empty state for uncached drives.
- Added View > Always open as administrator, which configures Windows to request elevation before launching Custodian.

### Changed

- Switching between cached drives now reuses prepared scan UI data to avoid unnecessary workspace blanking and skeleton flicker.
- Active scans can continue in the background while the user views another cached drive.
- Recycle Bin navigation now preserves scan state and avoids stale background scan UI updates.

### Fixed

- Preserved previous cached scan data when a refresh is cancelled or fails.
- Prevented stale async scan restores from overwriting newer target selections.
- Bounded the session scan cache to the most recent entries to avoid unbounded memory growth.
