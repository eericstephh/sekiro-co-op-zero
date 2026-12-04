Sekiro Co-op Hub - installed files
==================================

What this installer writes
--------------------------
  * This folder only (default: %LOCALAPPDATA%\Programs\SekiroCoopHub)
  * A Start Menu shortcut, plus a Desktop shortcut if you ticked it
  * One per-user entry in Settings > Apps (that is how you uninstall)

What it never touches
---------------------
  * Your Sekiro saves:  %APPDATA%\Sekiro\<your Steam id>\
      S0000.sl2        - your normal save, the launcher never reads or writes it
      S0000.coop.sl2   - written only by the game while a modded session runs
  * Your launcher data:  %LOCALAPPDATA%\SekiroCoopHub\
      settings, logs, backups and the installed Sekiro Together mod
  * Your game folder and me3 installation

Uninstalling
------------
  Settings > Apps > Sekiro Co-op Hub > Uninstall.
  It removes only the files listed above. Saves, settings, logs and the mod
  are left in place; delete %LOCALAPPDATA%\SekiroCoopHub by hand if you want
  the launcher data gone too.

Requirements
------------
  * Windows 10/11 64-bit
  * Sekiro 1.06 (Steam or a cracked ElAmigos/Par30Game release)
  * me3 mod loader, and the official Sekiro Together 1.0.11-beta release,
    both installed through the launcher's own Mod Manager

No .NET download is needed: this build ships its own runtime.
