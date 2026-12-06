using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class GameLaunchService : IGameLaunchService
{
    private readonly IModInstallationService _modService;
    private readonly IMe3Locator _me3Locator;
    private readonly IModCompatibilityService _compatibility;
    private readonly ICrackedBuildCompatibilityService _crackedPatch;
    private readonly IProcessRunner _processRunner;
    private readonly IProcessStarter _processStarter;
    private readonly IGameProcessQuery _processQuery;
    private readonly IAppLogger _logger;

    public GameLaunchService(
        IModInstallationService modService,
        IMe3Locator me3Locator,
        IModCompatibilityService compatibility,
        ICrackedBuildCompatibilityService crackedPatch,
        IProcessRunner processRunner,
        IProcessStarter processStarter,
        IGameProcessQuery processQuery,
        IAppLogger logger)
    {
        _modService = modService;
        _me3Locator = me3Locator;
        _compatibility = compatibility;
        _crackedPatch = crackedPatch;
        _processRunner = processRunner;
        _processStarter = processStarter;
        _processQuery = processQuery;
        _logger = logger;
    }

    public TimeSpan GameStartTimeout { get; set; } = TimeSpan.FromSeconds(75);
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan OutputReadTimeout { get; set; } = TimeSpan.FromSeconds(2);

    public LaunchValidation Validate(ModInstallation mod, GameInstallation game, LauncherSettings settings)
    {
        if (mod.Compatibility == ModCompatibility.NotFound || string.IsNullOrWhiteSpace(mod.RootPath))
        {
            return LaunchValidation.Refuse(
                "Sekiro Co-op is not installed or configured. Install it in Mod Manager first.");
        }

        var compatibility = _compatibility.Evaluate(game, mod);
        // Cracked installs are launched directly (DLL injection via winmm.dll);
        // they bypass the catalog-build compatibility gate that Steam installs need.
        if (!game.IsCrackedInstall && !compatibility.CanLaunch)
        {
            return LaunchValidation.Refuse(compatibility.Detail);
        }

        if (game.InstallationStatus == GameInstallationStatus.ExecutableInvalid)
        {
            return LaunchValidation.Refuse(
                "Game executable detected, but it is not a valid Windows executable.");
        }

        if (game.InstallationStatus != GameInstallationStatus.ReadyToLaunch ||
            string.IsNullOrWhiteSpace(game.ExecutablePath))
        {
            return LaunchValidation.Refuse(
                "Game executable not found. Choose the game folder that contains sekiro.exe.");
        }

        var exeCheck = GameExecutableValidator.Validate(game.ExecutablePath);
        if (!exeCheck.IsValid)
        {
            return LaunchValidation.Refuse(exeCheck.Message);
        }

        if (_processQuery.FindProcessIds("sekiro").Count > 0)
        {
            return LaunchValidation.Refuse(
                "Sekiro is already running. Close it before launching a new mod session.");
        }

        // Both installs start through me3; only Steam installs require an explicitly trusted path.
        // First, try to find me3.exe alongside the executing assembly or in a resources folder.
        string? me3Path = FindMe3Path();
        var me3 = me3Path is not null
            ? _me3Locator.Resolve(me3Path)
            : _me3Locator.Resolve(settings.Me3Path);
        if (string.IsNullOrWhiteSpace(me3.Path))
        {
            return LaunchValidation.Refuse(me3.Detail);
        }

        string? injectorProblem = Me3InjectorProblem(me3.Path);
        if (injectorProblem is not null)
        {
            return LaunchValidation.Refuse(injectorProblem);
        }

        if (!game.IsCrackedInstall && !me3.IsTrusted)
        {
            return LaunchValidation.Refuse(
                me3.Detail + " me3 is only launched from a path the user explicitly selected.");
        }

        if (string.IsNullOrWhiteSpace(mod.SettingsPath) || !File.Exists(mod.SettingsPath))
        {
            return LaunchValidation.Refuse(
                "No Sekiro Co-op session configuration was found. Prepare a host or join session before launching with Sekiro Co-op.");
        }

        // For cracked installations, Steam is not required. Sekiro Co-op can work
        // with cracked executables through direct DLL injection (winmm.dll path).
        // For Steam installations, Steam must be running.
        if (!game.IsCrackedInstall && !game.SteamRunning)
        {
            return LaunchValidation.Refuse(
                "Steam is not running. Start Steam before launching with Sekiro Co-op. " +
                "Launch Game (No Mods) does not require Steam.");
        }

        return LaunchValidation.Ready();
    }

public async Task<LaunchResult> LaunchAsync(
        ModInstallation mod,
        GameInstallation game,
        LauncherSettings settings,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var validation = Validate(mod, game, settings);
        if (!validation.CanLaunch)
        {
            _logger.Warn("Launch", $"Modded launch refused: {validation.Message}");
            return Refuse(validation.Message);
        }

        // Extract me3 and mod DLL from embedded resources if running as a bundled executable
        string? me3ExePath = FindMe3Path();
        if (me3ExePath is not null)
        {
            // me3.exe found as embedded resource; use it directly
            settings.Me3Path = me3ExePath;
        }

        // Copy the bundled mod DLL into the game folder only when it is missing.
        // Overwriting an existing sekiro_coop.dll would silently undo the user's
        // installed/patched mod (and the launcher's verified compatibility patch).
        string? modDllPath = FindModDllPath();
        if (modDllPath is not null && game.GameDirectory is { } gameDir && Directory.Exists(gameDir))
        {
            string destPath = Path.Combine(gameDir, "sekiro_coop.dll");
            try
            {
                if (File.Exists(destPath))
                {
                    // Upgrade a copy this launcher shipped earlier (official,
                    // patched, or legacy) to the bundled build. A DLL we do not
                    // recognise is the user's own and is left alone.
                    var bundledHash = ArtifactHasher.Sha256File(modDllPath);
                    var destHash = ArtifactHasher.Sha256File(destPath);
                    var replacesOlder = destHash != bundledHash && IsKnownShippedDll(destHash);
                    if (replacesOlder)
                    {
                        var backup = destPath + ".replaced-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                        File.Move(destPath, backup);
                        File.Copy(modDllPath, destPath, overwrite: false);
                        _logger.Info(
                            "Launch",
                            $"Replaced the older mod DLL next to sekiro.exe ({destHash[..12]}...) with the " +
                            $"bundled build; the old file is kept at {backup}.");
                    }
                    else
                    {
                        _logger.Debug("Launch", $"Kept the existing mod DLL at {destPath}.");
                    }
                }
                else
                {
                    File.Copy(modDllPath, destPath, overwrite: false);
                    _logger.Info("Launch", $"Copied mod DLL from resources to {destPath}");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn("Launch", $"Could not copy mod DLL from resources: {ex.Message}");
            }

            // A repacked cracked sekiro.exe fails Sekiro Co-op's exact size gate
            // and the mod turns itself off ("Wrong Sekiro version"). Apply the
            // verified, reversible patch automatically so the friend does not have
            // to find the Home card first. Unknown DLLs are never touched.
            // Both copies are covered: me3 loads the mod from the mod folder, and
            // older setups inject the copy next to sekiro.exe.
            if (game.IsCrackedInstall && game.ExecutableSizeBytes is { } exeSize &&
                exeSize != AppConstants.SupportedSekiroExeSize)
            {
                var dllTargets = new List<string>();
                if (!string.IsNullOrWhiteSpace(mod.DllPath) && File.Exists(mod.DllPath))
                {
                    dllTargets.Add(mod.DllPath);
                }

                if (File.Exists(destPath))
                {
                    dllTargets.Add(destPath);
                }

                foreach (var dllTarget in dllTargets.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var patch = _crackedPatch.Inspect(dllTarget);
                        if (!patch.CanApply)
                        {
                            if (patch.State == CrackedModPatchState.UnknownFile)
                            {
                                _logger.Warn("Launch", $"Compatibility patch skipped: {patch.Detail}");
                            }

                            continue;
                        }

                        var applied = await _crackedPatch
                            .ApplyAsync(dllTarget, cancellationToken)
                            .ConfigureAwait(false);
                        _logger.Info(
                            "Launch",
                            applied.IsPatched
                                ? $"Applied the cracked-build size-gate compatibility patch to {dllTarget}."
                                : $"Compatibility patch was not applied: {applied.Detail}");
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        _logger.Warn("Launch", $"Could not apply the compatibility patch: {ex.Message}");
                    }
                }
            }
        }

        // Both Steam and cracked installations go through me3 so the mod DLL is
        // injected (me3 starts sekiro.exe CREATE_SUSPENDED and loads sekiro_coop.dll
        // before game code runs). For cracked installs, Steam is simply not required.
        var me3 = _me3Locator.Resolve(settings.Me3Path).Path!;

        string profile;
        try
        {
            profile = await _modService.EnsureLauncherProfileAsync(mod, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _logger.Error("Launch", "Could not write the me3 profile.", ex);
            return new LaunchResult { Status = LaunchStatus.Failed, Message = ex.Message };
        }

        var preExisting = _processQuery.FindProcessIds("sekiro").ToHashSet();
        var arguments = new List<string> { "launch", "-p", profile };
        // A cracked install is not in a Steam library, so me3 cannot discover it by
        // app id. Point me3 at the executable explicitly and skip Steam init.
        if (game.IsCrackedInstall && !string.IsNullOrWhiteSpace(game.ExecutablePath))
        {
            arguments.Add("-g");
            arguments.Add("sekiro");
            arguments.Add("-e");
            arguments.Add(game.ExecutablePath);
            arguments.Add("--skip-steam-init");
            arguments.Add("true");
        }

        var request = new ProcessStartRequest(
            me3,
            arguments,
            mod.RootPath);

        IManagedProcess? process = null;
        Task<string>? stdoutTask = null;
        Task<string>? stderrTask = null;

        try
        {
            _logger.Info(
                "Launch",
                $"Starting me3 with profile '{Path.GetFileName(profile)}'. Game: {game.GameDirectory}.");
            process = _processRunner.Start(request, redirectOutput: true);
            stdoutTask = process.ReadStandardOutputAsync(cancellationToken);
            stderrTask = process.ReadStandardErrorAsync(cancellationToken);

            var stopwatch = Stopwatch.StartNew();
            int? gamePid = null;
            while (stopwatch.Elapsed < GameStartTimeout)
            {
                cancellationToken.ThrowIfCancellationRequested();
                gamePid = FindNewGameProcess(preExisting);
                if (gamePid is not null)
                {
                    break;
                }

                // me3 can exit with code 0 after handing the launch to a detached
                // child; a zero exit is not proof that sekiro.exe will never appear.
                // Only a non-zero exit ends the wait early.
                if (process.HasExited && process.ExitCode != 0)
                {
                    break;
                }

                var remaining = GameStartTimeout - stopwatch.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }

                var delay = remaining < PollInterval ? remaining : PollInterval;
                if (delay <= TimeSpan.Zero)
                {
                    delay = TimeSpan.FromMilliseconds(1);
                }

                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }

            if (gamePid is null && !process.HasExited)
            {
                gamePid = FindNewGameProcess(preExisting);
            }

            var exited = process.HasExited;
            string? stdout = null;
            string? stderr = null;
            if (exited)
            {
                stdout = await TryReadOutputAsync(stdoutTask).ConfigureAwait(false);
                stderr = await TryReadOutputAsync(stderrTask).ConfigureAwait(false);
            }

            if (gamePid is { } pid)
            {
                _logger.Info(
                    "Launch",
                    $"me3 accepted the profile and a new sekiro.exe process started (PID {pid}). Mod load is not verified by the launcher.");
                return new LaunchResult
                {
                    Status = LaunchStatus.GameProcessDetected,
                    ProcessId = pid,
                    Message =
                        "me3 accepted the launch command and a new sekiro.exe process started. This confirms that me3 started the game, " +
                        "not that Sekiro Co-op loaded. Check the mod's in-game status line after loading a save.",
                    StandardOutput = stdout,
                    StandardError = stderr
                };
            }

            if (exited && process.ExitCode != 0)
            {
                _logger.Error("Launch", $"me3 exited with code {process.ExitCode}. stderr: {stderr}");
                return new LaunchResult
                {
                    Status = LaunchStatus.Failed,
                    Message = $"me3 exited with code {process.ExitCode} before a new Sekiro process started.",
                    StandardOutput = stdout,
                    StandardError = stderr
                };
            }

            if (exited)
            {
                _logger.Warn("Launch", "me3 exited with code 0 but no new sekiro.exe process was detected.");
                return new LaunchResult
                {
                    Status = LaunchStatus.CommandAccepted,
                    Message =
                        $"me3 exited successfully but no new Sekiro process was detected within {TimeoutLabel}. " +
                        "Check the me3 window/output and Steam; do not assume the mod loaded.",
                    StandardOutput = stdout,
                    StandardError = stderr
                };
            }

            _logger.Warn("Launch", "me3 is still running, but no new sekiro.exe process was detected.");
            return new LaunchResult
            {
                Status = LaunchStatus.CommandAccepted,
                ProcessId = process.Id,
                Message =
                    $"me3 is still running, but no new Sekiro process was detected within {TimeoutLabel}. " +
                    "A pre-existing Sekiro process is never counted as this launch. The launch is unverified; check Steam and the me3 window."
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.Warn("Launch", "The modded launch was cancelled before a new Sekiro process was confirmed.");
            return new LaunchResult
            {
                Status = LaunchStatus.CommandAccepted,
                ProcessId = process?.Id,
                Message =
                    "The modded launch was cancelled. me3 may still be starting; check the me3 window and Steam before retrying. " +
                    "Mod load is not verified."
            };
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
        {
            _logger.Error("Launch", "Could not launch me3.", ex);
            return new LaunchResult
            {
                Status = LaunchStatus.Failed,
                Message = $"Could not start me3: {ex.Message}"
            };
        }
        finally
        {
            Observe(stdoutTask);
            Observe(stderrTask);
            process?.Dispose();
        }
    }

    /// <summary>
    /// Launches Sekiro directly for cracked installations. The mod DLL (sekiro_coop.dll)
    /// should be present in the game folder (typically as winmm.dll for DLL injection).
    /// No Steam or me3 is required.
    /// </summary>
    private async Task<LaunchResult> LaunchCrackedDirectAsync(
        ModInstallation mod,
        GameInstallation game,
        LauncherSettings settings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var executable = game.ExecutablePath;
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
        {
            return new LaunchResult
            {
                Status = LaunchStatus.Failed,
                Message = "Game executable not found for cracked installation."
            };
        }

        var preExisting = _processQuery.FindProcessIds("sekiro").ToHashSet();
        var workingDirectory = game.GameDirectory is { } directory && Directory.Exists(directory)
            ? directory
            : Path.GetDirectoryName(executable);

        var request = new ProcessStartRequest(
            executable,
            Array.Empty<string>(),
            workingDirectory);

        _logger.Info(
            "Launch",
            $"Starting cracked sekiro.exe directly. Game: {workingDirectory}.");

        var outcome = _processStarter.Start(request);

        if (!outcome.Started)
        {
            var error = outcome.ErrorMessage ?? "Windows did not report the process as started.";
            _logger.Error("Launch", $"Direct launch failed: {error}");
            return new LaunchResult
            {
                Status = LaunchStatus.Failed,
                Message = $"Sekiro could not be started: {error}"
            };
        }

        if (outcome.ProcessId is not { } processId)
        {
            _logger.Warn(
                "Launch",
                "Windows accepted the direct launch, but no process id was returned.");
            return new LaunchResult
            {
                Status = LaunchStatus.CommandAccepted,
                Message =
                    "Windows accepted the direct launch, but the launcher could not confirm that sekiro.exe is running."
            };
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (stopwatch.Elapsed < GameStartTimeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var newPid = FindNewGameProcess(preExisting);
            if (newPid is not null)
            {
                _logger.Info(
                    "Launch",
                    $"Cracked sekiro.exe process started (PID {newPid}).");
                return new LaunchResult
                {
                    Status = LaunchStatus.GameProcessDetected,
                    ProcessId = newPid,
                    Message =
                        $"Cracked sekiro.exe launched directly (PID {newPid}). " +
                        "If sekiro_coop.dll (or winmm.dll) is present in the game folder, " +
                        "the Sekiro Co-op mod should load automatically. Check the in-game overlay."
                };
            }

            var remaining = GameStartTimeout - stopwatch.Elapsed;
            if (remaining <= TimeSpan.Zero) break;
            var delay = remaining < PollInterval ? remaining : PollInterval;
            if (delay <= TimeSpan.Zero) delay = TimeSpan.FromMilliseconds(1);
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }

        return new LaunchResult
        {
            Status = LaunchStatus.CommandAccepted,
            ProcessId = processId,
            Message =
                $"Cracked sekiro.exe accepted (PID {processId}), but process liveness could not be confirmed " +
                $"within {GameStartTimeout.TotalSeconds:0} seconds."
        };
    }

    public Me3Resolution ResolveMe3(string? configuredPath) => _me3Locator.Resolve(configuredPath);

    private string TimeoutLabel => GameStartTimeout.TotalSeconds >= 1
        ? $"{GameStartTimeout.TotalSeconds:0} seconds"
        : $"{GameStartTimeout.TotalMilliseconds:0} ms";

    private int? FindNewGameProcess(HashSet<int> preExisting)
    {
        foreach (var id in _processQuery.FindProcessIds("sekiro"))
        {
            if (id > 0 && !preExisting.Contains(id))
            {
                return id;
            }
        }

        return null;
    }

    private async Task<string?> TryReadOutputAsync(Task<string> task)
    {
        if (OutputReadTimeout > TimeSpan.Zero)
        {
            var completed = await Task.WhenAny(task, Task.Delay(OutputReadTimeout)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, task))
            {
                return null;
            }
        }

        if (!task.IsCompleted)
        {
            return null;
        }

        try
        {
            return Truncate(await task.ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void Observe(Task<string>? task)
    {
        if (task is null)
        {
            return;
        }

        _ = task.ContinueWith(
            t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static LaunchResult Refuse(string message) => new()
    {
        Status = LaunchStatus.Refused,
        Message = message
    };

    private static string? Truncate(string? value) =>
        string.IsNullOrWhiteSpace(value) ? value : value.Length > 4000 ? value[^4000..] : value;

    private static string? FindMe3Path()
    {
        // me3.exe is only usable when its injector (me3-launcher.exe) sits beside it.
        // A partial me3 folder (me3.exe without me3-launcher.exe) makes me3 fail with
        // "The system cannot find the file specified (os error 2)" when it tries to inject.
        string? exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        if (exeDir is not null)
        {
            string? me3Path = Path.Combine(exeDir, "me3.exe");
            if (File.Exists(me3Path) && File.Exists(Path.Combine(exeDir, "me3-launcher.exe")))
                return me3Path;

            string? resourcesDir = Path.Combine(exeDir, "resources");
            if (Directory.Exists(resourcesDir))
            {
                string? me3InResources = Path.Combine(resourcesDir, "me3.exe");
                if (File.Exists(me3InResources) &&
                    File.Exists(Path.Combine(resourcesDir, "me3-launcher.exe")))
                    return me3InResources;
            }
        }

        // Fall back to a complete me3 extracted from the embedded resources.
        return EnsureMe3FromResources();
    }

    /// <summary>
    /// Extracts the bundled me3 runtime (me3.exe, me3-launcher.exe, me3_mod_host.dll)
    /// into %LOCALAPPDATA%\SekiroCoopHub\me3 so the launcher works even when the user
    /// only extracted the application files. Returns the extracted me3.exe path.
    /// </summary>
    private static string? EnsureMe3FromResources()
    {
        try
        {
            Assembly? entry = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            string[] resources = entry.GetManifestResourceNames();
            string? Find(string suffix) => resources.FirstOrDefault(
                name => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

            string? me3Res = Find("me3.exe");
            string? launcherRes = Find("me3-launcher.exe");
            string? hostRes = Find("me3_mod_host.dll");
            if (me3Res is null || launcherRes is null)
            {
                return null;
            }

            string target = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SekiroCoopHub",
                "me3");
            Directory.CreateDirectory(target);

            string me3 = Path.Combine(target, "me3.exe");
            string launcher = Path.Combine(target, "me3-launcher.exe");
            string host = Path.Combine(target, "me3_mod_host.dll");

            bool Needs(string file, string resource)
            {
                if (!File.Exists(file))
                {
                    return true;
                }

                using Stream? s = entry.GetManifestResourceStream(resource);
                return s is null || new FileInfo(file).Length != s.Length;
            }

            void Extract(string resource, string destination)
            {
                using Stream? s = entry.GetManifestResourceStream(resource);
                if (s is null)
                {
                    return;
                }

                string temp = destination + ".tmp";
                using (FileStream f = File.Create(temp))
                {
                    s.CopyTo(f);
                }

                File.Move(temp, destination, overwrite: true);
            }

            if (Needs(me3, me3Res)) Extract(me3Res, me3);
            if (Needs(launcher, launcherRes)) Extract(launcherRes, launcher);
            if (hostRes is not null && Needs(host, hostRes)) Extract(hostRes, host);

            return File.Exists(me3) && File.Exists(launcher) ? me3 : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns a user-facing message when the me3 injector is missing next to me3.exe,
    /// or null when the me3 installation is complete.
    /// </summary>
    public static string? Me3InjectorProblem(string me3ExePath)
    {
        if (string.IsNullOrWhiteSpace(me3ExePath))
        {
            return "me3 was not found. Reinstall the launcher package.";
        }

        // Only check a real file on disk; a bare or relative name is handled by the locator.
        if (!File.Exists(me3ExePath))
        {
            return null;
        }

        string? dir = Path.GetDirectoryName(me3ExePath);
        if (dir is null)
        {
            return null;
        }

        if (!File.Exists(Path.Combine(dir, "me3-launcher.exe")))
        {
            return "The me3 injector (me3-launcher.exe) is missing next to me3.exe. " +
                   "Extract the full launcher package so me3.exe, me3-launcher.exe and me3_mod_host.dll are together.";
        }

        return null;
    }

    private static string? FindModDllPath()
    {
        // Try to find sekiro_coop.dll alongside the executing assembly or in resources folder
        string? exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        if (exeDir is not null)
        {
            string? dllPath = Path.Combine(exeDir, "sekiro_coop.dll");
            if (File.Exists(dllPath))
                return dllPath;

            string? resourcesDir = Path.Combine(exeDir, "resources");
            if (Directory.Exists(resourcesDir))
            {
                string? dllInResources = Path.Combine(resourcesDir, "sekiro_coop.dll");
                if (File.Exists(dllInResources))
                    return dllInResources;
            }
        }

        return null;
    }

    /// <summary>
    /// A DLL this launcher has shipped before (official, cracked-patched, legacy
    /// inverted build). Safe to upgrade; anything else belongs to the user.
    /// </summary>
    private static bool IsKnownShippedDll(string sha256) =>
        string.Equals(sha256, OfficialModRelease.DllSha256, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(sha256, OfficialModRelease.CrackedCompatDllSha256, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(sha256, OfficialModRelease.LegacyInvertedDllSha256, StringComparison.OrdinalIgnoreCase);
}
