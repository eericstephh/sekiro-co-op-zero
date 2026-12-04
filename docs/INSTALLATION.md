# Installation and play

## 1. Install the requirements

1. Install **Sekiro: Shadows Die Twice on Steam** and make sure it is version **1.06**. Verify game files in Steam if you are unsure. The launcher shows Windows executable metadata (for example `1.5.0.0`) but does not treat it as the actual game build. Multiplayer compatibility is marked compatible only when a trusted build verification succeeds; otherwise it stays unknown and the modded launch is blocked. A valid executable can still be started with **Launch Game (No Mods)**, and a missing Steam manifest alone does not make the installation unsupported.
2. Install **me3** from [garyttierney/me3 releases](https://github.com/garyttierney/me3/releases). By default the launcher looks for `%LOCALAPPDATA%\Programs\me3\me3.exe`; you can set a different path in Mod Manager.
3. Download the official **Sekiro Co-op** release from [Tihvert/sekiro-coop releases](https://github.com/Tihvert/sekiro-coop/releases). Do not install the mod into the game folder.

## 2. Install the launcher and the mod

1. Build or obtain the launcher (see [README](../README.md)) and start `SekiroCoopZero.exe`.
2. Open **Mod Manager**. Either:
   - choose **Install release ZIP** and select the downloaded Sekiro Co-op ZIP. The launcher extracts it safely into `%LOCALAPPDATA%\SekiroCoopHub\mods`, or
   - choose **Select mod folder** and pick the folder that contains `sekiro_coop.dll`.
3. Review the verification panel:
   - the ZIP SHA-256 is checked against the pinned 1.0.11-beta archive hash, and the DLL plus the four upstream license/notice files against their pinned hashes;
   - a pinned archive or a matching DLL with intact notices is labelled the **official release**; anything else installed from a user ZIP is labelled **Unverified** and cannot launch the mod;
   - the launcher says *Official release; source commit not publicly available for this binary*, because the 1.0.11-beta binary was built from an unpublished commit (`f7ada4353b`);
   - a `sekirohub-install.json` record stores version, hashes, provenance, archive/release verification flags, and install time.
4. The launcher generates `launcher-sekiro-coop.me3` in that folder; it leaves the official me3 profile untouched.
5. Every import keeps its own versioned folder. To switch back, use **Installed versions → Use selected version**; switching never deletes anything.
6. Start Steam if the Home page shows "Steam not running".

## 3. Host a session

1. Open **Host Game**.
2. Set the shared password (an empty password disables co-op), a player name, and the player limit (2-6, the range the mod accepts). The launcher renders four party slots; players above four only appear in the mod's in-game overlay.
3. Choose a transport:
   - **ZeroTier / LAN (UDP)** is the default and the only option for a game folder Steam does not manage. It sends the mod's UDP traffic over the selected adapter.
   - **Steam lobby** and **Automatic** appear only for Steam installs.
4. Join the same ZeroTier network as your companions and let the launcher select the ZeroTier adapter (it does this automatically while "ZeroTier first" is on in **Network**). Keep UDP port 28100. Copy the displayed join code (`192.168.x.x:28100`) and share it; with ZeroTier no router port forwarding is needed.
5. Press **Save host setup**, then **Launch host session**.
6. In the game, rest at the Dilapidated Temple idol and use the **Kindred Bell**. If you play over the internet without ZeroTier or a Steam lobby, the mod may write `udp_join_code.txt` with a UPnP address; share that code only with your party.

## 4. Join a session

1. Open **Join Game**.
2. Enter the same password and your player name.
3. Select the transport that matches the host. On ZeroTier, paste the host's ZeroTier address and port; on a LAN, paste the host's private address. Hostnames are not accepted by the mod.
4. Press **Save join setup**, then **Launch and join**.
5. In the game, rest at the Dilapidated Temple idol and use the **Kindred Charm**.

The same steps appear in the visual **Multiplayer Item Guide** embedded on the Home, Host, and Join pages. The launcher cannot give you these items; the mod grants them after the intro.

## 5. Leave cleanly

1. Joiners use the **Severed Thread** first.
2. The host uses the Severed Thread last.
3. After the last player leaves, quit the game from the menu or with Alt+F4.

## 6. Verify and troubleshoot

- **Home** shows environment chips, the saved session mode, recommended LAN/ZeroTier addresses, and any party peers reported by the mod's log. Empty slots are not a failure; the launcher never fabricates players.
- **Logs** shows launcher diagnostics and a read-only tail of the mod log. Search and filter by level, use **Copy visible logs** or **Export visible logs**, or **Clear view** to reset only the screen. Log files are never deleted. Use **Copy diagnostics** or **Export report** when asking for help; nothing is uploaded automatically.
- **Network** shows recommended addresses with copy buttons, adapter classifications, firewall guidance, and two honest tests: a local UDP bind test and a remote probe. A silent probe is inconclusive because the mod may ignore unknown packets. Allow UDP 28100 on private networks; LAN and ZeroTier need no router forwarding, while internet hosting needs the port forwarded on the host's router.
- **Game Settings** shows installation status, executable validity, executable metadata, the verified game build (or `Unknown`), standalone launch availability, Steam integration, and multiplayer compatibility. Executable metadata is not used as a build verdict. The page also backs up or restores launcher settings plus the mod INI; backups contain the password in plain text inside the mod INI, so keep them private.
- **About** states the supported build, the player-range caveat, the verified-vs-untested claims, and the operations this launcher refuses to perform.

### Common blockers

| Symptom | Meaning |
| --- | --- |
| "Sekiro build unknown" | The executable is valid, but the actual game build could not be verified. Standalone launch is available; the modded launch is blocked until compatibility is verified. |
| "Sekiro unsupported" | A trusted verifier established that the installed build is unsupported. Multiplayer is unavailable, but standalone launch may still work. |
| "Steam manifest not found" | Steam integration metadata is missing. This alone does not make the game unsupported and does not block standalone launch. |
| "me3 missing" | Install me3 or set its path in Mod Manager. |
| "Mod release unverified" | The DLL does not match the pinned 1.0.11-beta release (or its license/notice files are missing or altered). The folder can be inspected, but the modded launch is refused. |
| "Mod not configured" | Select the folder containing `sekiro_coop.dll` or import the official ZIP. |
| "No connection reported" | The mod log has no peer entry. Check the overlay, password, transport, address, and firewall/port forwarding. |
| No host list | Expected: Sekiro Co-op has no discovery protocol. |
