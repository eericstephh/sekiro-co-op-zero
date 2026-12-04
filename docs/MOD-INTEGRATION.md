# Sekiro Co-op integration — verified facts

Sources: [Tihvert/sekiro-coop](https://github.com/Tihvert/sekiro-coop) release notes and the official **1.0.11-beta** release artifact, plus the public source tree, which is **1.0.9-beta** (`crates/coop-dll/src/settings.rs`, `net.rs`, default INI and me3 profile). The official 1.0.11-beta binary embeds build string `f7ada4353b`, which is not present in the public repository. The launcher therefore labels it: *Official release; source commit not publicly available for this binary.* It does not claim source parity or behaviour the mod does not document.

## Game and loader

- Supported target: **Steam Sekiro 1.06**, unmodified executable, with Steam running for multiplayer. The launcher reads `appmanifest_814380.acf` and `sekiro.exe` `FileVersionInfo`, but treats the file version strictly as display metadata. Classifying a game build as supported or unsupported requires a trusted, independently verified build fingerprint; without one the build is **unknown**, multiplayer compatibility is **unknown**, and the modded launch is refused. Standalone direct launch remains available for a valid executable, and a missing Steam manifest alone does not make the installation unsupported.
- The mod is loaded by **me3**, not by a `dinput8.dll` proxy. The launcher runs:
  `me3.exe launch -p <path-to-profile>` with the mod folder as working directory.
- The launcher generates `launcher-sekiro-coop.me3` in the mod folder (with `savefile = "S0000.coop.sl2"` and a native pointing at `sekiro_coop.dll`). The official `sekiro-coop.me3` is never modified.
- Launch verification is deliberately limited: the launcher reports whether the me3 command was accepted and whether a `sekiro` process appeared. It never claims that a co-op session started.

## Release identity and installation

The launcher pins the complete SHA-256 values, never an abbreviated prefix:

| Artifact | Size | SHA-256 |
| --- | --- | --- |
| `sekiro-together-v1.0.11-beta.zip` | 2,532,723 bytes | `38C4FC4F36F685AD15B841647B731FCC43ACF5A6CBFD1F208BA08F39AA572074` |
| `sekiro-together/sekiro_coop.dll` | 5,417,984 bytes | `3ED47FCE431128E75FB52338CF2CAFA0C72FD4A73BCDC00F3843D00CD56749F5` |

The release's license and notice files are also pinned:

| File | SHA-256 |
| --- | --- |
| `LICENSE.txt` | `26790A69121EEA16431CEFBA2FB1DD2A0DB2807C7008A1515FA34C04BDE7637C` |
| `licenses/THIRD-PARTY.txt` | `F258BBF66DF7990A0BC42830E669FC96C972F6F888C20D4C65656A31F2A34656` |
| `licenses/LICENSE-MIT-NON-AI` | `DCB97D212EEC4F234BD5E369A814F122B018CCA2497DD483FA783CB2610C6859` |
| `licenses/LICENSE-ASL2-NON-AI` | `9E77804A08BA5266BA07E5A0A2EB503B762AD7D5354C681D369E9E3659F9BAF4` |

Install behaviour:

- The ZIP is hashed before extraction. The DLL and every pinned notice are hashed before anything is installed.
- Exactly one `sekiro_coop.dll` is allowed; unexpected DLLs, duplicate DLLs, conflicting layouts, unsafe paths, and missing/altered notices are rejected.
- A matching DLL plus matching notices is trusted even if the ZIP was re-archived; the archive flag then correctly stays unverified.
- An unrelated user ZIP containing a license text can be installed for inspection, but it stays **Unverified** and cannot enable a modded launch.
- The install folder receives `sekirohub-install.json` with version, DLL/archive hashes, provenance, build string, signature status, archive/release verification flags, and install time. All installs are kept; switching versions only changes the selected folder.
- The official package also carries `connection-test.exe`, `HOW-TO-PLAY.txt`, and the upstream `sekiro-coop.me3`. They are preserved with the install but are never executed by the launcher; only the single verified `sekiro_coop.dll` is used, through the launcher's own me3 profile.

## Executable metadata vs verified game build

These are separate facts and are never interchangeable:

- **Executable metadata** is the Windows version resource reported by `FileVersionInfo` (for example `1.5.0.0`). It is shown in Game Settings as `Executable metadata` and can differ from the installed game build. It is not proof of what build is installed and is never used to decide compatibility.
- **Game build** is the actual installed artifact. It can only be classified as supported or unsupported from reliable, independent evidence, such as a trusted build fingerprint. If no such evidence exists, the build is `Unknown`.
- **Installation detected**, **executable valid**, and **standalone launch available** describe the executable only. They are independent of multiplayer compatibility.
- **Multiplayer compatibility** is `Verified compatible`, `Verified unsupported`, or `Unknown`. A valid executable with an unknown build may still launch without the mod; the modded launch is refused until compatibility is verified. A missing Steam manifest does not imply that the game is unsupported.

## Verified INI keys

The launcher writes only keys present in the mod's official 1.0.11-beta embedded INI template and the public 1.0.9-beta source parser (`crates/coop-dll/src/settings.rs`):

| Key | Values | Ownership |
| --- | --- | --- |
| `password` | shared secret; empty disables co-op | Host / Join |
| `player_name` | display name | Host / Join |
| `transport` | `auto`, `steam`, `udp` | Host / Join / Network |
| `udp_host_address` | literal IP (IPv4 or bracketed IPv6), optional `:port` | Join / Network |
| `udp_port` | 1024–65535, default 28100 | Host / Join / Network |
| `max_players` | 2–6 (UI offers 2–4) | Host |
| `auto_connect` | written as `0`; items control joining | Host / Join |
| gameplay/display/advanced keys | 23 documented non-debug keys, see `ModSettingCatalog` | Game Settings |

`udp_host_address` is parsed by the mod as a `SocketAddr`/`IpAddr`, so hostnames are rejected by the launcher with the same rule. Unknown keys are rejected rather than written, unrelated INI entries and comments are preserved byte-for-byte, and each rewrite creates a `.bak` copy.

### Settings excluded from the UI

The mod's `[DEBUG]` section (for example `connection_items`, `debug_hotkeys`, `enemy_mode`, `loopback`, `observe`) is never exposed in the UI, never offered by `ModSettingCatalog`, and never written by the launcher. If it already exists in the INI it is left untouched, including its comments.

## Transport

- **Direct UDP**: the mod listens on `udp_port`. On a LAN or ZeroTier network, companions use the host's private IPv4 address. Internet play needs port forwarding or the mod's UPnP code.
- **Steam lobby**: requires the Steam copy of Sekiro on every PC. The launcher cannot create a lobby; the mod does it after launch.
- **Auto**: Steam first, with a UDP fallback after roughly 15 seconds.

## Discovery and join codes

- Sekiro Co-op has **no LAN discovery or broadcast protocol**. There is no server browser. The launcher never scans the network or presents a discovered host list.
- The mod writes `udp_join_code.txt` in its own local directory **after** the host rings the Kindred Bell and UPnP resolves. The launcher shows that file's content as "mod-written" and does not generate the code itself.
- The in-game flow is: host rings the **Kindred Bell** at the Dilapidated Temple idol; joiners use the **Kindred Charm** there.

## Multiplayer items and party size

The mod documents three items, received after the intro at the Dilapidated Temple idol:

| Item | Role |
| --- | --- |
| **Kindred Bell** | Host opens the world. Ring it before joiners use the Charm. |
| **Kindred Charm** | Joiner connects to the host. |
| **Severed Thread** | Leaves the session. Joiners use it first, the host last, then quit the game. |

The launcher **does not grant, inject, or edit items**, and it does not claim to. Its item guide only explains the in-game flow. The mod accepts **2–6 players**; two is the well-tested path, while 3+ parties are unit-tested only and were never live-tested by the mod author. The launcher displays four slots without claiming verified four-player connectivity.

## Session evidence

The mod writes `%LOCALAPPDATA%\sekiro-coop\log.txt`. Recognised lines include:

```
[timestamp] net: connected to "Name" at IP:port
[timestamp] net: "Name" (slot N) is in the host's world too
[timestamp] EVENT SESSION_START
[timestamp] net: host rejected the password
[timestamp] net: peer quit
```

The launcher parses these best-effort, labels the result as log-derived, and never overwrites the log. Party slots are only filled from peer evidence. A `peer quit`/`peer silent` line marks one generic slot DISCONNECTED because the log does not always name the peer. A running game with no peer evidence is shown as UNKNOWN, never CONNECTED. The in-game overlay remains authoritative; the launcher cannot query the mod directly.

## Network diagnostics

- Adapter enumeration uses Windows `NetworkInterface` APIs. ZeroTier is recognised from the **NDIS adapter description** ("ZeroTier"), with the adapter name treated as weaker evidence. A generic tunnel is never labelled ZeroTier.
- Local bind test: opens a UDP socket on the chosen port/address to see whether the OS accepts the bind. It proves nothing about remote reachability.
- Remote probe: sends one datagram and reports whether the OS accepted it. Sekiro Co-op may ignore unknown packets, so no reply is inconclusive rather than proof of failure.
- Firewall guidance: allow UDP 28100 on private networks; allow public networks only for intentional internet hosting. LAN and ZeroTier sessions need no router forwarding. Internet UDP requires the same port forwarded on the host's router; UPnP may do this but is not guaranteed. Only the host needs an open port.
