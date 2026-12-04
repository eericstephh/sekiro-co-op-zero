# Architecture

## Projects

```
src/
  SekiroCoopHub.Core          Models, interfaces, setting catalog, safe utilities
  SekiroCoopHub.Networking    Adapter/ZeroTier classification, UDP diagnostics
  SekiroCoopHub.ModIntegration INI document, settings writer, mod install, log parser, session monitor
  SekiroCoopHub.Infrastructure Steam/game detection, me3 launch, DPAPI store, logger, backups
  SekiroCoopHub.ViewModels    MVVM pages, navigation, shared shell state
  SekiroCoopHub.Presentation  WPF shell, views, theme, converters, platform services
tests/
  SekiroCoopHub.Tests         xUnit tests for configuration, parsing, storage, safety
```

Dependencies point inward: Presentation → ViewModels → Core, with Infrastructure, Networking and ModIntegration implementing Core interfaces. There is no reference from Core or ViewModels to WPF types.

## Composition and async

`App.OnStartup` builds the service provider with `Microsoft.Extensions.DependencyInjection`, registers every page as a singleton `PageViewModel`, and resolves `MainViewModel` for the main window. `NavigationService` raises an event; `MainViewModel` serialises page activation with a `SemaphoreSlim`, calls `OnNavigatedFromAsync`/`OnNavigatedToAsync`, and sets `CurrentPage`, which is rendered through `DataTemplate`s in `App.xaml`.

All I/O is asynchronous and cancellable. `IUiDispatcher` (implemented with `Application.Current.Dispatcher`) marshals observable collection updates back to the UI thread. Page monitors cancel their loops in `OnNavigatedFromAsync`.

## Data ownership

- **Launcher settings** (`LauncherSettings`) are authoritative for preferences and profiles, stored with DPAPI CurrentUser. They are never guessed from the mod.
- **Release identity** is content-based. `ModPackageVerifier` hashes the selected ZIP, the single `sekiro_coop.dll`, and the four pinned license/notice files, then compares against `OfficialModRelease` (full SHA-256 only). Either a pinned archive or a matching DLL with intact notices is the official release; anything else installs as Unverified with an install manifest whose provenance is explicitly marked local.
- **Installed versions** live in separate folders under `%LOCALAPPDATA%\SekiroCoopHub\mods`. Each folder records `sekirohub-install.json` (version, hashes, provenance, flags, install time). Selecting an older folder changes `ModRootPath` and deletes nothing.
- **Mod settings INI** is authoritative for the running game. Writes only touch verified keys, preserve comments and unknown keys, and create `.bak` before rewriting. Missing keys are left for the mod to default. The `[DEBUG]` section is never read into the UI or written.
- **Session state** is authoritative only in the game overlay. `SessionSnapshot` is a best-effort interpretation of the mod log and process list, explicitly labelled as such. `PartySlotStates` in Core maps launcher configuration plus log evidence to Empty/Connecting/Connected/Disconnected/Unknown; it never marks a companion as connected without a peer event.
- **Network facts** come from Windows APIs and UDP sockets. A bind test proves local port availability; a probe proves the OS accepted a datagram. Neither proves a game session or remote reachability.

## Platform services

`IUiDispatcher`, `IShellService`, `IFileDialogService`, `IClipboardService`, `IUserDialogService` are implemented in Presentation so ViewModels stay testable and platform-neutral. `PasswordBoxAssistant` bridges WPF `PasswordBox` to MVVM without exposing the password as a bindable CLR property on the control.

The shell is English-only. Navigation pages are Home, Host, Join, Network, Mods, Settings, Logs, and About; each page supplies a nav hint and a Latin-script watermark. Original vector artwork (enso and torii motifs, bell/charm/thread icons) replaces text glyphs, and the reusable `ItemGuideView` is embedded on the session pages.

## Error handling and logs

`FileLogger` keeps a rolling in-memory snapshot and per-day log files. Unhandled dispatcher/domain/task exceptions are logged; the shell shows a non-fatal error message. Commands use `RunGuardedAsync`, which sets busy state and reports exceptions in the status bar.

## Security and safety

- ZIP imports use `SafeZipExtractor`: path traversal, absolute paths, excessive entry counts and expansion size are rejected before extraction.
- Game launch refuses unknown/unsupported installations, a running Sekiro, missing Steam, or missing me3.
- Backups are validated ZIPs with a format/version manifest; restore stages files in a temporary folder, validates the INI shape, and preserves the previous INI with a `.pre-restore-*` suffix.
