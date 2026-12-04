# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.1] - 2026-12-03

### Added

- Home is now a Nightwatch-style command page: one-tap ZeroTier connect,
  ZeroTier network/address, transport and relay readout, online hunters, and
  discovered hosts with a Join button.
- Launcher presence over UDP 28110 on the ZeroTier network. Every launcher
  announces its role; hosts publish their join address, and the list expires
  peers that stop announcing. The co-op password is never broadcast.
- Background presence upkeep, so a host stays visible while the user is on
  another page.
- Cracked-build compatibility card: shows the 68,005,144-byte `sekiro.exe`
  gate, applies the known `jne`→`jmp` patch to the exact official
  `sekiro_coop.dll` only, verifies the result, keeps a backup, and can restore
  the official DLL.

### Changed

- Launching no longer overwrites an existing `sekiro_coop.dll` in the game
  folder, so an installed or patched mod is not silently replaced.
- ZeroTier service state is read through the Windows service API instead of
  parsing localized `sc.exe` output.

### Fixed

- The Network page now describes launcher presence accurately instead of
  claiming discovery does not exist.

## [0.1.0] - 2026-11-30

First public beta.

### Added

- Windows launcher for Sekiro Co-op with eight pages: Home, Host, Join,
  Network, Mod Manager, Game Settings, Logs, and About.
- Mod manager that imports the official release ZIP, verifies the archive, DLL,
  and notice files against pinned SHA-256 values, and keeps versioned installs
  that can be switched without deleting anything.
- Generated me3 profile per install, leaving the mod's own profile untouched.
- Host and join setup with password, player name, player limit (2-6), transport
  selection, adapter choice, UDP port, and a copyable join code.
- Network diagnostics: adapter classification, recommended address, firewall
  guidance, and a local UDP bind test.
- Game settings editor that writes only documented INI keys, preserves
  comments and unknown keys, and backs up before rewriting.
- Session evidence and party slots derived from the mod log, with no invented
  connections.
- Logs page with search, copy, export, and a read-only mod log tail.
- DPAPI-protected launcher settings, password redaction, and timestamped
  backups.
- Inno Setup installer (per-user, no administrator rights required) and a
  portable ZIP that bundles me3 and the official mod archive.

### Verified

- 201 unit tests passing; build with 0 warnings and 0 errors.
- Installer round trip (install, upgrade, launch, uninstall) leaves every save
  file byte-identical.
- Portable package extraction and launch verified with an isolated profile.

### Known limitations

- Beta quality; interfaces and file layouts may change before 1.0.
- Multiplayer compatibility stays Unknown on a fresh install until a trusted
  build catalog verifies the game build; the modded launch is blocked until
  then.
- Only two-player sessions have been exercised end to end. Parties of 3-6 are
  supported by the mod's design but not live-verified by this project.
- The upstream 1.0.11-beta binary was built from an unpublished commit, so
  release verification is hash-based rather than source-based.

[0.1.0]: https://github.com/OWNER/REPO/releases/tag/v0.1.0
