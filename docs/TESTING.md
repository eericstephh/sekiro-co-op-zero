# Testing

## Unit tests

```powershell
$env:DOTNET_ROOT='C:\Program Files\dotnet'
$env:PATH="$env:DOTNET_ROOT;$env:PATH"
dotnet test tests/SekiroCoopHub.Tests/SekiroCoopHub.Tests.csproj
```

The suite (201 tests) covers:

- **Endpoint parsing** — IPv4/IPv6 literals, explicit ports, rejection of hostnames, URLs, out-of-range ports.
- **INI handling** — comment/inline-comment preservation, global key lookup semantics, section insertion, invalid key/value rejection, line endings, BOM encoding, and duplicate-key updates.
- **Mod settings writer** — verified keys only, `max_players = 4`, `auto_connect = 0`, `.bak` creation, join-address normalisation, hostname rejection, gameplay value normalisation, unknown-key rejection.
- **Network classification** — ZeroTier confidence from NDIS description vs name, generic tunnels not mislabelled, adapter preference rules.
- **Mod log parsing** — connected/in-world peers, session start clearing stale peers, error classification, peer-quit/peer-silent departure flags, departure reset on new peer evidence, no fabricated peers, and session-evidence wording.
- **Party slot states** — local and companion mapping to Empty/Connecting/Connected/Disconnected/Unknown, no connection without peer evidence, stable English state labels.
- **Password redaction** — assignment forms, literal password removal, short-secret noise avoidance, null handling.
- **Executable metadata vs verified build** — `FileVersionInfo` (including `1.5.0.0`) is reported as metadata and never used to declare compatibility; a missing Steam manifest or unknown build stays Unknown rather than Unsupported; standalone launch eligibility is independent of multiplayer compatibility.
- **Trusted build catalog** — a missing, unsigned, tampered, wrong-schema or malformed catalog never verifies a build; only a catalog signed with SHA-256/RSA against a configured trust root and matching the executable SHA-256 or Steam build id can produce Supported/Unsupported. No catalog entries are shipped.
- **me3 trust** — only an explicitly configured, structurally valid executable is trusted; a discovered PATH/registry candidate stays unverified and is never auto-launched; a missing configured path never falls back to discovery.
- **Mod DLL and release verification** — a text file named `sekiro_coop.dll` is rejected as structurally invalid; a valid DLL with no trusted catalog entry stays Unverified (never Compatible); a matching catalog hash verifies the release; malformed catalog hashes are ignored.
- **Pinned release and package verification** — the catalog pins full 64-hex SHA-256 values for the 1.0.11-beta ZIP, DLL, and four license/notice files; an exact pinned archive and matching DLL with intact notices is the official release; re-zipped official content is still verified by DLL/notices (including when the notices sit above the DLL folder) while the archive flag stays false; a missing or altered notice, an unexpected/duplicate DLL, a conflicting layout, or a user ZIP without license text is rejected before installation; a user ZIP with license text installs as Unverified with its own manifest.
- **Install manifest and version history** — each install folder gets `sekirohub-install.json` with version, DLL/archive hashes, provenance, build string, and install time; `ListInstalledAsync` enumerates every kept install, reports provenance, and never overwrites or deletes older folders.
- **Settings safety and numeric validation** — only the 23 documented non-debug keys are writable; decimal settings accept fractional values without integer rounding and reject out-of-range values with their documented bounds; unknown keys are refused; comments, inline notes, unknown keys, and a pre-existing `[DEBUG]` section are preserved untouched; `[DEBUG]` keys are absent from the catalog.
- **Compatibility gate** — a verified official mod release still cannot enable a modded launch while the game build is Unknown; the same mod with a verified supported build becomes Compatible; Unverified releases are never reported as Compatible.
- **Mod installation detection** — missing folder, missing DLL, invalid DLL, unverified release, existing INI left untouched, generated launcher profile distinct from the official profile.
- **ZIP installation integrity** — root-level and nested packages are installed into unique folders; required ZIP-root files (license/README/settings) are preserved; a ZIP without the DLL, with duplicate DLLs or with conflicting layouts is rejected without installing; traversal entries are refused; corrupt archives and failed installs leave no temporary folders and no partial destination; repeated installs never overwrite unrelated files.
- **Install and version reliability** — switch between two installed versions without deleting either; a failed install preserves the previous install; orphaned `.installing-*`/`.assembling-*` folders are ignored and recovery succeeds; a corrupt manifest cannot claim provenance; a forged manifest cannot promote an unverified DLL.
- **Settings catalog coverage** — every numeric catalog entry accepts its documented minimum and maximum and rejects values outside the range; decimal values keep three-decimal precision and trailing zeros normalize; DEBUG keys are rejected by the writer; approved values survive a new service instance.
- **Launch reliability** — standalone launch distinguishes creation from confirmed startup, reports immediate exits, refuses an already-running game, and never launches Steam; modded launch never counts a pre-existing Sekiro process, observes read tasks, disposes on cancellation, and never reports "mod loaded" when only a new process appeared.
- **Multiplayer capacity** — the host writes `max_players` in the mod's 2-6 range only; join writes never include `max_players`; only documented INI keys are written; the launcher renders four party slots without claiming four-player verification.
- **DPAPI settings store** — round trip, no plaintext password in the file, corrupt-envelope rejection, protected export/import, normalization of invalid values.
- **ZIP safety** — valid extraction, parent traversal and absolute path rejection, expansion budget enforcement.
- **Backup/restore** — archive contents, round trip of launcher settings and mod INI, `.pre-restore-*` preservation, manifest validation.

## UI smoke check

Build the solution, start `SekiroCoopZero.exe`, and navigate through all **eight** pages, including About. Every page should load without an entry in `%LOCALAPPDATA%\SekiroCoopHub\logs`. On a machine without a verified Sekiro build the expected state is: executable detected and valid when present, metadata shown separately, game build Unknown, multiplayer compatibility Unknown, Steam manifest possibly missing, mod not configured, me3 missing if not installed, Steam closed — the launcher must report these honestly rather than showing unsupported or a fake session. When the local executable is valid, **Launch Game (No Mods)** must remain available even though the modded path is blocked.

Check that the Item Guide renders its vector bell, charm, and thread, that party slots show state badges, and that the Logs page exposes Clear view / Copy visible / Export visible logs. A clean startup log ends with an `App` "starting" line followed by detection messages; there should be no `Unhandled` or `Navigation` errors. Tests and smoke navigation were run with .NET SDK 8.0.428. The 201-test suite passes in both Debug and Release.
