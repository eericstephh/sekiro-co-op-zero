# Security policy

## Reporting a vulnerability

Please do not open a public issue for a security problem. Use GitHub's private
vulnerability reporting on this repository (**Security → Report a
vulnerability**), or contact the maintainer through the profile listed on the
repository.

Include the affected version, a description, reproduction steps, and the impact
you expect. You will get an acknowledgement, and credit in the fix notes if you
want it.

## Scope

In scope:

- The launcher application, its installer, and its packaging scripts.
- Handling of settings, backups, logs, and diagnostics.
- ZIP import and mod-installation paths (traversal, overwrite, partial install).
- DPAPI storage of launcher settings.

Out of scope:

- The Sekiro Co-op mod, me3, Steam, and the game itself. Report those to
  their own projects.
- Anything that requires the attacker to already have code execution or
  administrator rights on the machine.

## What the launcher already does

- Launcher settings are encrypted with DPAPI for the current Windows user.
- Passwords are redacted from logs and diagnostics.
- Archives are extracted with traversal and expansion limits.
- Diagnostics are local only; nothing is uploaded.
- The mod's INI stores the shared password in plain text because the mod
  requires it. Keep that folder private.
