# Installation and play

This guide matches **Sekiro Co-op Zero 0.2.1**. The main [README](../README.md) has the same steps for English and Persian readers.

## 1. Requirements

1. **Windows 10/11, 64-bit.**
2. **Sekiro: Shadows Die Twice, version 1.06.** A Steam install needs Steam running; a game folder Steam does not manage can be selected manually in **Game Settings**.
3. **[.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)** for the portable package.
4. **[ZeroTier One](https://www.zerotier.com/download/)** for internet co-op. Every player must join the same network.
5. The co-op mod is **bundled** in the portable package and installed automatically. No separate download is needed.

Iranian players can use the public ZeroTier servers from [Bazitory](https://bazitory.com/zerotier); every player must join the same server.

## 2. First launch

1. Extract the portable ZIP to a permanent folder, outside the game folder.
2. Run `SekiroCoopZero.exe`. On SmartScreen choose **More info → Run anyway**.
3. The launcher installs and verifies the bundled **Sekiro Co-op `1.0.11-beta`** mod into `%LOCALAPPDATA%\SekiroCoopHub\mods`.
4. Allow the launcher through Windows Firewall on **Private** networks. The launcher also creates a rule for UDP `28100` and `28110`; the first time needs one UAC confirmation.
5. If the game was not detected, select its folder in **Game Settings**.

The launcher never reads or writes the normal save (`S0000.sl2`) and never moves saves.

## 3. Host a session

1. Open **Host Game**.
2. Set a player name, a shared password (empty disables co-op), and the player limit (2–6).
3. Keep the transport on **ZeroTier / LAN (UDP)** and the port on `28100`. Let the launcher prefer the ZeroTier adapter.
4. **Save host setup**, then **Launch host session**.
5. In game, rest at the Dilapidated Temple idol and ring the **Kindred Bell**.
6. Stay in game. Other launchers on the same ZeroTier network see the host on **Home** with a **Join this world** button.

## 4. Join a session

1. Open **Join Game**, or press **Join this world** on the host card in **Home**.
2. Enter the same password and a player name.
3. Enter the host's `IP:port` or paste the join code.
4. **Save join setup**, then **Launch and join**.
5. In game, rest at the idol and use the **Kindred Charm**.

| Item | Used by | Purpose |
| --- | --- | --- |
| Kindred Bell | Host | Opens the world. |
| Kindred Charm | Joiner | Joins the host's world. |
| Severed Thread | Everyone | Leaves the session cleanly. |

## 5. Leave cleanly

1. Joiners use the **Severed Thread** first.
2. The host uses it last.
3. Quit from the game menu.

## 6. Cracked / repacked builds

The mod only accepts a `sekiro.exe` of exactly `68,005,144` bytes. The **Cracked-build compatibility** card on **Home** applies a hash-verified, reversible patch to the official `sekiro_coop.dll` when the executable size differs. A `.official-backup` is kept and **Restore** is available. The patch never touches the game executable.

## 7. Troubleshooting

| Symptom | Meaning / fix |
| --- | --- |
| Launcher does not start | Install the .NET 8 Desktop Runtime (x64). |
| No host on Home | Same ZeroTier network, firewall allowed, wait a few seconds. |
| Join fails | Same password, port `28100`, reachable host IP. |
| `mod is off` / `Wrong Sekiro version` | Apply the compatibility patch, or use a clean 1.06 executable. |
| Party slots stay empty | Slots fill only from mod-log evidence; check the in-game overlay. |

Known mod limitations that the launcher cannot fix: NPC dialogue is not mirrored to joiners, item drops differ per player, combat/movement sounds are local, and some boss fights reject extra players.
