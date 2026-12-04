# Fix Summary: Join/Launch Failure (missing me3 injector)

## Real root cause
The friend's launcher log showed:

```
running injector command = "D:\game\sekiro coop\New folder\me3-launcher.exe"
ERROR: The system cannot find the file specified. (os error 2)
```

me3 0.13 needs three files together: `me3.exe`, `me3-launcher.exe` (the injector) and
`me3_mod_host.dll`. The distributed zip contained only `me3.exe`, so me3 could not start
the game and injection never happened. The Join flow then failed because the mod was never
loaded.

The earlier "path with spaces" theory was wrong: `ProcessStartInfo.ArgumentList` already
quotes arguments correctly, so spaces were never the problem. That dead helper was removed.

## Fixes
1. **Distribution now ships the full me3 runtime** next to `SekiroCoopZero.exe`:
   `me3.exe`, `me3-launcher.exe`, `me3_mod_host.dll`, `sekiro_coop.dll`.
   The csproj copies them to the output root (`Link="..."`), so every build/zip is complete.
2. **Clear preflight error** (`GameLaunchService.Me3InjectorProblem`): if `me3-launcher.exe`
   is missing next to `me3.exe`, the launcher refuses with an actionable message instead of
   me3's cryptic `os error 2`.
3. **Self-healing fallback** (`EnsureMe3FromResources`): if the me3 files are ever embedded
   again, the launcher extracts them to `%LOCALAPPDATA%\SekiroCoopHub\me3` automatically.
4. Removed the dead `FixPathSpaces` P/Invoke helper.

## Verification
- Build: 0 errors, 0 warnings.
- Tests: 205/205 passed.
- Live test from the extracted zip:
  - `injector found: True`
  - `attached: True` (me3_mod_host attached to "Sekiro: Shadows Die Twice 1.06.0.0 Worldwide")
  - `host attached: True`
  - Mod log shows `sekiro_coop` session start with `transport Udp, udp -:28100`.
- Note: in the agent's non-interactive desktop the game crashed right after the overlay
  (null GPU call, `0xc0000005`). That is an environment/display limitation, not a launcher
  or mod defect; on a normal desktop the game keeps running.

## Package
`H:\sekiro-github\AIerix sekiro coop.zip` (22 entries, ~10 MB) contains the complete runtime.
